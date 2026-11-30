using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 멀티플레이: 집 안 물건 상태 맞추기 (문 열고 닫기 / 잠긴 문 열쇠로 열기 / 서랍 / 판자 / 오르골).
/// 누가(나 / 친구 / 방장 할머니) 열든 상대 화면에서도 똑같이 열리고 닫힘.
/// 문 / 서랍은 씬 안 위치(계층 순서)로 번호를 매겨서 두 컴퓨터가 같은 번호를 씀.
/// PlayerNetSync 가 멀티일 때만 만듦. 솔로에서는 아무것도 안 함.
/// </summary>
public class WorldSync : MonoBehaviour
{
    const string Msg = "AG_World";
    const string MsgItem = "AG_Item";
    enum ItemKind : byte { Take = 1, Drop, Settle, Throw, TrapSprung }
    public enum ThrowKind : byte { Egg = 1, Plate, Trap }
    enum Kind : byte { Door = 1, Drawer, Unlock, Barricade, Music }

    public static WorldSync Instance { get; private set; }
    /// <summary>상대가 보낸 걸 적용하는 중 (다시 보내지 않게)</summary>
    static bool applying;

    NetworkManager nm;
    Door[] doors;
    Drawer[] drawers;
    Barricade[] barricades;
    MusicBox[] boxes;
    readonly Dictionary<Door, int> doorIndex = new Dictionary<Door, int>();
    readonly Dictionary<Drawer, int> drawerIndex = new Dictionary<Drawer, int>();
    readonly Dictionary<int, ItemPickup> items = new Dictionary<int, ItemPickup>();
    readonly Dictionary<int, BearTrap> traps = new Dictionary<int, BearTrap>();
    int nextId;   // 내가 새로 만든 것(던진 아이템 / 덫) 번호. 방장 100000~, 참가자 200000~

    public static void EnsureExists()
    {
        if (Instance != null || !PlayerNetSync.Active) return;
        Instance = new GameObject("WorldSync").AddComponent<WorldSync>();
    }

    void Start()
    {
        nm = NetworkManager.Singleton;
        if (nm == null || nm.CustomMessagingManager == null) { enabled = false; return; }
        doors = Sorted<Door>();
        drawers = Sorted<Drawer>();
        for (int i = 0; i < doors.Length; i++) doorIndex[doors[i]] = i;
        for (int i = 0; i < drawers.Length; i++) drawerIndex[drawers[i]] = i;
        barricades = Sorted<Barricade>();
        boxes = Sorted<MusicBox>();
        nm.CustomMessagingManager.RegisterNamedMessageHandler(Msg, OnMessage);
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgItem, OnItem);
        // 처음부터 집에 놓인 아이템 (GameSetup 이 같은 순서로 만들었으니 번호도 같음)
        var all = Sorted<ItemPickup>();
        for (int i = 0; i < all.Length; i++) { all[i].netId = i; items[i] = all[i]; }
        nextId = nm.IsServer ? 100000 : 200000;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (nm != null && nm.CustomMessagingManager != null)
        {
            nm.CustomMessagingManager.UnregisterNamedMessageHandler(Msg);
            nm.CustomMessagingManager.UnregisterNamedMessageHandler(MsgItem);
        }
    }

    // ------------------------------------------------------------------ 순서가 같은 목록 (두 컴퓨터 공통)
    /// <summary>씬 계층 순서(형제 번호 경로)로 정렬한 목록. 컴퓨터마다 순서가 같음</summary>
    public static T[] Sorted<T>() where T : Component
    {
        return Object.FindObjectsByType<T>(FindObjectsSortMode.None)
            .OrderBy(c => PathKey(c.transform), System.StringComparer.Ordinal).ToArray();
    }

    static string PathKey(Transform t)
    {
        var parts = new List<string>();
        for (var p = t; p != null; p = p.parent) parts.Add(p.GetSiblingIndex().ToString("D5"));
        parts.Reverse();
        return t.gameObject.scene.name + "/" + string.Join("/", parts);
    }

    // ------------------------------------------------------------------ 보내기 (Door / Drawer 가 호출)
    public static void DoorChanged(Door d, Vector3 viewerPos)
    {
        if (applying || Instance == null || d == null || !Instance.doorIndex.TryGetValue(d, out int i)) return;
        Instance.Send(Kind.Door, i, d.IsOpen, viewerPos);
    }

    public static void DoorUnlocked(Door d)
    {
        if (applying || Instance == null || d == null || !Instance.doorIndex.TryGetValue(d, out int i)) return;
        Instance.Send(Kind.Unlock, i, false, Vector3.zero);
    }

    public static void DrawerChanged(Drawer d)
    {
        if (applying || Instance == null || d == null || !Instance.drawerIndex.TryGetValue(d, out int i)) return;
        Instance.Send(Kind.Drawer, i, d.IsOpen, Vector3.zero);
    }

    /// <summary>판자를 부숨 (count = 지금까지 부서진 개수)</summary>
    public static void BarricadeHit(Barricade b, int count)
    {
        if (applying || Instance == null || b == null || Instance.barricades == null) return;
        int i = System.Array.IndexOf(Instance.barricades, b);
        if (i >= 0) Instance.Send(Kind.Barricade, i, true, new Vector3(count, 0f, 0f));
    }

    /// <summary>오르골을 켬 / 끔 (사람이 켜거나, 시간이 다 되거나, 할머니가 끔)</summary>
    public static void MusicChanged(MusicBox m, bool on)
    {
        if (applying || Instance == null || m == null || Instance.boxes == null) return;
        int i = System.Array.IndexOf(Instance.boxes, m);
        if (i >= 0) Instance.Send(Kind.Music, i, on, Vector3.zero);
    }

    void Send(Kind kind, int index, bool open, Vector3 pos)
    {
        var cmm = nm != null ? nm.CustomMessagingManager : null;
        if (cmm == null || !nm.IsListening) return;
        using var w = new FastBufferWriter(32, Allocator.Temp);
        w.WriteValueSafe((byte)kind);
        w.WriteValueSafe(index);
        w.WriteValueSafe(open);
        w.WriteValueSafe(pos);
        if (nm.IsServer)
        {
            foreach (var id in nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) cmm.SendNamedMessage(Msg, id, w, NetworkDelivery.ReliableSequenced);
        }
        else cmm.SendNamedMessage(Msg, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableSequenced);
    }

    // ------------------------------------------------------------------ 받기
    void OnMessage(ulong sender, FastBufferReader r)
    {
        r.ReadValueSafe(out byte kb);
        r.ReadValueSafe(out int index);
        r.ReadValueSafe(out bool open);
        r.ReadValueSafe(out Vector3 pos);
        applying = true;
        try
        {
            switch ((Kind)kb)
            {
                case Kind.Door:
                    if (index >= 0 && index < doors.Length && doors[index] != null && doors[index].IsOpen != open)
                    {
                        doors[index].locked = false;   // 상대 쪽에서 열쇠로 이미 연 문
                        doors[index].Toggle(pos);
                    }
                    break;
                case Kind.Unlock:
                    if (index >= 0 && index < doors.Length && doors[index] != null) doors[index].locked = false;
                    break;
                case Kind.Drawer:
                    if (index >= 0 && index < drawers.Length && drawers[index] != null && drawers[index].IsOpen != open)
                        drawers[index].Toggle();
                    break;
                case Kind.Barricade:
                    if (barricades != null && index >= 0 && index < barricades.Length && barricades[index] != null)
                        barricades[index].RemoteHit(Mathf.RoundToInt(pos.x));
                    break;
                case Kind.Music:
                    if (boxes != null && index >= 0 && index < boxes.Length && boxes[index] != null)
                        boxes[index].RemoteSet(open);
                    break;
            }
        }
        finally { applying = false; }
    }

    // ------------------------------------------------------------------ 아이템 (줍기 / 가방에서 던지기 / 던진 달걀·접시·덫)
    FastBufferWriter NewItemMsg(ItemKind kind, int id)
    {
        var w = new FastBufferWriter(256, Allocator.Temp);
        w.WriteValueSafe((byte)kind);
        w.WriteValueSafe(id);
        return w;
    }

    void SendItem(FastBufferWriter w)
    {
        var cmm = nm != null ? nm.CustomMessagingManager : null;
        if (cmm == null || !nm.IsListening) return;
        if (nm.IsServer)
        {
            foreach (var id in nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) cmm.SendNamedMessage(MsgItem, id, w, NetworkDelivery.ReliableSequenced);
        }
        else cmm.SendNamedMessage(MsgItem, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableSequenced);
    }

    /// <summary>내가 아이템을 주움 → 상대 화면에서도 사라짐</summary>
    public static void ItemTaken(ItemPickup p)
    {
        if (applying || Instance == null || p == null || p.netId < 0) return;
        using var w = Instance.NewItemMsg(ItemKind.Take, p.netId);
        Instance.SendItem(w);
        Instance.items.Remove(p.netId);
    }

    /// <summary>내가 가방에서 아이템을 던짐 → 상대 화면에도 같은 곳에서 같은 힘으로 던져짐</summary>
    public static void ItemDropped(ItemPickup p, Vector3 start, Vector3 vel, float yaw)
    {
        if (Instance == null || p == null) return;
        int id = Instance.nextId++;
        p.netId = id;
        Instance.items[id] = p;
        using var w = Instance.NewItemMsg(ItemKind.Drop, id);
        w.WriteValueSafe(p.itemId); w.WriteValueSafe(p.displayName); w.WriteValueSafe(p.icon); w.WriteValueSafe(p.description);
        w.WriteValueSafe(p.count);
        w.WriteValueSafe(start); w.WriteValueSafe(vel); w.WriteValueSafe(yaw);
        Instance.SendItem(w);
    }

    /// <summary>내가 던진 아이템이 바닥에 멈춤 → 상대 화면에서도 정확히 그 자리로</summary>
    public static void ItemSettled(ItemPickup p)
    {
        if (Instance == null || p == null || p.netId < 0) return;
        using var w = Instance.NewItemMsg(ItemKind.Settle, p.netId);
        w.WriteValueSafe(p.transform.position); w.WriteValueSafe(p.transform.rotation);
        Instance.SendItem(w);
    }

    /// <summary>달걀 / 접시 / 덫을 던짐 → 상대 화면에도 날아감 (판정은 달걀·접시는 던진 쪽, 덫은 방장 쪽)</summary>
    public static void Thrown(ThrowKind kind, Vector3 start, Vector3 velOrDir, BearTrap trap)
    {
        if (Instance == null) return;
        int id = -1;
        if (trap != null) { id = Instance.nextId++; trap.netId = id; Instance.traps[id] = trap; }
        using var w = Instance.NewItemMsg(ItemKind.Throw, id);
        w.WriteValueSafe((byte)kind); w.WriteValueSafe(start); w.WriteValueSafe(velOrDir);
        Instance.SendItem(w);
    }

    /// <summary>방장: 덫이 닫힘 → 참가자 화면에서도 닫힘</summary>
    public static void TrapSprung(BearTrap t)
    {
        if (Instance == null || t == null || t.netId < 0 || !Instance.nm.IsServer) return;
        using var w = Instance.NewItemMsg(ItemKind.TrapSprung, t.netId);
        Instance.SendItem(w);
    }

    void OnItem(ulong sender, FastBufferReader r)
    {
        r.ReadValueSafe(out byte kb);
        r.ReadValueSafe(out int id);
        applying = true;
        try
        {
            switch ((ItemKind)kb)
            {
                case ItemKind.Take:
                    if (items.TryGetValue(id, out var p) && p != null)
                    {
                        HeldItem.RegisterTemplate(p.itemId, p.gameObject);   // 나중에 상대가 던질 때 쓸 모양
                        Destroy(p.gameObject);
                    }
                    items.Remove(id);
                    break;
                case ItemKind.Drop:
                {
                    r.ReadValueSafe(out string itemId); r.ReadValueSafe(out string dn); r.ReadValueSafe(out string icon); r.ReadValueSafe(out string desc);
                    r.ReadValueSafe(out int count);
                    r.ReadValueSafe(out Vector3 start); r.ReadValueSafe(out Vector3 vel); r.ReadValueSafe(out float yaw);
                    var pick = Inventory.SpawnDrop(itemId, dn, icon, desc, count, start, vel, yaw, PlayerNetSync.Remote, true);
                    if (pick != null) { pick.netId = id; items[id] = pick; }
                    break;
                }
                case ItemKind.Settle:
                {
                    r.ReadValueSafe(out Vector3 pos); r.ReadValueSafe(out Quaternion rot);
                    if (items.TryGetValue(id, out var it) && it != null)
                    {
                        var rb = it.GetComponent<Rigidbody>();
                        if (rb != null) rb.isKinematic = true;
                        var di = it.GetComponent<DroppedItem>();
                        if (di != null) di.enabled = false;
                        it.transform.SetPositionAndRotation(pos, rot);
                    }
                    break;
                }
                case ItemKind.Throw:
                {
                    r.ReadValueSafe(out byte tk); r.ReadValueSafe(out Vector3 start); r.ReadValueSafe(out Vector3 v);
                    switch ((ThrowKind)tk)
                    {
                        case ThrowKind.Egg:   HeldItem.SpawnCosmeticThrow(false, start, v); break;
                        case ThrowKind.Plate: HeldItem.SpawnCosmeticThrow(true, start, v); break;
                        case ThrowKind.Trap:
                            var trap = BearTrap.Throw(start, v, PlayerNetSync.Remote);
                            if (trap != null) { trap.netId = id; traps[id] = trap; }
                            break;
                    }
                    break;
                }
                case ItemKind.TrapSprung:
                    if (traps.TryGetValue(id, out var t) && t != null) t.SpringVisual();
                    break;
            }
        }
        finally { applying = false; }
    }
}
