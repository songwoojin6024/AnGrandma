using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 언어 설정 (영어 / 한국어). 기본은 영어, 설정 화면에서 바꾸면 PlayerPrefs 에 저장되고 화면 글자가 바로 바뀜.
/// 코드에는 영어 문장을 그대로 쓰고, Loc.T("영어") 를 거치면 한국어일 때 아래 표에서 찾아 바꿔 줌.
/// 화면 글자(Text)에는 LocText 가 붙어서 언어가 바뀌면 다시 쓰고, 한글이 들어가면 한글 글꼴로 바꿈.
/// </summary>
public static class Loc
{
    public const string PrefKey = "Language";   // 0 = English, 1 = 한국어
    public const string LanguageItemKey = "@LANG";   // 설정 화면의 "언어" 항목

    static int lang = -1;
    static Font koreanFont;

    /// <summary>언어가 바뀔 때</summary>
    public static event System.Action Changed;

    public static int Language
    {
        get { if (lang < 0) lang = PlayerPrefs.GetInt(PrefKey, 0); return lang; }
        set
        {
            int v = Mathf.Clamp(value, 0, 1);
            if (v == Language) return;
            lang = v;
            PlayerPrefs.SetInt(PrefKey, v);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }

    public static bool Korean => Language == 1;

    public static void Toggle() => Language = 1 - Language;

    /// <summary>설정 화면 "언어" 항목 글자</summary>
    public static string LanguageLabel => Korean ? "언어   한국어" : "LANGUAGE   ENGLISH";

    public static Font KoreanFont
    {
        get
        {
            if (koreanFont == null) koreanFont = Resources.Load<Font>("Fonts/GowunBatang-Regular");   // 깔끔한 바탕체
            if (koreanFont == null) koreanFont = Resources.Load<Font>("Fonts/SongMyung-Regular");
            return koreanFont;
        }
    }

    /// <summary>영어 문장 → 지금 언어 (표에 없으면 그대로)</summary>
    public static string T(string en)
    {
        if (string.IsNullOrEmpty(en) || !Korean) return en;
        return Ko.TryGetValue(en, out var k) ? k : en;
    }

    /// <summary>T 한 뒤 {0} 같은 자리에 값 넣기</summary>
    public static string F(string en, params object[] args) => string.Format(T(en), args);

    /// <summary>영어 / 한국어를 직접 골라 쓰기 (한국어 문장이 Inspector 에 따로 있을 때)</summary>
    public static string Pick(string en, string ko) => Korean && !string.IsNullOrEmpty(ko) ? ko : en;

    public static bool HasKey(string en) => !string.IsNullOrEmpty(en) && (Ko.ContainsKey(en) || en == LanguageItemKey);

    /// <summary>
    /// 화면 글자에 붙이기: key 가 표에 있으면 언어가 바뀔 때 다시 씀 (고정 글자),
    /// 표에 없으면 글꼴만 맞춤 (코드가 계속 바꾸는 글자). arg 를 주면 key 를 형식("... {0}")으로 씀.
    /// </summary>
    public static LocText Bind(Text t, string key = null, string arg = null)
    {
        if (t == null) return null;
        var lt = t.GetComponent<LocText>();
        if (lt == null) lt = t.gameObject.AddComponent<LocText>();
        lt.key = HasKey(key) ? key : null;
        lt.arg = arg;
        lt.Refresh();
        return lt;
    }

    public static bool HasHangul(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        foreach (char c in s) if ((c >= 0xAC00 && c <= 0xD7A3) || (c >= 0x3131 && c <= 0x318E)) return true;
        return false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { lang = -1; Changed = null; }

    // ------------------------------------------------------------------ 번역표 (영어 → 한국어)
    static readonly Dictionary<string, string> Ko = new Dictionary<string, string>
    {
        // 메인 메뉴
        { "START GAME", "게임 시작" },
        { "MULTI-PLAY", "멀티 플레이" },
        { "OPTIONS", "설정" },
        { "EXIT", "종료" },
        { "SENSITIVITY", "마우스 감도" },
        { "VOLUME", "볼륨" },
        { "BACK", "뒤로" },
        { "BEST TIME  {0}", "최고 기록  {0}" },
        { "YOUR NAME", "이름" },
        { "Enter your name", "이름을 입력하세요" },
        { "CREATE ROOM", "방 만들기" },
        { "JOIN ROOM", "방 참가" },
        { "ROOM CODE", "방 코드" },
        { "JOIN", "참가" },
        { "COPY", "복사" },
        { "START", "시작" },
        { "LEAVE", "나가기" },
        { "Enter your name first.", "먼저 이름을 입력하세요." },
        { "Creating a room...", "방을 만드는 중..." },
        { "Couldn't create a room. Check your internet.", "방을 만들지 못했어요. 인터넷 연결을 확인하세요." },
        { "Enter the room code.", "방 코드를 입력하세요." },
        { "Joining...", "참가하는 중..." },
        { "Room not found, or it's full.", "방이 없거나 꽉 찼어요." },
        { "The host has left the room.", "방장이 방을 나갔어요." },
        { "Everyone's here. Press START.", "모두 모였어요. 시작을 누르세요." },
        { "Send this code to your friend.", "친구에게 이 코드를 보내세요." },
        { "Waiting for the host to start...", "방장이 시작하기를 기다리는 중..." },
        { "Code copied!", "코드를 복사했어요!" },
        { "Waiting for your friend to join...", "친구가 들어오기를 기다리는 중..." },
        { "Your friend is still connecting...", "친구가 아직 접속 중이에요..." },
        { "Couldn't start the game.", "게임을 시작하지 못했어요." },
        { "(You)", "(나)" },
        { "connecting...", "접속 중..." },
        { "waiting...", "기다리는 중..." },

        // 일시정지
        { "PAUSED", "일시정지" },
        { "She is still somewhere in the house...", "할머니는 아직 집 어딘가에 있다..." },
        { "RESUME", "계속하기" },
        { "SETTINGS", "설정" },
        { "MAIN MENU", "메인 메뉴" },
        { "QUIT", "게임 종료" },
        { "Changes are saved automatically", "바꾼 설정은 자동으로 저장돼요" },
        { "MOUSE SENSITIVITY", "마우스 감도" },
        { "[Esc]  Resume", "[Esc]  계속하기" },

        // GAME OVER / 잡힘 / 관전
        { "GAME OVER", "게임 오버" },
        { "CONTINUE?", "다시 하시겠어요?" },
        { "YES", "예" },
        { "NO", "아니요" },
        { "CAUGHT!", "잡혔다!" },
        { "Friend", "친구" },
        { "Your friend", "친구" },
        { "{0} has left.", "{0}님이 나갔어요." },
        { "SPECTATING  {0}", "관전 중  {0}" },

        // 탈출 엔딩
        { "YOU ESCAPED", "탈출 성공" },
        { "with Grandma's cane", "할머니의 지팡이와 함께" },
        { "ESCAPE TIME   {0}", "탈출 시간   {0}" },
        { "NEW RECORD!", "신기록!" },

        // 시작, 눈앞의 물건을 볼 때
        { "Look", "살펴보기" },
        { "Where... where am I..", "뭐지 여긴 어디지.." },
        { "I can't remember..", "기억이 안나.." },
        { "I think I was supposed to find something..", "뭔가를 찾아야 했던 것 같은데.." },
        { "Right.. it was that cane coming into the house", "그래.. 그 지팡이가 집에 들어온게" },
        { "That's what made Grandma strange..", "그게 할머니를 이상하게 만들었어.." },
        { "I'm being controlled..", "조종당하고 있는거야.." },
        { "I have to wait until Grandma goes back to her chair..", "할머니가 의자에 돌아갈때를 노려야해.." },
        { "I have to escape this house with the cane..", "지팡이를 가지고 이 집을 탈출해야겠어.." },

        // 상호작용 안내 ([E] 옆 글자)
        { "Open", "열기" },
        { "Close", "닫기" },
        { "Hide", "숨기" },
        { "Leave", "나오기" },
        { "Take", "줍기" },
        { "Locked", "잠김" },
        { "Unlock", "열쇠로 열기" },
        { "Play music box", "오르골 켜기" },
        { "Break boards", "판자 부수기" },
        { "Boarded up", "판자로 막힘" },

        // 알림 (화면 아래)
        { "I need to hold the hammer in my hand.", "망치를 손에 들어야 해." },
        { "It's boarded up. I need a hammer.", "판자로 막혀 있어. 망치가 필요해." },
        { "The way is open.", "길이 열렸다." },
        { "I need to hold the key in my hand.", "열쇠를 손에 들어야 해." },
        { "It's locked. I need a key.", "잠겨 있어. 열쇠가 필요해." },
        { "Unlocked!", "열렸다!" },
        { "I have to unlock both doors first!", "먼저 문 두 짝을 다 열어야 해!" },
        { "This cane is fake... I need Grandma's REAL cane!", "이 지팡이는 가짜야... 할머니의 진짜 지팡이가 필요해!" },
        { "I can't leave without Grandma's cane!", "할머니 지팡이 없이는 못 나가!" },
        { "Can't drop that here.", "여기엔 내려놓을 수 없어." },
        { "My bag is full.", "가방이 꽉 찼어." },
        { "Picked up: {0}", "{0} 획득" },
        { "[F] Flashlight on / off", "[F] 손전등 켜기 / 끄기" },
        { "ghost  —  Grandma ignores you. Type it again to turn off.", "ghost  —  할머니가 나를 못 봐요. 한 번 더 치면 풀려요." },
        { "Grandma can't see you.", "할머니가 나를 못 봐요." },
        { "Grandma can see you again.", "할머니가 다시 나를 봐요." },
        { "Unknown command. Type help.", "없는 명령이에요. help 를 쳐 보세요." },
        { "That item isn't available.", "그 물건은 이 집에서 만들 수 없어요." },
        { "You already have the flashlight.", "손전등은 이미 가지고 있어요." },
        { "1   key    Front Door Key", "1   key    현관 열쇠" },
        { "2   egg    Egg", "2   egg    달걀" },
        { "3   plate  Plate", "3   plate  접시" },
        { "4   trap   Bear Trap", "4   trap   곰덫" },
        { "5   hammer Hammer", "5   hammer 망치" },
        { "6   cane   Real Cane", "6   cane   진짜 지팡이" },
        { "7   fake   Fake Cane", "7   fake   가짜 지팡이" },
        { "8   light  Flashlight", "8   light  손전등" },
        { "Real Cane", "진짜 지팡이" },
        { "Fake Cane", "가짜 지팡이" },

        // 가방
        { "BAG", "가방" },
        { "Click a slot, then another slot to move it  /  outside the bag: Left = drop all, Right = drop one",
          "칸을 누르고 다른 칸을 누르면 옮겨요  /  가방 밖에서: 왼쪽 클릭 = 전부 버리기, 오른쪽 클릭 = 하나 버리기" },

        // 아이템 이름
        { "Egg", "달걀" },
        { "Plate", "접시" },
        { "Bear Trap", "곰덫" },
        { "Hammer", "망치" },
        { "Flashlight", "손전등" },
        { "Front Door Key", "현관 열쇠" },
        { "Old Cane", "낡은 지팡이" },

        // 아이템 짧은 설명 (가방 아래 줄)
        { "Throw it at Grandma's face!", "할머니 얼굴에 던져!" },
        { "Throw it with [Left Click]. It shatters loudly and lures her.", "[좌클릭]으로 던져요. 크게 깨지면서 할머니를 유인해요." },
        { "Hold it and press [R] to set it on the floor.", "손에 들고 [R]을 눌러 바닥에 설치해요." },
        { "Break the boards. [E] x3", "판자를 부숴요. [E] 3번" },
        { "[F] on / off", "[F] 켜기 / 끄기" },
    };
}

/// <summary>
/// 화면 글자 하나의 언어 처리: key 가 있으면 언어가 바뀔 때 다시 쓰고, 한글이 보이면 한글 글꼴(고운바탕)로, 아니면 원래 글꼴로.
/// Loc.Bind 가 붙임.
/// </summary>
public class LocText : MonoBehaviour
{
    public string key;
    public string arg;
    Text text;
    Font original;
    FontStyle originalStyle;
    string last;

    void Awake() { Init(); }

    void Init()
    {
        if (text != null) return;
        text = GetComponent<Text>();
        if (text != null) { original = text.font; originalStyle = text.fontStyle; }
    }

    void OnEnable()
    {
        Loc.Changed += Refresh;
        Refresh();
    }

    void OnDisable() { Loc.Changed -= Refresh; }

    public void Refresh()
    {
        Init();
        if (text == null) return;
        if (!string.IsNullOrEmpty(key))
            text.text = key == Loc.LanguageItemKey ? Loc.LanguageLabel : arg != null ? Loc.F(key, arg) : Loc.T(key);
        last = null;
        FixFont();
    }

    void LateUpdate() { FixFont(); }

    void FixFont()
    {
        if (text == null || text.text == last) return;
        last = text.text;
        bool ko = Loc.HasHangul(last) && Loc.KoreanFont != null;
        var want = ko ? Loc.KoreanFont : original;
        if (want != null && text.font != want) text.font = want;
        text.fontStyle = ko ? FontStyle.Normal : originalStyle;   // 한글은 굵게 끄기 (번짐 방지)
    }
}
