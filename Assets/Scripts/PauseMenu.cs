using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Esc 일시정지 / 설정 창.
///  - Esc : 열기 / 닫기,  오른쪽 위 X 버튼 또는 Resume 버튼 : 닫고 게임 이어하기
///  - 마우스 감도, 전체 소리 크기 조절 (PlayerPrefs 에 저장돼서 다음 실행에도 유지)
/// 플레이어(FirstPersonController)가 시작할 때 자동으로 만들어지므로 따로 배치할 필요 없음.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    public const string SensitivityKey = "MouseSensitivity";
    public const string VolumeKey = "MasterVolume";
    public const float DefaultSensitivity = 0.2f;
    public const float MinSensitivity = 0.02f;
    public const float MaxSensitivity = 1.0f;

    public static bool IsPaused { get; private set; }

    GameObject root;
    Text sensValue, volValue;
    Font font;

    public static void EnsureExists()
    {
        if (FindFirstObjectByType<PauseMenu>() == null)
            new GameObject("PauseMenu").AddComponent<PauseMenu>();
    }

    void Awake()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        AudioListener.volume = PlayerPrefs.GetFloat(VolumeKey, 1f);
        EnsureEventSystem();
        Build();
        SetPaused(false);
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            SetPaused(!IsPaused);
    }

    void OnDestroy()
    {
        if (IsPaused) { Time.timeScale = 1f; IsPaused = false; }
    }

    public void SetPaused(bool paused)
    {
        IsPaused = paused;
        root.SetActive(paused);
        Time.timeScale = paused ? 0f : 1f;
        FirstPersonController.SetCursorLocked(!paused);
    }

    // ------------------------------------------------------------------ 설정 적용
    void OnSensitivityChanged(float v)
    {
        PlayerPrefs.SetFloat(SensitivityKey, v);
        foreach (var p in FindObjectsByType<FirstPersonController>())
            p.mouseSensitivity = v;
        sensValue.text = v.ToString("0.00");
    }

    void OnVolumeChanged(float v)
    {
        PlayerPrefs.SetFloat(VolumeKey, v);
        AudioListener.volume = v;
        volValue.text = Mathf.RoundToInt(v * 100f) + "%";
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

        // 화면 어둡게
        root = MakeImage("Dim", canvasGo.transform, new Color(0f, 0f, 0f, 0.6f));
        Stretch(root.GetComponent<RectTransform>());

        // 패널
        var panel = MakeImage("Panel", root.transform, new Color(0.09f, 0.08f, 0.07f, 0.96f));
        var pr = panel.GetComponent<RectTransform>();
        pr.sizeDelta = new Vector2(640, 420);
        panel.AddComponent<Outline>().effectColor = new Color(0.55f, 0.42f, 0.28f, 0.9f);

        // 제목
        var title = MakeText("Title", panel.transform, "SETTINGS", 40, TextAnchor.MiddleLeft);
        Place(title, new Vector2(0, 1), new Vector2(40, -45), new Vector2(400, 60));

        // X 버튼 (오른쪽 위)
        var close = MakeButton("CloseButton", panel.transform, "X", 34, () => SetPaused(false));
        Place(close, new Vector2(1, 1), new Vector2(-45, -45), new Vector2(56, 56));

        // 감도
        float sens = PlayerPrefs.GetFloat(SensitivityKey, DefaultSensitivity);
        MakeRow(panel.transform, "Mouse Sensitivity", -150, MinSensitivity, MaxSensitivity, sens,
                OnSensitivityChanged, out sensValue);
        sensValue.text = sens.ToString("0.00");

        // 소리
        float vol = PlayerPrefs.GetFloat(VolumeKey, 1f);
        MakeRow(panel.transform, "Volume", -240, 0f, 1f, vol, OnVolumeChanged, out volValue);
        volValue.text = Mathf.RoundToInt(vol * 100f) + "%";

        // 이어하기
        var resume = MakeButton("ResumeButton", panel.transform, "RESUME", 30, () => SetPaused(false));
        Place(resume, new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(260, 64));
    }

    void MakeRow(Transform parent, string label, float y, float min, float max, float value,
                 UnityEngine.Events.UnityAction<float> onChange, out Text valueText)
    {
        var l = MakeText(label + "Label", parent, label, 28, TextAnchor.MiddleLeft);
        Place(l, new Vector2(0, 1), new Vector2(40, y), new Vector2(240, 50));

        var slider = MakeSlider(label + "Slider", parent, min, max, value);
        Place(slider.gameObject, new Vector2(0, 1), new Vector2(290, y), new Vector2(220, 30));
        slider.onValueChanged.AddListener(onChange);

        var v = MakeText(label + "Value", parent, "", 26, TextAnchor.MiddleRight);
        Place(v, new Vector2(1, 1), new Vector2(-40, y), new Vector2(90, 50));
        valueText = v.GetComponent<Text>();
    }

    // ------------------------------------------------------------------ UI 헬퍼
    GameObject MakeImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = color;
        return go;
    }

    GameObject MakeText(string name, Transform parent, string text, int size, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = font; t.text = text; t.fontSize = size; t.alignment = align;
        t.color = new Color(0.93f, 0.89f, 0.82f);
        t.raycastTarget = false;
        return go;
    }

    GameObject MakeButton(string name, Transform parent, string label, int size, UnityEngine.Events.UnityAction onClick)
    {
        var go = MakeImage(name, parent, new Color(0.25f, 0.18f, 0.12f, 1f));
        var b = go.AddComponent<Button>();
        var colors = b.colors;
        colors.highlightedColor = new Color(1.35f, 1.3f, 1.25f);
        colors.pressedColor = new Color(0.7f, 0.7f, 0.7f);
        b.colors = colors;
        b.onClick.AddListener(onClick);
        var t = MakeText("Text", go.transform, label, size, TextAnchor.MiddleCenter);
        Stretch(t.GetComponent<RectTransform>());
        return go;
    }

    Slider MakeSlider(string name, Transform parent, float min, float max, float value)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Slider));
        go.transform.SetParent(parent, false);

        var bg = MakeImage("Background", go.transform, new Color(0.2f, 0.18f, 0.16f));
        var bgr = bg.GetComponent<RectTransform>();
        bgr.anchorMin = new Vector2(0, 0.35f); bgr.anchorMax = new Vector2(1, 0.65f);
        bgr.offsetMin = bgr.offsetMax = Vector2.zero;

        var fillArea = new GameObject("Fill Area", typeof(RectTransform));
        fillArea.transform.SetParent(go.transform, false);
        var far = fillArea.GetComponent<RectTransform>();
        far.anchorMin = new Vector2(0, 0.35f); far.anchorMax = new Vector2(1, 0.65f);
        far.offsetMin = far.offsetMax = Vector2.zero;
        var fill = MakeImage("Fill", fillArea.transform, new Color(0.75f, 0.52f, 0.28f));
        var fr = fill.GetComponent<RectTransform>();
        fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(0, 1);
        fr.offsetMin = fr.offsetMax = Vector2.zero;

        var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleArea.transform.SetParent(go.transform, false);
        var har = handleArea.GetComponent<RectTransform>();
        har.anchorMin = Vector2.zero; har.anchorMax = Vector2.one;
        har.offsetMin = new Vector2(10, 0); har.offsetMax = new Vector2(-10, 0);
        var handle = MakeImage("Handle", handleArea.transform, new Color(0.95f, 0.9f, 0.8f));
        var hr = handle.GetComponent<RectTransform>();
        hr.sizeDelta = new Vector2(20, 0);
        hr.anchorMin = new Vector2(0, 0); hr.anchorMax = new Vector2(0, 1);

        var s = go.GetComponent<Slider>();
        s.fillRect = fr;
        s.handleRect = hr;
        s.targetGraphic = handle.GetComponent<Image>();
        s.direction = Slider.Direction.LeftToRight;
        s.minValue = min; s.maxValue = max;
        s.value = value;
        return s;
    }

    static void Place(GameObject go, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var r = go.GetComponent<RectTransform>();
        r.anchorMin = r.anchorMax = anchor;
        r.pivot = new Vector2(anchor.x == 1 ? 1 : anchor.x == 0 ? 0 : 0.5f, 0.5f);
        r.anchoredPosition = pos;
        r.sizeDelta = size;
    }

    static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }
}
