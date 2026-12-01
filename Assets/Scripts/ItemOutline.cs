using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 조준한 아이템에만 테두리가 빛남 (셰이더: Resources/Shaders/ItemOutline.shader).
/// DoorInteractor 가 매 프레임 지금 보고 있는 아이템을 알려 주면, 그 아이템 메시를 복사해 테두리 재질로 덧그림.
/// 시선을 돌리거나 주우면 테두리를 지움. (항상 깜빡이는 ItemGlint 와는 별개)
/// </summary>
public static class ItemOutline
{
    static ItemPickup current;
    static readonly List<GameObject> parts = new List<GameObject>();
    static Material mat;

    public static void Show(ItemPickup item)
    {
        if (item == current && (item == null || parts.Count > 0 && parts[0] != null)) return;
        Clear();
        current = item;
        if (item == null || !GetMaterial()) return;

        foreach (var r in item.GetComponentsInChildren<MeshRenderer>())
        {
            if (!r.enabled || r.name == "ItemOutlinePart") continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var go = new GameObject("ItemOutlinePart");
            go.layer = r.gameObject.layer;
            go.transform.SetParent(r.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var or = go.AddComponent<MeshRenderer>();
            var mats = new Material[mf.sharedMesh.subMeshCount];
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            or.sharedMaterials = mats;
            or.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            or.receiveShadows = false;
            or.renderingLayerMask = r.renderingLayerMask;
            parts.Add(go);
        }
    }

    static void Clear()
    {
        foreach (var p in parts) if (p != null) Object.Destroy(p);
        parts.Clear();
        current = null;
    }

    static bool GetMaterial()
    {
        if (mat != null) return true;
        var shader = Resources.Load<Shader>("Shaders/ItemOutline");
        if (shader == null) shader = Shader.Find("AnGrandma/ItemOutline");
        if (shader == null || !shader.isSupported) return false;
        mat = new Material(shader) { name = "ItemOutline" };
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { current = null; parts.Clear(); }
}
