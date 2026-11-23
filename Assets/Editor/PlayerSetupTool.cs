using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Hierarchy 에서 캐릭터(예: Boy)를 선택하고
/// Tools > Grandma House > Setup Player (선택한 캐릭터) 실행.
///  - Assets/Animations/PlayerAnimator.controller 생성 (Idle/천천히/걷기/뛰기 블렌드 트리 + 점프)
///  - CharacterController + FirstPersonController 추가
///  - Main Camera 를 머리 높이(CameraRoot)로 옮김
/// </summary>
public static class PlayerSetupTool
{
    const string AnimDir = "Assets/Hodaart/StylizedCharacterCollection1/Animations/";
    const string ControllerPath = "Assets/Animations/PlayerAnimator.controller";

    [MenuItem("Tools/Grandma House/3. 캐릭터/Setup Player (선택한 캐릭터)")]
    static void Setup()
    {
        var go = Selection.activeGameObject;
        if (go == null || go.GetComponentInChildren<Animator>() == null)
        {
            Debug.LogError("[Player] Hierarchy 에서 캐릭터(Animator 가 있는 오브젝트)를 먼저 선택하세요.");
            return;
        }

        var controller = CreateController();
        if (controller == null) return;

        Undo.RegisterFullObjectHierarchyUndo(go, "Setup Player");

        // 애니메이터
        var anim = go.GetComponentInChildren<Animator>();
        anim.runtimeAnimatorController = controller;
        anim.applyRootMotion = false;

        // 바닥 위로
        var p = go.transform.position;
        go.transform.position = new Vector3(p.x, 0.02f, p.z);
        go.transform.rotation = Quaternion.Euler(0, go.transform.eulerAngles.y, 0);

        // 키 측정
        var rs = go.GetComponentsInChildren<Renderer>();
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        float height = Mathf.Clamp(b.max.y - go.transform.position.y, 1.0f, 2.2f);

        // CharacterController
        var cc = go.GetComponent<CharacterController>();
        if (cc == null) cc = Undo.AddComponent<CharacterController>(go);
        cc.height = height;
        cc.radius = 0.25f;
        cc.center = new Vector3(0, height * 0.5f, 0);
        cc.stepOffset = 0.3f;
        cc.slopeLimit = 50f;

        // 카메라 위치
        var camRoot = go.transform.Find("CameraRoot");
        if (camRoot == null)
        {
            camRoot = new GameObject("CameraRoot").transform;
            Undo.RegisterCreatedObjectUndo(camRoot.gameObject, "CameraRoot");
            camRoot.SetParent(go.transform, false);
        }
        camRoot.localPosition = new Vector3(0, height * 0.9f, 0.12f);
        camRoot.localRotation = Quaternion.identity;

        var cam = Camera.main;
        if (cam != null)
        {
            Undo.SetTransformParent(cam.transform, camRoot, "Move Camera");
            cam.transform.localPosition = Vector3.zero;
            cam.transform.localRotation = Quaternion.identity;
            cam.nearClipPlane = 0.05f;
        }
        else Debug.LogWarning("[Player] Main Camera 를 못 찾음 (태그 MainCamera 확인)");

        // 컨트롤러 스크립트
        var fpc = go.GetComponent<FirstPersonController>();
        if (fpc == null) fpc = Undo.AddComponent<FirstPersonController>(go);
        fpc.cameraRoot = camRoot;

        go.tag = "Player";
        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log($"[Player] 설정 완료: {go.name} (키 {height:F2}m). Play 후 Game 창을 클릭하면 조작 시작.");
    }

    static AnimatorController CreateController()
    {
        AnimationClip C(string n)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(AnimDir + n + ".anim");
            if (clip == null) Debug.LogError("[Player] 애니메이션 없음: " + AnimDir + n);
            return clip;
        }
        var idle = C("Idle_A"); var slow = C("Walk_Sad");
        // Mixamo Slow Walk 가 있으면 그걸 천천히 걷기로 사용
        var mixamoSlow = AssetDatabase.LoadAllAssetsAtPath("Assets/Animations/Slow Walk.fbx")
                                      .OfType<AnimationClip>().FirstOrDefault(a => !a.name.StartsWith("__preview__"));
        if (mixamoSlow != null) slow = mixamoSlow; var walk = C("Walk_A"); var run = C("Run_A"); var jump = C("Jump");
        if (new[] { idle, slow, walk, run, jump }.Any(c => c == null)) return null;

        foreach (var c in new[] { idle, walk, run }) SetLoop(c, true);
        if (slow != mixamoSlow) SetLoop(slow, true);

        if (!AssetDatabase.IsValidFolder("Assets/Animations")) AssetDatabase.CreateFolder("Assets", "Animations");
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null) AssetDatabase.DeleteAsset(ControllerPath);

        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Jump", AnimatorControllerParameterType.Trigger);

        var sm = ctrl.layers[0].stateMachine;

        // 이동 블렌드 트리 (Speed 값 = 실제 m/s)
        var loco = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        tree.blendType = BlendTreeType.Simple1D;
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        tree.AddChild(idle, 0f);
        tree.AddChild(slow, 0.8f);
        tree.AddChild(walk, 1.6f);
        tree.AddChild(run, 4.0f);
        sm.defaultState = loco;

        // 점프
        var jumpState = sm.AddState("Jump");
        jumpState.motion = jump;

        var toJump = loco.AddTransition(jumpState);
        toJump.AddCondition(AnimatorConditionMode.If, 0, "Jump");
        toJump.hasExitTime = false;
        toJump.duration = 0.1f;
        toJump.offset = 0.3f;   // 클립 앞부분(웅크리는 준비 동작 0~0.65초)을 건너뛰고 도약 순간부터 재생

        var toLoco = jumpState.AddTransition(loco);
        toLoco.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
        toLoco.hasExitTime = true;
        toLoco.exitTime = 0.65f;  // 착지 순간쯤
        toLoco.duration = 0.15f;

        AssetDatabase.SaveAssets();
        return ctrl;
    }

    static void SetLoop(AnimationClip clip, bool loop)
    {
        var s = AnimationUtility.GetAnimationClipSettings(clip);
        if (s.loopTime == loop) return;
        s.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, s);
        EditorUtility.SetDirty(clip);
    }
}
