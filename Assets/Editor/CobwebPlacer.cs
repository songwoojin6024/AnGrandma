using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Grandma House > 2. 가구 > Place Cobwebs (거미줄 자동 배치)
/// 거미줄 모델(7조각)을 하나씩 떼어서, 1층 / 2층 방 천장 구석에 랜덤으로 붙임.
///  - 벽 모서리(Corner 기둥)를 찾아서 두 벽 사이에 비스듬히 걸침
///  - 크기 0.45~0.9m 랜덤, 양면으로 보이게, 빛 받는 만큼만 은은하게 보임 (어두우면 안 보임)
///  - 다시 누르면 Cobwebs 묶음만 지우고 새로 붙임 (Seed 바꾸면 다른 배치)
/// </summary>
public static class CobwebPlacer
{
    const string ModelPath = "Assets/Models/Cobweb/cobwebs.glb";
    const string MatPath = "Assets/Models/Cobweb/Cobweb_Mat.mat";
    const string GroupName = "Cobwebs";

    const float CeilChance = 0.9f;       // 천장 구석마다 붙을 확률
    const float FloorChance = 0.4f;      // 바닥 구석
    const float FurnitureChance = 0.6f;  // 키 큰 가구 위 (벽 쪽)
    const int Seed = 1234;

    [MenuItem("Tools/Grandma House/2. 가구/Place Cobwebs (거미줄 자동 배치)")]
    static void Place() => Run(false);

    // 지금 있는 거미줄(직접 옮긴 것 포함)은 그대로 두고, 1층 빈 곳에만 더 붙임
    [MenuItem("Tools/Grandma House/2. 가구/Add More Cobwebs 1F (1층에 거미줄 추가, 기존 유지)")]
    static void Add1F() => Run(true);

    static void Run(bool add1F)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) ?? FindModel();
        if (model == null) { Debug.LogError("[Cobweb] 거미줄 모델을 못 찾음: Assets/Models/Cobweb"); return; }

        Undo.SetCurrentGroupName("Place Cobwebs");
        int group = Undo.GetCurrentGroup();

        // 거미줄 묶음은 층별로: GrandmaHouse/1F_Decorations/Cobwebs, GrandmaHouse/2F_Rooms/2F_Decorations/Cobwebs
        var groups = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(t => t.name == GroupName).ToList();
        existing.Clear();
        if (add1F)
        {
            foreach (var g in groups)
                foreach (Transform w in g)
                {
                    var r = w.GetComponent<Renderer>();
                    if (r != null) existing.Add(r.bounds.center);
                }
        }
        else foreach (var g in groups) Undo.DestroyObjectImmediate(g.gameObject);
        var root = new GameObject("CobwebsTemp");
        only1F = add1F;

        var mat = MakeMaterial(model);
        var templates = MakeTemplates(model, mat);
        if (templates.Count == 0) { Debug.LogError("[Cobweb] 모델 안에 거미줄 조각이 없음"); Object.DestroyImmediate(root); return; }

        var floors = GameObject.Find("1F_Floors");
        if (floors == null) { Debug.LogError("[Cobweb] 1F_Floors 를 못 찾음"); Object.DestroyImmediate(root); return; }
        Bounds fb = GetB(floors);
        Vector3 origin = new Vector3(fb.min.x, 0, fb.max.z);   // 집 격자 기준점 (2.5m 칸)

        Physics.SyncTransforms();
        rnd = new System.Random(add1F ? System.Environment.TickCount : Seed);
        order.Clear();
        tpl = templates; parent = root.transform;
        var used = new List<Vector3>();
        int ceilN = 0, floorN = 0, furnN = 0, corners = 0;

        // 1) 천장 구석 + 2) 바닥 구석 (벽 모서리 기둥 기준)
        foreach (var c in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (c.name != "Corner") continue;
            var box = c.GetComponent<Renderer>();
            if (box == null) continue;
            Bounds bb = box.bounds;
            if (only1F && bb.min.y > 1.5f) continue;   // 1층만
            if (!FindCorner(bb, origin, out Vector3 cornerXZ, out Vector3 diag)) continue;
            corners++;
            Vector3 keyTop = new Vector3(cornerXZ.x, bb.max.y, cornerXZ.z);
            if (rnd.NextDouble() < (only1F ? 1f : CeilChance) && !used.Any(u => (u - keyTop).sqrMagnitude < 0.64f) && !NearExisting(keyTop))
            {
                used.Add(keyTop);
                CornerWeb(cornerXZ, diag, bb.max.y, false, Mathf.Lerp(0.3f, 0.6f, R()));
                ceilN++;
            }
            Vector3 keyBot = new Vector3(cornerXZ.x, bb.min.y, cornerXZ.z);
            if (rnd.NextDouble() < (only1F ? 0.6f : FloorChance) && !used.Any(u => (u - keyBot).sqrMagnitude < 0.64f) && !NearExisting(keyBot)
                && FloorCornerFree(cornerXZ, diag, bb.min.y))
            {
                used.Add(keyBot);
                CornerWeb(cornerXZ, diag, bb.min.y, true, Mathf.Lerp(0.18f, 0.35f, R()));
                floorN++;
            }
        }

        // 3) 가구 위 / 벽 사이 (장롱, 책장, 선반처럼 키 큰 가구가 벽에 붙은 곳)
        foreach (var f in FurnitureRoots())
        {
            if (rnd.NextDouble() > (only1F ? 0.85f : FurnitureChance)) continue;
            Bounds fbnd = GetB(f);
            if (only1F && fbnd.min.y > 1.5f) continue;
            if (NearExisting(new Vector3(fbnd.center.x, fbnd.max.y, fbnd.center.z), 1.0f)) continue;
            if (FurnitureWeb(f)) furnN++;
        }

        int placed = ceilN + floorN + furnN;
        foreach (var t in templates) Object.DestroyImmediate(t);
        // 층별 묶음으로 옮기고 임시 묶음 삭제
        foreach (var w in root.transform.Cast<Transform>().ToList())
        {
            var r = w.GetComponent<Renderer>();
            float y = r != null ? r.bounds.center.y : w.position.y;
            w.SetParent(FloorGroup(y > 2.7f), true);
            Undo.RegisterCreatedObjectUndo(w.gameObject, "Place Cobwebs");
        }
        Object.DestroyImmediate(root);
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[Cobweb] 거미줄 {placed}개 (천장 구석 {ceilN}, 바닥 구석 {floorN}, 가구 위 {furnN}). 마음에 안 드는 건 지우거나 옮기면 됨. Ctrl+S");
    }


    // ------------------------------------------------------------------ 배치 도우미
    static System.Random rnd;
    static readonly List<int> order = new List<int>();
    static List<GameObject> tpl;
    static Transform parent;
    static float R() => (float)rnd.NextDouble();
    static readonly List<Vector3> existing = new List<Vector3>();
    static bool only1F;
    static bool NearExisting(Vector3 p, float r = 0.9f) => existing.Any(e => (e - p).sqrMagnitude < r * r);

    static GameObject NewWeb()
    {
        if (order.Count == 0) order.AddRange(Enumerable.Range(0, tpl.Count).OrderBy(_ => rnd.Next()));
        var t = tpl[order[0]]; order.RemoveAt(0);
        var web = Object.Instantiate(t, parent);
        web.name = "Cobweb";
        web.SetActive(true);
        return web;
    }

    // 두 벽 사이에 세로로 걸침. 가로 폭을 두 벽 사이보다 살짝 크게 → 양 끝이 벽 속으로.
    // 천장이면 위가 천장에 묻히고, 바닥이면 아래가 바닥에 묻힘
    static void CornerWeb(Vector3 cornerXZ, Vector3 diag, float y, bool floor, float tDist)
    {
        var web = NewWeb();
        Vector3 across = Vector3.Cross(Vector3.up, diag).normalized;
        Orient(web, diag, across, floor ? 12f : -15f);
        Bounds wb = GetB(web);
        float width = Mathf.Abs(Vector3.Dot(wb.size, new Vector3(Mathf.Abs(across.x), 0, Mathf.Abs(across.z))));
        web.transform.localScale *= tDist * 2f * 1.12f / Mathf.Max(0.001f, width);
        wb = GetB(web);
        Vector3 target = cornerXZ + diag * tDist;
        float dy = floor ? (y - 0.02f) - wb.min.y : (y + 0.02f) - wb.max.y;
        web.transform.position += new Vector3(target.x - wb.center.x, dy, target.z - wb.center.z);
    }

    // 바닥 구석에 가구가 없을 때만
    static bool FloorCornerFree(Vector3 cornerXZ, Vector3 diag, float floorY)
    {
        Vector3 p = cornerXZ + diag * 0.4f + Vector3.up * (floorY + 0.3f);
        return !Physics.CheckSphere(p, 0.15f, ~0, QueryTriggerInteraction.Ignore);
    }

    // 가구 / 2층 가구 묶음 안의 키 큰 가구들
    static IEnumerable<GameObject> FurnitureRoots()
    {
        var groups = new[] { GameObject.Find("Furniture"), GameObject.Find("2F_Furniture") }.Where(g => g != null);
        var seen = new HashSet<GameObject>();
        foreach (var g in groups)
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                var hs = r.GetComponentInParent<HidingSpot>();
                GameObject root = hs != null ? hs.gameObject : PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject);
                if (root == null || !seen.Add(root)) continue;
                yield return root;
            }
    }

    static bool IsFurniture(Transform t)
    {
        if (t.GetComponentInParent<HidingSpot>() != null) return true;
        for (var p = t; p != null; p = p.parent)
            if (p.name == "Furniture" || p.name == "2F_Furniture" || p.name.EndsWith("Decorations")) return true;
        return false;
    }

    // 가구 윗면과 뒤쪽 벽이 만나는 모서리에 45도로 걸친 거미줄
    static bool FurnitureWeb(GameObject f)
    {
        Bounds b = GetB(f);
        if (b.size.y < 1.2f || b.size.y > 2.7f) return false;
        Vector3 from = new Vector3(b.center.x, b.max.y - 0.15f, b.center.z);
        Vector3 back = Vector3.zero; float bestD = float.MaxValue;
        foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
        {
            float ext = Mathf.Abs(Vector3.Dot(b.extents, d));
            foreach (var h in Physics.RaycastAll(from, d, ext + 0.4f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(f.transform)) continue;
                if (IsFurniture(h.collider.transform)) continue;   // 다른 가구 말고 벽만
                if (h.distance - ext < bestD) { bestD = h.distance - ext; back = d; }
            }
        }
        if (back == Vector3.zero || bestD > 0.35f) return false;

        // 벽 위치, 가구 윗면 높이
        float wallPos = Vector3.Dot(b.center, back) + Mathf.Abs(Vector3.Dot(b.extents, back)) + Mathf.Max(0f, bestD);
        Vector3 along = Vector3.Cross(Vector3.up, back).normalized;
        float len = Mathf.Abs(Vector3.Dot(b.size, new Vector3(Mathf.Abs(along.x), 0, Mathf.Abs(along.z))));
        float t = Mathf.Lerp(0.2f, 0.35f, R());

        var web = NewWeb();
        Vector3 n = (-back + Vector3.up).normalized;   // 방 쪽 + 위를 보는 면
        var mesh = web.GetComponent<MeshFilter>().sharedMesh;
        Vector3 s = mesh.bounds.size, ls = web.transform.lossyScale;
        Vector3 w = new Vector3(s.x * Mathf.Abs(ls.x), s.y * Mathf.Abs(ls.y), s.z * Mathf.Abs(ls.z));
        Vector3 local = w.x <= w.y && w.x <= w.z ? Vector3.right : w.y <= w.z ? Vector3.up : Vector3.forward;
        web.transform.rotation = Quaternion.FromToRotation(web.transform.TransformDirection(local).normalized, n) * web.transform.rotation;
        // 가구 길이 방향으로 넓게 펼쳐지는 각도 선택
        Quaternion baseRot = web.transform.rotation, best = baseRot; float bestW = -1f;
        for (int k = 0; k < 4; k++)
        {
            web.transform.rotation = Quaternion.AngleAxis(k * 90f, n) * baseRot;
            float wd = Mathf.Abs(Vector3.Dot(GetB(web).size, new Vector3(Mathf.Abs(along.x), 0, Mathf.Abs(along.z))));
            if (wd > bestW) { bestW = wd; best = web.transform.rotation; }
        }
        web.transform.rotation = best;
        float width = Mathf.Min(len * 0.8f, Mathf.Lerp(0.5f, 0.9f, R()));
        web.transform.localScale *= width / Mathf.Max(0.001f, bestW);

        // 면 가운데 = 벽에서 t/2 앞, 윗면에서 t/2 위 (모서리 양쪽에 살짝 묻히게)
        Vector3 mid = new Vector3(b.center.x, 0, b.center.z) + along * ((R() - 0.5f) * Mathf.Max(0f, len - width) * 0.8f);
        Vector3 basePt = mid - back * Vector3.Dot(mid, back) + back * wallPos;   // 벽 위의 점
        Vector3 center = basePt - back * (t * 0.45f) + Vector3.up * (b.max.y + t * 0.45f);
        center.y = b.max.y + t * 0.45f;
        Vector3 mc = web.transform.TransformPoint(mesh.bounds.center);
        web.transform.position += center - mc;
        return true;
    }


    // 1층: GrandmaHouse/1F_Decorations/Cobwebs   2층: GrandmaHouse/2F_Rooms/2F_Decorations/Cobwebs
    static Transform FloorGroup(bool second)
    {
        var house = GameObject.Find("/GrandmaHouse") ?? GameObject.Find("GrandmaHouse");
        Transform baseT = house != null ? house.transform : null;
        if (second && baseT != null && baseT.Find("2F_Rooms") != null) baseT = baseT.Find("2F_Rooms");
        Transform deco = Child(baseT, second ? "2F_Decorations" : "1F_Decorations");
        return Child(deco, GroupName);
    }

    static Transform Child(Transform parent, string name)
    {
        var t = parent != null ? parent.Find(name) : null;
        if (t != null) return t;
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Place Cobwebs");
        if (parent != null) go.transform.SetParent(parent, false);
        return go.transform;
    }

    static GameObject FindModel()
    {
        foreach (var g in AssetDatabase.FindAssets("t:GameObject", new[] { "Assets/Models/Cobweb" }))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (p.EndsWith(".glb") || p.EndsWith(".gltf") || p.EndsWith(".fbx")) return AssetDatabase.LoadAssetAtPath<GameObject>(p);
        }
        return null;
    }

    // 모서리 기둥 → 가까운 격자 꼭짓점 → 기둥이 있는 쪽이 방 안쪽.
    // 방 안쪽 0.45m 지점에서 두 벽 쪽으로 쏴서 둘 다 벽이면 진짜 구석
    const float Cell = 2.5f;
    static bool FindCorner(Bounds bb, Vector3 origin, out Vector3 corner, out Vector3 diag)
    {
        corner = diag = Vector3.zero;
        float vx = origin.x + Mathf.Round((bb.center.x - origin.x) / Cell) * Cell;
        float vz = origin.z + Mathf.Round((bb.center.z - origin.z) / Cell) * Cell;
        float sx = Mathf.Sign(bb.center.x - vx), sz = Mathf.Sign(bb.center.z - vz);
        if (Mathf.Abs(bb.center.x - vx) > 0.5f || Mathf.Abs(bb.center.z - vz) > 0.5f) return false;
        Vector3 q = new Vector3(vx + sx * 0.45f, bb.center.y + bb.extents.y * 0.6f, vz + sz * 0.45f);
        if (!Physics.Raycast(q, new Vector3(-sx, 0, 0), out RaycastHit hx, 0.7f, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (!Physics.Raycast(q, new Vector3(0, 0, -sz), out RaycastHit hz, 0.7f, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (!Physics.Raycast(q, Vector3.up, 3f, ~0, QueryTriggerInteraction.Ignore)) return false;   // 위에 천장 없으면 집 밖
        corner = new Vector3(hx.point.x, 0, hz.point.z);
        diag = new Vector3(sx, 0, sz).normalized;
        return true;
    }

    // 판 앞면(가장 얇은 축)을 방 안쪽 대각선으로 → 세로로 선 판. 90도씩 돌려보고 가로로 가장 넓은 방향 선택.
    // 위쪽이 모서리 쪽으로 살짝 기울게 (해먹처럼)
    static void Orient(GameObject web, Vector3 diag, Vector3 across, float tilt)
    {
        var mesh = web.GetComponent<MeshFilter>().sharedMesh;
        Vector3 s = mesh.bounds.size;
        Vector3 ls = web.transform.lossyScale;
        Vector3 w = new Vector3(s.x * Mathf.Abs(ls.x), s.y * Mathf.Abs(ls.y), s.z * Mathf.Abs(ls.z));
        Vector3 local = w.x <= w.y && w.x <= w.z ? Vector3.right : w.y <= w.z ? Vector3.up : Vector3.forward;
        Vector3 n = web.transform.TransformDirection(local).normalized;
        web.transform.rotation = Quaternion.FromToRotation(n, diag) * web.transform.rotation;

        Quaternion baseRot = web.transform.rotation, best = baseRot;
        float bestW = -1f;
        for (int k = 0; k < 4; k++)
        {
            web.transform.rotation = Quaternion.AngleAxis(k * 90f, diag) * baseRot;
            Bounds b = GetB(web);
            float wd = Mathf.Abs(Vector3.Dot(b.size, new Vector3(Mathf.Abs(across.x), 0, Mathf.Abs(across.z))));
            if (wd > bestW) { bestW = wd; best = web.transform.rotation; }
        }
        web.transform.rotation = Quaternion.AngleAxis(tilt, across) * best;
    }

    // 조각마다 따로 떼어낸 템플릿 (원래 크기 / 회전 유지)
    static List<GameObject> MakeTemplates(GameObject model, Material mat)
    {
        var list = new List<GameObject>();
        var tmp = (GameObject)PrefabUtility.InstantiatePrefab(model);
        foreach (var mr in tmp.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var go = new GameObject("CobwebTemplate");
            go.transform.SetPositionAndRotation(mr.transform.position, mr.transform.rotation);
            go.transform.localScale = mr.transform.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            list.Add(go);
        }
        Object.DestroyImmediate(tmp);
        return list;
    }

    // 양면 + 검은 배경은 안 보이게(더하기 섞기) + 빛 받는 만큼만 보이게
    static Material MakeMaterial(GameObject model)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        var shader = Shader.Find("Universal Render Pipeline/Particles/Lit") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, MatPath);
        }
        else mat.shader = shader;

        var tex = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(model)).OfType<Texture2D>().FirstOrDefault()
               ?? AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Models/Cobweb" })
                    .Select(g => AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault();
        if (tex != null) { mat.SetTexture("_BaseMap", tex); mat.mainTexture = tex; }
        mat.SetColor("_BaseColor", new Color(0.85f, 0.85f, 0.82f, 1f));
        mat.SetFloat("_Surface", 1f);      // Transparent
        mat.SetFloat("_Blend", 2f);        // Additive
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", 0f);         // 양면
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = 3000;
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    static Bounds GetB(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
