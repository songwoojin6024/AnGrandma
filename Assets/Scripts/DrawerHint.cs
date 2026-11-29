using UnityEngine;

/// <summary>
/// 닫힌 서랍 안에 손전등이 있으면 서랍 틈으로 빛이 살짝 새어 나오게 (앞쪽에 아주 약한 불빛, 천천히 숨쉬듯).
/// 서랍을 열거나 손전등을 집으면 꺼짐. 손전등 자체 밝기는 그대로.
/// GameSetup 이 손전등에 자동으로 붙임.
/// </summary>
public class DrawerHint : MonoBehaviour
{
    public Color color = new Color(1f, 0.82f, 0.55f);
    public float intensity = 0.35f;
    public float range = 0.7f;

    Drawer drawer;
    Light glow;

    void Start()
    {
        drawer = GetComponentInParent<Drawer>();
        if (drawer == null) { enabled = false; return; }
        var go = new GameObject("DrawerHintLight");
        go.transform.SetParent(drawer.transform, false);
        glow = go.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = color;
        glow.range = range;
        glow.shadows = LightShadows.None;
        glow.intensity = 0f;
    }

    void Update()
    {
        if (glow == null) return;
        bool show = drawer != null && !drawer.IsOpen && transform.IsChildOf(drawer.transform);
        if (show)
        {
            Bounds b = drawer.DrawerBounds;
            Vector3 f = drawer.Front;
            float half = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(f.x), 0f, Mathf.Abs(f.z))));
            glow.transform.position = b.center + f * (half + 0.12f);
            glow.intensity = intensity * (0.75f + 0.25f * Mathf.Sin(Time.time * 1.6f));
        }
        glow.enabled = show;
    }

    void OnDestroy() { if (glow != null) Destroy(glow.gameObject); }
}
