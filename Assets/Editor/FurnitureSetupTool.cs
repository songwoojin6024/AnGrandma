using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 임시 상자로 된 장롱 / 침대(이름에 Wardrobe, Bed)를 Assets/Models/Wardrobe, Assets/Models/Bed 안의 진짜 모델로 교체.
/// 크기를 집 비율에 맞추고, 장롱은 문이 방 쪽을 보도록 돌리고 벽에 붙임. 숨는 곳 / 장롱 문 / 충돌체 / NavMesh 까지 설정.
/// </summary>
public static class FurnitureSetupTool
{
    const float WardrobeHeight = 2.0f;   // 장롱 높이 (m)
    const float BedLength = 2.05f;       // 침대 길이 (m)

    [MenuItem("Tools/Grandma House/2. 가구/Place Furniture (장롱, 침대 교체)")]
    static void Place()
    {
        var wardrobe = LoadFirstModel("Assets/Models/Wardrobe");
        var bed = LoadFirstModel("Assets/Models/Bed");
        if (wardrobe == null && bed == null) { Debug.LogError("[Furniture] Assets/Models/Wardrobe, Bed 폴더에 모델이 없음"); return; }

        int n = 0;
        Undo.SetCurrentGroupName("Place Furniture");
        int group = Undo.GetCurrentGroup();
        foreach (var spot in Object.FindObjectsByType<HidingSpot>(FindObjectsInactive.Exclude).ToArray())
        {
            bool isWardrobe = spot.kind == HidingSpot.Kind.Wardrobe;
            var prefab = isWardrobe ? wardrobe : bed;
            if (prefab == null) continue;
            Replace(spot, prefab, isWardrobe);   // 이미 교체된 것도 다시 배치 (다시 누르면 새로 맞춤)
            n++;
        }
        Undo.CollapseUndoOperations(group);

        var baker = Object.FindFirstObjectByType<NavMeshBaker>();
        if (baker != null) EditorApplication.ExecuteMenuItem("Tools/Grandma House/1. 집/Bake NavMesh");
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[Furniture] 가구 {n}개 교체 완료 + NavMesh 다시 구움. Ctrl+S 로 저장하세요.");
    }

    // ---------------------------------------------------------------- 부엌 / 욕실 가구
    // 임시 상자 자리에 크기 맞춰 꺼내 놓기. 방향은 대충이니 직접 돌려서 맞추면 됨. 임시 상자는 꺼둠(삭제 X)
    [MenuItem("Tools/Grandma House/2. 가구/Place Kitchen + Bathroom (부엌, 욕실)")]
    static void PlaceKitchenBath()
    {
        Undo.SetCurrentGroupName("Place Kitchen + Bathroom");
        int group = Undo.GetCurrentGroup();
        var parent = GameObject.Find("/Decorations");
        Transform root = parent != null ? parent.transform : null;
        int n = 0;

        var toilet = Load("Assets/Models/BathRoom/dirty_toilet.glb");
        var pack = Load("Assets/Models/BathRoom/the_bathroom_free.glb");
        var fridge = Load("Assets/Models/kitchen/1950s_refrigerator_-_old__damaged.glb");
        var shelf = Load("Assets/Models/kitchen/old_kitchen_shelf.glb");
        var cupboard = Load("Assets/Models/kitchen/old_low-poly_cupboard.glb");

        foreach (var ph in Placeholders())
        {
            string nm = ph.name.ToLower();
            GameObject made = null;
            if (nm.Contains("toilet") && toilet != null) made = Spawn(toilet, ph, Fit.Height, 0.8f, FrontRule.TankBack);
            else if (nm.Contains("bathtub") && pack != null) made = SpawnFromPack(pack, ph, new[] { "Bath_Bath_0" }, FrontRule.None);
            else if (nm.Contains("sink") && pack != null) made = SpawnFromPack(pack, ph, new[] { "Sink_Bathtube_0", "Mirror_Frames_0" }, FrontRule.MirrorBack);
            else if (nm.Contains("fridge") && fridge != null) made = Spawn(fridge, ph, Fit.Height, 1.75f, FrontRule.None);
            else if (nm.Contains("counter") && shelf != null) made = Spawn(shelf, ph, Fit.Box, 0f, FrontRule.None);
            else if (nm.Contains("storage") && cupboard != null) made = Spawn(cupboard, ph, Fit.Box, 0f, FrontRule.None);
            if (made == null) continue;
            made.name = ph.name + " (Model)";
            if (root != null) Undo.SetTransformParent(made.transform, root, "Place");
            foreach (var mf in made.GetComponentsInChildren<MeshFilter>())
                if (mf.GetComponent<Collider>() == null) Undo.AddComponent<MeshCollider>(mf.gameObject);
            n++;
        }
        Undo.CollapseUndoOperations(group);
        EditorApplication.ExecuteMenuItem("Tools/Grandma House/1. 집/Bake NavMesh");
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[Furniture] 부엌/욕실 가구 {n}개 배치 (Decorations 안). 방향이 틀린 건 Y 회전으로 돌려주세요. Ctrl+S 로 저장.");
    }

    // ---------------------------------------------------------------- 욕실 소품
    // 욕실 팩에서 수건 / 컵을 꺼내서 각 욕실 욕조·세면대에 붙임 (가구의 자식이라 가구를 옮기면 같이 움직임)
    [MenuItem("Tools/Grandma House/2. 가구/Add Bathroom Props (수건, 컵)")]
    static void AddBathroomProps()
    {
        var packPrefab = Load("Assets/Models/BathRoom/the_bathroom_free.glb");
        if (packPrefab == null) { Debug.LogError("[Props] the_bathroom_free.glb 없음"); return; }
        Undo.SetCurrentGroupName("Add Bathroom Props");
        int group = Undo.GetCurrentGroup();
        var pack = (GameObject)PrefabUtility.InstantiatePrefab(packPrefab);
        var packParts = pack.GetComponentsInChildren<Transform>(true);
        Transform P(string n) => packParts.FirstOrDefault(t => t.name == n);
        int count = 0;

        foreach (var node in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            if (node.IsChildOf(pack.transform)) continue;
            if (node.name == "Bath_Bath_0" && !HasProps(node))
            {
                // 욕조에 걸친 수건: 원래 팩에서의 상대 위치 그대로
                count += AttachRelative(P("Bath_Bath_0"), P("Fabric_ Towel_Bath_Fabric_0"), node);
            }
            else if (node.name == "Sink_Bathtube_0" && !HasProps(node))
            {
                // 세면대 옆 벽에 걸린 수건 (상대 위치 그대로)
                count += AttachRelative(P("Sink_Bathtube_0"), P("HookTowel_Fabric_0"), node);
                // 세면대 위: 컵 두 개 + 접힌 수건 (위에서 아래로 쏴서 세면대 윗면에 올려놓음)
                count += PlaceOnTop(P("Cup_glass_2_Cups_0"), node, -0.32f, 0.22f);
                count += PlaceOnTop(P("Cup_sanitazer_Cups_0"), node, -0.2f, 0.25f);
                count += PlaceOnTop(P("Fabric_Towel_folded2_Fabric_0"), node, 0.3f, 0.2f);
            }
        }
        Object.DestroyImmediate(pack);
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[Props] 욕실 소품 {count}개 추가. Ctrl+S 로 저장.");
    }

    static bool HasProps(Transform node) => node.Find("Props") != null;

    static Transform PropsHolder(Transform node)
    {
        var h = node.Find("Props");
        if (h != null) return h;
        var go = new GameObject("Props");
        Undo.RegisterCreatedObjectUndo(go, "Props");
        go.transform.SetParent(node, false);
        return go.transform;
    }

    // 원래 팩에서 anchorOrig 기준 prop 위치를, 씬의 anchor 기준으로 옮김
    static int AttachRelative(Transform anchorOrig, Transform propOrig, Transform anchor)
    {
        if (anchorOrig == null || propOrig == null) return 0;
        Matrix4x4 m = anchor.localToWorldMatrix * anchorOrig.worldToLocalMatrix * propOrig.localToWorldMatrix;
        var copy = Object.Instantiate(propOrig.gameObject);
        Undo.RegisterCreatedObjectUndo(copy, "Props");
        copy.name = propOrig.name;
        copy.transform.SetPositionAndRotation(m.GetColumn(3), m.rotation);
        copy.transform.localScale = m.lossyScale;
        copy.transform.SetParent(PropsHolder(anchor), true);
        return 1;
    }

    // 세면대 윗면에 올리기. side: 좌우(-0.5~0.5 비율), back: 뒤쪽(거울 쪽) 비율
    static int PlaceOnTop(Transform propOrig, Transform surface, float side, float back)
    {
        if (propOrig == null) return 0;
        var r = surface.GetComponent<Renderer>();
        if (r == null) return 0;
        Bounds b = r.bounds;
        // 뒤쪽 = 같은 묶음 안 거울 방향
        Vector3 backDir = Vector3.forward;
        var group = surface.parent != null ? surface.parent : surface;   // 같은 세면대 묶음 안에서만 거울 찾기
        var mirror = group.GetComponentsInChildren<Renderer>().FirstOrDefault(x => x.name.ToLower().Contains("mirror"));
        if (mirror != null) backDir = Vector3.ProjectOnPlane(mirror.bounds.center - b.center, Vector3.up).normalized;
        Vector3 sideDir = Vector3.Cross(Vector3.up, backDir);
        float width = Mathf.Abs(Vector3.Dot(b.size, new Vector3(Mathf.Abs(sideDir.x), 0, Mathf.Abs(sideDir.z))));
        float depth = Mathf.Abs(Vector3.Dot(b.size, new Vector3(Mathf.Abs(backDir.x), 0, Mathf.Abs(backDir.z))));
        Vector3 xz = b.center + sideDir * (side * width) + backDir * (back * depth);
        Vector3 from = new Vector3(xz.x, b.max.y + 0.05f, xz.z);
        float topY = b.max.y;
        var col = surface.GetComponent<Collider>();
        if (col != null && col.Raycast(new Ray(from, Vector3.down), out RaycastHit hit, 2f)) topY = hit.point.y;

        var copy = Object.Instantiate(propOrig.gameObject);
        Undo.RegisterCreatedObjectUndo(copy, "Props");
        copy.name = propOrig.name;
        copy.transform.rotation = propOrig.rotation;
        copy.transform.localScale = propOrig.lossyScale;
        Bounds pb = copy.GetComponent<Renderer>() != null ? copy.GetComponent<Renderer>().bounds : new Bounds(copy.transform.position, Vector3.zero);
        copy.transform.position += new Vector3(xz.x, topY, xz.z) - new Vector3(pb.center.x, pb.min.y, pb.center.z);
        copy.transform.SetParent(PropsHolder(surface), true);
        return 1;
    }

    // ---------------------------------------------------------------- 책상: 선택한 벽 앞에 놓기
    const float DeskWidth = 1.5f;

    [MenuItem("Tools/Grandma House/2. 가구/Place Desk At Selected Wall (선택한 벽 앞에 책상)")]
    static void PlaceDeskAtWall()
    {
        var wall = Selection.activeGameObject;
        var prefab = Load("Assets/Models/Wardrobe/wooden_office_desk.glb");
        if (wall == null || prefab == null) { Debug.LogError("[Desk] 벽을 먼저 선택하세요 (책상 모델: Assets/Models/Wardrobe/wooden_office_desk.glb)"); return; }
        Bounds wb = WorldBounds(wall);
        // 벽의 두께 방향 = 짧은 축. 그중 천장이 있는 쪽(집 안)이 방 쪽
        Vector3 n = wb.size.x < wb.size.z ? Vector3.right : Vector3.forward;
        Vector3 floorC = new Vector3(wb.center.x, wb.min.y + 0.05f, wb.center.z);
        bool InHouse(Vector3 p) => Physics.Raycast(p + Vector3.up * 0.3f, Vector3.up, 6f, ~0, QueryTriggerInteraction.Ignore);
        Vector3 room = InHouse(floorC + n * 1f) && !InHouse(floorC - n * 1f) ? n
                     : InHouse(floorC - n * 1f) && !InHouse(floorC + n * 1f) ? -n
                     : (DistanceToWall(wall, floorC + Vector3.up + n * 0.3f, n, 6f) >= DistanceToWall(wall, floorC + Vector3.up - n * 0.3f, -n, 6f) ? n : -n);

        var desk = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(desk, "Place Desk");
        desk.name = "Desk (Model)";
        var deco = GameObject.Find("/Decorations");
        if (deco != null) desk.transform.SetParent(deco.transform, true);

        // 앞 = 몸통 중심 → 손잡이들 방향
        Bounds mb = WorldBounds(desk);
        var handles = desk.GetComponentsInChildren<Renderer>().Where(r => r.name.ToLower().Contains("handle")).ToArray();
        if (handles.Length > 0)
        {
            Vector3 hc = handles.Aggregate(Vector3.zero, (a, r) => a + r.bounds.center) / handles.Length;
            Vector3 f = Vector3.ProjectOnPlane(hc - mb.center, Vector3.up);
            f = Mathf.Abs(f.x) > Mathf.Abs(f.z) ? new Vector3(Mathf.Sign(f.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(f.z));
            desk.transform.rotation = Quaternion.Euler(0, Vector3.SignedAngle(f, room, Vector3.up), 0) * desk.transform.rotation;
        }
        mb = WorldBounds(desk);
        float width = Mathf.Abs(Vector3.Dot(mb.size, new Vector3(Mathf.Abs(room.z), 0, Mathf.Abs(room.x))));   // 벽 따라가는 방향 길이
        desk.transform.localScale *= DeskWidth / Mathf.Max(0.01f, width);

        // 벽 안쪽 면에 뒷면 붙이기, 벽 가운데
        mb = WorldBounds(desk);
        float wallFace = Vector3.Dot(wb.center, room) + Extent(wb, room);
        float deskBack = Vector3.Dot(mb.center, room) - Extent(mb, room);
        desk.transform.position += room * (wallFace - deskBack + 0.02f);
        mb = WorldBounds(desk);
        Vector3 along = new Vector3(Mathf.Abs(room.z), 0, Mathf.Abs(room.x));
        desk.transform.position += along * (Vector3.Dot(wb.center, along) - Vector3.Dot(mb.center, along));
        desk.transform.position += Vector3.up * (wb.min.y - mb.min.y);

        foreach (var mf in desk.GetComponentsInChildren<MeshFilter>())
            if (mf.GetComponent<Collider>() == null) Undo.AddComponent<MeshCollider>(mf.gameObject);

        Selection.activeGameObject = desk;
        EditorApplication.ExecuteMenuItem("Tools/Grandma House/4. 게임/Setup Escape (열쇠, 지팡이, 현관)");   // 서랍 열리게 + 열쇠 후보
        EditorApplication.ExecuteMenuItem("Tools/Grandma House/1. 집/Bake NavMesh");
        Selection.activeGameObject = desk;
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Desk] 책상 배치 완료 (서랍 열림 + 열쇠 숨김 후보 추가). 위치는 직접 옮겨도 됨. Ctrl+S 로 저장.");
    }

    // ---------------------------------------------------------------- 식탁 + 의자 + 스토브
    [MenuItem("Tools/Grandma House/2. 가구/Place Dining + Stove (식탁, 의자, 스토브)")]
    static void PlaceDiningStove()
    {
        Undo.SetCurrentGroupName("Place Dining + Stove");
        int group = Undo.GetCurrentGroup();
        var deco = GameObject.Find("/Decorations");
        var table = Load("Assets/Models/kitchen/old_wooden_dining_table.glb");
        var chair = Load("Assets/Models/Chair/old_wooden_chair.glb");
        var stove = Load("Assets/Models/kitchen/stove_gas_sketchfab.glb");
        int n = 0;

        // 식탁: 임시 상자 자리, 높이 0.78m, 방 가운데 그대로
        var ph = Placeholders().FirstOrDefault(p => p.name.ToLower().Contains("diningtable"));
        if (ph != null && table != null)
        {
            var tGo = Spawn(table, ph, Fit.Height, 0.78f, FrontRule.None, pushToWall: false);
            tGo.name = "Kitchen_DiningTable (Model)";
            if (deco != null) Undo.SetTransformParent(tGo.transform, deco.transform, "Place");
            AddColliders(tGo); n++;

            // 의자 2개: 식탁 긴 변 양쪽에 식탁을 보도록
            if (chair != null)
            {
                Bounds tb = WorldBounds(tGo);
                Vector3 side = tb.size.x >= tb.size.z ? Vector3.forward : Vector3.right;   // 긴 변의 바깥 방향
                float half = Mathf.Abs(Vector3.Dot(tb.extents, side));
                foreach (float sgn in new[] { 1f, -1f })
                {
                    var c = (GameObject)PrefabUtility.InstantiatePrefab(chair);
                    Undo.RegisterCreatedObjectUndo(c, "Place");
                    c.name = "Kitchen_Chair (Model)";
                    Bounds cb = WorldBounds(c);
                    c.transform.localScale *= 0.95f / Mathf.Max(0.01f, cb.size.y);
                    Vector3 front = ModelFront(c, FrontRule.TankBack);   // 등받이 반대쪽이 앞
                    Vector3 toTable = -side * sgn;
                    if (front != Vector3.zero)
                        c.transform.rotation = Quaternion.Euler(0, Vector3.SignedAngle(front, toTable, Vector3.up), 0) * c.transform.rotation;
                    cb = WorldBounds(c);
                    float cHalf = Mathf.Abs(Vector3.Dot(cb.extents, side));
                    Vector3 target = new Vector3(tb.center.x, tb.min.y, tb.center.z) + side * sgn * (half + cHalf * 0.6f);
                    c.transform.position += target - new Vector3(cb.center.x, cb.min.y, cb.center.z);
                    if (deco != null) Undo.SetTransformParent(c.transform, deco.transform, "Place");
                    AddColliders(c); n++;
                }
            }
        }
        else Debug.LogWarning("[Furniture] 식탁 임시 상자(Kitchen_DiningTable) 또는 식탁 모델이 없음");

        // 스토브: 첫 번째 부엌 조리대 옆 (벽을 따라 비어 있는 쪽), 높이 0.9m, 조리대와 같은 벽에 붙임
        var counter = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude)
            .Where(t => t.name.StartsWith("Kitchen_Counter (Model)")).OrderBy(t => t.name.Length).FirstOrDefault();
        if (counter != null && stove != null)
        {
            Bounds kb = WorldBounds(counter.gameObject);
            Vector3 kc = new Vector3(kb.center.x, kb.min.y, kb.center.z);
            Vector3 open = OpenDirection(counter.gameObject, kc);                 // 조리대 앞(방 쪽)
            Vector3 along = new Vector3(Mathf.Abs(open.z), 0, Mathf.Abs(open.x)); // 벽을 따라가는 방향
            float alongHalf = Mathf.Abs(Vector3.Dot(kb.extents, along));
            float freePlus = DistanceToWall(counter.gameObject, kc + Vector3.up * 0.5f + along * alongHalf, along, 4f);
            float freeMinus = DistanceToWall(counter.gameObject, kc + Vector3.up * 0.5f - along * alongHalf, -along, 4f);
            Vector3 dir = freePlus >= freeMinus ? along : -along;

            var st = (GameObject)PrefabUtility.InstantiatePrefab(stove);
            Undo.RegisterCreatedObjectUndo(st, "Place");
            st.name = "Kitchen_Stove (Model)";
            Bounds sb = WorldBounds(st);
            st.transform.localScale *= 0.9f / Mathf.Max(0.01f, sb.size.y);
            Vector3 front = ModelFront(st, FrontRule.TankBack);   // 뒤쪽 높은 판 반대쪽이 앞
            if (front != Vector3.zero)
                st.transform.rotation = Quaternion.Euler(0, Vector3.SignedAngle(front, open, Vector3.up), 0) * st.transform.rotation;
            sb = WorldBounds(st);
            float sAlong = Mathf.Abs(Vector3.Dot(sb.extents, dir));
            Vector3 target = kc + dir * (alongHalf + sAlong + 0.03f);
            st.transform.position += target - new Vector3(sb.center.x, sb.min.y, sb.center.z);
            // 조리대 뒷면과 같은 벽에 맞추기
            sb = WorldBounds(st);
            float backK = Vector3.Dot(kb.center, open) - Extent(kb, open);
            float backS = Vector3.Dot(sb.center, open) - Extent(sb, open);
            st.transform.position += open * (backK - backS);
            if (deco != null) Undo.SetTransformParent(st.transform, deco.transform, "Place");
            AddColliders(st); n++;
        }
        else Debug.LogWarning("[Furniture] 부엌 조리대(Kitchen_Counter (Model)) 또는 스토브 모델이 없음");

        Undo.CollapseUndoOperations(group);
        EditorApplication.ExecuteMenuItem("Tools/Grandma House/1. 집/Bake NavMesh");
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[Furniture] 식탁/의자/스토브 {n}개 배치. 방향이 틀리면 Y 회전으로 돌려주세요. Ctrl+S 로 저장.");
    }

    // 부엌 싱크대: 스토브 오른쪽(스토브 정면에서 봤을 때)에, 높이 0.9m, 같은 벽에 붙임
    [MenuItem("Tools/Grandma House/2. 가구/Place Kitchen Sink (스토브 오른쪽)")]
    static void PlaceKitchenSink()
    {
        var stove = GameObject.Find("Kitchen_Stove (Model)");
        var prefab = Load("Assets/Models/kitchen/ruined_kitchen_sink.glb");
        if (stove == null || prefab == null) { Debug.LogError("[Furniture] Kitchen_Stove (Model) 또는 ruined_kitchen_sink.glb 없음"); return; }
        Undo.SetCurrentGroupName("Place Kitchen Sink");
        Bounds sb = WorldBounds(stove);
        Vector3 sc = new Vector3(sb.center.x, sb.min.y, sb.center.z);
        Vector3 front = OpenDirection(stove, sc);                 // 스토브 정면(방 쪽)
        Vector3 right = Vector3.Cross(Vector3.up, -front);        // 스토브를 바라봤을 때 오른쪽

        var sink = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(sink, "Place");
        sink.name = "Kitchen_Sink (Model)";
        Bounds kb = WorldBounds(sink);
        sink.transform.localScale *= 0.9f / Mathf.Max(0.01f, kb.size.y);
        Vector3 mf = ModelFront(sink, FrontRule.TankBack);         // 수도꼭지(높은 곳) 반대쪽이 앞
        if (mf != Vector3.zero)
            sink.transform.rotation = Quaternion.Euler(0, Vector3.SignedAngle(mf, front, Vector3.up), 0) * sink.transform.rotation;
        kb = WorldBounds(sink);
        float gap = Extent(sb, right) + Extent(kb, right) + 0.03f;
        Vector3 target = sc + right * gap;
        sink.transform.position += target - new Vector3(kb.center.x, kb.min.y, kb.center.z);
        // 뒷면을 스토브 뒷면(벽)에 맞춤
        kb = WorldBounds(sink);
        float backS = Vector3.Dot(sb.center, front) - Extent(sb, front);
        float backK = Vector3.Dot(kb.center, front) - Extent(kb, front);
        sink.transform.position += front * (backS - backK);
        var deco = GameObject.Find("/Decorations");
        if (deco != null) Undo.SetTransformParent(sink.transform, deco.transform, "Place");
        AddColliders(sink);
        Selection.activeGameObject = sink;
        EditorApplication.ExecuteMenuItem("Tools/Grandma House/1. 집/Bake NavMesh");
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Furniture] 싱크대 배치 (스토브 오른쪽). 방향이 틀리면 Y 회전으로 돌려주세요. Ctrl+S 로 저장.");
    }

    static void AddColliders(GameObject go)
    {
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            if (mf.GetComponent<Collider>() == null) Undo.AddComponent<MeshCollider>(mf.gameObject);
    }

    enum Fit { Height, Box, Real }
    enum FrontRule { None, TankBack, MirrorBack }

    static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

    static IEnumerable<GameObject> Placeholders()
    {
        var p = GameObject.Find("Placeholders (교체할 가구)");
        if (p == null) yield break;
        foreach (Transform t in p.transform)
            if (t.gameObject.activeSelf && t.GetComponent<HidingSpot>() == null && t.GetComponent<MeshRenderer>() != null)
                yield return t.gameObject;
    }

    static GameObject Spawn(GameObject prefab, GameObject ph, Fit fit, float size, FrontRule rule, bool pushToWall = true)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(go, "Place");
        return Arrange(go, ph, fit, size, rule, pushToWall);
    }

    // 모듈 팩에서 필요한 부품만 복사해서 하나로 묶음 (원래 팩 안에서의 상대 위치 유지 → 세면대 위 거울)
    static GameObject SpawnFromPack(GameObject packPrefab, GameObject ph, string[] parts, FrontRule rule)
    {
        var tmp = (GameObject)PrefabUtility.InstantiatePrefab(packPrefab);
        var holder = new GameObject("Part");
        Undo.RegisterCreatedObjectUndo(holder, "Place");
        var all = tmp.GetComponentsInChildren<Transform>(true);
        foreach (var name in parts)
        {
            var src = all.FirstOrDefault(t => t.name == name);
            if (src == null) { Debug.LogWarning("[Furniture] 팩에서 못 찾음: " + name); continue; }
            var copy = Object.Instantiate(src.gameObject, src.position, src.rotation);
            copy.transform.localScale = src.lossyScale;
            copy.name = name;
            copy.transform.SetParent(holder.transform, true);
        }
        Object.DestroyImmediate(tmp);
        if (holder.transform.childCount == 0) { Object.DestroyImmediate(holder); return null; }
        // 묶음의 기준점을 바닥 가운데로
        Bounds b = WorldBounds(holder);
        var pivot = new GameObject("Group");
        Undo.RegisterCreatedObjectUndo(pivot, "Place");
        pivot.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
        holder.transform.SetParent(pivot.transform, true);
        return Arrange(pivot, ph, Fit.Real, 0f, rule);
    }

    static GameObject Arrange(GameObject go, GameObject ph, Fit fit, float size, FrontRule rule, bool pushToWall = true)
    {
        Bounds pb = WorldBounds(ph);
        Undo.RecordObject(ph, "Place");
        ph.SetActive(false);   // 임시 상자는 꺼두기 (지우지 않음). 벽 거리 잴 때 방해 안 되게 먼저 끔
        var t = go.transform;
        Bounds mb = WorldBounds(go);

        // 누워 있으면 세우기 (Box 맞춤일 때는 임시 상자 비율을 믿고 그대로)
        // 긴 수평 축을 임시 상자의 긴 수평 축에 맞춤
        bool phLongX = pb.size.x >= pb.size.z, mLongX = mb.size.x >= mb.size.z;
        if (phLongX != mLongX) t.rotation = Quaternion.Euler(0, 90, 0) * t.rotation;

        // 앞쪽 = 방 쪽(가장 트인 방향). 앞을 알 수 있는 모델만 돌림
        Vector3 anchor = new Vector3(pb.center.x, pb.min.y, pb.center.z);
        Vector3 open = OpenDirection(go, anchor);
        Vector3 front = ModelFront(go, rule);
        if (front != Vector3.zero)
        {
            float yaw = Vector3.SignedAngle(front, open, Vector3.up);
            t.rotation = Quaternion.Euler(0, Mathf.Round(yaw / 90f) * 90f, 0) * t.rotation;
        }

        mb = WorldBounds(go);
        float s = 1f;
        if (fit == Fit.Height) s = size / Mathf.Max(0.01f, mb.size.y);
        else if (fit == Fit.Box) s = Mathf.Min(pb.size.x / Mathf.Max(0.01f, mb.size.x), pb.size.y / Mathf.Max(0.01f, mb.size.y), pb.size.z / Mathf.Max(0.01f, mb.size.z));
        t.localScale *= s;

        mb = WorldBounds(go);
        t.position += anchor - new Vector3(mb.center.x, mb.min.y, mb.center.z);
        // 뒤쪽 벽에 붙이기 (식탁처럼 방 가운데 두는 건 제외)
        if (!pushToWall) return go;
        mb = WorldBounds(go);
        float wall = DistanceToWall(go, new Vector3(mb.center.x, mb.min.y + 0.5f, mb.center.z), -open, 3f);
        if (wall < 3f) t.position -= open * (wall - Extent(mb, open) - 0.02f);
        return go;
    }

    // 모델의 앞 방향 추정. 변기: 물탱크(높은 부분) 반대쪽 / 세면대: 거울 반대쪽
    static Vector3 ModelFront(GameObject go, FrontRule rule)
    {
        Bounds b = WorldBounds(go);
        Vector3 back = Vector3.zero;
        if (rule == FrontRule.MirrorBack)
        {
            var m = go.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name.ToLower().Contains("mirror"));
            var s = go.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name.ToLower().Contains("sink"));
            if (m != null && s != null) back = m.bounds.center - s.bounds.center;
        }
        else if (rule == FrontRule.TankBack)
        {
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh; if (mesh == null || !mesh.isReadable) continue;
                var v = mesh.vertices;
                for (int i = 0; i < v.Length; i += 7)
                {
                    var w = mf.transform.TransformPoint(v[i]);
                    if (w.y > b.min.y + b.size.y * 0.75f) { sum += w; n++; }
                }
            }
            if (n > 0) back = sum / n - b.center;
        }
        back = Vector3.ProjectOnPlane(back, Vector3.up);
        if (back.sqrMagnitude < 1e-6f) return Vector3.zero;
        back = Mathf.Abs(back.x) > Mathf.Abs(back.z) ? new Vector3(Mathf.Sign(back.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(back.z));
        return -back;
    }

    internal static GameObject LoadFirstModel(string folder)
    {
        if (!AssetDatabase.IsValidFolder(folder)) return null;
        foreach (var guid in AssetDatabase.FindAssets("t:GameObject", new[] { folder }))
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (go != null) return go;
        }
        return null;
    }

    // forceFront: 방 쪽(앞) 방향을 직접 지정 (2층 가구 배치용). 비우면 가장 트인 쪽을 자동으로 찾음
    internal static void Replace(HidingSpot placeholder, GameObject prefab, bool isWardrobe, Vector3 forceFront = default)
    {
        var ph = placeholder.gameObject;
        var oldModel = ph.transform.Find("Model");
        Bounds pb = WorldBounds(oldModel != null ? oldModel.gameObject : ph);
        Vector3 anchor = oldModel != null ? ph.transform.position : new Vector3(pb.center.x, pb.min.y, pb.center.z);

        // 방 쪽(앞) 방향: 네 방향으로 레이를 쏴서 가장 트인 쪽
        Vector3 front = forceFront != Vector3.zero ? forceFront : OpenDirection(ph, anchor);

        GameObject root;
        if (oldModel != null)
        {
            // 다시 배치: 루트는 그대로, 모델만 새로
            root = ph;
            foreach (var hs in root.GetComponents<HidingSpot>()) Undo.DestroyObjectImmediate(hs);
            Undo.DestroyObjectImmediate(oldModel.gameObject);
        }
        else
        {
            // 새 루트 (원래 이름 / 부모 유지)
            root = new GameObject(ph.name);
            Undo.RegisterCreatedObjectUndo(root, "Place Furniture");
            root.transform.SetParent(ph.transform.parent, false);
            root.transform.position = anchor;
        }
        var kind = isWardrobe ? HidingSpot.Kind.Wardrobe : HidingSpot.Kind.UnderBed;

        var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one;

        Bounds mb = WorldBounds(model);
        if (isWardrobe)
        {
            // 누워 있으면 세우기: 가장 긴 축이 위쪽이 되도록
            if (mb.size.x > mb.size.y && mb.size.x >= mb.size.z) model.transform.rotation = Quaternion.Euler(0, 0, 90) * model.transform.rotation;
            else if (mb.size.z > mb.size.y && mb.size.z > mb.size.x) model.transform.rotation = Quaternion.Euler(90, 0, 0) * model.transform.rotation;
            mb = WorldBounds(model);
            // 거꾸로면 뒤집기: 서랍(Jashik / drawer)이 아래쪽에 있어야 함
            var drawers = model.GetComponentsInChildren<Renderer>().Where(r => r.name.ToLower().Contains("jashik") || r.name.ToLower().Contains("drawer")).ToArray();
            if (drawers.Length > 0 && drawers.Average(r => r.bounds.center.y) > mb.center.y)
                model.transform.rotation = Quaternion.Euler(0, 0, 180) * model.transform.rotation;
            mb = WorldBounds(model);

            // 모델 앞쪽 = 몸통 중심에서 문짝 중심 방향
            var doorRs = model.GetComponentsInChildren<Renderer>().Where(r => IsDoorName(r.name)).ToArray();
            Vector3 modelFront = Vector3.forward;
            if (doorRs.Length > 0)
            {
                Vector3 dc = doorRs.Aggregate(Vector3.zero, (s, r) => s + r.bounds.center) / doorRs.Length;
                modelFront = Vector3.ProjectOnPlane(dc - mb.center, Vector3.up);
                modelFront = Mathf.Abs(modelFront.x) > Mathf.Abs(modelFront.z)
                    ? new Vector3(Mathf.Sign(modelFront.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(modelFront.z));
            }
            float yaw = Vector3.SignedAngle(modelFront, front, Vector3.up);
            model.transform.rotation = Quaternion.Euler(0, Mathf.Round(yaw / 90f) * 90f, 0) * model.transform.rotation;
            mb = WorldBounds(model);
            model.transform.localScale *= WardrobeHeight / Mathf.Max(0.01f, mb.size.y);
        }
        else
        {
            // 침대: 눕히기 (긴 축은 수평, 베개/시트가 위쪽에 오는 방향을 고름)
            LayBedDown(model);
            mb = WorldBounds(model);

            // 머리(베개) 쪽을 가장 가까운 벽으로 향하게
            Vector3 wallDir = Vector3.forward; float wallDist = float.MaxValue;
            if (forceFront != Vector3.zero) { wallDir = -forceFront; wallDist = 0f; }
            else foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
            {
                float dist = DistanceToWall(root, anchor + Vector3.up * 0.5f, d, 6f);
                if (dist < wallDist) { wallDist = dist; wallDir = d; }
            }
            Vector3 headDir = Vector3.ProjectOnPlane(TopPartsCenter(model, pillowOnly: true) - mb.center, Vector3.up);
            if (headDir.sqrMagnitude > 1e-6f)
            {
                float yaw = Vector3.SignedAngle(headDir, wallDir, Vector3.up);
                model.transform.rotation = Quaternion.Euler(0, Mathf.Round(yaw / 90f) * 90f, 0) * model.transform.rotation;
            }
            mb = WorldBounds(model);
            model.transform.localScale *= BedLength / Mathf.Max(0.01f, Mathf.Max(mb.size.x, mb.size.z));
            bedWallDir = wallDir;
        }

        // 바닥 가운데를 맞추고, 장롱은 뒷면을 뒤쪽 벽에 붙임
        mb = WorldBounds(model);
        model.transform.position += anchor - new Vector3(mb.center.x, mb.min.y, mb.center.z);
        if (isWardrobe)
        {
            mb = WorldBounds(model);
            float wall = DistanceToWall(root, new Vector3(mb.center.x, mb.min.y + 1f, mb.center.z), -front, 3f);
            if (wall < 3f) model.transform.position -= front * (wall - Extent(mb, front) - 0.02f);
        }
        else
        {
            // 침대 머리를 벽에 붙임
            mb = WorldBounds(model);
            float wall = DistanceToWall(root, new Vector3(mb.center.x, mb.min.y + 0.5f, mb.center.z), bedWallDir, 4f);
            if (wall < 4f) model.transform.position += bedWallDir * (wall - Extent(mb, bedWallDir) - 0.05f);
            Debug.Log($"[Furniture] {root.name}: 머리 방향 {bedWallDir}, 벽까지 {wall:F2}m");
        }

        // 충돌체 (E 로 숨기 / 할머니 길찾기 장애물)
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>())
            if (mf.GetComponent<Collider>() == null) Undo.AddComponent<MeshCollider>(mf.gameObject);

        // 장롱 문짝에 Door (두 짝이면 바깥쪽이 경첩이 되도록 Door 가 알아서 처리)
        var doors = new List<Door>();
        if (isWardrobe)
            foreach (var t in model.GetComponentsInChildren<Transform>())
            {
                if (!IsDoorName(t.name) || t.GetComponentInChildren<Renderer>() == null) continue;
                if (t.parent != null && IsDoorName(t.parent.name)) continue;   // 문짝 안쪽 부품은 건너뜀
                var d = t.GetComponent<Door>();
                if (d == null) d = Undo.AddComponent<Door>(t.gameObject);
                d.openAngle = 100f;
                doors.Add(d);
            }

        var spot = Undo.AddComponent<HidingSpot>(root);
        spot.kind = kind;
        spot.doors = doors.ToArray();

        if (root != ph) Undo.DestroyObjectImmediate(ph);
    }

    static Vector3 bedWallDir;

    /// <summary>6가지 방향 중 "가장 긴 축이 수평이고, 베개/시트가 가장 위에 있는" 방향으로 돌림</summary>
    static void LayBedDown(GameObject model)
    {
        var start = model.transform.rotation;
        Quaternion[] cands = {
            Quaternion.identity, Quaternion.Euler(90, 0, 0), Quaternion.Euler(-90, 0, 0),
            Quaternion.Euler(0, 0, 90), Quaternion.Euler(0, 0, -90), Quaternion.Euler(180, 0, 0) };
        Quaternion best = start; float bestScore = float.MinValue;
        foreach (var q in cands)
        {
            model.transform.rotation = q * start;
            Bounds b = WorldBounds(model);
            bool longHorizontal = Mathf.Max(b.size.x, b.size.z) > b.size.y;
            float top = (TopPartsCenter(model, pillowOnly: false).y - b.center.y) / Mathf.Max(0.01f, b.size.y);
            float score = top + (longHorizontal ? 10f : 0f);
            if (score > bestScore) { bestScore = score; best = model.transform.rotation; }
        }
        model.transform.rotation = best;
    }

    // 베개 / 시트 / 매트리스 부분의 중심 (없으면 가장 작은 부품들)
    static Vector3 TopPartsCenter(GameObject model, bool pillowOnly)
    {
        var rs = model.GetComponentsInChildren<Renderer>();
        string[] keys = pillowOnly ? new[] { "pillow" } : new[] { "pillow", "lagen", "sheet", "mattress", "blanket" };
        var top = rs.Where(r => { var n = r.name.ToLower(); return keys.Any(k => n.EndsWith(k + "_0") || n.EndsWith(k)); }).ToArray();
        if (top.Length == 0)
        {
            var biggest = rs.OrderByDescending(r => r.bounds.size.sqrMagnitude).FirstOrDefault();
            top = rs.Where(r => r != biggest).ToArray();
        }
        if (top.Length == 0) return WorldBounds(model).center;
        return top.Aggregate(Vector3.zero, (acc, r) => acc + r.bounds.center) / top.Length;
    }

    // 러시아어 이름(Dver' = 문) 도 인식
    static bool IsDoorName(string n)
    {
        n = n.ToLower();
        return (n.Contains("door") || n.Contains("dver")) && !n.Contains("ruchka") && !n.Contains("handle");
    }

    static Vector3 OpenDirection(GameObject self, Vector3 anchor)
    {
        Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
        Vector3 best = Vector3.forward; float bestDist = -1f;
        Vector3 origin = anchor + Vector3.up;
        foreach (var d in dirs)
        {
            float dist = DistanceToWall(self, origin, d, 6f);
            if (dist > bestDist) { bestDist = dist; best = d; }
        }
        return best;
    }

    static float DistanceToWall(GameObject self, Vector3 origin, Vector3 dir, float max)
    {
        float dist = max;
        foreach (var h in Physics.RaycastAll(origin, dir, max, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(self.transform)) continue;
            if (h.collider.GetComponentInParent<FirstPersonController>() != null) continue;
            if (h.collider.GetComponentInParent<Door>() != null) continue;
            dist = Mathf.Min(dist, h.distance);
        }
        return dist;
    }

    static float Extent(Bounds b, Vector3 dir) =>
        Mathf.Abs(b.extents.x * dir.x) + Mathf.Abs(b.extents.y * dir.y) + Mathf.Abs(b.extents.z * dir.z);

    static Bounds WorldBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
