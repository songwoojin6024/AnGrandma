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
///  - MULTI-PLAY : 이름 입력 → 방 만들기(코드 생김) / 코드로 참가 → 대기실 → 방장이 START (MultiplayerSession)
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
    readonly List<Item> multiItems = new List<Item>();
    readonly List<Item> joinItems = new List<Item>();
    readonly List<Item> lobbyItems = new List<Item>();
    GameObject multiGroup, joinGroup, lobbyGroup;
    InputField nameInput, codeInput;
    Text lobbyCode, lobbyStatus;
    readonly Text[] lobbyPlayers = new Text[MultiplayerSession.MaxPlayers];
    Item startItem;
    bool leftByHost;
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

        // 게임에서 메인 화면으로 돌아왔으면 멀티 방에서 나감 (일시정지 MAIN MENU 등)
        if (MultiplayerSession.Instance != null && MultiplayerSession.Instance.InRoom) _ = MultiplayerSession.Instance.LeaveAsync();
        EscapeRecord.IsMultiplayer = false;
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
        if (!TypingInInput()) HandleKeyboard();
        UpdateLobby();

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
        EscapeRecord.IsMultiplayer = false;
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

    // ------------------------------------------------------------------ 멀티플레이
    void OnMultiPlay() => ShowGroup(multiGroup, multiItems);

    string PlayerName()
    {
        string n = nameInput != null ? nameInput.text.Trim() : "";
        return n;
    }

    bool CheckName()
    {
        string n = PlayerName();
        if (n.Length == 0) { ShowToast("Enter your name first."); nameInput.ActivateInputField(); return false; }
        PlayerPrefs.SetString(MultiplayerSession.NameKey, n);
        PlayerPrefs.Save();
        return true;
    }

    async void OnCreateRoom()
    {
        if (busy || !CheckName()) return;
        busy = true;
        ShowToast("Creating a room...", 30f);
        var ms = MultiplayerSession.EnsureExists();
        bool ok = await ms.CreateAsync(PlayerName());
        busy = false;
        if (this == null) return;
        if (!ok) { ShowToast("Couldn't create a room. Check your internet."); return; }
        ShowToast("", 0f);
        EnterLobby();
    }

    void OnJoinRoom()
    {
        if (busy || !CheckName()) return;
        ShowGroup(joinGroup, joinItems);
        codeInput.text = "";
        codeInput.ActivateInputField();
    }

    async void OnJoinWithCode()
    {
        if (busy) return;
        string code = codeInput.text.Trim();
        if (code.Length < 4) { ShowToast("Enter the room code."); codeInput.ActivateInputField(); return; }
        busy = true;
        ShowToast("Joining...", 30f);
        var ms = MultiplayerSession.EnsureExists();
        bool ok = await ms.JoinAsync(code, PlayerName());
        busy = false;
        if (this == null) return;
        if (!ok) { ShowToast("Room not found, or it's full."); codeInput.ActivateInputField(); return; }
        ShowToast("", 0f);
        EnterLobby();
    }

    void EnterLobby()
    {
        var ms = MultiplayerSession.Instance;
        leftByHost = false;
        ms.Disconnected -= OnHostLeft;
        ms.Disconnected += OnHostLeft;
        lobbyCode.text = ms.Code;
        startItem.rect.gameObject.SetActive(ms.IsHost);   // START 는 방장만
        ShowGroup(lobbyGroup, lobbyItems);
        UpdateLobby();
    }

    void OnHostLeft() => leftByHost = true;

    void UpdateLobby()
    {
        if (lobbyGroup == null || !lobbyGroup.activeSelf) return;
        var ms = MultiplayerSession.Instance;
        if (leftByHost || ms == null || !ms.InRoom)
        {
            leftByHost = false;
            ShowGroup(multiGroup, multiItems);
            ShowToast("The host has left the room.");
            return;
        }
        var players = ms.Players();
        // 방장이 위, 참가자가 아래
        players.Sort((a, b) => b.isHost.CompareTo(a.isHost));
        bool connected = ms.ConnectedCount >= MultiplayerSession.MaxPlayers;   // 이름만 뜨고 아직 연결 중일 수 있음
        for (int i = 0; i < lobbyPlayers.Length; i++)
        {
            if (i < players.Count)
            {
                var p = players[i];
                bool ready = p.isHost || connected;
                lobbyPlayers[i].text = (i + 1) + ".  " + p.name + (p.isMe ? "  " + Loc.T("(You)") : "") + (ready ? "   \u2714" : "   " + Loc.T("connecting..."));
                lobbyPlayers[i].color = HoverColor;
            }
            else
            {
                lobbyPlayers[i].text = (i + 1) + ".  " + Loc.T("waiting...");
                lobbyPlayers[i].color = new Color(NormalColor.r, NormalColor.g, NormalColor.b, 0.6f);
            }
        }
        bool full = players.Count >= MultiplayerSession.MaxPlayers && connected;
        lobbyStatus.text = Loc.T(ms.IsHost
            ? (full ? "Everyone's here. Press START." : "Send this code to your friend.")
            : "Waiting for the host to start...");
    }

    void OnCopyCode()
    {
        var ms = MultiplayerSession.Instance;
        if (ms == null || !ms.InRoom) return;
        GUIUtility.systemCopyBuffer = ms.Code;
        ShowToast("Code copied!");
    }

    void OnLobbyStart()
    {
        var ms = MultiplayerSession.Instance;
        if (busy || ms == null || !ms.IsHost) return;
        if (ms.PlayerCount < MultiplayerSession.MaxPlayers) { ShowToast("Waiting for your friend to join..."); return; }
        if (ms.ConnectedCount < MultiplayerSession.MaxPlayers) { ShowToast("Your friend is still connecting..."); return; }
        busy = true;
        StartCoroutine(StartMulti());
    }

    IEnumerator StartMulti()
    {
        StartCoroutine(FadeMusic(0f, 1.2f));
        yield return Fade(0f, 1f, 1.0f);
        if (!MultiplayerSession.Instance.StartGame(gameSceneName))
        {
            busy = false;
            StartCoroutine(Fade(1f, 0f, 0.5f));
            ShowToast("Couldn't start the game.");
        }
    }

    async void OnLeaveLobby()
    {
        if (busy) return;
        var ms = MultiplayerSession.Instance;
        busy = true;
        if (ms != null) { ms.Disconnected -= OnHostLeft; await ms.LeaveAsync(); }
        busy = false;
        if (this == null) return;
        ShowGroup(multiGroup, multiItems);
    }

    void ShowGroup(GameObject group, List<Item> items)
    {
        mainGroup.SetActive(group == mainGroup);
        optionsGroup.SetActive(group == optionsGroup);
        multiGroup.SetActive(group == multiGroup);
        joinGroup.SetActive(group == joinGroup);
        lobbyGroup.SetActive(group == lobbyGroup);
        current = items;
        foreach (var it in current) it.hover = 0f;
        selected = -1;
        EventSystem.current?.SetSelectedGameObject(null);
    }

    static bool TypingInInput()
    {
        var sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        var input = sel != null ? sel.GetComponent<InputField>() : null;
        return input != null && input.isFocused;
    }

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

    void SetOptions(bool open) => ShowGroup(open ? optionsGroup : mainGroup, open ? optionItems : mainItems);

    void ShowToast(string msg, float seconds = 2.2f)
    {
        toast.text = Loc.T(msg);
        toastTimer = seconds;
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
        if (kb.escapeKey.wasPressedThisFrame)
        {
            if (current == optionItems) SetOptions(false);
            else if (current == multiItems) ShowGroup(mainGroup, mainItems);
            else if (current == joinItems) ShowGroup(multiGroup, multiItems);
            else if (current == lobbyItems) OnLeaveLobby();
        }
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
            string bestTime = EscapeRecord.Format(EscapeRecord.Best(i == 1));
            it.best = MakeText("BestTime", it.rect, "", 30, font, TextAnchor.MiddleLeft);
            Loc.Bind(it.best, "BEST TIME  {0}", bestTime);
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

        AddItem(optionItems, optionsGroup.transform, Loc.LanguageItemKey, 140, 750, 64, Loc.Toggle);   // 언어: 영어 / 한국어
        AddItem(optionItems, optionsGroup.transform, "BACK", 140, 890, 64, () => { PlayerPrefs.Save(); SetOptions(false); });
        optionsGroup.SetActive(false);

        // ---- 멀티플레이: 이름 + 방 만들기 / 참가
        multiGroup = MakeGroup("Multi");
        MakeHeader(multiGroup.transform, "MULTI-PLAY", 380);
        MakeLabel(multiGroup.transform, "YOUR NAME", 470);
        nameInput = MakeInput(multiGroup.transform, 140, 525, 520, "Enter your name", 12);
        nameInput.text = PlayerPrefs.GetString(MultiplayerSession.NameKey, "");
        AddItem(multiItems, multiGroup.transform, "CREATE ROOM", 140, 635, 64, OnCreateRoom);
        AddItem(multiItems, multiGroup.transform, "JOIN ROOM", 140, 720, 64, OnJoinRoom);
        AddItem(multiItems, multiGroup.transform, "BACK", 140, 890, 64, () => ShowGroup(mainGroup, mainItems));
        multiGroup.SetActive(false);

        // ---- 참가: 코드 입력
        joinGroup = MakeGroup("Join");
        MakeHeader(joinGroup.transform, "JOIN ROOM", 380);
        MakeLabel(joinGroup.transform, "ROOM CODE", 470);
        codeInput = MakeInput(joinGroup.transform, 140, 525, 420, "ABC123", 12);
        codeInput.onValueChanged.AddListener(v => { string up = v.ToUpperInvariant(); if (up != v) codeInput.text = up; });
        codeInput.onEndEdit.AddListener(_ => { var k = Keyboard.current; if (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) OnJoinWithCode(); });
        AddItem(joinItems, joinGroup.transform, "JOIN", 140, 635, 64, OnJoinWithCode);
        AddItem(joinItems, joinGroup.transform, "BACK", 140, 890, 64, () => ShowGroup(multiGroup, multiItems));
        joinGroup.SetActive(false);

        // ---- 대기실
        lobbyGroup = MakeGroup("Lobby");
        MakeLabel(lobbyGroup.transform, "ROOM CODE", 380);
        lobbyCode = MakeText("Code", lobbyGroup.transform, "", 72, koreanFont, TextAnchor.MiddleLeft);
        PlaceTopLeft(lobbyCode.rectTransform, 140, 450, 420, 90);
        lobbyCode.color = HoverColor;
        AddItem(lobbyItems, lobbyGroup.transform, "COPY", 560, 452, 40, OnCopyCode);
        for (int i = 0; i < lobbyPlayers.Length; i++)
        {
            lobbyPlayers[i] = MakeText("Player" + i, lobbyGroup.transform, "", 40, koreanFont, TextAnchor.MiddleLeft);
            PlaceTopLeft(lobbyPlayers[i].rectTransform, 145, 560 + i * 62, 700, 56);
        }
        lobbyStatus = MakeText("Status", lobbyGroup.transform, "", 30, font, TextAnchor.MiddleLeft);
        PlaceTopLeft(lobbyStatus.rectTransform, 145, 700, 800, 44);
        lobbyStatus.color = new Color(0.85f, 0.7f, 0.5f, 0.9f);
        AddItem(lobbyItems, lobbyGroup.transform, "START", 140, 790, 64, OnLobbyStart);
        startItem = lobbyItems[lobbyItems.Count - 1];
        AddItem(lobbyItems, lobbyGroup.transform, "LEAVE", 140, 890, 64, OnLeaveLobby);
        lobbyGroup.SetActive(false);

        // ---- 안내 문구 (COMING SOON 등)
        toast = MakeText("Toast", content, "", 34, font, TextAnchor.MiddleLeft);
        PlaceTopLeft(toast.rectTransform, 150, 980, 900, 50);
        toast.color = new Color(0.85f, 0.7f, 0.5f, 0f);

        // ---- 화면 전환용 검은 막
        fade = MakeImage("Fade", canvasGo.transform, Color.black);
        Stretch(fade.rectTransform);
    }

    void MakeHeader(Transform parent, string text, float y)
    {
        var h = MakeText("Header", parent, text, 58, font, TextAnchor.MiddleLeft);
        PlaceTopLeft(h.rectTransform, 140, y, 700, 80);
        h.color = HoverColor;
    }

    void MakeLabel(Transform parent, string text, float y)
    {
        var l = MakeText("Label", parent, text, 30, font, TextAnchor.MiddleLeft);
        PlaceTopLeft(l.rectTransform, 145, y, 500, 44);
        l.color = NormalColor;
    }

    // 글자 입력 칸 (이름 / 방 코드). 한글 이름도 보이게 기본 글꼴 사용
    InputField MakeInput(Transform parent, float x, float y, float w, string placeholder, int limit)
    {
        var go = new GameObject("Input", typeof(RectTransform), typeof(Image), typeof(InputField));
        go.transform.SetParent(parent, false);
        PlaceTopLeft(go.GetComponent<RectTransform>(), x, y, w, 72);
        var bgImg = go.GetComponent<Image>();
        bgImg.color = new Color(0f, 0f, 0f, 0.45f);
        bgImg.raycastTarget = true;
        var line = MakeImage("Underline", go.transform, new Color(0.8f, 0.6f, 0.38f, 0.8f));
        line.rectTransform.anchorMin = new Vector2(0, 0); line.rectTransform.anchorMax = new Vector2(1, 0);
        line.rectTransform.offsetMin = Vector2.zero; line.rectTransform.offsetMax = new Vector2(0, 3);

        var txt = MakeText("Text", go.transform, "", 40, koreanFont, TextAnchor.MiddleLeft);
        Stretch(txt.rectTransform);
        txt.rectTransform.offsetMin = new Vector2(18, 0); txt.rectTransform.offsetMax = new Vector2(-18, 0);
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.supportRichText = false;
        txt.color = HoverColor;
        var ph = MakeText("Placeholder", go.transform, placeholder, 34, koreanFont, TextAnchor.MiddleLeft);
        Stretch(ph.rectTransform);
        ph.rectTransform.offsetMin = new Vector2(18, 0); ph.rectTransform.offsetMax = new Vector2(-18, 0);
        ph.color = new Color(NormalColor.r, NormalColor.g, NormalColor.b, 0.4f);
        ph.fontStyle = FontStyle.Italic;

        var input = go.GetComponent<InputField>();
        input.textComponent = txt;
        input.placeholder = ph;
        input.characterLimit = limit;
        input.lineType = InputField.LineType.SingleLine;
        input.caretColor = HoverColor;
        input.selectionColor = new Color(0.8f, 0.6f, 0.38f, 0.4f);
        var nav = input.navigation; nav.mode = Navigation.Mode.None; input.navigation = nav;
        return input;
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
        Loc.Bind(t, text);   // 언어 설정 (고정 글자면 바꾸고, 한글이면 한글 글꼴)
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
