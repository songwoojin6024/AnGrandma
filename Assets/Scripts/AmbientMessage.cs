using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 화면 위쪽 가운데에 분위기 문구를 천천히 띄웠다가 사라지게 함.
///   AmbientMessage.Show("...흔들의자 소리가 멈췄다.");
/// 처음 부를 때 자동으로 만들어지므로 씬에 따로 배치할 필요 없음.
/// 폰트: 아래 Font 칸에 넣은 폰트 → 비어 있으면 Resources/Fonts/SongMyung-Regular (송명)
/// </summary>
public class AmbientMessage : MonoBehaviour
{
    public float fadeIn = 1.6f;
    public float hold = 3.2f;
    public float fadeOut = 2.2f;
    public int fontSize = 42;
    public float topOffset = 130f;
    [Tooltip("문구 폰트. 비워두면 Resources/Fonts/" + DefaultFontName + " 사용")]
    public Font font;

    const string DefaultFontName = "SongMyung-Regular";

    static AmbientMessage instance;

    Text text;
    Image band;
    RectTransform group;
    CanvasGroup canvasGroup;
    Coroutine routine;

    public static void Show(string message)
    {
        if (instance == null)
            instance = new GameObject("AmbientMessage").AddComponent<AmbientMessage>();
        instance.Play(message);
    }

    /// <summary>한 줄이 다 나타난 뒤 유지되는 시간. 다음 줄로 넘길 때 사용.</summary>
    public static float ReadTime
    {
        get
        {
            if (instance == null) return 4.8f;
            return instance.fadeIn + instance.hold;
        }
    }

    void Awake()
    {
        instance = this;
        Build();
        canvasGroup.alpha = 0f;
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    void Play(string message)
    {
        text.text = message;
        float w = text.preferredWidth;
        band.rectTransform.sizeDelta = new Vector2(w + 520f, fontSize * 2.6f);
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(Animate());
    }

    IEnumerator Animate()
    {
        float start = canvasGroup.alpha;
        // 서서히 나타나면서 살짝 아래로 내려옴
        for (float t = 0f; t < fadeIn; t += Time.deltaTime)
        {
            float k = Smooth(t / fadeIn);
            canvasGroup.alpha = Mathf.Lerp(start, 1f, k);
            group.anchoredPosition = new Vector2(0f, -topOffset + 10f * (1f - k));
            yield return null;
        }
        canvasGroup.alpha = 1f;
        group.anchoredPosition = new Vector2(0f, -topOffset);

        yield return new WaitForSeconds(hold);

        // 천천히 흐려지며 사라짐
        for (float t = 0f; t < fadeOut; t += Time.deltaTime)
        {
            canvasGroup.alpha = 1f - Smooth(t / fadeOut);
            yield return null;
        }
        canvasGroup.alpha = 0f;
        routine = null;
    }

    static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    // ------------------------------------------------------------------ UI
    void Build()
    {
        var canvasGo = new GameObject("AmbientMessageCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 150; // 일시정지 메뉴(200)보다 아래
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        var groupGo = new GameObject("Group", typeof(RectTransform), typeof(CanvasGroup));
        groupGo.transform.SetParent(canvasGo.transform, false);
        group = groupGo.GetComponent<RectTransform>();
        group.anchorMin = group.anchorMax = new Vector2(0.5f, 1f);
        group.pivot = new Vector2(0.5f, 0.5f);
        group.sizeDelta = new Vector2(1200f, 120f);
        group.anchoredPosition = new Vector2(0f, -topOffset);
        canvasGroup = groupGo.GetComponent<CanvasGroup>();
        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;

        // 글자 뒤 은은한 어두운 띠 (가장자리로 갈수록 사라짐)
        var bandGo = new GameObject("Band", typeof(RectTransform), typeof(Image));
        bandGo.transform.SetParent(group, false);
        band = bandGo.GetComponent<Image>();
        var tex = MakeBandTexture();
        band.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        band.color = new Color(0f, 0f, 0f, 0.55f);
        band.raycastTarget = false;

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
        textGo.transform.SetParent(group, false);
        text = textGo.GetComponent<Text>();
        if (font == null) font = Resources.Load<Font>("Fonts/" + DefaultFontName);
        if (font == null)
        {
            Debug.LogWarning("[AmbientMessage] 폰트를 못 찾아서 기본 폰트를 씀: Resources/Fonts/" + DefaultFontName);
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        text.font = font;
        text.fontSize = fontSize;
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.color = new Color(0.87f, 0.82f, 0.74f);
        text.raycastTarget = false;
        var tr = text.rectTransform;
        tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 0.5f);
        tr.sizeDelta = new Vector2(1200f, 100f);
        var shadow = textGo.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
        shadow.effectDistance = new Vector2(2f, -2f);
        var glow = textGo.AddComponent<Outline>();
        glow.effectColor = new Color(0.55f, 0.25f, 0.12f, 0.18f);
        glow.effectDistance = new Vector2(2f, 2f);
    }

    static Texture2D MakeBandTexture()
    {
        const int W = 256, H = 64;
        var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < H; y++)
        {
            float v = Mathf.Abs(y / (H - 1f) * 2f - 1f);
            float ay = 1f - v * v;
            for (int x = 0; x < W; x++)
            {
                float u = Mathf.Abs(x / (W - 1f) * 2f - 1f);
                float ax = 1f - Mathf.Pow(u, 2.5f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(ax * ay)));
            }
        }
        t.Apply();
        return t;
    }
}
