using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 플레이어 카메라에 붙이는 스크립트.
/// 정면으로 레이를 쏴서 열 수 있는 거리의 문을 보면 문고리 위치에 [E] 안내가 뜨고, E 를 누르면 열고 닫음.
/// 안내 UI 는 실행할 때 자동으로 만들어짐 (키 이미지: Assets/Resources/UI/KeyPrompt_E.png)
/// </summary>
public class DoorInteractor : MonoBehaviour
{
    public float interactDistance = 2.5f;

    [Header("안내 UI")]
    public string openText = "Open";
    public string closeText = "Close";
    [Tooltip("문고리 위치에서 화면상으로 얼마나 띄울지 (픽셀)")]
    public Vector2 promptOffset = new Vector2(0f, 0f);
    public float fadeSpeed = 12f;

    CanvasGroup promptGroup;
    RectTransform promptRect;
    Text promptLabel;
    Door targetDoor;
    Camera cam;
    FirstPersonController player;

    void Start()
    {
        player = GetComponentInParent<FirstPersonController>();
        cam = GetComponent<Camera>();
        if (cam == null) cam = Camera.main;
        BuildPromptUI();
    }

    void Update()
    {
        // 바라보는 문 찾기 (3인칭이면 카메라가 뒤에 있으니 머리까지 거리만큼 더 멀리 봄, 내 몸은 무시)
        targetDoor = null;
        float extra = player != null && player.cameraRoot != null
            ? Vector3.Distance(transform.position, player.cameraRoot.position) : 0f;
        var hits = Physics.RaycastAll(transform.position, transform.forward, interactDistance + extra,
                                      ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var h in hits)
        {
            if (player != null && h.collider.transform.IsChildOf(player.transform)) continue;
            targetDoor = h.collider.GetComponentInParent<Door>();
            break;   // 처음 맞은 물체가 문이 아니면(벽 등) 문 없음
        }

        // 열기 / 닫기
        if (PauseMenu.IsPaused) targetDoor = null;
        if (targetDoor != null && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            targetDoor.Toggle(transform.position);

        UpdatePrompt();
    }

    void UpdatePrompt()
    {
        if (promptGroup == null) return;
        bool show = targetDoor != null;
        if (show)
        {
            promptLabel.text = targetDoor.IsOpen ? closeText : openText;

            // 문고리 위치에 [E] 키가 오도록
            Vector3 sp = cam.WorldToScreenPoint(targetDoor.HandlePosition);
            if (sp.z > 0f) promptRect.position = new Vector3(sp.x, sp.y, 0f) + (Vector3)promptOffset;
            else show = false;
        }

        float target = show ? 1f : 0f;
        promptGroup.alpha = Mathf.MoveTowards(promptGroup.alpha, target, Time.deltaTime * fadeSpeed);
        float s = Mathf.Lerp(0.85f, 1f, promptGroup.alpha);   // 살짝 커지면서 나타남
        promptRect.localScale = new Vector3(s, s, 1f);
    }

    void BuildPromptUI()
    {
        var canvasGo = new GameObject("InteractPromptCanvas", typeof(Canvas), typeof(CanvasScaler));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        var root = new GameObject("Prompt", typeof(RectTransform), typeof(CanvasGroup));
        root.transform.SetParent(canvasGo.transform, false);
        promptRect = root.GetComponent<RectTransform>();
        promptRect.anchorMin = promptRect.anchorMax = new Vector2(0.5f, 0.5f);
        promptRect.sizeDelta = new Vector2(260, 80);
        promptRect.pivot = new Vector2(52f / 260f, 0.5f);   // 키 아이콘 중심이 기준점 -> 문고리 위에 키가 옴
        promptGroup = root.GetComponent<CanvasGroup>();
        promptGroup.alpha = 0f;
        promptGroup.blocksRaycasts = false;

        // 반투명 배경 띠
        var bg = new GameObject("Background", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(root.transform, false);
        var bgRect = bg.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero; bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = new Vector2(10, 8); bgRect.offsetMax = new Vector2(-10, -8);
        bg.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.45f);

        // 키 이미지
        var key = new GameObject("Key", typeof(RectTransform), typeof(RawImage));
        key.transform.SetParent(root.transform, false);
        var keyRect = key.GetComponent<RectTransform>();
        keyRect.anchorMin = keyRect.anchorMax = new Vector2(0f, 0.5f);
        keyRect.anchoredPosition = new Vector2(52, 0);
        keyRect.sizeDelta = new Vector2(68, 68);
        var tex = Resources.Load<Texture2D>("UI/KeyPrompt_E");
        if (tex != null) key.GetComponent<RawImage>().texture = tex;
        else Debug.LogWarning("[DoorInteractor] Resources/UI/KeyPrompt_E.png 를 찾을 수 없음");

        // 글자
        var label = new GameObject("Label", typeof(RectTransform), typeof(Text), typeof(Outline));
        label.transform.SetParent(root.transform, false);
        var labelRect = label.GetComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(0f, 0f); labelRect.anchorMax = new Vector2(1f, 1f);
        labelRect.offsetMin = new Vector2(98, 0); labelRect.offsetMax = new Vector2(-16, 0);
        promptLabel = label.GetComponent<Text>();
        promptLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        promptLabel.fontSize = 34;
        promptLabel.fontStyle = FontStyle.Bold;
        promptLabel.alignment = TextAnchor.MiddleLeft;
        promptLabel.color = new Color(0.95f, 0.92f, 0.85f);
        label.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
    }
}
