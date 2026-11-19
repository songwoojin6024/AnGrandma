using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Tools > Horror Atmosphere > Apply
/// 현재 열린 씬에 공포 분위기(어두운 조명, 주변광 제거, 안개, 포스트 프로세싱)를 한 번에 적용.
/// 값은 아래 상수를 바꿔서 조절하면 됨.
/// </summary>
public static class HorrorAtmosphereSetup
{
    // ---- 조절용 값 ----
    const float LightIntensity   = 0.45f;
    const float LightMaxRange    = 5f;
    static readonly Color LightColor   = new Color(1f, 0.72f, 0.45f);   // 오래된 백열등
    const int   ShadowCasterCount = 4;                                   // 그림자 켤 라이트 수

    static readonly Color AmbientColor = new Color(0.04f, 0.04f, 0.07f);
    const float ReflectionIntensity = 0.2f;

    static readonly Color FogColor = new Color(0.02f, 0.024f, 0.04f);
    const float FogDensity = 0.06f;

    const float PostExposure = -0.5f;
    const float Saturation   = -30f;
    const float Contrast     = 10f;
    const float VignetteIntensity = 0.38f;
    const float FilmGrainIntensity = 0.3f;

    const string ProfilePath = "Assets/Settings/HorrorVolumeProfile.asset";
    const string VolumeName  = "Horror Global Volume (URP)";

    [MenuItem("Tools/Horror Atmosphere/Apply")]
    static void Apply()
    {
        Undo.SetCurrentGroupName("Apply Horror Atmosphere");
        int group = Undo.GetCurrentGroup();

        SetupLights();
        SetupEnvironment();
        DisableOldVolumes();
        SetupVolume();
        EnableCameraPostProcessing();

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Horror Atmosphere] 적용 완료. Ctrl+S로 씬을 저장하세요.");
    }

    static void SetupLights()
    {
        var lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                           .Where(l => l.type == LightType.Point || l.type == LightType.Spot)
                           .ToList();

        // 원래 밝기가 큰 순서로 몇 개만 그림자 유지
        var shadowLights = lights.OrderByDescending(l => l.intensity * l.range)
                                 .Take(ShadowCasterCount).ToHashSet();

        foreach (var l in lights)
        {
            Undo.RecordObject(l, "Horror Light");
            l.intensity = LightIntensity;
            l.range = Mathf.Min(l.range, LightMaxRange);
            l.useColorTemperature = false;
            l.color = LightColor;
            l.shadows = shadowLights.Contains(l) ? LightShadows.Soft : LightShadows.None;
            EditorUtility.SetDirty(l);
        }
        Debug.Log($"[Horror Atmosphere] 라이트 {lights.Count}개 조정 (그림자 {shadowLights.Count}개)");
    }

    static void SetupEnvironment()
    {
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = AmbientColor;
        RenderSettings.reflectionIntensity = ReflectionIntensity;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = FogColor;
        RenderSettings.fogDensity = FogDensity;

        DynamicGI.UpdateEnvironment();
    }

    // HDRP용 볼륨(URP에서 동작 안 함)은 끄기
    static void DisableOldVolumes()
    {
        foreach (var name in new[] { "Global Volume", "Box Volume" })
        {
            var go = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                           .Select(t => t.gameObject)
                           .FirstOrDefault(g => g.name == name);
            if (go != null)
            {
                Undo.RecordObject(go, "Disable HDRP Volume");
                go.SetActive(false);
            }
        }
    }

    static void SetupVolume()
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ProfilePath);
        }

        var ca = GetOrAdd<ColorAdjustments>(profile);
        ca.postExposure.Override(PostExposure);
        ca.saturation.Override(Saturation);
        ca.contrast.Override(Contrast);

        var vg = GetOrAdd<Vignette>(profile);
        vg.intensity.Override(VignetteIntensity);
        vg.smoothness.Override(0.4f);

        var fg = GetOrAdd<FilmGrain>(profile);
        fg.intensity.Override(FilmGrainIntensity);

        var tm = GetOrAdd<Tonemapping>(profile);
        tm.mode.Override(TonemappingMode.ACES);

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        var existing = Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                             .FirstOrDefault(v => v.gameObject.name == VolumeName);
        Volume vol = existing;
        if (vol == null)
        {
            var go = new GameObject(VolumeName);
            Undo.RegisterCreatedObjectUndo(go, "Create Horror Volume");
            vol = go.AddComponent<Volume>();
        }
        vol.isGlobal = true;
        vol.priority = 10;
        vol.sharedProfile = profile;
        vol.gameObject.SetActive(true);
    }

    static T GetOrAdd<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (profile.TryGet<T>(out var c)) return c;
        c = profile.Add<T>(false);
        c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(c, profile);
        return c;
    }

    static void EnableCameraPostProcessing()
    {
        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null) continue;
            Undo.RecordObject(data, "Enable Post Processing");
            data.renderPostProcessing = true;
            EditorUtility.SetDirty(data);
        }
    }
}
