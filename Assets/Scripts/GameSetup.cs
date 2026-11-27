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
    public float caneLength = 0.9f;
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
        Inventory.EnsureExists();
        PlaceKeys();
        PlaceCanes();
        if (spawnFlashlight) PlaceFlashlight();
        PlaceEggs();
    }

    // ------------------------------------------------------------------ 달걀
    void PlaceEggs()
    {
        if (eggCount <= 0) return;
        if (eggTable == null)
        {
            var go = GameObject.Find("Kitchen_DiningTable (Model)");
            if (go == null)
                foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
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
                p = c + new Vector3(Random.Range(-rx, rx), 0, Random.Range(-rz, rz));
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
        root.transform.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);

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
        foreach (var d in FindObjectsByType<Drawer>(FindObjectsSortMode.None))
            if (d.transform.position.y < 1.5f) spots.Add((d.PutInside, d.transform));
        foreach (var s in FindObjectsByType<ItemSpot>(FindObjectsSortMode.None))
            if (s.transform.position.y < 1.5f && (keyTable == null || !s.transform.IsChildOf(keyTable))) spots.Add((s.PutInside, s.transform));
        if (spots.Count == 0) { Debug.LogWarning("[GameSetup] 손전등 숨길 곳이 없음"); return; }
        var pick = spots[Random.Range(0, spots.Count)];
        var fl = MakeFlashlight();
        pick.put(fl.transform);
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
        root.transform.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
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
        root.transform.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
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

        // 후보: 서랍 + 냉장고 문 안쪽 같은 자리(ItemSpot)
        var spots = new List<System.Action<Transform>>();
        foreach (var d in FindObjectsByType<Drawer>(FindObjectsSortMode.None)) spots.Add(d.PutInside);
        foreach (var s in FindObjectsByType<ItemSpot>(FindObjectsSortMode.None))
            if (keyTable == null || !s.transform.IsChildOf(keyTable)) spots.Add(s.PutInside);   // 책상 위 자리는 랜덤 후보에서 제외
        spots = spots.OrderBy(_ => Random.value).ToList();
        if (spots.Count == 0) { Debug.LogWarning("[GameSetup] 열쇠를 숨길 곳(서랍 / 냉장고)이 없음"); return; }
        for (int i = 0; i < rest; i++) spots[i % spots.Count](MakeKeyObject().transform);
        Debug.Log($"[GameSetup] 열쇠: 책상 위 {onTable}개 + {spots.Count}곳 중 랜덤 {rest}개");
    }

    void PlaceCanes()
    {
        if (caneModel == null) { Debug.LogWarning("[GameSetup] 지팡이 모델이 비어 있음"); return; }
        // 후보: 침대 위 (매트리스 윗면)
        var spots = new List<(Vector3 pos, Vector3 along)>();
        foreach (var hs in FindObjectsByType<HidingSpot>(FindObjectsSortMode.None))
        {
            if (hs.kind != HidingSpot.Kind.UnderBed) continue;
            var rs = hs.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) continue;
            Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            Vector3 from = new Vector3(b.center.x, b.max.y + 0.5f, b.center.z);
            if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 3f)) spots.Add((hit.point, b.size.x > b.size.z ? Vector3.right : Vector3.forward));
        }
        spots = spots.OrderBy(_ => Random.value).ToList();
        if (spots.Count == 0) { Debug.LogWarning("[GameSetup] 지팡이 놓을 침대가 없음"); return; }
        int realIdx = Random.Range(0, Mathf.Min(2, spots.Count));
        for (int i = 0; i < Mathf.Min(2, spots.Count); i++)
            MakeCane(spots[i].pos, spots[i].along, i == realIdx);
    }

    // 책상 윗면에 나란히 올려놓기 (위에서 아래로 쏴서 실제 윗면 높이를 찾음)
    void PutOnTable(Transform key, int index, int total)
    {
        Bounds tb = BoundsOf(keyTable.gameObject);
        Vector3 along = tb.size.x >= tb.size.z ? Vector3.right : Vector3.forward;
        float span = Mathf.Max(tb.size.x, tb.size.z) * 0.5f;
        float off = total <= 1 ? Random.Range(-0.3f, 0.3f) * span : Mathf.Lerp(-0.25f, 0.25f, index / (float)(total - 1)) * span;
        Vector3 p = tb.center + along * off;
        float top = tb.max.y;
        foreach (var h in Physics.RaycastAll(new Vector3(p.x, tb.max.y + 0.3f, p.z), Vector3.down, tb.size.y + 0.5f))
            if (h.collider.transform.IsChildOf(keyTable)) { top = h.point.y; break; }
        Bounds kb = BoundsOf(key.gameObject);
        key.position += new Vector3(p.x, top + 0.005f, p.z) - new Vector3(kb.center.x, kb.min.y, kb.center.z);
        key.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0) * key.rotation;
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
        var root = new GameObject(real ? "Cane_Real" : "Cane_Fake");
        var model = Instantiate(caneModel, root.transform);
        model.transform.localPosition = Vector3.zero;
        // 눕히기: 가장 긴 축이 along 방향이 되도록
        Bounds b = BoundsOf(model);
        Vector3 longAxis = b.size.y >= b.size.x && b.size.y >= b.size.z ? Vector3.up : b.size.x >= b.size.z ? Vector3.right : Vector3.forward;
        model.transform.rotation = Quaternion.FromToRotation(longAxis, along) * model.transform.rotation;
        b = BoundsOf(model);
        float len = Mathf.Max(b.size.x, b.size.y, b.size.z);
        model.transform.localScale *= caneLength / Mathf.Max(0.01f, len);
        b = BoundsOf(model);
        root.transform.position += surface - new Vector3(b.center.x, b.min.y, b.center.z) + Vector3.up * 0.01f;
        b = BoundsOf(model);
        var col = root.AddComponent<BoxCollider>();
        col.center = root.transform.InverseTransformPoint(b.center);
        col.size = b.size + Vector3.one * 0.06f;
        var pick = root.AddComponent<ItemPickup>();
        pick.itemId = real ? "cane_real" : "cane_fake";
        pick.displayName = "Old Cane";   // 진짜/가짜는 겉으로 구분 안 됨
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
