using System.Collections;
using UnityEngine;

/// <summary>
/// 곰덫. 랜덤 위치에서 Q 로 줍고, 손에 든 채 R 을 누르면 앞으로 툭 던져서 바닥에 설치.
/// 할머니가 밟으면 "탁!" 닫히면서 신음 소리 + holdTime 초 동안 못 움직임. 한 번 쓰면 끝 (닫힌 채로 남음).
/// 양쪽 턱(JawA / JawB)은 경첩(로컬 X 축)을 중심으로 돌아가며 닫힘.
/// </summary>
public class BearTrap : MonoBehaviour
{
    public const string ItemId = "beartrap";
    /// <summary>던질 때 쓰는 덫 모양 (GameSetup 이 넣어 줌)</summary>
    public static GameObject Prefab;

    public string snapSoundPath = "Audio/freesound_community-bear-trap-103800";
    [Range(0f, 1f)] public float snapVolume = 0.15f;
    [Tooltip("할머니가 못 움직이는 시간 (초)")]
    public float holdTime = 8f;
    [Tooltip("할머니 발이 이 거리 안에 들어오면 닫힘 (m)")]
    public float triggerRadius = 0.35f;
    [Tooltip("닫힐 때 턱이 돌아가는 각도")]
    public float closeAngle = 82f;

    public bool Armed { get; private set; }
    /// <summary>멀티: 두 컴퓨터가 같은 덫을 가리키는 번호</summary>
    [System.NonSerialized] public int netId = -1;
    /// <summary>멀티 참가자 화면: 덫이 닫히는 판정은 방장(진짜 할머니)이 함</summary>
    static bool Passive => PlayerNetSync.Active && Unity.Netcode.NetworkManager.Singleton != null && !Unity.Netcode.NetworkManager.Singleton.IsServer;
    public bool Sprung { get; private set; }

    Transform jawA, jawB;
    Quaternion jawA0, jawB0;
    Vector3 velocity;
    bool flying;
    float flyTime;
    Transform owner;

    void Awake()
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "JawA") jawA = t;
            else if (t.name == "JawB") jawB = t;
        }
        if (jawA != null) jawA0 = jawA.localRotation;
        if (jawB != null) jawB0 = jawB.localRotation;
    }

    /// <summary>start 에서 target(조준점 바닥)에 떨어지도록 던지는 속도 (포물선)</summary>
    public static Vector3 VelocityTo(Vector3 start, Vector3 target)
    {
        Vector3 d = target - start;
        float flat = new Vector2(d.x, d.z).magnitude;
        float t = Mathf.Clamp(0.35f + flat * 0.07f, 0.35f, 0.9f);   // 멀수록 조금 더 오래 날아감
        return d / t + Vector3.up * (0.5f * 9.81f * t);
    }

    /// <summary>손에서 던지기 (velocity 로 포물선을 그리며 날아가서 바닥에 설치)</summary>
    public static BearTrap Throw(Vector3 start, Vector3 velocity, Transform owner)
    {
        if (Prefab == null) return null;
        var go = Instantiate(Prefab);
        go.name = "BearTrap_Placed";
        go.SetActive(true);
        foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
        foreach (var p in go.GetComponentsInChildren<ItemPickup>()) Destroy(p);
        foreach (var g in go.GetComponentsInChildren<ItemGlint>()) Destroy(g);
        Vector3 flat = Vector3.ProjectOnPlane(velocity, Vector3.up);
        if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
        flat.Normalize();
        go.transform.position = start;
        go.transform.rotation = Quaternion.LookRotation(flat, Vector3.up);
        var trap = go.GetComponent<BearTrap>();
        if (trap == null) trap = go.AddComponent<BearTrap>();
        trap.owner = owner;
        trap.velocity = velocity;
        trap.flying = true;
        FloorLayer.Apply(go);
        return trap;
    }

    void Update()
    {
        if (flying) { Fly(); return; }
        if (!Armed || Sprung || Passive) return;
        var g = GrandmaAI.Instance;
        if (g == null || GrandmaAI.GameOver) return;
        Vector3 d = g.transform.position - transform.position;
        if (Mathf.Abs(d.y) > 0.7f) return;
        d.y = 0f;
        if (d.magnitude <= triggerRadius && g.CanBeTrapped) Spring(g);
    }

    void Fly()
    {
        float dt = Time.deltaTime;
        flyTime += dt;
        Vector3 from = transform.position;
        velocity += Vector3.down * 9.81f * dt;
        Vector3 to = from + velocity * dt;
        Vector3 seg = to - from;
        foreach (var h in Physics.RaycastAll(from, seg.normalized, seg.magnitude + 0.05f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (owner != null && h.collider.transform.IsChildOf(owner)) continue;
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.normal.y > 0.6f) { Land(h.point); return; }
            // 벽: 튕겨서 아래로
            velocity = Vector3.Reflect(velocity, h.normal) * 0.3f;
            velocity.y = Mathf.Min(velocity.y, 0f);
            transform.position = h.point + h.normal * 0.05f;
            return;
        }
        transform.position = to;
        // 혹시 못 떨어지면 바로 아래 바닥으로
        if (flyTime > 3f && Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore))
            Land(hit.point);
    }

    void Land(Vector3 point)
    {
        flying = false;
        transform.position = point + Vector3.up * 0.003f;
        var f = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        transform.rotation = Quaternion.LookRotation(f.sqrMagnitude > 0.01f ? f : Vector3.forward, Vector3.up);
        Armed = true;
        PlayOneShot(snapSoundPath, snapVolume * 0.25f, 1.4f);   // 바닥에 떨어지는 작은 쇳소리
        FloorLayer.Apply(gameObject);
    }

    void Spring(GrandmaAI g)
    {
        Sprung = true;
        Armed = false;
        PlayOneShot(snapSoundPath, snapVolume, 1f);
        g.StepOnTrap(transform.position, holdTime);
        StartCoroutine(CloseJaws());
        WorldSync.TrapSprung(this);   // 멀티: 상대 화면에서도 닫힘
    }

    /// <summary>멀티 참가자 화면: 방장 쪽에서 덫이 닫힘 → 소리 + 턱 닫기만</summary>
    public void SpringVisual()
    {
        if (Sprung) return;
        flying = false;
        Sprung = true;
        Armed = false;
        PlayOneShot(snapSoundPath, snapVolume, 1f);
        StartCoroutine(CloseJaws());
    }

    IEnumerator CloseJaws()
    {
        const float time = 0.07f;
        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            SetJaws(t / time);
            yield return null;
        }
        SetJaws(1f);
        // 살짝 튕기는 느낌
        Vector3 p0 = transform.position;
        for (float t = 0f; t < 0.15f; t += Time.deltaTime)
        {
            transform.position = p0 + Vector3.up * Mathf.Sin(t / 0.15f * Mathf.PI) * 0.03f;
            yield return null;
        }
        transform.position = p0;
    }

    void SetJaws(float k)
    {
        float a = closeAngle * k;
        if (jawA != null) jawA.localRotation = jawA0 * Quaternion.AngleAxis(a, Vector3.right);
        if (jawB != null) jawB.localRotation = jawB0 * Quaternion.AngleAxis(-a, Vector3.right);
    }

    void PlayOneShot(string path, float volume, float pitch)
    {
        var clip = Resources.Load<AudioClip>(path);
        if (clip == null) return;
        var go = new GameObject("TrapSound");
        go.transform.position = transform.position;
        var src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = volume;
        src.pitch = pitch;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 2f;
        src.maxDistance = 25f;
        src.Play();
        Destroy(go, clip.length / Mathf.Max(0.1f, pitch) + 0.2f);
    }
}
