using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 에디터 / 개발 빌드 전용 명령창. [`] 로 열고, ghost 를 치면 할머니가 나를 못 본다.
/// 다시 ghost 를 치면 풀린다. 솔로와 방장에게는 바로 적용되고, 참가자는 방장 할머니에게 전달된다.
/// </summary>
[DefaultExecutionOrder(-400)]
public class DevConsole : MonoBehaviour
{
    const string MsgGhost = "AG_Ghost";

    public static bool IsOpen { get; private set; }
    /// <summary>이번 프레임에 Esc 로 콘솔을 닫았으면 일시정지가 같이 열리지 않게</summary>
    public static bool UsedEscape { get; private set; }
    /// <summary>이 컴퓨터의 플레이어를 할머니가 못 봄 (시야, 발소리, 지팡이 추적)</summary>
    public static bool IgnoreMe { get; private set; }
    /// <summary>방장 전용: 참가자를 못 봄</summary>
    public static bool IgnoreFriend { get; private set; }

    static DevConsole instance;

    string line = "";
    bool textHooked;
    bool netHooked;
    Text prompt;
    Text result;
    Text badge;
    GameObject panel;

    public static void EnsureExists()
    {
        if (!Application.isEditor && !Debug.isDebugBuild) return;
        if (instance != null) return;
        instance = new GameObject("DevConsole").AddComponent<DevConsole>();
    }

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        Build();
        SetOpen(false);
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        if (textHooked && Keyboard.current != null) Keyboard.current.onTextInput -= OnChar;
        var nm = NetworkManager.Singleton;
        if (netHooked && nm != null && nm.CustomMessagingManager != null)
            nm.CustomMessagingManager.UnregisterNamedMessageHandler(MsgGhost);
        IsOpen = false;
    }

    void LateUpdate() { UsedEscape = false; }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null || GrandmaAI.GameOver) return;
        if (!textHooked)
        {
            textHooked = true;
            kb.onTextInput += OnChar;
        }
        HookNet();

        if (!IsOpen)
        {
            if (!PauseMenu.IsPaused && kb.backquoteKey.wasPressedThisFrame) SetOpen(true);
            return;
        }

        if (kb.backquoteKey.wasPressedThisFrame) { SetOpen(false); return; }
        if (kb.escapeKey.wasPressedThisFrame) { UsedEscape = true; SetOpen(false); return; }
        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) Submit();
        if (kb.backspaceKey.wasPressedThisFrame && line.Length > 0)
        {
            line = line.Substring(0, line.Length - 1);
            RefreshPrompt();
        }
    }

    void OnChar(char c)
    {
        if (!IsOpen || c < 32 || c == '`' || c == '~') return;
        if (line.Length >= 48) return;
        line += c;
        RefreshPrompt();
    }

    void Submit()
    {
        string cmd = line.Trim().ToLowerInvariant();
        line = "";
        RefreshPrompt();
        if (cmd.Length == 0) return;
        if (cmd == "help" || cmd == "?")
        {
            Say("ghost  —  Grandma ignores you. Type it again to turn off.");
            return;
        }
        if (cmd == "ghost" || cmd == "ghost on" || cmd == "ghost off")
        {
            bool on = cmd == "ghost" ? !IgnoreMe : cmd.EndsWith("on");
            SetGhost(on);
            return;
        }
        Say("Unknown command. Try: ghost");
    }

    void SetGhost(bool on)
    {
        IgnoreMe = on;
        var nm = NetworkManager.Singleton;
        bool online = nm != null && nm.IsListening;
        if (on && (!online || nm.IsServer) && GrandmaAI.Instance != null)
            GrandmaAI.Instance.ForgetIfUnseen();
        if (online && !nm.IsServer) SendGhost(on);
        if (badge != null) badge.gameObject.SetActive(on);
        Say(on ? "Grandma can't see you." : "Grandma can see you again.");
    }

    void Say(string en)
    {
        if (result == null) return;
        string msg = Loc.T(en);
        result.text = msg;
        var ko = Loc.HasHangul(msg) ? Loc.KoreanFont : null;
        result.font = ko != null ? ko : prompt.font;
    }

    void SetOpen(bool open)
    {
        IsOpen = open;
        if (panel != null) panel.SetActive(open);
        if (open)
        {
            line = "";
            RefreshPrompt();
        }
    }

    void RefreshPrompt()
    {
        if (prompt != null) prompt.text = "> " + line + "_";
    }

    void HookNet()
    {
        if (netHooked) return;
        var nm = NetworkManager.Singleton;
        if (nm == null || nm.CustomMessagingManager == null) return;
        netHooked = true;
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgGhost, OnGhost);
    }

    void SendGhost(bool on)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || nm.CustomMessagingManager == null) return;
        using var w = new FastBufferWriter(1, Allocator.Temp);
        w.WriteValueSafe((byte)(on ? 1 : 0));
        nm.CustomMessagingManager.SendNamedMessage(MsgGhost, NetworkManager.ServerClientId, w, NetworkDelivery.Reliable);
    }

    void OnGhost(ulong sender, FastBufferReader r)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer || sender == NetworkManager.ServerClientId) return;
        r.ReadValueSafe(out byte v);
        IgnoreFriend = v != 0;
        if (IgnoreFriend && GrandmaAI.Instance != null) GrandmaAI.Instance.ForgetIfUnseen();
    }

    void Build()
    {
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var canvas = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
        canvas.transform.SetParent(transform, false);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 280;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(canvas.transform, false);
        var pr = panel.GetComponent<RectTransform>();
        pr.anchorMin = new Vector2(0f, 0f); pr.anchorMax = new Vector2(1f, 0f);
        pr.pivot = new Vector2(0.5f, 0f);
        pr.sizeDelta = new Vector2(0f, 96f);
        pr.anchoredPosition = new Vector2(0f, 18f);
        panel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.72f);
        panel.GetComponent<Image>().raycastTarget = false;

        result = MakeText("Result", panel.transform, font, 26, new Vector2(0f, 28f), new Color(0.78f, 0.74f, 0.66f));
        prompt = MakeText("Prompt", panel.transform, font, 30, new Vector2(0f, -16f), new Color(0.95f, 0.9f, 0.8f));
        RefreshPrompt();

        var badgeGo = new GameObject("Badge", typeof(RectTransform), typeof(Text));
        badgeGo.transform.SetParent(canvas.transform, false);
        var br = badgeGo.GetComponent<RectTransform>();
        br.anchorMin = br.anchorMax = new Vector2(0f, 1f);
        br.pivot = new Vector2(0f, 1f);
        br.anchoredPosition = new Vector2(28f, -24f);
        br.sizeDelta = new Vector2(420f, 40f);
        badge = badgeGo.GetComponent<Text>();
        badge.font = font;
        badge.fontSize = 24;
        badge.alignment = TextAnchor.MiddleLeft;
        badge.color = new Color(0.55f, 0.85f, 0.7f, 0.85f);
        badge.raycastTarget = false;
        badge.text = "GHOST";
        badge.gameObject.SetActive(false);
    }

    static Text MakeText(string name, Transform parent, Font font, int size, Vector2 pos, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0.5f); rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.offsetMin = new Vector2(28f, pos.y - 22f);
        rt.offsetMax = new Vector2(-28f, pos.y + 22f);
        var t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.alignment = TextAnchor.MiddleLeft;
        t.color = color;
        t.raycastTarget = false;
        return t;
    }
}
