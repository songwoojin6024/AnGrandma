using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Tools > Grandma House > Setup Grandma AI
///  1) Mixamo 동작 임포트 설정 (Humanoid, 제자리, 앉기만 반복)
///  2) GrandmaAnimator 생성 (Sitting / SitToStand / Locomotion(서기-걷기-느린달리기-달리기) / Roar / Attack)
///  3) 흔들의자에 SeatPoint + RockingChair, 할머니에 NavMeshAgent + GrandmaAI, 씬에 NavMeshBaker
/// </summary>
public static class GrandmaAISetupTool
{
    const string Dir = "Assets/Animations/";
    const string PackDir = "Assets/Hodaart/StylizedCharacterCollection1/Animations/";
    const string CtrlPath = "Assets/Animations/GrandmaAnimator.controller";
    const string AngryTex = "Assets/Hodaart/StylizedCharacterCollection1/Textures/Old Woman/Old Woman Base Color Angry.png";

    [MenuItem("Tools/Grandma House/3. 캐릭터/Setup Grandma AI")]
    static void Setup()
    {
        var grandma = GameObject.Find("Grandma");
        var chair = GameObject.Find("RockingChair");
        if (grandma == null || chair == null) { Debug.LogError("[GrandmaAI] 씬에 Grandma 와 RockingChair 가 있어야 함"); return; }

        var sit = ImportClip("Sitting", true);
        var stand = ImportClip("Sit To Stand", false);
        var roar = ImportClip("Mutant Roaring", false);
        var attack = ImportClip("Standing Melee Attack Downward", false);
        AnimationClip P(string n) => AssetDatabase.LoadAssetAtPath<AnimationClip>(PackDir + n + ".anim");
        var idle = P("Idle_A"); var walk = P("Walk_Sad"); var slowRun = P("Run_B"); var run = P("Run_A");
        if (new[] { sit, stand, roar, attack, idle, walk, slowRun, run }.Any(c => c == null))
        { Debug.LogError("[GrandmaAI] 애니메이션을 찾지 못함. Console 위쪽 경고 확인"); return; }

        // ---- Animator
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(CtrlPath) != null) AssetDatabase.DeleteAsset(CtrlPath);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(CtrlPath);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        var sm = ctrl.layers[0].stateMachine;
        var sSit = sm.AddState("Sitting"); sSit.motion = sit;
        sm.AddState("SitToStand").motion = stand;
        var loco = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        tree.blendType = BlendTreeType.Simple1D; tree.blendParameter = "Speed"; tree.useAutomaticThresholds = false;
        tree.AddChild(idle, 0f); tree.AddChild(walk, 0.9f); tree.AddChild(slowRun, 2.5f); tree.AddChild(run, 4f);
        sm.AddState("Roar").motion = roar;
        sm.AddState("Attack").motion = attack;
        sm.defaultState = sSit;
        AssetDatabase.SaveAssets();

        Undo.RegisterFullObjectHierarchyUndo(grandma, "Setup Grandma AI");
        var anim = grandma.GetComponentInChildren<Animator>();
        anim.runtimeAnimatorController = ctrl;
        anim.applyRootMotion = false;

        // ---- 의자 앉는 위치 (등받이 반대쪽이 앞)
        var seat = chair.transform.Find("SeatPoint");
        if (seat == null) { seat = new GameObject("SeatPoint").transform; seat.SetParent(chair.transform, true); Undo.RegisterCreatedObjectUndo(seat.gameObject, "Seat"); }
        Bounds cb = Bounds(chair);
        Vector3 back = BackrestDir(chair, cb);
        Vector3 front = -back;
        seat.position = new Vector3(cb.center.x, cb.min.y, cb.center.z) + front * 0.05f;
        seat.rotation = Quaternion.LookRotation(front, Vector3.up);
        seat.localScale = Vector3.one;

        var rock = chair.GetComponent<RockingChair>(); if (rock == null) rock = Undo.AddComponent<RockingChair>(chair);
        rock.seatPoint = seat;

        // ---- 할머니 AI
        var agent = grandma.GetComponent<NavMeshAgent>(); if (agent == null) agent = Undo.AddComponent<NavMeshAgent>(grandma);
        agent.enabled = false;   // NavMesh 는 게임 시작 때 만들어지므로 처음엔 꺼둠
        agent.radius = 0.25f; agent.height = 1.5f; agent.angularSpeed = 360f; agent.acceleration = 12f; agent.stoppingDistance = 0.2f;
        var ai = grandma.GetComponent<GrandmaAI>(); if (ai == null) ai = Undo.AddComponent<GrandmaAI>(grandma);
        ai.seatPoint = seat;
        ai.angryTexture = AssetDatabase.LoadAssetAtPath<Texture>(AngryTex);
        var hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        var cane = hand != null ? hand.Find("Cane") : null;
        ai.weaponCane = cane != null ? cane.gameObject : null;
        ai.standDuration = stand.length; ai.roarDuration = roar.length; ai.attackDuration = attack.length;

        grandma.transform.SetPositionAndRotation(seat.position, seat.rotation);

        // ---- NavMesh
        var baker = Object.FindFirstObjectByType<NavMeshBaker>();
        if (baker == null) { var go = new GameObject("NavMeshBaker"); Undo.RegisterCreatedObjectUndo(go, "Baker"); baker = go.AddComponent<NavMeshBaker>(); }
        baker.houseRoot = GameObject.Find("GrandmaHouse")?.transform;
        BakeInto(baker);

        // 플레이어는 현관 안쪽에서 시작 (할머니 시야 밖)
        var boy = Object.FindFirstObjectByType<FirstPersonController>();
        if (boy != null)
        {
            Undo.RecordObject(boy.transform, "Move Player");
            boy.transform.SetPositionAndRotation(new Vector3(18.75f, 0.05f, -17.9f), Quaternion.Euler(0, 0, 0));
        }

        EditorSceneManager.MarkSceneDirty(grandma.scene);
        Selection.activeGameObject = seat.gameObject;
        Debug.Log("[GrandmaAI] 완료. 할머니가 의자를 반대로 보고 앉으면 SeatPoint 를 Y축으로 180도 돌리세요. Ctrl+S 저장.");
    }

    // 이름에 Wardrobe(장롱) / Bed(침대) 가 들어간 물체에 숨는 곳 기능을 붙임. 나중에 진짜 가구로 바꿔도 다시 누르면 됨
    [MenuItem("Tools/Grandma House/4. 게임/Setup Hiding Spots (장롱, 침대)")]
    static void SetupHidingSpots()
    {
        int n = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            string name = t.name.ToLower();
            string last = name.Contains("_") ? name.Substring(name.LastIndexOf('_') + 1) : name;
            bool wardrobe = name.Contains("wardrobe") || name.Contains("closet") || name.Contains("cabinet_tall");
            bool bed = !wardrobe && (last.StartsWith("bed") && !last.StartsWith("bedroom"));
            if (!wardrobe && !bed) continue;
            // 부모가 이미 숨는 곳이면 건너뜀 (가구 안쪽 부품)
            if (t.parent != null && t.parent.GetComponentInParent<HidingSpot>() != null) continue;
            if (t.GetComponentInChildren<Renderer>() == null) continue;

            var spot = t.GetComponent<HidingSpot>();
            if (spot == null) spot = Undo.AddComponent<HidingSpot>(t.gameObject);
            spot.kind = wardrobe ? HidingSpot.Kind.Wardrobe : HidingSpot.Kind.UnderBed;
            spot.doors = t.GetComponentsInChildren<Door>(true);
            if (t.GetComponentInChildren<Collider>() == null) Debug.LogWarning($"[Hiding] {t.name} 에 Collider 가 없어서 E 로 숨을 수 없음 (Mesh Collider 추가 필요)", t);
            n++;
        }
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log($"[Hiding] 숨는 곳 {n}개 설정 완료. Ctrl+S 로 저장하세요.");
    }

    // Kneeling Down 동작을 할머니 애니메이터에 추가 (침대 밑 확인할 때 무릎 꿇기 / 거꾸로 재생해서 일어나기)
    [MenuItem("Tools/Grandma House/3. 캐릭터/Add Kneel Animation (침대 확인)")]
    static void AddKneel()
    {
        var clip = ImportClip("Kneeling Down", false);
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(CtrlPath);
        if (clip == null || ctrl == null) { Debug.LogError("[GrandmaAI] Kneeling Down.fbx 또는 GrandmaAnimator 없음"); return; }
        var sm = ctrl.layers[0].stateMachine;
        foreach (var st in sm.states.ToArray())
            if (st.state.name == "Kneel" || st.state.name == "KneelUp") sm.RemoveState(st.state);
        sm.AddState("Kneel").motion = clip;
        var up = sm.AddState("KneelUp");
        up.motion = clip;
        up.speed = -1f;   // 거꾸로 = 일어나기
        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();

        var ai = Object.FindFirstObjectByType<GrandmaAI>();
        if (ai != null)
        {
            Undo.RecordObject(ai, "Kneel Duration");
            ai.kneelDuration = clip.length;
            EditorSceneManager.MarkSceneDirty(ai.gameObject.scene);
        }
        Debug.Log($"[GrandmaAI] 무릎 꿇기 동작 추가 완료 ({clip.length:F2}초). Ctrl+S 로 저장하세요.");
    }

    [MenuItem("Tools/Grandma House/1. 집/Bake NavMesh")]
    static void BakeMenu()
    {
        var baker = Object.FindFirstObjectByType<NavMeshBaker>();
        if (baker == null) { Debug.LogError("[NavMesh] 씬에 NavMeshBaker 가 없음 (Setup Grandma AI 먼저)"); return; }
        BakeInto(baker);
        EditorSceneManager.MarkSceneDirty(baker.gameObject.scene);
    }

    // 에디터에서 미리 구워서 에셋으로 저장 (빌드한 게임에서도 동작하도록)
    static void BakeInto(NavMeshBaker baker)
    {
        const string path = "Assets/Settings/GrandmaNavMesh.asset";
        var data = baker.Build(out Bounds hb);
        if (data == null) return;
        if (AssetDatabase.LoadAssetAtPath<NavMeshData>(path) != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(data, path);
        Undo.RecordObject(baker, "Bake NavMesh");
        baker.bakedData = data;
        baker.bakedBounds = hb;
        AssetDatabase.SaveAssets();
        Debug.Log("[NavMesh] 구워서 저장 완료: " + path + "  (벽/문/가구를 옮기면 Tools > Grandma House > Bake NavMesh 다시 실행)");
    }

    static AnimationClip ImportClip(string name, bool loop)
    {
        string path = Dir + name + ".fbx";
        var imp = AssetImporter.GetAtPath(path) as ModelImporter;
        if (imp == null) { Debug.LogWarning("[GrandmaAI] 없음: " + path); return null; }
        if (imp.animationType != ModelImporterAnimationType.Human)
        {
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.SaveAndReimport();
        }
        var clips = imp.clipAnimations; if (clips == null || clips.Length == 0) clips = imp.defaultClipAnimations;
        foreach (var c in clips)
        {
            c.loopTime = loop; c.loopPose = loop;
            c.lockRootRotation = true; c.keepOriginalOrientation = true;
            c.lockRootHeightY = true; c.keepOriginalPositionY = true;
            c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
        }
        imp.clipAnimations = clips;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(a => !a.name.StartsWith("__preview__"));
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }

    // 높은 곳(등받이)에 있는 정점들이 의자 가운데에서 어느 쪽에 몰려 있는지
    static Vector3 BackrestDir(GameObject chair, Bounds b)
    {
        Vector3 sum = Vector3.zero; int n = 0;
        foreach (var mf in chair.GetComponentsInChildren<MeshFilter>())
        {
            var m = mf.sharedMesh; if (m == null) continue;
            var v = m.vertices;
            for (int i = 0; i < v.Length; i += 3)
            {
                var w = mf.transform.TransformPoint(v[i]);
                if (w.y > b.min.y + b.size.y * 0.75f) { sum += w; n++; }
            }
        }
        if (n == 0) return Vector3.back;
        Vector3 d = sum / n - b.center; d.y = 0;
        return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.back;
    }
}
