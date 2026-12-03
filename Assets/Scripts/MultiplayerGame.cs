using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 멀티플레이 판 진행 (잡힘 / 관전 / 둘 다 잡히면 GAME OVER / 참가자가 나가면 방장은 혼자 계속).
///  - 한 명이 잡히면: 그 사람은 쓰러지고 CAUGHT! → 잠시 뒤 친구를 따라다니며 관전
///  - 둘 다 잡히면: 방장이 판단해서 두 사람 모두 GAME OVER 화면
/// PlayerNetSync 가 멀티일 때 만듦. 솔로에서는 없음.
/// </summary>
public class MultiplayerGame : MonoBehaviour
{
    const string MsgGameOver = "AG_GameOver";
    const string MsgVote = "AG_Vote";
    const string MsgEscape = "AG_Escape";

    /// <summary>GAME OVER 에서 고른 것: -1 아직, 1 YES</summary>
    public int MyVote { get; private set; } = -1;
    public int FriendVote { get; private set; } = -1;
    /// <summary>친구가 나감 (NO / 창 닫기 / 연결 끊김)</summary>
    public bool FriendLeft { get; private set; }
    public string FriendDisplayName { get; private set; } = "";
    public static string MyName => PlayerPrefs.GetString(MultiplayerSession.NameKey, "You");
    GameObject leftOverlay;
    [Tooltip("친구 신호가 이 시간(초) 동안 없으면 나간 걸로 처리")]
    public float friendTimeout = 12f;
    bool leaving;   // 내가 나가는 중 (친구가 나간 걸로 착각하지 않게)
    public static MultiplayerGame Instance { get; private set; }

    NetworkManager nm;
    FirstPersonController me;
    bool spectating, gameOverSent, gameOverShown;
    Camera specCam;
    Text specText;
    float specYaw;

    public static void EnsureExists()
    {
        if (Instance != null || !PlayerNetSync.Active) return;
        Instance = new GameObject("MultiplayerGame").AddComponent<MultiplayerGame>();
    }

    void Start()
    {
        nm = NetworkManager.Singleton;
        if (nm == null || nm.CustomMessagingManager == null) { enabled = false; return; }
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgGameOver, (s, r) => ShowGameOver());
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgVote, OnVote);
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgEscape, (s, r) => OnFriendEscaped());
        FriendDisplayName = FriendName();
        // 친구가 나감 감지: 방장은 참가자 연결 끊김, 참가자는 방장이 나감
        nm.OnClientDisconnectCallback += OnClientDisconnect;
        if (MultiplayerSession.Instance != null) MultiplayerSession.Instance.Disconnected += OnFriendLeft;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (nm != null && nm.CustomMessagingManager != null)
        {
            nm.CustomMessagingManager.UnregisterNamedMessageHandler(MsgGameOver);
            nm.CustomMessagingManager.UnregisterNamedMessageHandler(MsgVote);
            nm.CustomMessagingManager.UnregisterNamedMessageHandler(MsgEscape);
        }
        if (nm != null) nm.OnClientDisconnectCallback -= OnClientDisconnect;
        if (MultiplayerSession.Instance != null) MultiplayerSession.Instance.Disconnected -= OnFriendLeft;
        if (specCam != null) Destroy(specCam.gameObject);
    }

    /// <summary>내가 잡힘 (GrandmaAI 가 호출). delay 초 뒤 친구 관전</summary>
    public static void OnLocalCaught(float delay)
    {
        EnsureExists();
        if (Instance != null) Instance.Invoke(nameof(BeginSpectate), delay);
    }

    void Update()
    {
        if (nm == null || !nm.IsListening) return;
        if (me == null) me = FindFirstObjectByType<FirstPersonController>();

        // 방장: 둘 다 잡혔는지 확인 → 두 사람 모두 GAME OVER
        var r = PlayerNetSync.RemoteTarget;
        if (nm.IsServer && !gameOverSent && me != null && me.IsDead && r != null && r.dead)
        {
            gameOverSent = true;
            var cmm = nm.CustomMessagingManager;
            using var w = new FastBufferWriter(4, Allocator.Temp);
            w.WriteValueSafe((byte)1);
            foreach (var id in nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) cmm.SendNamedMessage(MsgGameOver, id, w, NetworkDelivery.Reliable);
            Invoke(nameof(ShowGameOver), 2.5f);   // 마지막 CAUGHT! 를 잠깐 보여 준 뒤
        }

        // 친구 신호가 한동안 안 오면 (상대 Unity 가 튕기거나 연결이 끊김) 나간 걸로 처리
        if (!FriendLeft && !leaving && PlayerNetSync.LastReceiveTime > 0f
            && Time.unscaledTime - PlayerNetSync.LastReceiveTime > friendTimeout)
        {
            OnFriendLeft();
            if (nm.IsListening) nm.Shutdown();
        }

        if (spectating) UpdateSpectate();
    }

    // ------------------------------------------------------------------ 관전
    void BeginSpectate()
    {
        if (gameOverShown || GrandmaAI.GameOver) return;
        var remote = PlayerNetSync.Remote;
        var r = PlayerNetSync.RemoteTarget;
        if (remote == null || (r != null && r.dead)) return;   // 친구도 잡혔으면 곧 GAME OVER
        spectating = true;
        var go = new GameObject("SpectatorCamera");
        specCam = go.AddComponent<Camera>();
        specCam.depth = 40;
        specCam.nearClipPlane = 0.05f;
        var urp = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        urp.renderPostProcessing = true;
        specYaw = remote.eulerAngles.y;
        go.transform.position = remote.position + Vector3.up * 1.6f - remote.forward * 2.2f;
        go.AddComponent<SpectatorListener>();   // 소리도 친구 쪽에서 들림 (내 쓰러진 자리 소리 X)

        // 화면 아래 "관전 중" 표시
        var canvas = new GameObject("SpectateCanvas", typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 120;
        canvas.transform.SetParent(go.transform, false);
        var tgo = new GameObject("Text", typeof(RectTransform), typeof(Text));
        tgo.transform.SetParent(canvas.transform, false);
        var tr = tgo.GetComponent<RectTransform>();
        tr.anchorMin = new Vector2(0f, 0f); tr.anchorMax = new Vector2(1f, 0f); tr.pivot = new Vector2(0.5f, 0f);
        tr.anchoredPosition = new Vector2(0f, 40f); tr.sizeDelta = new Vector2(0f, 60f);
        specText = tgo.GetComponent<Text>();
        specText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        specText.fontSize = 30; specText.alignment = TextAnchor.MiddleCenter;
        specText.color = new Color(0.9f, 0.85f, 0.75f, 0.9f);
        specText.text = Loc.F("SPECTATING  {0}", FriendName());
        Loc.Bind(specText);
    }

    void UpdateSpectate()
    {
        var remote = PlayerNetSync.Remote;
        if (specCam == null || remote == null) return;
        // 친구 등 뒤에서 따라감 (벽에 박히면 앞으로 당김)
        specYaw = Mathf.LerpAngle(specYaw, remote.eulerAngles.y, 1f - Mathf.Exp(-4f * Time.deltaTime));
        Vector3 head = remote.position + Vector3.up * 1.3f;
        Vector3 back = Quaternion.Euler(15f, specYaw, 0f) * Vector3.back;
        float dist = 2.4f;
        foreach (var h in Physics.SphereCastAll(head, 0.2f, back, dist, ~0, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(remote) && h.distance < dist) dist = Mathf.Max(0.4f, h.distance - 0.1f);
        Vector3 want = head + back * dist;
        var t = specCam.transform;
        // 벽 때문에 더 가까이 와야 하면 바로 붙임 (부드럽게 따라가다 벽을 뚫고 보이지 않게)
        float curDist = Vector3.Distance(t.position, head);
        bool blocked = Physics.Linecast(head, t.position, out var lh, ~0, QueryTriggerInteraction.Ignore) && !lh.collider.transform.IsChildOf(remote);
        if (blocked || dist < curDist - 0.05f) t.position = want;
        else t.position = Vector3.Lerp(t.position, want, 1f - Mathf.Exp(-10f * Time.deltaTime));
        t.rotation = Quaternion.LookRotation(head - t.position);
    }

    /// <summary>관전 카메라에 귀를 옮김: 켜질 때 다른 AudioListener 를 끄고, 없어지면 다시 켬</summary>
    class SpectatorListener : MonoBehaviour
    {
        readonly System.Collections.Generic.List<AudioListener> others = new System.Collections.Generic.List<AudioListener>();
        void Awake()
        {
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (l.enabled) { l.enabled = false; others.Add(l); }
            gameObject.AddComponent<AudioListener>();
        }
        void OnDestroy()
        {
            foreach (var l in others) if (l != null) l.enabled = true;
        }
    }

    static string FriendName()
    {
        var ms = MultiplayerSession.Instance;
        if (ms == null) return "";
        foreach (var p in ms.Players()) if (!p.isMe) return p.name;
        return "";
    }

    // ------------------------------------------------------------------ 둘 다 잡힘
    void ShowGameOver()
    {
        if (gameOverShown) return;
        gameOverShown = true;
        spectating = false;
        if (specCam != null) Destroy(specCam.gameObject);
        GrandmaAI.EndGame();
        GameOverScreen.Show();
    }

    // ------------------------------------------------------------------ 메시지 보내기 (방장 ↔ 참가자)
    void SendAll(string msg, byte value)
    {
        var cmm = nm != null ? nm.CustomMessagingManager : null;
        if (cmm == null || !nm.IsListening) return;
        using var w = new FastBufferWriter(4, Allocator.Temp);
        w.WriteValueSafe(value);
        if (nm.IsServer)
        {
            foreach (var id in nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) cmm.SendNamedMessage(msg, id, w, NetworkDelivery.Reliable);
        }
        else cmm.SendNamedMessage(msg, NetworkManager.ServerClientId, w, NetworkDelivery.Reliable);
    }

    // ------------------------------------------------------------------ GAME OVER: 다시 하기 / 나가기
    /// <summary>GAME OVER 화면에서 YES / NO (GameOverScreen 이 호출)</summary>
    public static void Vote(bool yes)
    {
        if (Instance == null) return;
        if (!yes) { LeaveToMenu(); return; }
        Instance.MyVote = 1;
        Instance.SendAll(MsgVote, 1);
        Instance.TryRestart();
    }

    void OnVote(ulong sender, FastBufferReader r)
    {
        r.ReadValueSafe(out byte v);
        FriendVote = v;
        TryRestart();
    }

    // 둘 다 YES → 방장이 같은 집을 처음부터 다시 불러옴 (둘 다 같이)
    void TryRestart()
    {
        if (!nm.IsServer || !nm.IsListening || MyVote != 1 || FriendVote != 1 || FriendLeft) return;
        if (nm.ConnectedClientsIds.Count < 2) return;   // 친구가 이미 나갔으면 다시 시작하지 않음
        Time.timeScale = 1f;
        nm.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,
                                  UnityEngine.SceneManagement.LoadSceneMode.Single);
    }

    /// <summary>방에서 나가고 메인 화면으로 (친구에게는 "○○ has left.")</summary>
    public static void LeaveToMenu()
    {
        Time.timeScale = 1f;
        if (Instance != null) Instance.leaving = true;
        // 네트워크를 먼저 끊고 나서 메인 화면을 불러옴 (연결된 채로 씬을 바꾸면 친구 쪽 씬이 같이 바뀔 수 있음)
        var net = NetworkManager.Singleton;
        if (net != null && (net.IsListening || net.IsClient)) net.Shutdown();
        var ms = MultiplayerSession.Instance;
        if (ms != null) _ = ms.LeaveAsync();
        UnityEngine.SceneManagement.SceneManager.LoadScene(GameOverScreen.mainMenuScene);
    }

    // ------------------------------------------------------------------ 친구가 나감
    void OnClientDisconnect(ulong clientId)
    {
        if (nm != null && nm.IsServer && clientId != NetworkManager.ServerClientId) OnFriendLeft();
    }

    void OnFriendLeft()
    {
        if (FriendLeft || leaving) return;
        FriendLeft = true;
        bool wasDead = spectating || (me != null && me.IsDead);
        spectating = false;
        if (specCam != null) Destroy(specCam.gameObject);
        if (FindFirstObjectByType<GameOverScreen>() != null || EscapeEnding.Playing) return;   // 그 화면에서 직접 보여 줌
        // 방장: 참가자가 나가도 혼자 계속함 (할머니가 방장 컴퓨터에서 돌아가니까)
        if (nm != null && nm.IsServer) { ContinueSolo(wasDead); return; }
        ShowLeftOverlay();   // 참가자: 방장이 나가면 메인 화면으로 (방장 나감은 나중에)
    }

    // 참가자가 나감 → 연결을 끊고 솔로처럼 계속. 나는 이미 잡혀서 관전 중이었으면 GAME OVER (솔로와 같은 YES / NO)
    void ContinueSolo(bool alreadyDead)
    {
        leaving = true;   // 이후 연결 끊김 알림은 무시
        PlayerNetSync.DropRemote();
        var net = nm;
        if (net != null && net.IsListening) net.Shutdown();
        var ms = MultiplayerSession.Instance;
        if (ms != null) _ = ms.LeaveAsync();
        EscapeRecord.IsMultiplayer = false;   // 이제 솔로 (다시 하기도 솔로로)
        EscapeRecord.CountAsMulti = true;     // 그래도 이번 판에 탈출하면 멀티 기록으로
        ShowToast(Loc.F("{0} has left.", string.IsNullOrEmpty(FriendDisplayName) ? Loc.T("Your friend") : FriendDisplayName));
        if (alreadyDead && !GrandmaAI.GameOver)
        {
            GrandmaAI.EndGame();
            GameOverScreen.Show();
        }
    }

    // 화면 위쪽에 잠깐 떴다가 사라지는 알림
    void ShowToast(string msg)
    {
        var canvas = new GameObject("FriendLeftToast", typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 460;
        var sc = canvas.GetComponent<CanvasScaler>();
        sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
        var t = MakeLabel(canvas.transform, msg, Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"), 44, new Vector2(0, 380), new Color(0.95f, 0.9f, 0.8f));
        t.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
        StartCoroutine(FadeToast(canvas.gameObject, t));
    }

    System.Collections.IEnumerator FadeToast(GameObject go, Text t)
    {
        Color c = t.color;
        float time = 0f;
        while (time < 3.5f)
        {
            time += Time.unscaledDeltaTime;
            c.a = time < 2.5f ? 1f : 1f - (time - 2.5f);
            if (t != null) t.color = c;
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    // 게임 도중 친구가 나가면: 메시지 + MAIN MENU 버튼
    void ShowLeftOverlay()
    {
        if (leftOverlay != null) return;
        FirstPersonController.SetCursorLocked(false);
        var canvas = new GameObject("FriendLeftCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 450;
        var sc = canvas.GetComponent<CanvasScaler>();
        sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
        leftOverlay = canvas.gameObject;
        if (FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
            new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));

        var bg = new GameObject("BG", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(canvas.transform, false);
        var br = bg.GetComponent<RectTransform>(); br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one; br.offsetMin = br.offsetMax = Vector2.zero;
        bg.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.75f);
        var font = Resources.Load<Font>("Fonts/Cinzel");
        var kfont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        MakeLabel(canvas.transform, Loc.F("{0} has left.", string.IsNullOrEmpty(FriendDisplayName) ? Loc.T("Your friend") : FriendDisplayName), kfont, 56, new Vector2(0, 60), new Color(0.95f, 0.9f, 0.8f));
        var btn = MakeLabel(canvas.transform, "MAIN MENU", font != null ? font : kfont, 60, new Vector2(0, -80), new Color(0.85f, 0.15f, 0.12f));
        btn.raycastTarget = true;
        btn.rectTransform.sizeDelta = new Vector2(500, 110);
        btn.gameObject.AddComponent<Button>().onClick.AddListener(LeaveToMenu);
    }

    static Text MakeLabel(Transform parent, string text, Font f, int size, Vector2 pos, Color c)
    {
        var go = new GameObject(text, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var r = go.GetComponent<RectTransform>();
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = pos; r.sizeDelta = new Vector2(1400, size * 1.6f);
        var t = go.GetComponent<Text>();
        t.font = f; t.text = text; t.fontSize = size; t.color = c; t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.raycastTarget = false;
        Loc.Bind(t, text);   // 언어 설정
        return t;
    }

    // ------------------------------------------------------------------ 탈출: 한 명이 나가면 둘 다 성공
    /// <summary>내가 탈출함 (EscapeZone 이 호출) → 친구 화면에서도 탈출 엔딩</summary>
    public static void OnLocalEscaped()
    {
        if (Instance != null) Instance.SendAll(MsgEscape, 1);
    }

    void OnFriendEscaped()
    {
        if (EscapeEnding.Playing) return;
        spectating = false;
        if (specCam != null) Destroy(specCam.gameObject);
        var gos = FindFirstObjectByType<GameOverScreen>();
        if (gos != null) Destroy(gos.gameObject);
        var me2 = FindFirstObjectByType<FirstPersonController>();
        EscapeEnding.Play(me2);
    }
}
