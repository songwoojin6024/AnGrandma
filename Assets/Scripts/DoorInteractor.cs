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
    [Tooltip("문 / 아이템 / 판자에 손이 닿는 거리 (m)")]
    public float reachDistance = 1.8f;
    [Tooltip("오르골은 책상 안쪽에 있어서 조금 더 멀리서도 켤 수 있게")]
    public float musicReachDistance = 2.6f;
    [Tooltip("장롱 / 침대에 숨을 수 있는 거리 (문보다 가까이 가야 함)")]
    public float hideDistance = 1.5f;

    [Header("안내 UI")]
    public string openText = "Open";
    public string closeText = "Close";
    public string hideText = "Hide";
    public string leaveText = "Leave";
    public string takeText = "Take";
    public string lockedText = "Locked";
    public string unlockText = "Unlock";
    public string musicText = "Play music box";
    public string breakText = "Break boards";
    public string boardedText = "Boarded up";
    [Tooltip("문고리 위치에서 화면상으로 얼마나 띄울지 (픽셀)")]
    public Vector2 promptOffset = new Vector2(0f, 0f);
    public float fadeSpeed = 12f;

    CanvasGroup promptGroup;
    RectTransform promptRect;
    Text promptLabel;
    Door targetDoor;
    HidingSpot targetSpot;
    Drawer targetDrawer;
    Texture2D keyE, keyQ;
    RawImage keyImage;
    ItemPickup targetItem;
    MusicBox targetMusic;
    Barricade targetBarricade;
    OpeningMemory targetMemory;
    HidingSpot currentHide;
    Camera cam;
    FirstPersonController player;

    void Start()
    {
        player = GetComponentInParent<FirstPersonController>();
        cam = GetComponent<Camera>();
        if (cam == null) cam = Camera.main;
        OpeningMemory.AttachToMirror();
        BuildPromptUI();
    }

    void Update()
    {
        bool ePressed = !PauseMenu.IsPaused && !DevConsole.IsOpen && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
        bool qPressed = !PauseMenu.IsPaused && !DevConsole.IsOpen && Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame;

        // 숨어 있는 중이면 E 로 나오기만 가능
        currentHide = HidingSpot.Find(player);
        if (currentHide != null)
        {
            targetDoor = null; targetSpot = null; targetDrawer = null; targetItem = null; targetMusic = null; targetBarricade = null; targetMemory = null;
            if (ePressed && !currentHide.Busy) currentHide.Exit();
            UpdatePrompt();
            return;
        }

        if (player != null && !player.enabled) { targetDoor = null; targetSpot = null; targetDrawer = null; targetItem = null; targetMusic = null; targetBarricade = null; targetMemory = null; UpdatePrompt(); return; }   // 컷신 중

        // 바라보는 문 / 숨는 곳 찾기 (3인칭이면 카메라가 뒤에 있으니 머리까지 거리만큼 더 멀리 봄, 내 몸은 무시)
        targetDoor = null; targetSpot = null; targetDrawer = null; targetItem = null; targetMusic = null; targetBarricade = null; targetMemory = null;
        float extra = player != null && player.cameraRoot != null
            ? Vector3.Distance(transform.position, player.cameraRoot.position) : 0f;
        var hits = Physics.RaycastAll(transform.position, transform.forward, reachDistance + extra,
                                      ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        RaycastHit first = default; bool gotFirst = false;
        bool musicFound = false;
        foreach (var h in hits)
        {
            if (player != null && h.collider.transform.IsChildOf(player.transform)) continue;
            if (!gotFirst) { first = h; gotFirst = true; }
            // 아이템: 바로 앞에 있거나, 처음 맞은 것(서랍 등) 뒤 30cm 안에 있으면 줍기 우선
            var item = h.collider.GetComponentInParent<ItemPickup>();
            if (item != null)
            {
                var inDrawer = item.GetComponentInParent<Drawer>();
                if (inDrawer != null && !inDrawer.IsOpen) item = null;   // 닫힌 서랍 안 아이템은 먼저 E 로 열어야 함
            }
            if (item != null && h.distance - first.distance < 0.3f) { targetItem = item; break; }
            // 오르골도 책상 / 가구 콜라이더에 살짝 가려져 있어도 바로 뒤(30cm 안)면 켤 수 있게
            var mb = h.collider.GetComponentInParent<MusicBox>();
            if (mb != null && h.distance - first.distance < 0.3f) { if (mb.CanPlay) targetMusic = mb; musicFound = true; break; }
            if (h.distance - first.distance >= 0.3f) break;
        }
        foreach (var h in hits)
        {
            if (targetItem != null || musicFound) break;
            if (player != null && h.collider.transform.IsChildOf(player.transform)) continue;
            var memory = h.collider.GetComponentInParent<OpeningMemory>();
            if (memory != null && memory.Available) { targetMemory = memory; break; }
            var bar = h.collider.GetComponentInParent<Barricade>();
            if (bar != null) { if (!bar.IsBroken && !bar.Busy) targetBarricade = bar; break; }
            var music = h.collider.GetComponentInParent<MusicBox>();
            if (music != null) { if (music.CanPlay) targetMusic = music; break; }   // 켜져 있거나 태엽 감는 중이면 안내 없음
            var drawer = h.collider.GetComponentInParent<Drawer>();
            if (drawer != null) { targetDrawer = drawer; break; }
            targetDoor = h.collider.GetComponentInParent<Door>();
            var spot = h.collider.GetComponentInParent<HidingSpot>();
            // 장롱 문을 보고 있어도 숨기 우선 (장롱 문이 닫혀 있으면 숨기, 열려 있으면 문 닫기)
            if (spot != null && (targetDoor == null || spot.HasDoor(targetDoor)))
            {
                targetDoor = null;
                if (h.distance <= hideDistance + extra) targetSpot = spot;   // 숨기는 더 가까이에서만
            }
            break;   // 처음 맞은 물체가 문/숨는 곳이 아니면(벽 등) 없음
        }

        // 오르골은 작아서 조준점이 살짝 빗나가면(책상 윗면 등) 안 잡힘 → 아무것도 못 찾았으면 굵은 시선으로 한 번 더
        if (targetMemory == null && targetMusic == null && !musicFound && targetItem == null && targetDoor == null && targetSpot == null && targetDrawer == null && targetBarricade == null)
        {
            float best = float.MaxValue;
            float musicReach = Mathf.Max(reachDistance, musicReachDistance) + extra;
            // 오르골 거리만큼 멀리 본 시선에서 처음 맞는 물체 (벽 너머 판정용)
            float wallDist = float.MaxValue;
            foreach (var h in Physics.RaycastAll(transform.position, transform.forward, musicReach, ~0, QueryTriggerInteraction.Ignore))
            {
                if (player != null && h.collider.transform.IsChildOf(player.transform)) continue;
                if (h.distance < wallDist) wallDist = h.distance;
            }
            foreach (var h in Physics.SphereCastAll(transform.position, 0.12f, transform.forward, musicReach, ~0, QueryTriggerInteraction.Ignore))
            {
                if (player != null && h.collider.transform.IsChildOf(player.transform)) continue;
                var mb = h.collider.GetComponentInParent<MusicBox>();
                if (mb == null || h.distance >= best) continue;
                if (h.distance > wallDist + 0.4f) continue;   // 벽 너머는 X
                best = h.distance;
                targetMusic = mb.CanPlay ? mb : null;
            }
        }

        if (PauseMenu.IsPaused) { targetDoor = null; targetSpot = null; targetDrawer = null; targetItem = null; targetMusic = null; targetBarricade = null; targetMemory = null; }
        if (Inventory.IsOpen) { targetDoor = null; targetSpot = null; targetDrawer = null; targetItem = null; targetMusic = null; targetBarricade = null; targetMemory = null; }
        if (qPressed && targetItem != null) targetItem.PickUp();   // 아이템 줍기는 Q
        if (ePressed)
        {
            if (targetMemory != null) targetMemory.Play();
            else if (targetItem != null) { }
            else if (targetBarricade != null) targetBarricade.TryHit();
            else if (targetMusic != null) targetMusic.Play();
            else if (targetDrawer != null) targetDrawer.Toggle();
            else if (targetSpot != null) targetSpot.Enter(player);
            else if (targetDoor != null && targetDoor.TryUnlock()) targetDoor.Toggle(transform.position);
        }

        UpdatePrompt();
    }

    void UpdatePrompt()
    {
        ItemOutline.Show(targetItem);   // 보고 있는 아이템 테두리 빛나기
        if (promptGroup == null) return;
        bool show = targetDoor != null || targetSpot != null || targetDrawer != null || targetItem != null || targetMusic != null || targetBarricade != null || targetMemory != null || (currentHide != null && !currentHide.Busy);
        if (currentHide != null)
        {
            if (!show) { promptGroup.alpha = 0f; return; }   // 들어가고 나오는 중엔 안내 숨김
            promptLabel.text = Loc.T(leaveText);   // 숨어 있을 땐 화면 아래쪽에 고정
            if (keyImage != null) keyImage.texture = keyE;
            promptRect.position = new Vector3(Screen.width * 0.45f, Screen.height * 0.12f, 0f);
        }
        else if (show)
        {
            Vector3 world;
            if (keyImage != null) keyImage.texture = targetItem != null ? keyQ : keyE;
            if (targetMemory != null) { promptLabel.text = Loc.T(OpeningMemory.LookLabel); world = targetMemory.PromptPosition; }
            else if (targetItem != null) { promptLabel.text = Loc.Korean ? Loc.T(targetItem.displayName) + " " + Loc.T(takeText) : takeText + " " + targetItem.displayName; world = targetItem.PromptPosition; }   // 한국어: "접시 줍기"
            else if (targetBarricade != null)
            {
                var sel = Inventory.Instance != null ? Inventory.Instance.SelectedItem : null;
                bool hammer = sel != null && sel.id == Barricade.HammerId;
                promptLabel.text = hammer ? $"{Loc.T(breakText)} ({targetBarricade.Remaining})" : Loc.T(boardedText);   // 망치를 손에 들고 있을 때만 부수기
                world = targetBarricade.PromptPosition;
            }
            else if (targetMusic != null) { promptLabel.text = Loc.T(musicText); world = targetMusic.PromptPosition; }
            else if (targetDrawer != null) { promptLabel.text = Loc.T(targetDrawer.IsOpen ? closeText : openText); world = targetDrawer.Center; }
            else if (targetSpot != null) { promptLabel.text = Loc.T(hideText); world = targetSpot.Center; }
            else if (targetDoor.locked)
            {
                var sel = Inventory.Instance != null ? Inventory.Instance.SelectedItem : null;
                promptLabel.text = Loc.T(sel != null && sel.id == targetDoor.keyId ? unlockText : lockedText);   // 열쇠를 손에 들고 있을 때만 Unlock
                world = targetDoor.HandlePosition;
            }
            else { promptLabel.text = Loc.T(targetDoor.IsOpen ? closeText : openText); world = targetDoor.HandlePosition; }

            // 문고리(또는 숨는 곳 가운데) 위치에 [E] 키가 오도록
            Vector3 sp = cam.WorldToScreenPoint(world);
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
        promptRect.sizeDelta = new Vector2(420, 80);
        promptRect.pivot = new Vector2(52f / 420f, 0.5f);   // 키 아이콘 중심이 기준점 -> 문고리 위에 키가 옴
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
        keyE = tex; keyQ = Resources.Load<Texture2D>("UI/KeyPrompt_Q");
        if (keyQ == null) keyQ = keyE;
        keyImage = key.GetComponent<RawImage>();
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
        promptLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        promptLabel.color = new Color(0.95f, 0.92f, 0.85f);
        Loc.Bind(promptLabel);   // 한글이면 한글 글꼴
        label.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
    }
}
