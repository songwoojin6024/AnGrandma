using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 탈출 요소 한 번에 설정:
///  1) 서랍(이름에 Jashik / drawer)에 Drawer 붙이기 → 열쇠 숨길 곳
///  2) 현관(플레이어 시작 위치에서 가장 가까운 큰 문) 두 짝 잠그기 → 열쇠 1개씩 필요
///  3) 현관 바깥에 EscapeZone (진짜 지팡이 들고 나가면 탈출)
///  4) Systems 에 GameSetup (매 판 열쇠 / 지팡이 랜덤 배치)
/// 다시 눌러도 중복으로 생기지 않음. 서랍 달린 가구를 새로 넣었으면 다시 누르면 됨.
/// </summary>
public static class EscapeSetupTool
{
    const string CanePath = "Assets/Models/cane/walking_stick.glb";

    [MenuItem("Tools/Grandma House/4. 게임/Setup Escape (열쇠, 지팡이, 현관)")]
    static void Setup()
    {
        var scene = EditorSceneManager.GetActiveScene();

        // 1) 서랍
        int drawers = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            string n = t.name.ToLower();
            bool isDrawer = (n.Contains("jashik") || n.Contains("drawer") || n.Contains("yashchik")) && !n.Contains("ruchka") && !n.Contains("handle");
            if (!isDrawer || t.GetComponentInChildren<Renderer>() == null) continue;
            if (t.parent != null && t.parent.GetComponentInParent<Drawer>() != null) continue;   // 서랍 안쪽 부품
            if (t.GetComponent<MeshFilter>() != null && t.parent != null && IsDrawerName(t.parent.name)) continue;
            if (t.GetComponent<Drawer>() == null) Undo.AddComponent<Drawer>(t.gameObject);
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>())
                if (mf.GetComponent<Collider>() == null) Undo.AddComponent<MeshCollider>(mf.gameObject);
            drawers++;
        }

        // 1-2) 냉장고 문 (본체와 분리된 앞판을 문으로 + 문 안쪽에 열쇠 자리)
        int fridges = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            if (t.name.ToLower().Contains("fridge") && t.name.Contains("(Model)") && SetupFridge(t)) fridges++;

        // 2) 현관 문 잠그기
        var boy = Object.FindFirstObjectByType<FirstPersonController>();
        Vector3 start = boy != null ? boy.transform.position : Vector3.zero;
        var bigWalls = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude)
            .Where(t => t.name.StartsWith("wall_with_big_door") && t.GetComponentInChildren<Door>(true) != null).ToList();
        Transform front = bigWalls.OrderBy(t => Vector3.Distance(Center(t), start)).FirstOrDefault();
        int locked = 0;
        Vector3 doorCenter = start;
        if (front != null)
        {
            doorCenter = Center(front);
            foreach (var d in front.GetComponentsInChildren<Door>(true))
            {
                Undo.RecordObject(d, "Lock Front Door");
                d.locked = true; d.keyId = "front_key";
                locked++;
            }
        }
        else Debug.LogWarning("[Escape] 현관(큰 문)을 못 찾음. 현관 문짝의 Door 에서 Locked 를 직접 체크하세요.");

        // 3) 탈출 구역
        var systems = GameObject.Find("/Systems");
        var zone = Object.FindFirstObjectByType<EscapeZone>();
        if (zone == null)
        {
            var go = new GameObject("EscapeZone");
            Undo.RegisterCreatedObjectUndo(go, "Escape");
            if (systems != null) go.transform.SetParent(systems.transform, true);
            zone = go.AddComponent<EscapeZone>();
        }
        Undo.RecordObject(zone.transform, "Escape");
        Undo.RecordObject(zone, "Escape");
        var baker = Object.FindFirstObjectByType<NavMeshBaker>();
        Vector3 houseCenter = baker != null ? baker.bakedBounds.center : Vector3.zero;
        Vector3 outward = Vector3.ProjectOnPlane(doorCenter - houseCenter, Vector3.up);
        outward = Mathf.Abs(outward.x) > Mathf.Abs(outward.z) ? new Vector3(Mathf.Sign(outward.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(outward.z));
        zone.outward = outward;
        zone.transform.position = new Vector3(doorCenter.x, 0f, doorCenter.z) + outward * 0.6f;

        // 4) 랜덤 배치 담당
        var gs = Object.FindFirstObjectByType<GameSetup>();
        if (gs == null)
        {
            var go = new GameObject("GameSetup");
            Undo.RegisterCreatedObjectUndo(go, "Escape");
            if (systems != null) go.transform.SetParent(systems.transform, true);
            gs = go.AddComponent<GameSetup>();
        }
        Undo.RecordObject(gs, "Escape");
        gs.caneModel = AssetDatabase.LoadAssetAtPath<GameObject>(CanePath);
        gs.keyModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Key/rust_key.glb");
        // 할머니 앞 책상: 흔들의자 자리에서 가장 가까운 책상/탁자 (직접 바꾸려면 GameSetup 의 Key Table 에 끌어다 넣기)
        if (gs.keyTable == null)
        {
            var ai = Object.FindFirstObjectByType<GrandmaAI>();
            Vector3 seat = ai != null && ai.seatPoint != null ? ai.seatPoint.position : start;
            gs.keyTable = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude)
                .Where(t => { string n = t.name.ToLower(); return (n.Contains("table") || n.Contains("desk")) && t.GetComponentInChildren<Renderer>() != null
                                 && t.GetComponentInParent<HidingSpot>() == null && (t.parent == null || !(t.parent.name.ToLower().Contains("table") || t.parent.name.ToLower().Contains("desk"))); })
                .OrderBy(t => Vector3.Distance(Center(t), seat)).FirstOrDefault();
            Debug.Log("[Escape] 할머니 앞 책상 = " + (gs.keyTable != null ? gs.keyTable.name : "못 찾음"));
        }

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = zone.gameObject;
        Debug.Log($"[Escape] 서랍 {drawers}개, 냉장고 {fridges}개, 현관 문 {locked}짝 잠금, 탈출 구역 / GameSetup 설정 완료. 현관이 맞는지 Scene 의 초록 상자로 확인하세요. Ctrl+S 로 저장.");
    }

    // 할머니 책상 위에 열쇠 자리(노란 상자) 2개 만들기. Scene 에서 끌어서 원하는 곳으로 옮기면 그 자리에 열쇠가 놓임
    [MenuItem("Tools/Grandma House/4. 게임/Create Key Spots On Table (열쇠 자리 표시)")]
    static void CreateKeySpots()
    {
        var gs = Object.FindFirstObjectByType<GameSetup>();
        if (gs == null || gs.keyTable == null) { Debug.LogError("[Escape] GameSetup 의 Key Table 이 비어 있음 (Setup Escape 먼저)"); return; }
        foreach (var old in gs.keyTable.GetComponentsInChildren<ItemSpot>()) Undo.DestroyObjectImmediate(old.gameObject);
        Bounds tb = new Bounds(gs.keyTable.position, Vector3.zero);
        var rs = gs.keyTable.GetComponentsInChildren<Renderer>();
        if (rs.Length > 0) { tb = rs[0].bounds; foreach (var r in rs) tb.Encapsulate(r.bounds); }
        Vector3 along = tb.size.x >= tb.size.z ? Vector3.right : Vector3.forward;
        float span = Mathf.Max(tb.size.x, tb.size.z) * 0.25f;
        GameObject last = null;
        for (int i = 0; i < 2; i++)
        {
            Vector3 p = tb.center + along * (i == 0 ? -span : span);
            float top = tb.max.y;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, tb.max.y + 0.3f, p.z), Vector3.down, tb.size.y + 0.5f))
                if (h.collider.transform.IsChildOf(gs.keyTable)) { top = Mathf.Max(h.point.y, top - 10f); top = h.point.y; break; }
            var go = new GameObject("KeySpot_" + (i + 1));
            Undo.RegisterCreatedObjectUndo(go, "Key Spot");
            go.transform.SetParent(gs.keyTable, true);
            go.transform.position = new Vector3(p.x, top + 0.005f, p.z);
            go.AddComponent<ItemSpot>();
            last = go;
        }
        Selection.activeGameObject = last;
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Escape] 할머니 책상(" + gs.keyTable.name + ") 위에 열쇠 자리 2개 생성. Scene 의 노란 상자를 끌어서 옮기세요. Ctrl+S 로 저장.");
    }

    // (메뉴에서 뺌: 이 냉장고 모델은 문을 열면 속이 비어 보여서 사용 안 함)
    static void FixFridgeDoor()
    {
        int n = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            if (t.name.ToLower().Contains("fridge") && t.name.Contains("(Model)") && SetupFridge(t)) n++;
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log($"[Escape] 냉장고 문 {n}개 설정 완료. Ctrl+S 로 저장하세요.");
    }

    static bool SetupFridge(Transform fridge)
    {
        // 이미 제대로 된 문(문짝 그림이 들어 있는 Door)이 있으면 끝
        var old = fridge.GetComponentInChildren<Door>(true);
        if (old != null && old.GetComponentInChildren<Renderer>(true) != null) return true;

        // 프리팹(모델) 안의 부품은 다른 부모로 옮길 수 없어서 먼저 풀어줌 (예전에 문이 안 옮겨졌던 원인)
        var root = PrefabUtility.GetOutermostPrefabInstanceRoot(fridge.gameObject);
        if (root != null) PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.UserAction);

        // 예전에 빈 껍데기로 만들어진 FridgeDoor 는 지우고 다시 만듦
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        var parts = fridge.GetComponentsInChildren<MeshRenderer>().ToList();
        if (parts.Count < 2) { Debug.LogWarning("[Escape] 냉장고가 한 덩어리라 문을 만들 수 없음: " + fridge.name); return false; }
        float Vol(Bounds b) => b.size.x * b.size.y * b.size.z;
        var body = parts.OrderByDescending(r => Vol(r.bounds)).First();
        Bounds bb = body.bounds;
        float bodyThin = Mathf.Min(bb.size.x, bb.size.z);
        // 문 = 얇고 넓은 판 중 가장 큰 것 (뒤판보다 큼)
        var door = parts.Where(r => r != body && Mathf.Min(r.bounds.size.x, r.bounds.size.z) < bodyThin * 0.4f && r.bounds.size.y > bb.size.y * 0.6f)
                        .OrderByDescending(r => r.bounds.size.y * Mathf.Max(r.bounds.size.x, r.bounds.size.z)).FirstOrDefault();
        if (door == null) { Debug.LogWarning("[Escape] 냉장고 문 부분을 못 찾음: " + fridge.name); return false; }
        Bounds db = door.bounds;
        Vector3 thinAxis = db.size.x < db.size.z ? Vector3.right : Vector3.forward;
        Vector3 front = Vector3.Dot(db.center - bb.center, thinAxis) >= 0 ? thinAxis : -thinAxis;

        var doorGo = new GameObject("FridgeDoor");
        Undo.RegisterCreatedObjectUndo(doorGo, "Fridge");
        doorGo.transform.SetParent(door.transform.parent, false);
        doorGo.transform.position = db.center;
        Undo.SetTransformParent(door.transform, doorGo.transform, "Fridge");
        // 손잡이 / 장식처럼 문 앞쪽에 붙은 작은 부품도 문과 같이 움직이게
        foreach (var r in parts)
        {
            if (r == body || r == door) continue;
            bool small = Vol(r.bounds) < Vol(db) * 0.5f;
            bool inFront = Vector3.Dot(r.bounds.center - bb.center, front) > Vector3.Dot(bb.extents, new Vector3(Mathf.Abs(front.x), 0, Mathf.Abs(front.z))) * 0.5f;
            if (small && inFront) Undo.SetTransformParent(r.transform, doorGo.transform, "Fridge");
        }
        var d = Undo.AddComponent<Door>(doorGo);
        d.furnitureDoor = true; d.openAngle = 110f; d.handleHeight = 0.55f;

        // 문 안쪽 선반 자리 (문이 열리면 같이 돌아 나와서 보임)
        var spot = new GameObject("KeySpot_FridgeDoor");
        Undo.RegisterCreatedObjectUndo(spot, "Fridge");
        spot.transform.SetParent(doorGo.transform, false);
        float thick = Mathf.Abs(Vector3.Dot(db.size, front));
        spot.transform.position = new Vector3(db.center.x, bb.min.y + bb.size.y * 0.5f, db.center.z) - front * (thick * 0.5f + 0.04f);
        Undo.AddComponent<ItemSpot>(spot);
        return true;
    }

    static bool IsDrawerName(string s)
    {
        s = s.ToLower();
        return (s.Contains("jashik") || s.Contains("drawer") || s.Contains("yashchik")) && !s.Contains("ruchka");
    }

    static Vector3 Center(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return t.position;
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b.center;
    }
}
