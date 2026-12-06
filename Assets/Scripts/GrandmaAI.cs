using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 할머니 AI (상태 머신)
///   Sleeping  : 흔들의자에서 졸기. 가끔 일어나 순찰. 발소리는 절반 범위로만 들음
///   Patrolling: 집 안을 천천히 돌아다님 (평소 모습, 지팡이 없음). 발소리 + 시야로 감지
///   Returning : 의자로 돌아가 다시 앉음
///   Waking    : 발각! 컷신 (플레이어 조작 정지 -> 할머니 화면 -> 일어나서 포효 + 변신)
///   Chasing   : 화난 모습으로 지팡이 들고 추격
///   Searching : 놓치면 마지막 위치 주변을 뒤짐
///   Attacking : 가까이 오면 지팡이로 내려침 -> 잡힘
/// 다른 스크립트(지팡이 훔치기 등)에서 할머니를 깨우려면 GrandmaAI.Instance.Alert(위치) 호출.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class GrandmaAI : MonoBehaviour
{
    public enum State { Sleeping, Patrolling, Returning, Waking, Chasing, Searching, Attacking, CheckingSpot, ToMusic, ToNoise }
    public static GrandmaAI Instance { get; private set; }

    [Header("참조 (Setup Grandma AI 메뉴가 자동으로 채움)")]
    public Transform seatPoint;          // 의자에 앉는 위치/방향 (파란 화살표 = 앞)
    public GameObject weaponCane;        // 화났을 때만 보이는 지팡이
    public Texture angryTexture;         // 변신 후 텍스처

    [Header("애니메이션 길이 (초)")]
    public float standDuration = 2.5f;
    public float roarDuration = 3f;
    public float attackDuration = 1.6f;
    [Tooltip("무릎 꿇는 동작 길이 (Add Kneel Animation 메뉴가 채움). 0 이면 침대도 그냥 서서 확인")]
    public float kneelDuration = 0f;
    [Tooltip("침대 밑을 들여다보는 시간 (무릎 꿇은 뒤)")]
    public float bedLookTime = 1.2f;

    [Header("잠 / 순찰")]
    public Vector2 sleepTimeRange = new Vector2(25f, 50f);

    [Header("분위기 문구 (비우면 안 뜸)")]
    [Tooltip("의자에서 일어나 순찰을 시작할 때")]
    public string patrolStartMessage = "...흔들의자 소리가 멈췄다.";
    /// <summary>영어일 때 쓰는 문장 (위 두 칸은 한국어일 때)</summary>
    public const string PatrolStartMessageEn = "...The rocking chair has stopped creaking.";
    public const string SitDownMessageEn = "Creak... The rocking chair starts moving again.";
    [Tooltip("순찰을 마치고 다시 의자에 앉을 때")]
    public string sitDownMessage = "삐걱... 흔들의자가 다시 움직인다.";

    [Tooltip("잡혔을 때 CAUGHT! 를 보여주는 시간(초). 그 다음 GAME OVER 화면")]
    public float caughtShowTime = 2.5f;

    [Tooltip("웅크리고(Ctrl) 움직일 때 발소리가 들리는 거리 (m). 아주 가까이 와야만 들림")]
    public float crouchNoise = 0.8f;
    public int patrolPointCount = 4;
    public float calmSpeed = 0.9f;

    [Header("추격")]
    public float searchSpeed = 2.5f;
    public float chaseSpeed = 3.4f;
    public float attackRange = 1.3f;
    public float searchTime = 8f;

    [Header("테스트")]
    [Tooltip("테스트용: 할머니가 아무것도 안 하고 그 자리에 가만히 있음 (안 깨고, 안 쫓아옴). 다 만들면 끄기")]
    public bool testIdle = true;

    [Header("감지")]
    public float runNoise = 12f;
    public float walkNoise = 8f;
    public float slowNoise = 1.5f;
    [Tooltip("벽 너머 소리는 이만큼 줄어듦")]
    public float wallDamping = 0.5f;
    [Tooltip("화났을 때 뛰는 소리가 벽 너머로 들리는 거리 (m). 다른 소리는 Wall Damping 비율")]
    public float runWallNoise = 8f;
    [Tooltip("자고 있을 때 듣는 범위 배율")]
    public float sleepHearing = 0.5f;
    public float viewDistance = 12f;
    public float viewAngle = 55f;
    [Tooltip("이 시간(초) 이상 계속 뛰면 집 어디서든 바로 들킴 (화나기 전/후 모두)")]
    public float runAlertTime = 2f;

    [Header("숨는 곳 수색 (화난 상태)")]
    [Tooltip("수색 중 한 지점에 도착할 때마다 근처 장롱/침대를 열어볼 확률")]
    [Range(0f, 1f)] public float hideCheckChance = 0.5f;
    public float hideCheckRadius = 7f;
    public float hideCheckTime = 1.6f;

    [Header("화난 순찰 (방 골고루)")]
    [Tooltip("집을 이 크기(m) 칸으로 나눠서, 아직 안 간 칸부터 돌아다님. 다 돌면 랜덤")]
    public float sweepCellSize = 4f;
    [Tooltip("이 거리(m) 안으로 지나가면 그 칸은 '가 봤음'")]
    public float sweepVisitRadius = 2f;

    public State Current { get; private set; } = State.Waking;   // Start 에서 잠들기 전까지는 아무것도 안 함
    /// <summary>방금 전(0.5초 안)에 플레이어를 눈으로 봤는지 (심장소리용)</summary>
    public bool SeesPlayer => Time.time - lastSeenTime < 0.5f;

    /// <summary>탈출했거나 잡혀서 게임이 끝났는지. true 면 할머니는 멈추고 더 공격 안 함.</summary>
    public static bool GameOver { get; private set; }

    /// <summary>탈출 성공 등으로 게임을 끝낼 때 호출 → 할머니 그 자리에 멈춤</summary>
    public static void EndGame()
    {
        GameOver = true;
        if (Instance != null) Instance.Freeze();
    }

    void Freeze()
    {
        StopAllCoroutines();
        if (agent != null && agent.enabled) { agent.isStopped = true; agent.velocity = Vector3.zero; }
        if (anim != null) anim.SetFloat(SpeedHash, 0f);
    }

#if UNITY_EDITOR
    // 에디터에서 할머니에 심장소리(Heartbeat) 컴포넌트를 자동으로 붙여서 Inspector 에서 값 조절 가능하게
    void OnValidate()
    {
        if (Application.isPlaying || GetComponent<Heartbeat>() != null) return;
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this == null || GetComponent<Heartbeat>() != null) return;
            if (UnityEditor.PrefabUtility.IsPartOfPrefabAsset(this)) return;
            UnityEditor.Undo.AddComponent<Heartbeat>(gameObject);
        };
    }
#endif
    public bool IsAngry { get; private set; }

    NavMeshAgent agent;
    Animator anim;
    Transform head;
    float timer;
    Vector3 lastKnown;
    float rushEnd;
    bool rushing;   // 놓친 직후(또는 소리 듣고) 마지막 위치까지 추격 속도로 달려가는 중
    bool areaSearch;     // 진짜 지팡이 범위 / 놓은 자리 찾기: 뛰지 않고 걸어가서, 넓은 범위를 뒤짐
    float areaRadius = 4f;
    readonly Queue<Vector3> patrolQueue = new Queue<Vector3>();
    Light eyeLight;
    static readonly int SpeedHash = Animator.StringToHash("Speed");

    void Awake()
    {
        Instance = this;
        GameOver = false;
        if (GetComponent<Heartbeat>() == null) gameObject.AddComponent<Heartbeat>();   // 심장소리
        if (GetComponent<Footsteps>() == null) gameObject.AddComponent<Footsteps>();   // 발소리
        if (GetComponent<AmbientDrone>() == null) gameObject.AddComponent<AmbientDrone>();   // 화나기 전 배경 소리
        if (GetComponent<GrandmaBody>() == null) gameObject.AddComponent<GrandmaBody>();     // 플레이어가 할머니 몸을 통과하지 못하게
        if (GetComponent<FloorLayer>() == null) gameObject.AddComponent<FloorLayer>();   // 2층에선 1층 전등 빛 안 받게
        agent = GetComponent<NavMeshAgent>();
        anim = GetComponentInChildren<Animator>();
        anim.applyRootMotion = false;
        head = anim.GetBoneTransform(HumanBodyBones.Head);
        agent.enabled = false;
        if (weaponCane != null) weaponCane.SetActive(false);

        // 얼굴 앞쪽에서 은은하게 비추는 붉은 빛 (머리 안에 두면 얼굴이 속에서 빛나 보여서 앞에 둠)
        eyeLight = new GameObject("FaceGlow").AddComponent<Light>();
        eyeLight.type = LightType.Point;
        eyeLight.color = new Color(1f, 0.15f, 0.1f);
        eyeLight.range = 1.2f;
        eyeLight.intensity = 0.8f;
        eyeLight.shadows = LightShadows.None;
        FloorLayer.LightAllFloors(eyeLight);   // 2층에서도 얼굴 빛 보이게
        eyeLight.transform.SetParent(transform, false);
        eyeLight.enabled = false;

        // 화나기 전(기본) 모습 기억 → 엔딩에서 되돌리기용
        calmScale = transform.localScale;
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>())
            foreach (var m in r.materials)
                calmLook.Add((m, m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null,
                                 m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null));
    }

    Vector3 calmScale;
    readonly List<(Material mat, Texture baseMap, Texture mainTex)> calmLook = new List<(Material, Texture, Texture)>();
    readonly Dictionary<Light, Color> calmLightColors = new Dictionary<Light, Color>();

    /// <summary>화나기 전 기본 모습으로 되돌림 (텍스처, 빨간 눈, 크기, 집 조명 색)</summary>
    void RevertToCalm()
    {
        IsAngry = false;
        eyeLight.enabled = false;
        foreach (var (m, baseMap, mainTex) in calmLook)
        {
            if (m == null) continue;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", baseMap);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", mainTex);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
            m.DisableKeyword("_EMISSION");
        }
        transform.localScale = calmScale;
        foreach (var kv in calmLightColors) if (kv.Key != null) { kv.Key.color = kv.Value; kv.Key.enabled = true; }
    }

    void Start()
    {
        EnterSleep();
    }

    // ------------------------------------------------------------------ 멀티플레이
    /// <summary>멀티 참가자 화면의 할머니: 스스로 생각하지 않고 방장이 보내는 위치 / 동작만 따라감</summary>
    public bool IsPuppet { get; private set; }

    public void BecomePuppet()
    {
        IsPuppet = true;
        StopAllCoroutines();
        if (agent != null) agent.enabled = false;
    }

    /// <summary>참가자 화면: 방장 할머니가 화났는지에 맞춰 모습 변경</summary>
    public void SetAngryLook(bool angry)
    {
        if (angry == IsAngry) return;
        if (angry) TransformToAngry(); else RevertToCalm();
    }

    /// <summary>참가자 화면: 방장 할머니가 나(참가자)를 잡음</summary>
    public void CaughtByHost() => Caught();

    /// <summary>참가자 화면: 방장 할머니가 깨어나는 컷신을 똑같이 보여 줌 (할머니 동작은 방장이 보내는 대로)</summary>
    public void PlayWakeCutscene(bool seated)
    {
        if (!IsPuppet) return;
        StartCoroutine(PuppetWakeCutscene(seated));
    }

    IEnumerator PuppetWakeCutscene(bool seated)
    {
        var players = FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None);
        foreach (var p in players) p.enabled = false;
        var camGo = new GameObject("CutsceneCamera");
        var cam = camGo.AddComponent<Camera>();
        cam.depth = 50;
        cam.nearClipPlane = 0.05f;
        var urp = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        urp.renderPostProcessing = true;
        var houseLights = FlickerLights(true);
        float standTime = seated ? standDuration : 0f;
        float total = standTime + roarDuration;
        for (float t = 0f; t < total; t += Time.deltaTime)
        {
            bool standing = t < standTime;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 camPos = transform.position + fwd * (standing ? 1.8f : 2.8f) + Vector3.up * (standing ? 1.2f : 1.5f);
            if (!standing)
            {
                float r = t - standTime;
                float shake = Mathf.Sin(r * 40f) * 0.03f * (1f - r / roarDuration);
                camPos += cam.transform.right * shake + Vector3.up * shake;
            }
            cam.transform.position = camPos;
            cam.transform.LookAt(head != null ? head.position : transform.position + Vector3.up * 1.3f);
            yield return null;
        }
        foreach (var l in houseLights) l.color = new Color(1f, 0.75f, 0.65f);
        Destroy(camGo);
        foreach (var p in players) if (p != null && !p.IsDead && !HidingSpot.IsHidden(p)) p.enabled = true;
    }

    /// <summary>방금 DetectPlayer 가 찾은 대상이 상대(원격) 플레이어인지 (방장 화면)</summary>
    bool detectedRemote;

    void LateUpdate()
    {
        LateUpdateRunTimes();
        if (eyeLight.enabled && head != null)
            eyeLight.transform.position = head.position + transform.forward * 0.45f + Vector3.down * 0.1f;
    }

    bool wasFrozen;

    // ------------------------------------------------------------------ 달걀 맞음
    [Header("달걀")]
    [Tooltip("얼굴에 달걀 맞으면 멈춰 있는 시간 (초)")]
    public float eggStunTime = 3.5f;
    [Tooltip("얼굴에 맞았을 때 신음 소리 (Resources 안 경로)")]
    public string hurtSoundPath = "Audio/GrandmaHurt";
    [Range(0f, 1f)] public float hurtVolume = 0.9f;
    AudioSource hurtSrc;
    float stunUntil;
    public bool IsStunned => stunUntil > 0f;
    public Transform Head => head;

    /// <summary>
    /// 달걀에 맞았을 때 (EggProjectile 이 호출).
    /// 얼굴: 걷거나 쫓는 중이면 잠깐 멈춤(얼굴 잡고 아파함) → 그 뒤 던진 곳으로 달려옴.
    /// 몸 / 앉아 있을 때: 멈추지 않고 던진 곳을 알아챔.
    /// </summary>
    public void HitByEgg(bool headHit, Vector3 thrownFrom)
    {
        if (IsPuppet) { if (headHit) PlayHurt(); GrandmaNetwork.Instance?.Forward(GrandmaNetwork.Ev.Egg, thrownFrom, 0f, headHit); return; }   // 멀티 참가자: 방장 할머니에게 전달
        if (GameOver) return;
        lastKnown = thrownFrom;
        if (headHit) PlayHurt();   // 얼굴에 맞으면 항상 신음 소리 (맞혔다는 걸 알 수 있게)
        if (testIdle) return;
        // 걷기 / 추격 / 찾기 / 숨는 곳 확인 중이면 멈춤 (앉아 있거나, 화내는 연출 / 공격 중엔 멈추지 않고 알아채기만)
        bool walking = agent.enabled && (Current == State.Patrolling || Current == State.Returning ||
                                         Current == State.Chasing || Current == State.Searching || Current == State.CheckingSpot);
        if (headHit && walking)
        {
            if (Current == State.CheckingSpot) { EndCheck(); Current = State.Searching; }
            stunUntil = Time.time + eggStunTime;
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            anim.SetFloat(SpeedHash, 0f);
            int hitState = Animator.StringToHash("HeadHit");   // 얼굴 잡는 애니메이션이 있으면 재생
            if (anim.HasState(0, hitState)) anim.CrossFadeInFixedTime(hitState, 0.1f);
            return;
        }
        Alert(thrownFrom);
    }

    /// <summary>곰덫이 닫힐 수 있는 상태 (걸어 다니는 중일 때만, 앉아 있을 땐 X)</summary>
    public bool CanBeTrapped => IsPuppet ? (!GameOver && GrandmaNetwork.Instance != null && GrandmaNetwork.Instance.HostCanBeTrapped)
        : !GameOver && agent.enabled && stunUntil <= 0f && Current != State.Sleeping && Current != State.Waking && Current != State.Attacking;

    /// <summary>곰덫을 밟음 (BearTrap 이 호출): 달걀 얼굴 맞았을 때 신음 소리 + time 초 동안 못 움직임</summary>
    public void StepOnTrap(Vector3 trapPos, float time)
    {
        if (IsPuppet) { PlayHurt(); GrandmaNetwork.Instance?.Forward(GrandmaNetwork.Ev.Trap, trapPos, time, false); return; }   // 멀티 참가자: 방장 할머니에게 전달
        if (GameOver) return;
        PlayHurt();
        if (testIdle || !agent.enabled) return;
        if (Current == State.CheckingSpot) { EndCheck(); Current = State.Searching; }
        stunUntil = Time.time + time;
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
        agent.Warp(new Vector3(trapPos.x, transform.position.y, trapPos.z));   // 발이 덫 안에
        anim.SetFloat(SpeedHash, 0f);
        int hitState = Animator.StringToHash("HeadHit");
        if (anim.HasState(0, hitState)) anim.CrossFadeInFixedTime(hitState, 0.1f);
    }

    void PlayHurt()
    {
        if (hurtSrc == null)
        {
            var clip = Resources.Load<AudioClip>(hurtSoundPath);
            if (clip == null) return;
            var go = new GameObject("HurtVoice");
            go.transform.SetParent(head != null ? head : transform, false);
            hurtSrc = go.AddComponent<AudioSource>();
            hurtSrc.clip = clip;
            hurtSrc.playOnAwake = false;
            hurtSrc.spatialBlend = 1f;   // 할머니 위치에서 들림
            hurtSrc.rolloffMode = AudioRolloffMode.Linear;
            hurtSrc.minDistance = 2f;
            hurtSrc.maxDistance = 25f;
        }
        hurtSrc.pitch = Random.Range(0.93f, 1.05f);
        hurtSrc.PlayOneShot(hurtSrc.clip, hurtVolume);
    }

    // ------------------------------------------------------------------ 오르골
    [Header("오르골")]
    [Tooltip("화나기 전 오르골 쪽으로 걸어가는 속도")]
    public float musicWalkSpeed = 1.3f;
    [Tooltip("오르골 끄는 데 걸리는 시간 (초)")]
    public float musicTurnOffTime = 2f;
    MusicBox musicTarget;
    bool musicTurningOff;
    float musicTimer, musicGiveUp;

    /// <summary>
    /// 큰 소리 (판자 부수는 소리 등). radius 안이면: 화나기 전엔 알아채서 화냄, 화난 상태면 그 자리로 달려감.
    /// 쫓는 중 / 공격 중 / 멈춰 있을 땐 무시
    /// </summary>
    public void HearNoise(Vector3 pos, float radius)
    {
        if (IsPuppet) { GrandmaNetwork.Instance?.Forward(GrandmaNetwork.Ev.Noise, pos, radius, false); return; }   // 멀티 참가자: 방장 할머니에게 전달
        if (testIdle) return;
        if (GameOver || IsStunned) return;
        if (Current == State.Chasing || Current == State.Attacking || Current == State.Waking) return;
        if ((transform.position - pos).sqrMagnitude > radius * radius) return;
        if (!IsAngry || Current == State.Sleeping) { Alert(pos); return; }
        if (Current == State.CheckingSpot) EndCheck();
        lastKnown = pos;
        areaSearch = false;
        Current = State.Searching;
        timer = searchTime;
        rushing = true;
        rushEnd = Time.time + 10f;
        agent.isStopped = false;
        agent.speed = chaseSpeed;
        ResetSweep();
        agent.SetDestination(pos);
    }

    /// <summary>오르골이 켜졌을 때 (MusicBox 가 호출). 쫓는 중 / 공격 중 / 멈춰 있을 땐 무시</summary>
    /// <summary>
    /// 진짜 지팡이 (CaneTracker 가 호출): center 를 중심으로 radius 안을 찾으러 옴.
    /// 뛰지 않고 걸어옴 (searchSpeed). 화난 뒤에만 / 쫓는 중·공격 중·멈춰 있을 땐 무시.
    /// </summary>
    public void SearchArea(Vector3 center, float radius)
    {
        if (IsPuppet) { GrandmaNetwork.Instance?.Forward(GrandmaNetwork.Ev.Search, center, radius, false); return; }   // 멀티 참가자: 방장 할머니에게 전달
        if (testIdle) return;
        if (GameOver || IsStunned || !IsAngry) return;
        if (Current == State.Chasing || Current == State.Attacking || Current == State.Waking || Current == State.Sleeping) return;
        if (Current == State.CheckingSpot) EndCheck();
        if (NavMesh.SamplePosition(center, out NavMeshHit hit, 3f, NavMesh.AllAreas)) center = hit.position;
        lastKnown = center;
        areaSearch = true;
        areaRadius = Mathf.Max(1f, radius);
        Current = State.Searching;
        timer = searchTime + radius;   // 범위가 넓을수록 조금 더 오래 뒤짐
        rushing = true;
        rushEnd = Time.time + 15f;
        agent.isStopped = false;
        agent.speed = searchSpeed;
        ResetSweep();
        agent.SetDestination(RandomPointNear(center, areaRadius * 0.5f));
    }

    // ------------------------------------------------------------------ 접시 깨지는 소리
    [Header("접시 깨지는 소리")]
    [Tooltip("깨진 곳으로 가는 동안 시야 거리 배율 (작을수록 덜 보임)")]
    [Range(0.2f, 1f)] public float noiseViewScale = 0.6f;
    [Tooltip("깨진 접시 치우는 시간 (초)")]
    public float noiseCleanTime = 3f;
    [Tooltip("치운 뒤 그 근처를 둘러보는 지점 수 / 반경 (m)")]
    public int noisePatrolPoints = 3;
    public float noisePatrolRadius = 5f;

    Vector3 noisePos;
    bool noiseCleaning;
    float noiseTimer, noiseGiveUp;

    /// <summary>
    /// 접시가 깨짐 (PlateProjectile 이 호출).
    /// 화나기 전 / 자는 중: 일어나서 천천히 가서 → 깨진 조각 치우고 → 그 근처 순찰 → 다시 의자로 가서 잠.
    /// 화난 뒤: 그 자리로 달려가서 찾음.
    /// </summary>
    public void HearPlate(Vector3 pos, float radius)
    {
        if (IsPuppet) { GrandmaNetwork.Instance?.Forward(GrandmaNetwork.Ev.Plate, pos, radius, false); return; }   // 멀티 참가자: 방장 할머니에게 전달
        if (testIdle) return;
        if (GameOver || IsStunned) return;
        if (Current == State.Chasing || Current == State.Attacking || Current == State.Waking) return;
        if ((transform.position - pos).sqrMagnitude > radius * radius) return;
        if (IsAngry && Current != State.Sleeping) { HearNoise(pos, radius); return; }
        if (Current == State.Sleeping) { StartCoroutine(StandUpThen(() => GoToNoise(pos))); return; }
        if (Current == State.CheckingSpot) EndCheck();
        GoToNoise(pos);
    }

    void GoToNoise(Vector3 pos)
    {
        FindHomeDoors();
        noisePos = pos;
        if (NavMesh.SamplePosition(pos, out NavMeshHit hit, 2f, NavMesh.AllAreas)) noisePos = hit.position;
        noiseCleaning = false;
        noiseGiveUp = Time.time + 40f;
        Current = State.ToNoise;
        agent.isStopped = false;
        agent.speed = musicWalkSpeed;
        agent.SetDestination(noisePos);
    }

    void UpdateToNoise()
    {
        // 가는 동안: 시야는 좁게 (소리 난 쪽에 정신 팔림), 발소리는 그대로 들음
        if (DetectPlayer(1f, true, out Vector3 pos, false, noiseViewScale)) { Alert(pos); return; }
        if (Time.time > noiseGiveUp) { BeginNoisePatrol(); return; }

        if (noiseCleaning)
        {
            agent.isStopped = true;
            anim.SetFloat(SpeedHash, 0f, 0.1f, Time.deltaTime);
            noiseTimer -= Time.deltaTime;
            if (noiseTimer <= 0f)
            {
                foreach (var sh in FindObjectsByType<PlateShard>(FindObjectsSortMode.None))   // 깨진 조각 치우기
                    if ((sh.transform.position - noisePos).sqrMagnitude < 9f) Destroy(sh.gameObject);
                BeginNoisePatrol();
            }
            return;
        }

        Vector3 flat = noisePos - transform.position; flat.y = 0f;
        bool arrived = flat.magnitude < 1.0f || (!agent.pathPending && agent.remainingDistance < 0.5f);
        if (!arrived) return;
        noiseCleaning = true;
        noiseTimer = noiseCleanTime;
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
    }

    void BeginNoisePatrol()
    {
        noiseCleaning = false;
        agent.isStopped = false;
        Current = State.Patrolling;   // 다 돌면 의자로 돌아가서 잠 (NextPatrolPoint → Returning)
        patrolQueue.Clear();
        for (int i = 0; i < noisePatrolPoints; i++) patrolQueue.Enqueue(RandomPointNear(noisePos, noisePatrolRadius));
        agent.speed = calmSpeed;
        NextPatrolPoint();
    }

    public void HearMusic(MusicBox box)
    {
        if (IsPuppet) { if (box != null) GrandmaNetwork.Instance?.Forward(GrandmaNetwork.Ev.Music, box.transform.position, 0f, false); return; }   // 멀티 참가자: 방장 할머니에게 전달
        if (testIdle) return;
        if (GameOver || box == null || IsStunned) return;
        if (Current == State.Chasing || Current == State.Attacking || Current == State.Waking) return;
        if (Current == State.Sleeping) { StartCoroutine(StandUpThen(() => GoToMusic(box))); return; }   // 의자에서 일어나서 감
        if (Current == State.CheckingSpot) EndCheck();
        GoToMusic(box);
    }

    void GoToMusic(MusicBox box)
    {
        FindHomeDoors();
        musicTarget = box;
        musicTurningOff = false;
        musicGiveUp = Time.time + 40f;
        Current = State.ToMusic;
        agent.isStopped = false;
        agent.speed = IsAngry ? searchSpeed : musicWalkSpeed;   // 화났으면 빠르게, 아니면 궁금해하며 걸어감
        Vector3 target = box.transform.position;
        if (NavMesh.SamplePosition(target, out NavMeshHit hit, 2f, NavMesh.AllAreas)) target = hit.position;
        agent.SetDestination(target);
    }

    void UpdateToMusic()
    {
        // 가는 길에 플레이어가 보이면 (발소리는 음악 때문에 안 들림)
        if (DetectPlayer(1f, true, out Vector3 pos))
        {
            musicTarget = null;
            if (IsAngry) { lastKnown = pos; Current = State.Chasing; } else Alert(pos);
            return;
        }
        if (musicTarget == null || Time.time > musicGiveUp) { FinishMusic(); return; }

        if (musicTurningOff)
        {
            agent.isStopped = true;
            Vector3 d = musicTarget.transform.position - transform.position; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), Time.deltaTime * 6f);
            musicTimer -= Time.deltaTime;
            if (musicTimer <= 0f) { musicTarget.TurnOff(); FinishMusic(); }
            return;
        }

        Vector3 flat = musicTarget.transform.position - transform.position; flat.y = 0f;
        bool arrived = flat.magnitude < 1.3f || (!agent.pathPending && agent.remainingDistance < 0.6f);
        if (!arrived) return;
        if (musicTarget.IsPlaying) { musicTurningOff = true; musicTimer = musicTurnOffTime; agent.isStopped = true; }   // 서서 2초 동안 끔
        else FinishMusic();   // 이미 저절로 꺼졌으면 바로 다음 행동
    }

    void FinishMusic()
    {
        musicTarget = null;
        musicTurningOff = false;
        agent.isStopped = false;
        if (IsAngry)
        {
            // 화난 상태: 오르골 주변을 찾음
            Current = State.Searching;
            timer = searchTime;
            rushing = false;
            agent.speed = searchSpeed;
            lastKnown = transform.position;
            ResetSweep();
        }
        else BeginPatrol();   // 화나기 전: 다시 순찰
    }

    // 멈춤이 끝나면: 화나기 전이면 화내고, 화난 상태면 던진 곳으로 달려감
    bool UpdateStun()
    {
        if (stunUntil <= 0f) return false;
        if (Time.time < stunUntil)
        {
            agent.isStopped = true;
            anim.SetFloat(SpeedHash, 0f, 0.1f, Time.deltaTime);
            return true;
        }
        stunUntil = 0f;
        agent.isStopped = false;
        if (anim.HasState(0, Animator.StringToHash("HeadHit"))) anim.CrossFadeInFixedTime("Locomotion", 0.25f);
        if (!IsAngry) { Alert(lastKnown); return true; }
        areaSearch = false;
        Current = State.Searching;
        timer = searchTime;
        rushing = true;
        rushEnd = Time.time + 10f;
        agent.speed = chaseSpeed;
        agent.SetDestination(lastKnown);
        return true;
    }
    bool endingActive;   // 탈출 엔딩 연출 중 (Update 가 걷기를 막지 않게)

    // ------------------------------------------------------------------ 탈출 엔딩 (EscapeEnding 이 사용)
    /// <summary>
    /// 엔딩에서 할머니가 걸어 들어올 시작 위치: preferred(카메라 뒤쪽) 근처에서
    /// 의자까지 걸어갈 수 있는 곳 → 카메라에 등을 보인 채로 의자 쪽으로 걸어감
    /// </summary>
    public Vector3 EndingStartPoint(Vector3 preferred, Vector3 sideDir)
    {
        Vector3 approach = SeatApproach();
        var path = new NavMeshPath();
        foreach (float toward in new[] { 0f, 0.15f, 0.3f, 0.45f })
        foreach (float sideOff in new[] { 0f, 0.6f, -0.6f, 1.2f, -1.2f })
        {
            Vector3 p = Vector3.Lerp(preferred, approach, toward) + sideDir * sideOff;
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 0.8f, NavMesh.AllAreas) || !IsInsideHouse(hit.position)) continue;
            if (Vector3.Distance(hit.position, approach) < 1.8f) continue;
            if (!NavMesh.CalculatePath(hit.position, approach, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            float len = 0f;
            for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            if (len < 7f) return hit.position;
        }
        Vector3 f = approach + Vector3.ProjectOnPlane(seatPoint.forward, Vector3.up).normalized * 2.5f;
        return NavMesh.SamplePosition(f, out NavMeshHit h2, 2f, NavMesh.AllAreas) ? h2.position : approach;
    }

    /// <summary>엔딩 준비: 지팡이 숨기고 시작 위치에 의자 쪽을 보고 서 있게</summary>
    public void PrepareEnding(Vector3 start, Vector3 lookAt)
    {
        endingActive = true;
        StopAllCoroutines();
        RevertToCalm();                                         // 화나기 전 기본 할머니 모습
        if (weaponCane != null) weaponCane.SetActive(false);   // 지팡이를 잃었으니 빈손
        anim.speed = 1f;
        Vector3 dir = Vector3.ProjectOnPlane(lookAt - start, Vector3.up);
        transform.rotation = dir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(dir) : transform.rotation;
        agent.enabled = true;
        agent.Warp(start);
        agent.isStopped = true;
        anim.SetFloat(SpeedHash, 0f);
        anim.CrossFadeInFixedTime("Locomotion", 0.1f);
    }

    /// <summary>엔딩: 비틀거리며 의자로 걸어와 털썩 앉음. 앉으면 onSat 호출, 그 뒤로는 의자를 따라 흔들림</summary>
    public IEnumerator EndingWalkAndSit(System.Action onSat)
    {
        agent.isStopped = false;
        agent.SetDestination(SeatApproach());
        float t = 0f;
        while (agent.pathPending || agent.remainingDistance > 0.25f)
        {
            t += Time.deltaTime;
            agent.speed = 0.45f + 0.3f * Mathf.Abs(Mathf.Sin(t * 2.2f));   // 비틀비틀 (빨랐다 느렸다)
            anim.SetFloat(SpeedHash, agent.velocity.magnitude, 0.1f, Time.deltaTime);
            if (t > 12f) break;
            yield return null;
        }
        agent.isStopped = true;
        agent.enabled = false;
        anim.SetFloat(SpeedHash, 0f);

        // 의자를 등지고 돌아섬
        Quaternion r0 = transform.rotation;
        Quaternion r1 = Quaternion.LookRotation(Vector3.ProjectOnPlane(seatPoint.forward, Vector3.up));
        for (float k = 0f; k < 0.6f; k += Time.deltaTime) { transform.rotation = Quaternion.Slerp(r0, r1, k / 0.6f); yield return null; }

        // 털썩
        Current = State.Sleeping;
        anim.CrossFadeInFixedTime("Sitting", 0.25f);
        Vector3 p0 = transform.position; r0 = transform.rotation;
        for (float k = 0f; k < 0.35f; k += Time.deltaTime)
        {
            float e = k / 0.35f; e *= e;
            transform.SetPositionAndRotation(Vector3.Lerp(p0, seatPoint.position, e), Quaternion.Slerp(r0, seatPoint.rotation, e));
            yield return null;
        }
        onSat?.Invoke();
        while (true) { SnapToSeat(); yield return null; }   // 흔들의자와 같이 흔들림
    }

    void Update()
    {
        if (IsPuppet) return;   // 멀티 참가자: GrandmaNetwork 가 방장이 보낸 대로 움직임
        if (GameOver) { if (!endingActive && agent.enabled) agent.isStopped = true; return; }
        if (testIdle)   // 테스트: 가만히 (의자에 앉아 있으면 흔들의자는 계속 따라감)
        {
            if (agent.enabled) agent.isStopped = true;
            else if (Current == State.Sleeping) SnapToSeat();
            return;
        }

        // 플레이어가 장롱/침대에 들어가고 나오는 연출 중에는 할머니도 그 자리에 멈춤
        if (HidingSpot.AnyBusy)
        {
            if (!wasFrozen) { wasFrozen = true; anim.speed = 0f; }
            if (agent.enabled) agent.isStopped = true;
            return;
        }
        if (wasFrozen)
        {
            wasFrozen = false;
            anim.speed = 1f;
            if (agent.enabled) agent.isStopped = Current == State.Attacking || (Current == State.CheckingSpot && checkArrived);
        }

        if (UpdateStun()) return;

        switch (Current)
        {
            case State.Sleeping:   UpdateSleeping(); break;
            case State.Patrolling: UpdatePatrolling(); break;
            case State.Returning:  UpdateReturning(); break;
            case State.Chasing:    UpdateChasing(); break;
            case State.Searching:  UpdateSearching(); break;
            case State.CheckingSpot: UpdateCheckingSpot(); break;
            case State.ToMusic:    UpdateToMusic(); break;
            case State.ToNoise:    UpdateToNoise(); break;
        }
        if (agent.enabled) anim.SetFloat(SpeedHash, agent.velocity.magnitude, 0.1f, Time.deltaTime);
        OpenDoorsAhead();
    }

    // ------------------------------------------------------------------ 상태별
    void EnterSleep()
    {
        Current = State.Sleeping;
        agent.enabled = false;
        anim.CrossFadeInFixedTime("Sitting", 0.6f);
        timer = Random.Range(sleepTimeRange.x, sleepTimeRange.y);
        SnapToSeat();
        CloseOpenedHomeDoors();
    }

    void UpdateSleeping()
    {
        SnapToSeat();   // 흔들의자를 따라 같이 흔들림
        if (DetectPlayer(sleepHearing, false, out Vector3 pos)) { Alert(pos); return; }
        timer -= Time.deltaTime;
        if (timer <= 0f)
        {
            if (!IsAngry && !string.IsNullOrEmpty(patrolStartMessage)) AmbientMessage.Show(Loc.Pick(PatrolStartMessageEn, patrolStartMessage));
            StartCoroutine(StandUpThen(BeginPatrol));
        }
    }

    void BeginPatrol()
    {
        FindHomeDoors();
        Current = State.Patrolling;
        patrolQueue.Clear();
        for (int i = 0; i < patrolPointCount; i++) patrolQueue.Enqueue(RandomHousePoint(avoidClosedDoors: true));
        agent.speed = calmSpeed;
        NextPatrolPoint();
    }

    void UpdatePatrolling()
    {
        if (DetectPlayer(1f, true, out Vector3 pos)) { Alert(pos); return; }
        if (!agent.pathPending && agent.remainingDistance < 0.4f) NextPatrolPoint();
    }

    void NextPatrolPoint()
    {
        if (patrolQueue.Count == 0) { Current = State.Returning; agent.SetDestination(SeatApproach()); return; }
        agent.SetDestination(patrolQueue.Dequeue());
    }

    void UpdateReturning()
    {
        if (DetectPlayer(1f, true, out Vector3 pos)) { Alert(pos); return; }
        if (!agent.pathPending && agent.remainingDistance < 0.3f)
        {
            EnterSleep();
            if (!IsAngry && !string.IsNullOrEmpty(sitDownMessage)) AmbientMessage.Show(Loc.Pick(SitDownMessageEn, sitDownMessage));
        }
    }

    void UpdateChasing()
    {
        areaSearch = false;
        agent.speed = chaseSpeed;
        if (DetectPlayer(1f, true, out Vector3 pos, chasing: true))
        {
            lastKnown = pos;
            agent.SetDestination(pos);
            if (Vector3.Distance(transform.position, pos) < attackRange) StartCoroutine(AttackRoutine());
        }
        else
        {
            Current = State.Searching;
            timer = searchTime;
            rushing = true;            // 마지막으로 보거나 들은 곳까지는 뛰어감
            rushEnd = Time.time + 10f;  // 길이 막혀 못 가면 10초 뒤 포기
            agent.speed = chaseSpeed;
            ResetSweep();   // 놓칠 때마다 집 한 바퀴를 새로 돔
            agent.SetDestination(lastKnown);
        }
    }

    void UpdateSearching()
    {
        if (DetectPlayer(1f, true, out Vector3 pos)) { lastKnown = pos; Current = State.Chasing; return; }
        MarkSweepVisited(transform.position);
        if (rushing)
        {
            // 소리 난 곳(마지막 위치)에 도착할 때까지 추격 속도로 달림. 도착하면 그때부터 주변 찾기 시작
            agent.speed = areaSearch ? searchSpeed : chaseSpeed;   // 지팡이 범위는 걸어서 (숨을 시간)
            if ((agent.pathPending || agent.remainingDistance > 0.5f) && Time.time < rushEnd) return;
            rushing = false;
            agent.speed = searchSpeed;
            timer = searchTime;
        }
        timer -= Time.deltaTime;
        if (!agent.pathPending && agent.remainingDistance < 0.5f)
        {
            // 도착할 때마다 일정 확률로 근처 장롱 / 침대 밑 확인
            if (Random.value < hideCheckChance)
            {
                var spot = HidingSpot.PickNear(transform.position, hideCheckRadius, lastCheckedSpot);
                if (spot != null) { BeginCheck(spot); return; }
            }
            // 처음 searchTime 초: 마지막으로 본 곳 주변 4m. 그 뒤: 화난 채로 집 전체를 돌아다님 (다시 보면 추격)
            // 그 뒤: 아직 안 가 본 칸부터 골고루. 다 돌았으면 랜덤
            agent.SetDestination(timer > 0 ? RandomPointNear(lastKnown, areaSearch ? areaRadius : 4f) : NextSweepPoint());
        }
    }

    // ------------------------------------------------------------------ 화난 순찰: 방 골고루
    readonly List<Vector3> sweepCells = new List<Vector3>();
    readonly List<bool> sweepVisited = new List<bool>();
    bool sweepBuilt, sweepDone;

    void BuildSweepCells()
    {
        sweepBuilt = true;
        sweepCells.Clear(); sweepVisited.Clear();
        Bounds hb = NavMeshBaker.HouseBounds;
        float cs = Mathf.Max(1.5f, sweepCellSize);
        for (float x = hb.min.x + cs * 0.5f; x < hb.max.x; x += cs)
            for (float z = hb.min.z + cs * 0.5f; z < hb.max.z; z += cs)
            {
                Vector3 p = new Vector3(x, transform.position.y, z);
                if (NavMesh.SamplePosition(p, out NavMeshHit hit, cs * 0.5f, NavMesh.AllAreas) && hit.position.y < 1.5f
                    && IsInsideHouse(hit.position))
                {
                    sweepCells.Add(hit.position);
                    sweepVisited.Add(false);
                }
            }
    }

    void ResetSweep()
    {
        if (!sweepBuilt) BuildSweepCells();
        for (int i = 0; i < sweepVisited.Count; i++) sweepVisited[i] = false;
        sweepDone = false;
    }

    void MarkSweepVisited(Vector3 at)
    {
        if (!sweepBuilt) BuildSweepCells();
        float r2 = sweepVisitRadius * sweepVisitRadius;
        for (int i = 0; i < sweepCells.Count; i++)
        {
            if (sweepVisited[i]) continue;
            Vector3 d = sweepCells[i] - at; d.y = 0f;
            if (d.sqrMagnitude < r2) sweepVisited[i] = true;
        }
    }

    // 안 가 본 칸 중 가까운 3곳 중 하나 (지그재그 왕복 방지 + 너무 뻔하지 않게)
    Vector3 NextSweepPoint()
    {
        if (!sweepBuilt) BuildSweepCells();
        if (!sweepDone)
        {
            var left = new List<(float dist, int i)>();
            for (int i = 0; i < sweepCells.Count; i++)
                if (!sweepVisited[i]) left.Add(((sweepCells[i] - transform.position).sqrMagnitude, i));
            if (left.Count > 0)
            {
                left.Sort((a, b) => a.dist.CompareTo(b.dist));
                int pick = left[Random.Range(0, Mathf.Min(3, left.Count))].i;
                return sweepCells[pick];
            }
            sweepDone = true;   // 한 바퀴 다 돎 → 이제부터 랜덤
        }
        return RandomHousePoint();
    }

    // ------------------------------------------------------------------ 숨는 곳 확인
    HidingSpot checkSpot, lastCheckedSpot;
    bool checkArrived;
    float checkTimer, lastSeenTime = -99f;

    void BeginCheck(HidingSpot spot)
    {
        checkSpot = spot;
        checkArrived = false;
        Current = State.CheckingSpot;
        agent.isStopped = false;
        agent.speed = searchSpeed;
        agent.SetDestination(spot.SearchPosition);
    }

    float checkElapsed;
    bool kneeling, gettingUp;

    void UpdateCheckingSpot()
    {
        if (DetectPlayer(1f, true, out Vector3 pos)) { EndCheck(); lastKnown = pos; Current = State.Chasing; return; }
        bool bed = checkSpot.IsLow && kneelDuration > 0f;   // 침대 밑 / 식탁 밑은 무릎 꿇고 확인
        if (!checkArrived)
        {
            if (agent.pathPending || agent.remainingDistance > 0.4f) return;
            checkArrived = true;
            agent.isStopped = true;
            checkElapsed = 0f;
            gettingUp = false;
            if (bed) { anim.CrossFadeInFixedTime("Kneel", 0.2f); kneeling = true; }   // 침대: 무릎 꿇고 밑을 봄
            else checkSpot.OpenForSearch();                                             // 장롱: 문 열기
        }
        Vector3 look = Vector3.ProjectOnPlane(checkSpot.Center - transform.position, Vector3.up);
        if (look.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look), Time.deltaTime * 6f);
        checkElapsed += Time.deltaTime;

        // 확인 시점 / 전체 시간 (침대는 무릎 꿇는 동작 → 잠깐 보기 → 일어나기)
        float catchAt = bed ? kneelDuration + 0.3f : Mathf.Max(0.9f, hideCheckTime * 0.5f);   // 장롱: 문이 다 열린 뒤 잡기
        float getUpAt = bed ? kneelDuration + bedLookTime : float.MaxValue;
        float total = bed ? getUpAt + kneelDuration * 0.8f : hideCheckTime;

        var remoteInfo = PlayerNetSync.RemoteTarget;
        bool remoteHere = remoteInfo != null && remoteInfo.hidden && !remoteInfo.dead && remoteInfo.spot == checkSpot;   // 멀티: 친구가 여기 숨어 있음
        if (checkElapsed >= catchAt && (checkSpot.Occupant != null || remoteHere))
        {
            // 찾았다!
            bool localHere = checkSpot.Occupant != null;
            if (localHere) checkSpot.ExitImmediate();
            kneeling = false;
            EndCheck();
            StartCoroutine(SpotCatchRoutine(!localHere));
            return;
        }
        if (bed && !gettingUp && checkElapsed >= getUpAt)
        {
            gettingUp = true;
            anim.CrossFade("KneelUp", 0.1f, 0, 1f);   // 무릎 꿇기를 거꾸로 재생 = 일어나기
        }
        if (checkElapsed >= total)
        {
            EndCheck();
            Current = State.Searching;
            agent.SetDestination(RandomPointNear(transform.position, 4f));
        }
    }

    // 숨은 곳에서 찾아서 잡음. 멀티는 잡은 뒤 남은 사람을 계속 찾음 (멈추지 않게)
    IEnumerator SpotCatchRoutine(bool remote)
    {
        Current = State.Attacking;
        agent.isStopped = true;
        anim.CrossFadeInFixedTime("Attack", 0.1f);
        if (remote && GrandmaNetwork.Instance != null) GrandmaNetwork.Instance.SendCaughtRemote();
        else Caught();
        if (!PlayerNetSync.Active) yield break;
        yield return new WaitForSeconds(attackDuration + 1.5f);
        if (GameOver) yield break;
        agent.isStopped = false;
        anim.CrossFadeInFixedTime("Locomotion", 0.2f);
        Current = State.Searching;
        timer = searchTime;
    }

    void EndCheck()
    {
        if (kneeling) { kneeling = false; anim.CrossFadeInFixedTime("Locomotion", 0.25f); }
        if (checkSpot != null) checkSpot.CloseAfterSearch();
        lastCheckedSpot = checkSpot;
        checkSpot = null;
        agent.isStopped = false;
    }

    /// <summary>테스트 명령(ghost)으로 눈앞에서 사라졌을 때. 아직 보이는 다른 사람이 있으면 그 사람을 계속 쫓음.</summary>
    public void ForgetIfUnseen()
    {
        if (IsPuppet || testIdle || GameOver) return;
        if (DetectPlayer(1f, true, out Vector3 _, true)) return;
        lastKnown = transform.position;
        rushing = false;
        if (Current == State.CheckingSpot) EndCheck();
        if (Current == State.Chasing || Current == State.Searching)
        {
            Current = IsAngry ? State.Searching : State.Patrolling;
            if (IsAngry) timer = 0.2f;
            if (agent != null && agent.enabled)
            {
                agent.isStopped = false;
                agent.SetDestination(transform.position);
            }
        }
    }

    /// <summary>플레이어가 숨었을 때 HidingSpot 이 호출. 숨는 걸 봤으면 바로 거기로 감</summary>
    public void OnPlayerHid(HidingSpot spot)
    {
        if (IsPuppet) { if (spot != null) GrandmaNetwork.Instance?.Forward(GrandmaNetwork.Ev.Hid, spot.transform.position, 0f, false); return; }   // 멀티 참가자: 방장 할머니에게 전달
        if (IsAngry && agent.enabled && Time.time - lastSeenTime < 0.6f &&
            (Current == State.Chasing || Current == State.Searching || Current == State.CheckingSpot))
            BeginCheck(spot);
    }

    // ------------------------------------------------------------------ 발각 / 컷신
    /// <summary>할머니에게 들키거나 지팡이를 훔쳤을 때 호출</summary>
    [ContextMenu("테스트: 지금 바로 변신")]
    void TestAlert() { Alert(transform.position + transform.forward * 3f); }

    public void Alert(Vector3 position)
    {
        if (IsPuppet) { GrandmaNetwork.Instance?.Forward(GrandmaNetwork.Ev.Alert, position, 0f, false); return; }   // 멀티 참가자: 방장 할머니에게 전달
        if (testIdle) return;
        lastKnown = position;
        if (IsAngry)
        {
            if (Current == State.Searching) Current = State.Chasing;
            return;
        }
        if (Current == State.Waking) return;
        StopAllCoroutines();
        StartCoroutine(WakeCutscene());
    }

    IEnumerator WakeCutscene()
    {
        Current = State.Waking;
        bool seated = !agent.enabled;
        GrandmaNetwork.Instance?.SendWake(seated);   // 멀티: 참가자 화면에도 같은 컷신
        agent.enabled = false;

        // 플레이어 조작 정지
        var players = FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None);
        foreach (var p in players) p.enabled = false;

        // 할머니 화면
        var camGo = new GameObject("CutsceneCamera");
        var cam = camGo.AddComponent<Camera>();
        cam.depth = 50;
        cam.nearClipPlane = 0.05f;
        var urp = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        urp.renderPostProcessing = true;
        Vector3 lookAt = head != null ? head.position : transform.position + Vector3.up * 1.3f;
        Vector3 camPos = transform.position + transform.forward * 1.8f + Vector3.up * 1.2f;
        cam.transform.position = camPos;
        cam.transform.LookAt(lookAt);

        var houseLights = FlickerLights(true);

        if (seated)
        {
            anim.CrossFadeInFixedTime("SitToStand", 0.2f);
            float t = 0f;
            while (t < standDuration) { t += Time.deltaTime; SnapToSeat(); yield return null; }
            MoveOffSeat();
        }

        // 일어난 뒤 위치 기준으로 카메라를 다시 잡음 (포효할 때 몸을 숙여도 얼굴에 안 붙도록 멀리)
        camPos = transform.position + transform.forward * 2.8f + Vector3.up * 1.5f;
        cam.transform.position = camPos;
        if (head != null) cam.transform.LookAt(head.position);

        // 변신
        TransformToAngry();
        anim.CrossFadeInFixedTime("Roar", 0.2f);
        float r = 0f;
        while (r < roarDuration)
        {
            r += Time.deltaTime;
            float shake = Mathf.Sin(r * 40f) * 0.03f * (1f - r / roarDuration);
            cam.transform.position = camPos + cam.transform.right * shake + Vector3.up * shake;
            if (head != null) cam.transform.LookAt(head.position);
            yield return null;
        }
        foreach (var l in houseLights) l.color = new Color(1f, 0.75f, 0.65f);   // 집 전체가 살짝 붉은 기운

        Destroy(camGo);
        foreach (var p in players) p.enabled = true;

        agent.enabled = true;
        agent.Warp(transform.position);
        anim.CrossFadeInFixedTime("Locomotion", 0.3f);
        Current = State.Chasing;
    }

    void TransformToAngry()
    {
        IsAngry = true;
        if (weaponCane != null) weaponCane.SetActive(true);
        eyeLight.enabled = true;
        var eyeEmission = Resources.Load<Texture>("GrandmaEyesEmission");   // 눈동자만 빨갛게 빛나는 맵
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>())
            foreach (var m in r.materials)
            {
                if (angryTexture != null)
                {
                    if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", angryTexture);
                    if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", angryTexture);
                }
                if (eyeEmission != null && m.HasProperty("_EmissionMap"))
                {
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    m.SetTexture("_EmissionMap", eyeEmission);
                    m.SetColor("_EmissionColor", new Color(1f, 0.1f, 0.05f) * 4f);
                }
            }
        transform.localScale *= 1.08f;   // 살짝 커져서 위압감
    }

    List<Light> FlickerLights(bool start)
    {
        var list = new List<Light>();
        var root = GameObject.Find("Lights");
        if (root != null) list.AddRange(root.GetComponentsInChildren<Light>());
        foreach (var l in list) if (!calmLightColors.ContainsKey(l)) calmLightColors[l] = l.color;
        if (start) StartCoroutine(Flicker(list));
        return list;
    }

    IEnumerator Flicker(List<Light> lights)
    {
        var baseI = new List<float>();
        foreach (var l in lights) baseI.Add(l.intensity);
        for (int k = 0; k < 10; k++)
        {
            bool on = k % 2 == 1;
            foreach (var l in lights) l.enabled = on || Random.value > 0.7f;
            yield return new WaitForSeconds(Random.Range(0.05f, 0.18f));
        }
        for (int i = 0; i < lights.Count; i++) { lights[i].enabled = true; lights[i].intensity = baseI[i]; }
    }

    IEnumerator AttackRoutine()
    {
        if (GameOver) yield break;
        Current = State.Attacking;
        agent.isStopped = true;
        anim.CrossFadeInFixedTime("Attack", 0.1f);
        yield return new WaitForSeconds(attackDuration * 0.5f);
        // 참가자(원격)는 화면이 0.1초쯤 늦게 보이니까 잡는 범위를 살짝 줄여서 억울하지 않게
        if (DetectPlayer(1f, true, out Vector3 pos, chasing: true)
            && Vector3.Distance(transform.position, pos) < attackRange + (detectedRemote ? 0.15f : 0.4f))
        {
            if (detectedRemote && GrandmaNetwork.Instance != null)
            {
                GrandmaNetwork.Instance.SendCaughtRemote();   // 참가자 화면에서 CAUGHT!
                yield return new WaitForSeconds(attackDuration * 0.5f + 1.5f);
                agent.isStopped = false;
                anim.CrossFadeInFixedTime("Locomotion", 0.2f);
                Current = State.Searching;
                timer = searchTime;
                yield break;
            }
            Caught();
            if (PlayerNetSync.Active)   // 멀티: 한 명 잡아도 남은 사람을 계속 쫓음
            {
                yield return new WaitForSeconds(attackDuration * 0.5f + 1.5f);
                if (GameOver) yield break;
                agent.isStopped = false;
                anim.CrossFadeInFixedTime("Locomotion", 0.2f);
                Current = State.Searching;
                timer = searchTime;
            }
            yield break;
        }
        yield return new WaitForSeconds(attackDuration * 0.5f);
        agent.isStopped = false;
        anim.CrossFadeInFixedTime("Locomotion", 0.2f);
        Current = State.Chasing;
    }

    void Caught()
    {
        if (GameOver) return;
        if (PlayerNetSync.Active) { CaughtMulti(); return; }
        GameOver = true;
        CameraShake.Shake(1f, 0.5f);   // 지팡이에 맞아서 CAUGHT! 뜨는 순간 화면이 잠깐 크게 흔들림
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None)) p.Die();   // 쓰러지는 동작 + 조작 끄기
        var c = new GameObject("CaughtCanvas", typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 300;
        var bg = new GameObject("BG", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(c.transform, false);
        var br = bg.GetComponent<RectTransform>(); br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one;
        bg.GetComponent<Image>().color = new Color(0.25f, 0f, 0f, 0.7f);
        var txt = new GameObject("Text", typeof(RectTransform), typeof(Text));
        txt.transform.SetParent(c.transform, false);
        var tr = txt.GetComponent<RectTransform>(); tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
        var t = txt.GetComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.text = Loc.T("CAUGHT!"); t.fontSize = 90; t.alignment = TextAnchor.MiddleCenter; t.color = Color.white;
        Loc.Bind(t);
        StartCoroutine(Reload());
    }

    // 멀티: 잡힌 사람만 쓰러지고 CAUGHT! → 잠시 뒤 친구 관전. 둘 다 잡히면 MultiplayerGame 이 GAME OVER
    void CaughtMulti()
    {
        FirstPersonController me = null;
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None)) if (!p.IsDead) me = p;
        if (me == null) return;
        CameraShake.Shake(1f, 0.5f);
        var spot = HidingSpot.Find(me);
        if (spot != null) spot.ExitImmediate();   // 숨어 있다가 잡히면 밖으로 꺼내짐
        me.Die();
        if (Inventory.Instance != null) Inventory.Instance.ScatterAll();   // 가진 아이템을 잡힌 자리에 흩뿌림
        var c = new GameObject("CaughtCanvas", typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 300;
        var bg = new GameObject("BG", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(c.transform, false);
        var br = bg.GetComponent<RectTransform>(); br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one;
        bg.GetComponent<Image>().color = new Color(0.25f, 0f, 0f, 0.7f);
        var txt = new GameObject("Text", typeof(RectTransform), typeof(Text));
        txt.transform.SetParent(c.transform, false);
        var tr = txt.GetComponent<RectTransform>(); tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
        var t = txt.GetComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.text = Loc.T("CAUGHT!"); t.fontSize = 90; t.alignment = TextAnchor.MiddleCenter; t.color = Color.white;
        Loc.Bind(t);
        Destroy(c.gameObject, caughtShowTime);
        MultiplayerGame.OnLocalCaught(caughtShowTime);
    }

    IEnumerator Reload()
    {
        // CAUGHT! 를 잠깐 보여준 뒤 GAME OVER (CONTINUE? YES / NO) 화면
        yield return new WaitForSecondsRealtime(caughtShowTime);
        GameOverScreen.Show();
    }

    // ------------------------------------------------------------------ 감지
    // 멀티: 두 사람이 동시에 걸리면 누구를 쫓을지
    //   바로 앞(closeGrabDistance 안)에 있는 사람 → 진짜 지팡이 가진 사람 → (쫓는 중이면) 지금 쫓던 사람 → 눈에 보이는 사람 → 더 가까운 사람
    [Tooltip("멀티: 이 거리 안에 있는 사람은 다른 사람보다 먼저 노림 (m)")]
    public float closeGrabDistance = 2.2f;
    struct Cand { public bool seen, remote, cane; public Vector3 pos; public float dist; }
    bool lastTargetRemote;

    bool Better(Cand c, Cand b, bool chasing)
    {
        bool cNear = c.dist < closeGrabDistance, bNear = b.dist < closeGrabDistance;
        if (cNear != bNear) return cNear;          // 바로 앞에 있는 사람은 먼저 잡음
        if (c.cane != b.cane) return c.cane;
        if (chasing && c.remote != b.remote) return c.remote == lastTargetRemote;
        if (c.seen != b.seen) return c.seen;
        return c.dist < b.dist;
    }

    bool DetectPlayer(float hearingScale, bool canSee, out Vector3 pos, bool chasing = false, float viewScale = 1f)
    {
        pos = Vector3.zero;
        detectedRemote = false;
        Vector3 eye = head != null ? head.position : transform.position + Vector3.up * 1.4f;
        Cand best = default; bool any = false;
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
        {
            if (DevConsole.IgnoreMe) continue;      // 테스트: 이 플레이어는 안 보임
            if (HidingSpot.IsHidden(p)) continue;   // 숨어 있으면 안 보이고 안 들림
            if (p.IsDead) continue;                 // 멀티: 이미 잡힌 사람은 무시하고 다른 사람을 쫓음
            Vector3 target = p.cameraRoot != null ? p.cameraRoot.position : p.transform.position + Vector3.up;
            float dist = Vector3.Distance(eye, target);
            bool clear = HasLineOfSight(eye, target, p.transform);
            bool found = false, seen = false;

            // 시야
            if (canSee && dist < viewDistance * viewScale * (chasing ? 1.5f : 1f) && clear)
            {
                float ang = Vector3.Angle(transform.forward, target - eye);
                if (ang < viewAngle || chasing) { found = true; seen = true; }
            }

            // 발소리 (오르골이 켜져 있으면 음악 때문에 못 들음)
            if (!found && p.enabled && p.CurrentSpeed > 0.05f && !MusicBox.AnyPlaying)
            {
                // runAlertTime 초 이상 계속 뛰면 집 안 어디서든 바로 들킴 (화나기 전/후 모두)
                if (p.IsRunning && RunTime(p) >= runAlertTime) found = true;
                else
                {
                    // 화나기 전엔 그 시간 전까지 걷는 소리만큼만 들림. 화난 뒤엔 뛰는 순간 runNoise 거리
                    bool calmRun = p.IsRunning && !IsAngry;
                    bool slow = p.IsCrouching || p.CurrentSpeed <= p.slowSpeed + 0.01f;
                    float noise = calmRun ? walkNoise : p.IsRunning ? runNoise : p.IsCrouching ? crouchNoise : slow ? slowNoise : walkNoise;
                    float scale = slow ? hearingScale : 1f;   // 자고 있을 때 줄어드는 건 살금살금만
                    if (!clear) noise = (p.IsRunning && !calmRun) ? runWallNoise : noise * wallDamping;
                    if (dist < noise * scale) found = true;
                }
            }
            if (!found) continue;
            var inv = Inventory.Instance;
            var c = new Cand { seen = seen, remote = false, pos = p.transform.position, dist = dist,
                               cane = PlayerNetSync.Active && inv != null && inv.Has(CaneTracker.CaneId) };
            if (!any || Better(c, best, chasing)) { best = c; any = true; }
        }
        // 멀티: 상대(원격) 플레이어도 똑같이 보고 들음 (방장 화면에서만)
        var r = PlayerNetSync.RemoteTarget;
        if (!DevConsole.IgnoreFriend && r != null && r.visible && !r.hidden && !r.dead)
        {
            Vector3 target = r.root.position + Vector3.up * r.eyeHeight;
            float dist = Vector3.Distance(eye, target);
            bool clear = HasLineOfSight(eye, target, r.root);
            bool found = false, seen = false;
            if (canSee && dist < viewDistance * viewScale * (chasing ? 1.5f : 1f) && clear)
            {
                float ang = Vector3.Angle(transform.forward, target - eye);
                if (ang < viewAngle || chasing) { found = true; seen = true; }
            }
            if (!found && r.speed > 0.05f && !MusicBox.AnyPlaying)
            {
                if (r.running && r.runTime >= runAlertTime) found = true;
                else
                {
                    bool calmRun = r.running && !IsAngry;
                    bool slow = r.crouching || r.speed <= r.slowSpeed + 0.01f;
                    float noise = calmRun ? walkNoise : r.running ? runNoise : r.crouching ? crouchNoise : slow ? slowNoise : walkNoise;
                    float scale = slow ? hearingScale : 1f;
                    if (!clear) noise = (r.running && !calmRun) ? runWallNoise : noise * wallDamping;
                    if (dist < noise * scale) found = true;
                }
            }
            if (found)
            {
                var c = new Cand { seen = seen, remote = true, pos = r.root.position, dist = dist, cane = r.hasCane };
                if (!any || Better(c, best, chasing)) { best = c; any = true; }
            }
        }
        if (!any) return false;
        pos = best.pos;
        detectedRemote = best.remote;
        lastTargetRemote = best.remote;
        if (best.seen) lastSeenTime = Time.time;
        return true;
    }

    // 플레이어별로 계속 뛴 시간 (멈추면 0)
    readonly Dictionary<FirstPersonController, float> runTimes = new Dictionary<FirstPersonController, float>();
    readonly Dictionary<FirstPersonController, int> runFrames = new Dictionary<FirstPersonController, int>();
    float RunTime(FirstPersonController p)
    {
        runTimes.TryGetValue(p, out float t);
        if (!runFrames.TryGetValue(p, out int f) || f != Time.frameCount)   // 한 프레임에 한 번만 더함
        {
            runFrames[p] = Time.frameCount;
            t += Time.deltaTime;
            runTimes[p] = t;
        }
        return t;
    }

    void LateUpdateRunTimes()
    {
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
            if (!p.enabled || !p.IsRunning || p.CurrentSpeed < 0.05f) runTimes[p] = 0f;
    }

    bool HasLineOfSight(Vector3 from, Vector3 to, Transform player)
    {
        var dir = to - from;
        foreach (var h in Physics.RaycastAll(from, dir.normalized, dir.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform) || h.collider.transform.IsChildOf(player)) continue;
            // 문짝은 열려 있어도 시선이 문짝에 직접 막히면 안 보임 (열린 문 뒤에 숨기 가능).
            // 열린 출입구로 보는 건 문짝에 안 닿으니까 그대로 보임.
            return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ 이동 보조
    IEnumerator StandUpThen(System.Action next)
    {
        Current = State.Waking;   // 일어나는 동안은 다른 상태 업데이트 막기
        anim.CrossFadeInFixedTime("SitToStand", 0.2f);
        float t = 0f;
        while (t < standDuration)
        {
            t += Time.deltaTime; SnapToSeat();
            if (DetectPlayer(sleepHearing, false, out Vector3 p)) { Current = State.Sleeping; Alert(p); yield break; }
            yield return null;
        }
        MoveOffSeat();
        anim.CrossFadeInFixedTime("Locomotion", 0.3f);
        next();
    }

    void SnapToSeat()
    {
        if (seatPoint == null) return;
        // 의자 기울기까지 그대로 따라감 (흔들의자와 같이 흔들림)
        transform.SetPositionAndRotation(seatPoint.position, seatPoint.rotation);
    }

    void MoveOffSeat()
    {
        Vector3 p = SeatApproach();
        transform.SetPositionAndRotation(p, Quaternion.LookRotation(
            Vector3.ProjectOnPlane(transform.forward, Vector3.up), Vector3.up));   // 의자 기울기 풀고 똑바로 섬
        agent.enabled = true;
        agent.Warp(p);
    }

    Vector3 SeatApproach()
    {
        if (seatPoint == null) return transform.position;
        Vector3 p = seatPoint.position + Vector3.ProjectOnPlane(seatPoint.forward, Vector3.up).normalized * 0.7f;
        return NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) ? hit.position : p;
    }

    Vector3 RandomHousePoint(bool avoidClosedDoors = false)
    {
        for (int i = 0; i < 30; i++)
        {
            Vector3 p = NavMeshBaker.HouseBounds.center + new Vector3(
                Random.Range(-1f, 1f) * NavMeshBaker.HouseBounds.extents.x, 0,
                Random.Range(-1f, 1f) * NavMeshBaker.HouseBounds.extents.z);
            p.y = transform.position.y;
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) && hit.position.y < 1.5f
                && IsInsideHouse(hit.position)
                && (!avoidClosedDoors || !PathCrossesClosedDoor(hit.position)))
                return hit.position;
        }
        return transform.position;
    }

    Vector3 RandomPointNear(Vector3 c, float r)
    {
        for (int i = 0; i < 10; i++)
        {
            Vector3 p = c + new Vector3(Random.Range(-r, r), 0, Random.Range(-r, r));
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, NavMesh.AllAreas) && IsInsideHouse(hit.position))
                return hit.position;
        }
        return c;
    }

    /// <summary>집 안인지: 머리 위에 천장(또는 2층 바닥)이 있으면 집 안. 집 밖 마당으로 나가지 않게</summary>
    static bool IsInsideHouse(Vector3 p)
    {
        return Physics.Raycast(p + Vector3.up * 0.3f, Vector3.up, 6f, ~0, QueryTriggerInteraction.Ignore);
    }

    // ------------------------------------------------------------------ 할머니 방 문
    // 의자에서 집 여기저기로 가는 길에 "처음 만나는 문" = 할머니 방의 문. 평소 순찰 때도 이 문들은 직접 열고 다님
    readonly HashSet<Door> homeDoors = new HashSet<Door>();
    readonly HashSet<Door> openedHomeDoors = new HashSet<Door>();
    bool homeDoorsFound;

    void FindHomeDoors()
    {
        if (homeDoorsFound) return;
        homeDoorsFound = true;
        Vector3 start = transform.position;
        var path = new NavMeshPath();
        for (int i = 0; i < 40; i++)
        {
            Vector3 dest = RandomHousePoint();
            if (!NavMesh.CalculatePath(start, dest, NavMesh.AllAreas, path)) continue;
            var c = path.corners;
            for (int k = 0; k < c.Length - 1; k++)
            {
                Vector3 a = c[k] + Vector3.up, b = c[k + 1] + Vector3.up;
                var hits = Physics.RaycastAll(a, (b - a).normalized, Vector3.Distance(a, b), ~0, QueryTriggerInteraction.Ignore);
                System.Array.Sort(hits, (x, y) => x.distance.CompareTo(y.distance));
                Door first = null;
                foreach (var h in hits)
                {
                    var d = h.collider.GetComponentInParent<Door>();
                    if (d != null && !d.furnitureDoor && h.collider.GetComponentInParent<HidingSpot>() == null) { first = d; break; }
                }
                if (first != null) { homeDoors.Add(first); break; }
            }
        }
        Debug.Log($"[GrandmaAI] 할머니 방 문 {homeDoors.Count}개 찾음 (평소 순찰 때 스스로 열고 나감)");
    }

    // 잠들 때 순찰하면서 연 할머니 방 문을 다시 닫음 (플레이어가 문 근처에 있으면 그냥 둠)
    void CloseOpenedHomeDoors()
    {
        foreach (var d in openedHomeDoors)
        {
            if (d == null || !d.IsOpen) continue;
            bool playerNear = false;
            foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
                if (Vector3.Distance(p.transform.position, d.transform.position) < 1.5f) playerNear = true;
            if (!playerNear) d.Toggle(transform.position);
        }
        openedHomeDoors.Clear();
    }

    /// <summary>여기서 목적지까지 가는 길에 닫힌 문이 있는지 (평소 순찰은 닫힌 방에 안 들어감)</summary>
    bool PathCrossesClosedDoor(Vector3 dest)
    {
        var path = new NavMeshPath();
        if (!NavMesh.CalculatePath(transform.position, dest, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
            return true;
        var c = path.corners;
        for (int i = 0; i < c.Length - 1; i++)
        {
            Vector3 a = c[i] + Vector3.up, b = c[i + 1] + Vector3.up;
            foreach (var h in Physics.RaycastAll(a, (b - a).normalized, Vector3.Distance(a, b), ~0, QueryTriggerInteraction.Ignore))
            {
                var d = h.collider.GetComponentInParent<Door>();
                if (d != null && !d.IsOpen && !d.furnitureDoor && !homeDoors.Contains(d) && h.collider.GetComponentInParent<HidingSpot>() == null) return true;
            }
        }
        return false;
    }

    float doorTimer;
    void OpenDoorsAhead()
    {
        if (!agent.enabled || (doorTimer -= Time.deltaTime) > 0f) return;
        doorTimer = 0.25f;
        foreach (var c in Physics.OverlapSphere(transform.position + transform.forward * 0.6f + Vector3.up, 1f))
        {
            var d = c.GetComponentInParent<Door>();
            if (d == null || d.IsOpen || d.furnitureDoor || c.GetComponentInParent<HidingSpot>() != null) continue;   // 장롱 / 냉장고 문은 제외
            // 화났을 때와 의자로 돌아갈 때만 문을 염. 평소 순찰 중 (플레이어가 닫은) 문을 만나면 다른 곳으로
            // 화났을 때, 의자로 돌아갈 때, 오르골 / 깨진 접시 소리 쪽으로 갈 때는 문을 열고 지나감
            if (IsAngry || Current == State.Returning || Current == State.ToMusic || Current == State.ToNoise) d.Toggle(transform.position);
            else if (Current == State.Patrolling && homeDoors.Contains(d))
            {
                d.Toggle(transform.position);   // 평소 순찰: 할머니 방 문은 스스로 열고 나감
                openedHomeDoors.Add(d);
            }
            else if (Current == State.Patrolling && PathCrossesClosedDoor(agent.destination)) { NextPatrolPoint(); return; }
        }
    }

#if UNITY_EDITOR
    [Header("디버그")]
    [Tooltip("Scene 창(그리고 Game 창 Gizmos 켰을 때)에 듣는 범위 원 표시")]
    public bool showHearingRange = true;

    // 듣는 범위 원: 진한 선 = 그냥 들리는 거리, 옅은 선 = 벽 너머 거리
    void OnDrawGizmos()
    {
        if (!showHearingRange) return;
        Vector3 c = transform.position + Vector3.up * 0.05f;
        bool sleeping = Application.isPlaying && (Current == State.Sleeping || Current == State.Waking);
        float slowScale = sleeping ? sleepHearing : 1f;
        DrawRange(c, runNoise, new Color(1f, 0.2f, 0.2f), "뛰기 (화났을 때)", 300f, runWallNoise);
        DrawRange(c, walkNoise, new Color(1f, 0.85f, 0.2f), "걷기", 0f);
        DrawRange(c, slowNoise * slowScale, new Color(0.3f, 1f, 0.4f), "C 천천히", 90f);
        DrawRange(c, crouchNoise * slowScale, new Color(0.3f, 0.8f, 1f), "Ctrl 웅크리기", 200f);
        // 화난 순찰 칸: 초록 = 가 봄, 회색 = 아직
        if (Application.isPlaying && sweepBuilt && IsAngry)
            for (int i = 0; i < sweepCells.Count; i++)
            {
                Gizmos.color = sweepVisited[i] ? new Color(0.2f, 1f, 0.3f, 0.8f) : new Color(0.6f, 0.6f, 0.6f, 0.8f);
                Gizmos.DrawSphere(sweepCells[i] + Vector3.up * 0.1f, 0.25f);
            }
        UnityEditor.Handles.color = Color.white;
        UnityEditor.Handles.Label(c + Vector3.up * 2.4f,
            "할머니 " + (Application.isPlaying ? Current.ToString() : "") + (IsAngry ? " (화남)" : "") +
            "\n" + runAlertTime.ToString("0.0") + "초 이상 뛰면 어디서든 들킴");
    }

    void DrawRange(Vector3 c, float r, Color col, string label, float labelAngle, float wallR = -1f)
    {
        if (wallR < 0f) wallR = r * wallDamping;
        UnityEditor.Handles.color = col;
        UnityEditor.Handles.DrawWireDisc(c, Vector3.up, r, 3f);
        UnityEditor.Handles.color = new Color(col.r, col.g, col.b, 0.35f);
        UnityEditor.Handles.DrawWireDisc(c, Vector3.up, wallR, 1.5f);
        UnityEditor.Handles.color = col;
        // 글자가 겹치지 않게 원마다 다른 방향에 표시 (진한 원 / 벽 너머)
        Vector3 dir = Quaternion.Euler(0f, labelAngle, 0f) * Vector3.right;
        UnityEditor.Handles.Label(c + dir * r + Vector3.up * 0.3f,
            label + " " + r.ToString("0.#") + "m (벽 너머 " + wallR.ToString("0.#") + "m)");
    }
#endif
}
