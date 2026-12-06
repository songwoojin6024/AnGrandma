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
    [Tooltip("몇 개짜리인지 (가방에서 내려놓은 묶음)")]
    public int count = 1;
    /// <summary>멀티: 두 컴퓨터가 같은 아이템을 가리키는 번호 (WorldSync 가 붙임, -1 = 없음)</summary>
    [System.NonSerialized] public int netId = -1;
    [Tooltip("집으면 할머니가 알아챔 (지팡이)")]
    public bool alertsGrandma;

    // 2층에 놓인 아이템은 1층 전등 빛을 안 받게
    // 가구 그림자에 묻혀 안 보이지 않게 아이템은 그림자를 안 받음 (침대 밑 지팡이 등)
    void Start()
    {
        FloorLayer.Apply(gameObject);
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.receiveShadows = false;
    }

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
        // 손전등: 인벤토리 칸에 안 넣고 바로 왼손에 듦
        if (itemId == Flashlight.ItemId)
        {
            Flashlight.Owned = true;
            HeldItem.RegisterTemplate(itemId, gameObject);
            Inventory.Toast(Loc.F("Picked up: {0}", Loc.T(displayName)));
            WorldSync.ItemTaken(this);   // 멀티: 상대 화면에서도 사라짐
            Destroy(gameObject);
            return;
        }
        var inv = Inventory.EnsureExists();
        if (!inv.Add(new Inventory.Item { id = itemId, displayName = displayName, icon = icon, description = description, count = Mathf.Max(1, count) })) return;
        HeldItem.RegisterTemplate(itemId, gameObject);   // 손에 들 때 쓸 모양 복사
        if (alertsGrandma && !DevConsole.IgnoreMe && GrandmaAI.Instance != null) GrandmaAI.Instance.Alert(transform.position);
        WorldSync.ItemTaken(this);   // 멀티: 상대 화면에서도 사라짐
        Destroy(gameObject);
    }
}
