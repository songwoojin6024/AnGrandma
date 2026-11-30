using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 멀티플레이 방 (2인). 인터넷으로 연결 (Unity Relay). 방장이 방을 만들면 6자리 코드가 생기고,
/// 친구가 그 코드를 입력하면 들어옴. 방장이 START 를 누르면 둘 다 같은 게임 씬으로 이동.
/// 메인 메뉴(MainMenu)가 사용. 씬이 바뀌어도 유지됨.
/// </summary>
public class MultiplayerSession : MonoBehaviour
{
    public const int MaxPlayers = 2;
    public const string NameKey = "PlayerName";
    const string NameProp = "name";

    public static MultiplayerSession Instance { get; private set; }

    public ISession Session { get; private set; }
    public bool InRoom => Session != null;
    public bool IsHost => Session != null && Session.IsHost;
    public string Code => Session != null ? Session.Code : "";
    public string LastError { get; private set; } = "";
    /// <summary>방장이 나가서(또는 연결이 끊겨서) 방에서 쫓겨남</summary>
    public event Action Disconnected;

    public struct PlayerInfo { public string name; public bool isMe; public bool isHost; }

    public static MultiplayerSession EnsureExists()
    {
        if (Instance == null)
        {
            // 창이 뒤로 가도 멈추지 않게 (멈추면 Relay 연결이 끊김: "not connected")
            Application.runInBackground = true;
            var go = new GameObject("MultiplayerSession");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<MultiplayerSession>();
        }
        return Instance;
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    // ------------------------------------------------------------------ 준비 (로그인 + 네트워크 매니저)
    async Task InitAsync()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            var opts = new InitializationOptions();
            // 같은 컴퓨터에서 두 개 띄워 테스트할 때 서로 다른 사람으로 로그인되게 (실행마다 새 익명 계정)
            opts.SetProfile("p" + System.Diagnostics.Process.GetCurrentProcess().Id);
            await UnityServices.InitializeAsync(opts);
        }
        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    static void EnsureNetworkManager()
    {
        if (NetworkManager.Singleton != null) return;
        var go = new GameObject("NetworkManager");
        DontDestroyOnLoad(go);
        var transport = go.AddComponent<UnityTransport>();
        var nm = go.AddComponent<NetworkManager>();
        if (nm.NetworkConfig == null) nm.NetworkConfig = new NetworkConfig();
        nm.NetworkConfig.NetworkTransport = transport;
        nm.NetworkConfig.EnableSceneManagement = true;
        nm.NetworkConfig.ConnectionApproval = false;
    }

    static Dictionary<string, PlayerProperty> NameProps(string playerName) =>
        new Dictionary<string, PlayerProperty> { { NameProp, new PlayerProperty(playerName, VisibilityPropertyOptions.Member) } };

    // ------------------------------------------------------------------ 방 만들기 / 참가 / 나가기
    public async Task<bool> CreateAsync(string playerName)
    {
        try
        {
            await InitAsync();
            EnsureNetworkManager();
            HookNetwork();
            var options = new SessionOptions
            {
                MaxPlayers = MaxPlayers,
                IsPrivate = true,   // 목록에 안 뜨고 코드로만 들어옴
                PlayerProperties = NameProps(playerName)
            }.WithRelayNetwork();
            Session = await MultiplayerService.Instance.CreateSessionAsync(options);
            EscapeRecord.IsMultiplayer = true;
            return true;
        }
        catch (Exception e)
        {
            LastError = e.Message;
            Debug.LogException(e);
            await CleanupAsync();
            return false;
        }
    }

    public async Task<bool> JoinAsync(string code, string playerName)
    {
        try
        {
            await InitAsync();
            EnsureNetworkManager();
            HookNetwork();
            Session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant(),
                new JoinSessionOptions { PlayerProperties = NameProps(playerName) });
            EscapeRecord.IsMultiplayer = true;
            return true;
        }
        catch (Exception e)
        {
            LastError = e.Message;
            Debug.LogException(e);
            await CleanupAsync();
            return false;
        }
    }

    public async Task LeaveAsync()
    {
        await CleanupAsync();
    }

    async Task CleanupAsync()
    {
        var s = Session;
        Session = null;
        EscapeRecord.IsMultiplayer = false;
        UnhookNetwork();
        if (s != null)
        {
            try { await s.LeaveAsync(); } catch (Exception e) { Debug.LogWarning("방 나가기 실패: " + e.Message); }
        }
        if (NetworkManager.Singleton != null && (NetworkManager.Singleton.IsListening || NetworkManager.Singleton.IsClient))
            NetworkManager.Singleton.Shutdown();
    }

    // ------------------------------------------------------------------ 방 정보
    public List<PlayerInfo> Players()
    {
        var list = new List<PlayerInfo>();
        if (Session == null || Session.Players == null) return list;
        string myId = AuthenticationService.Instance.IsSignedIn ? AuthenticationService.Instance.PlayerId : "";
        foreach (var p in Session.Players)
        {
            string n = "Player";
            if (p.Properties != null && p.Properties.TryGetValue(NameProp, out var prop) && !string.IsNullOrEmpty(prop.Value)) n = prop.Value;
            list.Add(new PlayerInfo { name = n, isMe = p.Id == myId, isHost = p.Id == Session.Host });
        }
        return list;
    }

    public int PlayerCount => Session != null && Session.Players != null ? Session.Players.Count : 0;

    /// <summary>실제로 게임 연결(Netcode)까지 끝난 인원. 방 목록에 이름이 떠도 연결 중일 수 있음</summary>
    public int ConnectedCount
    {
        get
        {
            var nm = NetworkManager.Singleton;
            if (Session == null || nm == null || !nm.IsListening) return 0;
            if (nm.IsServer) return nm.ConnectedClientsIds.Count;
            return nm.IsConnectedClient ? MaxPlayers : 1;
        }
    }

    /// <summary>방장: 둘 다 게임 씬으로 이동</summary>
    public bool StartGame(string sceneName)
    {
        var nm = NetworkManager.Singleton;
        if (!IsHost || nm == null || !nm.IsServer || nm.SceneManager == null) return false;
        if (nm.ConnectedClientsIds.Count < MaxPlayers) return false;   // 친구가 아직 연결 중
        var status = nm.SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
        return status == SceneEventProgressStatus.Started;
    }

    // ------------------------------------------------------------------ 끊김 감지
    bool hooked;
    void HookNetwork()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || hooked) return;
        nm.OnClientDisconnectCallback += OnClientDisconnect;
        nm.OnClientConnectedCallback += OnClientConnected;
        wasConnected = false;
        hooked = true;
    }

    void UnhookNetwork()
    {
        var nm = NetworkManager.Singleton;
        if (nm != null && hooked) { nm.OnClientDisconnectCallback -= OnClientDisconnect; nm.OnClientConnectedCallback -= OnClientConnected; }
        hooked = false;
    }

    bool wasConnected;   // 참가자: 한 번이라도 연결이 끝났는지 (연결 중 실패는 방장이 나간 게 아님)
    void OnClientConnected(ulong clientId)
    {
        var nm = NetworkManager.Singleton;
        if (nm != null && !nm.IsServer && clientId == nm.LocalClientId) wasConnected = true;
    }

    void OnClientDisconnect(ulong clientId)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) return;
        // 참가자 쪽: 내 연결이 끊김 = 방장이 나감
        if (!nm.IsServer && clientId == nm.LocalClientId && wasConnected)
        {
            _ = CleanupAsync();
            Disconnected?.Invoke();
        }
    }
}
