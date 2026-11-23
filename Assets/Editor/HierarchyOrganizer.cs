using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 씬 맨 위에 흩어진 오브젝트를 폴더(빈 오브젝트)로 정리.
///  Characters  : 플레이어, 할머니
///  Decorations : 직접 배치한 소품 (커튼, TV, 그림, 시계, 조명, 축음기, 흔들의자 …)
///  Environment : 바닥, 해, 후처리 볼륨
///  Systems     : NavMeshBaker 같은 게임 관리용
/// 위치는 그대로 유지됨. GrandmaHouse(Generate 로 만든 집)는 건드리지 않음.
/// </summary>
public static class HierarchyOrganizer
{
    [MenuItem("Tools/Grandma House/1. 집/Organize Hierarchy (정리)")]
    static void Organize()
    {
        var scene = EditorSceneManager.GetActiveScene();
        Transform chars = Group("Characters"), deco = Group("Decorations"), env = Group("Environment"), sys = Group("Systems");
        int n = 0;

        foreach (var go in scene.GetRootGameObjects())
        {
            var t = go.transform;
            if (t == chars || t == deco || t == env || t == sys) continue;
            if (go.name == "GrandmaHouse") continue;

            Transform target;
            if (go.GetComponent<FirstPersonController>() != null || go.GetComponent<GrandmaAI>() != null) target = chars;
            else if (go.GetComponent<NavMeshBaker>() != null || go.GetComponent<PauseMenu>() != null) target = sys;
            else if (go.GetComponent<Light>() != null && go.GetComponent<Light>().type == LightType.Directional) target = env;
            else if (go.GetComponent<UnityEngine.Rendering.Volume>() != null || go.name == "Ground") target = env;
            else if (go.GetComponent<Camera>() != null || go.GetComponent<Canvas>() != null) continue;   // 따로 있는 카메라/UI 는 그대로
            else target = deco;

            Undo.SetTransformParent(t, target, "Organize Hierarchy");
            n++;
        }

        // 폴더 안은 이름순
        foreach (var g in new[] { chars, deco, env, sys }) SortChildren(g);
        chars.SetSiblingIndex(1); deco.SetSiblingIndex(2); env.SetSiblingIndex(3); sys.SetSiblingIndex(4);

        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"[Organize] {n}개 정리 완료. Ctrl+S 로 저장하세요.");
    }

    // 다 바꾼 임시 상자는 지우고, 진짜 가구는 방별 폴더(Furniture/방이름)로 모음. 위치는 그대로
    [MenuItem("Tools/Grandma House/1. 집/Clean Up Furniture (임시 상자 지우고 방별 정리)")]
    static void CleanUpFurniture()
    {
        var scene = EditorSceneManager.GetActiveScene();
        Undo.SetCurrentGroupName("Clean Up Furniture");
        int group = Undo.GetCurrentGroup();
        int removed = 0, moved = 0;

        var ph = GameObject.Find("Placeholders (교체할 가구)");
        // 1) 꺼둔 임시 상자 지우기
        if (ph != null)
            foreach (Transform t in ph.transform.Cast<Transform>().ToArray())
                if (!t.gameObject.activeSelf && t.GetComponent<HidingSpot>() == null) { Undo.DestroyObjectImmediate(t.gameObject); removed++; }

        // 2) 진짜 가구 모으기: 숨는 곳(장롱/침대) + 이름에 (Model) 붙은 것
        var furniture = Group("Furniture");
        var targets = new System.Collections.Generic.List<Transform>();
        if (ph != null) foreach (Transform t in ph.transform) targets.Add(t);
        var deco = GameObject.Find("/Decorations");
        if (deco != null) foreach (Transform t in deco.transform) if (t.name.Contains("(Model)")) targets.Add(t);
        foreach (var t in targets)
        {
            Undo.SetTransformParent(t, Room(furniture, RoomOf(t.name)), "Clean Up Furniture");
            moved++;
        }
        foreach (Transform r in furniture) SortChildren(r);
        SortChildren(furniture);
        furniture.SetSiblingIndex(3);

        // 3) 빈 Placeholders 폴더 지우기
        if (ph != null && ph.transform.childCount == 0) Undo.DestroyObjectImmediate(ph);

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"[Organize] 임시 상자 {removed}개 삭제, 가구 {moved}개를 Furniture 아래 방별로 정리. Ctrl+S 로 저장하세요.");
    }

    static string RoomOf(string n)
    {
        string s = n.ToLower();
        if (s.StartsWith("bathroom_1")) return "Bathroom 1";
        if (s.StartsWith("bathroom_2")) return "Bathroom 2";
        if (s.StartsWith("kitchen")) return "Kitchen";
        if (s.StartsWith("bedroom_grandma")) return "Bedroom (Grandma)";
        if (s.StartsWith("bedroom_2")) return "Bedroom 2";
        if (s.StartsWith("bedroom_3")) return "Bedroom 3";
        if (s.StartsWith("storage")) return "Storage";
        if (s.StartsWith("study") || s.StartsWith("desk")) return "Study";
        return "Etc";
    }

    static Transform Room(Transform furniture, string name)
    {
        var t = furniture.Find(name);
        if (t != null) return t;
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Clean Up Furniture");
        go.transform.SetParent(furniture, false);
        return go.transform;
    }

    static Transform Group(string name)
    {
        var existing = GameObject.Find("/" + name);
        if (existing != null) return existing.transform;
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Organize Hierarchy");
        return go.transform;   // 원점, 회전 없음, 크기 1 → 자식 위치가 바뀌지 않음
    }

    static void SortChildren(Transform parent)
    {
        var list = new System.Collections.Generic.List<Transform>();
        foreach (Transform c in parent) list.Add(c);
        list.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
        for (int i = 0; i < list.Count; i++)
        {
            Undo.RecordObject(list[i], "Organize Hierarchy");
            list[i].SetSiblingIndex(i);
        }
    }
}
