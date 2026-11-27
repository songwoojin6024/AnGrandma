using UnityEngine;

/// <summary>
/// 1층 / 2층 렌더링 레이어 나누기. 2층(2층 바닥 위)에 있으면 "2F" 레이어 → 1층 전등 빛을 안 받음.
/// 움직이는 것(플레이어, 할머니, 손에 든 아이템)은 이 컴포넌트를 붙여서 층이 바뀔 때마다 바꿈.
/// 주울 수 있는 아이템은 ItemPickup 이 시작할 때 Apply 로 한 번 맞춤.
/// </summary>
public class FloorLayer : MonoBehaviour
{
    public const uint Layer1F = 1u;
    public const uint Layer2F = 1u << 1;

    static float top = float.NaN;
    /// <summary>2층 바닥 윗면 높이</summary>
    public static float Floor2Top
    {
        get
        {
            if (float.IsNaN(top))
            {
                top = float.MaxValue;
                var f = GameObject.Find("GrandmaHouse/2F_Floor");
                if (f != null)
                {
                    top = float.MinValue;
                    foreach (var r in f.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, r.bounds.max.y);
                }
            }
            return top;
        }
    }

    public static uint MaskAt(float y) => y > Floor2Top - 0.3f ? Layer2F : Layer1F;

    public static void Apply(GameObject go)
    {
        uint m = MaskAt(go.transform.position.y);
        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask = m;
    }

    /// <summary>
    /// 이 불빛이 1층 / 2층 둘 다 비추게 (손전등, 아이템 반짝이, 할머니 얼굴 빛).
    /// URP 는 불빛의 렌더링 레이어를 UniversalAdditionalLightData 에서 읽어서 거기도 같이 바꿈.
    /// </summary>
    public static void LightAllFloors(Light l)
    {
        if (l == null) return;
        l.renderingLayerMask = -1;
        var t = System.Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalLightData, Unity.RenderPipelines.Universal.Runtime");
        if (t == null) { Log("URP 라이트 데이터 타입을 못 찾음"); return; }
        var ad = l.GetComponent(t);
        if (ad == null) ad = l.gameObject.AddComponent(t);
        var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        foreach (var name in new[] { "renderingLayers", "renderingLayerMask", "lightLayerMask" })
        {
            var p = t.GetProperty(name, flags);
            if (p == null || !p.CanWrite) continue;
            var v = AllLayers(p.PropertyType);
            if (v == null) continue;
            p.SetValue(ad, v);
            Log($"불빛 '{l.name}' → 모든 층 ({name}: {p.PropertyType.Name})");
            return;
        }
        foreach (var name in new[] { "m_RenderingLayersMask", "m_RenderingLayers", "m_LightLayerMask" })
        {
            var f = t.GetField(name, flags);
            if (f == null) continue;
            var v = AllLayers(f.FieldType);
            if (v == null) continue;
            f.SetValue(ad, v);
            Log($"불빛 '{l.name}' → 모든 층 ({name}: {f.FieldType.Name})");
            return;
        }
        Log("불빛 레이어 설정 칸을 못 찾음");
    }

    // 타입에 맞는 "모든 레이어" 값
    static object AllLayers(System.Type pt)
    {
        if (pt == typeof(uint)) return uint.MaxValue;
        if (pt == typeof(int)) return -1;
        if (pt.IsEnum)
        {
            var u = System.Enum.GetUnderlyingType(pt);
            return System.Enum.ToObject(pt, u == typeof(uint) ? (object)uint.MaxValue : -1);
        }
        var op = pt.GetMethod("op_Implicit", new[] { typeof(uint) });   // RenderingLayerMask (Unity 6)
        if (op != null && op.ReturnType == pt) return op.Invoke(null, new object[] { uint.MaxValue });
        return null;
    }

    static bool logged;
    static void Log(string msg) { if (logged) return; logged = true; Debug.Log("[FloorLayer] " + msg); }

    Renderer[] rs;
    uint current;
    float nextRefresh;

    void LateUpdate()
    {
        // 자식(손에 든 아이템 등)이 바뀔 수 있어서 가끔 다시 모음
        if (rs == null || Time.time > nextRefresh) { rs = GetComponentsInChildren<Renderer>(true); nextRefresh = Time.time + 1f; current = 0; }
        uint m = MaskAt(transform.position.y);
        if (m == current) return;
        current = m;
        foreach (var r in rs) if (r != null) r.renderingLayerMask = m;
    }

    void OnDestroy() { top = float.NaN; }   // 씬 다시 시작하면 높이 다시 계산
}
