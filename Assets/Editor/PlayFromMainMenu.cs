using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 에디터에서 Play 를 누르면 어떤 씬을 열어두든 MainMenu 씬부터 시작.
/// Tools → Grandma House → Play From Main Menu 로 켜고 끔 (체크 표시 = 켜짐).
/// 끄면 원래처럼 지금 열린 씬이 바로 실행됨 (집 안만 빠르게 테스트할 때).
/// </summary>
[InitializeOnLoad]
public static class PlayFromMainMenu
{
    const string MenuPath = "Tools/Grandma House/Play From Main Menu";
    const string PrefKey = "GrandmaBreaker.PlayFromMainMenu";

    static bool Enabled
    {
        get => EditorPrefs.GetBool(PrefKey, true);
        set => EditorPrefs.SetBool(PrefKey, value);
    }

    static PlayFromMainMenu()
    {
        EditorApplication.delayCall += () => { EnsureBuildScenes(); Apply(); };
    }

    // Build Settings 에 MainMenu(0번) → GrandmaHouse(1번) 가 있게 맞추고 저장
    static void EnsureBuildScenes()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        string menu = FindScene("MainMenu"), game = FindScene("GrandmaHouse");
        if (menu == null || game == null) return;
        var cur = EditorBuildSettings.scenes;
        if (cur.Length >= 2 && cur[0].path == menu && cur[1].path == game && cur[0].enabled && cur[1].enabled) return;

        var list = new System.Collections.Generic.List<EditorBuildSettingsScene>
        {
            new EditorBuildSettingsScene(menu, true),
            new EditorBuildSettingsScene(game, true),
        };
        foreach (var sc in cur)
            if (sc.path != menu && sc.path != game && !sc.path.EndsWith("SampleScene.unity")) list.Add(sc);
        EditorBuildSettings.scenes = list.ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("[Build] Build Settings 씬 순서를 MainMenu → GrandmaHouse 로 맞췄어요.");
    }

    static string FindScene(string name)
    {
        foreach (var guid in AssetDatabase.FindAssets(name + " t:Scene"))
        {
            var p = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileNameWithoutExtension(p) == name && p.StartsWith("Assets/")) return p;
        }
        return null;
    }

    [MenuItem(MenuPath)]
    static void Toggle()
    {
        Enabled = !Enabled;
        Apply();
        Debug.Log(Enabled ? "Play 누르면 메인 메뉴부터 시작해요." : "Play 누르면 지금 열린 씬이 바로 시작돼요.");
    }

    [MenuItem(MenuPath, true)]
    static bool ToggleValidate()
    {
        Menu.SetChecked(MenuPath, Enabled);
        return !EditorApplication.isPlaying;
    }

    static void Apply()
    {
        if (!Enabled) { EditorSceneManager.playModeStartScene = null; return; }

        SceneAsset menu = null;
        foreach (var s in EditorBuildSettings.scenes)
        {
            if (System.IO.Path.GetFileNameWithoutExtension(s.path) == "MainMenu")
            {
                menu = AssetDatabase.LoadAssetAtPath<SceneAsset>(s.path);
                break;
            }
        }
        if (menu == null)
        {
            foreach (var guid in AssetDatabase.FindAssets("MainMenu t:Scene"))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(p) == "MainMenu")
                { menu = AssetDatabase.LoadAssetAtPath<SceneAsset>(p); break; }
            }
        }
        EditorSceneManager.playModeStartScene = menu;
    }
}
