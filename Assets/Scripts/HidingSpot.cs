using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

/// <summary>
/// 숨을 수 있는 곳 (장롱 안 / 침대 밑 / 식탁 밑). 장롱·침대·식탁 오브젝트에 붙이면 됨.
/// 플레이어가 E 로 들어가고 나옴 (DoorInteractor 가 처리).
/// 화난 할머니가 놓친 플레이어를 찾을 때 근처 숨는 곳을 랜덤으로 열어봄.
/// </summary>
public class HidingSpot : MonoBehaviour
{
    public enum Kind { Wardrobe, UnderBed, UnderTable }
    public Kind kind = Kind.Wardrobe;
    /// <summary>엎드려서 기어 들어가는 곳 (침대 밑, 식탁 밑)</summary>
    public bool IsLow => kind != Kind.Wardrobe;

    [Tooltip("숨었을 때 카메라 위치 (비우면 자동)")]
    public Transform hidePoint;
    [Tooltip("할머니가 서서 확인하는 위치 / 나올 때 위치 (비우면 자동)")]
    public Transform searchPoint;
    [Tooltip("장롱 문 (있으면 할머니가 확인할 때 열어봄)")]
    public Door[] doors = new Door[0];

    public static readonly List<HidingSpot> All = new List<HidingSpot>();
    public FirstPersonController Occupant { get; private set; }
    public Vector3 SearchPosition => searchPoint != null ? searchPoint.position : autoSearch;
    public Vector3 Center { get; private set; }

    Vector3 autoSearch, autoHide;
    Vector3 outward = Vector3.forward;

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); if (Occupant != null) ExitImmediate(); }

    [Tooltip("들어가는 방향(방 쪽)을 직접 정하고 싶으면 체크하고 아래 방향을 지정 (월드 기준)")]
    public bool overrideOutward;
    public Vector3 outwardOverride = Vector3.forward;

    readonly List<Vector3> samplePts = new List<Vector3>();

    void Start()
    {
        var rs = GetComponentsInChildren<Renderer>();
        Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(transform.position, Vector3.one);
        foreach (var r in rs) b.Encapsulate(r.bounds);
        Center = b.center;
        CollectSamplePoints();
        float floorY = b.min.y;

        // ---- 앞쪽(들어가는 쪽) 정하기. 가구를 아무 각도로 돌려 놔도 모델 기준으로 계산
        if (overrideOutward && outwardOverride.sqrMagnitude > 0.01f)
            outward = Vector3.ProjectOnPlane(outwardOverride, Vector3.up).normalized;
        else if (kind == Kind.Wardrobe && doors.Length > 0)
        {
            // 장롱: 몸통 중심 → 문짝 중심 방향이 정면
            Vector3 dc = Vector3.zero; int n = 0;
            foreach (var d in doors)
                if (d != null) foreach (var r in d.GetComponentsInChildren<Renderer>()) { dc += r.bounds.center; n++; }
            if (n > 0) outward = Vector3.ProjectOnPlane(dc / n - b.center, Vector3.up).normalized;
        }
        else
        {
            // 침대(또는 문 없는 장롱): 모델의 두 수평 축 중 짧은 축 = 옆면. 옆면 둘 중 더 트인 쪽
            var axes = HorizontalAxes();
            Vector3 side = Extent(axes[0]) < Extent(axes[1]) ? axes[0] : axes[1];
            if (kind == Kind.Wardrobe) side = Extent(axes[0]) < Extent(axes[1]) ? axes[0] : axes[1];
            float d1 = FreeDistance(b.center, side, floorY), d2 = FreeDistance(b.center, -side, floorY);
            outward = d1 >= d2 ? side : -side;
            if (IsLow) bedSide = side;
        }
        if (outward.sqrMagnitude < 0.01f) outward = Vector3.forward;

        this.floorY = floorY;
        UpdateSearchPoint();

        if (kind == Kind.Wardrobe)
            autoHide = new Vector3(b.center.x, Mathf.Min(floorY + 1.45f, b.max.y - 0.15f), b.center.z);
        else if (kind == Kind.UnderTable)   // 식탁 밑: 쪼그려 앉은 눈높이 (상판에 머리가 안 닿게)
            autoHide = new Vector3(b.center.x, Mathf.Clamp(b.max.y - 0.3f, floorY + 0.25f, floorY + 0.5f), b.center.z);
        else
            autoHide = new Vector3(b.center.x, floorY + 0.18f, b.center.z);
    }

    Vector3 bedSide;   // 침대 옆면 방향 (양쪽 중 가까운 쪽으로 들어감)
    float floorY;

    void UpdateSearchPoint()
    {
        Vector3 p = new Vector3(Center.x, floorY, Center.z) + outward * (Extent(outward) + 0.55f);
        autoSearch = NavMesh.SamplePosition(p, out NavMeshHit hit, 0.8f, NavMesh.AllAreas) ? hit.position : p;
    }

    bool SideReachable(Vector3 dir)
    {
        Vector3 p = new Vector3(Center.x, floorY, Center.z) + dir * (Extent(dir) + 0.55f);
        return NavMesh.SamplePosition(p, out NavMeshHit hit, 0.5f, NavMesh.AllAreas);
    }

    // 침대: 플레이어가 서 있는 쪽 옆면으로 들어가기 (그쪽이 막혀 있으면 반대쪽)
    void PickBedSide(Vector3 playerPos)
    {
        if (!IsLow || overrideOutward || bedSide.sqrMagnitude < 0.01f) return;
        Vector3 near = Vector3.Dot(playerPos - Center, bedSide) >= 0f ? bedSide : -bedSide;
        outward = SideReachable(near) || !SideReachable(-near) ? near : -near;
        UpdateSearchPoint();
    }

    // 모델 정점 일부를 월드 좌표로 모아둠 (회전된 가구의 실제 크기 계산용)
    void CollectSamplePoints()
    {
        samplePts.Clear();
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            var m = mf.sharedMesh;
            if (m == null || !m.isReadable) { var r = mf.GetComponent<Renderer>(); if (r != null) AddBoundsCorners(r.bounds); continue; }
            var v = m.vertices;
            int step = Mathf.Max(1, v.Length / 800);
            for (int i = 0; i < v.Length; i += step) samplePts.Add(mf.transform.TransformPoint(v[i]));
        }
        if (samplePts.Count == 0) foreach (var r in GetComponentsInChildren<Renderer>()) AddBoundsCorners(r.bounds);
    }

    void AddBoundsCorners(Bounds b)
    {
        for (int i = 0; i < 8; i++)
            samplePts.Add(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
    }

    // 중심에서 dir 방향으로 가구가 얼마나 뻗어 있는지
    float Extent(Vector3 dir)
    {
        float m = 0f;
        foreach (var v in samplePts) m = Mathf.Max(m, Vector3.Dot(v - Center, dir));
        return m;
    }

    // 모델의 수평 방향 축 두 개 (모델 자식의 회전을 따름)
    Vector3[] HorizontalAxes()
    {
        var t = transform.Find("Model") != null ? transform.Find("Model") : transform;
        var list = new List<Vector3>();
        foreach (var a in new[] { t.right, t.up, t.forward })
        {
            var h = Vector3.ProjectOnPlane(a, Vector3.up);
            if (h.magnitude > 0.7f) list.Add(h.normalized);
        }
        if (list.Count < 2) { var f = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized; if (f.sqrMagnitude < 0.01f) f = Vector3.forward; list = new List<Vector3> { f, Vector3.Cross(Vector3.up, f) }; }
        return new[] { list[0], list[1] };
    }

    // 가구 옆면에서 바깥으로 얼마나 비어 있는지 (벽까지 거리)
    float FreeDistance(Vector3 center, Vector3 dir, float floorY)
    {
        Vector3 o = new Vector3(center.x, floorY + 0.4f, center.z);
        float start = Extent(dir), dist = 4f;
        foreach (var h in Physics.RaycastAll(o, dir, start + 4f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.collider.GetComponentInParent<FirstPersonController>() != null) continue;
            dist = Mathf.Min(dist, h.distance - start);
        }
        return dist;
    }

    public static bool IsHidden(FirstPersonController p)
    {
        foreach (var s in All) if (s.Occupant == p) return true;
        return false;
    }

    public static HidingSpot Find(FirstPersonController p)
    {
        foreach (var s in All) if (s.Occupant == p) return s;
        return null;
    }

    /// <summary>할머니가 확인할 숨는 곳 하나 고르기 (가까운 곳 위주로 랜덤)</summary>
    public static HidingSpot PickNear(Vector3 pos, float radius, HidingSpot exclude)
    {
        var list = new List<HidingSpot>();
        foreach (var s in All)
            if (s != exclude && Vector3.Distance(pos, s.SearchPosition) < radius) list.Add(s);
        return list.Count > 0 ? list[Random.Range(0, list.Count)] : null;
    }

    // ---------------------------------------------------------------- 들어가기 / 나오기 (카메라 연출)
    /// <summary>들어가거나 나오는 연출 중 (이때는 E 입력 막음)</summary>
    public bool Busy { get; private set; }
    /// <summary>연출 중인 숨는 곳이 하나라도 있으면 true → 할머니가 멈춤</summary>
    public static bool AnyBusy { get { foreach (var s in All) if (s.Busy) return true; return false; } }

    [Header("숨었을 때 둘러보기 (좌우 / 위아래 최대 각도)")]
    public float bedLookYaw = 60f;
    public float bedLookPitch = 12f;
    public float wardrobeLookYaw = 25f;
    public float wardrobeLookPitch = 10f;

    float lookYaw, lookPitch;
    Vector3 camLocal;   // 플레이어 루트 기준 카메라 루트 위치

    public void Enter(FirstPersonController p)
    {
        if (Occupant != null || Busy || p == null) return;
        PickBedSide(p.transform.position);
        StartCoroutine(EnterRoutine(p));
    }

    public void Exit()
    {
        if (Occupant == null || Busy) return;
        StartCoroutine(ExitRoutine());
    }

    /// <summary>할머니에게 들켰을 때: 연출 없이 바로 밖으로</summary>
    public void ExitImmediate()
    {
        StopAllCoroutines();
        Busy = false;
        var p = Occupant;
        Occupant = null;
        if (p == null) return;
        HideOverlay();
        SetOwnRenderers(true);
        SetPose(p, SearchPosition + Vector3.up * camLocal.y, Yaw(outward), 0f);
        Release(p);
    }

    IEnumerator EnterRoutine(FirstPersonController p)
    {
        Busy = true;
        Occupant = p;   // 들어가는 순간부터 안 보이고 안 들림
        p.enabled = false;
        var cc = p.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        SetBodyRenderers(p, false);
        camLocal = p.cameraRoot != null ? p.transform.InverseTransformPoint(p.cameraRoot.position) : Vector3.up * 1.5f;
        ResetCameraOffset(p);
        if (GrandmaAI.Instance != null && !DevConsole.IgnoreMe) GrandmaAI.Instance.OnPlayerHid(this);

        float eye = camLocal.y;
        Vector3 front = SearchPosition;
        float inYaw = Yaw(-outward), outYaw = Yaw(outward);
        Vector3 hide = hidePoint != null ? hidePoint.position : autoHide;

        if (kind == Kind.Wardrobe)
        {
            yield return MoveTo(p, front + Vector3.up * eye, inYaw, 0f, 0.4f);
            SetDoors(true);
            yield return new WaitForSeconds(0.35f);
            yield return MoveTo(p, hide, inYaw, 0f, 0.5f);
            yield return MoveTo(p, hide, outYaw, 0f, 0.45f);   // 안에서 뒤로 돌기
            SetDoors(false);
            yield return new WaitForSeconds(0.3f);
        }
        else
        {
            yield return MoveTo(p, front + Vector3.up * eye, inYaw, 10f, 0.35f);
            yield return MoveTo(p, front + Vector3.up * 0.7f, inYaw, 25f, 0.4f);                       // 쪼그려 앉기
            yield return MoveTo(p, front + Vector3.up * 0.22f - outward * 0.15f, inYaw, 0f, 0.35f);   // 엎드리기
            yield return MoveTo(p, hide, inYaw, 0f, 0.75f, crawl: true);                               // 기어 들어가기
            yield return MoveTo(p, hide, outYaw, 0f, 0.45f);                                           // 밖을 보도록 돌기
        }

        if (kind != Kind.UnderTable)   // 식탁 밑은 사방이 트여 있어서 그대로 보이게 둠
        {
            SetOwnRenderers(false);   // 가구 자체는 안 보이게 하고
            ShowOverlay(kind);        // 화면에 문틈 / 침대 틈 그림을 덮어서 숨은 느낌
        }
        lookYaw = lookPitch = 0f;
        Busy = false;
    }

    IEnumerator ExitRoutine()
    {
        Busy = true;
        var p = Occupant;
        float eye = camLocal.y;
        Vector3 front = SearchPosition;
        float outYaw = Yaw(outward);
        HideOverlay();
        SetOwnRenderers(true);

        if (kind == Kind.Wardrobe)
        {
            SetDoors(true);
            yield return new WaitForSeconds(0.3f);
            yield return MoveTo(p, front + Vector3.up * eye, outYaw, 0f, 0.5f);
            SetDoors(false);   // 나온 뒤 문 닫기
            yield return new WaitForSeconds(0.25f);
        }
        else
        {
            yield return MoveTo(p, front + Vector3.up * 0.22f + outward * 0.1f, outYaw, 0f, 0.75f, crawl: true);   // 기어 나오기
            yield return MoveTo(p, front + Vector3.up * 0.7f, outYaw, 15f, 0.4f);
            yield return MoveTo(p, front + Vector3.up * eye, outYaw, 0f, 0.4f);                                  // 일어서기
        }

        Occupant = null;
        Busy = false;
        Release(p);
    }

    void Update()
    {
        // 숨어 있을 때 마우스로 조금 둘러보기 (침대 밑은 넓게, 장롱 안은 문틈 안에서 조금)
        if (Occupant == null || Busy || PauseMenu.IsPaused) return;
        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (mouse == null) return;
        bool bed = IsLow;
        Vector2 d = mouse.delta.ReadValue() * Occupant.mouseSensitivity;
        lookYaw = Mathf.Clamp(lookYaw + d.x, -(bed ? bedLookYaw : wardrobeLookYaw), bed ? bedLookYaw : wardrobeLookYaw);
        lookPitch = Mathf.Clamp(lookPitch - d.y, -(bed ? bedLookPitch : wardrobeLookPitch), bed ? bedLookPitch : wardrobeLookPitch);
        Vector3 hide = hidePoint != null ? hidePoint.position : autoHide;
        SetPose(Occupant, hide, Yaw(outward) + lookYaw, lookPitch);
    }

    IEnumerator MoveTo(FirstPersonController p, Vector3 camPos, float yaw, float pitch, float time, bool crawl = false)
    {
        Vector3 fromPos = p.cameraRoot != null ? p.cameraRoot.position : p.transform.position + Vector3.up * camLocal.y;
        float fromYaw = p.transform.eulerAngles.y;
        float fromPitch = p.cameraRoot != null ? NormalizeAngle(p.cameraRoot.localEulerAngles.x) : 0f;
        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / time);
            Vector3 pos = Vector3.Lerp(fromPos, camPos, k);
            if (crawl) pos.y += Mathf.Abs(Mathf.Sin(k * Mathf.PI * 4f)) * 0.03f;   // 기어갈 때 살짝 들썩
            SetPose(p, pos, Mathf.LerpAngle(fromYaw, yaw, k), Mathf.Lerp(fromPitch, pitch, k));
            yield return null;
        }
        SetPose(p, camPos, yaw, pitch);
    }

    // 카메라(눈) 위치와 방향을 정하면 플레이어 몸을 그에 맞게 옮김
    void SetPose(FirstPersonController p, Vector3 camPos, float yaw, float pitch)
    {
        var rot = Quaternion.Euler(0f, yaw, 0f);
        p.transform.SetPositionAndRotation(camPos - rot * camLocal, rot);
        if (p.cameraRoot != null) p.cameraRoot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    void Release(FirstPersonController p)
    {
        SetBodyRenderers(p, true);
        var cc = p.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = true;
        p.enabled = true;
    }

    // 3인칭이었어도 숨는 동안은 1인칭 시점
    static void ResetCameraOffset(FirstPersonController p)
    {
        if (p.cameraRoot == null) return;
        var cam = p.cameraRoot.GetComponentInChildren<Camera>();
        if (cam != null) cam.transform.localPosition = Vector3.zero;
    }

    static float Yaw(Vector3 dir) => Quaternion.LookRotation(dir, Vector3.up).eulerAngles.y;
    static float NormalizeAngle(float a) => a > 180f ? a - 360f : a;

    // 숨어 있을 때 내 몸이 카메라를 가리지 않게
    static void SetBodyRenderers(FirstPersonController p, bool on)
    {
        foreach (var r in p.GetComponentsInChildren<SkinnedMeshRenderer>()) r.forceRenderingOff = !on;
    }

    /// <summary>할머니가 확인할 때 호출 (장롱 문 열기)</summary>
    public void OpenForSearch()
    {
        // 안에 숨어 있으면: 문틈 화면을 걷고 문짝만 다시 보이게 → 할머니가 문을 여는 게 보임
        if (Occupant != null && kind == Kind.Wardrobe)
        {
            HideOverlay();
            foreach (var d in doors)
                if (d != null) foreach (var r in d.GetComponentsInChildren<Renderer>()) r.forceRenderingOff = false;
        }
        SetDoors(true);
    }
    /// <summary>할머니 확인이 끝나면 다시 닫기</summary>
    public void CloseAfterSearch() { if (Occupant == null) SetDoors(false); }

    public bool HasDoor(Door d) => d != null && System.Array.IndexOf(doors, d) >= 0;

    // 장롱 문은 바깥쪽(방 쪽)으로 열려야 해서, 안쪽(가운데)에서 여는 것처럼 처리
    void SetDoors(bool open)
    {
        foreach (var d in doors)
        {
            if (d == null || d.IsOpen == open) continue;
            // 문짝마다 "바로 뒤(장롱 안쪽)"에서 미는 것처럼 → 두 짝 모두 방 쪽으로 열림
            Vector3 c = d.transform.position;
            var rs = d.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0) { Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); c = b.center; }
            d.Toggle(c - outward * 1f);
        }
    }

    void SetOwnRenderers(bool on)
    {
        foreach (var r in GetComponentsInChildren<Renderer>()) r.forceRenderingOff = !on;
    }

    // ---------------------------------------------------------------- 숨었을 때 화면 연출
    static GameObject overlay;
    static RawImage overlayImage;
    static Texture2D wardrobeTex, bedTex;

    static void ShowOverlay(Kind k)
    {
        if (overlay == null)
        {
            overlay = new GameObject("HideOverlayCanvas", typeof(Canvas));
            var c = overlay.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 50;   // E 안내(100) 보다 아래
            var img = new GameObject("Overlay", typeof(RectTransform), typeof(RawImage));
            img.transform.SetParent(overlay.transform, false);
            var rt = img.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            overlayImage = img.GetComponent<RawImage>();
            overlayImage.raycastTarget = false;
            DontDestroyOnLoad(overlay);
        }
        if (wardrobeTex == null) wardrobeTex = MakeGapTexture(vertical: true);
        if (bedTex == null) bedTex = MakeGapTexture(vertical: false);
        overlayImage.texture = k == Kind.Wardrobe ? wardrobeTex : bedTex;
        overlay.SetActive(true);
    }

    static void HideOverlay()
    {
        if (overlay != null) overlay.SetActive(false);
    }

    /// <summary>
    /// 검은 화면에 틈 하나가 뚫린 그림을 코드로 만듦.
    /// vertical = 장롱 문틈 (가운데 세로 틈), 아니면 침대 밑 (가로로 긴 틈)
    /// </summary>
    static Texture2D MakeGapTexture(bool vertical)
    {
        const int W = 512, H = 288;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[W * H];
        var rnd = new System.Random(7);
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            float u = (x + 0.5f) / W, v = (y + 0.5f) / H;
            float open;   // 0 = 완전히 가림, 1 = 뚫림
            if (vertical)
            {
                // 문 두 짝 사이 틈: 거의 일정한 폭, 위아래 끝만 살짝 좁아지고 가장자리가 부드러움
                float half = 0.04f * Mathf.Clamp01(Mathf.Min(v, 1f - v) / 0.08f + 0.4f);
                float d = Mathf.Abs(u - 0.5f + Mathf.Sin(v * 9f) * 0.002f);
                open = Mathf.Clamp01((half - d) / 0.018f + 0.5f);
            }
            else
            {
                // 침대 밑: 위는 침대 바닥판, 아래는 바닥, 그 사이 가로 틈 (양쪽 끝은 침대 다리)
                float top = 0.62f, bottom = 0.30f;
                float dv = Mathf.Min(top - v, v - bottom);
                open = Mathf.Clamp01(dv / 0.05f + 0.5f);
                float leg = Mathf.Min(u, 1f - u);
                open *= Mathf.Clamp01((leg - 0.06f) / 0.02f);
            }
            // 나뭇결 느낌의 약간 밝은 잡음 + 가장자리 어둡게
            float grain = (float)rnd.NextDouble() * 0.04f;
            float vign = 1f - Mathf.Clamp01(open);
            byte a = (byte)(Mathf.Clamp01(vign * 0.97f) * 255);
            byte g = (byte)(grain * 255);
            px[y * W + x] = new Color32((byte)(g + 6), g, g, a);
        }
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(Application.isPlaying ? (hidePoint != null ? hidePoint.position : autoHide) : transform.position, 0.15f);
        if (Application.isPlaying) { Gizmos.color = Color.yellow; Gizmos.DrawWireSphere(SearchPosition, 0.2f); }
    }
}
