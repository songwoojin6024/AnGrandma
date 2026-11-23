using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Mixamo 에서 받은 Assets/Animations/Slow Walk.fbx 를
///  1) Humanoid + 반복(Loop) + 제자리(루트 고정) 로 임포트 설정하고
///  2) PlayerAnimator 의 천천히 걷기(Walk_Sad) 자리에 바꿔 끼움.
/// 스크립트가 컴파일되면 자동으로 한 번 실행되고, 메뉴로도 다시 실행 가능:
///   Tools > Grandma House > Swap Slow Walk (Mixamo)
/// </summary>
[InitializeOnLoad]
public static class SlowWalkSwapper
{
    const string FbxPath = "Assets/Animations/Slow Walk.fbx";
    const string ControllerPath = "Assets/Animations/PlayerAnimator.controller";
    const float SlowThreshold = 0.8f;

    static SlowWalkSwapper()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            Run(false);
        };
    }

    [MenuItem("Tools/Grandma House/3. 캐릭터/Swap Slow Walk (Mixamo)")]
    static void RunFromMenu() => Run(true);

    static void Run(bool verbose)
    {
        var importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (importer == null || ctrl == null)
        {
            if (verbose) Debug.LogWarning("[SlowWalk] " + FbxPath + " 또는 " + ControllerPath + " 를 찾을 수 없음");
            return;
        }

        // ---- 1. 임포트 설정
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
            if (!c.loopTime || !c.lockRootRotation || !c.lockRootHeightY || !c.lockRootPositionXZ) changed = true;
            c.loopTime = true;
            c.loopPose = true;
            // 제자리 걷기: 루트 회전/높이/위치를 포즈에 굽기 (이동은 스크립트가 함)
            c.lockRootRotation = true;  c.keepOriginalOrientation = true;
            c.lockRootHeightY = true;   c.keepOriginalPositionY = true;
            c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
        }
        if (changed)
        {
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        // ---- 2. 클립 찾기
        var clip = AssetDatabase.LoadAllAssetsAtPath(FbxPath)
                                .OfType<AnimationClip>()
                                .FirstOrDefault(a => !a.name.StartsWith("__preview__"));
        if (clip == null)
        {
            Debug.LogWarning("[SlowWalk] FBX 안에서 애니메이션 클립을 찾지 못함 (Rig 가 Humanoid 로 임포트됐는지 확인)");
            return;
        }

        // ---- 3. 블렌드 트리의 천천히 걷기 자리에 교체
        var loco = ctrl.layers[0].stateMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == "Locomotion");
        var tree = loco != null ? loco.motion as BlendTree : null;
        if (tree == null) { Debug.LogWarning("[SlowWalk] PlayerAnimator 에 Locomotion 블렌드 트리가 없음"); return; }

        var children = tree.children;
        int idx = System.Array.FindIndex(children, ch => Mathf.Approximately(ch.threshold, SlowThreshold));
        if (idx < 0) { Debug.LogWarning("[SlowWalk] Threshold 0.8 칸을 찾지 못함"); return; }
        if (children[idx].motion == clip)
        {
            if (verbose) Debug.Log("[SlowWalk] 이미 Slow Walk 로 바뀌어 있음");
            return;
        }

        children[idx].motion = clip;
        children[idx].timeScale = 1f;
        tree.children = children;
        EditorUtility.SetDirty(tree);
        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Debug.Log("[SlowWalk] 천천히 걷기(C 키)를 Mixamo Slow Walk 로 교체 완료");
    }
}
