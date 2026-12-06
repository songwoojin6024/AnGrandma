using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Esc 일시정지 창 (메인 화면과 같은 느낌).
///  - Esc : 열기 / 닫기 (설정 화면에서는 뒤로)
///  - RESUME / SETTINGS / MAIN MENU / QUIT
///  - 설정: 마우스 감도, 전체 소리 크기 (PlayerPrefs 에 저장돼서 다음 실행에도 유지)
///  - 열려 있는 동안 게임 시간과 모든 소리(오르골, 발소리, 배경음 등)가 멈춤
///  - 마우스 / 키보드(W S ↑ ↓, Enter) 둘 다 됨
/// 플레이어(FirstPersonController)가 시작할 때 자동으로 만들어지므로 따로 배치할 필요 없음.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    public const string SensitivityKey = "MouseSensitivity";
    public const string VolumeKey = "MasterVolume";
    public const float DefaultSensitivity = 0.2f;
    public const float MinSensitivity = 0.02f;
    public const float MaxSensitivity = 1.0f;
    public string mainMenuScene = "MainMenu";

    public static bool IsPaused { get; private set; }

    static readonly Color NormalColor = new Color(0.66f, 0.63f, 0.58f);
    static readonly Color HoverColor = new Color(0.97f, 0.93f, 0.85f);
    static readonly Color GlowColor = new Color(1f, 0.78f, 0.45f, 0f);
    static readonly Color Accent = new Color(0.75f, 0.52f, 0.28f);

    class Item
    {
        public System.Action action;
        public RectTransform rect;
        public Text text;
        public Outline glow;
        public Image line;
        public float baseX, hover;
    }

    GameObject root, mainGroup, settingsGroup;
    CanvasGroup rootGroup;
    readonly List<Item> mainItems = new List<Item>();
    readonly List<Item> settingItems = new List<Item>();
    List<Item> current;
    int selected = -1;
    Text sensValue, volValue;
    Font font, bodyFont;
    Sprite lineSprite;
    float openFade;

    public static void EnsureExists()
    {
        if (FindFirstObjectByType<PauseMenu>() == null)
            new GameObject("PauseMenu").AddComponent<PauseMenu>();
    }

    void Awake()
    {
        font = Resources.Load<Font>("Fonts/Cinzel");
        bodyFont = font;
        if (font == null) font = bodyFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        AudioListener.volume = PlayerPrefs.GetFloat(VolumeKey, 1f);
        EnsureEventSystem();
        Build();
        IsPaused = true;   // SetPaused(false) 가 확실히 적용되게
        SetPaused(false);
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame && !DevConsole.UsedEscape && !GrandmaAI.GameOver)
        {
            if (IsPaused && current == settingItems) ShowSettings(false);
            else SetPaused(!IsPaused);
        }
        if (!IsPaused) return;
        // 에디터에서 Esc / 창 클릭 때문에 커서가 다시 잠기는 경우가 있어서, 일시정지 중엔 매 프레임 풀어 둠 (클릭 안 되는 문제)
        if (Cursor.lockState != CursorLockMode.None || !Cursor.visible) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }

        // 열릴 때 살짝 페이드
        openFade = Mathf.MoveTowards(openFade, 1f, Time.unscaledDeltaTime * 6f);
        rootGroup.alpha = openFade;

        HandleKeyboard(kb);
        Animate();
    }

    void OnDestroy()
    {
        if (IsPaused) { Time.timeScale = 1f; AudioListener.pause = false; IsPaused = false; }
    }

    public void SetPaused(bool paused)
    {
        if (IsPaused == paused && root.activeSelf == paused) return;
        IsPaused = paused;
        root.SetActive(paused);
        Time.timeScale = paused ? 0f : 1f;
        AudioListener.pause = paused;   // 오르골 / 발소리 / 배경음 전부 멈춤
        FirstPersonController.SetCursorLocked(!paused && !Inventory.IsOpen);
        if (paused)
        {
            openFade = 0f; rootGroup.alpha = 0f;
            ShowSettings(false);
        }
    }

    void ShowSettings(bool open)
    {
        mainGroup.SetActive(!open);
        settingsGroup.SetActive(open);
        current = open ? settingItems : mainItems;
        foreach (var it in mainItems) it.hover = 0f;
        foreach (var it in settingItems) it.hover = 0f;
        selected = -1;
    }

    void GoToMainMenu()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        IsPaused = false;
        if (Application.CanStreamedLevelBeLoaded(mainMenuScene)) SceneManager.LoadScene(mainMenuScene);
        else SetPaused(false);
    }

    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ------------------------------------------------------------------ 설정 적용
    void OnSensitivityChanged(float v)
    {
        PlayerPrefs.SetFloat(SensitivityKey, v);
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
            p.mouseSensitivity = v;
        sensValue.text = v.ToString("0.00");
    }

    void OnVolumeChanged(float v)
    {
        PlayerPrefs.SetFloat(VolumeKey, v);
        AudioListener.volume = v;
        volValue.text = Mathf.RoundToInt(v * 100f) + "%";
    }

    // ------------------------------------------------------------------ 키보드 / 애니메이션
    void HandleKeyboard(Keyboard kb)
    {
        if (kb == null || current == null || current.Count == 0) return;
        if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)
            selected = selected <= 0 ? current.Count - 1 : selected - 1;
        if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)
            selected = selected < 0 || selected >= current.Count - 1 ? 0 : selected + 1;
        if ((kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) && selected >= 0)
            current[selected].action?.Invoke();
    }

    void Animate()
    {
        if (current == null) return;
        float dt = Time.unscaledDeltaTime;
        for (int i = 0; i < current.Count; i++)
        {
            var it = current[i];
            it.hover = Mathf.MoveTowards(it.hover, i == selected ? 1f : 0f, dt * 5f);
            float h = it.hover * it.hover * (3f - 2f * it.hover);
            it.text.color = Color.Lerp(NormalColor, HoverColor, h);
            var g = GlowColor; g.a = 0.35f * h; it.glow.effectColor = g;
            var p = it.rect.anchoredPosition; p.x = it.baseX + 12f * h; it.rect.anchoredPosition = p;
            var lr = it.line.rectTransform;
            lr.sizeDelta = new Vector2((it.text.preferredWidth + 30f) * h, 3f);
            it.line.color = new Color(0.95f, 0.85f, 0.7f, 0.8f * h);
        }
    }

    // ------------------------------------------------------------------ UI 만들기
    static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null) return;
        var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        DontDestroyOnLoad(es);
    }

    void Build()
    {
        var canvasGo = new GameObject("PauseCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        root = new GameObject("Root", typeof(RectTransform), typeof(CanvasGroup));
        root.transform.SetParent(canvasGo.transform, false);
        Stretch(root.GetComponent<RectTransform>());
        rootGroup = root.GetComponent<CanvasGroup>();

        // 배경: 게임 화면을 어둡게 + 왼쪽은 더 진하게 (글자가 잘 보이게)
        var dim = MakeImage("Dim", root.transform, new Color(0f, 0f, 0f, 0.55f));
        Stretch(dim.rectTransform);
        var side = new GameObject("SideShade", typeof(RectTransform), typeof(RawImage));
        side.transform.SetParent(root.transform, false);
        var sr = side.GetComponent<RectTransform>();
        sr.anchorMin = new Vector2(0, 0); sr.anchorMax = new Vector2(0.6f, 1);
        sr.offsetMin = sr.offsetMax = Vector2.zero;
        side.GetComponent<RawImage>().texture = MakeSideGradient();
        side.GetComponent<RawImage>().raycastTarget = false;

        // 왼쪽 세로 장식선
        var bar = MakeImage("Bar", root.transform, new Color(Accent.r, Accent.g, Accent.b, 0.6f));
        var br = bar.rectTransform;
        br.anchorMin = br.anchorMax = new Vector2(0, 0.5f);
        br.pivot = new Vector2(0.5f, 0.5f);
        br.anchoredPosition = new Vector2(130, -20);
        br.sizeDelta = new Vector2(2, 560);

        // ---- 일시정지 화면
        mainGroup = MakeGroup("Main");
        Title(mainGroup.transform, "PAUSED", "She is still somewhere in the house...");
        float y = 60f;
        AddItem(mainItems, mainGroup.transform, "RESUME", y, () => SetPaused(false)); y -= 90f;
        AddItem(mainItems, mainGroup.transform, "SETTINGS", y, () => ShowSettings(true)); y -= 90f;
        AddItem(mainItems, mainGroup.transform, "MAIN MENU", y, GoToMainMenu); y -= 90f;
        AddItem(mainItems, mainGroup.transform, "QUIT", y, Quit);

        // ---- 설정 화면
        settingsGroup = MakeGroup("Settings");
        Title(settingsGroup.transform, "SETTINGS", "Changes are saved automatically");
        float sens = PlayerPrefs.GetFloat(SensitivityKey, DefaultSensitivity);
        sensValue = MakeSliderRow(settingsGroup.transform, "MOUSE SENSITIVITY", 70f, MinSensitivity, MaxSensitivity, sens, OnSensitivityChanged);
        sensValue.text = sens.ToString("0.00");
        float vol = PlayerPrefs.GetFloat(VolumeKey, 1f);
        volValue = MakeSliderRow(settingsGroup.transform, "VOLUME", -40f, 0f, 1f, vol, OnVolumeChanged);
        volValue.text = Mathf.RoundToInt(vol * 100f) + "%";
        AddItem(settingItems, settingsGroup.transform, Loc.LanguageItemKey, -150f, Loc.Toggle);   // 언어: 영어 / 한국어
        AddItem(settingItems, settingsGroup.transform, "BACK", -250f, () => ShowSettings(false));

        // 아래쪽 안내
        var hint = MakeText("Hint", root.transform, "[Esc]  Resume", 22, bodyFont, TextAnchor.MiddleLeft);
        hint.color = new Color(0.6f, 0.55f, 0.48f, 0.7f);
        var hr = hint.rectTransform;
        hr.anchorMin = hr.anchorMax = new Vector2(0, 0);
        hr.pivot = new Vector2(0, 0);
        hr.anchoredPosition = new Vector2(170, 60);
        hr.sizeDelta = new Vector2(500, 40);
    }

    void Title(Transform parent, string title, string sub)
    {
        var t = MakeText("Title", parent, title, 96, font, TextAnchor.MiddleLeft);
        t.color = HoverColor;
        var sh = t.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0, 0, 0, 0.9f); sh.effectDistance = new Vector2(3, -3);
        PlaceLeft(t.rectTransform, 170, 270, 900, 120);

        var s = MakeText("Sub", parent, sub, 26, bodyFont, TextAnchor.MiddleLeft);
        s.color = new Color(0.72f, 0.42f, 0.32f, 0.85f);   // 살짝 붉은 회색
        s.fontStyle = FontStyle.Italic;
        PlaceLeft(s.rectTransform, 176, 195, 900, 40);
    }

    GameObject MakeGroup(string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(root.transform, false);
        Stretch(go.GetComponent<RectTransform>());
        return go;
    }

    void AddItem(List<Item> list, Transform parent, string label, float y, System.Action action)
    {
        const float x = 170f;
        var it = new Item { action = action, baseX = x };
        int index = list.Count;

        var go = new GameObject(label, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = new Color(0, 0, 0, 0);   // 투명한 클릭 영역
        it.rect = go.GetComponent<RectTransform>();
        PlaceLeft(it.rect, x, y, 520, 76);

        it.text = MakeText("Text", go.transform, label, 52, font, TextAnchor.MiddleLeft);
        Stretch(it.text.rectTransform);
        it.text.color = NormalColor;
        var shadow = it.text.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0, 0, 0, 0.8f); shadow.effectDistance = new Vector2(2, -2);
        it.glow = it.text.gameObject.AddComponent<Outline>();
        it.glow.effectDistance = new Vector2(1.5f, 1.5f);
        it.glow.effectColor = GlowColor;

        var lineGo = new GameObject("Line", typeof(RectTransform), typeof(Image));
        lineGo.transform.SetParent(go.transform, false);
        it.line = lineGo.GetComponent<Image>();
        it.line.sprite = LineSprite();
        it.line.raycastTarget = false;
        it.line.color = new Color(0.95f, 0.85f, 0.7f, 0f);
        var lr = it.line.rectTransform;
        lr.anchorMin = lr.anchorMax = new Vector2(0f, 0.5f);
        lr.pivot = new Vector2(0f, 0.5f);
        lr.anchoredPosition = new Vector2(-6f, -24f);
        lr.sizeDelta = new Vector2(0f, 3f);

        var btn = go.AddComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(() => it.action?.Invoke());
        var trigger = go.AddComponent<EventTrigger>();
        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => { if (current == list) selected = index; });
        trigger.triggers.Add(enter);
        var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
        exit.callback.AddListener(_ => { if (current == list && selected == index) selected = -1; });
        trigger.triggers.Add(exit);
        list.Add(it);
    }

    Text MakeSliderRow(Transform parent, string label, float y, float min, float max, float value,
                       UnityEngine.Events.UnityAction<float> onChange)
    {
        var l = MakeText(label + "Label", parent, label, 30, font, TextAnchor.MiddleLeft);
        l.color = NormalColor;
        PlaceLeft(l.rectTransform, 170, y + 26, 600, 44);

        var slider = MakeSlider(label + "Slider", parent, min, max, value);
        PlaceLeft(slider.GetComponent<RectTransform>(), 172, y - 22, 460, 28);
        slider.onValueChanged.AddListener(onChange);

        var v = MakeText(label + "Value", parent, "", 28, font, TextAnchor.MiddleLeft);
        v.color = HoverColor;
        PlaceLeft(v.rectTransform, 660, y - 22, 140, 40);
        return v;
    }

    Slider MakeSlider(string name, Transform parent, float min, float max, float value)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Slider));
        go.transform.SetParent(parent, false);

        var bg = MakeImage("Background", go.transform, new Color(0.25f, 0.22f, 0.19f, 0.9f));
        var bgr = bg.rectTransform;
        bgr.anchorMin = new Vector2(0, 0.42f); bgr.anchorMax = new Vector2(1, 0.58f);
        bgr.offsetMin = bgr.offsetMax = Vector2.zero;

        var fillArea = new GameObject("Fill Area", typeof(RectTransform));
        fillArea.transform.SetParent(go.transform, false);
        var far = fillArea.GetComponent<RectTransform>();
        far.anchorMin = new Vector2(0, 0.42f); far.anchorMax = new Vector2(1, 0.58f);
        far.offsetMin = far.offsetMax = Vector2.zero;
        var fill = MakeImage("Fill", fillArea.transform, new Color(0.8f, 0.6f, 0.38f));
        var fr = fill.rectTransform;
        fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(0, 1);
        fr.offsetMin = fr.offsetMax = Vector2.zero;

        var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleArea.transform.SetParent(go.transform, false);
        var har = handleArea.GetComponent<RectTransform>();
        har.anchorMin = Vector2.zero; har.anchorMax = Vector2.one;
        har.offsetMin = new Vector2(8, 0); har.offsetMax = new Vector2(-8, 0);
        var handle = MakeImage("Handle", handleArea.transform, new Color(0.95f, 0.9f, 0.8f));
        var hr = handle.rectTransform;
        hr.sizeDelta = new Vector2(14, 0);
        hr.anchorMin = new Vector2(0, 0.15f); hr.anchorMax = new Vector2(0, 0.85f);

        var s = go.GetComponent<Slider>();
        s.fillRect = fr;
        s.handleRect = hr;
        s.targetGraphic = handle;
        s.direction = Slider.Direction.LeftToRight;
        s.minValue = min; s.maxValue = max;
        s.value = value;
        var colors = s.colors; colors.highlightedColor = new Color(1f, 0.85f, 0.6f); s.colors = colors;
        return s;
    }

    // ------------------------------------------------------------------ UI 헬퍼
    Image MakeImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    static Text MakeText(string name, Transform parent, string text, int size, Font f, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = f; t.text = text; t.fontSize = size; t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;   // 큰 글씨가 칸보다 커도 잘리지 않게
        Loc.Bind(t, text);   // 언어 설정
        t.color = NormalColor;
        t.raycastTarget = false;
        return t;
    }

    Sprite LineSprite()
    {
        if (lineSprite != null) return lineSprite;
        var t = new Texture2D(64, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < 64; x++)
        {
            float a = Mathf.Clamp01(1f - x / 63f) * Mathf.Clamp01(x / 6f);   // 왼쪽에서 오른쪽으로 사라지는 선
            for (int yy = 0; yy < 4; yy++) t.SetPixel(x, yy, new Color(1f, 1f, 1f, a * (yy == 0 || yy == 3 ? 0.4f : 1f)));
        }
        t.Apply();
        lineSprite = Sprite.Create(t, new Rect(0, 0, 64, 4), new Vector2(0.5f, 0.5f));
        return lineSprite;
    }

    static Texture2D MakeSideGradient()
    {
        var t = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < 64; x++)
        {
            float a = 1f - x / 63f;
            t.SetPixel(x, 0, new Color(0.02f, 0.015f, 0.01f, 0.7f * a * a));
        }
        t.Apply();
        return t;
    }

    static void PlaceLeft(RectTransform r, float x, float y, float w, float h)
    {
        r.anchorMin = r.anchorMax = new Vector2(0, 0.5f);
        r.pivot = new Vector2(0, 0.5f);
        r.anchoredPosition = new Vector2(x, y);
        r.sizeDelta = new Vector2(w, h);
    }

    static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }
}
