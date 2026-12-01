using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 멀티플레이 (2인): 내 캐릭터의 위치 / 방향 / 애니메이션을 상대에게 보내고,
/// 상대 캐릭터는 "보이기만 하는 몸"(RemotePlayer)으로 만들어 받은 대로 부드럽게 움직임.
///  - 방장 = 파란 옷 (원래 재질), 참가자 = 빨간 옷 (Resources/Materials/PlayerRed)
///  - 참가자는 방장 옆 1m 에서 시작 (겹치지 않게)
/// 솔로에서는 아무것도 안 함. FirstPersonController 가 멀티일 때만 자동으로 붙임.
/// </summary>
public class PlayerNetSync : MonoBehaviour
{
    const string MsgState = "AG_PlayerState";
    [Tooltip("1초에 몇 번 보낼지")]
    public float sendRate = 15f;
    [Tooltip("상대 캐릭터를 따라가는 부드러움 (클수록 빨리 따라감)")]
    public float smoothing = 12f;
    [Tooltip("상대가 숨을 때 몸이 사라지기까지 (초)")]
    public float hideDelay = 0.6f;
    float hideTimer = -1f;
    bool hideLow;

    public static PlayerNetSync Local { get; private set; }

    /// <summary>할머니가 보고 듣는 상대(원격) 플레이어 정보 (방장 화면에서 GrandmaAI 가 사용)</summary>
    public class RemoteInfo
    {
        public Transform root;
        public bool visible, hidden, dead, running, crouching;
        public float speed, slowSpeed = 0.8f, eyeHeight = 1.2f, runTime;
        public string heldId = "";   // 손에 든 아이템
        public bool hasCane, flashlight;
        public HidingSpot spot;   // 숨어 있는 곳 (할머니가 거기를 확인하면 잡힘)   // 진짜 지팡이를 가졌는지 (할머니 우선 대상) / 손전등을 가졌는지
    }
    public static RemoteInfo RemoteTarget { get; private set; }
    /// <summary>친구 위치 신호를 마지막으로 받은 시각 (-1 = 아직 못 받음)</summary>
    public static float LastReceiveTime { get; private set; } = -1f;
    readonly RemoteInfo info = new RemoteInfo();
    /// <summary>상대 캐릭터 (없으면 null)</summary>
    public static Transform Remote { get; private set; }

    NetworkManager nm;
    Animator anim, remoteAnim;
    GameObject remote;
    Material[] blueMats, redMats;
    float sendTimer;
    bool gotState;
    Vector3 remotePos; float remoteYaw, remoteSpeed; bool remoteGrounded = true, remoteCrouch;

    static readonly int SpeedHash = Animator.StringToHash("Speed");
    static readonly int GroundedHash = Animator.StringToHash("Grounded");
    static readonly int CrouchHash = Animator.StringToHash("Crouch");
    static readonly int JumpHash = Animator.StringToHash("Jump");
    static readonly int DieHash = Animator.StringToHash("Die");
    FirstPersonController fpc;
    int remoteJumps = -1;

    public static bool Active => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && EscapeRecord.IsMultiplayer;

    void Start()
    {
        LastReceiveTime = -1f;
        nm = NetworkManager.Singleton;
        if (!Active || nm.CustomMessagingManager == null) { enabled = false; return; }
        Local = this;
        anim = GetComponentInChildren<Animator>();
        fpc = GetComponent<FirstPersonController>();

        // 재질: 원래(파랑) / 빨강
        var bodies = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        blueMats = bodies.Length > 0 ? bodies[0].sharedMaterials : new Material[0];
        var red = Resources.Load<Material>("Materials/PlayerRed");
        redMats = new Material[blueMats.Length];
        for (int i = 0; i < blueMats.Length; i++) redMats[i] = red != null ? red : blueMats[i];
        if (!nm.IsServer)
        {
            foreach (var b in bodies) b.sharedMaterials = redMats;   // 참가자는 빨간 옷
            // 방장 옆에서 시작
            var cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            transform.position += transform.right * 1.0f;
            if (cc != null) cc.enabled = true;
        }

        BuildRemote(nm.IsServer ? redMats : blueMats);
        info.root = remote != null ? remote.transform : null;
        RemoteTarget = info;
        // 할머니도 멀티용으로 (방장: 상대 정보 보내기 / 참가자: 방장 할머니 따라가기)
        var g = GrandmaAI.Instance;
        if (g != null && g.GetComponent<GrandmaNetwork>() == null) g.gameObject.AddComponent<GrandmaNetwork>();
        WorldSync.EnsureExists();   // 문 / 서랍 맞추기
        MultiplayerGame.EnsureExists();   // 잡힘 / 관전 / GAME OVER
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgState, OnState);
        nm.OnClientDisconnectCallback += OnDisconnect;
    }

    /// <summary>친구가 나가서 혼자 계속할 때: 친구 몸을 치우고 할머니가 더는 친구를 보지 않게</summary>
    public static void DropRemote()
    {
        var l = Local;
        if (l == null) return;
        l.gotState = false;
        l.info.visible = false;
        l.info.hidden = false;
        l.info.spot = null;
        if (l.remote != null) l.remote.SetActive(false);
        if (RemoteTarget == l.info) RemoteTarget = null;
        LastReceiveTime = -1f;
    }

    void OnDestroy()
    {
        if (Local == this) Local = null;
        if (nm != null)
        {
            if (nm.CustomMessagingManager != null) nm.CustomMessagingManager.UnregisterNamedMessageHandler(MsgState);
            nm.OnClientDisconnectCallback -= OnDisconnect;
        }
        if (remote != null) Destroy(remote);
        Remote = null;
        if (RemoteTarget == info) RemoteTarget = null;
    }

    // ------------------------------------------------------------------ 상대 캐릭터 (보이기만 하는 몸)
    void BuildRemote(Material[] mats)
    {
        if (anim == null) return;
        remote = new GameObject("RemotePlayer");
        // 꺼진 상자 안에 복사 → 복사본의 스크립트(Awake)가 실행되지 않음
        var holder = new GameObject("RemoteHolder");
        holder.SetActive(false);
        var body = Instantiate(anim.gameObject, holder.transform);
        body.name = "Body";
        // 카메라 / 불빛 / 소리 달린 자식은 통째로 빼고, 스크립트 / 충돌 / 소리는 지움 → 모양 + 애니메이션만
        foreach (var t in body.GetComponentsInChildren<Transform>(true))
        {
            if (t == null || t == body.transform) continue;
            if (t.GetComponent<Camera>() != null || t.GetComponent<Light>() != null || t.GetComponent<AudioListener>() != null)
                DestroyImmediate(t.gameObject);
        }
        for (int pass = 0; pass < 3; pass++)   // 서로 필요로 하는 컴포넌트가 있어서 몇 번 나눠서
        {
            foreach (var mb in body.GetComponentsInChildren<MonoBehaviour>(true)) if (mb != null) DestroyImmediate(mb);
            foreach (var c in body.GetComponentsInChildren<Collider>(true)) if (c != null) DestroyImmediate(c);
            foreach (var a in body.GetComponentsInChildren<AudioSource>(true)) if (a != null) DestroyImmediate(a);
            foreach (var a in body.GetComponentsInChildren<AudioListener>(true)) if (a != null) DestroyImmediate(a);
        }
        body.transform.SetParent(remote.transform, false);
        Destroy(holder);
        body.transform.localPosition = transform.InverseTransformPoint(anim.transform.position);
        body.transform.localRotation = Quaternion.Inverse(transform.rotation) * anim.transform.rotation;
        body.transform.localScale = anim.transform.lossyScale;
        body.AddComponent<RemoteFootstepRelay>();   // 걷기 애니메이션 발소리 이벤트 받기 (없으면 에러)
        foreach (var r in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            r.sharedMaterials = mats;
            r.shadowCastingMode = ShadowCastingMode.On;
            r.updateWhenOffscreen = true;
            r.enabled = true;
        }
        remoteAnim = body.GetComponent<Animator>();
        if (remoteAnim != null) { remoteAnim.applyRootMotion = false; remoteAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate; }
        remote.AddComponent<FloorLayer>();   // 2층에선 1층 전등 빛 안 받게 (내 몸과 같은 방식)
        remote.SetActive(false);             // 첫 위치를 받으면 보임
        Remote = remote.transform;
    }

    // ------------------------------------------------------------------ 보내기
    void Update()
    {
        if (nm == null || !nm.IsListening) return;

        sendTimer -= Time.deltaTime;
        if (sendTimer <= 0f)
        {
            sendTimer = 1f / Mathf.Max(1f, sendRate);
            SendState();
        }

        info.visible = remote != null && gotState;
        info.runTime = info.running && info.speed > 0.05f ? info.runTime + Time.deltaTime : 0f;
        // 상대가 장롱 / 침대에 숨으면: 숨는 곳으로 잠깐 걸어 들어간 뒤 몸이 사라짐
        if (info.hidden)
        {
            if (hideTimer < 0f)
            {
                hideTimer = 0f;
                hideLow = false;
                info.spot = null;
                float best = 3f;
                foreach (var s in HidingSpot.All)
                    if (s != null) { float d = Vector3.Distance(s.Center, remotePos); if (d < best) { best = d; hideLow = s.IsLow; info.spot = s; } }
            }
            hideTimer += Time.deltaTime;
        }
        else { hideTimer = -1f; info.spot = null; }
        bool goneInside = info.hidden && hideTimer > hideDelay;
        if (remote != null && goneInside && remote.activeSelf) remote.SetActive(false);
        if (remote != null && gotState && !goneInside)
        {
            if (!remote.activeSelf)
            {
                remote.SetActive(true);
                remote.transform.SetPositionAndRotation(remotePos, Quaternion.Euler(0f, remoteYaw, 0f));
            }
            float k = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
            var t = remote.transform;
            // 너무 멀면 (순간이동 등) 바로 옮김
            Vector3 target = remotePos;
            if (info.hidden) target.y = t.position.y;   // 숨는 중: 높이는 그대로 두고 안쪽으로만 들어감
            if ((t.position - target).sqrMagnitude > 9f) t.position = target;
            else t.position = Vector3.Lerp(t.position, target, info.hidden ? k * 0.5f : k);
            t.rotation = Quaternion.Slerp(t.rotation, Quaternion.Euler(0f, remoteYaw, 0f), k);
            if (remoteAnim != null)
            {
                remoteAnim.SetFloat(SpeedHash, info.hidden ? 1.2f : remoteSpeed, 0.1f, Time.deltaTime);
                remoteAnim.SetBool(GroundedHash, info.hidden || remoteGrounded);
                remoteAnim.SetBool(CrouchHash, info.hidden ? hideLow : remoteCrouch);
            }
        }
    }

    // ------------------------------------------------------------------ 친구 손에 든 아이템 보여 주기
    GameObject heldObj, leftObj;
    string heldShown, leftShown;
    Transform rHand, lHand;
    static readonly Vector3 HandOffset = new Vector3(0.0f, -0.02f, 0.05f);

    void LateUpdate()
    {
        bool show = remote != null && remote.activeInHierarchy && !info.dead;
        UpdateHeld(ref heldObj, ref heldShown, show ? info.heldId : null, false);
        UpdateHeld(ref leftObj, ref leftShown, show && info.flashlight ? Flashlight.ItemId : null, true);
    }

    void UpdateHeld(ref GameObject obj, ref string shown, string want, bool left)
    {
        if (string.IsNullOrEmpty(want)) want = null;
        if (want != shown || (want != null && obj == null && HeldItem.GetTemplate(want) != null))
        {
            if (obj != null) Destroy(obj);
            obj = want != null ? HeldItem.MakeRemoteHolder(want, left) : null;
            shown = want;
        }
        if (obj == null) return;
        if (remoteAnim != null && remoteAnim.isHuman)
        {
            if (rHand == null) rHand = remoteAnim.GetBoneTransform(HumanBodyBones.RightHand);
            if (lHand == null) lHand = remoteAnim.GetBoneTransform(HumanBodyBones.LeftHand);
        }
        var t = remote.transform;
        Quaternion yaw = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
        Transform bone = left ? lHand : rHand;
        Vector3 basePos = bone != null ? bone.position : t.position + yaw * new Vector3(left ? -0.25f : 0.25f, 1.0f, 0.2f);
        obj.transform.SetPositionAndRotation(basePos + yaw * HandOffset, yaw);
    }

    void SendState()
    {
        var cmm = nm.CustomMessagingManager;
        if (cmm == null) return;
        float speed = 0f; bool grounded = true, crouch = false;
        if (anim != null)
        {
            speed = anim.GetFloat(SpeedHash);
            grounded = anim.GetBool(GroundedHash);
            crouch = anim.GetBool(CrouchHash);
        }
        using var w = new FastBufferWriter(128, Allocator.Temp, 1024);
        w.WriteValueSafe(transform.position);
        w.WriteValueSafe(transform.eulerAngles.y);
        w.WriteValueSafe(speed);
        w.WriteValueSafe(grounded);
        w.WriteValueSafe(crouch);
        w.WriteValueSafe(fpc != null ? fpc.JumpCount : 0);
        // 할머니 판정용: 실제 속도 / 뛰는지 / 살금살금 기준 / 눈높이 / 숨었는지 / 잡혔는지
        w.WriteValueSafe(fpc != null && fpc.enabled ? fpc.CurrentSpeed : 0f);
        w.WriteValueSafe(fpc != null && fpc.IsRunning);
        w.WriteValueSafe(fpc != null ? fpc.slowSpeed : 0.8f);
        w.WriteValueSafe(fpc != null && fpc.cameraRoot != null ? fpc.cameraRoot.position.y - transform.position.y : 1.2f);
        w.WriteValueSafe(fpc != null && HidingSpot.IsHidden(fpc));
        w.WriteValueSafe(fpc != null && fpc.IsDead);
        // 손에 든 아이템 / 진짜 지팡이 / 손전등
        var inv = Inventory.Instance;
        var sel = inv != null ? inv.SelectedItem : null;
        w.WriteValueSafe(sel != null ? sel.id : "");
        w.WriteValueSafe(inv != null && inv.Has(CaneTracker.CaneId));
        w.WriteValueSafe(Flashlight.Owned);
        if (nm.IsServer)
        {
            foreach (var id in nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) cmm.SendNamedMessage(MsgState, id, w, NetworkDelivery.UnreliableSequenced);
        }
        else cmm.SendNamedMessage(MsgState, NetworkManager.ServerClientId, w, NetworkDelivery.UnreliableSequenced);
    }

    // ------------------------------------------------------------------ 받기
    void OnState(ulong sender, FastBufferReader r)
    {
        r.ReadValueSafe(out Vector3 pos);
        r.ReadValueSafe(out float yaw);
        r.ReadValueSafe(out float speed);
        r.ReadValueSafe(out bool grounded);
        r.ReadValueSafe(out bool crouch);
        r.ReadValueSafe(out int jumps);
        r.ReadValueSafe(out float realSpeed);
        r.ReadValueSafe(out bool running);
        r.ReadValueSafe(out float slowSpeed);
        r.ReadValueSafe(out float eyeH);
        r.ReadValueSafe(out bool hidden);
        r.ReadValueSafe(out bool dead);
        r.ReadValueSafe(out string heldId);
        r.ReadValueSafe(out bool hasCane);
        r.ReadValueSafe(out bool flashlight);
        info.heldId = heldId ?? ""; info.hasCane = hasCane; info.flashlight = flashlight;
        if (dead && !info.dead && remoteAnim != null) remoteAnim.SetTrigger(DieHash);   // 상대가 잡혀서 쓰러짐
        info.speed = realSpeed; info.running = running; info.crouching = crouch; info.slowSpeed = slowSpeed;
        info.eyeHeight = eyeH; info.hidden = hidden; info.dead = dead;
        // 점프 횟수가 늘었으면 상대 화면에서도 점프 애니메이션 (처음 받은 값은 기준만 잡음)
        if (remoteJumps >= 0 && jumps > remoteJumps && remoteAnim != null) { remoteAnim.ResetTrigger(JumpHash); remoteAnim.SetTrigger(JumpHash); }
        remoteJumps = jumps;
        remotePos = pos; remoteYaw = yaw; remoteSpeed = speed; remoteGrounded = grounded; remoteCrouch = crouch;
        gotState = true;
        LastReceiveTime = Time.unscaledTime;   // 친구 신호가 끊겼는지 확인용
    }

    void OnDisconnect(ulong clientId)
    {
        // 상대가 나가면 상대 몸 숨김 (나간 메시지 / 메인 화면 버튼은 다음 단계)
        if (nm == null) return;
        if (nm.IsServer ? clientId != NetworkManager.ServerClientId : clientId == nm.LocalClientId)
        {
            gotState = false;
            if (remote != null) remote.SetActive(false);
        }
    }
}

/// <summary>상대 캐릭터의 걷기 애니메이션 발소리 이벤트를 받는 자리 (지금은 소리 없음)</summary>
public class RemoteFootstepRelay : MonoBehaviour
{
    public void FootStep(AnimationEvent e) { }
}
