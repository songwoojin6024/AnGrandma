using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// 플레이어 이동 + 1인칭/3인칭 시점.
///   W A S D : 이동        Shift : 뛰기        C : 천천히 걷기(조용히)
///   Space   : 점프        마우스 : 시점        V : 1인칭 ↔ 3인칭 전환
///   Esc     : 설정 창 (감도 / 소리) - PauseMenu 가 자동으로 만들어짐
/// Animator 파라미터: Speed(float), Grounded(bool), Jump(trigger)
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
    [Tooltip("1인칭 ↔ 3인칭 전환 속도")]
    public float viewSwitchSpeed = 10f;

    /// <summary>현재 이동 속도. 나중에 발소리 크기/할머니 청각 판정에 사용.</summary>
    public float CurrentSpeed { get; private set; }
    public bool IsRunning { get; private set; }
    public bool IsThirdPerson { get; private set; }
    float lastJumpTime = -10f;

    CharacterController cc;
    Animator anim;
    Transform cam;
    SkinnedMeshRenderer[] bodyRenderers;
    float pitch;
    float verticalVelocity;
    float animSpeed;
    float viewBlend;   // 0 = 1인칭, 1 = 3인칭

    static readonly int SpeedHash = Animator.StringToHash("Speed");
    static readonly int GroundedHash = Animator.StringToHash("Grounded");
    static readonly int JumpHash = Animator.StringToHash("Jump");

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        anim = GetComponentInChildren<Animator>();
        if (anim != null) anim.applyRootMotion = false;

        if (cameraRoot != null)
        {
            var c = cameraRoot.GetComponentInChildren<Camera>();
            if (c != null) cam = c.transform;
        }

        bodyRenderers = GetComponentsInChildren<SkinnedMeshRenderer>();
        SetBodyVisible(false);

        mouseSensitivity = PlayerPrefs.GetFloat(PauseMenu.SensitivityKey, mouseSensitivity);
        PauseMenu.EnsureExists();
        LockCursor(true);
    }

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null || PauseMenu.IsPaused) return;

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

        IsRunning = kb.leftShiftKey.isPressed && input.y > 0f;
        float speed = IsRunning ? runSpeed : kb.cKey.isPressed ? slowSpeed : walkSpeed;
        Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;

        // ---- 중력 / 점프
        bool grounded = cc.isGrounded;
        if (grounded && verticalVelocity < 0f) verticalVelocity = -2f;
        if (grounded && kb.spaceKey.wasPressedThisFrame && Time.time - lastJumpTime > 0.35f)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            lastJumpTime = Time.time;
            if (anim != null) { anim.ResetTrigger(JumpHash); anim.SetTrigger(JumpHash); }
        }
        verticalVelocity += gravity * Time.deltaTime;

        cc.Move((move + Vector3.up * verticalVelocity) * Time.deltaTime);

        // ---- 애니메이션
        CurrentSpeed = input.magnitude * speed;
        animSpeed = Mathf.Lerp(animSpeed, CurrentSpeed, Time.deltaTime * 10f);
        if (anim != null)
        {
            anim.SetFloat(SpeedHash, animSpeed);
            // 점프 직후 잠깐은 공중으로 취급 (뛰는 순간 바로 착지로 판정되는 것 방지)
            bool animGrounded = cc.isGrounded && Time.time - lastJumpTime > 0.25f;
            anim.SetBool(GroundedHash, animGrounded);
            if (animGrounded && Time.time - lastJumpTime > 0.5f) anim.ResetTrigger(JumpHash);   // 쌓인 점프 입력 지우기
        }
    }

    void LateUpdate()
    {
        if (cam == null || cameraRoot == null) return;

        // 부드럽게 1인칭 ↔ 3인칭 이동
        viewBlend = Mathf.MoveTowards(viewBlend, IsThirdPerson ? 1f : 0f, Time.deltaTime * viewSwitchSpeed * 0.5f);
        float t = Mathf.SmoothStep(0f, 1f, viewBlend);

        Vector3 desiredLocal = thirdPersonOffset * t;
        if (t > 0.001f)
        {
            // 벽/천장에 카메라가 박히지 않게: 머리에서 원하는 위치까지 구를 쏴서 막히면 앞으로 당김
            Vector3 origin = cameraRoot.position;
            Vector3 target = cameraRoot.TransformPoint(desiredLocal);
            Vector3 dir = target - origin;
            float dist = dir.magnitude;
            if (dist > 0.001f &&
                Physics.SphereCast(origin, cameraCollisionRadius, dir / dist, out RaycastHit hit, dist,
                                   ~0, QueryTriggerInteraction.Ignore) &&
                !hit.collider.transform.IsChildOf(transform))
            {
                desiredLocal *= Mathf.Max(0f, hit.distance - 0.05f) / dist;
            }
        }
        cam.localPosition = desiredLocal;

        // 1인칭으로 거의 다 돌아왔을 때 몸 숨기기 (돌아오는 도중에 몸이 갑자기 사라지지 않게)
        if (!IsThirdPerson && viewBlend < 0.05f) SetBodyVisible(false);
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
