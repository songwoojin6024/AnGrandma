using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 스태미나 바 (화면 왼쪽 아래 핫바(1~6칸) 바로 위, 핫바와 같은 폭의 얇은 가로 막대).
/// 가득 차 있을 땐 숨어 있다가 뛰어서 줄어들면 나타나고, 다시 가득 차면 천천히 사라짐.
/// 다 써서 지친 동안은 붉은색. FirstPersonController 가 자동으로 만듦.
/// </summary>
public class StaminaBar : MonoBehaviour
{
    static StaminaBar instance;

    public static void EnsureExists()
    {
        if (instance != null) return;
        instance = new GameObject("StaminaBar").AddComponent<StaminaBar>();
    }

    static readonly Color FillColor = new Color(0.86f, 0.74f, 0.52f, 0.95f);
    static readonly Color TiredColor = new Color(0.7f, 0.18f, 0.12f, 0.95f);
    const float Width = 538f, Height = 10f;   // 핫바 칸 6개 폭(544)에 맞춤

    CanvasGroup group;
    RectTransform fill;
    Image fillImg;
    FirstPersonController player;
    float shown;          // 0 = 숨김, 1 = 보임
    float fullSince = -10f;

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        Build();
    }

    void OnDestroy() { if (instance == this) instance = null; }

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 95;   // E 안내(100) / 인벤토리(150) / 일시정지(200) 아래
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        var root = new GameObject("Bar", typeof(RectTransform), typeof(CanvasGroup));
        root.transform.SetParent(transform, false);
        var rr = root.GetComponent<RectTransform>();
        rr.anchorMin = rr.anchorMax = new Vector2(0f, 0f);
        rr.pivot = new Vector2(0f, 0f);
        rr.anchoredPosition = new Vector2(34, 130);   // 핫바(아래 30 + 높이 92) 바로 위
        rr.sizeDelta = new Vector2(Width + 6, Height + 6);
        group = root.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;

        // 테두리 + 어두운 바탕
        var frame = MakeImage(root.transform, "Frame", new Color(0.55f, 0.45f, 0.3f, 0.55f));
        Stretch(frame.rectTransform, 0f);
        var bg = MakeImage(root.transform, "Back", new Color(0.04f, 0.03f, 0.02f, 0.75f));
        Stretch(bg.rectTransform, 2f);

        // 채움 (왼쪽 기준으로 줄어듦 → 화면 가장자리 쪽에 붙어 있음)
        fillImg = MakeImage(root.transform, "Fill", FillColor);
        fill = fillImg.rectTransform;
        fill.anchorMin = new Vector2(0f, 0f);
        fill.anchorMax = new Vector2(0f, 1f);
        fill.pivot = new Vector2(0f, 0.5f);
        fill.offsetMin = new Vector2(3f, 3f);
        fill.offsetMax = new Vector2(3f + Width, -3f);
    }

    static Image MakeImage(Transform parent, string name, Color c)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        return img;
    }

    static void Stretch(RectTransform r, float inset)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(inset, inset); r.offsetMax = new Vector2(-inset, -inset);
    }

    void Update()
    {
        if (player == null) player = FindFirstObjectByType<FirstPersonController>();
        float stamina = player != null ? player.Stamina : 1f;
        bool tired = player != null && player.Exhausted;

        // 가득 차면 1.2초 뒤 사라짐, 줄어들면 바로 나타남
        bool full = stamina >= 0.999f;
        if (!full) fullSince = Time.unscaledTime;
        bool want = player != null && !player.IsDead && !GrandmaAI.GameOver && (!full || Time.unscaledTime - fullSince < 1.2f);
        shown = Mathf.MoveTowards(shown, want ? 1f : 0f, Time.unscaledDeltaTime * (want ? 6f : 2f));
        group.alpha = shown;

        float w = (Width - 3f) * Mathf.Clamp01(stamina);
        fill.offsetMax = new Vector2(3f + w, -3f);
        fillImg.color = Color.Lerp(fillImg.color, tired ? TiredColor : FillColor, Time.unscaledDeltaTime * 8f);
    }
}
