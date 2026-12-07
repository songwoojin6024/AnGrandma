using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// 게임 시작할 때마다 아이템을 랜덤으로 숨김.
///  - 현관 열쇠 2개: 서랍(Drawer) 중 랜덤 2곳 (냉장고 / 책상 서랍이 생기면 자동으로 후보가 늘어남)
///  - 지팡이 2개 (진짜 1, 가짜 1, 겉모습은 똑같음): 침대 위 등 랜덤 2곳
/// </summary>
public class GameSetup : MonoBehaviour
{
    [Tooltip("지팡이 모델 (walking_stick.glb)")]
    public GameObject caneModel;
    [Tooltip("열쇠 모델 (rust_key.glb). 비우면 간단한 도형 열쇠")]
    public GameObject keyModel;
    [Tooltip("열쇠 크기 (가장 긴 쪽 길이, m)")]
    public float keyLength = 0.16f;
    public int keyCount = 2;
    [Tooltip("할머니 앞 책상(탁자). 열쇠 1개는 항상 여기 위에")]
    public Transform keyTable;
    [Tooltip("테스트용: 열쇠 2개 모두 할머니 책상 위에 (끄면 1개는 책상, 1개는 서랍/냉장고 랜덤)")]
    public bool bothKeysOnTable = true;
    [Tooltip("판자로 막힌 방 안에 숨길 열쇠 자리 (Both Keys On Table 을 끄면 두 번째 열쇠가 여기에)")]
    public Transform lockedRoomKeySpot;
    public float caneLength = 0.9f;
    [Tooltip("침대 / 장롱 옆에 기댄 지팡이의 손잡이가 아래로 가 있으면 체크")]
    public bool flipLeaningCane = false;
    [Tooltip("손전등을 1층 서랍 / 수납장 중 랜덤 한 곳에 숨김 (F 로 켜고 끔)")]
    public bool spawnFlashlight = true;
    [Tooltip("손전등 모델 (Models/Flashlight/vintage_flashlight.glb). 비우면 간단한 도형 손전등")]
    public GameObject flashlightModel;
    [Tooltip("손전등 길이 (m)")]
    public float flashlightLength = 0.22f;

    [Header("달걀 (주방 식탁 위)")]
    [Tooltip("달걀 모델 (Models/kitchen/egg.glb)")]
    public GameObject eggModel;
    public int eggCount = 3;
    [Tooltip("달걀 길이 (m)")]
    public float eggLength = 0.06f;
    [Tooltip("달걀을 올려 둘 식탁 (비우면 Kitchen_DiningTable 을 자동으로 찾음)")]
    public Transform eggTable;

    void Start()
    {
        // 멀티: 두 컴퓨터가 같은 씨앗(방 코드)으로 → 아이템이 똑같은 자리에 놓임
        if (PlayerNetSync.Active && MultiplayerSession.Instance != null && MultiplayerSession.Instance.InRoom)
            GameRng.Seed(GameRng.SeedFrom(MultiplayerSession.Instance.Code));
        else GameRng.Randomize();
        Inventory.EnsureExists();
        PlaceKeys();
        PlaceCanes();
        if (spawnFlashlight) PlaceFlashlight();
        PlaceEggs();
        PlaceMusicBoxes();
        PlaceHammer();
        PlaceBearTraps();
        PlacePlates();
    }

    // ------------------------------------------------------------------ 접시 (주방: 싱크대 옆 또는 식탁 가장자리, 좌클릭으로 던짐)
    [Header("접시")]
    [Tooltip("접시 모델 (Models/plate/old_ceramic_plate.glb)")]
    public GameObject plateModel;
    public int plateCount = 3;
    [Tooltip("접시 지름 (m)")]
    public float plateSize = 0.22f;
    [Tooltip("싱크대 (비우면 Kitchen_Sink 자동)")]
    public Transform plateSink;

    void PlacePlates()
    {
        if (plateModel == null || plateCount <= 0) { if (plateModel == null) Debug.LogWarning("[GameSetup] 접시 모델이 연결 안 됨"); return; }
        if (plateSink == null) { var go = GameObject.Find("Kitchen_Sink (Model)"); if (go != null) plateSink = go.transform; }
        bool onSink = plateSink != null && (eggTable == null || GameRng.Value < 0.5f);
        Vector3 spot; Transform parent;
        if (onSink && TrySinkSpot(plateSink, out spot)) parent = plateSink;
        else if (eggTable != null)
        {
            Bounds tb = BoundsOf(eggTable.gameObject);
            Vector3 along = tb.size.x >= tb.size.z ? Vector3.right : Vector3.forward;
            float span = Mathf.Max(tb.size.x, tb.size.z);
            Vector3 p = tb.center + along * (span * 0.36f * (GameRng.Value < 0.5f ? 1f : -1f));
            spot = new Vector3(p.x, tb.max.y, p.z);
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, tb.max.y + 0.3f, p.z), Vector3.down, tb.size.y + 0.6f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.transform.IsChildOf(eggTable) && h.point.y > tb.center.y) { spot.y = Mathf.Min(spot.y, h.point.y); }
            parent = eggTable;
        }
        else { Debug.LogWarning("[GameSetup] 접시 놓을 곳이 없음"); return; }

        float y = spot.y + 0.002f;
        float yaw = GameRng.Range(0f, 360f);
        for (int i = 0; i < plateCount; i++)   // 한 줄로 차곡차곡 쌓기 (같은 방향, 같은 중심)
        {
            var plate = MakePlate();
            plate.transform.rotation = Quaternion.Euler(0, yaw, 0);
            Bounds b = BoundsOf(plate);
            plate.transform.position += new Vector3(spot.x, y, spot.z) - new Vector3(b.center.x, b.min.y, b.center.z);
            y += Mathf.Max(0.006f, b.size.y * 0.6f);   // 접시끼리 살짝 겹쳐 포개짐
            plate.transform.SetParent(parent, true);
        }
        Debug.Log($"[GameSetup] 접시 {plateCount}개: {(parent == plateSink ? "싱크대 옆" : "식탁 가장자리")}");
    }

    // 싱크대 윗면 중 평평하고 가장 높은 곳, 개수대(움푹한 곳)에서 가장 먼 곳
    bool TrySinkSpot(Transform sink, out Vector3 spot)
    {
        spot = Vector3.zero;
        Bounds sb = BoundsOf(sink.gameObject);
        var pts = new List<Vector3>();
        float r = plateSize * 0.5f;
        for (float x = sb.min.x + r; x <= sb.max.x - r; x += 0.04f)
            for (float z = sb.min.z + r; z <= sb.max.z - r; z += 0.04f)
                foreach (var h in Physics.RaycastAll(new Vector3(x, sb.max.y + 0.3f, z), Vector3.down, sb.size.y + 0.6f, ~0, QueryTriggerInteraction.Ignore))
                    if (h.collider.transform.IsChildOf(sink)) { pts.Add(h.point); break; }
        if (pts.Count == 0) return false;
        float top = pts.Max(p => p.y);
        var low = pts.Where(p => p.y < top - 0.05f).ToList();   // 개수대
        Vector3 basin = low.Count > 0 ? new Vector3(low.Average(p => p.x), 0, low.Average(p => p.z)) : sb.center;
        float best = -1f;
        foreach (var p in pts)
        {
            if (p.y < top - 0.01f) continue;
            // 접시 둘레도 같은 높이인지
            bool flat = true;
            for (int k = 0; k < 6 && flat; k++)
            {
                Vector3 q = p + Quaternion.Euler(0, k * 60f, 0) * Vector3.forward * (r * 0.8f);
                bool hitTop = false;
                foreach (var h in Physics.RaycastAll(new Vector3(q.x, sb.max.y + 0.3f, q.z), Vector3.down, sb.size.y + 0.6f, ~0, QueryTriggerInteraction.Ignore))
                    if (h.collider.transform.IsChildOf(sink)) { hitTop = Mathf.Abs(h.point.y - p.y) < 0.012f; break; }
                flat = hitTop;
            }
            if (!flat) continue;
            float d = (new Vector3(p.x, 0, p.z) - basin).sqrMagnitude;
            if (d > best) { best = d; spot = p; }
        }
        return best >= 0f;
    }

    GameObject MakePlate()
    {
        var root = new GameObject("Plate");
        var m = Instantiate(plateModel, root.transform);
        foreach (var c in m.GetComponentsInChildren<Collider>()) Destroy(c);
        // 눕히기: 메쉬에서 가장 얇은 축(접시 바닥 방향)을 위로. 모델 자체가 살짝 기울어져 있어서 메쉬 축 기준으로 맞춤
        var mf = m.GetComponentInChildren<MeshFilter>();
        Vector3 normal = Vector3.up;
        if (mf != null && mf.sharedMesh != null)
        {
            Vector3 ms = mf.sharedMesh.bounds.size;
            Vector3 la = ms.x <= ms.y && ms.x <= ms.z ? Vector3.right : ms.y <= ms.z ? Vector3.up : Vector3.forward;
            normal = mf.transform.TransformDirection(la).normalized;
            // 오목한 쪽(위)이 위로 오게: 메쉬 중심보다 가장자리가 높은 방향
            Vector3 c = mf.transform.TransformPoint(mf.sharedMesh.bounds.center);
            Vector3 top = mf.transform.TransformPoint(mf.sharedMesh.bounds.center + Vector3.Scale(la, mf.sharedMesh.bounds.extents));
            if (Vector3.Dot(top - c, normal) < 0f) normal = -normal;
        }
        m.transform.rotation = Quaternion.FromToRotation(normal, Vector3.up) * m.transform.rotation;
        Bounds b = BoundsOf(m);
        m.transform.localScale *= plateSize / Mathf.Max(0.0001f, Mathf.Max(b.size.x, b.size.z));
        b = BoundsOf(m);
        m.transform.position += root.transform.position - b.center;
        b = BoundsOf(m);
        var col = root.AddComponent<BoxCollider>();
        col.center = root.transform.InverseTransformPoint(b.center);
        col.size = b.size + new Vector3(0.02f, 0.03f, 0.02f);
        var pick = root.AddComponent<ItemPickup>();
        pick.itemId = PlateProjectile.ItemId; pick.displayName = "Plate"; pick.icon = "Icon_Plate";
        pick.description = "Throw it with [Left Click]. It shatters loudly and lures her.";
        root.transform.rotation = Quaternion.Euler(0, GameRng.Range(0f, 360f), 0);
        return root;
    }

    // ------------------------------------------------------------------ 곰덫 (랜덤 위치, Q 로 줍고 R 로 던져 설치)
    [Header("곰덫")]
    [Tooltip("곰덫 프리팹 (Models/bear trap/BearTrap.prefab)")]
    public GameObject bearTrapPrefab;
    public int bearTrapCount = 1;
    [Tooltip("테스트용: 곰덫을 할머니 책상 옆 바닥에 둠. 다 만들면 끄기")]
    public bool trapNearKeyTable = true;

    void PlaceBearTraps()
    {
        if (bearTrapPrefab == null) { Debug.LogWarning("[GameSetup] 곰덫 프리팹이 연결 안 됨"); return; }
        BearTrap.Prefab = bearTrapPrefab;
        if (trapNearKeyTable && keyTable != null)
        {
            // 책상 둘레 바닥 중 벽 / 가구에 안 막힌 곳 (책상 앞쪽부터)
            Bounds tb = BoundsOf(keyTable.gameObject);
            Vector3 c = new Vector3(tb.center.x, tb.min.y + 0.3f, tb.center.z);
            var dirs = new[] { keyTable.forward, -keyTable.forward, keyTable.right, -keyTable.right };
            Vector3 spot = Vector3.zero; bool found = false;
            foreach (var d0 in dirs)
            {
                Vector3 d = Vector3.ProjectOnPlane(d0, Vector3.up).normalized;
                float half = Mathf.Abs(Vector3.Dot(tb.extents, new Vector3(Mathf.Abs(d.x), 0f, Mathf.Abs(d.z))));
                Vector3 q = c + d * (half + 0.45f);
                if (Physics.Linecast(c + d * (half + 0.05f), q)) continue;   // 벽 / 가구에 막힘
                if (!Physics.Raycast(q + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 1.5f)) continue;
                if (hit.normal.y < 0.8f || Mathf.Abs(hit.point.y - tb.min.y) > 0.15f) continue;   // 바닥이 아님
                spot = hit.point; found = true; break;
            }
            if (!found) spot = new Vector3(tb.center.x, tb.max.y, tb.center.z);   // 못 찾으면 책상 위
            for (int i = 0; i < bearTrapCount; i++)
            {
                var t = MakeBearTrapPickup();
                t.transform.position = spot + Vector3.right * (0.4f * i);
            }
            Debug.Log("[GameSetup] 곰덫: 테스트용으로 할머니 책상 옆 " + spot);
            return;
        }
        var bar = FindFirstObjectByType<Barricade>();
        var spots = new List<(System.Action<Transform> put, Transform at)>();
        bool Ok(Transform t)
        {
            if (keyTable != null && t.IsChildOf(keyTable)) return false;
            if (bar != null && bar.blockedRoom.size != Vector3.zero && bar.blockedRoom.Contains(t.position)) return false;
            if (bar != null && !string.IsNullOrEmpty(bar.roomPrefix))
                for (var p = t; p != null; p = p.parent) if (p.name.StartsWith(bar.roomPrefix)) return false;
            if (t.GetComponentInChildren<ItemPickup>() != null) return false;   // 이미 다른 아이템(손전등 / 망치 / 열쇠)이 든 곳 제외
            return true;
        }
        foreach (var d in WorldSync.Sorted<Drawer>()) if (Ok(d.transform)) spots.Add((d.PutInside, d.transform));
        foreach (var s in WorldSync.Sorted<ItemSpot>()) if (Ok(s.transform)) spots.Add((s.PutInside, s.transform));
        if (spots.Count == 0) { Debug.LogWarning("[GameSetup] 곰덫 숨길 곳이 없음"); return; }
        spots = spots.OrderBy(_ => GameRng.Value).ToList();
        for (int i = 0; i < Mathf.Min(bearTrapCount, spots.Count); i++)
        {
            var t = MakeBearTrapPickup();
            spots[i].put(t.transform);
            t.AddComponent<DrawerHint>();   // 닫힌 서랍 틈으로 빛이 살짝 새어 나옴
            Debug.Log($"[GameSetup] 곰덫: {spots.Count}곳 중 → {spots[i].at.name}", t);
        }
    }

    GameObject MakeBearTrapPickup()
    {
        var root = Instantiate(bearTrapPrefab);
        root.name = "BearTrap";
        Bounds b = BoundsOf(root);
        var col = root.AddComponent<BoxCollider>();
        col.center = root.transform.InverseTransformPoint(b.center);
        col.size = b.size + Vector3.one * 0.04f;
        var pick = root.AddComponent<ItemPickup>();
        pick.itemId = BearTrap.ItemId; pick.displayName = "Bear Trap"; pick.icon = "Icon_BearTrap";
        pick.description = "Hold it and press [R] to set it on the floor.";
        root.AddComponent<ItemGlint>();
        root.transform.rotation = Quaternion.Euler(0, GameRng.Range(0f, 360f), 0);
        return root;
    }

    // ------------------------------------------------------------------ 망치 (판자 부수기용, 랜덤 위치)
    [Header("망치")]
    [Tooltip("망치 모델 (Models/hammer/old_hammer...glb)")]
    public GameObject hammerModel;
    [Tooltip("망치 길이 (m)")]
    public float hammerLength = 0.32f;
    [Tooltip("테스트용: 망치도 할머니 책상(열쇠 있는 곳) 위에 둠. 다 만들면 끄기")]
    public bool hammerOnKeyTable = true;

    void PlaceHammer()
    {
        if (hammerModel == null) { Debug.LogWarning("[GameSetup] 망치 모델이 연결 안 됨"); return; }
        if (hammerOnKeyTable && keyTable != null)
        {
            var h = MakeHammer();
            PutOnTable(h.transform, 1, 3);   // 책상 가운데 (열쇠는 양옆)
            Debug.Log("[GameSetup] 망치: 테스트용으로 할머니 책상 위", h);
            return;
        }
        var bar = FindFirstObjectByType<Barricade>();
        // 후보: 1층 / 2층 서랍 + 아이템 자리 (할머니 책상, 판자 안쪽 방, 손전등 있는 곳 제외)
        var spots = new List<(System.Action<Transform> put, Transform at)>();
        bool Ok(Transform t)
        {
            if (keyTable != null && t.IsChildOf(keyTable)) return false;
            if (bar != null && bar.blockedRoom.size != Vector3.zero && bar.blockedRoom.Contains(t.position)) return false;
            if (bar != null && !string.IsNullOrEmpty(bar.roomPrefix))
                for (var p = t; p != null; p = p.parent) if (p.name.StartsWith(bar.roomPrefix)) return false;   // 판자로 막힌 방 가구 안은 제외
            foreach (var fl in WorldSync.Sorted<ItemPickup>())
                if (fl.itemId == Flashlight.ItemId && (fl.transform.position - t.position).sqrMagnitude < 0.5f) return false;
            return true;
        }
        foreach (var d in WorldSync.Sorted<Drawer>()) if (Ok(d.transform)) spots.Add((d.PutInside, d.transform));
        foreach (var s in WorldSync.Sorted<ItemSpot>()) if (Ok(s.transform)) spots.Add((s.PutInside, s.transform));
        if (spots.Count == 0) { Debug.LogWarning("[GameSetup] 망치 숨길 곳이 없음"); return; }
        var pick = spots[GameRng.Range(0, spots.Count)];
        var hammer = MakeHammer();
        pick.put(hammer.transform);
        hammer.AddComponent<DrawerHint>();   // 닫힌 서랍 틈으로 빛이 살짝 새어 나옴
        string where = pick.at.name;
        for (var p = pick.at.parent; p != null && p.parent != null; p = p.parent) where = p.name + "/" + where;
        Debug.Log($"[GameSetup] 망치: {spots.Count}곳 중 → {where}", hammer);
    }

    GameObject MakeHammer()
    {
        var root = new GameObject("Hammer");
        var m = Instantiate(hammerModel, root.transform);
        foreach (var c in m.GetComponentsInChildren<Collider>()) Destroy(c);
        Bounds b = BoundsOf(m);
        Vector3 longAxis = b.size.y >= b.size.x && b.size.y >= b.size.z ? Vector3.up : b.size.x >= b.size.z ? Vector3.right : Vector3.forward;
        m.transform.rotation = Quaternion.FromToRotation(longAxis, Vector3.right) * m.transform.rotation;   // 눕히기
        b = BoundsOf(m);
        m.transform.localScale *= hammerLength / Mathf.Max(0.0001f, Mathf.Max(b.size.x, b.size.y, b.size.z));
        b = BoundsOf(m);
        m.transform.position += root.transform.position - b.center;
        b = BoundsOf(m);
        var col = root.AddComponent<BoxCollider>();
        col.center = root.transform.InverseTransformPoint(b.center);
        col.size = b.size + Vector3.one * 0.04f;
        var pick = root.AddComponent<ItemPickup>();
        pick.itemId = Barricade.HammerId; pick.displayName = "Hammer"; pick.icon = "Icon_Hammer";
        pick.description = "Break the boards. [E] x3";
        root.AddComponent<ItemGlint>();   // 찾기 쉽게 은은하게 반짝임
        root.transform.rotation = Quaternion.Euler(0, GameRng.Range(0f, 360f), 0);
        return root;
    }

    // ------------------------------------------------------------------ 오르골 (1층 서재 책상, 2층 L 방 책상 위)
    [Header("오르골")]
    [Tooltip("오르골을 올려 둘 책상 이름들")]
    public string[] musicBoxDesks = { "Desk (Model) (1)", "L_Desk" };
    [Tooltip("오르골 모델 (Models/music box/old_music_box.glb). 비우면 간단한 나무 상자")]
    public GameObject musicBoxModel;
    [Tooltip("오르골 크기 (가장 긴 변, m)")]
    public float musicBoxSize = 0.2f;

    void PlaceMusicBoxes()
    {
        // 씬에 이미 놓아 둔 오르골이 있으면 그걸 씀 (직접 옮긴 위치 그대로)
        if (WorldSync.Sorted<MusicBox>().Length > 0) return;
        foreach (var deskName in musicBoxDesks)
        {
            var desk = GameObject.Find(deskName);
            if (desk == null) { Debug.LogWarning($"[GameSetup] 오르골 책상 '{deskName}' 을 못 찾음"); continue; }
            Bounds db = BoundsOf(desk);
            // 책상 윗면 높이 (위에서 아래로 쏴서 책상에 처음 닿는 곳)
            float top = db.max.y;
            var hits = Physics.RaycastAll(new Vector3(db.center.x, db.max.y + 0.3f, db.center.z), Vector3.down, db.size.y + 0.6f, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits) if (h.collider.transform.IsChildOf(desk.transform)) { top = h.point.y; break; }

            var box = MusicBox.Create(musicBoxModel, musicBoxSize);
            box.name = "MusicBox_" + deskName;
            box.transform.position = new Vector3(db.center.x, top + 0.002f, db.center.z);
            box.transform.rotation = Quaternion.Euler(0f, desk.transform.eulerAngles.y + 90f, 0f);
            FloorLayer.Apply(box.gameObject);   // 2층이면 1층 전등 빛 안 받게
            Debug.Log($"[GameSetup] 오르골 → {deskName} 위", box);
        }
    }

    // ------------------------------------------------------------------ 달걀
    void PlaceEggs()
    {
        if (eggCount <= 0) return;
        if (eggTable == null)
        {
            var go = GameObject.Find("Kitchen_DiningTable (Model)");
            if (go == null)
                foreach (var t in WorldSync.Sorted<Transform>())
                    if (t.name.Contains("DiningTable")) { go = t.gameObject; break; }
            if (go != null) eggTable = go.transform;
        }
        if (eggTable == null) { Debug.LogWarning("[GameSetup] 주방 식탁을 못 찾아서 달걀을 못 놓음"); return; }

        Bounds tb = BoundsOf(eggTable.gameObject);
        Vector3 c = tb.center;
        float rx = tb.size.x * 0.22f, rz = tb.size.z * 0.22f;   // 식탁 가운데 쪽에만 (의자 위로 안 가게)
        var placed = new List<Vector3>();
        for (int i = 0; i < eggCount; i++)
        {
            Vector3 p = c;
            for (int tries = 0; tries < 20; tries++)
            {
                p = c + new Vector3(GameRng.Range(-rx, rx), 0, GameRng.Range(-rz, rz));
                if (placed.TrueForAll(q => (new Vector3(q.x, 0, q.z) - new Vector3(p.x, 0, p.z)).magnitude > eggLength * 1.6f)) break;
            }
            // 위에서 아래로 쏴서 식탁 윗면 높이 찾기
            float top = tb.max.y;
            var hits = Physics.RaycastAll(new Vector3(p.x, tb.max.y + 0.3f, p.z), Vector3.down, tb.size.y + 0.6f, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits) if (h.collider.transform.IsChildOf(eggTable)) { top = h.point.y; break; }
            placed.Add(p);

            var egg = MakeEgg();
            Bounds eb = BoundsOf(egg);
            egg.transform.position += new Vector3(p.x, top + 0.002f, p.z) - new Vector3(eb.center.x, eb.min.y, eb.center.z);
        }
        Debug.Log($"[GameSetup] 달걀 {eggCount}개를 주방 식탁 위에 둠");
    }

    GameObject MakeEgg()
    {
        var root = new GameObject("Egg");
        GameObject m;
        if (eggModel != null) m = Instantiate(eggModel, root.transform);
        else
        {
            m = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            m.transform.SetParent(root.transform, false);
            m.transform.localScale = new Vector3(0.8f, 1f, 0.8f);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", new Color(0.93f, 0.89f, 0.8f));
            m.GetComponent<Renderer>().sharedMaterial = mat;
        }
        foreach (var col in m.GetComponentsInChildren<Collider>()) Destroy(col);
        // 크기 맞추기 + 옆으로 눕히기 (가장 긴 축을 수평으로)
        Bounds b = BoundsOf(m);
        Vector3 longAxis = b.size.y >= b.size.x && b.size.y >= b.size.z ? Vector3.up : b.size.x >= b.size.z ? Vector3.right : Vector3.forward;
        m.transform.rotation = Quaternion.FromToRotation(longAxis, Vector3.right) * m.transform.rotation;
        b = BoundsOf(m);
        m.transform.localScale *= eggLength / Mathf.Max(0.0001f, Mathf.Max(b.size.x, b.size.y, b.size.z));
        b = BoundsOf(m);
        m.transform.position += root.transform.position - b.center;
        root.transform.rotation = Quaternion.Euler(0, GameRng.Range(0f, 360f), 0);

        b = BoundsOf(m);
        var box = root.AddComponent<BoxCollider>();
        box.center = root.transform.InverseTransformPoint(b.center);
        box.size = new Vector3(eggLength * 1.6f, eggLength * 1.2f, eggLength * 1.6f);   // 줍기 쉽게 넉넉히
        var pick = root.AddComponent<ItemPickup>();
        pick.itemId = "egg"; pick.displayName = "Egg"; pick.icon = "Icon_Egg";
        pick.description = "Throw it at Grandma's face!";
        return root;
    }

    void PlaceFlashlight()
    {
        if (FindFirstObjectByType<Flashlight>() == null) gameObject.AddComponent<Flashlight>();
        // 후보: 1층(높이 1.5m 아래) 서랍 + 아이템 자리 (할머니 책상 위는 제외)
        var spots = new List<(System.Action<Transform> put, Transform at)>();
        foreach (var d in WorldSync.Sorted<Drawer>())
            if (d.transform.position.y < 1.5f) spots.Add((d.PutInside, d.transform));
        foreach (var s in WorldSync.Sorted<ItemSpot>())
            if (s.transform.position.y < 1.5f && (keyTable == null || !s.transform.IsChildOf(keyTable))) spots.Add((s.PutInside, s.transform));
        if (spots.Count == 0) { Debug.LogWarning("[GameSetup] 손전등 숨길 곳이 없음"); return; }
        var pick = spots[GameRng.Range(0, spots.Count)];
        var fl = MakeFlashlight();
        pick.put(fl.transform);
        fl.AddComponent<DrawerHint>();   // 닫힌 서랍 틈으로 빛이 살짝 새어 나옴
        // 어디에 숨겼는지 (테스트할 때 찾기 쉽게). Console 에서 클릭하면 그 오브젝트가 선택됨
        string where = pick.at.name;
        for (var p = pick.at.parent; p != null && p.parent != null; p = p.parent) where = p.name + "/" + where;
        Debug.Log($"[GameSetup] 손전등: {spots.Count}곳 중 → {where}", fl);
    }

    GameObject MakeFlashlight()
    {
        if (flashlightModel == null) return MakeFlashlightShape();
        var root = new GameObject("Flashlight");
        var m = Instantiate(flashlightModel, root.transform);
        foreach (var c in m.GetComponentsInChildren<Collider>()) Destroy(c);
        // 눕히기: 가장 긴 축을 수평으로
        Bounds b = BoundsOf(m);
        Vector3 longAxis = b.size.y >= b.size.x && b.size.y >= b.size.z ? Vector3.up : b.size.x >= b.size.z ? Vector3.right : Vector3.forward;
        m.transform.rotation = Quaternion.FromToRotation(longAxis, Vector3.right) * m.transform.rotation;
        b = BoundsOf(m);
        m.transform.localScale *= flashlightLength / Mathf.Max(0.0001f, Mathf.Max(b.size.x, b.size.y, b.size.z));
        b = BoundsOf(m);
        m.transform.position += root.transform.position - b.center;
        b = BoundsOf(m);
        var col = root.AddComponent<BoxCollider>();
        col.center = root.transform.InverseTransformPoint(b.center);
        col.size = b.size + Vector3.one * 0.04f;   // 줍기 쉽게 넉넉히
        var pick = root.AddComponent<ItemPickup>();
        pick.itemId = Flashlight.ItemId; pick.displayName = "Flashlight"; pick.icon = "Icon_Flashlight";
        pick.description = "[F] on / off";
        root.AddComponent<ItemGlint>();
        root.transform.rotation = Quaternion.Euler(0, GameRng.Range(0f, 360f), 0);
        return root;
    }

    // 모델이 없을 때: 간단한 도형 손전등 (검은 몸통 + 은색 머리 + 유리)
    static GameObject MakeFlashlightShape()
    {
        var root = new GameObject("Flashlight");
        var body = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        body.SetColor("_BaseColor", new Color(0.08f, 0.08f, 0.09f)); body.SetFloat("_Smoothness", 0.4f);
        var metal = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        metal.SetColor("_BaseColor", new Color(0.62f, 0.62f, 0.6f)); metal.SetFloat("_Metallic", 0.9f); metal.SetFloat("_Smoothness", 0.6f);
        var lens = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        lens.SetColor("_BaseColor", new Color(0.9f, 0.88f, 0.75f));
        lens.EnableKeyword("_EMISSION"); lens.SetColor("_EmissionColor", new Color(0.35f, 0.32f, 0.22f));
        void Part(Vector3 pos, Vector3 scale, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(root.transform, false);
            g.transform.localPosition = pos; g.transform.localScale = scale;
            g.transform.localEulerAngles = new Vector3(0, 0, 90);   // 눕힘 (X 방향으로 길게)
            g.GetComponent<Renderer>().sharedMaterial = m;
        }
        Part(new Vector3(-0.02f, 0.022f, 0), new Vector3(0.036f, 0.07f, 0.036f), body);     // 몸통 (길이 0.14)
        Part(new Vector3(0.07f, 0.028f, 0), new Vector3(0.056f, 0.025f, 0.056f), metal);    // 머리
        Part(new Vector3(0.096f, 0.028f, 0), new Vector3(0.048f, 0.002f, 0.048f), lens);    // 유리
        Part(new Vector3(-0.025f, 0.041f, 0), new Vector3(0.012f, 0.006f, 0.012f), metal);  // 스위치
        var col = root.AddComponent<BoxCollider>(); col.center = new Vector3(0.02f, 0.03f, 0); col.size = new Vector3(0.24f, 0.08f, 0.1f);
        var pick = root.AddComponent<ItemPickup>();
        pick.itemId = Flashlight.ItemId; pick.displayName = "Flashlight"; pick.icon = "Icon_Flashlight";
        pick.description = "[F] on / off";
        root.AddComponent<ItemGlint>();
        root.transform.rotation = Quaternion.Euler(0, GameRng.Range(0f, 360f), 0);
        return root;
    }

    void PlaceKeys()
    {
        int onTable = keyTable == null ? 0 : bothKeysOnTable ? keyCount : 1;
        // 책상 위 자리 표시(노란 상자, ItemSpot)를 직접 옮겨 놨으면 그 자리에, 없으면 자동으로
        var tableSpots = keyTable != null ? keyTable.GetComponentsInChildren<ItemSpot>().ToList() : new List<ItemSpot>();
        for (int i = 0; i < onTable; i++)
        {
            var key = MakeKeyObject().transform;
            if (tableSpots.Count > 0) tableSpots[i % tableSpots.Count].PutInside(key);
            else PutOnTable(key, i, onTable);
        }
        int rest = keyCount - onTable;
        if (rest <= 0) { Debug.Log($"[GameSetup] 열쇠 {onTable}개를 할머니 책상 위에 둠"); return; }

        // 판자로 막힌 방 안 자리 (망치로 부숴야 얻음)
        if (lockedRoomKeySpot != null)
        {
            var key = MakeKeyObject().transform;
            var spot = lockedRoomKeySpot.GetComponent<ItemSpot>();
            if (spot != null) spot.PutInside(key);
            else PutOnTop(key, lockedRoomKeySpot);
            rest--;
            Debug.Log("[GameSetup] 열쇠 1개: 판자 막힌 방 → " + lockedRoomKeySpot.name, key);
            if (rest <= 0) return;
        }

        // 후보: 서랍 + 냉장고 문 안쪽 같은 자리(ItemSpot)
        var spots = new List<System.Action<Transform>>();
        foreach (var d in WorldSync.Sorted<Drawer>()) spots.Add(d.PutInside);
        foreach (var s in WorldSync.Sorted<ItemSpot>())
            if (keyTable == null || !s.transform.IsChildOf(keyTable)) spots.Add(s.PutInside);   // 책상 위 자리는 랜덤 후보에서 제외
        spots = spots.OrderBy(_ => GameRng.Value).ToList();
        if (spots.Count == 0) { Debug.LogWarning("[GameSetup] 열쇠를 숨길 곳(서랍 / 냉장고)이 없음"); return; }
        for (int i = 0; i < rest; i++) spots[i % spots.Count](MakeKeyObject().transform);
        Debug.Log($"[GameSetup] 열쇠: 책상 위 {onTable}개 + {spots.Count}곳 중 랜덤 {rest}개");
    }

    // 가구 윗면 가운데에 올려놓기
    static void PutOnTop(Transform item, Transform furniture)
    {
        var rs = furniture.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) { item.position = furniture.position; return; }
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        Vector3 top = new Vector3(b.center.x, b.max.y, b.center.z);
        if (Physics.Raycast(top + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 1f)) top = hit.point;
        var irs = item.GetComponentsInChildren<Renderer>();
        Bounds ib = irs.Length > 0 ? irs[0].bounds : new Bounds(item.position, Vector3.zero);
        foreach (var r in irs) ib.Encapsulate(r.bounds);
        item.position += top - new Vector3(ib.center.x, ib.min.y, ib.center.z);
        item.SetParent(furniture, true);
    }

    // 지팡이 놓을 자리 하나 (침대 위에 눕히기 / 침대·장롱 옆에 비스듬히 기대기)
    struct CaneSpot { public Vector3 pos, dir, outward; public bool lean; public Transform furniture; }

    [Tooltip("테스트용: 진짜 지팡이를 할머니 책상(열쇠 있는 곳) 위에 둠. 다 만들면 끄기")]
    public bool realCaneOnKeyTable = true;

    void PlaceCanes()
    {
        if (caneModel == null) { Debug.LogWarning("[GameSetup] 지팡이 모델이 비어 있음"); return; }
        // 후보: 모든 침대 (위에 눕히기 + 옆에 기대기), 모든 장롱 (옆에 기대기)
        var spots = new List<CaneSpot>();
        foreach (var hs in WorldSync.Sorted<HidingSpot>())
        {
            if (hs.kind == HidingSpot.Kind.UnderTable) continue;
            var rs = hs.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) continue;
            Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            if (hs.kind == HidingSpot.Kind.UnderBed)
            {
                Vector3 from = new Vector3(b.center.x, b.max.y + 0.5f, b.center.z);
                if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 3f))
                    spots.Add(new CaneSpot { pos = hit.point, dir = b.size.x > b.size.z ? Vector3.right : Vector3.forward, furniture = hs.transform });
            }
            AddLeanSpots(hs.transform, b, spots);
        }
        if (spots.Count == 0) { Debug.LogWarning("[GameSetup] 지팡이 놓을 곳이 없음"); return; }
        spots = spots.OrderBy(_ => GameRng.Value).ToList();
        // 진짜 / 가짜는 서로 다른 가구에
        var chosen = new List<CaneSpot> { spots[0] };
        foreach (var sp in spots) if (sp.furniture != chosen[0].furniture) { chosen.Add(sp); break; }
        int realIdx = GameRng.Range(0, chosen.Count);
        if (realCaneOnKeyTable && keyTable != null)
        {
            // 테스트: 진짜는 할머니 책상 위 (열쇠·망치랑 안 겹치게 앞쪽 가장자리), 가짜만 랜덤 가구에
            Bounds tb = BoundsOf(keyTable.gameObject);
            Vector3 along = tb.size.x >= tb.size.z ? Vector3.right : Vector3.forward;
            Vector3 side = along == Vector3.right ? Vector3.forward : Vector3.right;
            float sideSize = along == Vector3.right ? tb.size.z : tb.size.x;
            Vector3 p = tb.center + side * sideSize * 0.3f;
            float top = tb.max.y;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, tb.max.y + 0.3f, p.z), Vector3.down, tb.size.y + 0.5f))
                if (h.collider.transform.IsChildOf(keyTable)) { top = h.point.y; break; }
            MakeCane(new Vector3(p.x, top, p.z), along, true);
            var fake = chosen[0];
            if (fake.lean) MakeCaneLeaning(fake.pos, fake.dir, fake.outward, false);
            else MakeCane(fake.pos, fake.dir, false);
            Debug.Log("[GameSetup] 지팡이: 테스트용으로 진짜는 할머니 책상 위");
            return;
        }
        for (int i = 0; i < chosen.Count; i++)
        {
            if (chosen[i].lean) MakeCaneLeaning(chosen[i].pos, chosen[i].dir, chosen[i].outward, i == realIdx);
            else MakeCane(chosen[i].pos, chosen[i].dir, i == realIdx);
        }
    }

    // 가구 네 옆면에 비스듬히 기댈 자리 찾기 (벽 / 다른 가구에 박히는 자리는 뺌)
    void AddLeanSpots(Transform furniture, Bounds b, List<CaneSpot> spots)
    {
        var sides = new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
        foreach (var n in sides)
        {
            Vector3 along = new Vector3(n.z, 0f, -n.x);
            float half = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(along.x), 0f, Mathf.Abs(along.z))));
            float faceOff = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(n.x), 0f, Mathf.Abs(n.z))));
            foreach (float t in new[] { 0.3f, -0.3f, 0f })
            {
                Vector3 face = new Vector3(b.center.x, 0f, b.center.z) + n * faceOff + along * (half * t);
                // 바닥 높이 (가구 바로 바깥)
                Vector3 probe = face + n * 0.35f;
                if (!Physics.Raycast(new Vector3(probe.x, b.min.y + 1.0f, probe.z), Vector3.down, out RaycastHit floor, 2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (floor.collider.transform.IsChildOf(furniture) || floor.collider.GetComponent<Terrain>() != null) continue;
                float floorY = floor.point.y;
                // 가구 옆면 바로 안쪽의 윗면 높이 (침대면 매트리스, 장롱이면 꼭대기)
                Vector3 inside = face - n * 0.12f;
                float topY = b.max.y;
                foreach (var h in Physics.RaycastAll(new Vector3(inside.x, b.max.y + 0.3f, inside.z), Vector3.down, b.size.y + 0.6f, ~0, QueryTriggerInteraction.Ignore))
                    if (h.collider.transform.IsChildOf(furniture)) { topY = h.point.y; break; }
                float height = topY - floorY;
                if (height < 0.3f) continue;

                Vector3 basePos, dir;
                float tallTop = caneLength * Mathf.Cos(20f * Mathf.Deg2Rad);
                if (height >= tallTop)
                {
                    // 키 큰 가구 (장롱): 지팡이 끝이 옆면에 닿게 약 20도 기울임
                    float baseDist = caneLength * Mathf.Sin(20f * Mathf.Deg2Rad);
                    basePos = new Vector3(face.x, floorY, face.z) + n * (baseDist + 0.03f);
                    dir = (Vector3.up * Mathf.Cos(20f * Mathf.Deg2Rad) - n * Mathf.Sin(20f * Mathf.Deg2Rad)).normalized;
                }
                else
                {
                    // 낮은 가구 (침대): 모서리에 걸쳐 약 32도 기울임 (손잡이는 침대 위쪽으로)
                    Vector3 edge = new Vector3(face.x, topY, face.z);
                    basePos = new Vector3(face.x, floorY, face.z) + n * (height * Mathf.Tan(32f * Mathf.Deg2Rad) + 0.03f);
                    dir = (edge - basePos).normalized;
                }
                // 지팡이가 지나갈 자리에 벽 / 다른 물건이 있으면 안 됨 (기대는 가구 자신은 괜찮음)
                Vector3 p0 = basePos + dir * 0.06f, p1 = basePos + dir * (caneLength - 0.03f);
                bool blocked = false;
                foreach (var c in Physics.OverlapCapsule(p0, p1, 0.05f, ~0, QueryTriggerInteraction.Ignore))
                    if (!c.transform.IsChildOf(furniture) && c != floor.collider) { blocked = true; break; }
                if (blocked) continue;
                // 바깥쪽(기대는 반대편)도 조금 비어 있어야 함 (벽에 딱 붙은 쪽 제외)
                if (Physics.Raycast(basePos + Vector3.up * 0.3f, n, 0.25f, ~0, QueryTriggerInteraction.Ignore)) continue;
                spots.Add(new CaneSpot { pos = basePos, dir = dir, outward = n, lean = true, furniture = furniture });
                break;   // 한 면에 한 자리
            }
        }
    }

    // 책상 윗면에 나란히 올려놓기 (위에서 아래로 쏴서 실제 윗면 높이를 찾음)
    void PutOnTable(Transform key, int index, int total)
    {
        Bounds tb = BoundsOf(keyTable.gameObject);
        Vector3 along = tb.size.x >= tb.size.z ? Vector3.right : Vector3.forward;
        float span = Mathf.Max(tb.size.x, tb.size.z) * 0.5f;
        float off = total <= 1 ? GameRng.Range(-0.3f, 0.3f) * span : Mathf.Lerp(-0.25f, 0.25f, index / (float)(total - 1)) * span;
        Vector3 p = tb.center + along * off;
        float top = tb.max.y;
        foreach (var h in Physics.RaycastAll(new Vector3(p.x, tb.max.y + 0.3f, p.z), Vector3.down, tb.size.y + 0.5f))
            if (h.collider.transform.IsChildOf(keyTable)) { top = h.point.y; break; }
        Bounds kb = BoundsOf(key.gameObject);
        key.position += new Vector3(p.x, top + 0.005f, p.z) - new Vector3(kb.center.x, kb.min.y, kb.center.z);
        key.rotation = Quaternion.Euler(0, GameRng.Range(0f, 360f), 0) * key.rotation;
    }

    GameObject MakeKeyObject()
    {
        if (keyModel == null) return MakeKey();
        var root = new GameObject("FrontDoorKey");
        var m = Instantiate(keyModel, root.transform);
        Bounds b = BoundsOf(m);
        // 눕히기: 가장 짧은 축이 위쪽이 되도록
        Vector3 thin = b.size.y <= b.size.x && b.size.y <= b.size.z ? Vector3.up : b.size.x <= b.size.z ? Vector3.right : Vector3.forward;
        m.transform.rotation = Quaternion.FromToRotation(thin, Vector3.up) * m.transform.rotation;
        b = BoundsOf(m);
        m.transform.localScale *= keyLength / Mathf.Max(0.0001f, Mathf.Max(b.size.x, b.size.z));
        b = BoundsOf(m);
        m.transform.position += root.transform.position - b.center;
        foreach (var c in m.GetComponentsInChildren<Collider>()) Destroy(c);
        var col = root.AddComponent<BoxCollider>(); col.size = new Vector3(keyLength * 1.4f, 0.05f, keyLength * 1.4f);
        var pick = root.AddComponent<ItemPickup>();
        pick.itemId = "front_key"; pick.displayName = "Front Door Key"; pick.icon = "Icon_Key";
        root.AddComponent<ItemGlint>();   // 어두운 곳에서도 보이게 은은하게 반짝
        return root;
    }

    // 열쇠는 간단한 도형으로 만듦 (놋쇠색)
    static GameObject MakeKey()
    {
        var root = new GameObject("FrontDoorKey");
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetColor("_BaseColor", new Color(0.72f, 0.55f, 0.22f));
        mat.SetFloat("_Metallic", 0.85f); mat.SetFloat("_Smoothness", 0.55f);
        void Part(PrimitiveType t, Vector3 pos, Vector3 scale, Vector3 euler)
        {
            var g = GameObject.CreatePrimitive(t);
            Object.Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(root.transform, false);
            g.transform.localPosition = pos; g.transform.localScale = scale; g.transform.localEulerAngles = euler;
            g.GetComponent<Renderer>().sharedMaterial = mat;
        }
        Part(PrimitiveType.Cylinder, new Vector3(-0.045f, 0, 0), new Vector3(0.04f, 0.004f, 0.04f), Vector3.zero);   // 손잡이 고리
        Part(PrimitiveType.Cube, new Vector3(0.01f, 0, 0), new Vector3(0.08f, 0.006f, 0.008f), Vector3.zero);        // 몸통
        Part(PrimitiveType.Cube, new Vector3(0.04f, 0, 0.008f), new Vector3(0.008f, 0.006f, 0.014f), Vector3.zero);  // 이빨
        Part(PrimitiveType.Cube, new Vector3(0.028f, 0, 0.006f), new Vector3(0.006f, 0.006f, 0.01f), Vector3.zero);
        var col = root.AddComponent<BoxCollider>(); col.size = new Vector3(0.14f, 0.05f, 0.08f);   // 줍기 쉽게 넉넉히
        var pick = root.AddComponent<ItemPickup>();
        pick.itemId = "front_key"; pick.displayName = "Front Door Key"; pick.icon = "Icon_Key";
        root.AddComponent<ItemGlint>();
        return root;
    }

    void MakeCane(Vector3 surface, Vector3 along, bool real)
    {
        var root = MakeCaneObject(real);
        if (root == null) return;
        root.transform.rotation = Quaternion.FromToRotation(Vector3.right, along);
        Bounds b = BoundsOf(root);
        root.transform.position += surface - new Vector3(b.center.x, b.min.y, b.center.z) + Vector3.up * 0.01f;
    }

    // 긴 축을 오른쪽(+X)으로 눕힌 지팡이. 테스트 콘솔에서 바로 줄 때도 씀
    GameObject MakeCaneObject(bool real)
    {
        if (caneModel == null) return null;
        var root = new GameObject(real ? "Cane_Real" : "Cane_Fake");
        var model = Instantiate(caneModel, root.transform);
        model.transform.localPosition = Vector3.zero;
        Bounds b = BoundsOf(model);
        Vector3 longAxis = b.size.y >= b.size.x && b.size.y >= b.size.z ? Vector3.up : b.size.x >= b.size.z ? Vector3.right : Vector3.forward;
        model.transform.rotation = Quaternion.FromToRotation(longAxis, Vector3.right) * model.transform.rotation;
        b = BoundsOf(model);
        float len = Mathf.Max(b.size.x, b.size.y, b.size.z);
        model.transform.localScale *= caneLength / Mathf.Max(0.01f, len);
        b = BoundsOf(model);
        var col = root.AddComponent<BoxCollider>();
        col.center = root.transform.InverseTransformPoint(b.center);
        col.size = b.size + Vector3.one * 0.06f;
        var pick = root.AddComponent<ItemPickup>();
        pick.itemId = real ? "cane_real" : "cane_fake";
        pick.displayName = "Old Cane";   // 진짜/가짜는 겉으로 구분 안 됨
        pick.icon = "Icon_Cane";
        pick.alertsGrandma = true;
        return root;
    }

    public enum GiveResult { Ok, Missing, Full, Already }

    /// <summary>테스트 콘솔: 집에 있는 물건과 같은 아이템을 플레이어에게 바로 줌.</summary>
    public GiveResult Give(string id)
    {
        if (id == Flashlight.ItemId && Flashlight.Owned) return GiveResult.Already;
        if (id == BearTrap.ItemId && bearTrapPrefab != null) BearTrap.Prefab = bearTrapPrefab;
        if (id == Flashlight.ItemId && FindFirstObjectByType<Flashlight>() == null) gameObject.AddComponent<Flashlight>();

        GameObject go = id switch
        {
            "front_key" => MakeKeyObject(),
            "cane_real" => MakeCaneObject(true),
            "cane_fake" => MakeCaneObject(false),
            "egg" => MakeEgg(),
            "plate" => plateModel != null ? MakePlate() : null,
            "beartrap" => bearTrapPrefab != null ? MakeBearTrapPickup() : null,
            "hammer" => hammerModel != null ? MakeHammer() : null,
            "flashlight" => MakeFlashlight(),
            _ => null
        };
        if (go == null) return GiveResult.Missing;
        var pick = go.GetComponent<ItemPickup>();
        if (pick == null) { Destroy(go); return GiveResult.Missing; }
        pick.alertsGrandma = false;
        if (id == "cane_real") pick.displayName = "Real Cane";
        if (id == "cane_fake") pick.displayName = "Fake Cane";
        pick.PickUp();
        if (go != null) { Destroy(go); return GiveResult.Full; }
        return GiveResult.Ok;
    }

    // 비스듬히 기댄 지팡이 (모델의 +Z 쪽이 손잡이 → 손잡이가 위로)
    void MakeCaneLeaning(Vector3 basePos, Vector3 dir, Vector3 outward, bool real)
    {
        var root = new GameObject(real ? "Cane_Real" : "Cane_Fake");
        var model = Instantiate(caneModel, root.transform);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        Bounds b = BoundsOf(model);
        // 모델의 긴 축(보통 +Z 쪽이 손잡이)을 root 의 +Z(= 기대는 방향, 위쪽)에 맞춤. 거꾸로면 Inspector 에서 flipLeaningCane 체크
        Vector3 la = b.size.z >= b.size.x && b.size.z >= b.size.y ? Vector3.forward : b.size.x >= b.size.y ? Vector3.right : Vector3.up;
        model.transform.localRotation = Quaternion.FromToRotation(flipLeaningCane ? -la : la, Vector3.forward);
        b = BoundsOf(model);
        float len = Mathf.Max(b.size.x, b.size.y, b.size.z);
        model.transform.localScale *= caneLength / Mathf.Max(0.01f, len);
        b = BoundsOf(model);
        model.transform.localPosition = -b.center;   // 지팡이 가운데를 root 위치에
        b = BoundsOf(model);
        Vector3 size = b.size;
        root.transform.SetPositionAndRotation(basePos + dir * (caneLength * 0.5f), Quaternion.LookRotation(dir, outward));
        var col = root.AddComponent<BoxCollider>();
        col.center = Vector3.zero;
        col.size = size + Vector3.one * 0.06f;
        var pick = root.AddComponent<ItemPickup>();
        pick.itemId = real ? "cane_real" : "cane_fake";
        pick.displayName = "Old Cane";
        pick.icon = "Icon_Cane";
        pick.alertsGrandma = true;
    }

    static Bounds BoundsOf(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }
}
