using UnityEngine;

/// <summary>
/// 현관 바깥쪽. 진짜 지팡이를 가진 채로 문 밖으로 몇 걸음 나가면 탈출 성공 → 흔들의자 엔딩(EscapeEnding).
/// (현관 문 두 짝은 Door 의 locked 로 잠겨 있고, 각각 현관 열쇠 1개로 열림)
/// </summary>
public class EscapeZone : MonoBehaviour
{
    [Tooltip("현관 문 기준 바깥 방향 (월드)")]
    public Vector3 outward = Vector3.back;
    public float width = 3f;
    public float depth = 1.2f;
    [Tooltip("문에서 이만큼(m) 밖으로 나가면 엔딩 시작 (0 = 예전 YOU ESCAPED 가 뜨던 위치). 그 뒤 1~2걸음 동안 화면이 검게 바뀜")]
    public float endingStartDistance = 0f;

    bool done;
    float msgCooldown;

    void Update()
    {
        if (done || GrandmaAI.GameOver) return;   // 이미 잡혔으면 탈출 판정 안 함
        msgCooldown -= Time.deltaTime;
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
        {
            Vector3 d = p.transform.position - transform.position;
            float along = Vector3.Dot(d, outward.normalized);
            float side = Vector3.Dot(d, Vector3.Cross(Vector3.up, outward.normalized));
            if (along < 0f || along > depth + 3f || Mathf.Abs(side) > width) continue;

            var inv = Inventory.EnsureExists();
            if (inv.Has("cane_real"))
            {
                if (along >= endingStartDistance) { done = true; EscapeEnding.Play(p); return; }
                continue;   // 몇 걸음 더 나가야 함
            }
            if (msgCooldown <= 0f)
            {
                Inventory.Toast(inv.Has("cane_fake") ? "This cane is fake... I need Grandma's REAL cane!" : "I can't leave without Grandma's cane!");
                msgCooldown = 3f;
            }
        }
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(0, 1, 0, 0.4f);
        Gizmos.DrawWireCube(transform.position + outward.normalized * (depth * 0.5f), new Vector3(width, 2f, width));
    }
}
