using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Mixamo 에서 받은 웅크리기 / 쓰러지기 동작을 PlayerAnimator 에 연결.
///   Standing To Crouched  → 앉기          Crouching Idle   → 웅크리고 가만히
///   Crouched Walking      → 웅크리고 걷기  Crouched To Standing → 일어나기
///   Sword And Shield Death → 잡혔을 때 쓰러지기
/// 파라미터 Crouch(bool), Die(trigger) 추가.
/// 컴파일되면 아직 안 되어 있을 때 자동으로 한 번 실행. 다시 만들려면:
///   Tools > Grandma House > 3. 캐릭터 > Setup Crouch + Death Animations
/// </summary>
[InitializeOnLoad]
public static class CrouchDeathAnimSetup
{
    const string Dir = "Assets/Animations/";
    const string ControllerPath = Dir + "PlayerAnimator.controller";
    const string DownFbx = Dir + "Standing To Crouched.fbx";
    const string IdleFbx = Dir + "Crouching Idle.fbx";
    const string WalkFbx = Dir + "Crouched Walking.fbx";
    const string UpFbx = Dir + "Crouched To Standing.fbx";
    const string DieFbx = Dir + "Sword And Shield Death.fbx";
    const float CrouchWalkThreshold = 0.6f;   // FirstPersonController.crouchSpeed 와 같게

    static readonly string[] StateNames = { "CrouchDown", "Crouch", "CrouchUp", "Die" };

    static CrouchDeathAnimSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ctrl == null) return;
            bool done = ctrl.layers[0].stateMachine.states.Any(s => s.state.name == "Die");
            if (!done) Run(false);
        };
    }

    [MenuItem("Tools/Grandma House/3. 캐릭터/Setup Crouch + Death Animations")]
    static void RunFromMenu() => Run(true);

    static void Run(bool verbose)
    {
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (ctrl == null) { if (verbose) Debug.LogError("[Crouch] PlayerAnimator.controller 없음"); return; }

        // ---- 1. 임포트 설정 (Humanoid, 제자리)
        var down = Import(DownFbx, false);
        var idle = Import(IdleFbx, true);
        var walk = Import(WalkFbx, true);
        var up = Import(UpFbx, false);
        var die = Import(DieFbx, false);
        if (down == null || idle == null || walk == null || up == null || die == null)
        {
            if (verbose) Debug.LogWarning("[Crouch] Assets/Animations 에 5개 FBX 가 모두 있어야 함 (Standing To Crouched / Crouching Idle / Crouched Walking / Crouched To Standing / Sword And Shield Death)");
            return;
        }

        // ---- 2. 파라미터
        AddParam(ctrl, "Crouch", AnimatorControllerParameterType.Bool);
        AddParam(ctrl, "Die", AnimatorControllerParameterType.Trigger);

        var sm = ctrl.layers[0].stateMachine;
        var loco = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == "Locomotion");
        if (loco == null) { Debug.LogError("[Crouch] Locomotion 상태가 없음"); return; }

        // 예전에 만든 것 지우고 새로
        foreach (var t in sm.anyStateTransitions.Where(t => t.destinationState != null && StateNames.Contains(t.destinationState.name)).ToArray())
            sm.RemoveAnyStateTransition(t);
        foreach (var t in loco.transitions.Where(t => t.destinationState != null && StateNames.Contains(t.destinationState.name)).ToArray())
            loco.RemoveTransition(t);
        foreach (var st in sm.states.Select(s => s.state).Where(s => StateNames.Contains(s.name)).ToArray())
            sm.RemoveState(st);

        // ---- 3. 상태
        var crouchDown = sm.AddState("CrouchDown", loco.motion == null ? Vector3.zero : new Vector3(300, 200, 0));
        crouchDown.motion = down;

        var tree = new BlendTree
        {
            name = "Crouch",
            blendType = BlendTreeType.Simple1D,
            blendParameter = "Speed",
            useAutomaticThresholds = false,
            hideFlags = HideFlags.HideInHierarchy
        };
        AssetDatabase.AddObjectToAsset(tree, ctrl);
        tree.AddChild(idle, 0f);
        tree.AddChild(walk, CrouchWalkThreshold);
        var crouch = sm.AddState("Crouch", new Vector3(550, 200, 0));
        crouch.motion = tree;

        var crouchUp = sm.AddState("CrouchUp", new Vector3(300, 320, 0));
        crouchUp.motion = up;

        var dieState = sm.AddState("Die", new Vector3(550, 0, 0));
        dieState.motion = die;

        // ---- 4. 전환
        // 서 있기 → 앉기 → 웅크림 → 일어나기 → 서 있기
        Trans(loco, crouchDown, false, 0f, 0.12f, ("Crouch", true));
        Trans(crouchDown, crouch, true, 0.9f, 0.15f);
        Trans(crouchDown, crouchUp, false, 0f, 0.15f, ("Crouch", false));   // 앉다가 바로 떼면
        Trans(crouch, crouchUp, false, 0f, 0.12f, ("Crouch", false));
        Trans(crouchUp, loco, true, 0.85f, 0.15f);
        Trans(crouchUp, crouchDown, false, 0f, 0.15f, ("Crouch", true));     // 일어나다 다시 누르면

        // 어디서든 Die → 쓰러지기 (다시 안 돌아옴)
        var any = sm.AddAnyStateTransition(dieState);
        any.hasExitTime = false;
        any.duration = 0.1f;
        any.canTransitionToSelf = false;
        any.AddCondition(AnimatorConditionMode.If, 0f, "Die");

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Debug.Log("[Crouch] 웅크리기(Ctrl) + 쓰러지기 애니메이션 연결 완료");
    }

    static AnimationClip Import(string path, bool loop)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null) return null;
        bool changed = false;
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            changed = true;
        }
        var clips = importer.clipAnimations;
        if (clips == null || clips.Length == 0) clips = importer.defaultClipAnimations;
        foreach (var c in clips)
        {
            if (c.loopTime != loop || !c.lockRootRotation || !c.lockRootHeightY || !c.lockRootPositionXZ) changed = true;
            c.loopTime = loop;
            c.loopPose = loop;
            // 제자리: 루트 이동은 포즈에 굽기 (높이는 원래 동작대로 → 앉거나 쓰러지면 몸이 내려감)
            c.lockRootRotation = true;   c.keepOriginalOrientation = true;
            c.lockRootHeightY = true;    c.keepOriginalPositionY = true;
            c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
        }
        if (changed)
        {
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                            .FirstOrDefault(a => !a.name.StartsWith("__preview__"));
    }

    static void AddParam(AnimatorController ctrl, string name, AnimatorControllerParameterType type)
    {
        if (ctrl.parameters.Any(p => p.name == name)) return;
        ctrl.AddParameter(name, type);
    }

    static void Trans(AnimatorState from, AnimatorState to, bool exitTime, float exitAt, float duration,
                      params (string param, bool value)[] conds)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = exitTime;
        t.exitTime = exitAt;
        t.duration = duration;
        foreach (var (param, value) in conds)
            t.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, param);
    }
}
