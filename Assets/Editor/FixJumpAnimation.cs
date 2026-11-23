using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// 점프를 여러 번 하면 점프 동작에 갇혀서 걷기/점프 모션이 안 나오던 문제 수정.
/// Jump → 걷기(Locomotion) 전환을 "정해진 시간에만" 이 아니라 "착지하면 언제든" 으로 바꿈.
/// </summary>
public static class FixJumpAnimation
{
    [MenuItem("Tools/Grandma House/3. 캐릭터/Fix Jump Animation (점프 멈춤 수정)")]
    static void Fix()
    {
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/Animations/PlayerAnimator.controller");
        if (ctrl == null) { Debug.LogError("[Jump] PlayerAnimator.controller 없음"); return; }
        var sm = ctrl.layers[0].stateMachine;
        var jump = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == "Jump");
        if (jump == null) { Debug.LogError("[Jump] Jump 상태 없음"); return; }
        foreach (var t in jump.transitions)
        {
            Undo.RecordObject(t, "Fix Jump");
            t.hasExitTime = false;      // 착지하면 바로 걷기로
            t.duration = 0.15f;
            t.conditions = new[] { new AnimatorCondition { mode = AnimatorConditionMode.If, parameter = "Grounded", threshold = 0 } };
        }
        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Debug.Log("[Jump] 점프 → 걷기 전환 수정 완료 (착지하면 바로 돌아옴)");
    }
}
