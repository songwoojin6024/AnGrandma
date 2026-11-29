using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 메인 메뉴 화면.
///  - 배경: Resources/UI/MainMenuBG (제목 AnGrandma 포함, 메뉴 글자는 지워진 그림)
///  - 메뉴: START GAME / MULTI-PLAY / OPTIONS / EXIT  (마우스 또는 ↑↓ + Enter)
///  - START GAME : 화면이 어두워지면서 gameSceneName 씬으로 이동
///  - MULTI-PLAY : 아직 준비 중 (COMING SOON 표시)
///  - OPTIONS    : 마우스 감도 / 소리 크기 (게임 안 Esc 설정과 같은 값을 씀)
/// 씬에 빈 오브젝트 하나 만들고 이 스크립트만 붙이면 UI는 실행할 때 자동으로 만들어짐.
/// </summary>
public class MainMenu : MonoBehaviour
{
    [Tooltip("START GAME 누르면 불러올 씬 이름 (Build Settings 에 들어 있어야 함)")]
    public string gameSceneName = "GrandmaHouse";

    [Header("분위기")]
    [Tooltip("배경이 아주 천천히 커졌다 작아지는 정도 (0 이면 끔)")]
    public float driftScale = 0.02f;
    [Tooltip("촛불처럼 화면 밝기가 살짝 흔들리는 정도 (0 이면 끔)")]
    public float flickerAmount = 0.07f;

    // 배경 그림 크기 (이 좌표 기준으로 메뉴 글자를 배치)
    const float BgW = 1850f, BgH = 1040f;

    static readonly Color NormalColor = new Color(0.66f, 0.63f, 0.58f);
    static readonly Color HoverColor = new Color(0.97f, 0.93f, 0.85f);
    static readonly Color GlowColor = new Color(1f, 0.78f, 0.45f, 0f);

    class Item
    {
        public string label;
        public RectTransform rect;
        public Text text;
        public Outline glow;
        public Image line;
        public System.Action action;
        public float hover;          // 0~1 애니메이션 값
        public float baseX;
        public Text best;            // 마우스를 올리면 오른쪽에 연하게 뜨는 Best Time (START GAME / MULTI-PLAY)
    }

    readonly List<Item> mainItems = new List<Item>();
    readonly List<Item> optionItems = new List<Item>();
    List<Item> current;
    int selected = -1;

    Font font, koreanFont;
    RectTransform canvasRect, content, bgRect;
    Image flicker, fade;
    GameObject mainGroup, optionsGroup;
    Text toast, sensValue, volValue;
    float toastTimer;
    bool busy;
    Texture2D lineTex;
    Sprite lineSprite;

    [Header("배경음악")]
    [Tooltip("Resources 안의 경로 (확장자 없이)")]
    public string musicPath = "Audio/spencer_y.k._-_witchs_dancing_doll";
    [Range(0f, 1f)] public float bgmVolume = 0.08f;   // 아주 잔잔하게
    public float musicFadeIn = 4f;
    AudioSource music;

    // ------------------------------------------------------------------ 시작
    void Awake()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        AudioListener.volume = PlayerPrefs.GetFloat(PauseMenu.VolumeKey, 1f);

        font = Resources.Load<Font>("Fonts/Cinzel");
        koreanFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) font = koreanFont;

        EnsureEventSystem();
        Build();
        current = mainItems;
        StartCoroutine(Fade(1f, 0f, 1.2f));
        StartMusic();
    }

    void StartMusic()
    {
        var clip = Resources.Load<AudioClip>(musicPath);
        if (clip == null) { Debug.LogWarning("메인 음악을 찾을 수 없음: Resources/" + musicPath); return; }
        music = gameObject.AddComponent<AudioSource>();
        music.clip = clip;
        music.loop = true;
        music.playOnAwake = false;
        music.spatialBlend = 0f;
        music.volume = 0f;
        music.Play();
        StartCoroutine(FadeMusic(bgmVolume, musicFadeIn));
    }

    IEnumerator FadeMusic(float to, float time)
    {
        if (music == null) yield break;
        float from = music.volume;
        for (float e = 0f; e < time; e += Time.unscaledDeltaTime)
        {
            float t = e / time;
            music.volume = Mathf.Lerp(from, to, t * t * (3f - 2f * t));
            yield return null;
        }
        music.volume = to;
    }

    void Update()
    {
        FitContent();
        Animate();
        HandleKeyboard();

        if (toastTimer > 0f)
        {
            toastTimer -= Time.unscaledDeltaTime;
            var c = toast.color; c.a = Mathf.Clamp01(toastTimer / 0.5f); toast.color = c;
        }
    }

    // ------------------------------------------------------------------ 메뉴 동작
    void OnStartGame()
    {
        if (busy) return;
        busy = true;
        StartCoroutine(LoadGame());
    }

    IEnumerator LoadGame()
    {
        if (!Application.CanStreamedLevelBeLoaded(gameSceneName))
        {
            busy = false; ShowToast("Scene not found: " + gameSceneName); yield break;
        }
        // 화면을 완전히 어둡게 한 다음 불러오기.
        // (비동기 로딩 + allowSceneActivation=false 조합은 이 씬에서 에디터가 꺼져서 일반 로딩 사용)
        StartCoroutine(FadeMusic(0f, 1.6f));   // 음악은 화면보다 조금 천천히 꺼짐
        yield return Fade(0f, 1f, 1.0f);
        while (music != null && music.volume > 0.001f) yield return null;
        if (music != null) music.Stop();
        yield return null;
        SceneManager.LoadScene(gameSceneName);
    }

    void OnMultiPlay() => ShowToast("COMING SOON");

    void OnOptions() => SetOptions(true);

    void OnExit()
    {
        if (busy) return;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void SetOptions(bool open)
    {
        mainGroup.SetActive(!open);
        optionsGroup.SetActive(open);
        current = open ? optionItems : mainItems;
        foreach (var it in current) it.hover = 0f;
        selected = -1;
    }

    void ShowToast(string msg)
    {
        toast.text = msg;
        toastTimer = 2.2f;
    }

    // ------------------------------------------------------------------ 키보드
    void HandleKeyboard()
    {
        var kb = Keyboard.current;
        if (kb == null || busy) return;

        if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)
            selected = selected <= 0 ? current.Count - 1 : selected - 1;
        if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)
            selected = selected < 0 || selected >= current.Count - 1 ? 0 : selected + 1;
        if ((kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) && selected >= 0)
            current[selected].action?.Invoke();
        if (kb.escapeKey.wasPressedThisFrame && current == optionItems)
            SetOptions(false);
    }

    // ------------------------------------------------------------------ 애니메이션
    void Animate()
    {
        float dt = Time.unscaledDeltaTime;
        for (int i = 0; i < current.Count; i++)
        {
            var it = current[i];
            float target = i == selected ? 1f : 0f;
            it.hover = Mathf.MoveTowards(it.hover, target, dt * 5f);
            float h = it.hover * it.hover * (3f - 2f * it.hover);

            it.text.color = Color.Lerp(NormalColor, HoverColor, h);
            var g = GlowColor; g.a = 0.35f * h; it.glow.effectColor = g;
            var p = it.rect.anchoredPosition; p.x = it.baseX + 12f * h; it.rect.anchoredPosition = p;

            float w = it.text.preferredWidth + 30f;
            var lr = it.line.rectTransform;
            lr.sizeDelta = new Vector2(w * h, 3f);
            var lc = it.line.color; lc.a = 0.8f * h; it.line.color = lc;
            if (it.best != null)
            {
                it.best.rectTransform.anchoredPosition = new Vector2(it.text.preferredWidth + 40f, 0f);
                var bc = it.best.color; bc.a = 0.5f * h; it.best.color = bc;   // 살짝 연하게
            }
        }

        float t = Time.unscaledTime;
        if (bgRect != null)
            bgRect.localScale = Vector3.one * (1f + driftScale * (0.5f - 0.5f * Mathf.Cos(t * 0.3f)));
        if (flicker != null)
        {
            float n = Mathf.PerlinNoise(t * 3.1f, 0.37f) * 0.7f + Mathf.PerlinNoise(t * 11f, 4.2f) * 0.3f;
            flicker.color = new Color(0f, 0f, 0f, flickerAmount * n);
        }
    }

    IEnumerator Fade(float from, float to, float time)
    {
        fade.raycastTarget = true;
        for (float e = 0f; e < time; e += Time.unscaledDeltaTime)
        {
            fade.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, to, e / time));
            yield return null;
        }
        fade.color = new Color(0f, 0f, 0f, to);
        fade.raycastTarget = to > 0.5f;
    }

    // 배경을 화면에 꽉 차게(잘려도 빈 곳 없이) 맞춤
    void FitContent()
    {
        if (canvasRect == null) return;
        var size = canvasRect.rect.size;
        float s = Mathf.Max(size.x / BgW, size.y / BgH);
        content.localScale = new Vector3(s, s, 1f);
    }

    // ------------------------------------------------------------------ UI 만들기
    static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }

    void Build()
    {
        var canvasGo = new GameObject("MainMenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        canvasRect = canvasGo.GetComponent<RectTransform>();

        // 검은 바탕
        var black = MakeImage("Black", canvasGo.transform, Color.black);
        Stretch(black.rectTransform);

        // 배경 그림 좌표계 (1850 x 1040, 가운데 기준)
        var contentGo = new GameObject("Content", typeof(RectTransform));
        contentGo.transform.SetParent(canvasGo.transform, false);
        content = contentGo.GetComponent<RectTransform>();
        content.anchorMin = content.anchorMax = content.pivot = new Vector2(0.5f, 0.5f);
        content.sizeDelta = new Vector2(BgW, BgH);

        var bgGo = new GameObject("Background", typeof(RectTransform), typeof(RawImage));
        bgGo.transform.SetParent(content, false);
        var bg = bgGo.GetComponent<RawImage>();
        bg.texture = Resources.Load<Texture2D>("UI/MainMenuBG");
        bg.raycastTarget = false;
        if (bg.texture == null) bg.color = new Color(0.1f, 0.08f, 0.06f);
        bgRect = bg.rectTransform;
        Stretch(bgRect);
        bgRect.pivot = new Vector2(0.62f, 0.55f); // 할머니 쪽으로 살짝 다가가는 느낌

        flicker = MakeImage("Flicker", content, Color.clear);
        flicker.rectTransform.anchorMin = Vector2.zero; flicker.rectTransform.anchorMax = Vector2.one;
        flicker.rectTransform.offsetMin = new Vector2(-400, -400); flicker.rectTransform.offsetMax = new Vector2(400, 400);

        lineTex = MakeLineTexture();

        // ---- 메인 메뉴
        mainGroup = MakeGroup("Main");
        AddItem(mainItems, mainGroup.transform, "START GAME", 140, 470, 64, OnStartGame);
        AddItem(mainItems, mainGroup.transform, "MULTI-PLAY", 140, 555, 64, OnMultiPlay);
        AddItem(mainItems, mainGroup.transform, "OPTIONS", 140, 640, 64, OnOptions);
        AddItem(mainItems, mainGroup.transform, "EXIT", 140, 890, 64, OnExit);
        // START GAME / MULTI-PLAY 에 마우스를 올리면 오른쪽에 연하게 최고 탈출 기록 (솔로 / 멀티 따로)
        for (int i = 0; i < 2 && i < mainItems.Count; i++)
        {
            var it = mainItems[i];
            string bestLabel = "BEST TIME  " + EscapeRecord.Format(EscapeRecord.Best(i == 1));
            it.best = MakeText("BestTime", it.rect, bestLabel, 30, font, TextAnchor.MiddleLeft);
            var br = it.best.rectTransform;
            br.anchorMin = br.anchorMax = new Vector2(0f, 0.5f);
            br.pivot = new Vector2(0f, 0.5f);
            br.sizeDelta = new Vector2(400, 50);
            it.best.color = new Color(0.86f, 0.78f, 0.64f, 0f);
        }

        // ---- 설정
        optionsGroup = MakeGroup("Options");
        var head = MakeText("Header", optionsGroup.transform, "OPTIONS", 58, font, TextAnchor.MiddleLeft);
        PlaceTopLeft(head.rectTransform, 140, 450, 600, 80);
        head.color = HoverColor;

        float sens = PlayerPrefs.GetFloat(PauseMenu.SensitivityKey, PauseMenu.DefaultSensitivity);
        sensValue = MakeSliderRow(optionsGroup.transform, "SENSITIVITY", 560, PauseMenu.MinSensitivity, PauseMenu.MaxSensitivity, sens, v =>
        {
            PlayerPrefs.SetFloat(PauseMenu.SensitivityKey, v);
            sensValue.text = v.ToString("0.00");
        });
        sensValue.text = sens.ToString("0.00");

        float vol = PlayerPrefs.GetFloat(PauseMenu.VolumeKey, 1f);
        volValue = MakeSliderRow(optionsGroup.transform, "VOLUME", 650, 0f, 1f, vol, v =>
        {
            PlayerPrefs.SetFloat(PauseMenu.VolumeKey, v);
            AudioListener.volume = v;
            volValue.text = Mathf.RoundToInt(v * 100f) + "%";
        });
        volValue.text = Mathf.RoundToInt(vol * 100f) + "%";

        AddItem(optionItems, optionsGroup.transform, "BACK", 140, 890, 64, () => { PlayerPrefs.Save(); SetOptions(false); });
        optionsGroup.SetActive(false);

        // ---- 안내 문구 (COMING SOON 등)
        toast = MakeText("Toast", content, "", 34, font, TextAnchor.MiddleLeft);
        PlaceTopLeft(toast.rectTransform, 150, 980, 900, 50);
        toast.color = new Color(0.85f, 0.7f, 0.5f, 0f);

        // ---- 화면 전환용 검은 막
        fade = MakeImage("Fade", canvasGo.transform, Color.black);
        Stretch(fade.rectTransform);
    }

    GameObject MakeGroup(string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(content, false);
        Stretch(go.GetComponent<RectTransform>());
        return go;
    }

    void AddItem(List<Item> list, Transform parent, string label, float x, float y, int size, System.Action action)
    {
        var it = new Item { label = label, action = action, baseX = x };
        int index = list.Count;

        var go = new GameObject(label, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var hit = go.GetComponent<Image>();
        hit.color = new Color(0, 0, 0, 0); // 투명한 클릭 영역
        it.rect = go.GetComponent<RectTransform>();
        PlaceTopLeft(it.rect, x, y, 560, 84);

        it.text = MakeText("Text", go.transform, label, size, font, TextAnchor.MiddleLeft);
        Stretch(it.text.rectTransform);
        it.text.color = NormalColor;
        var shadow = it.text.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0, 0, 0, 0.8f);
        shadow.effectDistance = new Vector2(2, -2);
        it.glow = it.text.gameObject.AddComponent<Outline>();
        it.glow.effectDistance = new Vector2(1.5f, 1.5f);
        it.glow.effectColor = GlowColor;

        var lineGo = new GameObject("Line", typeof(RectTransform), typeof(Image));
        lineGo.transform.SetParent(go.transform, false);
        it.line = lineGo.GetComponent<Image>();
        if (lineSprite == null)
            lineSprite = Sprite.Create(lineTex, new Rect(0, 0, lineTex.width, lineTex.height), new Vector2(0.5f, 0.5f));
        it.line.sprite = lineSprite;
        it.line.raycastTarget = false;
        it.line.color = new Color(0.95f, 0.85f, 0.7f, 0f);
        var lr = it.line.rectTransform;
        lr.anchorMin = lr.anchorMax = new Vector2(0f, 0.5f);
        lr.pivot = new Vector2(0f, 0.5f);
        lr.anchoredPosition = new Vector2(-6f, -size * 0.42f);
        lr.sizeDelta = new Vector2(0f, 3f);

        var btn = go.AddComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(() => { if (!busy) it.action?.Invoke(); });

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
        var l = MakeText(label, parent, label, 38, font, TextAnchor.MiddleLeft);
        PlaceTopLeft(l.rectTransform, 145, y, 330, 60);
        l.color = NormalColor;

        var go = new GameObject(label + "Slider", typeof(RectTransform), typeof(Slider));
        go.transform.SetParent(parent, false);
        PlaceTopLeft(go.GetComponent<RectTransform>(), 480, y, 300, 36);

        var bgImg = MakeImage("Background", go.transform, new Color(0.25f, 0.22f, 0.19f, 0.9f));
        bgImg.rectTransform.anchorMin = new Vector2(0, 0.44f); bgImg.rectTransform.anchorMax = new Vector2(1, 0.56f);
        bgImg.rectTransform.offsetMin = bgImg.rectTransform.offsetMax = Vector2.zero;

        var fillArea = new GameObject("Fill Area", typeof(RectTransform));
        fillArea.transform.SetParent(go.transform, false);
        var far = fillArea.GetComponent<RectTransform>();
        far.anchorMin = new Vector2(0, 0.44f); far.anchorMax = new Vector2(1, 0.56f);
        far.offsetMin = far.offsetMax = Vector2.zero;
        var fill = MakeImage("Fill", fillArea.transform, new Color(0.8f, 0.6f, 0.38f));
        fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = new Vector2(0, 1);
        fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;

        var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleArea.transform.SetParent(go.transform, false);
        var har = handleArea.GetComponent<RectTransform>();
        har.anchorMin = Vector2.zero; har.anchorMax = Vector2.one;
        har.offsetMin = new Vector2(8, 0); har.offsetMax = new Vector2(-8, 0);
        var handle = MakeImage("Handle", handleArea.transform, new Color(0.95f, 0.9f, 0.8f));
        handle.rectTransform.sizeDelta = new Vector2(14, 0);
        handle.rectTransform.anchorMin = Vector2.zero; handle.rectTransform.anchorMax = new Vector2(0, 1);
        handle.raycastTarget = true;

        var s = go.GetComponent<Slider>();
        s.fillRect = fill.rectTransform;
        s.handleRect = handle.rectTransform;
        s.targetGraphic = handle;
        s.minValue = min; s.maxValue = max;
        s.value = value;
        s.onValueChanged.AddListener(onChange);
        var nav = s.navigation; nav.mode = Navigation.Mode.None; s.navigation = nav;

        var v = MakeText(label + "Value", parent, "", 34, font, TextAnchor.MiddleLeft);
        PlaceTopLeft(v.rectTransform, 800, y, 140, 60);
        v.color = NormalColor;
        return v;
    }

    // ------------------------------------------------------------------ 헬퍼
    static Texture2D MakeLineTexture()
    {
        // 왼쪽은 진하고 오른쪽으로 갈수록 사라지는 가는 선
        var t = new Texture2D(128, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < 128; x++)
        {
            float u = x / 127f;
            float a = Mathf.Clamp01(u * 8f) * (1f - u) * (1f - u);
            for (int y = 0; y < 4; y++)
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a * (y == 0 || y == 3 ? 0.4f : 1f)));
        }
        t.Apply();
        return t;
    }

    static Image MakeImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static Text MakeText(string name, Transform parent, string text, int size, Font f, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = f; t.text = text; t.fontSize = size; t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    // 배경 그림 기준 왼쪽 위에서 (x, y) 위치. y 는 글자 줄의 가운데.
    static void PlaceTopLeft(RectTransform r, float x, float y, float w, float h)
    {
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
        r.pivot = new Vector2(0f, 0.5f);
        r.anchoredPosition = new Vector2(x, -y);
        r.sizeDelta = new Vector2(w, h);
    }

    static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }
}
