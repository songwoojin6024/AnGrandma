using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Grandma House > 1. 집 > Generate 2F (2층 만들기)
/// 지금 열려 있는 GrandmaHouse 씬에 2층 방(벽, 문, 창문, 천장, 지붕, 조명, 카펫)을 추가.
/// 1층과 가구는 건드리지 않음. 다시 실행하면 "2F_Rooms" 만 지우고 새로 만듦.
///
/// 평면도 수정법: Layout2 글자만 바꾸고 다시 실행.
///   한 글자 = 2.5m x 2.5m 칸 (1층과 같은 격자),  '.' = 2층 없음
///   'T' = 계단 구멍 (1층 계단 자리 그대로, 바꾸지 말 것)
/// </summary>
public static class SecondFloorGenerator
{
    const string PrefabDir = "Assets/Scenes/ZNS3D/Prefabs/";
    const string MatDir    = "Assets/Scenes/ZNS3D/Vintage Living Room Game Pack/Materials/";
    const float  Cell = 2.5f;
    const bool   InteriorIsLocalPlusZ = true;
    const string RootName = "2F_Rooms";

    // 1층 평면도와 같은 칸 기준 (1층 바닥이 있는 칸은 전부 2층도 채움 → 빈 테라스 없음)
    static readonly string[] Layout2 =
    {
        // 0123456789A
          "PPBBBBWWYYY",  // 0   P 작은 침실, B 큰 침실, W 욕실, Y 작은 거실
          "PPBBBBWWYYY",  // 1
          "HHHHHHHHHHH",  // 2   H 복도 (계단 올라오면 여기)
          "THHHHHHHGGG",  // 3   T 계단 구멍, G 손님방
          "THHHHHHHGGG",  // 4
          "THXXXLLLGGG",  // 5   X 초록 침실, L 서재
          "UUXXXLLLLLL",  // 6   U 창고
          "UU.....LLL.",  // 7
    };

    static readonly Dictionary<char, string> RoomNames = new Dictionary<char, string>
    {
        { 'P', "2F_Bedroom_Small" }, { 'B', "2F_Bedroom_Master" }, { 'W', "2F_Bathroom" },
        { 'Y', "2F_SittingRoom" },   { 'H', "2F_Hallway" },        { 'G', "2F_GuestRoom" },
        { 'X', "2F_Bedroom_Green" }, { 'L', "2F_Library" },        { 'U', "2F_Storage" },
        { 'T', "2F_Stairwell" },
    };

    static readonly (char a, char b, string type, int count)[] Doors =
    {
        ('P','H',"small",1), ('B','H',"small",1), ('W','H',"small",1), ('Y','H',"small",1),
        ('G','H',"small",1), ('X','H',"small",1), ('L','H',"small",1), ('U','H',"small",1),
    };

    static readonly (char a, char b)[] OpenPairs = { ('T','H') };
    static readonly HashSet<char> WindowRooms = new HashSet<char> { 'P','B','Y','G','X','L','U' };
    static readonly HashSet<char> NoLightRooms = new HashSet<char> { 'T' };

    const float LightIntensity = 0.5f;   // 거의 안 보일 정도 (손전등 필요)
    const float LightRange = 7f;

    // ------------------------------------------------------------------
    static GameObject pWall, pSmallDoor, pBigDoor, pWin1, pWin2, pFloor, pCeiling;
    static float wallH, wallT, ceilThk, baseY;
    static Vector3 origin;   // 1층 격자의 (0,0) 월드 위치
    static Material matWalls;
    static readonly Dictionary<(int, int), (bool h, bool v)> vertexMarks = new Dictionary<(int, int), (bool h, bool v)>();

    [MenuItem("Tools/Grandma House/1. 집/Generate 2F (2층 만들기)")]
    static void Generate()
    {
        var house = GameObject.Find("GrandmaHouse");
        if (house == null) { Debug.LogError("[2F] GrandmaHouse 오브젝트를 찾을 수 없음 (GrandmaHouse 씬을 열고 실행)"); return; }
        var root = house.transform;
        if (!LoadAssets()) return;

        if (!InitGrid(root)) return;

        var old = root.Find(RootName);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        vertexMarks.Clear();
        var top    = new GameObject(RootName).transform;
        top.SetParent(root, true);
        var tWalls = Child(top, "2F_Walls");
        var tCeil  = Child(top, "2F_Ceilings");
        var tRoof  = Child(top, "Roof");
        var tLight = Child(top, "2F_Lights");
        var tProps = Child(top, "2F_Props");

        var doorEdges = ComputeDoorEdges();
        int rows = Layout2.Length, cols = Layout2.Max(s => s.Length);

        for (int r = 0; r < rows; r++)
        for (int c = 0; c < cols; c++)
        {
            char a = Lab(r, c);
            if (a == '.') continue;
            Vector3 center = CellCenter(r, c);

            PlaceTile(pCeiling, center, baseY + wallH, false, tCeil);
            PlaceTile(pFloor, center, baseY + wallH + ceilThk, false, tRoof);   // 지붕 (달빛 새는 것 방지)

            for (int side = 0; side < 4; side++)
            {
                var (nr, nc) = Neighbor(r, c, side);
                char b = Lab(nr, nc);
                if (b == a) continue;
                if (b != '.' && IsOpen(a, b)) continue;

                EdgeGeom(r, c, side, out Vector3 lineStart, out Vector3 along, out Vector3 inward);
                string id = EdgeId(r, c, side);

                if (b == '.')
                {
                    if (WindowRooms.Contains(a) && (r + c) % 2 == 0)
                        PlaceWall(((r + c) / 2) % 2 == 0 ? pWin1 : pWin2, lineStart, along, Cell, inward, tWalls, false);
                    else
                        PlaceWall(pWall, lineStart, along, Cell, inward, tWalls, false);
                }
                else if (doorEdges.TryGetValue(id, out string type))
                {
                    bool secondSide = a > b;
                    PlaceDoorWall(type == "big" ? pBigDoor : pSmallDoor, lineStart, along, inward, tWalls, secondSide);
                }
                else
                {
                    PlaceWall(pWall, lineStart, along, Cell, inward, tWalls, false);
                }
                MarkVertices(r, c, side);
            }
        }

        PlaceCornerBlocks(tWalls);
        AddLights(tLight);
        AddProps(tProps);
        AddColliders(top);
        int doors = AddDoorScripts(top);

        Undo.RegisterCreatedObjectUndo(top.gameObject, "Generate 2F");
        Selection.activeGameObject = top.gameObject;
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[2F] 2층 생성 완료: 바닥 높이 {baseY:F2}m, 문 {doors}개. " +
                  "Ctrl+S 로 저장하고 Tools > Grandma House > 1. 집 > Bake NavMesh 다시 실행");
    }

    static bool InitGrid(Transform root)
    {
        var floors1 = root.Find("1F_Floors");
        var floor2 = root.Find("2F_Floor");
        if (floors1 == null || floor2 == null) { Debug.LogError("[2F] 1F_Floors / 2F_Floor 를 찾을 수 없음"); return false; }
        // 1층 격자 기준점: 1층 바닥 전체의 왼쪽(minX) / 위쪽(maxZ)
        Bounds b1 = GetB(floors1.gameObject);
        origin = new Vector3(b1.min.x, 0f, b1.max.z);
        baseY = GetB(floor2.gameObject).max.y;   // 2층 바닥 윗면
        Measure();
        return true;
    }

    // ------------------------------------------------------------------ 에셋
    static bool LoadAssets()
    {
        GameObject P(string n) => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + n + ".prefab");
        pWall = P("wall_default 1"); pSmallDoor = P("wall_with_small_door"); pBigDoor = P("wall_with_big_door");
        pWin1 = P("wall_with_one_window"); pWin2 = P("wall_with_two_window");
        pFloor = P("floor_big"); pCeiling = P("ceiling_big");
        if (new[] { pWall, pSmallDoor, pBigDoor, pWin1, pWin2, pFloor, pCeiling }.Any(p => p == null))
        {
            Debug.LogError("[2F] 프리팹을 찾을 수 없음: " + PrefabDir);
            return false;
        }
        matWalls = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "Mat_Walls.mat");
        return true;
    }

    static void Measure()
    {
        var w = (GameObject)PrefabUtility.InstantiatePrefab(pWall);
        w.transform.rotation = Quaternion.LookRotation(InteriorIsLocalPlusZ ? Vector3.forward : Vector3.back);
        var b = GetB(w);
        wallH = b.size.y; wallT = b.size.z;
        Object.DestroyImmediate(w);

        var cgo = (GameObject)PrefabUtility.InstantiatePrefab(pCeiling);
        ceilThk = Mathf.Max(GetB(cgo).size.y, 0.01f);
        Object.DestroyImmediate(cgo);
    }

    // ------------------------------------------------------------------ 배치 (1층 생성기와 같은 방식, 높이만 baseY)
    static GameObject PlaceWall(GameObject prefab, Vector3 lineStart, Vector3 along, float segLen,
                                Vector3 inward, Transform parent, bool hideDoorLeaf, float scaleOverride = -1f)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.rotation = Quaternion.LookRotation(InteriorIsLocalPlusZ ? inward : -inward, Vector3.up);
        float sign = Vector3.Dot(go.transform.rotation * Vector3.right, along) >= 0 ? 1f : -1f;

        go.transform.position = Vector3.zero;
        go.transform.localScale = new Vector3(sign, 1, 1);
        float natural = Vector3.Dot(GetB(go).size, Abs(along));
        float s = scaleOverride > 0 ? scaleOverride : segLen / natural;
        go.transform.localScale = new Vector3(sign * s, 1, 1);

        var b = GetB(go);
        Vector3 target = lineStart + along * (segLen * 0.5f);
        Vector3 delta = along * (Vector3.Dot(target, along) - Vector3.Dot(b.center, along));
        float curOuter = Vector3.Dot(b.center, inward) - Vector3.Dot(b.extents, Abs(inward));
        delta += inward * (Vector3.Dot(lineStart, inward) - curOuter);
        delta.y += baseY - b.min.y;
        go.transform.position += delta;

        if (hideDoorLeaf)
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLower();
                if (t != go.transform && n.Contains("door") && !n.Contains("frame")) t.gameObject.SetActive(false);
            }
        return go;
    }

    static void PlaceDoorWall(GameObject prefab, Vector3 lineStart, Vector3 along, Vector3 inward, Transform parent, bool hideLeaf)
    {
        var probe = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        probe.transform.rotation = Quaternion.LookRotation(InteriorIsLocalPlusZ ? inward : -inward);
        float natural = Vector3.Dot(GetB(probe).size, Abs(along));
        Object.DestroyImmediate(probe);

        float ratio = Cell / natural;
        if (ratio > 0.8f && ratio < 1.25f)
        {
            PlaceWall(prefab, lineStart, along, Cell, inward, parent, hideLeaf);
            return;
        }
        float len = Mathf.Min(natural, Cell);
        float side = (Cell - len) * 0.5f;
        PlaceWall(prefab, lineStart + along * side, along, len, inward, parent, hideLeaf, len / natural);
        if (side > 0.05f)
        {
            PlaceWall(pWall, lineStart, along, side, inward, parent, false);
            PlaceWall(pWall, lineStart + along * (side + len), along, side, inward, parent, false);
        }
    }

    static GameObject PlaceTile(GameObject prefab, Vector3 center, float y, bool alignTop, Transform parent)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.position = Vector3.zero;
        var b = GetB(go);
        go.transform.localScale = new Vector3(Cell / b.size.x, 1, Cell / b.size.z);
        b = GetB(go);
        go.transform.position += new Vector3(center.x - b.center.x, alignTop ? y - b.max.y : y - b.min.y, center.z - b.center.z);
        return go;
    }

    static void PlaceCornerBlocks(Transform parent)
    {
        float bt = wallT * 0.98f;
        foreach (var kv in vertexMarks)
        {
            if (!(kv.Value.h && kv.Value.v)) continue;
            int i = kv.Key.Item1, j = kv.Key.Item2;
            Vector3 v = origin + new Vector3(j * Cell, 0, -i * Cell);
            foreach (var (rr, cc) in new[] { (i - 1, j - 1), (i - 1, j), (i, j - 1), (i, j) })
            {
                if (Lab(rr, cc) == '.') continue;
                float sx = cc == j ? 1 : -1;
                float sz = rr == i ? -1 : 1;
                Box("Corner", parent, v + new Vector3(sx * bt * 0.5f, baseY + wallH * 0.5f, sz * bt * 0.5f),
                    new Vector3(bt, wallH, bt), matWalls);
            }
        }
    }

    static void AddLights(Transform parent)
    {
        foreach (var grp in AllCells().Where(rc => Lab(rc.r, rc.c) != '.').GroupBy(rc => Lab(rc.r, rc.c)))
        {
            if (NoLightRooms.Contains(grp.Key)) continue;
            var cells = grp.ToList();
            foreach (var (r, c) in cells.Where((_, idx) => idx % 4 == 0))
            {
                var go = new GameObject($"Light_{RoomName(grp.Key)}");
                go.transform.SetParent(parent);
                go.transform.position = CellCenter(r, c) + Vector3.up * (baseY + wallH - 0.5f);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = LightRange; l.intensity = LightIntensity; l.color = new Color(1f, 0.72f, 0.45f);
                l.shadows = LightShadows.None;
            }
        }
    }

    static void AddProps(Transform parent)
    {
        GameObject P(string n) => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + n + ".prefab");
        void Put(string prefab, char room, bool ceiling, float yaw = 0)
        {
            var p = P(prefab); if (p == null) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(p, parent);
            go.name = $"{RoomName(room)}_{prefab}";
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var b = GetB(go);
            Vector3 c = RoomCenter(room);
            float y = ceiling ? baseY + wallH : baseY + 0.005f;
            go.transform.position += new Vector3(c.x - b.center.x, ceiling ? y - b.max.y : y - b.min.y, c.z - b.center.z);
        }
        Put("carpet_1", 'H', false);
        Put("antique_light", 'H', true);
        Put("carpet_2", 'B', false);
        Put("antique_light", 'B', true);
        Put("carpet_3", 'G', false);
        Put("carpet_1", 'L', false);
        Put("carpet_2", 'X', false);
    }

    static void AddColliders(Transform root)
    {
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            if (mf.GetComponent<Collider>() == null && mf.sharedMesh != null)
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
    }

    // Setup Doors 와 같은 규칙으로 2층 문짝에만 Door 를 붙임
    static int AddDoorScripts(Transform root)
    {
        int n = 0;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(false))
        {
            string name = mf.name.ToLower();
            if (!name.Contains("door") || name.Contains("frame") || name.StartsWith("wall")) continue;
            if (mf.GetComponent<Door>() != null) continue;
            mf.gameObject.AddComponent<Door>();
            n++;
        }
        return n;
    }


    // ================================================================== 2층 가구
    // Tools > Grandma House > 1. 집 > Furnish 2F (2층 가구 배치)
    // 참고 이미지 느낌으로 방마다 가구를 놓음. 다시 실행하면 2F_Furniture 만 지우고 새로 놓음.
    // 침대 / 장롱은 1층처럼 숨는 곳(HidingSpot)으로 만들어짐.
    // 방향이 틀린 가구는 Y 회전을 90 / 180 으로 돌려주면 됨.

    const bool PackFrontIsPlusZ = true;   // ZNS3D 가구 팩의 앞쪽이 로컬 +Z 라고 가정 (거꾸로면 false)
    enum Face { None, PackZ, HighBack, MirrorBack }

    static readonly Vector3 N = Vector3.forward, S = Vector3.back, E = Vector3.right, W = Vector3.left;
    static Transform furnRoot;

    [MenuItem("Tools/Grandma House/1. 집/Furnish 2F (2층 가구 배치)")]
    static void Furnish()
    {
        var house = GameObject.Find("GrandmaHouse");
        if (house == null) { Debug.LogError("[2F] GrandmaHouse 를 찾을 수 없음"); return; }
        var rooms = house.transform.Find(RootName);
        if (rooms == null) { Debug.LogError("[2F] 먼저 Generate 2F 를 실행하세요"); return; }
        if (!LoadAssets() || !InitGrid(house.transform)) return;

        Undo.SetCurrentGroupName("Furnish 2F");
        int group = Undo.GetCurrentGroup();
        var old = rooms.Find("2F_Furniture");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        var go = new GameObject("2F_Furniture");
        Undo.RegisterCreatedObjectUndo(go, "Furnish 2F");
        furnRoot = go.transform;
        furnRoot.SetParent(rooms, true);
        Physics.SyncTransforms();

        GameObject M(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);
        GameObject Pk(string n) => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + n + ".prefab");
        var bed = FurnitureSetupTool.LoadFirstModel("Assets/Models/Bed");
        var wardrobe = M("Assets/Models/Wardrobe/old_vintage_wardrobe__gameready_pbr (1).glb") ?? FurnitureSetupTool.LoadFirstModel("Assets/Models/Wardrobe");
        var desk = M("Assets/Models/Wardrobe/wooden_office_desk.glb");
        var chair = M("Assets/Models/Chair/old_wooden_chair.glb");
        var cupboard = M("Assets/Models/kitchen/old_low-poly_cupboard.glb");
        var shelf = M("Assets/Models/kitchen/old_kitchen_shelf.glb");
        var toilet = M("Assets/Models/BathRoom/dirty_toilet.glb");
        var bathPack = M("Assets/Models/BathRoom/the_bathroom_free.glb");
        var mirror = M("Assets/Models/Mirror/old_broken_mirror.glb");

        // ---- P 작은 침실 (분홍 침대 느낌)
        Hide("P_Bed", bed, false, C(0, 0, 0.3f, 0.2f), S);
        Hide("P_Wardrobe", wardrobe, true, C(1, 1, 0.75f, -0.2f), W);
        Put("P_Carpet", Pk("carpet_2"), C(1, 0, 1.25f, 0.6f), Vector3.zero, Face.None);
        Put("P_Lamp", Pk("light_tall"), C(1, 0, -0.95f, -0.9f), E, Face.PackZ);

        // ---- B 큰 침실: 가운데 침대 + 양옆 협탁 + 장롱
        Hide("B_Bed", bed, false, Mid(0, 3, 0, 4, 0f, 0.2f), S);
        Put("B_Nightstand_L", cupboard, Mid(0, 3, 0, 4, -1.6f, 0.95f), S, Face.None, 0.65f);
        Put("B_Nightstand_R", cupboard, Mid(0, 3, 0, 4, 1.6f, 0.95f), S, Face.None, 0.65f);
        Hide("B_Wardrobe", wardrobe, true, C(1, 2, -0.75f, 0f), E);
        Put("B_Chair", chair, C(1, 5, 0.2f, -0.2f), Vector3.zero, Face.HighBack, 0.95f, 225f);
        Put("B_Lamp", Pk("light_tall"), C(0, 5, 0.95f, 0.95f), W, Face.PackZ);

        // ---- W 욕실: 욕조 + 변기 + 세면대(거울)
        PutPack("W_Bathtub", bathPack, new[] { "Bath_Bath_0" }, Mid(0, 6, 0, 7, 0f, 0.6f), S);
        Put("W_Toilet", toilet, C(1, 7, 0.8f, -0.4f), W, Face.HighBack, 0.8f);
        PutPack("W_Sink", bathPack, new[] { "Sink_Bathtube_0", "Mirror_Frames_0" }, C(1, 6, -0.8f, -0.2f), E, mirrorBack: true);

        // ---- Y 작은 거실: 소파 + 티테이블 + 전축
        Put("Y_Sofa", Pk("sofa_big"), C(0, 9, 0f, 0.8f), S, Face.PackZ);
        Put("Y_Carpet", Pk("carpet_3"), C(1, 9, 0f, 0.6f), Vector3.zero, Face.None);
        Put("Y_TeaTable", Pk("tea_table 1"), C(1, 9, 0f, 0.6f), Vector3.zero, Face.None);
        var cab = Put("Y_Cabinet", Pk("tv_desk"), C(1, 10, 0.8f, -0.3f), W, Face.PackZ);
        OnTop("Y_Gramophone", Pk("gramophone"), cab);
        Put("Y_Lamp", Pk("light_tall"), C(1, 8, -0.95f, -0.95f), E, Face.PackZ);

        // ---- H 복도: 벽 쪽 수납장 + 꽃병, 책장
        var side = Put("H_Sideboard", Pk("tv_desk"), Mid(2, 5, 2, 6, 0f, 0.85f), S, Face.PackZ);
        OnTop("H_Vase", Pk("vase_1"), side);
        Put("H_Bookshelf_1", Pk("bookshelf"), C(4, 4, 0f, -0.9f), N, Face.PackZ);
        Put("H_Bookshelf_2", Pk("bookshelf"), C(4, 7, 0f, -0.9f), N, Face.PackZ);
        Put("H_Clock", Pk("clock_wall"), C(2, 3, 0f, 1.0f), S, Face.PackZ, -1f, 0f, 1.7f);

        // ---- G 손님방: 침대 두 개 + 협탁 + 장롱
        Hide("G_Bed_1", bed, false, C(3, 10, 0.3f, 0f), W);
        Hide("G_Bed_2", bed, false, C(5, 10, 0.3f, 0f), W);
        Put("G_Nightstand", cupboard, C(4, 10, 0.95f, 0f), W, Face.None, 0.65f);
        Hide("G_Wardrobe", wardrobe, true, C(3, 8, 0f, 0.75f), S);

        // ---- X 초록 침실: 침대 + 장롱 + 책상
        Hide("X_Bed", bed, false, C(6, 3, 0f, -0.3f), N);
        Hide("X_Wardrobe", wardrobe, true, C(5, 2, -0.75f, 0f), E);
        Put("X_Desk", desk, C(5, 4, 0.75f, 0f), W, Face.None, 0.78f);

        // ---- L 서재: 책장으로 둘러싸고 가운데 책상
        Put("L_Bookshelf_1", Pk("bookshelf"), C(6, 5, 0f, -0.9f), N, Face.PackZ);
        Put("L_Bookshelf_2", Pk("bookshelf"), C(6, 6, 0f, -0.9f), N, Face.PackZ);
        Put("L_Bookshelf_3", Pk("bookshelf"), C(5, 5, -0.9f, 0f), E, Face.PackZ);
        Put("L_Bookshelf_4", Pk("bookshelf"), C(6, 10, 0.9f, 0f), W, Face.PackZ);
        var ld = Put("L_Desk", desk, C(7, 8, 0f, -0.75f), N, Face.None, 0.78f);
        OnTop("L_DeskLamp", Pk("light_desk"), ld);
        Put("L_Chair", chair, C(7, 8, 0f, 0.15f), S, Face.HighBack, 0.95f, 0f, 0f, false);
        Put("L_Sofa", Pk("sofa_small"), C(6, 9, 0f, 0.8f), S, Face.PackZ);

        // ---- U 창고
        Put("U_Shelf", shelf, C(7, 0, -0.9f, 0f), E, Face.None, 1.9f);
        Put("U_Cupboard", cupboard, C(7, 1, 0.2f, -0.9f), N, Face.None, 1.1f);

        foreach (var mf in furnRoot.GetComponentsInChildren<MeshFilter>(true))
            if (mf.GetComponent<Collider>() == null && mf.sharedMesh != null)
                Undo.AddComponent<MeshCollider>(mf.gameObject);

        // 수납장 문 열리게 + 안에 아이템(열쇠) 숨길 자리
        Physics.SyncTransforms();
        MakeCabinetOpenable(cab);
        MakeCabinetOpenable(side);

        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[2F] 2층 가구 배치 완료 (2F_Rooms/2F_Furniture). 방향이 틀린 건 Y 회전으로 돌리고 Ctrl+S, 그다음 Bake NavMesh");
    }

    // 칸 (r,c) 가운데 + (dx, dz) m.  dz 는 +면 위쪽(북쪽)
    static Vector3 C(int r, int c, float dx, float dz) => CellCenter(r, c) + new Vector3(dx, baseY, dz);
    // 두 칸의 가운데 + 오프셋
    static Vector3 Mid(int r1, int c1, int r2, int c2, float dx, float dz) =>
        (CellCenter(r1, c1) + CellCenter(r2, c2)) * 0.5f + new Vector3(dx, baseY, dz);

    // 숨는 곳 (침대 / 장롱): 1층 가구 도구로 모델 교체 → 장롱 문, 숨기, 충돌체까지 자동
    static void Hide(string name, GameObject prefab, bool isWardrobe, Vector3 pos, Vector3 front)
    {
        if (prefab == null) { Debug.LogWarning("[2F] 모델 없음: " + name); return; }
        Vector3 size = isWardrobe ? new Vector3(1.2f, 2.0f, 0.6f) : new Vector3(1.6f, 0.6f, 2.0f);
        if (Mathf.Abs(front.x) > 0.5f) size = new Vector3(size.z, size.y, size.x);   // 앞이 동/서면 돌린 크기
        var ph = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Undo.RegisterCreatedObjectUndo(ph, "Furnish 2F");
        ph.name = name;
        ph.transform.SetParent(furnRoot, true);
        ph.transform.position = pos + Vector3.up * size.y * 0.5f;
        ph.transform.localScale = size;
        Object.DestroyImmediate(ph.GetComponent<Collider>());   // 벽 거리 잴 때 방해 안 되게
        var spot = ph.AddComponent<HidingSpot>();
        spot.kind = isWardrobe ? HidingSpot.Kind.Wardrobe : HidingSpot.Kind.UnderBed;
        FurnitureSetupTool.Replace(spot, prefab, isWardrobe, front);
        Physics.SyncTransforms();
    }

    // 일반 가구: pos 에 바닥을 맞추고, front(앞이 볼 방향)가 있으면 그쪽을 보게 돌리고 등 뒤 벽에 붙임
    static GameObject Put(string name, GameObject prefab, Vector3 pos, Vector3 front, Face face,
                          float height = -1f, float yaw = 0f, float liftY = 0f, bool push = true)
    {
        if (prefab == null) { Debug.LogWarning("[2F] 모델 없음: " + name); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(go, "Furnish 2F");
        go.name = name;
        go.transform.SetParent(furnRoot, true);
        Arrange(go, pos, front, face, height, yaw, liftY, push);
        return go;
    }

    // 욕실 팩에서 필요한 부품만 꺼내 하나로 묶어서 배치
    static GameObject PutPack(string name, GameObject pack, string[] parts, Vector3 pos, Vector3 front, bool mirrorBack = false)
    {
        if (pack == null) { Debug.LogWarning("[2F] 욕실 팩 없음"); return null; }
        var tmp = (GameObject)PrefabUtility.InstantiatePrefab(pack);
        var holder = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(holder, "Furnish 2F");
        var all = tmp.GetComponentsInChildren<Transform>(true);
        var inner = new GameObject("Parts").transform;
        foreach (var n in parts)
        {
            var src = all.FirstOrDefault(t => t.name == n);
            if (src == null) { Debug.LogWarning("[2F] 팩에서 못 찾음: " + n); continue; }
            var copy = Object.Instantiate(src.gameObject, src.position, src.rotation);
            copy.transform.localScale = src.lossyScale;
            copy.name = n;
            copy.transform.SetParent(inner, true);
        }
        Object.DestroyImmediate(tmp);
        Bounds b = GetB(inner.gameObject);
        holder.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
        inner.SetParent(holder.transform, true);
        holder.transform.SetParent(furnRoot, true);
        Arrange(holder, pos, front, mirrorBack ? Face.MirrorBack : Face.None, -1f, 0f, 0f, true);
        return holder;
    }

    // 가구 윗면에 올리기
    static void OnTop(string name, GameObject prefab, GameObject surface)
    {
        if (prefab == null || surface == null) return;
        Bounds sb = GetB(surface);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(go, "Furnish 2F");
        go.name = name;
        go.transform.rotation = surface.transform.rotation;
        Bounds b = GetB(go);
        go.transform.position += new Vector3(sb.center.x, sb.max.y, sb.center.z) - new Vector3(b.center.x, b.min.y, b.center.z);
        go.transform.SetParent(surface.transform, true);
    }

    static void Arrange(GameObject go, Vector3 pos, Vector3 facing, Face face, float height, float yaw, float liftY, bool push)
    {
        var t = go.transform;
        Vector3 back = -facing;
        if (back != Vector3.zero)
        {
            Vector3 front = ModelFront(go, face);
            if (front != Vector3.zero)
            {
                float a = Vector3.SignedAngle(front, -back, Vector3.up);
                t.rotation = Quaternion.Euler(0, Mathf.Round(a / 90f) * 90f, 0) * t.rotation;
            }
            else
            {
                // 앞을 모르면 긴 쪽을 벽과 나란하게
                Bounds b0 = GetB(go);
                bool longX = b0.size.x >= b0.size.z;
                bool wallAlongX = Mathf.Abs(back.z) > 0.5f;
                if (longX != wallAlongX) t.rotation = Quaternion.Euler(0, 90, 0) * t.rotation;
            }
        }
        if (yaw != 0f) t.rotation = Quaternion.Euler(0, yaw, 0) * t.rotation;
        if (height > 0f) t.localScale *= height / Mathf.Max(0.01f, GetB(go).size.y);

        Bounds b = GetB(go);
        t.position += new Vector3(pos.x, pos.y + liftY, pos.z) - new Vector3(b.center.x, b.min.y, b.center.z);
        if (back == Vector3.zero || !push) return;

        // 등 뒤 벽까지 붙이기
        Physics.SyncTransforms();
        b = GetB(go);
        Vector3 from = new Vector3(b.center.x, baseY + 1.0f, b.center.z);
        float ext = Mathf.Abs(b.extents.x * back.x) + Mathf.Abs(b.extents.z * back.z);
        float best = 3f;
        foreach (var h in Physics.RaycastAll(from, back, 3f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(furnRoot)) continue;
            if (h.collider.GetComponentInParent<Door>() != null) continue;
            best = Mathf.Min(best, h.distance);
        }
        if (best < 3f) t.position += back * (best - ext - 0.03f);
    }

    static Vector3 ModelFront(GameObject go, Face face)
    {
        Vector3 f = Vector3.zero;
        Bounds b = GetB(go);
        if (face == Face.PackZ) f = go.transform.forward * (PackFrontIsPlusZ ? 1f : -1f);
        else if (face == Face.MirrorBack)
        {
            var m = go.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name.ToLower().Contains("mirror"));
            var s = go.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name.ToLower().Contains("sink"));
            if (m != null && s != null) f = s.bounds.center - m.bounds.center;
        }
        else if (face == Face.HighBack)
        {
            // 등받이 / 물탱크처럼 높은 부분이 뒤쪽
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
            if (n > 0) f = b.center - sum / n;
        }
        f = Vector3.ProjectOnPlane(f, Vector3.up);
        if (f.sqrMagnitude < 1e-6f) return Vector3.zero;
        return Mathf.Abs(f.x) > Mathf.Abs(f.z) ? new Vector3(Mathf.Sign(f.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(f.z));
    }



    // ------------------------------------------------------------------ 2층 손보기 (가구 위치는 그대로)
    [MenuItem("Tools/Grandma House/1. 집/Fix 2F (어둡게 + 깜빡이는 전구 + 수납장 정리)")]
    static void Fix2F()
    {
        var house = GameObject.Find("GrandmaHouse");
        var rooms = house != null ? house.transform.Find(RootName) : null;
        if (rooms == null) { Debug.LogError("[2F] 2F_Rooms 를 찾을 수 없음"); return; }
        Undo.SetCurrentGroupName("Fix 2F");
        int group = Undo.GetCurrentGroup();

        // 1) 조명 어둡게 + 3개 중 1개는 깜빡이게
        int lights = 0, flick = 0, idx = 0;
        var lightRoot = rooms.Find("2F_Lights");
        if (lightRoot != null)
            foreach (var l in lightRoot.GetComponentsInChildren<Light>(true))
            {
                Undo.RecordObject(l, "Fix 2F");
                l.intensity = LightIntensity;
                l.range = 5f;
                l.color = new Color(1f, 0.66f, 0.4f);
                lights++;
                if (idx++ % 3 == 1 && l.GetComponent<LightFlicker>() == null) { Undo.AddComponent<LightFlicker>(l.gameObject); flick++; }
            }

        // 2) 수납장: 열린 칸은 문 기능 빼고 아이템 자리만
        int cabs = 0;
        var furn = rooms.Find("2F_Furniture");
        if (furn != null)
        {
            Physics.SyncTransforms();
            foreach (Transform t in furn)
                if (t.GetComponentsInChildren<MeshFilter>(true).Any(m => m.name.ToLower().EndsWith("_open")))
                { MakeCabinetOpenable(t.gameObject); cabs++; }
        }

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[2F] 조명 {lights}개 어둡게 (깜빡이 {flick}개), 수납장 {cabs}개 정리. Ctrl+S 로 저장. " +
                  "장롱 서랍은 Tools > Grandma House > 4. 게임 > Setup Escape 를 한 번 더 누르면 열림");
    }


    // ------------------------------------------------------------------ 집 전체 수납장 / 찬장에 아이템 자리
    [MenuItem("Tools/Grandma House/2. 가구/Add Item Spots To All Cabinets (수납장, 찬장 전체에 아이템 자리)")]
    static void AddSpotsEverywhere()
    {
        Undo.SetCurrentGroupName("Add Item Spots");
        int group = Undo.GetCurrentGroup();
        Physics.SyncTransforms();
        int n = 0;
        foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!PrefabUtility.IsOutermostPrefabInstanceRoot(go)) continue;
            var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(go);
            string path = src != null ? AssetDatabase.GetAssetPath(src).ToLower() : "";
            if (!(path.Contains("tv_desk") || path.Contains("old_low-poly_cupboard"))) continue;
            if (go.GetComponentInParent<HidingSpot>() != null) continue;
            n += MakeCabinetOpenable(go);
        }
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[ItemSpot] 수납장 / 찬장 {n}개에 아이템 자리(노란 상자). 위치가 이상한 건 Hierarchy 에서 ItemSpot 을 골라 옮기면 됨. Ctrl+S");
    }

    // ------------------------------------------------------------------ 2층 창고에 책상 (1층 서재 책상 복사, 서랍까지)
    [MenuItem("Tools/Grandma House/1. 집/Place Desk In 2F Storage (2층 창고에 책상)")]
    static void PlaceStorageDesk()
    {
        var house = GameObject.Find("GrandmaHouse");
        var rooms = house != null ? house.transform.Find(RootName) : null;
        var furn = rooms != null ? rooms.Find("2F_Furniture") : null;
        if (furn == null) { Debug.LogError("[2F] 2F_Furniture 를 찾을 수 없음"); return; }
        if (!LoadAssets() || !InitGrid(house.transform)) return;
        var srcDesk = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .FirstOrDefault(t => t.name == "Desk (Model)" && !t.IsChildOf(rooms));
        if (srcDesk == null) { Debug.LogError("[2F] 1층 'Desk (Model)' 을 찾을 수 없음"); return; }
        var old = furn.Find("U_Desk");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        var desk = Object.Instantiate(srcDesk.gameObject);
        Undo.RegisterCreatedObjectUndo(desk, "Storage Desk");
        desk.name = "U_Desk";
        desk.transform.SetParent(furn, true);

        // 앞쪽 = 몸통 가운데 → 서랍들 가운데 방향. 서쪽(방 안쪽)을 보게 돌림
        Bounds b = GetB(desk);
        var drawers = desk.GetComponentsInChildren<Drawer>(true);
        Vector3 front = Vector3.zero;
        if (drawers.Length > 0)
        {
            Vector3 dcen = Vector3.zero;
            foreach (var d in drawers) dcen += GetB(d.gameObject).center;
            front = Vector3.ProjectOnPlane(dcen / drawers.Length - b.center, Vector3.up);
        }
        if (front.sqrMagnitude > 1e-4f)
        {
            front = Mathf.Abs(front.x) > Mathf.Abs(front.z) ? new Vector3(Mathf.Sign(front.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(front.z));
            float a = Vector3.SignedAngle(front, W, Vector3.up);
            desk.transform.rotation = Quaternion.Euler(0, Mathf.Round(a / 90f) * 90f, 0) * desk.transform.rotation;
        }

        // 창고 동쪽 벽 가운데 (두 칸 사이), 문에서 떨어지게
        Vector3 pos = Mid(6, 1, 7, 1, 0.6f, 0f);
        b = GetB(desk);
        desk.transform.position += pos - new Vector3(b.center.x, b.min.y, b.center.z);
        Physics.SyncTransforms();
        b = GetB(desk);
        float best = 3f;
        foreach (var h in Physics.RaycastAll(new Vector3(b.center.x, baseY + 0.5f, b.center.z), E, 3f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(desk.transform) || h.collider.transform.IsChildOf(furn)) continue;
            best = Mathf.Min(best, h.distance);
        }
        if (best < 3f) desk.transform.position += E * (best - b.extents.x - 0.03f);

        Selection.activeGameObject = desk;
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[2F] 2층 창고에 책상 배치 (서랍 {drawers.Length}개 그대로 열림). Ctrl+S");
    }

    // ------------------------------------------------------------------ 수납장 문
    [MenuItem("Tools/Grandma House/2. 가구/Add Item Spot To Selected Cabinet (선택한 수납장 안에 아이템 자리)")]
    static void MakeSelectedOpenable()
    {
        var sel = Selection.activeGameObject;
        if (sel == null) { Debug.LogError("[Cabinet] 수납장(tv_desk 등)을 먼저 선택하세요"); return; }
        Physics.SyncTransforms();
        int n = MakeCabinetOpenable(sel);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log(n > 0 ? $"[Cabinet] {sel.name}: 안에 아이템 자리 추가 (Ctrl+S)" : $"[Cabinet] {sel.name}: 열린 칸(이름에 _open)을 못 찾았거나 이미 있음");
    }

    // 이름에 "_open" 이 들어간 칸(열린 문)이 있는 수납장 안쪽 바닥에 아이템 자리(ItemSpot). 이미 있으면 위치만 다시 맞춤
    static int MakeCabinetOpenable(GameObject cabinet)
    {
        if (cabinet == null) return 0;
        var parts = cabinet.GetComponentsInChildren<MeshFilter>(true);
        var door = parts.FirstOrDefault(m => { var n = m.name.ToLower(); return n.EndsWith("_open"); });

        // 이 모델의 "_open" 부품은 이미 열려 있는 모양이라 문 기능은 빼둠
        if (door != null)
        {
            var oldDoor = door.GetComponent<Door>();
            if (oldDoor != null) Undo.DestroyObjectImmediate(oldDoor);
        }
        Transform doorT = door != null ? door.transform : null;

        // 몸통 = 문을 뺀 나머지 (위에 올린 축음기 / 꽃병 같은 다른 프리팹은 빼고)
        var ownRoot = PrefabUtility.GetNearestPrefabInstanceRoot(parts.Length > 0 ? parts[0].gameObject : cabinet);
        bool Own(Transform t) => ownRoot == null || PrefabUtility.GetNearestPrefabInstanceRoot(t.gameObject) == ownRoot;
        var bodyRs = cabinet.GetComponentsInChildren<Renderer>(true).Where(r => r.transform != doorT && Own(r.transform) && r.GetComponentInParent<ItemPickup>() == null).ToArray();
        if (bodyRs.Length == 0) return 0;
        Bounds body = bodyRs[0].bounds; foreach (var r in bodyRs) body.Encapsulate(r.bounds);
        var dr = door != null ? door.GetComponent<Renderer>() : null;
        Vector3 dc = dr != null ? dr.bounds.center : body.center;

        // 몸통의 긴 쪽(옆) 방향으로만 문 쪽에 맞추고, 깊이는 몸통 가운데 → 문 달린 칸 안쪽
        Vector3 longAxis = body.size.x >= body.size.z ? Vector3.right : Vector3.forward;
        float lateral = Vector3.Dot(dc - body.center, longAxis);
        float halfLong = Mathf.Abs(Vector3.Dot(body.extents, longAxis));
        lateral = Mathf.Clamp(lateral, -halfLong * 0.7f, halfLong * 0.7f);
        Vector3 p = body.center + longAxis * lateral;

        // 몸통 가운데 높이에서 아래로 쏴서 칸의 바닥(선반)을 찾음
        Physics.SyncTransforms();
        float y = body.min.y + 0.08f;
        float best = float.MinValue;
        foreach (var h in Physics.RaycastAll(new Vector3(p.x, body.center.y, p.z), Vector3.down, body.size.y))
        {
            if (h.collider.transform == doorT) continue;
            if (!h.collider.transform.IsChildOf(cabinet.transform) || !Own(h.collider.transform)) continue;
            best = Mathf.Max(best, h.point.y);
        }
        if (best > float.MinValue) y = best;
        else
        {
            // 안쪽에 선반이 없음 (책상 / 탁자처럼 아래가 뚫린 가구) → 위에서 쏴서 윗면에 올림
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, body.max.y + 0.3f, p.z), Vector3.down, body.size.y + 0.3f))
            {
                if (h.collider.transform == doorT) continue;
                if (!h.collider.transform.IsChildOf(cabinet.transform) || !Own(h.collider.transform)) continue;
                best = Mathf.Max(best, h.point.y);
            }
            y = best > float.MinValue ? best : body.max.y;
        }

        var spot = cabinet.GetComponentInChildren<ItemSpot>(true);
        if (spot == null)
        {
            var spotGo = new GameObject("ItemSpot (열쇠 숨기는 자리)");
            Undo.RegisterCreatedObjectUndo(spotGo, "Cabinet");
            spotGo.transform.SetParent(cabinet.transform, true);
            spot = spotGo.AddComponent<ItemSpot>();
        }
        Undo.RecordObject(spot.transform, "Cabinet");
        spot.transform.position = new Vector3(p.x, y + 0.005f, p.z);
        return 1;
    }

    // ------------------------------------------------------------------ 격자 유틸
    static char Lab(int r, int c)
    {
        if (r < 0 || r >= Layout2.Length || c < 0 || c >= Layout2[r].Length) return '.';
        char ch = Layout2[r][c];
        return ch == ' ' ? '.' : ch;
    }

    static IEnumerable<(int r, int c)> AllCells()
    {
        for (int r = 0; r < Layout2.Length; r++)
            for (int c = 0; c < Layout2[r].Length; c++)
                yield return (r, c);
    }

    static Vector3 CellCenter(int r, int c) => origin + new Vector3(c * Cell + Cell * 0.5f, 0, -r * Cell - Cell * 0.5f);

    static Vector3 RoomCenter(char room)
    {
        var cells = AllCells().Where(rc => Lab(rc.r, rc.c) == room).ToList();
        if (cells.Count == 0) return origin;
        Vector3 sum = Vector3.zero;
        foreach (var (r, c) in cells) sum += CellCenter(r, c);
        return sum / cells.Count;
    }

    static (int, int) Neighbor(int r, int c, int side) =>
        side == 0 ? (r - 1, c) : side == 1 ? (r + 1, c) : side == 2 ? (r, c - 1) : (r, c + 1);

    static void EdgeGeom(int r, int c, int side, out Vector3 lineStart, out Vector3 along, out Vector3 inward)
    {
        float x0 = origin.x + c * Cell, x1 = x0 + Cell, zTop = origin.z - r * Cell, zBot = zTop - Cell;
        switch (side)
        {
            case 0:  lineStart = new Vector3(x0, 0, zTop); along = Vector3.right;   inward = Vector3.back;    break;
            case 1:  lineStart = new Vector3(x0, 0, zBot); along = Vector3.right;   inward = Vector3.forward; break;
            case 2:  lineStart = new Vector3(x0, 0, zBot); along = Vector3.forward; inward = Vector3.right;   break;
            default: lineStart = new Vector3(x1, 0, zBot); along = Vector3.forward; inward = Vector3.left;    break;
        }
    }

    static string EdgeId(int r, int c, int side) =>
        side == 0 ? $"h{r}_{c}" : side == 1 ? $"h{r + 1}_{c}" : side == 2 ? $"v{r}_{c}" : $"v{r}_{c + 1}";

    static void MarkVertices(int r, int c, int side)
    {
        void M((int, int) k, bool h)
        {
            vertexMarks.TryGetValue(k, out var f);
            vertexMarks[k] = h ? (true, f.v) : (f.h, true);
        }
        switch (side)
        {
            case 0: M((r, c), true);     M((r, c + 1), true);     break;
            case 1: M((r + 1, c), true); M((r + 1, c + 1), true); break;
            case 2: M((r, c), false);    M((r + 1, c), false);    break;
            default: M((r, c + 1), false); M((r + 1, c + 1), false); break;
        }
    }

    static bool IsOpen(char a, char b) => OpenPairs.Any(p => (p.a == a && p.b == b) || (p.a == b && p.b == a));

    static Dictionary<string, string> ComputeDoorEdges()
    {
        var result = new Dictionary<string, string>();
        foreach (var d in Doors)
        {
            var edges = new List<(string id, float key)>();
            foreach (var (r, c) in AllCells())
            {
                if (Lab(r, c) != d.a) continue;
                for (int side = 0; side < 4; side++)
                {
                    var (nr, nc) = Neighbor(r, c, side);
                    if (Lab(nr, nc) != d.b) continue;
                    edges.Add((EdgeId(r, c, side), side * 1000 + r * 50 + c));
                }
            }
            if (edges.Count == 0) { Debug.LogWarning($"[2F] {d.a}-{d.b} 가 붙어있지 않아 문을 못 만듦"); continue; }
            edges.Sort((x, y) => x.key.CompareTo(y.key));
            for (int k = 0; k < d.count; k++)
            {
                int idx = Mathf.Clamp((k + 1) * edges.Count / (d.count + 1), 0, edges.Count - 1);
                result[edges[idx].id] = d.type;
            }
        }
        return result;
    }

    static string RoomName(char ch) => RoomNames.TryGetValue(ch, out var n) ? n : ch.ToString();

    // ------------------------------------------------------------------ 기타
    static Transform Child(Transform parent, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent);
        return t;
    }

    static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.position = center;
        go.transform.localScale = size;
        if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static Bounds GetB(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
}
