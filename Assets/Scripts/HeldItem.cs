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
    [Tooltip("1인칭 망치 위치: 자루 끝이 화면 아래로 살짝 잘리게 더 아래")]
    public Vector3 viewOffsetHammer = new Vector3(0.24f, -0.27f, 0.45f);
    [Tooltip("1인칭 달걀 / 접시 위치: 손에 쥔 것처럼 아래쪽이 화면 밖으로 살짝 잘리게")]
    public Vector3 viewOffsetSmall = new Vector3(0.23f, -0.235f, 0.44f);
    Vector3 viewBase;   // 지금 든 물건의 1인칭 기본 위치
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

    static readonly System.Collections.Generic.List<HeldItem> all = new System.Collections.Generic.List<HeldItem>();
    void OnEnable() { all.Add(this); }
    void OnDisable() { all.Remove(this); }
    /// <summary>손에 든 것(망치)을 내려치는 모션 (Barricade 가 호출)</summary>
    public static void SwingAll() { foreach (var h in all) if (h != null) h.Swing(); }

    // 거울 카메라가 그릴 때: 들고 있는 물건(1인칭용 / 손에 든 것)은 전부 숨김
    static readonly List<Renderer> mirrorShown = new List<Renderer>();
    static readonly List<Renderer> mirrorHidden = new List<Renderer>();
    public static void SetMirrorView(bool mirror)
    {
        if (mirror)
        {
            mirrorShown.Clear(); mirrorHidden.Clear();
            foreach (var h in all)
            {
                if (h == null) continue;
                foreach (var v in new[] { h.viewObj, h.leftViewObj, h.handObj, h.leftHandObj })   // 거울엔 들고 있는 물건 안 비침
                    if (v != null && v.activeInHierarchy)
                        foreach (var r in v.GetComponentsInChildren<Renderer>())
                            if (r.enabled) { r.enabled = false; mirrorHidden.Add(r); }
            }
        }
        else
        {
            foreach (var r in mirrorHidden) if (r != null) r.enabled = true;
            foreach (var r in mirrorShown) if (r != null) r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            mirrorShown.Clear(); mirrorHidden.Clear();
        }
    }

    Coroutine swing;
    public void Swing()
    {
        if (swing != null) StopCoroutine(swing);
        swing = StartCoroutine(SwingRoutine());
        // 3인칭: 상체만 내려치는 애니메이션 (PlayerAnimator 의 UpperBody 레이어)
        var anim = GetComponentInChildren<Animator>();
        if (anim != null)
        {
            int layer = anim.GetLayerIndex("UpperBody");
            if (layer >= 0) anim.CrossFadeInFixedTime("HammerSwing", 0.08f, layer, 0f);
        }
    }

    // 1인칭: 화면의 망치를 뒤로 들었다가 빠르게 내려치고 돌아옴
    System.Collections.IEnumerator SwingRoutine()
    {
        float Ease(float t) => t * t * (3f - 2f * t);
        Quaternion Rot(float pitch, float roll) => Quaternion.Euler(pitch, 0f, roll);
        float t0 = 0f;
        while (t0 < 1f) { t0 += Time.deltaTime / 0.14f; SetView(Rot(Mathf.Lerp(0f, -55f, Ease(Mathf.Clamp01(t0))), Mathf.Lerp(0f, 10f, t0)), new Vector3(0f, 0.04f * t0, -0.03f * t0)); yield return null; }   // 들기
        t0 = 0f;
        while (t0 < 1f) { t0 += Time.deltaTime / 0.08f; float e = Mathf.Clamp01(t0); SetView(Rot(Mathf.Lerp(-55f, 45f, e * e), Mathf.Lerp(10f, -5f, e)), new Vector3(0f, Mathf.Lerp(0.04f, -0.06f, e), Mathf.Lerp(-0.03f, 0.08f, e))); yield return null; }   // 내려치기
        yield return new WaitForSeconds(0.06f);
        t0 = 0f;
        while (t0 < 1f) { t0 += Time.deltaTime / 0.25f; float e = Ease(Mathf.Clamp01(t0)); SetView(Rot(Mathf.Lerp(45f, 0f, e), Mathf.Lerp(-5f, 0f, e)), Vector3.Lerp(new Vector3(0f, -0.06f, 0.08f), Vector3.zero, e)); yield return null; }   // 돌아오기
        SetView(Quaternion.identity, Vector3.zero);
        swing = null;
    }

    void SetView(Quaternion rot, Vector3 offset)
    {
        if (viewObj == null) return;
        viewObj.transform.localRotation = rot;
        viewObj.transform.localPosition = viewBase + offset;
    }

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
    /// <summary>멀티: 상대가 던진 달걀 / 접시를 내 화면에 보여 줌 (할머니 판정은 던진 사람 쪽이 함)</summary>
    public static void SpawnCosmeticThrow(bool plate, Vector3 start, Vector3 velocity)
    {
        string id = plate ? PlateProjectile.ItemId : "egg";
        if (!templates.TryGetValue(id, out var tpl) || tpl == null) return;
        var go = Instantiate(tpl);
        go.name = plate ? "RemotePlate" : "RemoteEgg";
        go.SetActive(true);
        go.transform.position = start;
        if (plate)
        {
            go.transform.rotation = Quaternion.identity;
            var p = go.AddComponent<PlateProjectile>();
            p.velocity = velocity; p.cosmetic = true;
        }
        else
        {
            var p = go.AddComponent<EggProjectile>();
            p.velocity = velocity; p.cosmetic = true;
            p.gravity = FindFirstObjectByType<HeldItem>() is HeldItem h ? h.throwGravity : 2.5f;
        }
    }

    /// <summary>멀티: 친구 캐릭터 손에 들려 줄 모양 (내 3인칭 손과 같은 잡는 모양). 모양을 모르면 null</summary>
    public static GameObject MakeRemoteHolder(string id, bool left)
    {
        if (string.IsNullOrEmpty(id) || !templates.TryGetValue(id, out var tpl) || tpl == null) return null;
        return MakeHolder(tpl, id, id.StartsWith("cane"), left ? "RemoteHeld_Left" : "HeldItem_Hand");
    }

    /// <summary>주울 때 복사해 둔 모양 (가방에서 내려놓을 때 씀)</summary>
    public static GameObject GetTemplate(string id) => id != null && templates.TryGetValue(id, out var t) ? t : null;

    public static void RegisterTemplate(string id, GameObject src)
    {
        if (string.IsNullOrEmpty(id) || src == null) return;
        if (templates.TryGetValue(id, out var old) && old != null) return;
        bool hadGlint = src.GetComponent<ItemGlint>() != null;
        var copy = Instantiate(src);
        copy.name = "HeldTemplate_" + id;
        // 조준 테두리(ItemOutline)가 붙은 채로 복사됐으면 지움 (손에 든 아이템엔 테두리 X)
        foreach (var t in copy.GetComponentsInChildren<Transform>(true))
            if (t != null && t != copy.transform && t.name == "ItemOutlinePart") DestroyImmediate(t.gameObject);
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
        // 곰덫: 손에 들고 R → 앞으로 툭 던져서 설치
        if (DevConsole.IsOpen) return;
        var kb = Keyboard.current;
        if (kb != null && kb.rKey.wasPressedThisFrame && currentId == BearTrap.ItemId && CanUseHand()) ThrowTrap();

        var mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
        if ((currentId != "egg" && currentId != PlateProjectile.ItemId) || Time.time - lastThrow < throwCooldown) return;
        if (Inventory.IsOpen || PauseMenu.IsPaused || player == null || !player.enabled || player.IsDead || HidingSpot.IsHidden(player)) return;
        if (Cursor.lockState != CursorLockMode.Locked || cam == null) return;
        if (currentId == PlateProjectile.ItemId) ThrowPlate(); else ThrowEgg();
    }

    void ThrowPlate()
    {
        if (!templates.TryGetValue(PlateProjectile.ItemId, out var tpl) || tpl == null) return;
        lastThrow = Time.time;
        Vector3 start = viewObj != null && viewObj.activeInHierarchy ? viewObj.transform.position
                      : handObj != null ? handObj.transform.position : cam.position + cam.forward * 0.4f;
        Vector3 target = cam.position + cam.forward * 30f;
        foreach (var h in Physics.RaycastAll(cam.position, cam.forward, 30f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if ((h.point - cam.position).sqrMagnitude < (target - cam.position).sqrMagnitude) target = h.point;
        }
        Vector3 dir = (target - start).normalized;
        if (Vector3.Dot(dir, cam.forward) < 0.3f) dir = cam.forward;

        var plate = Instantiate(tpl);
        plate.name = "ThrownPlate";
        plate.SetActive(true);
        plate.transform.position = start;
        plate.transform.rotation = Quaternion.identity;   // 납작하게 (원반)
        var p = plate.AddComponent<PlateProjectile>();
        p.velocity = dir * 12f + Vector3.up * 1.5f;
        p.owner = transform;
        WorldSync.Thrown(WorldSync.ThrowKind.Plate, start, p.velocity, null);   // 멀티: 상대 화면에도 날아감
        Inventory.Instance.Remove(PlateProjectile.ItemId);
        PlaySwish();
    }

    bool CanUseHand()
    {
        if (Inventory.IsOpen || PauseMenu.IsPaused || player == null || !player.enabled || player.IsDead || HidingSpot.IsHidden(player)) return false;
        return Cursor.lockState == CursorLockMode.Locked && cam != null;
    }

    void ThrowTrap()
    {
        if (Time.time - lastThrow < throwCooldown) return;
        lastThrow = Time.time;
        Vector3 start = viewObj != null && viewObj.activeInHierarchy ? viewObj.transform.position
                      : handObj != null ? handObj.transform.position : cam.position + cam.forward * 0.4f;
        // 조준점이 가리키는 바닥에 떨어지게 (너무 멀면 6m 까지, 벽을 보고 있으면 벽 앞 바닥)
        Vector3 aim = cam.position + cam.forward * 6f;
        bool got = false; RaycastHit best = default;
        foreach (var h in Physics.RaycastAll(cam.position, cam.forward, 8f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (!got || h.distance < best.distance) { best = h; got = true; }
        }
        if (got) aim = best.normal.y > 0.6f ? best.point : best.point + best.normal * 0.25f;
        Vector3 flatDir = Vector3.ProjectOnPlane(aim - transform.position, Vector3.up);
        if (flatDir.magnitude > 6f) aim = transform.position + flatDir.normalized * 6f + Vector3.up * (aim.y - transform.position.y);
        if (flatDir.magnitude < 0.6f) aim = transform.position + Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized * 0.6f + Vector3.up * 0.5f;
        if (!(got && best.normal.y > 0.6f) && Physics.Raycast(aim + Vector3.up * 0.3f, Vector3.down, out RaycastHit floor, 6f, ~0, QueryTriggerInteraction.Ignore))
            aim = floor.point;   // 벽 / 허공을 보고 있으면 그 아래 바닥
        Vector3 vel = BearTrap.VelocityTo(start, aim);
        var trap = BearTrap.Throw(start, vel, transform);
        if (trap == null) return;
        WorldSync.Thrown(WorldSync.ThrowKind.Trap, start, vel, trap);   // 멀티: 상대 화면에도 덫
        Inventory.Instance.Remove(BearTrap.ItemId);
        PlaySwish();
    }

    void PlaySwish()
    {
        if (throwSrc == null)
        {
            throwSrc = gameObject.AddComponent<AudioSource>();
            throwSrc.playOnAwake = false;
            throwSrc.spatialBlend = 0f;
            throwSrc.clip = Resources.Load<AudioClip>(throwSoundPath);
        }
        if (throwSrc.clip != null) { throwSrc.pitch = Random.Range(0.8f, 0.9f); throwSrc.PlayOneShot(throwSrc.clip, throwVolume); }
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
        WorldSync.Thrown(WorldSync.ThrowKind.Egg, start, p.velocity, null);   // 멀티: 상대 화면에도 날아감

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
                    SelfLight(leftViewObj);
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
        if (swing != null) { StopCoroutine(swing); swing = null; }
        handObj = MakeHolder(tpl, id, isLong, "HeldItem_Hand");
        handRenderers = handObj.GetComponentsInChildren<Renderer>(true);

        if (cam != null)
        {
            viewObj = MakeHolder(tpl, id, isLong, "HeldItem_View");
            viewObj.transform.SetParent(cam, false);
            viewBase = isLong ? viewOffsetLong
                     : id == Barricade.HammerId ? viewOffsetHammer
                     : id == "egg" || id == PlateProjectile.ItemId ? viewOffsetSmall
                     : viewOffset;
            viewObj.transform.localPosition = viewBase;
            viewObj.transform.localRotation = Quaternion.identity;
            foreach (var r in viewObj.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
            SelfLight(viewObj);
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
        bool isHammer = id == Barricade.HammerId;
        Vector3 dir = isLong ? new Vector3(0.25f, -0.7f, -0.67f).normalized       // 지팡이: 머리는 손(앞쪽), 막대는 뒤쪽 아래로 대각선
                    : isHammer ? Quaternion.Euler(-65f, 0f, 0f) * Vector3.forward // 망치는 거의 똑바로 세워서 (아주 살짝만 앞으로 기울임)
                             : Quaternion.Euler(-20f, 0f, 0f) * Vector3.forward;  // 앞쪽 살짝 위로
        Quaternion rot = Quaternion.FromToRotation(longAxis, dir);
        m.transform.localRotation = rot;

        // 앞뒤 방향 맞추기: 넓은 쪽(지팡이 손잡이, 열쇠 고리)은 손 쪽, 손전등만 넓은 쪽(머리)이 앞
        bool wideForward = id == Flashlight.ItemId || isHammer;   // 망치도 머리(넓은 쪽)가 앞 / 지팡이 머리는 손 쪽
        Vector3 perp = Vector3.Cross(dir, Vector3.up); if (perp.sqrMagnitude < 0.01f) perp = Vector3.right; perp.Normalize();
        if (TryEndSpread(m, holder.transform, dir, out float fwd, out float back))
        {
            if ((fwd > back) != wideForward) m.transform.localRotation = Quaternion.AngleAxis(180f, perp) * m.transform.localRotation;
        }
        else if (FlipWhenUnknown.Contains(id.StartsWith("cane") ? "cane" : id))
            m.transform.localRotation = Quaternion.AngleAxis(180f, perp) * m.transform.localRotation;

        // 망치: 머리(가로로 긴 쪽)가 앞뒤로 오게 자루 축으로 돌림 → 치는 면이 앞을 봄
        if (isHammer && TryHeadAxis(m, holder.transform, dir, out Vector3 headAxis))
        {
            Vector3 want = Vector3.ProjectOnPlane(Vector3.forward, dir).normalized;
            float ang = Vector3.SignedAngle(headAxis, want, dir);
            m.transform.localRotation = Quaternion.AngleAxis(ang, dir) * m.transform.localRotation;
        }

        b = LocalBounds(m, holder.transform);
        Vector3 grip = b.center;
        // 지팡이: 1인칭은 머리(손잡이) 근처, 3인칭 손은 그보다 조금 아래쪽 막대를 잡음 (너무 앞을 잡아 보이지 않게)
        if (isLong) grip = b.center - dir * (Vector3.Dot(b.extents, Abs(dir)) * (name == "HeldItem_Hand" ? 0.5f : 0.8f));
        if (isHammer) grip = b.center - dir * (Vector3.Dot(b.extents, Abs(dir)) * 0.3f); // 자루 가운데쯤을 짧게 잡음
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

    // 머리 쪽(dir 끝 30%) 정점들이 가장 길게 퍼진 방향 (망치 머리 가로축)
    static bool TryHeadAxis(GameObject go, Transform space, Vector3 dir, out Vector3 axis)
    {
        axis = Vector3.zero;
        var mfs = go.GetComponentsInChildren<MeshFilter>(true);
        if (mfs.Length == 0) return false;
        foreach (var mf in mfs) if (mf.sharedMesh == null || !mf.sharedMesh.isReadable) return false;
        Bounds b = LocalBounds(go, space);
        float half = Vector3.Dot(b.extents, Abs(dir));
        float c = Vector3.Dot(b.center, dir);
        var pts = new List<Vector3>();
        foreach (var mf in mfs)
        {
            var v = mf.sharedMesh.vertices;
            int step = Mathf.Max(1, v.Length / 3000);
            for (int i = 0; i < v.Length; i += step)
            {
                var p = space.InverseTransformPoint(mf.transform.TransformPoint(v[i]));
                if (Vector3.Dot(p, dir) - c > half * 0.4f) pts.Add(Vector3.ProjectOnPlane(p, dir));
            }
        }
        if (pts.Count < 4) return false;
        // 가장 먼 두 점 방향
        Vector3 a0 = pts[0], far1 = a0, far2 = a0; float d = -1f;
        foreach (var p in pts) { float q = (p - a0).sqrMagnitude; if (q > d) { d = q; far1 = p; } }
        d = -1f;
        foreach (var p in pts) { float q = (p - far1).sqrMagnitude; if (q > d) { d = q; far2 = p; } }
        axis = (far2 - far1);
        if (axis.sqrMagnitude < 1e-6f) return false;
        axis.Normalize();
        return true;
    }

    // 1인칭에서 손에 든 물건이 손전등 빛 밖이라 새까맣게 보이는 것 → 은은하게 스스로 보이게
    static void SelfLight(GameObject go, float amount = 0.35f)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.materials;   // 복사본 (원본 머티리얼은 안 바뀜)
            foreach (var m in mats)
            {
                if (m == null || !m.HasProperty("_EmissionColor")) continue;
                Texture tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                Color baseCol = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                if (m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", tex);
                m.SetColor("_EmissionColor", baseCol * amount);
            }
            r.materials = mats;
        }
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
