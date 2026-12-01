using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 판자로 막힌 문 (2층 거실). 망치를 손에 들고 E 를 3번 눌러 부숴야 들어갈 수 있음.
///  - 망치 없이 E → "I need a hammer."  (가방에만 있으면 "손에 들어야 해")
///  - 한 번 칠 때마다: 망치 내려치기 → "쿵" 소리 → 판자 하나가 떨어짐 ("우지끈")
///  - 3번째에 마지막 판자가 떨어지면 길이 열림
///  - 치는 소리는 할머니가 들음 (GrandmaAI.HearNoise)
/// 씬에 직접 놓여 있음 (GrandmaHouse/2F_Rooms/Barricade_SittingRoom) — 옮기거나 판자 위치를 바꿔도 됨.
/// </summary>
public class Barricade : MonoBehaviour
{
    public const string HammerId = "hammer";

    public string hitSoundPath = "Audio/freesound_community-doorhit-98828";
    public string breakSoundPath = "Audio/PlankBreak";
    [Range(0f, 1f)] public float hitVolume = 0.8f;
    [Range(0f, 1f)] public float breakVolume = 0.6f;
    [Tooltip("내려친 뒤 판자에 닿는 순간까지 (초) — 1인칭 망치 모션과 맞춤")]
    public float impactDelay = 0.22f;
    [Tooltip("이 거리 안에 할머니가 있으면 치는 소리를 듣고 옴 (m)")]
    public float noiseRadius = 15f;
    [Tooltip("판자 안쪽 방 (망치가 이 안에 숨겨지지 않게)")]
    public Bounds blockedRoom;
    [Tooltip("판자 안쪽 방 가구 이름 앞글자 (예: Y_) — 이 가구 안/위에는 망치가 안 나옴")]
    public string roomPrefix = "";

    Transform[] planks;
    int broken;
    bool busy;
    AudioSource src;
    Collider blocker;
    NavMeshObstacle obstacle;

    public bool IsBroken => planks != null && broken >= planks.Length;
    public int Remaining => planks == null ? 0 : planks.Length - broken;
    public bool Busy => busy;

    /// <summary>[E] 안내 위치</summary>
    /// 처음엔 가운데 판자 → 맨 위 깨면 그다음 가운데(남은 것 중 위) → 그다음 맨 아래 판자
    public Vector3 PromptPosition
    {
        get
        {
            if (planks != null && planks.Length > 0)
            {
                var p = planks[Mathf.Clamp(Mathf.Max(broken, 1), 0, planks.Length - 1)];
                if (p != null && p.parent == transform)
                {
                    var r = p.GetComponent<Renderer>();
                    return (r != null ? r.bounds.center : p.position) + transform.forward * 0.05f;
                }
            }
            return blocker != null ? blocker.bounds.center : transform.position + Vector3.up;
        }
    }

    void Awake()
    {
        var list = new System.Collections.Generic.List<Transform>();
        foreach (Transform t in transform) if (t.name.StartsWith("Plank")) list.Add(t);
        list.Sort((a, b) => b.position.y.CompareTo(a.position.y));   // 위에서부터 떨어짐
        planks = list.ToArray();
        var bt = transform.Find("Blocker");
        if (bt != null) { blocker = bt.GetComponent<Collider>(); obstacle = bt.GetComponent<NavMeshObstacle>(); }

        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 1.5f;
        src.maxDistance = 25f;
    }

    /// <summary>E 를 눌렀을 때 (DoorInteractor 가 호출)</summary>
    public void TryHit()
    {
        if (busy || IsBroken) return;
        var inv = Inventory.EnsureExists();
        bool holding = inv.SelectedItem != null && inv.SelectedItem.id == HammerId;
        if (!holding)
        {
            Inventory.Toast(inv.Has(HammerId) ? "I need to hold the hammer in my hand." : "It's boarded up. I need a hammer.");
            return;
        }
        StartCoroutine(HitRoutine());
    }

    IEnumerator HitRoutine()
    {
        busy = true;
        HeldItem.SwingAll();                       // 망치 내려치는 모션 (1인칭 / 3인칭)
        yield return new WaitForSeconds(impactDelay);

        if (IsBroken) { busy = false; yield break; }   // 그사이 친구가 마지막 판자를 부숨
        Play(hitSoundPath, hitVolume);
        if (GrandmaAI.Instance != null) GrandmaAI.Instance.HearNoise(transform.position, noiseRadius);

        var plank = planks[broken++];
        StartCoroutine(Drop(plank));
        WorldSync.BarricadeHit(this, broken);   // 멀티: 친구 화면에서도 판자가 떨어짐
        yield return new WaitForSeconds(0.12f);
        Play(breakSoundPath, breakVolume);

        if (IsBroken)
        {
            // 길 열기
            if (blocker != null) blocker.enabled = false;
            if (obstacle != null) obstacle.enabled = false;
            Inventory.Toast("The way is open.");
        }
        yield return new WaitForSeconds(0.35f);
        busy = false;
    }

    /// <summary>멀티: 친구가 판자를 부숨 → 내 화면에서도 같은 개수만큼 떨어짐 (소리 포함, 할머니 소리는 방장 쪽이 처리)</summary>
    public void RemoteHit(int count)
    {
        if (planks == null || count <= broken) return;
        StartCoroutine(RemoteRoutine(Mathf.Min(count, planks.Length)));
    }

    IEnumerator RemoteRoutine(int count)
    {
        Play(hitSoundPath, hitVolume);
        while (broken < count) StartCoroutine(Drop(planks[broken++]));
        yield return new WaitForSeconds(0.12f);
        Play(breakSoundPath, breakVolume);
        if (IsBroken)
        {
            if (blocker != null) blocker.enabled = false;
            if (obstacle != null) obstacle.enabled = false;
        }
    }

    // 판자가 못에서 빠져서 바닥으로 떨어짐
    IEnumerator Drop(Transform p)
    {
        ImpactParticles.Burst(ImpactParticles.Kind.Wood, p.position, transform.forward);   // 나무 먼지
        p.SetParent(null, true);
        var rb = p.gameObject.AddComponent<Rigidbody>();
        // 떨어진 판자는 플레이어와 부딪히지 않음 (문틀에 기대 서도 길을 막지 않게)
        var cols = p.GetComponentsInChildren<Collider>();
        foreach (var fpc in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
        {
            var cc = fpc.GetComponent<CharacterController>();
            if (cc != null) foreach (var c in cols) if (c != null) Physics.IgnoreCollision(c, cc, true);
        }
        rb.mass = 3f;
        rb.AddForce(transform.forward * 1.5f + Vector3.up * 0.5f, ForceMode.VelocityChange);
        rb.AddTorque(Random.onUnitSphere * 3f, ForceMode.VelocityChange);
        yield return new WaitForSeconds(4f);
        // 바닥에 멈추면 고정 (계속 굴러다니지 않게)
        if (rb != null) { rb.isKinematic = true; }
    }

    void Play(string path, float vol)
    {
        var clip = Resources.Load<AudioClip>(path);
        if (clip == null) return;
        src.pitch = Random.Range(0.93f, 1.07f);
        src.PlayOneShot(clip, vol);
    }
}
