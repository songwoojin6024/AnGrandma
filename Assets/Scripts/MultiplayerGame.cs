using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 멀티플레이 판 진행 (잡힘 / 관전 / 둘 다 잡히면 GAME OVER).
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
        specText.text = "SPECTATING  " + FriendName();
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
        t.position = Vector3.Lerp(t.position, want, 1f - Mathf.Exp(-10f * Time.deltaTime));
        t.rotation = Quaternion.LookRotation(head - t.position);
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
        if (!nm.IsServer || MyVote != 1 || FriendVote != 1 || FriendLeft) return;
        Time.timeScale = 1f;
        nm.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,
                                  UnityEngine.SceneManagement.LoadSceneMode.Single);
    }

    /// <summary>방에서 나가고 메인 화면으로 (친구에게는 "○○ has left.")</summary>
    public static void LeaveToMenu()
    {
        Time.timeScale = 1f;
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
        if (FriendLeft) return;
        FriendLeft = true;
        spectating = false;
        if (specCam != null) Destroy(specCam.gameObject);
        if (FindFirstObjectByType<GameOverScreen>() != null || EscapeEnding.Playing) return;   // 그 화면에서 직접 보여 줌
        ShowLeftOverlay();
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
        MakeLabel(canvas.transform, (string.IsNullOrEmpty(FriendDisplayName) ? "Your friend" : FriendDisplayName) + " has left.", kfont, 56, new Vector2(0, 60), new Color(0.95f, 0.9f, 0.8f));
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
