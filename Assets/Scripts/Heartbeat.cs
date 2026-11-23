using UnityEngine;

/// <summary>
/// 할머니가 가까이 올수록 플레이어 심장소리가 빨라지고 조금 커짐.
///  - 벽 너머에서도 들림 (거리만 봄)
///  - 할머니가 자고 있을 때 / 일어나는 중에는 조용
///  - 할머니가 나를 보고 있으면 한 단계 더 빠르게, 화났을 때는 기본 속도가 더 빠름
///  - 숨어 있을 때는 아주 살짝 크게
///  - 크기 차이는 일부러 작게 (minVolume ~ maxVolume)
/// 할머니 오브젝트에 붙음 (없으면 실행할 때 자동으로 붙음).
/// 할머니를 선택하면 Scene 화면에 범위 원이 보임: 빨강 = 최대, 주황 = 들리기 시작.
/// </summary>
[RequireComponent(typeof(GrandmaAI))]
public class Heartbeat : MonoBehaviour
{
    [Tooltip("심장 소리 한 번 (비우면 Resources/Audio/Heartbeat)")]
    public AudioClip clip;

    [Header("거리 (m)")]
    [Tooltip("이 거리 안으로 오면 들리기 시작")]
    public float startDistance = 8f;
    [Tooltip("이 거리 안이면 가장 빠르고 큼")]
    public float maxDistance = 2.5f;

    [Header("빠르기 (1분에 몇 번)")]
    public float minBpm = 70f;
    public float maxBpm = 140f;
    [Tooltip("할머니가 나를 보고 있을 때 더해지는 빠르기")]
    public float seenBonusBpm = 20f;
    [Tooltip("화났을 때 더해지는 빠르기")]
    public float angryBonusBpm = 15f;
    public float bpmLimit = 170f;

    [Header("크기 (차이를 작게 잡아서 귀 안 아프게)")]
    [Range(0f, 1f)] public float minVolume = 0.45f;
    [Range(0f, 1f)] public float maxVolume = 0.7f;
    [Tooltip("숨어 있을 때 곱해지는 크기 (1 이면 그대로)")]
    public float hiddenVolumeScale = 1.1f;
    [Tooltip("들리기 시작하거나 멈출 때 서서히 변하는 속도")]
    public float fadeSpeed = 1.5f;

    GrandmaAI grandma;
    FirstPersonController player;
    AudioSource source;
    float intensity;      // 0 = 안 들림, 1 = 최대 (부드럽게 따라감)
    float bpmSmoothed;
    float nextBeat;
    bool stopped;

    void Awake()
    {
        grandma = GetComponent<GrandmaAI>();
        if (clip == null) clip = Resources.Load<AudioClip>("Audio/Heartbeat");
        if (clip == null) Debug.LogWarning("[Heartbeat] 심장소리 파일이 없어요: Resources/Audio/Heartbeat");

        // 귀에 바로 들리는 2D 소리 (할머니 위치가 아니라 내 머릿속에서 나는 소리)
        var go = new GameObject("HeartbeatAudio");
        go.transform.SetParent(transform, false);
        source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.priority = 32;
    }

    void Update()
    {
        if (clip == null || Time.timeScale == 0f) return;
        // 잡혔거나 탈출했으면 심장소리 뚝 끊기
        if (GrandmaAI.GameOver || grandma.Current == GrandmaAI.State.Attacking)
        {
            if (!stopped) { source.Stop(); stopped = true; }
            return;
        }
        if (player == null) { player = FindFirstObjectByType<FirstPersonController>(); if (player == null) return; }

        float target = 0f;
        var state = grandma.Current;
        bool asleep = state == GrandmaAI.State.Sleeping || state == GrandmaAI.State.Waking;
        if (!asleep)
        {
            float d = Vector3.Distance(Flat(transform.position), Flat(player.transform.position));
            target = Mathf.InverseLerp(startDistance, maxDistance, d);   // 멀면 0, 가까우면 1
        }
        intensity = Mathf.MoveTowards(intensity, target, fadeSpeed * Time.deltaTime);
        if (intensity <= 0.001f) { nextBeat = 0f; return; }

        float k = intensity * intensity * (3f - 2f * intensity);
        float bpm = Mathf.Lerp(minBpm, maxBpm, k);
        if (grandma.IsAngry) bpm += angryBonusBpm;
        if (grandma.SeesPlayer) bpm += seenBonusBpm;
        bpm = Mathf.Min(bpm, bpmLimit);
        // 갑자기 확 바뀌지 않게 부드럽게
        bpmSmoothed = bpmSmoothed <= 0f ? bpm : Mathf.Lerp(bpmSmoothed, bpm, Time.deltaTime * 2f);

        if (Time.time >= nextBeat)
        {
            float vol = Mathf.Lerp(minVolume, maxVolume, k);
            // 들리기 시작할 때는 작게 시작
            vol *= Mathf.Clamp01(intensity * 4f);
            if (HidingSpot.IsHidden(player)) vol *= hiddenVolumeScale;
            source.pitch = Mathf.Lerp(0.97f, 1.05f, k);   // 빨라질수록 아주 살짝 높게
            source.PlayOneShot(clip, Mathf.Clamp01(vol));
            nextBeat = Time.time + 60f / bpmSmoothed;
        }
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    void OnDrawGizmosSelected()
    {
        Vector3 c = transform.position + Vector3.up * 0.05f;
        DrawCircle(c, startDistance, new Color(1f, 0.6f, 0.1f, 0.9f));
        DrawCircle(c, maxDistance, new Color(1f, 0.15f, 0.1f, 0.9f));
    }

    static void DrawCircle(Vector3 c, float r, Color col)
    {
        Gizmos.color = col;
        const int N = 64;
        Vector3 prev = c + new Vector3(r, 0f, 0f);
        for (int i = 1; i <= N; i++)
        {
            float a = i * Mathf.PI * 2f / N;
            Vector3 p = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
}
