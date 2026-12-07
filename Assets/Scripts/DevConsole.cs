using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 에디터 / 개발 빌드 전용 명령창. [`] 로 연다.
///  - ghost : 할머니가 나를 못 본다. 한 번 더 치면 풀린다.
///  - 1~8 또는 명령어 : 집에 쓰는 물건 / 손전등을 바로 받는다.
///  - help : 어떤 키로 무엇을 받는지 보여 준다.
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

    struct Spawn
    {
        public string key, command, id, label;
    }

    static readonly Spawn[] Spawns =
    {
        new Spawn { key = "1", command = "key", id = "front_key", label = "Front Door Key" },
        new Spawn { key = "2", command = "egg", id = "egg", label = "Egg" },
        new Spawn { key = "3", command = "plate", id = "plate", label = "Plate" },
        new Spawn { key = "4", command = "trap", id = "beartrap", label = "Bear Trap" },
        new Spawn { key = "5", command = "hammer", id = "hammer", label = "Hammer" },
        new Spawn { key = "6", command = "cane", id = "cane_real", label = "Real Cane" },
        new Spawn { key = "7", command = "fake", id = "cane_fake", label = "Fake Cane" },
        new Spawn { key = "8", command = "light", id = "flashlight", label = "Flashlight" },
    };

    static DevConsole instance;

    string line = "";
    bool textHooked;
    bool netHooked;
    Text prompt;
    Text result;
    Text badge;
    GameObject panel;
    RectTransform panelRect;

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
        if (line.Length == 0)
        {
            foreach (var s in Spawns)
                if (c.ToString() == s.key) { Give(s); return; }
        }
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
        if (cmd == "help" || cmd == "?") { ShowHelp(); return; }
        if (cmd == "flashlight") cmd = "light";
        foreach (var s in Spawns)
            if (cmd == s.key || cmd == s.command) { Give(s); return; }
        if (cmd == "ghost" || cmd == "ghost on" || cmd == "ghost off")
        {
            bool on = cmd == "ghost" ? !IgnoreMe : cmd.EndsWith("on");
            SetGhost(on);
            return;
        }
        Say("Unknown command. Type help.");
    }

    static string HelpLine(Spawn s)
    {
        // 명령어 칸을 6글자에 맞춰 Loc 표의 문장과 같게 맞춘다
        string cmd = s.command.Length >= 6 ? s.command : s.command + new string(' ', 6 - s.command.Length);
        return s.key + "   " + cmd + " " + s.label;
    }

    void ShowHelp()
    {
        var sb = new StringBuilder();
        foreach (var s in Spawns)
            sb.AppendLine(Loc.T(HelpLine(s)));
        sb.Append(Loc.T("ghost  —  Grandma ignores you. Type it again to turn off."));
        Say(sb.ToString(), true);
    }

    void Give(Spawn s)
    {
        var setup = FindFirstObjectByType<GameSetup>();
        if (setup == null) { Say("That item isn't available."); return; }
        switch (setup.Give(s.id))
        {
            case GameSetup.GiveResult.Ok: Say(Loc.F("Picked up: {0}", Loc.T(s.label))); break;
            case GameSetup.GiveResult.Full: Say("My bag is full."); break;
            case GameSetup.GiveResult.Already: Say("You already have the flashlight."); break;
            default: Say("That item isn't available."); break;
        }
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

    void Say(string en, bool tall = false)
    {
        if (result == null) return;
        string msg = Loc.HasKey(en) ? Loc.T(en) : en;
        result.text = msg;
        result.fontSize = tall ? 22 : 26;
        var ko = Loc.HasHangul(msg) ? Loc.KoreanFont : null;
        result.font = ko != null ? ko : prompt.font;
        if (panelRect != null) panelRect.sizeDelta = new Vector2(0f, tall ? 318f : 96f);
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
        panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0f, 0f); panelRect.anchorMax = new Vector2(1f, 0f);
        panelRect.pivot = new Vector2(0.5f, 0f);
        panelRect.sizeDelta = new Vector2(0f, 96f);
        panelRect.anchoredPosition = new Vector2(0f, 18f);
        panel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.72f);
        panel.GetComponent<Image>().raycastTarget = false;

        result = MakeText("Result", panel.transform, font, 26, new Vector2(0f, 28f), new Color(0.78f, 0.74f, 0.66f));
        var rr = result.rectTransform;
        rr.anchorMin = new Vector2(0f, 0f); rr.anchorMax = new Vector2(1f, 1f);
        rr.pivot = new Vector2(0f, 1f);
        rr.offsetMin = new Vector2(28f, 52f);
        rr.offsetMax = new Vector2(-28f, -10f);
        result.alignment = TextAnchor.UpperLeft;
        result.horizontalOverflow = HorizontalWrapMode.Wrap;
        result.verticalOverflow = VerticalWrapMode.Overflow;
        prompt = MakeText("Prompt", panel.transform, font, 30, new Vector2(0f, -16f), new Color(0.95f, 0.9f, 0.8f));
        var ptr = prompt.rectTransform;
        ptr.anchorMin = new Vector2(0f, 0f); ptr.anchorMax = new Vector2(1f, 0f);
        ptr.pivot = new Vector2(0f, 0f);
        ptr.offsetMin = new Vector2(28f, 8f);
        ptr.offsetMax = new Vector2(-28f, 46f);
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
