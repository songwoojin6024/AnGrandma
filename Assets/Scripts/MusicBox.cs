using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 오르골. 테이블 위에 고정으로 놓여 있고 E 로 켬.
///  - 켜면 메인 화면 음악이 오르골 자리에서 흘러나옴 (멀수록 작게)
///  - 할머니가 소리 나는 쪽으로 옴 → 도착하면 2초 동안 서서 끔
///  - 켜져 있는 동안 할머니는 플레이어 발소리를 못 들음 (눈에 보이면 들킴)
///  - playTime 초가 지나면 저절로 꺼짐. 꺼진 뒤 cooldown 초 동안은 다시 못 켬
/// GameSetup 이 1층 서재 책상, 2층 L 방 책상 위에 만들어 둠.
/// </summary>
public class MusicBox : MonoBehaviour
{
    public string clipPath = "Audio/spencer_y.k._-_witchs_dancing_doll";
    [Tooltip("저절로 꺼지기까지 (초)")]
    public float playTime = 15f;
    [Tooltip("꺼진 뒤 다시 켤 수 있을 때까지 (초)")]
    public float cooldown = 20f;
    [Range(0f, 1f)] public float musicVolume = 0.2f;
    [Tooltip("이 거리 밖에선 안 들림 (m)")]
    public float hearDistance = 30f;

    public static readonly List<MusicBox> All = new List<MusicBox>();
    /// <summary>어느 오르골이든 켜져 있으면 true (할머니 귀가 막힘)</summary>
    public static bool AnyPlaying { get { foreach (var m in All) if (m != null && m.IsPlaying) return true; return false; } }

    public bool IsPlaying { get; private set; }
    public bool CanPlay => !IsPlaying && Time.time >= readyTime;

    AudioSource src;
    float endTime, readyTime;
    Transform lid, drum;
    Coroutine fade;

    /// <summary>[E] 안내가 뜰 위치 (오르골 바로 위)</summary>
    public Vector3 PromptPosition
    {
        get
        {
            var rs = GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return transform.position;
            Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            return new Vector3(b.center.x, b.max.y + 0.05f, b.center.z);
        }
    }

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void Awake()
    {
        lid = transform.Find("Lid");
        drum = transform.Find("Drum");
        src = gameObject.AddComponent<AudioSource>();
        src.clip = Resources.Load<AudioClip>(clipPath);
        src.loop = true;
        src.playOnAwake = false;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 1f;
        src.maxDistance = hearDistance;
        src.volume = 0f;
    }

    public void Play()
    {
        if (!CanPlay || src.clip == null) return;
        StartPlaying();
        if (GrandmaAI.Instance != null) GrandmaAI.Instance.HearMusic(this);
        WorldSync.MusicChanged(this, true);   // 멀티: 친구 화면에서도 켜짐
    }

    void StartPlaying()
    {
        IsPlaying = true;
        endTime = Time.time + playTime;
        src.time = 0f;
        src.Play();
        Fade(musicVolume, 0.4f);
    }

    /// <summary>멀티: 친구 쪽에서 켜지거나 꺼짐 (할머니에게 알리는 건 켠 쪽이 이미 함)</summary>
    public void RemoteSet(bool on)
    {
        if (on)
        {
            if (!IsPlaying && src.clip != null) StartPlaying();
            var g = GrandmaAI.Instance;
            if (g != null && !g.IsPuppet) g.HearMusic(this);   // 방장: 친구가 켠 오르골로 할머니가 감
        }
        else TurnOff();
    }

    /// <summary>끄기 (시간이 다 됐거나 할머니가 끔)</summary>
    public void TurnOff()
    {
        if (!IsPlaying) return;
        IsPlaying = false;
        readyTime = Time.time + cooldown;
        Fade(0f, 0.6f);
        WorldSync.MusicChanged(this, false);
    }

    void Fade(float to, float time)
    {
        if (fade != null) StopCoroutine(fade);
        fade = StartCoroutine(FadeRoutine(to, time));
    }

    IEnumerator FadeRoutine(float to, float time)
    {
        float from = src.volume;
        for (float t = 0f; t < time; t += Time.deltaTime) { src.volume = Mathf.Lerp(from, to, t / time); yield return null; }
        src.volume = to;
        if (to <= 0f) src.Stop();
    }

    void Update()
    {
        if (IsPlaying && Time.time >= endTime) TurnOff();
        // 뚜껑: 켜지면 열리고 꺼지면 닫힘, 안의 원통은 돌아감
        if (lid != null)
        {
            float target = IsPlaying ? -70f : 0f;
            var e = lid.localEulerAngles; float x = Mathf.DeltaAngle(0f, e.x);
            lid.localEulerAngles = new Vector3(Mathf.MoveTowards(x, target, 120f * Time.deltaTime), e.y, e.z);
        }
        if (drum != null && IsPlaying) drum.Rotate(Vector3.up, 90f * Time.deltaTime, Space.Self);
    }

    // ------------------------------------------------------------------ 모양
    /// <summary>오르골 모델(old_music_box.glb)로 만들기. 모델이 없으면 간단한 나무 상자</summary>
    public static MusicBox Create(GameObject model, float size = 0.2f)
    {
        if (model == null) return CreateShape();
        var root = new GameObject("MusicBox");
        var m = Instantiate(model, root.transform);
        foreach (var c in m.GetComponentsInChildren<Collider>()) Destroy(c);
        foreach (var a in m.GetComponentsInChildren<Animator>()) Destroy(a);
        // 크기 맞추기 (가장 긴 변 = size) + 바닥을 0 에 맞추기
        Bounds b = WorldBounds(m);
        m.transform.localScale *= size / Mathf.Max(0.0001f, Mathf.Max(b.size.x, b.size.y, b.size.z));
        b = WorldBounds(m);
        m.transform.position += root.transform.position - new Vector3(b.center.x, b.min.y, b.center.z);
        b = WorldBounds(m);
        var col = root.AddComponent<BoxCollider>();
        col.center = root.transform.InverseTransformPoint(b.center);
        col.size = b.size + Vector3.one * 0.04f;   // 바라보기 쉽게 살짝 크게
        return root.AddComponent<MusicBox>();
    }

    static Bounds WorldBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // 모델이 없을 때 쓰는 간단한 나무 상자 (뚜껑이 열리고 원통이 돎)
    static MusicBox CreateShape()
    {
        var root = new GameObject("MusicBox");
        var wood = MakeMat(new Color(0.32f, 0.17f, 0.09f), 0.35f, 0f);
        var brass = MakeMat(new Color(0.78f, 0.6f, 0.25f), 0.7f, 0.9f);
        var velvet = MakeMat(new Color(0.35f, 0.04f, 0.06f), 0.1f, 0f);

        Part(root.transform, "Base", PrimitiveType.Cube, new Vector3(0, 0.04f, 0), new Vector3(0.18f, 0.08f, 0.12f), wood);
        Part(root.transform, "Inside", PrimitiveType.Cube, new Vector3(0, 0.077f, 0), new Vector3(0.16f, 0.006f, 0.10f), velvet);
        var drum = Part(root.transform, "Drum", PrimitiveType.Cylinder, new Vector3(0, 0.09f, 0), new Vector3(0.025f, 0.012f, 0.025f), brass);
        drum.name = "Drum";
        Part(root.transform, "Key", PrimitiveType.Cube, new Vector3(0.1f, 0.04f, 0), new Vector3(0.012f, 0.03f, 0.035f), brass);

        // 뚜껑: 뒤쪽 경첩을 기준으로 열림
        var hinge = new GameObject("Lid").transform;
        hinge.SetParent(root.transform, false);
        hinge.localPosition = new Vector3(0, 0.08f, -0.06f);
        Part(hinge, "LidBoard", PrimitiveType.Cube, new Vector3(0, 0.008f, 0.06f), new Vector3(0.18f, 0.016f, 0.12f), wood);
        Part(hinge, "Mirror", PrimitiveType.Cube, new Vector3(0, -0.001f, 0.06f), new Vector3(0.14f, 0.002f, 0.09f), brass);

        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0, 0.06f, 0);
        col.size = new Vector3(0.22f, 0.12f, 0.16f);   // 바라보기 쉽게 살짝 크게
        return root.AddComponent<MusicBox>();
    }

    static Transform Part(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 size, Material m)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go.transform;
    }

    static Material MakeMat(Color c, float smooth, float metal)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        return m;
    }
}
