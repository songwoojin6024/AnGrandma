using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Grandma House > Setup Doors
/// 현재 씬의 켜져 있는 문짝(small_door, big_door 등)에 Door 를,
/// Main Camera 에 DoorInteractor 를 붙임. 여러 번 실행해도 중복으로 붙지 않음.
/// </summary>
public static class DoorSetupTool
{
    [MenuItem("Tools/Grandma House/1. 집/Setup Doors")]
    public static void SetupDoors()
    {
        int added = 0;
        var all = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude);
        foreach (var mf in all)
        {
            string n = mf.name.ToLower();
            if (!n.Contains("door") || n.Contains("frame") || n.StartsWith("wall")) continue;
            if (!mf.gameObject.activeInHierarchy) continue;
            if (mf.GetComponent<Door>() != null) continue;
            Undo.AddComponent<Door>(mf.gameObject);
            added++;
        }

        var cam = Camera.main;
        bool camAdded = false;
        if (cam != null && cam.GetComponent<DoorInteractor>() == null)
        {
            Undo.AddComponent<DoorInteractor>(cam.gameObject);
            camAdded = true;
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[Doors] 문짝 {added}개에 Door 추가" + (camAdded ? ", Main Camera 에 DoorInteractor 추가" : "") +
                  (cam == null ? "  (Main Camera 를 못 찾음 - 태그가 MainCamera 인지 확인)" : ""));
    }
}
