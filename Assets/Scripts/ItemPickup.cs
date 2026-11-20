using UnityEngine;

/// <summary>
/// 주울 수 있는 아이템 (열쇠, 지팡이). E 로 주움.
/// 지팡이는 진짜든 가짜든 집는 순간 할머니가 알아채고 화남.
/// </summary>
public class ItemPickup : MonoBehaviour
{
    public string itemId = "front_key";
    public string displayName = "Front Door Key";
    public string icon = "Icon_Key";
    public string description = "";
    [Tooltip("집으면 할머니가 알아챔 (지팡이)")]
    public bool alertsGrandma;

    public Vector3 PromptPosition
    {
        get
        {
            var rs = GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return transform.position;
            Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            return b.center;
        }
    }

    public void PickUp()
    {
        var inv = Inventory.EnsureExists();
        if (!inv.Add(new Inventory.Item { id = itemId, displayName = displayName, icon = icon, description = description })) return;
        if (alertsGrandma && GrandmaAI.Instance != null) GrandmaAI.Instance.Alert(transform.position);
        Destroy(gameObject);
    }
}
