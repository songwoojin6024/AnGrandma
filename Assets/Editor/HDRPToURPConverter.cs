using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class HDRPToURPConverter
{
    const string TargetFolder = "Assets/Scenes/ZNS3D";

    [MenuItem("Tools/Convert HDRP Materials To URP")]
    static void Convert()
    {
        var urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) { Debug.LogError("URP Lit 셰이더를 찾을 수 없음"); return; }

        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { TargetFolder });
        int converted = 0;

        foreach (var guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;
            if (mat.shader != null && mat.shader.name.StartsWith("Universal Render Pipeline")) continue;

            // 셰이더가 깨져 있어도 저장된 값은 남아있으므로 직렬화 데이터에서 읽음
            var so = new SerializedObject(mat);
            var texs = ReadTextures(so);
            var cols = ReadColors(so);
            var flts = ReadFloats(so);

            mat.shader = urpLit;

            // Base color
            Tex(texs, "_BaseColorMap", "_MainTex", out var baseTex, out var scale, out var offset);
            if (baseTex != null)
            {
                mat.SetTexture("_BaseMap", baseTex);
                mat.SetTextureScale("_BaseMap", scale);
                mat.SetTextureOffset("_BaseMap", offset);
            }
            mat.SetColor("_BaseColor", Col(cols, Color.white, "_BaseColor", "_Color"));

            // Normal
            Tex(texs, "_NormalMap", "_BumpMap", out var normal, out _, out _);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", Flt(flts, 1f, "_NormalScale", "_BumpScale"));
                mat.EnableKeyword("_NORMALMAP");
            }

            // Mask map (R=Metallic, G=AO, A=Smoothness) -> URP와 채널 배치가 같음
            Tex(texs, "_MaskMap", null, out var mask, out _, out _);
            if (mask != null)
            {
                mat.SetTexture("_MetallicGlossMap", mask);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetTexture("_OcclusionMap", mask);
                mat.EnableKeyword("_OCCLUSIONMAP");
                mat.SetFloat("_Smoothness", Flt(flts, 1f, "_SmoothnessRemapMax"));
                mat.SetFloat("_Metallic", 1f);
            }
            else
            {
                mat.SetFloat("_Metallic", Flt(flts, 0f, "_Metallic"));
                mat.SetFloat("_Smoothness", Flt(flts, 0.5f, "_Smoothness"));
            }

            // Emission (HDRP의 HDR 값은 너무 밝아서 LDR 값을 우선 사용)
            Tex(texs, "_EmissiveColorMap", "_EmissionMap", out var emiTex, out _, out _);
            Color emi = Col(cols, Color.black, "_EmissiveColorLDR", "_EmissiveColor", "_EmissionColor");
            if (emiTex != null || emi.maxColorComponent > 0.001f)
            {
                if (emiTex != null) mat.SetTexture("_EmissionMap", emiTex);
                mat.SetColor("_EmissionColor", emiTex != null && emi.maxColorComponent < 0.001f ? Color.white : emi);
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }

            // Alpha clip
            if (Flt(flts, 0f, "_AlphaCutoffEnable") > 0.5f)
            {
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", Flt(flts, 0.5f, "_AlphaCutoff"));
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }

            // Transparent
            if (Flt(flts, 0f, "_SurfaceType") > 0.5f)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }

            // Double sided
            if (Flt(flts, 0f, "_DoubleSidedEnable") > 0.5f)
                mat.SetFloat("_Cull", 0f);

            EditorUtility.SetDirty(mat);
            converted++;
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"HDRP -> URP 변환 완료: {converted}개 머티리얼");
    }

    // ---------- 직렬화 데이터 읽기 ----------
    struct TexEntry { public Texture tex; public Vector2 scale, offset; }

    static Dictionary<string, TexEntry> ReadTextures(SerializedObject so)
    {
        var d = new Dictionary<string, TexEntry>();
        var arr = so.FindProperty("m_SavedProperties.m_TexEnvs");
        if (arr == null) return d;
        for (int i = 0; i < arr.arraySize; i++)
        {
            var e = arr.GetArrayElementAtIndex(i);
            d[e.FindPropertyRelative("first").stringValue] = new TexEntry
            {
                tex = e.FindPropertyRelative("second.m_Texture").objectReferenceValue as Texture,
                scale = e.FindPropertyRelative("second.m_Scale").vector2Value,
                offset = e.FindPropertyRelative("second.m_Offset").vector2Value
            };
        }
        return d;
    }

    static Dictionary<string, Color> ReadColors(SerializedObject so)
    {
        var d = new Dictionary<string, Color>();
        var arr = so.FindProperty("m_SavedProperties.m_Colors");
        if (arr == null) return d;
        for (int i = 0; i < arr.arraySize; i++)
        {
            var e = arr.GetArrayElementAtIndex(i);
            d[e.FindPropertyRelative("first").stringValue] = e.FindPropertyRelative("second").colorValue;
        }
        return d;
    }

    static Dictionary<string, float> ReadFloats(SerializedObject so)
    {
        var d = new Dictionary<string, float>();
        var arr = so.FindProperty("m_SavedProperties.m_Floats");
        if (arr == null) return d;
        for (int i = 0; i < arr.arraySize; i++)
        {
            var e = arr.GetArrayElementAtIndex(i);
            d[e.FindPropertyRelative("first").stringValue] = e.FindPropertyRelative("second").floatValue;
        }
        return d;
    }

    static void Tex(Dictionary<string, TexEntry> d, string a, string b, out Texture t, out Vector2 s, out Vector2 o)
    {
        t = null; s = Vector2.one; o = Vector2.zero;
        foreach (var k in new[] { a, b })
        {
            if (k != null && d.TryGetValue(k, out var e) && e.tex != null)
            { t = e.tex; s = e.scale; o = e.offset; return; }
        }
    }

    static Color Col(Dictionary<string, Color> d, Color def, params string[] keys)
    {
        foreach (var k in keys) if (d.TryGetValue(k, out var c)) return c;
        return def;
    }

    static float Flt(Dictionary<string, float> d, float def, params string[] keys)
    {
        foreach (var k in keys) if (d.TryGetValue(k, out var f)) return f;
        return def;
    }
}