using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 손전등. 주우면 인벤토리 칸에 안 들어가고 왼손에 계속 들고 있음. F 로 켜고 끔. 카메라 왼쪽에 붙은 스포트라이트.
/// GameSetup 이 자동으로 붙이고, 손전등 아이템을 1층 서랍 / 수납장 중 랜덤 한 곳에 숨김.
/// </summary>
public class Flashlight : MonoBehaviour
{
    public const string ItemId = "flashlight";

    [Header("빛")]
    public float range = 25f;
    [Tooltip("밝은 원 바깥까지 포함한 빛 각도")]
    public float spotAngle = 62f;
    [Tooltip("가운데 가장 밝은 부분 각도 (작을수록 가장자리가 부드럽게 퍼짐)")]
    public float innerAngle = 10f;
    public float intensity = 18f;
    [Header("주변으로 번지는 약한 빛 (원 밖이 완전 새까맣지 않게)")]
    public float spillAngle = 120f;
    public float spillIntensity = 2.5f;
    public float spillRange = 12f;
    public Color color = new Color(1f, 0.93f, 0.8f);
    [Tooltip("살짝 흔들리는 빛 (손에 든 느낌)")]
    public float sway = 1.2f;

    Light spot, spill, hideLight;
    bool on, hintShown;
    AudioSource click;

    public static Flashlight Instance { get; private set; }
    /// <summary>손전등을 주웠는지 (ItemPickup 이 켬)</summary>
    public static bool Owned;
    public bool IsOn => on && spot != null && spot.enabled;

    void Awake() { Instance = this; Owned = false; }

    void Update()
    {
        var inv = Inventory.Instance;
        bool has = Owned || (inv != null && inv.Has(ItemId));
        var player = FindFirstObjectByType<FirstPersonController>();
        bool canUse = has && player != null && player.enabled && !GrandmaAI.GameOver;

        if (has && !hintShown) { hintShown = true; Inventory.Toast("[F] Flashlight on / off", 3f); }

        var kb = Keyboard.current;
        if (canUse && kb != null && !PauseMenu.IsPaused && !DevConsole.IsOpen && kb.fKey.wasPressedThisFrame)
        {
            on = !on;
            PlayClick();
        }

        EnsureLight();
        if (spot == null) return;
        // 2층에서 숨어 있으면 바깥이 조금 보이게 (장롱 / 침대 밑에서 아무것도 안 보이지 않게)
        if (hideLight != null)
            hideLight.enabled = player != null && HidingSpot.IsHidden(player) && FloorLayer.MaskAt(player.transform.position.y) == FloorLayer.Layer2F;
        spot.enabled = on && canUse;
        if (spill != null) spill.enabled = spot.enabled;
        if (spot.enabled)
        {
            float t = Time.time;
            spot.transform.localRotation = Quaternion.Euler(Mathf.Sin(t * 1.3f) * sway, Mathf.Sin(t * 0.9f) * sway, 0f);
        }
    }

    void EnsureLight()
    {
        var cam = Camera.main;
        if (cam == null) return;
        if (spot != null && spot.transform.parent == cam.transform) return;
        if (spot != null) Destroy(spot.gameObject);
        var go = new GameObject("FlashlightLight");
        go.transform.SetParent(cam.transform, false);
        // 왼손 쪽, 몸보다 앞에서 나오게 (내 몸/팔 그림자에 빛이 가려지지 않게)
        go.transform.localPosition = new Vector3(-0.15f, -0.08f, 0.35f);
        spot = go.AddComponent<Light>();
        spot.type = LightType.Spot;
        spot.range = range;
        spot.spotAngle = spotAngle;
        spot.innerSpotAngle = innerAngle;   // 가운데만 밝고 바깥으로 갈수록 서서히 어두워짐
        spot.intensity = intensity;
        spot.color = color;
        spot.shadows = LightShadows.Soft;
        spot.shadowNearPlane = 0.1f;
        FloorLayer.LightAllFloors(spot);   // 1층/2층 어디든 비춤 (2층은 1층 불빛이 안 닿게 렌더링 레이어로 분리돼 있음)
        spot.enabled = false;

        // 넓고 약한 빛: 밝은 원 밖도 희미하게 보이게
        var sg = new GameObject("FlashlightSpill");
        sg.transform.SetParent(go.transform, false);
        spill = sg.AddComponent<Light>();
        spill.type = LightType.Spot;
        spill.range = spillRange;
        spill.spotAngle = spillAngle;
        spill.innerSpotAngle = spillAngle * 0.3f;
        spill.intensity = spillIntensity;
        spill.color = color;
        spill.shadows = LightShadows.Soft;
        spill.shadowNearPlane = 0.1f;
        FloorLayer.LightAllFloors(spill);
        spill.enabled = false;

        // 숨었을 때 쓰는 약한 불빛 (그림자 없음 → 장롱 문 너머 방도 희미하게 보임)
        var hg = new GameObject("HideLight");
        hg.transform.SetParent(cam.transform, false);
        hg.transform.localPosition = new Vector3(0f, 0f, 1.2f);   // 눈앞 바깥쪽 (장롱 안쪽 벽이 눈부시지 않게)
        hideLight = hg.AddComponent<Light>();
        hideLight.type = LightType.Point;
        hideLight.range = 5f;
        hideLight.intensity = 0.5f;
        hideLight.color = new Color(0.75f, 0.8f, 1f);   // 살짝 푸른 밤 느낌
        hideLight.shadows = LightShadows.None;
        FloorLayer.LightAllFloors(hideLight);
        hideLight.enabled = false;
    }

    void PlayClick()
    {
        if (click == null)
        {
            click = gameObject.AddComponent<AudioSource>();
            click.playOnAwake = false;
            click.spatialBlend = 0f;
            click.volume = 0.35f;
            click.clip = MakeClick();
        }
        click.pitch = on ? 1.1f : 0.9f;
        click.Play();
    }

    // 짧은 딸깍 소리 (파일 없이 코드로 만듦)
    static AudioClip MakeClick()
    {
        int rate = 44100, n = rate / 25;
        var data = new float[n];
        var rnd = new System.Random(7);
        for (int i = 0; i < n; i++)
        {
            float env = Mathf.Exp(-i / (rate * 0.004f));
            data[i] = ((float)rnd.NextDouble() * 2f - 1f) * env * 0.8f + Mathf.Sin(i * 0.35f) * env * 0.4f;
        }
        var clip = AudioClip.Create("Click", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
