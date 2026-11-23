using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools → Grandma House → Restore Fridge (냉장고 되돌리기)
/// Fix Fridge Door 로 풀어버린 냉장고를 원래 모델(프리팹) 상태로 되돌림.
/// 위치 / 회전 / 크기 / 이름 / 순서는 그대로, 부품마다 Mesh Collider 도 다시 붙임 (예전과 동일).
/// Ctrl+Z 로 취소 가능.
/// </summary>
public static class FridgeRestoreTool
{
    const string ModelPath = "Assets/Models/kitchen/1950s_refrigerator_-_old__damaged.glb";

    [MenuItem("Tools/Grandma House/2. 가구/Restore Fridge (냉장고 되돌리기)")]
    static void Restore()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (model == null) { Debug.LogError("[Fridge] 냉장고 모델을 못 찾음: " + ModelPath); return; }

        int n = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t == null || !t.name.ToLower().Contains("fridge") || !t.name.Contains("(Model)")) continue;
            if (t.parent != null && t.parent.name.ToLower().Contains("fridge") && t.parent.name.Contains("(Model)")) continue;

            Undo.SetCurrentGroupName("Restore Fridge");
            int group = Undo.GetCurrentGroup();

            var fresh = (GameObject)PrefabUtility.InstantiatePrefab(model, t.gameObject.scene);
            Undo.RegisterCreatedObjectUndo(fresh, "Restore Fridge");
            fresh.name = t.name;
            fresh.transform.SetParent(t.parent, false);
            fresh.transform.localPosition = t.localPosition;
            fresh.transform.localRotation = t.localRotation;
            fresh.transform.localScale = t.localScale;
            fresh.transform.SetSiblingIndex(t.GetSiblingIndex());
            fresh.SetActive(t.gameObject.activeSelf);

            // 예전처럼 부품마다 Mesh Collider
            foreach (var mf in fresh.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.GetComponent<Collider>() != null) continue;
                var mc = Undo.AddComponent<MeshCollider>(mf.gameObject);
                mc.sharedMesh = mf.sharedMesh;
            }

            Undo.DestroyObjectImmediate(t.gameObject);
            Undo.CollapseUndoOperations(group);
            n++;
            break;   // 냉장고는 하나
        }
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log(n > 0 ? "[Fridge] 냉장고를 원래 모델 상태로 되돌렸어요. Ctrl+S 로 저장하세요." : "[Fridge] 되돌릴 냉장고를 못 찾음 (이름에 Fridge 와 (Model) 이 들어간 오브젝트)");
    }
}
