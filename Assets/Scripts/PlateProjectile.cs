using UnityEngine;

/// <summary>
/// 던진 접시. 원반처럼 빙글빙글 돌며 날아가다 어딘가에 부딪히면 "쨍그랑" 깨짐.
/// 깨진 자리에서 큰 소리가 나서 할머니가 그쪽으로 확인하러 감 (유인용).
/// 할머니 몸에 직접 맞으면 던진 곳을 알아챔. HeldItem 이 좌클릭할 때 만듦.
/// </summary>
public class PlateProjectile : MonoBehaviour
{
    public const string ItemId = "plate";
    public Vector3 velocity;
    public float gravity = 5f;
    public Transform owner;
    /// <summary>멀티: 상대가 던진 걸 보여 주기만 함 (할머니가 듣는 판정은 던진 쪽이 함)</summary>
    public bool cosmetic;
    [Tooltip("얼굴 중심에서 이만큼 아래까지 맞으면 얼굴에 맞은 걸로 (m)")]
    public float headBand = 0.22f;
    public string breakSoundPath = "Audio/freesound_community-plate-break-1-36468";
    [Range(0f, 1f)] public float breakVolume = 0.12f;
    [Tooltip("할머니가 이 거리 안에 있으면 깨지는 소리를 듣고 옴 (m)")]
    public float noiseRadius = 30f;

    float life;
    const float Radius = 0.05f;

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

        var gm = GrandmaAI.Instance;
        if (gm != null)
        {
            Vector3 headPos = gm.Head != null ? gm.Head.position : gm.transform.position + Vector3.up * 1.5f;
            Vector3 feet = gm.transform.position + Vector3.up * 0.2f;
            if (SegDist(from, to, feet, headPos) < 0.35f)
            {
                // 달걀처럼: 얼굴 높이에 맞으면 아파하며 잠깐 멈춤, 몸에 맞으면 알아채기만
                Vector3 face = headPos + Vector3.up * 0.08f;
                float closestY = from.y, best = float.MaxValue;
                for (int i = 0; i <= 8; i++)
                {
                    Vector3 e = Vector3.Lerp(from, to, i / 8f);
                    Vector3 ab = face - feet;
                    float t = Mathf.Clamp01(Vector3.Dot(e - feet, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                    float d = Vector3.Distance(e, feet + ab * t);
                    if (d < best) { best = d; closestY = e.y; }
                }
                bool head = closestY >= face.y - headBand;
                if (!cosmetic) gm.HitByEgg(head, owner != null ? owner.position : transform.position);
                Break(to, -velocity.normalized);
                return;
            }
        }

        if (step.sqrMagnitude > 0f)
        {
            foreach (var h in Physics.SphereCastAll(from, Radius, step.normalized, step.magnitude, ~0, QueryTriggerInteraction.Ignore))
            {
                if (owner != null && h.collider.transform.IsChildOf(owner)) continue;
                if (gm != null && h.collider.transform.IsChildOf(gm.transform)) continue;
                Break(h.point + h.normal * 0.01f, h.normal);
                return;
            }
        }

        transform.position = to;
        transform.Rotate(Vector3.up, 900f * dt, Space.World);   // 원반처럼 회전
    }

    void Break(Vector3 at, Vector3 normal)
    {
        ImpactParticles.Burst(ImpactParticles.Kind.Plate, at, normal);   // 가루와 반짝이
        // 소리 (깨진 자리에서)
        var clip = Resources.Load<AudioClip>(breakSoundPath);
        if (clip != null)
        {
            var go = new GameObject("PlateBreakSound");
            go.transform.position = at;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip; src.volume = breakVolume; src.pitch = Random.Range(0.95f, 1.05f);
            src.spatialBlend = 1f; src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 2f; src.maxDistance = 30f;
            src.Play();
            Destroy(go, clip.length + 0.3f);
        }

        // 조각: 리지드바디로 깨지는 순간 바깥쪽으로 살짝 튀김 → 바닥 / 벽에 실제로 튕기고 구름
        var mat = FirstMaterial();
        for (int i = 0; i < 7; i++)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Cube);
            s.name = "PlateShard";
            s.transform.position = at + normal * 0.03f + Random.insideUnitSphere * 0.04f;
            s.transform.rotation = Random.rotation;
            s.transform.localScale = new Vector3(Random.Range(0.03f, 0.07f), 0.008f, Random.Range(0.02f, 0.05f));
            var r = s.GetComponent<Renderer>();
            if (mat != null) r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var box = s.GetComponent<BoxCollider>();
            box.size = new Vector3(1f, 2.5f, 1f);   // 얇아서 바닥을 뚫지 않게 두께만 살짝 크게
            var rb = s.AddComponent<Rigidbody>();
            rb.mass = 0.05f;
            rb.linearDamping = 0.4f;
            rb.angularDamping = 0.6f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Vector3 outDir = (Vector3.ProjectOnPlane(Random.onUnitSphere, Vector3.up).normalized + normal * 0.6f + Vector3.up * 0.5f).normalized;
            rb.AddForce(outDir * Random.Range(0.04f, 0.09f), ForceMode.Impulse);   // 아주 살짝 (초속 1~2m 정도)
            rb.AddTorque(Random.onUnitSphere * 0.002f, ForceMode.Impulse);
            s.AddComponent<PlateShard>();
            FloorLayer.Apply(s);
        }

        if (!cosmetic && GrandmaAI.Instance != null) GrandmaAI.Instance.HearPlate(at, noiseRadius);
        Destroy(gameObject);
    }

    Material FirstMaterial()
    {
        var r = GetComponentInChildren<Renderer>();
        return r != null ? r.sharedMaterial : null;
    }

    static float SegDist(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        float best = float.MaxValue;
        for (int i = 0; i <= 8; i++)
        {
            Vector3 p = Vector3.Lerp(a, b, i / 8f);
            Vector3 cd = d - c;
            float t = Mathf.Clamp01(Vector3.Dot(p - c, cd) / Mathf.Max(1e-6f, cd.sqrMagnitude));
            best = Mathf.Min(best, Vector3.Distance(c + cd * t, p));
        }
        return best;
    }
}

/// <summary>깨진 접시 조각 (리지드바디). 할머니가 와서 치우거나, 안 오면 1분 뒤 사라짐. 멈추면 물리 끔</summary>
public class PlateShard : MonoBehaviour
{
    float life;
    Rigidbody rb;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        // 플레이어 / 할머니 몸과는 안 부딪힘 (발에 걸려 밀리지 않게)
        var col = GetComponent<Collider>();
        foreach (var cc in FindObjectsByType<CharacterController>(FindObjectsSortMode.None)) Physics.IgnoreCollision(col, cc);
        foreach (var c in FindObjectsByType<CapsuleCollider>(FindObjectsSortMode.None)) Physics.IgnoreCollision(col, c);
    }

    void Update()
    {
        life += Time.deltaTime;
        if (life > 60f) { Destroy(gameObject); return; }
        if (rb != null && life > 1.5f && rb.IsSleeping())
        {
            Destroy(rb);   // 다 굴렀으면 물리 끄기 (가벼움)
            rb = null;
            var col = GetComponent<Collider>();
            if (col != null) col.enabled = false;   // 상호작용 레이캐스트에 안 걸리게
        }
    }
}
