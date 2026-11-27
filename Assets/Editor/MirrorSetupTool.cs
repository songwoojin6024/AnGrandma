using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class MirrorSetupTool
{
    /// Tools > Grandma House > 2. 가구 > Make Selected Mirror Real (선택한 거울을 진짜 거울로)
    [MenuItem("Tools/Grandma House/2. 가구/Make Selected Mirror Real (선택한 거울을 진짜 거울로)")]
    static void Make()
    {
        int n = 0;
        foreach (var go in Selection.gameObjects)
        {
            var root = PrefabUtility.GetOutermostPrefabInstanceRoot(go) ?? go;
            if (root.GetComponent<MirrorReflection>() != null) continue;
            Undo.AddComponent<MirrorReflection>(root);
            n++;
        }
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log(n > 0 ? $"[Mirror] {n}개를 진짜 거울로. ▶ 플레이하면 비침. 복사(Ctrl+D)해서 여러 곳에 걸면 됨. Ctrl+S"
                        : "[Mirror] 거울을 먼저 선택하세요 (이미 진짜 거울이면 건너뜀)");
    }
}
