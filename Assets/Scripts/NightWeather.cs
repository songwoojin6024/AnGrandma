using System.Collections;
using UnityEngine;

/// <summary>
/// 집 밖 날씨 (동적 환경): 밤하늘 + 바람(돌풍) + 가끔 번개 번쩍임.
/// - 밤하늘: NightSky 셰이더 스카이박스 (별이 반짝이고, 번개 때 하늘이 번쩍)
/// - 바람: WindZone 세기를 시간에 따라 바꿔 돌풍처럼 (나무가 흔들림)
/// - 번개: 집 밖(땅·나무)만 비추는 불빛과 하늘이 몇 번 깜빡 (소리 없음)
/// 집 안 조명은 건드리지 않음 (번개 불빛은 "Outdoor" 렌더링 레이어만 비춤). 씬의 Environment/Weather 에 붙어 있음.
/// </summary>
public class NightWeather : MonoBehaviour
{
    public const uint OutdoorLayer = 1u << 2;   // 1층 = 1, 2층 = 2, 집 밖 = 4

    [Header("밤하늘")]
    public Material skyMaterial;

    [Header("바람")]
    public float windBase = 0.35f;
    public float windGust = 0.45f;
    [Tooltip("돌풍이 바뀌는 빠르기")]
    public float gustSpeed = 0.12f;

    [Header("번개")]
    public float minInterval = 14f;
    public float maxInterval = 35f;
    public float flashIntensity = 2.2f;
    public Color flashColor = new Color(0.75f, 0.8f, 1f);

    WindZone wind;
    Light bolt;
    Material sky;
    float extraGust;

    void Start()
    {
        // 밤하늘 (복사본을 써서 번쩍일 때 원본 재질은 안 바뀜)
        if (skyMaterial != null)
        {
            sky = new Material(skyMaterial);
            RenderSettings.skybox = sky;
        }

        // 바람
        wind = GetComponentInChildren<WindZone>();
        if (wind == null)
        {
            var w = new GameObject("WindZone");
            w.transform.SetParent(transform, false);
            w.transform.rotation = Quaternion.Euler(0f, 35f, 0f);
            wind = w.AddComponent<WindZone>();
            wind.mode = WindZoneMode.Directional;
        }
        wind.windTurbulence = 0.4f;
        wind.windPulseMagnitude = 0.5f;
        wind.windPulseFrequency = 0.08f;

        // 집 밖 땅 / 나무는 "Outdoor" 레이어도 받게 (원래 레이어는 그대로 두고 더함)
        foreach (var t in FindObjectsByType<Terrain>(FindObjectsSortMode.None)) t.renderingLayerMask |= OutdoorLayer;
        var trees = GameObject.Find("Environment/Trees");
        if (trees != null) foreach (var r in trees.GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask |= OutdoorLayer;

        // 번개 불빛 (집 밖만 비춤)
        var lgo = new GameObject("LightningLight");
        lgo.transform.SetParent(transform, false);
        lgo.transform.rotation = Quaternion.Euler(55f, -40f, 0f);
        bolt = lgo.AddComponent<Light>();
        bolt.type = LightType.Directional;
        bolt.color = flashColor;
        bolt.intensity = 0f;
        bolt.shadows = LightShadows.None;
        bolt.enabled = false;
        SetLightLayer(bolt, OutdoorLayer);
        var moon = GameObject.Find("Environment/Directional Light");
        if (RenderSettings.sun == null && moon != null) RenderSettings.sun = moon.GetComponent<Light>();   // 주 조명은 그대로

        StartCoroutine(StormLoop());
    }

    void Update()
    {
        if (wind == null) return;
        float n = Mathf.PerlinNoise(Time.time * gustSpeed, 0.37f);   // 천천히 변하는 돌풍
        extraGust = Mathf.MoveTowards(extraGust, 0f, Time.deltaTime * 0.3f);
        wind.windMain = windBase + windGust * n * n + extraGust;
    }

    IEnumerator StormLoop()
    {
        yield return new WaitForSeconds(Random.Range(6f, 12f));
        while (true)
        {
            yield return Strike(Random.Range(0.6f, 1f));
            yield return new WaitForSeconds(Random.Range(minInterval, maxInterval));
        }
    }

    // 번쩍 - 꺼짐 - 더 크게 번쩍 - 서서히 사라짐
    IEnumerator Strike(float strength)
    {
        bolt.enabled = true;
        extraGust = 0.4f;
        float[] pattern = { 0.7f, 0.07f, 0f, 0.06f, 1f, 0.1f, 0.35f, 0.05f };   // (밝기, 시간) 쌍
        for (int i = 0; i < pattern.Length; i += 2) { SetFlash(pattern[i] * strength); yield return new WaitForSeconds(pattern[i + 1]); }
        for (float t = 0f; t < 0.5f; t += Time.deltaTime) { SetFlash(0.35f * strength * (1f - t / 0.5f)); yield return null; }
        SetFlash(0f);
        bolt.enabled = false;

    }

    void SetFlash(float k)
    {
        bolt.intensity = flashIntensity * k;
        if (sky != null) sky.SetFloat("_Flash", k);
    }

    // URP 불빛 렌더링 레이어 지정 (FloorLayer.LightAllFloors 와 같은 방식, 값만 지정)
    static void SetLightLayer(Light l, uint mask)
    {
        l.renderingLayerMask = (int)mask;
        var t = System.Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalLightData, Unity.RenderPipelines.Universal.Runtime");
        if (t == null) return;
        var ad = l.GetComponent(t);
        if (ad == null) ad = l.gameObject.AddComponent(t);
        var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        foreach (var name in new[] { "renderingLayers", "renderingLayerMask", "lightLayerMask" })
        {
            var p = t.GetProperty(name, flags);
            if (p == null || !p.CanWrite) continue;
            object v = null;
            var pt = p.PropertyType;
            if (pt == typeof(uint)) v = mask;
            else if (pt == typeof(int)) v = (int)mask;
            else if (pt.IsEnum) v = System.Enum.ToObject(pt, mask);
            else
            {
                var op = pt.GetMethod("op_Implicit", new[] { typeof(uint) });
                if (op != null && op.ReturnType == pt) v = op.Invoke(null, new object[] { mask });
            }
            if (v == null) continue;
            p.SetValue(ad, v);
            return;
        }
    }
}
