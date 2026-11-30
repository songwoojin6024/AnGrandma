using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 할머니 몸을 단단하게: 플레이어가 할머니를 그냥 통과하지 못하고 밀려남 (솔로 / 멀티 공통).
/// 콜라이더를 붙이지 않고 거리로 밀어내서 할머니 시야 / 달걀 / 덫 / 문 판정 등에는 영향이 없음.
/// GrandmaAI.Awake 가 붙임.
/// </summary>
public class GrandmaBody : MonoBehaviour
{
    [Tooltip("할머니 몸 반지름 (m)")]
    public float radius = 0.35f;
    [Tooltip("이 높이 차이 안에서만 밀어냄 (다른 층이면 무시)")]
    public float heightRange = 1.6f;

    FirstPersonController[] players = new FirstPersonController[0];
    float refresh;

    void Start()
    {
        var agent = GetComponent<NavMeshAgent>();
        if (agent != null) radius = Mathf.Clamp(agent.radius, 0.25f, 0.45f);
    }

    void LateUpdate()
    {
        refresh -= Time.deltaTime;
        if (refresh <= 0f)
        {
            refresh = 1f;
            players = FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None);
        }
        Vector3 g = transform.position;
        foreach (var p in players)
        {
            if (p == null || !p.enabled || p.IsDead || HidingSpot.IsHidden(p)) continue;
            var cc = p.GetComponent<CharacterController>();
            if (cc == null || !cc.enabled) continue;
            Vector3 pp = p.transform.position;
            if (Mathf.Abs(pp.y - g.y) > heightRange) continue;
            Vector3 d = pp - g; d.y = 0f;
            float min = radius + cc.radius;
            float dist = d.magnitude;
            if (dist >= min) continue;
            Vector3 dir = dist > 0.001f ? d / dist : -transform.forward;
            cc.Move(dir * (min - dist));   // 벽은 그대로 막힘
        }
    }
}
