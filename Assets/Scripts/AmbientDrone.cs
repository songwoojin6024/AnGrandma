using UnityEngine;

/// <summary>
/// 할머니가 화나기 전 깔리는 아주 작은 배경 웅웅 소리 (분위기용).
/// 게임 시작하면 서서히 커지고, 할머니가 화나거나 게임오버 되면 서서히 꺼짐.
/// GrandmaAI 가 Awake 에서 자동으로 붙임.
/// </summary>
public class AmbientDrone : MonoBehaviour
{
    public string clipPath = "Audio/AmbientDrone";
    [Tooltip("배경 소리 크기 (발소리보다 작게)")]
    [Range(0f, 1f)] public float volume = 0.08f;
    public float fadeIn = 4f;
    public float fadeOut = 2.5f;

    AudioSource src;
    GrandmaAI grandma;

    void Awake()
    {
        grandma = GetComponent<GrandmaAI>();
        var clip = Resources.Load<AudioClip>(clipPath);
        if (clip == null) { enabled = false; return; }
        src = gameObject.AddComponent<AudioSource>();
        src.clip = clip;
        src.loop = true;
        src.playOnAwake = false;
        src.spatialBlend = 0f;   // 어디서나 똑같이 들림
        src.volume = 0f;
        src.priority = 200;      // 다른 소리보다 우선순위 낮게
        src.Play();
    }

    void Update()
    {
        bool calm = !GrandmaAI.GameOver && (grandma == null || !grandma.IsAngry);
        float target = calm ? volume : 0f;
        float rate = volume / Mathf.Max(0.01f, calm ? fadeIn : fadeOut);
        src.volume = Mathf.MoveTowards(src.volume, target, rate * Time.unscaledDeltaTime);
        if (!calm && src.volume <= 0f) { src.Stop(); enabled = false; }
    }
}
