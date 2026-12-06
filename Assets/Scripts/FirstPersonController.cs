using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// 플레이어 이동 + 1인칭/3인칭 시점.
///   W A S D : 이동        Shift : 뛰기        C : 천천히 걷기(조용히)
///   Ctrl    : 웅크리기 (화면 낮아짐, 더 느리고 거의 소리 안 남)
///   Space   : 점프        마우스 : 시점        V : 1인칭 ↔ 3인칭 전환
///   Esc     : 설정 창 (감도 / 소리) - PauseMenu 가 자동으로 만들어짐
/// Animator 파라미터: Speed(float), Grounded(bool), Jump(trigger), Crouch(bool), Die(trigger)
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [Header("참조")]
    public Transform cameraRoot;

    [Header("속도 (m/s)")]
    public float slowSpeed = 0.8f;
    public float walkSpeed = 1.6f;
    public float runSpeed = 4.0f;
    [Tooltip("웅크리고 걷는 속도 (C 천천히 걷기보다 조금 더 느림)")]
    public float crouchSpeed = 0.6f;

    [Header("웅크리기 (Ctrl)")]
    [Tooltip("꺼짐: Ctrl 누르고 있는 동안 웅크림 / 켜짐: Ctrl 한 번 누를 때마다 웅크리기 ↔ 일어서기")]
    public bool crouchToggle = false;
    [Tooltip("웅크렸을 때 눈높이 (서 있을 때 대비 비율)")]
    [Range(0.3f, 1f)] public float crouchEyeRatio = 0.55f;
    [Tooltip("앉고 일어서는 속도")]
    public float crouchTransitionSpeed = 6f;

    [Header("스태미나 (뛰기)")]
    [Tooltip("가득 찬 상태에서 계속 뛸 수 있는 시간 (초)")]
    public float staminaRunTime = 6f;
    [Tooltip("다 쓴 상태에서 가득 차는 데 걸리는 시간 (초)")]
    public float staminaRefillTime = 4f;
    [Tooltip("뛰다 멈춘 뒤 다시 차기 시작할 때까지 (초)")]
    public float staminaRefillDelay = 0.8f;
    [Tooltip("다 써서 지치면 이만큼 찰 때까지 못 뜀 (0~1)")]
    [Range(0f, 1f)] public float staminaRecoverAt = 0.3f;

    [Header("잡혔을 때 신음 소리")]
    public string hurtSoundPath = "Audio/PlayerHurt";
    [Range(0f, 1f)] public float hurtVolume = 0.3f;

    [Header("점프 / 중력")]
    public float jumpHeight = 0.9f;
    public float gravity = -15f;

    [Header("시점")]
    [Tooltip("설정 창에서 바꾼 값이 있으면 그 값이 우선")]
    public float mouseSensitivity = PauseMenu.DefaultSensitivity;
    public float maxPitch = 80f;

    [Header("3인칭")]
    [Tooltip("머리 기준 카메라 위치 (오른쪽, 위, 뒤(-))")]
    public Vector3 thirdPersonOffset = new Vector3(0.35f, 0.25f, -2.2f);
    [Tooltip("벽에 카메라가 박히지 않게 띄우는 거리")]
    public float cameraCollisionRadius = 0.2f;
    [Tooltip("벽에서 떨어질 때 카메라가 원래 거리로 돌아가는 속도 (막힐 땐 바로 당김)")]
    public float cameraReturnSpeed = 4f;
    [Tooltip("1인칭 ↔ 3인칭 전환 속도")]
    public float viewSwitchSpeed = 10f;

    /// <summary>현재 이동 속도. 나중에 발소리 크기/할머니 청각 판정에 사용.</summary>
    public float CurrentSpeed { get; private set; }
    public bool IsRunning { get; private set; }
    public bool IsThirdPerson { get; private set; }
    /// <summary>웅크리고 있는지 (할머니 청각 판정에 사용: 거의 안 들림)</summary>
    public bool IsCrouching { get; private set; }
    public bool IsDead { get; private set; }
    /// <summary>점프한 횟수 (멀티에서 상대 화면 점프 애니메이션용)</summary>
    public int JumpCount { get; private set; }
    /// <summary>스태미나 0~1 (StaminaBar 가 표시)</summary>
    public float Stamina { get; private set; } = 1f;
    /// <summary>스태미나를 다 써서 지친 상태 (staminaRecoverAt 까지 못 뜀)</summary>
    public bool Exhausted { get; private set; }
    float lastRunTime = -10f;
    float camDistScale = 1f;   // 3인칭 카메라 거리 (벽에 막히면 줄어듦)
    float lastJumpTime = -10f;

    CharacterController cc;
    Animator anim;
    Transform cam;
    SkinnedMeshRenderer[] bodyRenderers;
    float pitch;
    float verticalVelocity;
    float animSpeed;
    float viewBlend;   // 0 = 1인칭, 1 = 3인칭
    Vector3 cameraRootBase;   // 서 있을 때 cameraRoot 위치
    float crouchBlend;        // 0 = 서 있음, 1 = 웅크림

    static readonly int SpeedHash = Animator.StringToHash("Speed");
    static readonly int GroundedHash = Animator.StringToHash("Grounded");
    static readonly int JumpHash = Animator.StringToHash("Jump");
    static readonly int CrouchHash = Animator.StringToHash("Crouch");
    static readonly int DieHash = Animator.StringToHash("Die");

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        anim = GetComponentInChildren<Animator>();
        if (anim != null) anim.applyRootMotion = false;

        if (cameraRoot != null)
        {
            var c = cameraRoot.GetComponentInChildren<Camera>();
            if (c != null) cam = c.transform;
            cameraRootBase = cameraRoot.localPosition;
        }

        if (GetComponent<Footsteps>() == null) gameObject.AddComponent<Footsteps>();   // 발소리
        if (GetComponent<HeldItem>() == null) gameObject.AddComponent<HeldItem>();   // 손에 든 아이템
        if (GetComponent<FloorLayer>() == null) gameObject.AddComponent<FloorLayer>();   // 2층에선 1층 전등 빛 안 받게
        if (EscapeRecord.IsMultiplayer && GetComponent<PlayerNetSync>() == null) gameObject.AddComponent<PlayerNetSync>();   // 멀티: 상대에게 내 위치 보내기
        bodyRenderers = GetComponentsInChildren<SkinnedMeshRenderer>();
        SetBodyVisible(false);

        mouseSensitivity = PlayerPrefs.GetFloat(PauseMenu.SensitivityKey, mouseSensitivity);
        PauseMenu.EnsureExists();
        DevConsole.EnsureExists();
        StaminaBar.EnsureExists();
        LockCursor(true);
    }

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null || PauseMenu.IsPaused || DevConsole.IsOpen) return;

        // ---- 시점 회전
        if (mouse != null && Cursor.lockState == CursorLockMode.Locked && cameraRoot != null)
        {
            Vector2 d = mouse.delta.ReadValue() * mouseSensitivity;
            transform.Rotate(0f, d.x, 0f);
            pitch = Mathf.Clamp(pitch - d.y, -maxPitch, maxPitch);
            cameraRoot.localEulerAngles = new Vector3(pitch, 0f, 0f);
        }

        // ---- 1인칭 / 3인칭 전환
        if (kb.vKey.wasPressedThisFrame)
        {
            IsThirdPerson = !IsThirdPerson;
            if (IsThirdPerson) SetBodyVisible(true);   // 3인칭은 바로 몸 보이기
        }

        // ---- 이동 입력
        Vector2 input = new Vector2(
            (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0),
            (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0));
        if (input.sqrMagnitude > 1f) input.Normalize();

        // ---- 웅크리기 (Ctrl)
        bool ctrlHeld = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
        bool ctrlDown = kb.leftCtrlKey.wasPressedThisFrame || kb.rightCtrlKey.wasPressedThisFrame;
        if (crouchToggle) { if (ctrlDown) IsCrouching = !IsCrouching; }
        else IsCrouching = ctrlHeld;
        if (!IsCrouching && crouchBlend > 0.5f && !CanStandUp()) IsCrouching = true;   // 머리 위가 막혀 있으면 계속 웅크림

        bool wantRun = !IsCrouching && kb.leftShiftKey.isPressed && input.y > 0f;
        IsRunning = wantRun && !Exhausted && Stamina > 0f;
        UpdateStamina();
        float speed = IsCrouching ? crouchSpeed : IsRunning ? runSpeed : kb.cKey.isPressed ? slowSpeed : walkSpeed;
        Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;

        // ---- 중력 / 점프
        bool grounded = cc.isGrounded;
        if (grounded && verticalVelocity < 0f) verticalVelocity = -2f;
        if (grounded && !IsCrouching && kb.spaceKey.wasPressedThisFrame && Time.time - lastJumpTime > 0.35f)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            lastJumpTime = Time.time;
            if (anim != null) { anim.ResetTrigger(JumpHash); anim.SetTrigger(JumpHash); }
            JumpCount++;   // 멀티: 상대 화면에도 점프 애니메이션
        }
        verticalVelocity += gravity * Time.deltaTime;

        cc.Move((move + Vector3.up * verticalVelocity) * Time.deltaTime);

        // ---- 애니메이션
        CurrentSpeed = input.magnitude * speed;
        animSpeed = Mathf.Lerp(animSpeed, CurrentSpeed, Time.deltaTime * 10f);
        if (anim != null)
        {
            anim.SetFloat(SpeedHash, animSpeed);
            anim.SetBool(CrouchHash, IsCrouching);
            // 점프 직후 잠깐은 공중으로 취급 (뛰는 순간 바로 착지로 판정되는 것 방지)
            bool animGrounded = cc.isGrounded && Time.time - lastJumpTime > 0.25f;
            anim.SetBool(GroundedHash, animGrounded);
            if (animGrounded && Time.time - lastJumpTime > 0.5f) anim.ResetTrigger(JumpHash);   // 쌓인 점프 입력 지우기
        }
    }

    // 뛰는 동안 줄고, 멈추면 잠깐 뒤 다시 참. 다 쓰면 지쳐서 staminaRecoverAt 까지 못 뜀
    void UpdateStamina()
    {
        if (IsRunning)
        {
            lastRunTime = Time.time;
            Stamina = Mathf.Max(0f, Stamina - Time.deltaTime / Mathf.Max(0.1f, staminaRunTime));
            if (Stamina <= 0f) { Exhausted = true; IsRunning = false; }
        }
        else if (Time.time - lastRunTime > staminaRefillDelay)
        {
            Stamina = Mathf.Min(1f, Stamina + Time.deltaTime / Mathf.Max(0.1f, staminaRefillTime));
        }
        if (Exhausted && Stamina >= staminaRecoverAt) Exhausted = false;
    }

    void LateUpdate()
    {
        if (cam == null || cameraRoot == null) return;

        // 웅크리면 눈높이를 부드럽게 낮춤
        crouchBlend = Mathf.MoveTowards(crouchBlend, IsCrouching ? 1f : 0f, Time.deltaTime * crouchTransitionSpeed);
        float cb = Mathf.SmoothStep(0f, 1f, crouchBlend);
        cameraRoot.localPosition = new Vector3(cameraRootBase.x, Mathf.Lerp(cameraRootBase.y, cameraRootBase.y * crouchEyeRatio, cb), cameraRootBase.z);

        // 부드럽게 1인칭 ↔ 3인칭 이동
        viewBlend = Mathf.MoveTowards(viewBlend, IsThirdPerson ? 1f : 0f, Time.deltaTime * viewSwitchSpeed * 0.5f);
        float t = Mathf.SmoothStep(0f, 1f, viewBlend);

        Vector3 desiredLocal = thirdPersonOffset * t;
        float allowed = 1f;
        if (t > 0.001f)
        {
            // 벽/천장에 카메라가 박히지 않게: 머리에서 원하는 위치까지 구를 쏴서 막히면 앞으로 당김
            Vector3 origin = cameraRoot.position;
            Vector3 target = cameraRoot.TransformPoint(desiredLocal);
            Vector3 dir = target - origin;
            float dist = dir.magnitude;
            if (dist > 0.001f)
                foreach (var hit in Physics.SphereCastAll(origin, cameraCollisionRadius, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!BlocksCamera(hit.collider)) continue;   // 내 몸 / 할머니 / 작은 물건 / 굴러다니는 조각은 무시 (벽, 가구, 문만)
                    allowed = Mathf.Min(allowed, Mathf.Max(0f, hit.distance - 0.05f) / dist);
                }
        }
        // 막히면 바로 당기고(벽 뚫고 보이는 것 방지), 벽에서 멀어지면 부드럽게 원래 거리로
        camDistScale = allowed < camDistScale ? allowed : Mathf.MoveTowards(camDistScale, allowed, Time.deltaTime * cameraReturnSpeed);
        cam.localPosition = desiredLocal * camDistScale;

        // 벽 때문에 카메라가 머리 가까이 붙으면 내 몸(머리 안쪽)이 화면을 가리지 않게 잠깐 숨김
        if (IsThirdPerson && viewBlend > 0.5f) SetBodyVisible(cam.localPosition.magnitude > 0.6f);

        // 1인칭으로 거의 다 돌아왔을 때 몸 숨기기 (돌아오는 도중에 몸이 갑자기 사라지지 않게)
        if (!IsThirdPerson && viewBlend < 0.05f) SetBodyVisible(false);
    }

    // 3인칭 카메라를 막는 물체인지: 벽 / 바닥 / 가구 / 문만. 내 몸, 할머니, 주울 수 있는 작은 물건, 물리로 굴러다니는 것은 통과
    bool BlocksCamera(Collider c)
    {
        if (c.transform.IsChildOf(transform)) return false;
        if (c.GetComponentInParent<GrandmaAI>() != null) return false;
        if (c.GetComponentInParent<ItemPickup>() != null) return false;
        if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) return false;
        Vector3 size = c.bounds.size;
        return Mathf.Max(size.x, size.y, size.z) > 0.4f;
    }

    // 일어설 공간이 있는지 (식탁 밑 등에서 머리 위가 막혀 있으면 false)
    bool CanStandUp()
    {
        if (cameraRoot == null) return true;
        Vector3 head = transform.position + Vector3.up * (cameraRootBase.y * crouchEyeRatio);
        float up = cameraRootBase.y * (1f - crouchEyeRatio) + 0.1f;
        return !Physics.SphereCast(head, 0.2f, Vector3.up, out RaycastHit hit, up, ~0, QueryTriggerInteraction.Ignore)
               || hit.collider.transform.IsChildOf(transform);
    }

    /// <summary>
    /// 할머니에게 잡혔을 때: 조작을 끄고 쓰러지는 동작 재생.
    /// 1인칭이면 화면도 뒤로 넘어지며 바닥 쪽으로 기울어짐.
    /// </summary>
    public void Die()
    {
        if (IsDead) return;
        IsDead = true;
        // 잡히는 순간 신음 소리 (내 목소리라 귀 바로 옆에서)
        var hurt = Resources.Load<AudioClip>(hurtSoundPath);
        if (hurt != null)
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.spatialBlend = 0f;
            src.playOnAwake = false;
            src.pitch = Random.Range(0.97f, 1.03f);
            src.PlayOneShot(hurt, hurtVolume);
        }
        IsRunning = false;
        CurrentSpeed = 0f;
        if (anim != null)
        {
            anim.SetFloat(SpeedHash, 0f);
            anim.SetBool(CrouchHash, false);
            anim.ResetTrigger(JumpHash);
            anim.SetTrigger(DieHash);
        }
        if (cameraRoot != null && cam != null && viewBlend < 0.5f) StartCoroutine(FallCamera());
        enabled = false;   // 입력 끄기 (코루틴은 계속 돎)
    }

    IEnumerator FallCamera()
    {
        const float time = 1.3f;
        Vector3 fromPos = cameraRoot.localPosition;
        Quaternion fromRot = cameraRoot.localRotation;
        Vector3 toPos = new Vector3(fromPos.x, 0.25f, fromPos.z - 0.45f);       // 바닥 가까이, 뒤로
        Quaternion toRot = Quaternion.Euler(-55f, 0f, 18f);                       // 뒤로 넘어지며 위를 봄 + 살짝 기울어짐
        cam.localPosition = Vector3.zero;
        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            float k = t / time;
            float e = k * k;                                   // 점점 빨라지며 넘어짐
            float bounce = k > 0.85f ? Mathf.Sin((k - 0.85f) / 0.15f * Mathf.PI) * 0.03f : 0f;   // 바닥에 닿는 충격
            cameraRoot.localPosition = Vector3.Lerp(fromPos, toPos, e) + Vector3.up * bounce;
            cameraRoot.localRotation = Quaternion.Slerp(fromRot, toRot, e);
            yield return null;
        }
        cameraRoot.localPosition = toPos;
        cameraRoot.localRotation = toRot;
    }

    void SetBodyVisible(bool visible)
    {
        if (bodyRenderers == null) return;
        var mode = visible ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
        foreach (var r in bodyRenderers)
            if (r.shadowCastingMode != mode) r.shadowCastingMode = mode;
    }

    /// <summary>일시정지 메뉴 등에서 커서를 풀고 잠글 때 사용</summary>
    public static void SetCursorLocked(bool locked) => LockCursor(locked);

    static void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
