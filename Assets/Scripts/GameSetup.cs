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

    void Start()
    {
        Inventory.EnsureExists();
        PlaceKeys();
        PlaceCanes();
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
