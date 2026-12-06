using UnityEngine;

/// <summary>
/// 진짜 지팡이 (cane_real) 를 가지고 있는 동안의 규칙. Inventory 가 자동으로 붙임.
///  - 처음 안전시간(30초) 동안은 아무 일 없음 (단축 칸에 시계방향 타이머가 참)
///  - 그 뒤 10초마다 할머니가 "내 주변 범위" 안을 찾으러 걸어옴: 반경 10m → 6m → 3m (이후 3m 유지)
///    범위 중심은 내 위치에서 어긋나게 잡아서 정확한 위치는 모름
///  - 지팡이를 내려놓으면 타이머 처음부터, 할머니는 놓은 자리로 (뛰지 않고) 걸어옴
///  - 처음 주울 때만 할머니가 깨어나서 옴 (ItemPickup.alertsGrandma). 내려놨다 다시 주우면 안 옴
///  가짜 지팡이에는 적용 안 됨.
/// </summary>
public class CaneTracker : MonoBehaviour
{
    public const string CaneId = "cane_real";

    [Tooltip("주운 뒤 들키지 않는 시간 (초)")]
    public float safeTime = 30f;
    [Tooltip("범위를 알려 주는 간격 (초)")]
    public float pingInterval = 10f;
    [Tooltip("알려 주는 범위 반경 (m): 처음, 두 번째, 이후 계속")]
    public float[] radii = { 10f, 6f, 3f };
    [Tooltip("범위 중심을 내 위치에서 얼마나 어긋나게 할지 (반경 대비)")]
    [Range(0f, 0.9f)] public float centerJitter = 0.6f;
    [Tooltip("지팡이를 놓은 곳을 찾는 반경 (m)")]
    public float dropSearchRadius = 3f;
    public string revealMessage = "...내 지팡이, 어디 있니?";
    public const string RevealMessageEn = "...Where is my cane, dear?";

    static readonly Color SafeColor = new Color(1f, 0.85f, 0.45f, 0.5f);
    static readonly Color RevealColor = new Color(1f, 0.22f, 0.15f, 0.6f);

    bool held;
    float t;
    int lastPing;
    FirstPersonController player;

    void Update()
    {
        var inv = Inventory.Instance;
        if (inv == null) return;
        if (!inv.Has(CaneId))
        {
            if (held) { held = false; inv.SetSlotTimer(CaneId, -1f, SafeColor); }
            return;
        }
        if (!held) { held = true; t = 0f; lastPing = -1; }
        if (GrandmaAI.GameOver) { inv.SetSlotTimer(CaneId, -1f, SafeColor); return; }

        t += Time.deltaTime;
        if (t < safeTime)
        {
            inv.SetSlotTimer(CaneId, t / safeTime, SafeColor);
            return;
        }
        float since = t - safeTime;
        int stage = Mathf.FloorToInt(since / pingInterval);
        if (stage != lastPing)
        {
            lastPing = stage;
            Ping(radii[Mathf.Min(stage, radii.Length - 1)]);
            if (stage == 0 && !string.IsNullOrEmpty(revealMessage)) AmbientMessage.Show(Loc.Pick(RevealMessageEn, revealMessage));
        }
        inv.SetSlotTimer(CaneId, (since % pingInterval) / pingInterval, RevealColor);
    }

    void Ping(float radius)
    {
        if (DevConsole.IgnoreMe) return;
        if (player == null) player = FindFirstObjectByType<FirstPersonController>();
        if (player == null || GrandmaAI.Instance == null) return;
        Vector2 off = Random.insideUnitCircle * radius * centerJitter;
        Vector3 center = player.transform.position + new Vector3(off.x, 0f, off.y);
        GrandmaAI.Instance.SearchArea(center, radius);
    }

    /// <summary>진짜 지팡이를 바닥에 놓았을 때 (DroppedItem 이 멈추면 호출)</summary>
    public static void OnCaneDropped(Vector3 pos)
    {
        if (DevConsole.IgnoreMe) return;
        var inst = FindFirstObjectByType<CaneTracker>();
        float r = inst != null ? inst.dropSearchRadius : 3f;
        if (GrandmaAI.Instance != null) GrandmaAI.Instance.SearchArea(pos, r);
    }
}
