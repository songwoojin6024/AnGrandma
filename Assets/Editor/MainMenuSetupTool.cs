using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools → Grandma House → Create Main Menu Scene
///  - MainMenu 씬을 GrandmaHouse 씬과 같은 폴더에 만들고 (이미 있으면 다시 만듦)
///  - Build Settings 순서를 MainMenu(0) → GrandmaHouse(1) 로 맞춤
///  - 배경 그림 / 폰트 임포트 설정도 같이 정리
/// </summary>
public static class MainMenuSetupTool
{
    const string BgPath = "Assets/Resources/UI/MainMenuBG.png";

    [MenuItem("Tools/Grandma House/4. 게임/Create Main Menu Scene")]
    public static void CreateMainMenuScene()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("플레이 중에는 실행할 수 없어요."); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        FixBackgroundImport();

        // GrandmaHouse 씬 찾기
        string gamePath = AssetDatabase.FindAssets("GrandmaHouse t:Scene")
            .Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == "GrandmaHouse");
        if (gamePath == null) { Debug.LogError("GrandmaHouse 씬을 찾지 못했어요."); return; }
        string menuPath = Path.GetDirectoryName(gamePath).Replace('\\', '/') + "/MainMenu.unity";

        // 새 씬
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.cullingMask = 0; // UI 만 보이면 됨
        camGo.AddComponent<AudioListener>();

        var menuGo = new GameObject("MainMenu");
        var menu = menuGo.AddComponent<MainMenu>();
        menu.gameSceneName = Path.GetFileNameWithoutExtension(gamePath);

        EditorSceneManager.SaveScene(scene, menuPath);

        // Build Settings: MainMenu 0번, GrandmaHouse 1번, 나머지는 뒤에 그대로
        var list = new List<EditorBuildSettingsScene>
        {
            new EditorBuildSettingsScene(menuPath, true),
            new EditorBuildSettingsScene(gamePath, true),
        };
        foreach (var s in EditorBuildSettings.scenes)
            if (s.path != menuPath && s.path != gamePath) list.Add(s);
        EditorBuildSettings.scenes = list.ToArray();

        Selection.activeGameObject = menuGo;
        Debug.Log($"메인 메뉴 씬 생성 완료: {menuPath}  (Build Settings: MainMenu → {Path.GetFileName(gamePath)})");
    }

    static void FixBackgroundImport()
    {
        var ti = AssetImporter.GetAtPath(BgPath) as TextureImporter;
        if (ti == null) { Debug.LogWarning("배경 그림이 없어요: " + BgPath); return; }
        ti.textureType = TextureImporterType.Default;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.mipmapEnabled = false;
        ti.maxTextureSize = 2048;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.SaveAndReimport();
    }
}
