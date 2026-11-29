using UnityEngine;

/// <summary>
/// 할머니 방 축음기: 할머니가 자는 동안 아주 작게 오르골 노래가 계속 흘러나옴 (할머니 방 정도까지만 들림).
/// 분위기용이라 할머니를 부르지 않음 (MusicBox 와 별개). Esc 일시정지 때는 같이 멈춤.
/// 듣는 사람(카메라)이 2층에 있으면 안 들림 (천장 너머로 새지 않게). 탈출 엔딩 때는 조금 작게.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class GramophoneMusic : MonoBehaviour
{
    public string clipPath = "Audio/spencer_y.k._-_witchs_dancing_doll";
    [Range(0f, 1f)] public float volume = 0.12f;
    [Tooltip("이 거리 안에서는 같은 크기로 들림 (m)")]
    public float fullVolumeDistance = 1.5f;
    [Tooltip("이 거리부터는 안 들림 (m) — 할머니 방 크기 정도")]
    public float maxDistance = 6f;
    [Tooltip("탈출 엔딩 때 소리 배율")]
    [Range(0f, 1f)] public float endingVolumeScale = 0.5f;

    AudioSource src;
    AudioListener listener;
    float findTimer;

    void Start()
    {
        src = GetComponent<AudioSource>();
        if (src.clip == null) src.clip = Resources.Load<AudioClip>(clipPath);
        if (src.clip == null) { Debug.LogWarning("[Gramophone] 노래 파일을 못 찾음: " + clipPath); return; }
        src.loop = true;
        src.playOnAwake = false;
        src.volume = volume;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;   // 방 밖으로 나가면 확실히 안 들리게
        src.minDistance = fullVolumeDistance;
        src.maxDistance = maxDistance;
        src.dopplerLevel = 0f;
        src.time = Random.Range(0f, src.clip.length * 0.8f);
        src.Play();
    }

    void Update()
    {
        if (src == null || src.clip == null) return;
        // 지금 소리를 듣는 카메라 (플레이어 / 엔딩 카메라)
        if (listener == null || !listener.isActiveAndEnabled || (findTimer -= Time.unscaledDeltaTime) <= 0f)
        {
            findTimer = 0.5f;
            listener = null;
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (l.isActiveAndEnabled) { listener = l; break; }
        }
        bool upstairs = listener != null && listener.transform.position.y > FloorLayer.Floor2Top - 0.3f;
        float target = upstairs ? 0f : volume * (EscapeEnding.Playing ? endingVolumeScale : 1f);
        src.volume = Mathf.MoveTowards(src.volume, target, Time.unscaledDeltaTime * 0.2f);   // 계단 오르내릴 때 부드럽게
    }

    void OnValidate()
    {
        var s = GetComponent<AudioSource>();
        if (s == null || !Application.isPlaying) return;
        s.minDistance = fullVolumeDistance; s.maxDistance = maxDistance;
    }
}
