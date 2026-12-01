using UnityEngine;

/// <summary>
/// 던진 달걀. 거의 일직선으로 날아가고 멀리 가면 살짝 떨어짐.
/// 할머니 얼굴에 맞으면 할머니가 잠깐 멈춤, 몸에 맞으면 알아챔. 벽/바닥에 맞으면 깨져서 얼룩만 잠깐 남음.
/// HeldItem 이 좌클릭할 때 만듦.
/// </summary>
public class EggProjectile : MonoBehaviour
{
    public Vector3 velocity;
    public float gravity = 2.5f;
    public Transform owner;
    /// <summary>멀티: 상대가 던진 걸 보여 주기만 함 (할머니에게 맞아도 판정은 던진 쪽이 함)</summary>
    public bool cosmetic;
    [Tooltip("할머니 몸 두께 (이 거리 안으로 지나가면 맞음)")]
    public float hitRadius = 0.33f;
    [Tooltip("맞은 높이가 얼굴 중심에서 이만큼 아래까지면 얼굴로 침 (m)")]
    public float headBand = 0.22f;

    Vector3 spinAxis;
    float life;
    const float Radius = 0.03f;

    void Start() { spinAxis = Random.onUnitSphere; }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        life += dt;
        if (life > 4f) { Destroy(gameObject); return; }

        velocity += Vector3.down * gravity * dt;
        Vector3 from = transform.position;
        Vector3 step = velocity * dt;
        Vector3 to = from + step;

        // 할머니: 발~정수리를 잇는 기둥에 닿았는지 보고, 닿은 높이로 얼굴/몸 구분
        var gm = GrandmaAI.Instance;
        if (gm != null)
        {
            // 머리 뼈는 목 쪽에 있어서 살짝 위가 얼굴 중심
            Vector3 face = (gm.Head != null ? gm.Head.position : gm.transform.position + Vector3.up * 1.45f) + Vector3.up * 0.08f;
            Vector3 feet = gm.transform.position + Vector3.up * 0.1f;
            Vector3 top = face + Vector3.up * 0.14f;
            float best = float.MaxValue; Vector3 hitAt = to;
            for (int i = 0; i <= 8; i++)
            {
                Vector3 e = Vector3.Lerp(from, to, i / 8f);
                float d = SegmentPointDistance(feet, top, e);
                if (d < best) { best = d; hitAt = e; }
            }
            if (best < hitRadius) { HitGrandma(gm, hitAt.y >= face.y - headBand); return; }
        }

        // 벽 / 바닥 / 가구
        if (step.sqrMagnitude > 0f)
        {
            foreach (var h in Physics.SphereCastAll(from, Radius, step.normalized, step.magnitude, ~0, QueryTriggerInteraction.Ignore))
            {
                if (owner != null && h.collider.transform.IsChildOf(owner)) continue;
                if (gm != null && h.collider.transform.IsChildOf(gm.transform)) continue;
                Splat(h.point + h.normal * 0.004f, h.normal);
                Destroy(gameObject);
                return;
            }
        }

        transform.position = to;
        transform.Rotate(spinAxis, 720f * dt, Space.World);
    }

    // 할머니에 맞으면 얼룩 없이 바로 사라짐
    void HitGrandma(GrandmaAI gm, bool head)
    {
        ImpactParticles.Burst(ImpactParticles.Kind.Egg, transform.position, -velocity);
        if (!cosmetic) gm.HitByEgg(head, owner != null ? owner.position : transform.position);
        Destroy(gameObject);
    }

    // 노란 얼룩 (몇 초 뒤 사라짐)
    static void Splat(Vector3 pos, Vector3 normal, float size = 1f)
    {
        ImpactParticles.Burst(ImpactParticles.Kind.Egg, pos, normal);   // 노른자 방울이 튐
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(go.GetComponent<Collider>());
        go.name = "EggSplat";
        go.transform.position = pos;
        go.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0, Random.Range(0f, 360f), 0);
        go.transform.localScale = new Vector3(0.14f, 0.006f, 0.11f) * size;
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetColor("_BaseColor", new Color(0.95f, 0.78f, 0.25f));
        mat.SetFloat("_Smoothness", 0.85f);
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Destroy(go, 8f);
    }

    static float SegmentPointDistance(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a;
        float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector3.Distance(a + ab * t, p);
    }

}
