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
    public enum State { Sleeping, Patrolling, Returning, Waking, Chasing, Searching, Attacking }
    public static GrandmaAI Instance { get; private set; }

    [Header("참조 (Setup Grandma AI 메뉴가 자동으로 채움)")]
    public Transform seatPoint;          // 의자에 앉는 위치/방향 (파란 화살표 = 앞)
    public GameObject weaponCane;        // 화났을 때만 보이는 지팡이
    public Texture angryTexture;         // 변신 후 텍스처

    [Header("애니메이션 길이 (초)")]
    public float standDuration = 2.5f;
    public float roarDuration = 3f;
    public float attackDuration = 1.6f;

    [Header("잠 / 순찰")]
    public Vector2 sleepTimeRange = new Vector2(25f, 50f);
    public int patrolPointCount = 4;
    public float calmSpeed = 0.9f;

    [Header("추격")]
    public float searchSpeed = 2.5f;
    public float chaseSpeed = 3.4f;
    public float attackRange = 1.3f;
    public float searchTime = 8f;

    [Header("감지")]
    public float runNoise = 12f;
    public float walkNoise = 6f;
    public float slowNoise = 1.5f;
    [Tooltip("벽 너머 소리는 이만큼 줄어듦")]
    public float wallDamping = 0.6f;
    [Tooltip("자고 있을 때 듣는 범위 배율")]
    public float sleepHearing = 0.5f;
    public float viewDistance = 12f;
    public float viewAngle = 55f;

    public State Current { get; private set; } = State.Waking;   // Start 에서 잠들기 전까지는 아무것도 안 함
    public bool IsAngry { get; private set; }

    NavMeshAgent agent;
    Animator anim;
    Transform head;
    float timer;
    Vector3 lastKnown;
    readonly Queue<Vector3> patrolQueue = new Queue<Vector3>();
    Light eyeLight;
    static readonly int SpeedHash = Animator.StringToHash("Speed");

    void Awake()
    {
        Instance = this;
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
        eyeLight.transform.SetParent(transform, false);
        eyeLight.enabled = false;
    }

    void Start()
    {
        EnterSleep();
    }

    void LateUpdate()
    {
        if (eyeLight.enabled && head != null)
            eyeLight.transform.position = head.position + transform.forward * 0.45f + Vector3.down * 0.1f;
    }

    void Update()
    {
        switch (Current)
        {
            case State.Sleeping:   UpdateSleeping(); break;
            case State.Patrolling: UpdatePatrolling(); break;
            case State.Returning:  UpdateReturning(); break;
            case State.Chasing:    UpdateChasing(); break;
            case State.Searching:  UpdateSearching(); break;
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
    }

    void UpdateSleeping()
    {
        SnapToSeat();   // 흔들의자를 따라 같이 흔들림
        if (DetectPlayer(sleepHearing, false, out Vector3 pos)) { Alert(pos); return; }
        timer -= Time.deltaTime;
        if (timer <= 0f) StartCoroutine(StandUpThen(BeginPatrol));
    }

    void BeginPatrol()
    {
        Current = State.Patrolling;
        patrolQueue.Clear();
        for (int i = 0; i < patrolPointCount; i++) patrolQueue.Enqueue(RandomHousePoint());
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
        if (!agent.pathPending && agent.remainingDistance < 0.3f) EnterSleep();
    }

    void UpdateChasing()
    {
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
            agent.speed = searchSpeed;
            agent.SetDestination(lastKnown);
        }
    }

    void UpdateSearching()
    {
        if (DetectPlayer(1f, true, out Vector3 pos)) { lastKnown = pos; Current = State.Chasing; return; }
        timer -= Time.deltaTime;
        if (!agent.pathPending && agent.remainingDistance < 0.5f)
            agent.SetDestination(timer > 0 ? RandomPointNear(lastKnown, 4f) : RandomHousePoint());
        if (timer <= 0f) timer = searchTime;   // 화난 상태로 계속 집 안을 뒤짐
    }

    // ------------------------------------------------------------------ 발각 / 컷신
    /// <summary>할머니에게 들키거나 지팡이를 훔쳤을 때 호출</summary>
    [ContextMenu("테스트: 지금 바로 변신")]
    void TestAlert() { Alert(transform.position + transform.forward * 3f); }

    public void Alert(Vector3 position)
    {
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
        Current = State.Attacking;
        agent.isStopped = true;
        anim.CrossFadeInFixedTime("Attack", 0.1f);
        yield return new WaitForSeconds(attackDuration * 0.5f);
        if (DetectPlayer(1f, true, out Vector3 pos, chasing: true) && Vector3.Distance(transform.position, pos) < attackRange + 0.4f)
        {
            Caught();
            yield break;
        }
        yield return new WaitForSeconds(attackDuration * 0.5f);
        agent.isStopped = false;
        anim.CrossFadeInFixedTime("Locomotion", 0.2f);
        Current = State.Chasing;
    }

    void Caught()
    {
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None)) p.enabled = false;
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
        t.text = "CAUGHT!"; t.fontSize = 90; t.alignment = TextAnchor.MiddleCenter; t.color = Color.white;
        StartCoroutine(Reload());
    }

    IEnumerator Reload()
    {
        yield return new WaitForSeconds(3f);
        var scene = SceneManager.GetActiveScene();
        if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
#if UNITY_EDITOR
        else UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#endif
    }

    // ------------------------------------------------------------------ 감지
    bool DetectPlayer(float hearingScale, bool canSee, out Vector3 pos, bool chasing = false)
    {
        pos = Vector3.zero;
        Vector3 eye = head != null ? head.position : transform.position + Vector3.up * 1.4f;
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
        {
            Vector3 target = p.cameraRoot != null ? p.cameraRoot.position : p.transform.position + Vector3.up;
            float dist = Vector3.Distance(eye, target);
            bool clear = HasLineOfSight(eye, target, p.transform);

            // 시야
            if (canSee && dist < viewDistance * (chasing ? 1.5f : 1f) && clear)
            {
                float ang = Vector3.Angle(transform.forward, target - eye);
                if (ang < viewAngle || chasing) { pos = p.transform.position; return true; }
            }

            // 발소리
            if (p.CurrentSpeed > 0.05f)
            {
                float noise = p.IsRunning ? runNoise : p.CurrentSpeed <= p.slowSpeed + 0.01f ? slowNoise : walkNoise;
                if (!clear) noise *= wallDamping;
                if (dist < noise * hearingScale) { pos = p.transform.position; return true; }
            }
        }
        return false;
    }

    bool HasLineOfSight(Vector3 from, Vector3 to, Transform player)
    {
        var dir = to - from;
        foreach (var h in Physics.RaycastAll(from, dir.normalized, dir.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform) || h.collider.transform.IsChildOf(player)) continue;
            if (h.collider.GetComponentInParent<Door>() is Door d && d.IsOpen) continue;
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

    Vector3 RandomHousePoint()
    {
        for (int i = 0; i < 20; i++)
        {
            Vector3 p = NavMeshBaker.HouseBounds.center + new Vector3(
                Random.Range(-1f, 1f) * NavMeshBaker.HouseBounds.extents.x, 0,
                Random.Range(-1f, 1f) * NavMeshBaker.HouseBounds.extents.z);
            p.y = transform.position.y;
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) && hit.position.y < 1.5f)
                return hit.position;
        }
        return transform.position;
    }

    Vector3 RandomPointNear(Vector3 c, float r)
    {
        Vector3 p = c + new Vector3(Random.Range(-r, r), 0, Random.Range(-r, r));
        return NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, NavMesh.AllAreas) ? hit.position : c;
    }

    float doorTimer;
    void OpenDoorsAhead()
    {
        if (!agent.enabled || (doorTimer -= Time.deltaTime) > 0f) return;
        doorTimer = 0.25f;
        foreach (var c in Physics.OverlapSphere(transform.position + transform.forward * 0.6f + Vector3.up, 1f))
        {
            var d = c.GetComponentInParent<Door>();
            if (d != null && !d.IsOpen) d.Toggle(transform.position);
        }
    }
}
