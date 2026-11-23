using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools → Grandma House → Setup Table Hiding (식탁 밑 숨기)
/// 이름에 diningtable / dining_table / dining table 이 들어간 식탁에 숨는 곳(식탁 밑)을 붙임.
/// </summary>
public static class TableHidingSetupTool
{
    [MenuItem("Tools/Grandma House/4. 게임/Setup Table Hiding (식탁 밑 숨기)")]
    static void Setup()
    {
        int n = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            if (!IsTable(t.name)) continue;
            if (t.parent != null && t.parent.GetComponentInParent<HidingSpot>() != null) continue;
            if (t.GetComponentInChildren<Renderer>() == null) continue;
            if (Add(t)) n++;
        }
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log($"[Hiding] 식탁 밑 숨는 곳 {n}개 설정 완료. Ctrl+S 로 저장하세요.");
    }

    static bool IsTable(string name)
    {
        string s = name.ToLower().Replace(" ", "").Replace("_", "");
        return s.Contains("diningtable");
    }

    static bool Add(Transform t)
    {
        var spot = t.GetComponent<HidingSpot>();
        if (spot == null) spot = Undo.AddComponent<HidingSpot>(t.gameObject);
        Undo.RecordObject(spot, "Table Hiding");
        spot.kind = HidingSpot.Kind.UnderTable;
        spot.doors = new Door[0];
        if (t.GetComponentInChildren<Collider>() == null)
            Debug.LogWarning($"[Hiding] {t.name} 에 Collider 가 없어서 E 로 숨을 수 없음 (Mesh Collider 추가 필요)", t);
        return true;
    }
}
