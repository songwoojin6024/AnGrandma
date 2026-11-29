using UnityEngine;

/// <summary>
/// 카메라 흔들림. 다른 스크립트에서 CameraShake.Shake(세기, 시간) 또는 CameraShake.ShakeAt(위치, 세기, 반경) 로 부름.
/// 플레이어 카메라에 자동으로 붙고, 플레이어 카메라 위치 계산(FirstPersonController.LateUpdate)이 끝난 뒤에 흔들림을 더함.
/// 세기: 0.2 = 살짝 (접시 깨짐), 0.5 = 중간 (망치, 곰덫), 1 = 큼 (할머니 포효 / 잡힘)
/// </summary>
[DefaultExecutionOrder(1000)]
public class CameraShake : MonoBehaviour
{
    static CameraShake instance;

    [Tooltip("세기 1 일 때 최대 회전 (도)")]
    public float maxAngle = 2.2f;
    [Tooltip("세기 1 일 때 최대 이동 (m)")]
    public float maxOffset = 0.035f;
    [Tooltip("흔들림 빠르기")]
    public float frequency = 22f;

    float trauma;       // 0~1, 시간이 지나면 줄어듦
    float decay = 1f;   // 초당 줄어드는 양
    float seed;
    Vector3 lastPos, setPos;
    Quaternion lastRot = Quaternion.identity;

    /// <summary>흔들기 (strength 0~1, duration 초)</summary>
    public static void Shake(float strength, float duration = 0.4f)
    {
        if (instance == null) Attach();
        if (instance == null) return;
        instance.Add(strength, duration);
    }

    /// <summary>위치 기준 흔들기: 가까울수록 세게, radius 밖이면 안 흔들림</summary>
    public static void ShakeAt(Vector3 worldPos, float strength, float radius, float duration = 0.4f)
    {
        if (instance == null) Attach();
        if (instance == null) return;
        float d = Vector3.Distance(instance.transform.position, worldPos);
        if (d >= radius) return;
        instance.Add(strength * (1f - d / radius), duration);
    }

    static void Attach()
    {
        var p = FindFirstObjectByType<FirstPersonController>();
        if (p == null || p.cameraRoot == null) return;
        var cam = p.cameraRoot.GetComponentInChildren<Camera>();
        if (cam == null) return;
        instance = cam.GetComponent<CameraShake>() ?? cam.gameObject.AddComponent<CameraShake>();
    }

    void Awake()
    {
        instance = this;
        seed = Random.value * 100f;
    }

    void OnDestroy() { if (instance == this) instance = null; }

    void Add(float strength, float duration)
    {
        trauma = Mathf.Clamp01(Mathf.Max(trauma, strength));
        decay = Mathf.Max(0.5f, trauma / Mathf.Max(0.05f, duration));
    }

    void LateUpdate()
    {
        // 지난 프레임에 더한 흔들림 되돌리기 (회전은 다른 스크립트가 매 프레임 안 덮어쓰므로 직접 되돌림)
        transform.localRotation = Quaternion.Inverse(lastRot) * transform.localRotation;
        if (transform.localPosition == setPos) transform.localPosition -= lastPos;   // 아무도 위치를 다시 안 정했으면 직접 되돌림
        lastRot = Quaternion.identity;
        lastPos = Vector3.zero;
        setPos = new Vector3(float.NaN, 0, 0);
        if (trauma <= 0f || PauseMenu.IsPaused) return;

        float k = trauma * trauma;   // 약한 건 더 약하게, 센 건 확실하게
        float t = Time.time * frequency;
        Vector3 rot = new Vector3(
            (Mathf.PerlinNoise(seed, t) * 2f - 1f),
            (Mathf.PerlinNoise(seed + 1f, t) * 2f - 1f),
            (Mathf.PerlinNoise(seed + 2f, t) * 2f - 1f) * 0.6f) * maxAngle * k;
        Vector3 pos = new Vector3(
            (Mathf.PerlinNoise(seed + 3f, t) * 2f - 1f),
            (Mathf.PerlinNoise(seed + 4f, t) * 2f - 1f), 0f) * maxOffset * k;

        lastRot = Quaternion.Euler(rot);
        lastPos = pos;
        transform.localRotation = lastRot * transform.localRotation;
        transform.localPosition += pos;
        setPos = transform.localPosition;

        trauma = Mathf.Max(0f, trauma - decay * Time.deltaTime);
    }
}
