using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 할머니에게 잡힌 뒤 나오는 GAME OVER 화면.
///   GAME OVER
///   CONTINUE?
///   *YES*   NO
/// YES → 화면이 어두워지면서 게임 처음부터 다시 / NO → 메인 메뉴로.
/// 마우스 또는 ← → (A/D) + Enter 로 선택.  GameOverScreen.Show() 로 띄움.
/// </summary>
public class GameOverScreen : MonoBehaviour
{
    public static string mainMenuScene = "MainMenu";

    static readonly Color TitleColor = new Color(0.82f, 0.1f, 0.08f);
    static readonly Color AskColor = new Color(0.42f, 0.06f, 0.05f);
    static readonly Color OnColor = new Color(0.95f, 0.22f, 0.16f);
    static readonly Color OffColor = new Color(0.5f, 0.1f, 0.08f);

    Font font;
    CanvasGroup group;
    Image background;
    Image fade;
    Text yesText, noText, askText, statusText;
    static bool Multi => PlayerNetSync.Active && MultiplayerGame.Instance != null;
    int selected = 0;   // 0 = YES, 1 = NO
    bool ready, busy;

    public static void Show()
    {
        if (FindFirstObjectByType<GameOverScreen>() != null) return;
        new GameObject("GameOverScreen").AddComponent<GameOverScreen>();
    }

    void Awake()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        font = Resources.Load<Font>("Fonts/Cinzel");
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (FindFirstObjectByType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        Build();
        StartCoroutine(Appear());
        StartCoroutine(PlayMusicBoxSong());
    }

    [Header("GAME OVER 음악 (오르골 노래)")]
    public string musicPath = "Audio/spencer_y.k._-_witchs_dancing_doll";
    [Range(0f, 1f)] public float musicVolume = 0.25f;

    // GAME OVER 가 뜨면 오르골 노래가 천천히 깔림 (솔로 / 멀티 공통)
    IEnumerator PlayMusicBoxSong()
    {
        var clip = Resources.Load<AudioClip>(musicPath);
        if (clip == null) yield break;
        // 집 안에서 켜져 있던 오르골은 꺼서 노래가 겹치지 않게
        foreach (var box in FindObjectsByType<MusicBox>(FindObjectsSortMode.None))
            if (box != null && box.IsPlaying) box.TurnOff();
        var src = gameObject.AddComponent<AudioSource>();
        src.clip = clip;
        src.loop = true;
        src.spatialBlend = 0f;
        src.ignoreListenerPause = true;
        src.volume = 0f;
        src.Play();
        for (float t = 0f; t < 2.5f; t += Time.unscaledDeltaTime)
        {
            if (src == null) yield break;
            src.volume = Mathf.Lerp(0f, musicVolume, t / 2.5f);
            yield return null;
        }
        if (src != null) src.volume = musicVolume;
    }

    IEnumerator Appear()
    {
        // CAUGHT! 는 빠르게 사라지고, 검은 화면이 서서히 덮인 뒤 → 글자가 나타남
        group.alpha = 0f;
        var caught = GameObject.Find("CaughtCanvas");
        CanvasGroup caughtGroup = null;
        if (caught != null)
        {
            caughtGroup = caught.GetComponent<CanvasGroup>();
            if (caughtGroup == null) caughtGroup = caught.AddComponent<CanvasGroup>();
        }
        const float bgTime = 0.8f, caughtFade = 0.4f;
        for (float t = 0f; t < bgTime; t += Time.unscaledDeltaTime)
        {
            if (caughtGroup != null) caughtGroup.alpha = 1f - Mathf.Clamp01(t / caughtFade);
            background.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, t / bgTime));
            yield return null;
        }
        background.color = Color.black;
        if (caught != null) Destroy(caught);
        for (float t = 0f; t < 0.8f; t += Time.unscaledDeltaTime)
        {
            group.alpha = Mathf.SmoothStep(0f, 1f, t / 0.8f);
            yield return null;
        }
        group.alpha = 1f;
        ready = true;
    }

    void Update()
    {
        // 다른 스크립트가 커서를 잠가도 이 화면에서는 항상 보이게
        if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        if (!ready || busy) return;

        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) Select(0);
            if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) Select(1);
            if (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) Choose(selected);
        }

        if (Multi) UpdateMulti();
        // 선택된 쪽은 살짝 깜빡임
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 5f);
        yesText.color = selected == 0 ? OnColor * pulse : OffColor;
        noText.color = selected == 1 ? OnColor * pulse : OffColor;
        var mg = MultiplayerGame.Instance;
        if (Multi && mg.FriendLeft)
        {
            yesText.gameObject.SetActive(false);
            selected = 1;
            noText.text = "*" + Loc.T("MAIN MENU") + "*";
            noText.rectTransform.anchoredPosition = new Vector2(0, -140);
            return;
        }
        string yes = Loc.T("YES"), no = Loc.T("NO");
        yesText.text = selected == 0 ? "*" + yes + "*" : yes;
        noText.text = selected == 1 ? "*" + no + "*" : no;
    }

    void UpdateMulti()
    {
        var mg = MultiplayerGame.Instance;
        string friend = string.IsNullOrEmpty(mg.FriendDisplayName) ? Loc.T("Friend") : mg.FriendDisplayName;
        if (mg.FriendLeft)
        {
            askText.text = Loc.F("{0} has left.", friend);
            askText.font = statusText.font;
            statusText.text = "";
            return;
        }
        statusText.text = MultiplayerGame.MyName + (mg.MyVote == 1 ? "  \u2714" : "  ...") + "          "
                        + friend + (mg.FriendVote == 1 ? "  \u2714" : "  ...");
    }

    void Select(int i) { if (!busy) selected = i; }

    void Choose(int i)
    {
        if (!ready || busy) return;
        if (Multi)
        {
            var mg = MultiplayerGame.Instance;
            if (i == 0 && !mg.FriendLeft) { if (mg.MyVote != 1) MultiplayerGame.Vote(true); return; }   // YES: 친구도 누르면 같이 다시 시작
            busy = true;
            StartCoroutine(LeaveMulti());
            return;
        }
        busy = true;
        selected = i;
        StartCoroutine(Leave(i == 0));
    }

    IEnumerator LeaveMulti()
    {
        fade.raycastTarget = true;
        for (float t = 0f; t < 0.6f; t += Time.unscaledDeltaTime)
        {
            fade.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, t / 0.6f));
            yield return null;
        }
        MultiplayerGame.LeaveToMenu();
    }

    IEnumerator Leave(bool retry)
    {
        fade.raycastTarget = true;
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime)
        {
            fade.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        fade.color = Color.black;
        yield return null;
        Time.timeScale = 1f;

        if (!retry)
        {
            if (Application.CanStreamedLevelBeLoaded(mainMenuScene)) { SceneManager.LoadScene(mainMenuScene); yield break; }
#if UNITY_EDITOR
            // Build Settings 에 없어도 에디터에서는 씬 파일로 직접 불러오기
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets(mainMenuScene + " t:Scene"))
            {
                var path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) != mainMenuScene) continue;
                UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
                yield break;
            }
#endif
            Debug.LogWarning("[GameOver] 메인 메뉴 씬을 찾지 못해서 게임을 다시 시작합니다: " + mainMenuScene);
        }
        // 다시 하기: 지금 씬을 처음부터
        var scene = SceneManager.GetActiveScene();
        if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
#if UNITY_EDITOR
        else UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#endif
    }

    // ------------------------------------------------------------------ UI
    void Build()
    {
        var canvasGo = new GameObject("GameOverCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 400;   // CAUGHT!(300), 일시정지 메뉴(200) 보다 위
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        // 검은 배경 (글자와 따로 → 글자가 투명해도 배경은 그대로 덮임)
        var backGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
        backGo.transform.SetParent(canvasGo.transform, false);
        Stretch(backGo.GetComponent<RectTransform>());
        background = backGo.GetComponent<Image>();
        background.color = new Color(0, 0, 0, 0);

        var bgGo = new GameObject("Texts", typeof(RectTransform), typeof(CanvasGroup));
        bgGo.transform.SetParent(canvasGo.transform, false);
        Stretch(bgGo.GetComponent<RectTransform>());
        group = bgGo.GetComponent<CanvasGroup>();

        var title = MakeText(bgGo.transform, "GAME OVER", 150, TitleColor, new Vector2(0, 150));
        var glow = title.gameObject.AddComponent<Outline>();
        glow.effectColor = new Color(0.4f, 0f, 0f, 0.6f);
        glow.effectDistance = new Vector2(3, -3);
        askText = MakeText(bgGo.transform, "CONTINUE?", 60, AskColor, new Vector2(0, -20));

        yesText = MakeText(bgGo.transform, "*YES*", 64, OnColor, new Vector2(-170, -140));
        noText = MakeText(bgGo.transform, "NO", 64, OffColor, new Vector2(170, -140));
        MakeButton(yesText, 0);
        MakeButton(noText, 1);
        // 멀티: YES / NO 아래에 누가 YES 를 눌렀는지 (이름 ✔)
        statusText = MakeText(bgGo.transform, "", 40, AskColor, new Vector2(0, -250));
        statusText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var fadeGo = new GameObject("Fade", typeof(RectTransform), typeof(Image));
        fadeGo.transform.SetParent(canvasGo.transform, false);
        Stretch(fadeGo.GetComponent<RectTransform>());
        fade = fadeGo.GetComponent<Image>();
        fade.color = new Color(0, 0, 0, 0);
        fade.raycastTarget = false;
    }

    Text MakeText(Transform parent, string s, int size, Color c, Vector2 pos)
    {
        var go = new GameObject(s, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var r = go.GetComponent<RectTransform>();
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = pos;
        r.sizeDelta = new Vector2(1400, size * 1.6f);
        var t = go.GetComponent<Text>();
        t.font = font; t.text = s; t.fontSize = size; t.color = c;
        Loc.Bind(t, s);   // 언어 설정
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    void MakeButton(Text label, int index)
    {
        // 글자 주변 투명한 클릭 영역
        var r = label.rectTransform;
        r.sizeDelta = new Vector2(280, 100);
        label.raycastTarget = true;
        var btn = label.gameObject.AddComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(() => Choose(index));
        var trig = label.gameObject.AddComponent<EventTrigger>();
        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => Select(index));
        trig.triggers.Add(enter);
    }

    static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(-40, -40); r.offsetMax = new Vector2(40, 40);   // 화면보다 살짝 크게
    }
}
