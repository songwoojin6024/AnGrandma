using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Tools > Grandma House > Generate
/// 아래 Layout(텍스트 평면도)을 읽어서 ZNS3D 벽/바닥/천장 프리팹으로 1층 집 + 2층 바닥 + 계단을 자동 생성.
/// 결과는 Assets/Scenes/GrandmaHouse.unity 에 저장됨 (다시 실행하면 덮어씀).
///
/// 평면도 수정법: Layout 글자만 바꾸고 다시 Generate.
///   한 글자 = 2.5m x 2.5m 칸,  '.' = 바깥
/// </summary>
public static class GrandmaHouseGenerator
{
    // ------------------------------------------------------------------ 설정
    const string PrefabDir = "Assets/Scenes/ZNS3D/Prefabs/";
    const string MatDir    = "Assets/Scenes/ZNS3D/Vintage Living Room Game Pack/Materials/";
    const string ScenePath = "Assets/Scenes/GrandmaHouse.unity";
    const float  Cell = 2.5f;

    // 벽 안쪽(벽지) 면이 프리팹 로컬 +Z 방향이라고 가정. 방 안에서 벽 바깥면이 보이면 false 로 바꾸고 다시 실행.
    const bool InteriorIsLocalPlusZ = true;

    static readonly string[] Layout =
    {
        // 0123456789A
          "BBWWSSRRKKK",  // 0
          "BBWWSSRRKKK",  // 1
          "HHHHHHHHKKK",  // 2
          "THLLLLLHHHH",  // 3
          "THLLLLLHHHH",  // 4
          "THLLLLLHMMN",  // 5
          "UULLLLLHMMN",  // 6
          "UU.....HMM.",  // 7
    };

    static readonly Dictionary<char, string> RoomNames = new Dictionary<char, string>
    {
        { 'B', "Bedroom_Grandma" }, { 'R', "Bedroom_2" },   { 'M', "Bedroom_3" },
        { 'W', "Bathroom_1" },      { 'N', "Bathroom_2" },  { 'S', "Study" },
        { 'K', "Kitchen" },         { 'L', "LivingRoom" },  { 'H', "Hallway" },
        { 'T', "Stairs" },          { 'U', "Storage" },
    };

    // 방과 방 사이 문: (방A, 방B, 문 종류, 개수)
    static readonly (char a, char b, string type, int count)[] Doors =
    {
        ('B','H',"small",1), ('W','H',"small",1), ('S','H',"small",1), ('R','H',"small",1),
        ('K','H',"small",1), ('U','H',"small",1), ('M','H',"small",1), ('N','H',"small",1),
        ('L','H',"big",2),
    };

    // 벽 없이 뚫린 곳
    static readonly (char a, char b)[] OpenPairs = { ('T','H') };

    // 바깥 벽에 창문을 넣을 방
    static readonly HashSet<char> WindowRooms = new HashSet<char> { 'B','R','S','K','M','L','U' };

    // 현관문: (row, col, side)  side 0=위 1=아래 2=왼쪽 3=오른쪽
    static readonly (int r, int c, int side) FrontDoor = (7, 7, 1);

    const char StairRoom = 'T';

    // 방 조명 밝기 (어두우면 올리기)
    const float HouseLightIntensity = 5f;
    const float HouseLightRange = 7f;

    // ------------------------------------------------------------------ 내부 상태
    static GameObject pWall, pSmallDoor, pBigDoor, pWin1, pWin2, pFloor, pCeiling;
    static float wallH, wallT, ceilThk;
    static Material matWalls, matFloors, matWood, matPlaceholder, matGround;
    static readonly Dictionary<(int, int), (bool h, bool v)> vertexMarks = new Dictionary<(int, int), (bool h, bool v)>();

    [MenuItem("Tools/Grandma House/1. 집/Generate")]
    static void Generate()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (!LoadAssets()) return;

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        vertexMarks.Clear();
        Measure();

        var root      = new GameObject("GrandmaHouse").transform;
        var tWalls    = Child(root, "1F_Walls");
        var tFloors   = Child(root, "1F_Floors");
        var tCeil     = Child(root, "1F_Ceilings");
        var tFloor2   = Child(root, "2F_Floor");
        var tStairs   = Child(root, "Stairs");
        var tLights   = Child(root, "Lights");
        var tProps    = Child(root, "Props");
        var tHolders  = Child(root, "Placeholders (교체할 가구)");

        var doorEdges = ComputeDoorEdges();

        int rows = Layout.Length, cols = Layout.Max(s => s.Length);
        float floor2Top = 0f;

        for (int r = 0; r < rows; r++)
        for (int c = 0; c < cols; c++)
        {
            char a = Lab(r, c);
            if (a == '.') continue;
            Vector3 center = CellCenter(r, c);

            // 바닥 / 천장 / 2층 바닥
            PlaceTile(pFloor, center, 0f, true, tFloors);
            if (a != StairRoom)
            {
                PlaceTile(pCeiling, center, wallH, false, tCeil);
                var f2 = PlaceTile(pFloor, center, wallH + ceilThk, false, tFloor2);
                floor2Top = Mathf.Max(floor2Top, GetBounds(f2).max.y);
            }

            // 벽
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
                    if (FrontDoor.r == r && FrontDoor.c == c && FrontDoor.side == side)
                        PlaceDoorWall(pBigDoor, lineStart, along, inward, tWalls, false);
                    else if (WindowRooms.Contains(a) && (r + c) % 2 == 0)
                        PlaceWall(((r + c) / 2) % 2 == 0 ? pWin1 : pWin2, lineStart, along, Cell, inward, tWalls, false);
                    else
                        PlaceWall(pWall, lineStart, along, Cell, inward, tWalls, false);
                }
                else if (doorEdges.TryGetValue(id, out string type))
                {
                    bool secondSide = a > b; // 문짝은 한쪽에만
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
        BuildStairs(tStairs, floor2Top);
        AddLights(tLights);
        AddProps(tProps);
        AddPlaceholders(tHolders);
        AddColliders(root);
        AddGroundAndCamera();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorApplication.ExecuteMenuItem("Tools/Horror Atmosphere/Apply");
        // 집이 넓어서 공포 분위기 기본값(0.45)은 너무 어두움 -> 집 전용 밝기
        foreach (var l in tLights.GetComponentsInChildren<Light>())
        {
            l.intensity = HouseLightIntensity;
            l.range = HouseLightRange;
        }
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[GrandmaHouse] 생성 완료: {ScenePath}  (벽 높이 {wallH:F2}m, 두께 {wallT:F2}m, 2층 바닥 {floor2Top:F2}m)");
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
            Debug.LogError("[GrandmaHouse] 프리팹을 찾을 수 없음: " + PrefabDir);
            return false;
        }
        matWalls  = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "Mat_Walls.mat");
        matFloors = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "Mat_Floors.mat");
        matWood   = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "Mat_Windows_Doors.mat");
        matPlaceholder = GetOrCreateMat("Assets/Settings/Placeholder.mat", new Color(0.55f, 0.55f, 0.58f));
        matGround      = GetOrCreateMat("Assets/Settings/Ground.mat", new Color(0.08f, 0.09f, 0.07f));
        return true;
    }

    static Material GetOrCreateMat(string path, Color c)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static void Measure()
    {
        var w = (GameObject)PrefabUtility.InstantiatePrefab(pWall);
        w.transform.rotation = Quaternion.LookRotation(InteriorIsLocalPlusZ ? Vector3.forward : Vector3.back);
        var b = GetBounds(w);
        wallH = b.size.y; wallT = b.size.z;
        Object.DestroyImmediate(w);

        var cgo = (GameObject)PrefabUtility.InstantiatePrefab(pCeiling);
        ceilThk = Mathf.Max(GetBounds(cgo).size.y, 0.01f);
        Object.DestroyImmediate(cgo);
    }

    // ------------------------------------------------------------------ 배치
    static GameObject PlaceWall(GameObject prefab, Vector3 lineStart, Vector3 along, float segLen,
                                Vector3 inward, Transform parent, bool hideDoorLeaf, float scaleOverride = -1f)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.rotation = Quaternion.LookRotation(InteriorIsLocalPlusZ ? inward : -inward, Vector3.up);
        float sign = Vector3.Dot(go.transform.rotation * Vector3.right, along) >= 0 ? 1f : -1f;

        go.transform.position = Vector3.zero;
        go.transform.localScale = new Vector3(sign, 1, 1);
        float natural = Dot(GetBounds(go).size, Abs(along));
        float s = scaleOverride > 0 ? scaleOverride : segLen / natural;
        go.transform.localScale = new Vector3(sign * s, 1, 1);

        var b = GetBounds(go);
        Vector3 target = lineStart + along * (segLen * 0.5f);
        Vector3 delta = along * (Vector3.Dot(target, along) - Vector3.Dot(b.center, along));
        float curOuter = Vector3.Dot(b.center, inward) - Dot(b.extents, Abs(inward));
        delta += inward * (Vector3.Dot(lineStart, inward) - curOuter);
        delta.y += 0f - b.min.y;
        go.transform.position += delta;

        if (hideDoorLeaf)
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLower();
                if (t != go.transform && n.Contains("door") && !n.Contains("frame")) t.gameObject.SetActive(false);
            }
        return go;
    }

    // 문 벽은 비율이 너무 다르면 원래 크기로 가운데 두고 양옆을 일반 벽으로 채움
    static void PlaceDoorWall(GameObject prefab, Vector3 lineStart, Vector3 along, Vector3 inward, Transform parent, bool hideLeaf)
    {
        var probe = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        probe.transform.rotation = Quaternion.LookRotation(InteriorIsLocalPlusZ ? inward : -inward);
        float natural = Dot(GetBounds(probe).size, Abs(along));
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
        var b = GetBounds(go);
        go.transform.localScale = new Vector3(Cell / b.size.x, 1, Cell / b.size.z);
        b = GetBounds(go);
        Vector3 d = new Vector3(center.x - b.center.x, (alignTop ? y - b.max.y : y - b.min.y), center.z - b.center.z);
        go.transform.position += d;
        return go;
    }

    static void PlaceCornerBlocks(Transform parent)
    {
        float bt = wallT * 0.98f;
        foreach (var kv in vertexMarks)
        {
            if (!(kv.Value.h && kv.Value.v)) continue;
            int i = kv.Key.Item1, j = kv.Key.Item2;
            Vector3 v = new Vector3(j * Cell, 0, -i * Cell);
            foreach (var (rr, cc) in new[] { (i - 1, j - 1), (i - 1, j), (i, j - 1), (i, j) })
            {
                if (Lab(rr, cc) == '.') continue;
                float sx = cc == j ? 1 : -1;
                float sz = rr == i ? -1 : 1;
                Box("Corner", parent, v + new Vector3(sx * bt * 0.5f, wallH * 0.5f, sz * bt * 0.5f),
                               new Vector3(bt, wallH, bt), matWalls);
            }
        }
    }

    static void BuildStairs(Transform parent, float topY)
    {
        var tCells = AllCells().Where(rc => Lab(rc.r, rc.c) == StairRoom).ToList();
        if (tCells.Count == 0 || topY <= 0) return;
        int col = tCells[0].c;
        int topRow = tCells.Min(rc => rc.r), botRow = tCells.Max(rc => rc.r);
        float zTop = -topRow * Cell, zBot = -(botRow + 1) * Cell;
        float x0 = col * Cell, x1 = x0 + Cell;

        int n = Mathf.CeilToInt(topY / 0.18f);
        float rise = topY / n, run = 0.28f;
        float width = Cell - wallT - 0.2f;
        float xc = x0 + wallT + 0.1f + width * 0.5f;

        for (int i = 0; i < n; i++)
        {
            float h = (i + 1) * rise;
            float zA = zTop - (n - i) * run, zB = zA + run;
            Box($"Step_{i:00}", parent, new Vector3(xc, h * 0.5f, (zA + zB) * 0.5f), new Vector3(width, h, run), matFloors);
        }

        // 2층 구멍 난간 (계단 도착쪽은 열어둠)
        float railH = 1.0f, railT = 0.06f;
        float y = topY + railH * 0.5f;
        Box("Rail_Side", parent, new Vector3(x1 - railT * 0.5f, y, (zTop + zBot) * 0.5f), new Vector3(railT, railH, zTop - zBot), matWood);
        Box("Rail_End",  parent, new Vector3((x0 + x1) * 0.5f, y, zBot + railT * 0.5f), new Vector3(Cell, railH, railT), matWood);
        Box("Rail_Wall", parent, new Vector3(x0 + railT * 0.5f, y, (zTop + zBot) * 0.5f), new Vector3(railT, railH, zTop - zBot), matWood);
    }

    static void AddLights(Transform parent)
    {
        foreach (var grp in AllCells().Where(rc => Lab(rc.r, rc.c) != '.').GroupBy(rc => Lab(rc.r, rc.c)))
        {
            var cells = grp.ToList();
            var picks = cells.Where((_, idx) => idx % 4 == 0).ToList();
            foreach (var (r, c) in picks)
            {
                var go = new GameObject($"Light_{RoomName(grp.Key)}");
                go.transform.SetParent(parent);
                go.transform.position = CellCenter(r, c) + Vector3.up * (wallH - 0.5f);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 6f; l.intensity = 0.45f; l.color = new Color(1f, 0.72f, 0.45f);
                l.shadows = LightShadows.None;
            }
        }
    }

    static void AddProps(Transform parent)
    {
        GameObject P(string n) => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + n + ".prefab");
        void Put(string prefab, char room, float y, bool alignTop, float yaw = 0)
        {
            var p = P(prefab); if (p == null) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(p, parent);
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var b = GetBounds(go);
            Vector3 c = RoomCenter(room);
            go.transform.position += new Vector3(c.x - b.center.x, alignTop ? y - b.max.y : y - b.min.y, c.z - b.center.z);
        }
        Put("carpet_1", 'L', 0.005f, false);
        Put("tea_table 1", 'L', 0.01f, false);
        Put("antique_light", 'L', wallH, true);
        Put("carpet_2", 'B', 0.005f, false);
        Put("antique_light", 'B', wallH, true);
        Put("carpet_3", 'S', 0.005f, false);
        Put("antique_light", 'K', wallH, true);
    }

    static void AddPlaceholders(Transform parent)
    {
        void Hold(char room, string name, Vector3 size, Vector2 offset)
        {
            if (!AllCells().Any(rc => Lab(rc.r, rc.c) == room)) return;
            var c = RoomCenter(room);
            Box($"{RoomName(room)}_{name}", parent, new Vector3(c.x + offset.x, size.y * 0.5f, c.z + offset.y), size, matPlaceholder);
        }
        foreach (char bed in new[] { 'B', 'R', 'M' })
        {
            Hold(bed, "Bed",      new Vector3(1.6f, 0.6f, 2.0f), new Vector2(0, 0));
            Hold(bed, "Wardrobe", new Vector3(1.2f, 2.1f, 0.6f), new Vector2(1.4f, 0.9f));
        }
        foreach (char bath in new[] { 'W', 'N' })
        {
            Hold(bath, "Bathtub", new Vector3(0.8f, 0.6f, 1.7f), new Vector2(-0.6f, 0));
            Hold(bath, "Toilet",  new Vector3(0.4f, 0.8f, 0.6f), new Vector2(0.6f, 0.6f));
            Hold(bath, "Sink",    new Vector3(0.6f, 0.9f, 0.5f), new Vector2(0.6f, -0.6f));
        }
        Hold('K', "Counter",     new Vector3(3.0f, 0.9f, 0.6f), new Vector2(0, 2.6f));
        Hold('K', "DiningTable", new Vector3(2.0f, 0.75f, 1.0f), new Vector2(0, -0.5f));
        Hold('K', "Fridge",      new Vector3(0.8f, 1.9f, 0.7f), new Vector2(2.8f, 2.6f));
        Hold('U', "Shelf",       new Vector3(2.0f, 1.8f, 0.5f), new Vector2(0, -1.5f));
        Hold('S', "Desk",        new Vector3(1.4f, 0.75f, 0.7f), new Vector2(0, 1.0f));
    }

    static void AddColliders(Transform root)
    {
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            if (mf.GetComponent<Collider>() == null && mf.sharedMesh != null)
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
    }

    static void AddGroundAndCamera()
    {
        int rows = Layout.Length, cols = Layout.Max(s => s.Length);
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.position = new Vector3(cols * Cell * 0.5f, -0.02f, -rows * Cell * 0.5f);
        ground.transform.localScale = Vector3.one * 8f;
        ground.GetComponent<Renderer>().sharedMaterial = matGround;

        // 바깥을 비추는 달빛 (그림자 켜야 벽을 뚫고 집 안으로 안 들어옴)
        var sunGo = new GameObject("Directional Light (Moon)");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 0.3f;
        sun.color = new Color(0.56f, 0.66f, 0.85f);
        sun.shadows = LightShadows.Soft;
        sunGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        camGo.AddComponent<AudioListener>();
        cam.nearClipPlane = 0.05f;
        camGo.transform.position = CellCenter(2, 4) + Vector3.up * 1.6f;
        camGo.transform.LookAt(RoomCenter('L') + Vector3.up * 1.0f);
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
    }

    // ------------------------------------------------------------------ 격자 유틸
    static char Lab(int r, int c)
    {
        if (r < 0 || r >= Layout.Length || c < 0 || c >= Layout[r].Length) return '.';
        char ch = Layout[r][c];
        return ch == ' ' ? '.' : ch;
    }

    static IEnumerable<(int r, int c)> AllCells()
    {
        for (int r = 0; r < Layout.Length; r++)
            for (int c = 0; c < Layout[r].Length; c++)
                yield return (r, c);
    }

    static Vector3 CellCenter(int r, int c) => new Vector3(c * Cell + Cell * 0.5f, 0, -r * Cell - Cell * 0.5f);

    static Vector3 RoomCenter(char room)
    {
        var cells = AllCells().Where(rc => Lab(rc.r, rc.c) == room).ToList();
        if (cells.Count == 0) return Vector3.zero;
        Vector3 sum = Vector3.zero;
        foreach (var (r, c) in cells) sum += CellCenter(r, c);
        return sum / cells.Count;
    }

    static (int, int) Neighbor(int r, int c, int side) =>
        side == 0 ? (r - 1, c) : side == 1 ? (r + 1, c) : side == 2 ? (r, c - 1) : (r, c + 1);

    static void EdgeGeom(int r, int c, int side, out Vector3 lineStart, out Vector3 along, out Vector3 inward)
    {
        float x0 = c * Cell, x1 = x0 + Cell, zTop = -r * Cell, zBot = zTop - Cell;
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
            if (edges.Count == 0) { Debug.LogWarning($"[GrandmaHouse] {d.a}-{d.b} 가 붙어있지 않아 문을 못 만듦"); continue; }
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

    // ------------------------------------------------------------------ 기타 유틸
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

    static Bounds GetBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    static float Dot(Vector3 a, Vector3 b) => Vector3.Dot(a, b);
}
