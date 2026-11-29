using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 진짜 거울. 거울 모델(액자) 맨 위 오브젝트에 붙이면, 유리 자리에 실제로 방이 비침.
///  - 거울 뒤쪽 대칭 위치에 반사 카메라를 두고, 그 화면(Render Texture)을 유리 판에 띄움
///  - 위에 금 간 무늬 / 얼룩을 겹침 (Resources/Textures/MirrorCracks)
///  - 거울이 화면에 보이고 가까울 때만 반사 카메라가 돌아감 (성능)
/// 이 컴포넌트가 붙은 거울을 복사(Ctrl+D)해서 여러 곳에 걸면 됨.
/// 유리 판 크기 / 위치가 액자와 안 맞으면 Glass Size / Surface Offset 조절.
/// </summary>
[DefaultExecutionOrder(1000)]
public class MirrorReflection : MonoBehaviour
{
    [Tooltip("액자 크기 대비 유리 판 크기 (가로, 세로)")]
    public Vector2 glassSize = new Vector2(0.8f, 0.8f);
    [Tooltip("유리 판을 앞(+) / 뒤(-)로 (m)")]
    public float surfaceOffset = 0f;
    [Tooltip("반사 화질 (화면 대비, 0.5 = 절반)")]
    [Range(0.25f, 1f)] public float quality = 0.5f;
    [Tooltip("이 거리(m)보다 멀면 반사 끔")]
    public float maxDistance = 15f;
    public Color tint = new Color(0.78f, 0.76f, 0.72f, 1f);

    const int MirrorLayer = 4;   // "Water" 레이어: 반사 카메라에는 안 찍힘 (거울 속 거울 방지)

    Camera reflCam;
    RenderTexture rt;
    Renderer glass;
    Vector3 normal;   // 거울 앞쪽 (월드)
    Material mat;

    // 1인칭에서는 내 몸이 '그림자만' 상태라 안 보임 → 거울 카메라가 찍는 동안만 보이게
    readonly List<Renderer> body = new List<Renderer>();
    readonly List<ShadowCastingMode> bodyModes = new List<ShadowCastingMode>();

    void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += OnBegin;
        RenderPipelineManager.endCameraRendering += OnEnd;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBegin;
        RenderPipelineManager.endCameraRendering -= OnEnd;
    }

    void OnBegin(ScriptableRenderContext ctx, Camera c)
    {
        if (c != reflCam) return;
        body.Clear(); bodyModes.Clear();
        HeldItem.SetMirrorView(true);   // 1인칭용 손전등/망치는 숨기고 손에 든 걸 보이게
        var player = FindFirstObjectByType<FirstPersonController>();
        if (player == null) return;
        foreach (var r in player.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (r.shadowCastingMode != ShadowCastingMode.ShadowsOnly) continue;
            body.Add(r); bodyModes.Add(r.shadowCastingMode);
            r.shadowCastingMode = ShadowCastingMode.On;
        }
    }

    void OnEnd(ScriptableRenderContext ctx, Camera c)
    {
        if (c != reflCam) return;
        for (int i = 0; i < body.Count; i++) if (body[i] != null) body[i].shadowCastingMode = bodyModes[i];
        HeldItem.SetMirrorView(false);
        body.Clear(); bodyModes.Clear();
    }

    void Start()
    {
        BuildGlass();
        var go = new GameObject("MirrorCamera");
        go.transform.SetParent(transform, false);
        reflCam = go.AddComponent<Camera>();
        reflCam.enabled = false;
        reflCam.cullingMask = ~(1 << MirrorLayer);
        reflCam.depth = -10;
    }

    void BuildGlass()
    {
        // 액자 전체 크기
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);

        // 가장 얇은 축 = 거울 면의 수직 방향
        Vector3 axis = b.size.x <= b.size.z ? Vector3.right : Vector3.forward;
        if (b.size.y < Mathf.Min(b.size.x, b.size.z)) axis = Vector3.up;
        // 앞쪽 = 더 트인 쪽 (뒤는 벽)
        float Free(Vector3 d) => Physics.Raycast(b.center + d * (Mathf.Abs(Vector3.Dot(b.extents, d)) + 0.02f), d, out RaycastHit h, 5f, ~0, QueryTriggerInteraction.Ignore) ? h.distance : 5f;
        normal = Free(axis) >= Free(-axis) ? axis : -axis;

        Vector3 up = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > 0.9f ? Vector3.forward : Vector3.up;
        Vector3 right = Vector3.Cross(up, normal).normalized;
        float w = Mathf.Abs(Vector3.Dot(b.size, new Vector3(Mathf.Abs(right.x), Mathf.Abs(right.y), Mathf.Abs(right.z)))) * glassSize.x;
        float h2 = Mathf.Abs(Vector3.Dot(b.size, new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z)))) * glassSize.y;
        float halfThick = Mathf.Abs(Vector3.Dot(b.extents, normal));

        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = "MirrorGlass";
        Destroy(q.GetComponent<Collider>());
        q.layer = MirrorLayer;
        q.transform.SetParent(transform, true);
        q.transform.position = b.center + normal * (halfThick * 0.6f + surfaceOffset);
        q.transform.rotation = Quaternion.LookRotation(-normal, up);   // 쿼드 앞면이 normal 쪽을 보게
        q.transform.localScale = Vector3.one;
        q.transform.localScale = new Vector3(w / q.transform.lossyScale.x, h2 / q.transform.lossyScale.y, 1f / q.transform.lossyScale.z);

        var shader = Shader.Find("Grandma/MirrorReflection");
        mat = new Material(shader);
        mat.SetTexture("_CrackTex", Resources.Load<Texture2D>("Textures/MirrorCracks"));
        mat.SetColor("_Tint", tint);
        glass = q.GetComponent<Renderer>();
        glass.sharedMaterial = mat;
        glass.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void LateUpdate()
    {
        var cam = Camera.main;
        if (cam == null || glass == null || reflCam == null) return;
        Vector3 p = glass.transform.position;
        bool show = glass.isVisible && (cam.transform.position - p).sqrMagnitude < maxDistance * maxDistance
                    && Vector3.Dot(cam.transform.position - p, normal) > 0f;   // 앞에서 볼 때만
        reflCam.enabled = show;
        if (!show) return;

        EnsureRT(cam);

        // 메인 카메라를 거울 면에 대칭
        Vector3 cp = cam.transform.position;
        Vector3 rp = cp - 2f * Vector3.Dot(cp - p, normal) * normal;
        Vector3 f = Vector3.Reflect(cam.transform.forward, normal);
        Vector3 u = Vector3.Reflect(cam.transform.up, normal);
        reflCam.transform.SetPositionAndRotation(rp, Quaternion.LookRotation(f, u));

        reflCam.fieldOfView = cam.fieldOfView;
        reflCam.aspect = cam.aspect;
        reflCam.nearClipPlane = cam.nearClipPlane;
        reflCam.farClipPlane = cam.farClipPlane;
        reflCam.ResetProjectionMatrix();
        // 거울 뒤(벽 속)는 안 찍히게 거울 면에서 자름
        Vector4 plane = CameraSpacePlane(reflCam, p, normal);
        reflCam.projectionMatrix = reflCam.CalculateObliqueMatrix(plane);
    }

    void EnsureRT(Camera cam)
    {
        int w = Mathf.Max(64, (int)(cam.pixelWidth * quality));
        int h = Mathf.Max(64, (int)(cam.pixelHeight * quality));
        if (rt != null && rt.width == w && rt.height == h) return;
        if (rt != null) { reflCam.targetTexture = null; rt.Release(); Destroy(rt); }
        rt = new RenderTexture(w, h, 24) { name = "MirrorRT" };
        reflCam.targetTexture = rt;
        mat.SetTexture("_ReflectionTex", rt);
    }

    static Vector4 CameraSpacePlane(Camera c, Vector3 pos, Vector3 n)
    {
        Matrix4x4 m = c.worldToCameraMatrix;
        Vector3 cpos = m.MultiplyPoint(pos + n * 0.01f);
        Vector3 cn = m.MultiplyVector(n).normalized;
        return new Vector4(cn.x, cn.y, cn.z, -Vector3.Dot(cpos, cn));
    }

    void OnDestroy()
    {
        if (rt != null) { rt.Release(); Destroy(rt); }
        if (mat != null) Destroy(mat);
    }
}
