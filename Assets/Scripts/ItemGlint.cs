using UnityEngine;

/// <summary>
/// 아이템이 어두운 곳에서도 보이게 은은하게 반짝임 (작은 빛 + 표면 발광이 천천히 깜빡).
/// 열쇠에 자동으로 붙음. 주우면 아이템과 함께 사라짐.
/// </summary>
public class ItemGlint : MonoBehaviour
{
    public Color color = new Color(1f, 0.78f, 0.4f);
    public float lightRange = 0.4f;
    public float maxIntensity = 0.45f;
    public float emission = 0.25f;
    public float speed = 2.2f;

    Light glow;
    Material[] mats;
    float offset;

    void Start()
    {
        offset = Random.value * 10f;
        var go = new GameObject("Glint");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = Vector3.up * 0.06f;
        glow = go.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = color;
        glow.range = lightRange;
        glow.shadows = LightShadows.None;
        FloorLayer.LightAllFloors(glow);   // 2층에서도 보이게

        var rs = GetComponentsInChildren<Renderer>();
        mats = new Material[0];
        var list = new System.Collections.Generic.List<Material>();
        foreach (var r in rs) foreach (var m in r.materials)
            if (m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); list.Add(m); }
        mats = list.ToArray();
    }

    void Update()
    {
        // 천천히 숨 쉬듯 밝아졌다 어두워짐 + 가끔 반짝
        float t = Time.time * speed + offset;
        float k = 0.35f + 0.65f * Mathf.Pow(Mathf.Sin(t) * 0.5f + 0.5f, 3f);
        glow.intensity = maxIntensity * k;
        foreach (var m in mats) m.SetColor("_EmissionColor", color * emission * k);
    }
}
