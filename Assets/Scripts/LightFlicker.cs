using UnityEngine;

/// <summary>
/// 전구가 가끔 지직거리며 깜빡임 (공포 분위기). 조명(Light)에 붙이면 됨.
/// </summary>
[RequireComponent(typeof(Light))]
public class LightFlicker : MonoBehaviour
{
    [Tooltip("깜빡임 사이 평균 간격(초)")]
    public Vector2 interval = new Vector2(3f, 9f);
    [Tooltip("한 번 깜빡일 때 지속 시간(초)")]
    public Vector2 burst = new Vector2(0.15f, 0.6f);
    [Range(0f, 1f)] public float minBrightness = 0.1f;

    Light l;
    float baseIntensity, next, burstEnd;

    void Start()
    {
        l = GetComponent<Light>();
        baseIntensity = l.intensity;
        next = Time.time + Random.Range(interval.x, interval.y);
    }

    void Update()
    {
        float t = Time.time;
        if (t >= next)
        {
            burstEnd = t + Random.Range(burst.x, burst.y);
            next = burstEnd + Random.Range(interval.x, interval.y);
        }
        if (t < burstEnd)
            l.intensity = baseIntensity * (Random.value < 0.5f ? minBrightness : Random.Range(0.5f, 1f));
        else
            l.intensity = Mathf.Lerp(l.intensity, baseIntensity * (0.92f + Mathf.PerlinNoise(t * 3f, 0f) * 0.08f), Time.deltaTime * 10f);
    }
}
