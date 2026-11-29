using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 발소리. 걷기 / 뛰기 / 웅크려 걷기 애니메이션에 넣어 둔 애니메이션 이벤트(FootStep)가 오면 그 순간 소리를 냄
/// (발이 땅에 닿는 프레임). 이벤트가 없는 동작일 땐 예전처럼 발 뼈(왼발/오른발) 높이로 판정.
/// 소리 파일 / 크기 / 음높이는 두 방식 모두 같음.
/// 플레이어(FirstPersonController)와 할머니(GrandmaAI)가 Awake 에서 자동으로 붙임.
/// </summary>
public class Footsteps : MonoBehaviour
{
    public string clipPath = "Audio/Footstep";

    [Header("플레이어 볼륨")]
    public float crouchVolume = 0.08f;
    public float slowVolume = 0.15f;
    public float walkVolume = 0.3f;
    public float runVolume = 0.55f;

    [Header("할머니 볼륨 / 음높이 (무겁게)")]
    public float grandmaWalkVolume = 0.45f;
    public float grandmaChaseVolume = 0.75f;
    public float grandmaPitch = 0.82f;
    [Tooltip("할머니 발소리가 들리는 최대 거리 (m)")]
    public float grandmaHearDistance = 18f;

    [Header("발 닿음 판정")]
    [Tooltip("두 발 높이 차이가 이만큼 바뀌면 한 걸음으로 침 (m)")]
    public float footSwitchThreshold = 0.03f;
    [Tooltip("이 속도보다 느리면 소리 안 남 (m/s)")]
    public float minMoveSpeed = 0.2f;

    AudioSource src;
    AudioClip clip;
    Animator anim;
    Transform lFoot, rFoot;
    FirstPersonController player;
    CharacterController cc;
    NavMeshAgent agent;

    Vector3 lastPos;
    float speed;
    int lowerFoot;          // -1 왼발이 아래, +1 오른발이 아래, 0 모름
    float lastStepTime;
    float distSinceStep;
    bool wasGrounded = true;
    float airTime;
    bool moving;            // 지금 걷는 중인지 (멈췄다 출발하는 순간 잡기)
    float moveStart;
    bool firstStepPending;
    float lastEventTime = -10f;
    /// <summary>최근에 애니메이션 발소리 이벤트가 오고 있는지 (오고 있으면 뼈 판정은 쉼)</summary>
    bool EventsActive => Time.time - lastEventTime < 0.8f;

    void Awake()
    {
        clip = Resources.Load<AudioClip>(clipPath);
        player = GetComponent<FirstPersonController>();
        cc = GetComponent<CharacterController>();
        agent = GetComponent<NavMeshAgent>();

        anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.isHuman)
        {
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // 1인칭에서 몸이 안 보여도 발 뼈는 움직이게
            lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);
        }
        // 애니메이션 이벤트는 Animator 가 붙은 오브젝트로 오므로 그쪽에 전달용 컴포넌트
        if (anim != null && anim.GetComponent<FootstepEventRelay>() == null) anim.gameObject.AddComponent<FootstepEventRelay>().target = this;
        else if (anim != null) anim.GetComponent<FootstepEventRelay>().target = this;

        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false;
        if (player != null)
        {
            src.spatialBlend = 0f;   // 내 발소리는 귀 바로 옆
        }
        else
        {
            src.spatialBlend = 1f;   // 할머니 발소리는 위치에 따라 들림
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 1.5f;
            src.maxDistance = grandmaHearDistance;
        }
        lastPos = transform.position;
    }

    void Update()
    {
        if (clip == null || Time.deltaTime <= 0f) return;

        Vector3 p = transform.position;
        Vector3 d = p - lastPos; d.y = 0f;
        lastPos = p;
        float raw = d.magnitude / Time.deltaTime;
        if (raw > 10f) { speed = 0f; return; }   // 순간이동(숨기 등)은 무시
        // 출발할 땐 바로 따라가고(늦게 반응 X), 멈출 땐 부드럽게
        speed = raw > speed ? raw : Mathf.Lerp(speed, raw, Time.deltaTime * 12f);

        bool active = player != null ? player.enabled && !player.IsDead : (agent == null || agent.enabled);
        bool grounded = cc == null || cc.isGrounded;

        // 착지 소리
        if (!grounded) airTime += Time.deltaTime;
        if (grounded && !wasGrounded && airTime > 0.25f && active) Play(1.2f);
        if (grounded) airTime = 0f;
        wasGrounded = grounded;

        if (!active || !grounded || speed < minMoveSpeed) { lowerFoot = 0; distSinceStep = 0f; moving = false; return; }
        distSinceStep += d.magnitude;

        // 멈췄다 출발: 걷기 모션이 시작되기 전이라 발 판정이 늦음 → 첫 걸음은 바로 소리
        if (!moving) { moving = true; moveStart = Time.time; firstStepPending = true; }
        if (firstStepPending && Time.time - moveStart > 0.08f)
        {
            firstStepPending = false;
            if (Time.time - lastStepTime > 0.18f) Step();
        }

        if (EventsActive) { distSinceStep = Mathf.Min(distSinceStep, StrideLength()); return; }   // 애니메이션 이벤트가 담당

        if (lFoot != null && rFoot != null)
        {
            // 아래에 있는 발이 바뀌는 순간 = 앞으로 나간 발이 땅에 닿은 순간
            float diff = lFoot.position.y - rFoot.position.y;
            int now = diff < -footSwitchThreshold ? -1 : diff > footSwitchThreshold ? 1 : lowerFoot;
            if (now != lowerFoot)
            {
                // 출발 직후 첫 발 바뀜도 소리 (첫 걸음과 너무 붙으면 건너뜀)
                if (Time.time - lastStepTime > (lowerFoot != 0 ? 0.18f : 0.3f)) Step();
                lowerFoot = now;
            }
            // 혹시 뼈 판정이 안 될 때(애니메이션 멈춤 등) 거리로 보충
            if (distSinceStep > StrideLength() * 1.6f) Step();
        }
        else if (distSinceStep > StrideLength()) Step();
    }

    /// <summary>애니메이션 이벤트 FootStep (FootstepEventRelay 가 전달)</summary>
    public void OnAnimFootStep(AnimationEvent e)
    {
        if (e != null && e.animatorClipInfo.clip != null && e.animatorClipInfo.weight < 0.45f) return;   // 섞이는 중인 약한 동작은 무시 (두 번 나는 것 방지)
        lastEventTime = Time.time;
        bool active = player != null ? player.enabled && !player.IsDead : (agent == null || agent.enabled);
        bool grounded = cc == null || cc.isGrounded;
        if (!active || !grounded || speed < minMoveSpeed) return;
        if (Time.time - lastStepTime < 0.18f) return;   // 출발 첫 걸음과 겹치면 건너뜀
        Step();
    }

    float StrideLength() => speed > 3f ? 1.2f : speed > 1.2f ? 0.75f : 0.55f;

    void Step()
    {
        lastStepTime = Time.time;
        distSinceStep = 0f;
        Play(1f);
    }

    void Play(float boost)
    {
        float vol, pitch;
        if (player != null)
        {
            vol = player.IsCrouching ? crouchVolume
                : player.IsRunning ? runVolume
                : player.CurrentSpeed <= player.slowSpeed + 0.01f ? slowVolume
                : walkVolume;
            pitch = (player.IsRunning ? 1.08f : 1f) * Random.Range(0.92f, 1.08f);
        }
        else
        {
            bool fast = agent != null && agent.speed > 2f;
            vol = fast ? grandmaChaseVolume : grandmaWalkVolume;
            pitch = grandmaPitch * Random.Range(0.94f, 1.06f);
        }
        src.pitch = pitch;
        src.PlayOneShot(clip, Mathf.Clamp01(vol * boost));
    }
}

/// <summary>Animator 오브젝트에서 받은 FootStep 애니메이션 이벤트를 Footsteps 로 전달</summary>
public class FootstepEventRelay : MonoBehaviour
{
    public Footsteps target;
    public void FootStep(AnimationEvent e) { if (target != null) target.OnAnimFootStep(e); }
}
