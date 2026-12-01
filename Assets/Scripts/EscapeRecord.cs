using UnityEngine;

/// <summary>
/// 탈출 기록 (최고 기록 = 가장 빠른 탈출 시간). PlayerPrefs 에 저장. 솔로 / 멀티 기록은 따로.
/// EscapeEnding 이 탈출 시간을 넣고, MainMenu 가 Best Time 을 보여 줌 (START GAME = 솔로, MULTI-PLAY = 멀티).
/// </summary>
public static class EscapeRecord
{
    const string SoloKey = "BestEscapeTime";
    const string MultiKey = "BestEscapeTime_Multi";

    /// <summary>지금 판이 멀티플레이인지 (멀티를 만들면 시작할 때 true 로)</summary>
    public static bool IsMultiplayer;

    /// <summary>멀티로 시작했다가 친구가 나가서 혼자 계속하는 판 (탈출하면 멀티 기록으로 남김). 다음 씬을 불러오면 꺼짐</summary>
    public static bool CountAsMulti;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Init()
    {
        CountAsMulti = false;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => CountAsMulti = false;

    static string Key(bool multi) => multi ? MultiKey : SoloKey;

    /// <summary>최고 기록 (초). 기록이 없으면 -1</summary>
    public static float Best(bool multi) => PlayerPrefs.GetFloat(Key(multi), -1f);

    /// <summary>이번 판 기록을 넣고, 최고 기록을 깼으면 저장하고 true (솔로 / 멀티는 IsMultiplayer 로 구분)</summary>
    public static bool Submit(float seconds)
    {
        if (seconds <= 0f) return false;
        bool multi = IsMultiplayer || CountAsMulti;
        float best = Best(multi);
        if (best > 0f && seconds >= best) return false;
        PlayerPrefs.SetFloat(Key(multi), seconds);
        PlayerPrefs.Save();
        return true;
    }

    /// <summary>"05:23" (1시간 넘으면 "1:05:23"), 기록 없으면 "--:--"</summary>
    public static string Format(float seconds)
    {
        if (seconds < 0f) return "--:--";
        int s = Mathf.FloorToInt(seconds);
        int h = s / 3600, m = (s / 60) % 60, sec = s % 60;
        return h > 0 ? $"{h}:{m:00}:{sec:00}" : $"{m:00}:{sec:00}";
    }
}
