using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.InputSystem;

/// <summary>
/// 고른 아이템(1~6)을 오른손에 들고 있는 모습. 손전등은 주우면 왼손에 계속 들고 있음 (인벤토리 칸 안 씀).
///  - 1인칭: 카메라 오른쪽 아래에 보이는 손 모델(뷰 모델)
///  - 3인칭(V): 캐릭터 오른손 위치에 붙어서 보임
/// 모양은 주운 아이템을 그대로 복사해서 씀 (ItemPickup 이 주울 때 RegisterTemplate 호출).
/// 달걀을 들고 있으면 좌클릭으로 던짐 (조준점 방향, 거의 일직선).
/// FirstPersonController 가 Awake 에서 자동으로 붙임.
/// </summary>
[DefaultExecutionOrder(100)]   // 플레이어 / 카메라 / 애니메이션이 다 움직인 뒤에 위치 맞춤
public class HeldItem : MonoBehaviour
{
    [Header("1인칭 (카메라 기준 위치: 오른쪽, 아래, 앞)")]
    public Vector3 viewOffset = new Vector3(0.22f, -0.2f, 0.42f);
    public Vector3 viewOffsetLong = new Vector3(0.26f, -0.12f, 0.45f);   // 지팡이처럼 긴 것
    [Header("3인칭 (오른손 기준 위치: 오른쪽, 위, 앞)")]
    public Vector3 handOffset = new Vector3(0.0f, -0.02f, 0.05f);
    [Header("왼손 (손전등)")]
    public Vector3 leftViewOffset = new Vector3(-0.22f, -0.2f, 0.32f);
    public Vector3 leftHandOffset = new Vector3(0.0f, -0.02f, 0.05f);

    [Header("달걀 던지기 (좌클릭)")]
    public float throwSpeed = 16f;
    [Tooltip("작을수록 일직선 (멀리 가야 살짝 떨어짐)")]
    public float throwGravity = 2.5f;
    public float throwCooldown = 0.45f;
    public string throwSoundPath = "Audio/freesound_community-swish-sound-94707";
    [Range(0f, 1f)] public float throwVolume = 0.6f;
    float lastThrow = -10f;
    AudioSource throwSrc;

    static readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();

    FirstPersonController player;
    Transform cam, hand, leftHand;
    string currentId;
    GameObject handObj, viewObj;
    Renderer[] handRenderers;
    string leftId;
    GameObject leftHandObj, leftViewObj;
    Renderer[] leftRenderers;

    /// <summary>1인칭 왼손 손전등 (빛 나오는 위치로 씀)</summary>
    public Transform LeftView => leftViewObj != null && leftViewObj.activeInHierarchy ? leftViewObj.transform : null;

    /// <summary>주운 아이템의 겉모습을 복사해 둠 (아이템 종류마다 한 번)</summary>
    public static void RegisterTemplate(string id, GameObject src)
    {
        if (string.IsNullOrEmpty(id) || src == null) return;
        if (templates.TryGetValue(id, out var old) && old != null) return;
        bool hadGlint = src.GetComponent<ItemGlint>() != null;
        var copy = Instantiate(src);
        copy.name = "HeldTemplate_" + id;
        copy.transform.localScale = src.transform.lossyScale;
        copy.transform.rotation = Quaternion.identity;
        // 불빛(반짝이)은 URP 라이트 데이터가 붙어 있어서 같이 바로 지움 (Light 만 지우면 에러)
        foreach (var l in copy.GetComponentsInChildren<Light>(true))
        {
            if (l.gameObject != copy) { DestroyImmediate(l.gameObject); continue; }
            foreach (var c in l.GetComponents<Component>())
                if (c != null && c.GetType().Name == "UniversalAdditionalLightData") DestroyImmediate(c);
            DestroyImmediate(l);
        }
        // 보이는 것(메쉬)만 남기고 나머지(줍기, 콜라이더 등)는 지움
        foreach (var c in copy.GetComponentsInChildren<Component>(true))
        {
            if (c == null || c is Transform || c is MeshFilter || c is MeshRenderer || c is SkinnedMeshRenderer) continue;
            Destroy(c);
        }
        if (hadGlint)
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.materials)
                    if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
        copy.SetActive(false);
        templates[id] = copy;
    }

    void Awake()
    {
        player = GetComponent<FirstPersonController>();
        var anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.isHuman)
        {
            hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            leftHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        }
        if (player != null && player.cameraRoot != null)
        {
            var c = player.cameraRoot.GetComponentInChildren<Camera>();
            if (c != null) cam = c.transform;
        }
    }

    void Update()
    {
        var mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
        if (currentId != "egg" || Time.time - lastThrow < throwCooldown) return;
        if (Inventory.IsOpen || PauseMenu.IsPaused || player == null || !player.enabled || player.IsDead || HidingSpot.IsHidden(player)) return;
        if (Cursor.lockState != CursorLockMode.Locked || cam == null) return;
        ThrowEgg();
    }

    void ThrowEgg()
    {
        if (!templates.TryGetValue("egg", out var tpl) || tpl == null) return;
        lastThrow = Time.time;

        // 시작 위치: 1인칭이면 손에 보이는 달걀 자리, 3인칭이면 오른손
        Vector3 start = viewObj != null && viewObj.activeInHierarchy ? viewObj.transform.position
                      : handObj != null ? handObj.transform.position : cam.position + cam.forward * 0.4f;
        // 조준점(화면 가운데)이 가리키는 곳을 향해
        Vector3 target = cam.position + cam.forward * 30f;
        foreach (var h in Physics.RaycastAll(cam.position, cam.forward, 30f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if ((h.point - cam.position).sqrMagnitude < (target - cam.position).sqrMagnitude) target = h.point;
        }
        Vector3 dir = (target - start).normalized;
        if (Vector3.Dot(dir, cam.forward) < 0.3f) dir = cam.forward;   // 너무 가까운 벽이면 그냥 앞으로

        var egg = Instantiate(tpl);
        egg.name = "ThrownEgg";
        egg.SetActive(true);
        egg.transform.position = start;
        var p = egg.AddComponent<EggProjectile>();
        p.velocity = dir * throwSpeed;
        p.gravity = throwGravity;
        p.owner = transform;

        Inventory.Instance.Remove("egg");

        if (throwSrc == null)
        {
            throwSrc = gameObject.AddComponent<AudioSource>();
            throwSrc.playOnAwake = false;
            throwSrc.spatialBlend = 0f;
            throwSrc.clip = Resources.Load<AudioClip>(throwSoundPath);
        }
        if (throwSrc.clip != null) { throwSrc.pitch = Random.Range(0.95f, 1.08f); throwSrc.PlayOneShot(throwSrc.clip, throwVolume); }
    }

    void LateUpdate()
    {
        if (cam == null && Camera.main != null) cam = Camera.main.transform;
        UpdateLeft();

        var inv = Inventory.Instance;
        var sel = inv != null ? inv.SelectedItem : null;
        string id = sel != null ? sel.id : null;
        if (id != currentId || (id != null && handObj == null && templates.ContainsKey(id))) Rebuild(id);
        if (handObj == null) return;

        bool hidden = player == null || player.IsDead || HidingSpot.IsHidden(player);
        bool third = player != null && player.IsThirdPerson;

        // 1인칭 손 모델: 1인칭일 때만
        if (viewObj != null) viewObj.SetActive(!hidden && !third);

        // 3인칭 손 위치: 3인칭이면 보이고, 1인칭이면 그림자만 (몸이랑 똑같이)
        handObj.SetActive(!hidden);
        if (!hidden)
        {
            Quaternion yaw = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            Vector3 basePos = hand != null ? hand.position : transform.position + yaw * new Vector3(0.25f, 1.0f, 0.2f);
            handObj.transform.SetPositionAndRotation(basePos + yaw * handOffset, yaw);
            var mode = third ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            foreach (var r in handRenderers) if (r != null && r.shadowCastingMode != mode) r.shadowCastingMode = mode;
        }
    }

    // 왼손: 손전등을 주웠으면 계속 들고 있음
    void UpdateLeft()
    {
        string lid = Flashlight.Owned ? Flashlight.ItemId : null;
        if (lid != leftId || (lid != null && leftHandObj == null && templates.ContainsKey(lid)))
        {
            leftId = lid;
            if (leftHandObj != null) Destroy(leftHandObj);
            if (leftViewObj != null) Destroy(leftViewObj);
            leftHandObj = leftViewObj = null;
            if (lid != null && templates.TryGetValue(lid, out var tpl) && tpl != null)
            {
                leftHandObj = MakeHolder(tpl, lid, false, "HeldItem_LeftHand");
                leftRenderers = leftHandObj.GetComponentsInChildren<Renderer>(true);
                if (cam != null)
                {
                    leftViewObj = MakeHolder(tpl, lid, false, "HeldItem_LeftView");
                    leftViewObj.transform.SetParent(cam, false);
                    leftViewObj.transform.localPosition = leftViewOffset;
                    leftViewObj.transform.localRotation = Quaternion.identity;
                    foreach (var r in leftViewObj.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
        }
        if (leftHandObj == null) return;

        bool hidden = player == null || player.IsDead || HidingSpot.IsHidden(player);
        bool third = player != null && player.IsThirdPerson;
        if (leftViewObj != null) leftViewObj.SetActive(!hidden && !third);
        leftHandObj.SetActive(!hidden);
        if (!hidden)
        {
            Quaternion yaw = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            Vector3 basePos = leftHand != null ? leftHand.position : transform.position + yaw * new Vector3(-0.25f, 1.0f, 0.2f);
            leftHandObj.transform.SetPositionAndRotation(basePos + yaw * leftHandOffset, yaw);
            var mode = third ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            foreach (var r in leftRenderers) if (r != null && r.shadowCastingMode != mode) r.shadowCastingMode = mode;
        }
    }

    void Rebuild(string id)
    {
        currentId = id;
        if (handObj != null) Destroy(handObj);
        if (viewObj != null) Destroy(viewObj);
        handObj = viewObj = null;
        if (id == null || !templates.TryGetValue(id, out var tpl) || tpl == null) return;

        bool isLong = id.StartsWith("cane");
        handObj = MakeHolder(tpl, id, isLong, "HeldItem_Hand");
        handRenderers = handObj.GetComponentsInChildren<Renderer>(true);

        if (cam != null)
        {
            viewObj = MakeHolder(tpl, id, isLong, "HeldItem_View");
            viewObj.transform.SetParent(cam, false);
            viewObj.transform.localPosition = isLong ? viewOffsetLong : viewOffset;
            viewObj.transform.localRotation = Quaternion.identity;
            foreach (var r in viewObj.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    /// <summary>
    /// 잡는 모양 만들기: 가장 긴 쪽이 앞(살짝 위)을 향하게. 지팡이는 아래(바닥) 쪽을 향하게 세우고 윗부분을 잡음.
    /// </summary>
    static GameObject MakeHolder(GameObject tpl, string id, bool isLong, string name)
    {
        var holder = new GameObject(name);
        var m = Instantiate(tpl, holder.transform);
        m.SetActive(true);
        m.transform.localPosition = Vector3.zero;
        m.transform.localRotation = Quaternion.identity;
        m.transform.localScale = tpl.transform.localScale;

        Bounds b = LocalBounds(m, holder.transform);
        Vector3 s = b.size;
        Vector3 longAxis = s.x >= s.y && s.x >= s.z ? Vector3.right : s.y >= s.z ? Vector3.up : Vector3.forward;
        Vector3 dir = isLong ? Quaternion.Euler(70f, 0f, 0f) * Vector3.forward    // 거의 아래로 (지팡이 끝이 바닥 쪽)
                             : Quaternion.Euler(-20f, 0f, 0f) * Vector3.forward;  // 앞쪽 살짝 위로
        Quaternion rot = Quaternion.FromToRotation(longAxis, dir);
        m.transform.localRotation = rot;

        // 앞뒤 방향 맞추기: 넓은 쪽(지팡이 손잡이, 열쇠 고리)은 손 쪽, 손전등만 넓은 쪽(머리)이 앞
        bool wideForward = id == Flashlight.ItemId;
        Vector3 perp = Vector3.Cross(dir, Vector3.up); if (perp.sqrMagnitude < 0.01f) perp = Vector3.right; perp.Normalize();
        if (TryEndSpread(m, holder.transform, dir, out float fwd, out float back))
        {
            if ((fwd > back) != wideForward) m.transform.localRotation = Quaternion.AngleAxis(180f, perp) * m.transform.localRotation;
        }
        else if (FlipWhenUnknown.Contains(id.StartsWith("cane") ? "cane" : id))
            m.transform.localRotation = Quaternion.AngleAxis(180f, perp) * m.transform.localRotation;

        b = LocalBounds(m, holder.transform);
        Vector3 grip = b.center;
        if (isLong) grip = b.center - dir * (Vector3.Dot(b.extents, Abs(dir)) * 0.8f);   // 위쪽 끝 근처를 잡음
        m.transform.localPosition -= grip;

        foreach (var t in holder.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
        holder.AddComponent<FloorLayer>();   // 2층에선 1층 전등 빛 안 받게
        return holder;
    }

    // 메쉬를 읽을 수 없을 때 뒤집어야 하는 아이템 (모델 원래 방향 기준)
    static readonly HashSet<string> FlipWhenUnknown = new HashSet<string> { "cane", "front_key" };

    // dir 쪽 끝 / 반대쪽 끝 30% 구간에서 정점들이 옆으로 얼마나 퍼져 있는지 (넓은 끝 찾기)
    static bool TryEndSpread(GameObject go, Transform space, Vector3 dir, out float fwd, out float back)
    {
        fwd = back = 0f;
        var mfs = go.GetComponentsInChildren<MeshFilter>(true);
        if (mfs.Length == 0) return false;
        foreach (var mf in mfs) if (mf.sharedMesh == null || !mf.sharedMesh.isReadable) return false;
        Bounds b = LocalBounds(go, space);
        float half = Vector3.Dot(b.extents, Abs(dir));
        float c = Vector3.Dot(b.center, dir);
        foreach (var mf in mfs)
        {
            var v = mf.sharedMesh.vertices;
            int step = Mathf.Max(1, v.Length / 3000);
            for (int i = 0; i < v.Length; i += step)
            {
                var p = space.InverseTransformPoint(mf.transform.TransformPoint(v[i]));
                float d = Vector3.Dot(p, dir) - c;
                float side = Vector3.ProjectOnPlane(p - b.center, dir).magnitude;
                if (d > half * 0.4f) fwd = Mathf.Max(fwd, side);
                else if (d < -half * 0.4f) back = Mathf.Max(back, side);
            }
        }
        return true;
    }

    static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

    // holder 기준 좌표로 본 메쉬 범위
    static Bounds LocalBounds(GameObject go, Transform space)
    {
        bool first = true; Bounds b = new Bounds();
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? mb.min.x : mb.max.x, (i & 2) == 0 ? mb.min.y : mb.max.y, (i & 4) == 0 ? mb.min.z : mb.max.z);
                var p = space.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
            }
        }
        foreach (var sm in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var wb = sm.bounds;
            var p = space.InverseTransformPoint(wb.center);
            if (first) { b = new Bounds(p, wb.size); first = false; } else b.Encapsulate(new Bounds(p, wb.size));
        }
        return b;
    }

    void OnDestroy()
    {
        if (handObj != null) Destroy(handObj);
        if (viewObj != null) Destroy(viewObj);
        if (leftHandObj != null) Destroy(leftHandObj);
        if (leftViewObj != null) Destroy(leftViewObj);
    }
}
