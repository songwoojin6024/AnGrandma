using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Grandma House > Setup Grandma
///  - Old Woman 프리팹(빨간 옷, Material 2)을 거실에 배치 (이름: Grandma)
///  - walking_stick_snake 지팡이를 오른손 뼈에 붙임 (길이 0.9m 로 자동 맞춤, 손잡이가 위)
/// 다시 실행하면 기존 Grandma 를 지우고 새로 만듦.
/// 지팡이 위치/각도는 Grandma > ... > RightHand > Cane 오브젝트를 직접 돌려서 미세 조정하면 됨.
/// </summary>
public static class GrandmaSetupTool
{
    const string PrefabPath = "Assets/Hodaart/StylizedCharacterCollection1/Prefabs/Old Woman.prefab";
    const string MaterialPath = "Assets/Hodaart/StylizedCharacterCollection1/Materials/Old Woman/Old Woman Material 2.mat";
    const string CanePath = "Assets/Models/cane/walking_stick_snake.glb";
    const float CaneLength = 0.9f;
    static readonly Vector3 SpawnPos = new Vector3(13.5f, 0.02f, -11.5f);   // 거실

    // 뱀머리를 위로 돌림 (Setup Grandma 가 지팡이를 붙인 뒤 자동 호출)
    static void PointHeadUp()
    {
        var g = GameObject.Find("Grandma");
        var anim = g != null ? g.GetComponentInChildren<Animator>() : null;
        var hand = anim != null ? anim.GetBoneTransform(HumanBodyBones.RightHand) : null;
        var holder = hand != null ? hand.Find("Cane") : null;
        if (holder == null) { Debug.LogError("[Grandma] Grandma > RightHand > Cane 을 찾을 수 없음"); return; }

        // 서 있는 동작(Idle) 자세로 잠깐 바꿔서 그 자세 기준으로 계산하고, 끝나면 원래대로 되돌림
        var all = g.GetComponentsInChildren<Transform>(true);
        var saved = all.Select(t => (t, t.localPosition, t.localRotation, t.localScale)).ToArray();
        var clips = anim.runtimeAnimatorController != null ? anim.runtimeAnimatorController.animationClips : new AnimationClip[0];
        var idle = clips.FirstOrDefault(c => c.name.ToLower().Contains("idle")) ?? clips.FirstOrDefault();
        if (idle != null) idle.SampleAnimation(anim.gameObject, idle.length * 0.5f);

        Undo.RecordObject(holder, "Point Cane Head Up");
        Vector3 axis = holder.up;                              // 막대 방향(손잡이 쪽)
        Vector3 head = HeadCentroid(holder.gameObject) - holder.position;
        Vector3 headDir = Vector3.ProjectOnPlane(head, axis);
        Vector3 upDir = Vector3.ProjectOnPlane(Vector3.up, axis);
        if (headDir.sqrMagnitude > 1e-6f && upDir.sqrMagnitude > 1e-6f)
        {
            float ang = Vector3.SignedAngle(headDir, upDir, axis);
            holder.RotateAround(holder.position, axis, ang);
        }

        foreach (var (t, lp, lr, ls) in saved)
        {
            if (t == holder) continue;
            t.localPosition = lp; t.localRotation = lr; t.localScale = ls;
        }
        EditorSceneManager.MarkSceneDirty(g.scene);
        Debug.Log("[Grandma] 뱀머리를 위쪽으로 돌림. Ctrl+S 로 저장하세요.");
    }

    // 손잡이 쪽(holder 원점 근처) 정점들의 평균 위치
    static Vector3 HeadCentroid(GameObject go)
    {
        Vector3 sum = Vector3.zero; int n = 0;
        var origin = go.transform.position;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            var m = mf.sharedMesh; if (m == null) continue;
            var v = m.vertices;
            for (int i = 0; i < v.Length; i += 3)
            {
                var w = mf.transform.TransformPoint(v[i]);
                if ((w - origin).magnitude < 0.16f) { sum += w; n++; }
            }
        }
        return n > 0 ? sum / n : origin;
    }

    [MenuItem("Tools/Grandma House/3. 캐릭터/Setup Grandma")]
    static void Setup()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        var caneAsset = AssetDatabase.LoadAssetAtPath<GameObject>(CanePath);
        if (prefab == null) { Debug.LogError("[Grandma] 프리팹 없음: " + PrefabPath); return; }
        if (caneAsset == null) Debug.LogWarning("[Grandma] 지팡이 없음: " + CanePath);

        var old = GameObject.Find("Grandma");
        if (old != null) Undo.DestroyObjectImmediate(old);

        // ---- 할머니
        var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(g, "Setup Grandma");
        g.name = "Grandma";
        g.transform.SetPositionAndRotation(SpawnPos, Quaternion.Euler(0, 180, 0));

        if (mat != null)
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                    if (ms[i] != null && ms[i].name.StartsWith("Old Woman Material")) ms[i] = mat;
                r.sharedMaterials = ms;
            }

        var anim = g.GetComponentInChildren<Animator>();
        if (anim != null) anim.applyRootMotion = false;

        // ---- 지팡이
        if (caneAsset != null && anim != null)
        {
            var hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand == null) Debug.LogWarning("[Grandma] 오른손 뼈를 찾지 못함 (Avatar 가 Humanoid 인지 확인)");
            else { AttachCane(caneAsset, hand, anim); PointHeadUp(); }
        }

        Selection.activeGameObject = g;
        EditorSceneManager.MarkSceneDirty(g.scene);
        Debug.Log("[Grandma] 할머니 배치 + 지팡이 장착 완료. Ctrl+S 로 저장하세요.");
    }

    static void AttachCane(GameObject caneAsset, Transform hand, Animator anim)
    {
        // 빈 부모(Cane) 아래에 모델을 두고, 모델을 돌려서 '손잡이가 위, 길이 방향이 Y' 가 되게 맞춤
        var holder = new GameObject("Cane").transform;
        var model = (GameObject)PrefabUtility.InstantiatePrefab(caneAsset);
        if (model == null) model = Object.Instantiate(caneAsset);
        model.name = "walking_stick_snake";
        model.transform.SetParent(holder, false);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one;

        // 1) 가장 긴 축을 Y 로
        Bounds b = WorldBounds(model);
        Vector3 s = b.size;
        if (s.x >= s.y && s.x >= s.z) model.transform.Rotate(0, 0, 90, Space.World);
        else if (s.z >= s.x && s.z >= s.y) model.transform.Rotate(90, 0, 0, Space.World);

        // 2) 길이 0.9m 로
        b = WorldBounds(model);
        model.transform.localScale *= CaneLength / Mathf.Max(0.0001f, b.size.y);

        // 3) 손잡이(옆으로 더 넓게 퍼진 쪽)가 위로 가게
        b = WorldBounds(model);
        if (SpreadAt(model, b, false) > SpreadAt(model, b, true))
            model.transform.Rotate(180, 0, 0, Space.World);

        // 4) 손잡이 끝(위쪽)이 holder 원점에 오도록
        b = WorldBounds(model);
        model.transform.position += holder.position - new Vector3(b.center.x, b.max.y, b.center.z);

        // 5) 칼 잡듯이: 손잡이를 주먹 안에, 막대는 새끼손가락 쪽 -> 검지 쪽 방향으로 쭉 뻗게
        Transform index = anim.GetBoneTransform(HumanBodyBones.RightIndexProximal);
        Transform little = anim.GetBoneTransform(HumanBodyBones.RightLittleProximal);
        Transform middle = anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);

        Vector3 fingerDir = middle != null ? (middle.position - hand.position).normalized : hand.up;
        Vector3 bladeDir = (index != null && little != null)
            ? (index.position - little.position).normalized
            : Vector3.Cross(fingerDir, hand.forward).normalized;
        // 주먹 쥔 위치: 손목과 손가락 뿌리 사이, 손바닥 쪽으로 살짝
        Vector3 grip = middle != null ? Vector3.Lerp(hand.position, middle.position, 0.7f) : hand.position;

        // holder 의 -Y(막대 방향) = bladeDir, holder 원점(손잡이 끝)은 주먹 뒤쪽으로 조금 나오게
        Vector3 fwd = Vector3.ProjectOnPlane(fingerDir, bladeDir).normalized;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.ProjectOnPlane(Vector3.forward, bladeDir).normalized;
        holder.SetPositionAndRotation(grip - bladeDir * 0.07f, Quaternion.LookRotation(fwd, -bladeDir));
        holder.SetParent(hand, true);
        Undo.RegisterCreatedObjectUndo(holder.gameObject, "Attach Cane");

        // 손에 붙은 지팡이는 충돌체 없이 (나중에 던지기 기능에서 따로 추가)
        foreach (var c in holder.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
    }

    // 할머니가 든 지팡이 <-> 바닥에 놓이는 아이템 지팡이 모델을 서로 바꿈 (길이는 그대로 0.9m)
    const string OtherCanePath = "Assets/Models/cane/walking_stick.glb";

    [MenuItem("Tools/Grandma House/3. 캐릭터/Swap Canes (지팡이 서로 바꾸기)")]
    static void SwapCanes()
    {
        var g = GameObject.Find("Grandma");
        var anim = g != null ? g.GetComponentInChildren<Animator>() : null;
        var hand = anim != null ? anim.GetBoneTransform(HumanBodyBones.RightHand) : null;
        var holder = hand != null ? hand.Find("Cane") : null;
        if (holder == null) { Debug.LogError("[Grandma] Grandma > RightHand > Cane 을 찾을 수 없음"); return; }
        var setup = Object.FindFirstObjectByType<GameSetup>();
        if (setup == null) { Debug.LogError("[Grandma] GameSetup 을 찾을 수 없음"); return; }

        var snake = AssetDatabase.LoadAssetAtPath<GameObject>(CanePath);
        var stick = AssetDatabase.LoadAssetAtPath<GameObject>(OtherCanePath);
        if (snake == null || stick == null) { Debug.LogError("[Grandma] 지팡이 모델 파일을 못 찾음"); return; }

        // 지금 할머니가 든 모델이 뭔지 확인 → 반대쪽으로
        GameObject held = null;
        foreach (Transform c in holder)
        {
            var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(c.gameObject);
            if (src == snake || src == stick) { held = src; break; }
            if (c.name.Contains("snake")) { held = snake; break; }
            if (c.name.Contains("walking_stick")) { held = stick; break; }
        }
        if (held == null) held = snake;
        GameObject toHand = held == snake ? stick : snake;

        Undo.SetCurrentGroupName("Swap Canes");
        int group = Undo.GetCurrentGroup();

        // 1) 손에 든 모델 교체 (Cane 부모의 위치/각도는 그대로 = 직접 맞춘 쥐는 자세 유지)
        for (int i = holder.childCount - 1; i >= 0; i--) Undo.DestroyObjectImmediate(holder.GetChild(i).gameObject);

        var parent = holder.parent;
        Vector3 lp = holder.localPosition; Quaternion lr = holder.localRotation; Vector3 ls = holder.localScale;
        Undo.RecordObject(holder, "Swap Canes");
        holder.SetParent(null, true);
        holder.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        var model = (GameObject)PrefabUtility.InstantiatePrefab(toHand);
        model.name = toHand.name;
        model.transform.SetParent(holder, false);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one;
        Bounds b = WorldBounds(model);
        Vector3 s = b.size;
        if (s.x >= s.y && s.x >= s.z) model.transform.Rotate(0, 0, 90, Space.World);
        else if (s.z >= s.x && s.z >= s.y) model.transform.Rotate(90, 0, 0, Space.World);
        b = WorldBounds(model);
        model.transform.localScale *= CaneLength / Mathf.Max(0.0001f, b.size.y);   // 같은 길이 0.9m
        b = WorldBounds(model);
        if (SpreadAt(model, b, false) > SpreadAt(model, b, true)) model.transform.Rotate(180, 0, 0, Space.World);   // 손잡이 위
        b = WorldBounds(model);
        model.transform.position += holder.position - new Vector3(b.center.x, b.max.y, b.center.z);
        foreach (var c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

        holder.SetParent(parent, false);
        holder.localPosition = lp; holder.localRotation = lr; holder.localScale = ls;
        Undo.RegisterCreatedObjectUndo(model, "Swap Canes");

        // 2) 바닥에 놓이는 아이템 지팡이는 할머니가 들고 있던 모델로 (길이는 GameSetup 의 Cane Length 그대로)
        Undo.RecordObject(setup, "Swap Canes");
        setup.caneModel = held;
        EditorUtility.SetDirty(setup);

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(g.scene);
        Debug.Log($"[Grandma] 지팡이 교체 완료: 할머니 손 = {toHand.name}, 아이템 지팡이 = {held.name}. 쥐는 각도가 어색하면 RightHand > Cane 을 돌려서 맞추고 Ctrl+S.");
    }

    static Bounds WorldBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // 위/아래 15% 구간에 있는 정점들이 XZ 로 얼마나 퍼져 있는지
    static float SpreadAt(GameObject go, Bounds b, bool top)
    {
        float lo = top ? b.max.y - b.size.y * 0.15f : b.min.y;
        float hi = top ? b.max.y : b.min.y + b.size.y * 0.15f;
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            var m = mf.sharedMesh; if (m == null) continue;
            var verts = m.vertices;
            for (int i = 0; i < verts.Length; i += 4)
            {
                var w = mf.transform.TransformPoint(verts[i]);
                if (w.y < lo || w.y > hi) continue;
                minX = Mathf.Min(minX, w.x); maxX = Mathf.Max(maxX, w.x);
                minZ = Mathf.Min(minZ, w.z); maxZ = Mathf.Max(maxZ, w.z);
            }
        }
        if (minX > maxX) return 0f;
        return (maxX - minX) + (maxZ - minZ);
    }
}
