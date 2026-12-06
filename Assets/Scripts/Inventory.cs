using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 인벤토리 (낡은 가방). Tab 으로 열고 닫음. 게임은 멈추지 않음 (할머니는 계속 움직임!)
/// 가방이 열려 있으면 마우스 커서가 나오고, 칸을 클릭 → 다른 칸 클릭 하면 두 칸의 아이템 위치가 바뀜.
/// 칸을 클릭한 뒤 가방 밖을 클릭하면 그 아이템을 발 앞 바닥에 내려놓음 (다시 E 로 주울 수 있음).
/// 아이템 줍기 / 쓰기는 ItemPickup, Door(잠긴 문), EscapeZone 이 호출.
/// 화면 아래 짧은 안내 문구(Toast)도 여기서 띄움.
/// 이미지: Assets/Resources/UI/InventoryBag, InventorySlot, Icon_Key, Icon_Cane
/// </summary>
public class Inventory : MonoBehaviour
{
    public const int SlotCount = 6;

    public class Item
    {
        public string id;          // "front_key", "cane_real", "cane_fake"
        public string displayName;
        public string icon;        // Resources/UI/ 안의 이미지 이름
        public string description = "";
        public int count = 1;      // 같은 아이템은 한 칸에 쌓임 (x2)
    }

    /// <summary>1~6 으로 고른 칸 (0~5)</summary>
    public int Selected { get; private set; }
    public Item SelectedItem => items[Selected];

    public static Inventory Instance { get; private set; }
    public static bool IsOpen { get; private set; }

    readonly Item[] items = new Item[SlotCount];   // 칸마다 하나 (빈 칸은 null) → 빈 칸으로도 옮길 수 있음
    readonly List<RawImage> slotFrames = new List<RawImage>();
    int picked = -1;   // 가방에서 클릭해서 집어 든 칸 (-1 없음)
    GameObject bagRoot;
    readonly List<RawImage> slotIcons = new List<RawImage>();
    readonly List<Text> slotNames = new List<Text>();
    readonly List<Text> slotCounts = new List<Text>();
    // 항상 보이는 아래쪽 단축 칸 (1~6)
    readonly List<RawImage> barIcons = new List<RawImage>();
    readonly List<Text> barCounts = new List<Text>();
    readonly List<RawImage> barFrames = new List<RawImage>();
    readonly List<Image> barTimers = new List<Image>();   // 칸 위에 시계방향으로 차오르는 타이머 (진짜 지팡이)
    string timerId; float timerFill = -1f; Color timerColor;
    Text bagDesc;
    GameObject crosshair;
    FirstPersonController player;
    Text toast;
    CanvasGroup toastGroup;
    Coroutine toastRoutine;
    Font font;

    public static Inventory EnsureExists()
    {
        if (Instance == null) Instance = new GameObject("Inventory").AddComponent<Inventory>();
        return Instance;
    }

    void Awake()
    {
        Instance = this;
        IsOpen = false;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Build();
        Refresh();
        bagRoot.SetActive(false);
        if (GetComponent<CaneTracker>() == null) gameObject.AddComponent<CaneTracker>();   // 진짜 지팡이 타이머
    }

    void OnDestroy() { if (Instance == this) { Instance = null; IsOpen = false; } }

    void Update()
    {
        // 화면 가운데 조준점: 일시정지 / 숨어 있을 때 / 컷신(조작 불가) 중엔 숨김
        if (player == null) player = FindFirstObjectByType<FirstPersonController>();
        if (crosshair != null)
            crosshair.SetActive(!PauseMenu.IsPaused && player != null && player.enabled && !HidingSpot.IsHidden(player));

        var kb = Keyboard.current;
        if (kb == null || PauseMenu.IsPaused || DevConsole.IsOpen) return;
        if (kb.tabKey.wasPressedThisFrame) SetOpen(!IsOpen);
        if (IsOpen && player != null && (!player.enabled || player.IsDead)) SetOpen(false);   // 숨기 / 죽음 등 조작 불가면 닫기
        if (IsOpen) HandleMouse();
        // 숫자 1~6 으로 칸 고르기
        Key[] keys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6 };
        for (int i = 0; i < keys.Length; i++)
            if (kb[keys[i]].wasPressedThisFrame) { Selected = i; Refresh(); }
        // 마우스 휠로도 칸 고르기 (아래로 = 다음 칸, 위로 = 이전 칸, 1번 / 6번에서 멈춤)
        var ms = Mouse.current;
        if (!IsOpen && ms != null)
        {
            float wheel = ms.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f)
            {
                int next = Mathf.Clamp(Selected + (wheel < 0f ? 1 : -1), 0, SlotCount - 1);
                if (next != Selected) { Selected = next; Refresh(); }
            }
        }
    }

    void SetOpen(bool open)
    {
        IsOpen = open;
        bagRoot.SetActive(open);
        if (tipRoot != null && !open) tipRoot.SetActive(false);
        picked = -1;
        FirstPersonController.SetCursorLocked(!open);   // 열면 마우스 커서로 클릭
        Refresh();
    }

    // 칸 클릭: 첫 클릭 = 집기, 두 번째 클릭 = 그 칸과 위치 바꾸기 (같은 칸 다시 클릭 = 취소)
    void HandleMouse()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;
        Vector2 pos = mouse.position.ReadValue();
        UpdateCarry(pos);
        UpdateTooltip(pos);
        bool left = mouse.leftButton.wasPressedThisFrame, right = mouse.rightButton.wasPressedThisFrame;
        if (!left && !right) return;
        int hit = -1;
        for (int i = 0; i < slotFrames.Count; i++)
            if (RectTransformUtility.RectangleContainsScreenPoint(slotFrames[i].rectTransform, pos, null)) { hit = i; break; }
        if (hit < 0)
        {
            // 집어 든 상태에서 가방 밖을 클릭 → 그 칸 아이템(쌓인 것 전부)을 발 앞 바닥에 내려놓음 (마크처럼)
            // 좌클릭 = 묶음 전부, 우클릭 = 1개만
            bool insideBag = RectTransformUtility.RectangleContainsScreenPoint(bagRoot.GetComponent<RectTransform>(), pos, null);
            if (picked >= 0 && !insideBag) { DropSlot(picked, right ? 1 : int.MaxValue); return; }
            if (left) { picked = -1; Refresh(); }
            return;
        }
        if (!left) return;   // 칸 위에서 우클릭은 아무것도 안 함

        if (picked < 0)
        {
            if (items[hit] != null) picked = hit;   // 빈 칸은 집을 수 없음
            Selected = hit;                        // 클릭한 칸을 손에 듦
        }
        else if (picked == hit) picked = -1;
        else
        {
            (items[picked], items[hit]) = (items[hit], items[picked]);
            if (Selected == picked) Selected = hit;   // 들고 있던 아이템은 계속 들고 있게
            else if (Selected == hit) Selected = picked;
            picked = -1;
        }
        Refresh();
    }

    // ------------------------------------------------------------------ 내려놓기
    void DropSlot(int i, int amount)
    {
        var it = items[i];
        if (it == null || player == null) { picked = -1; Refresh(); return; }
        int n = Mathf.Clamp(amount, 1, it.count);
        var one = new Item { id = it.id, displayName = it.displayName, icon = it.icon, description = it.description, count = n };
        if (!SpawnDropped(one)) { Toast("Can't drop that here."); Refresh(); return; }
        it.count -= n;
        if (it.count <= 0) { items[i] = null; picked = -1; }   // 다 던졌으면 손이 빔, 남았으면 계속 들고 있음 (우클릭 연타)
        Refresh();
    }

    // 마크처럼 앞으로 살짝 포물선을 그리며 던져짐 → 바닥에 멈추면 고정
    bool SpawnDropped(Item it)
    {
        if (HeldItem.GetTemplate(it.id) == null) return false;
        Transform pt = player.transform;
        Vector3 fwd = Vector3.ProjectOnPlane(pt.forward, Vector3.up).normalized;
        Vector3 origin = pt.position + Vector3.up * 1.1f;
        Vector3 start = origin + fwd * 0.45f;
        if (RayIgnoringPlayer(origin, fwd, 0.65f, out RaycastHit wall)) start = wall.point - fwd * 0.2f;   // 벽에 붙어 있으면 벽 앞에서
        Vector3 vel = fwd * 2.6f + Vector3.up * 1.6f;
        float yaw = Random.Range(0f, 360f);
        var pick = SpawnDrop(it.id, it.displayName, it.icon, it.description, it.count, start, vel, yaw, player.transform, false);
        if (pick == null) return false;
        WorldSync.ItemDropped(pick, start, vel, yaw);   // 멀티: 상대 화면에도 던져짐
        return true;
    }

    /// <summary>멀티: 잡혔을 때 가방 안 아이템을 전부 그 자리 바닥에 흩뿌림 (살아 있는 친구가 주울 수 있게).
    /// 내 몸과는 부딪히지 않아서 쓰러진 몸 위에 걸리지 않고 바닥까지 떨어짐</summary>
    public void ScatterAll()
    {
        if (player == null) player = FindFirstObjectByType<FirstPersonController>();
        if (player == null) return;
        var list = new System.Collections.Generic.List<int>();
        for (int i = 0; i < SlotCount; i++) if (items[i] != null && items[i].count > 0) list.Add(i);
        if (list.Count == 0) return;
        float baseAng = Random.Range(0f, 360f);
        Vector3 origin = player.transform.position + Vector3.up * 1.0f;
        for (int k = 0; k < list.Count; k++)
        {
            var it = items[list[k]];
            if (HeldItem.GetTemplate(it.id) == null) continue;
            float ang = baseAng + 360f * k / list.Count + Random.Range(-15f, 15f);
            Vector3 dir = Quaternion.Euler(0f, ang, 0f) * Vector3.forward;
            if (RayIgnoringPlayer(origin, dir, 0.9f, out _)) dir = -dir;      // 벽 쪽이면 반대로
            Vector3 start = origin + dir * 0.25f;
            Vector3 vel = dir * Random.Range(1.2f, 2.2f) + Vector3.up * Random.Range(1.8f, 2.5f);
            float yaw = Random.Range(0f, 360f);
            var pick = SpawnDrop(it.id, it.displayName, it.icon, it.description, it.count, start, vel, yaw, player.transform, false);
            if (pick == null) continue;
            WorldSync.ItemDropped(pick, start, vel, yaw);   // 친구 화면에도 같은 곳으로 떨어짐
            items[list[k]] = null;
        }
        picked = -1;
        Refresh();
    }

    /// <summary>가방에서 던진 아이템 만들기 (내가 던질 때 / 멀티에서 상대가 던진 걸 받을 때)</summary>
    public static ItemPickup SpawnDrop(string id, string displayName, string icon, string description, int count,
                                       Vector3 start, Vector3 vel, float yaw, Transform ignore, bool remoteCopy)
    {
        var tpl = HeldItem.GetTemplate(id);
        if (tpl == null) return null;
        var go = Instantiate(tpl);
        go.name = "Dropped_" + id;
        go.SetActive(true);
        go.transform.rotation = Quaternion.identity;
        go.transform.position = start;
        Bounds b = RenderBounds(go);
        go.transform.position += start - b.center;
        b = RenderBounds(go);
        var col = go.AddComponent<BoxCollider>();
        Vector3 sc = go.transform.lossyScale;
        col.center = go.transform.InverseTransformPoint(b.center);
        col.size = new Vector3(b.size.x / Mathf.Max(1e-4f, Mathf.Abs(sc.x)), b.size.y / Mathf.Max(1e-4f, Mathf.Abs(sc.y)), b.size.z / Mathf.Max(1e-4f, Mathf.Abs(sc.z))) + Vector3.one * 0.02f;
        go.transform.RotateAround(b.center, Vector3.up, yaw);
        if (ignore != null) foreach (var pc in ignore.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(col, pc);

        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.3f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.linearVelocity = vel;
        rb.angularVelocity = new Vector3(Mathf.Sin(yaw), 0.5f, Mathf.Cos(yaw)) * 1.5f;   // 양쪽 화면에서 같게
        go.AddComponent<DroppedItem>().remoteCopy = remoteCopy;

        var pick = go.AddComponent<ItemPickup>();
        pick.itemId = id; pick.displayName = displayName; pick.icon = icon; pick.description = description;
        pick.count = count;
        pick.alertsGrandma = false;   // 이미 한 번 주운 아이템 (지팡이 다시 주워도 또 화내지 않음)
        return pick;
    }

    // 집어 든 아이템 아이콘이 마우스를 따라다님
    RawImage carryIcon; Text carryCount;
    void UpdateCarry(Vector2 mousePos)
    {
        bool show = picked >= 0 && items[picked] != null;
        if (carryIcon == null) return;
        carryIcon.gameObject.SetActive(show);
        if (!show) return;
        carryIcon.rectTransform.position = mousePos;
        carryIcon.texture = slotIcons[picked].texture;
        carryCount.text = items[picked].count > 1 ? "x" + items[picked].count : "";
    }

    bool RayIgnoringPlayer(Vector3 from, Vector3 dir, float dist, out RaycastHit best)
    {
        best = default; float bd = float.MaxValue; bool got = false;
        foreach (var h in Physics.RaycastAll(from, dir, dist, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(player.transform)) continue;
            if (h.collider.GetComponentInParent<ItemPickup>() != null) continue;
            if (h.distance < bd) { bd = h.distance; best = h; got = true; }
        }
        return got;
    }

    static Bounds RenderBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }

    // ------------------------------------------------------------------ 아이템
    int IndexOf(string id) { for (int i = 0; i < SlotCount; i++) if (items[i] != null && items[i].id == id) return i; return -1; }

    public bool Add(Item item)
    {
        int idx = IndexOf(item.id);
        if (idx >= 0) items[idx].count += item.count;   // 같은 아이템은 쌓기
        else
        {
            int empty = System.Array.IndexOf(items, null);
            if (empty < 0) { Toast("My bag is full."); return false; }
            items[empty] = item;
        }
        Refresh();
        Toast(Loc.F("Picked up: {0}", Loc.T(item.displayName)));
        return true;
    }

    public bool Has(string id) { int i = IndexOf(id); return i >= 0 && items[i].count > 0; }
    public int Count(string id) { int i = IndexOf(id); return i >= 0 ? items[i].count : 0; }

    public bool Remove(string id)
    {
        int idx = IndexOf(id);
        if (idx < 0) return false;
        if (--items[idx].count <= 0) { items[idx] = null; if (picked == idx) picked = -1; }
        Refresh();
        return true;
    }

    void Refresh()
    {
        for (int i = 0; i < SlotCount; i++)
        {
            bool has = items[i] != null;
            slotIcons[i].enabled = has && i != picked;   // 집어 든 건 마우스에 붙어 있으니 칸에선 숨김
            slotNames[i].text = has ? Loc.T(items[i].displayName) : "";
            slotCounts[i].text = has && items[i].count > 1 ? "x" + items[i].count : "";
            barCounts[i].text = slotCounts[i].text;
            if (i == picked) slotCounts[i].text = "";
            if (has) slotIcons[i].texture = Resources.Load<Texture2D>("UI/" + items[i].icon);

            barIcons[i].enabled = has;
            if (has) barIcons[i].texture = slotIcons[i].texture;
            barFrames[i].color = i == Selected ? new Color(1f, 0.85f, 0.45f, 1f) : new Color(1f, 1f, 1f, 0.75f);
            barFrames[i].rectTransform.localScale = Vector3.one * (i == Selected ? 1.12f : 1f);
            // 가방 칸: 집어 든 칸은 주황, 손에 든 칸은 금색
            slotFrames[i].color = i == picked ? new Color(1f, 0.6f, 0.25f, 1f) : i == Selected ? new Color(1f, 0.88f, 0.55f, 1f) : Color.white;
            slotFrames[i].rectTransform.localScale = Vector3.one * (i == picked ? 1.08f : 1f);
        }
        if (carryIcon != null && (picked < 0 || items[picked] == null)) carryIcon.gameObject.SetActive(false);
        var sel = SelectedItem;
        if (bagDesc != null) bagDesc.text = sel != null ? Loc.T(sel.displayName) + (sel.description != "" ? "  -  " + Loc.T(sel.description) : "") : "";
    }

    // ------------------------------------------------------------------ 칸 타이머 (CaneTracker 가 매 프레임 설정)
    /// <summary>id 아이템이 든 단축 칸 위에 시계방향 타이머 (fill 0~1). fill &lt; 0 이면 숨김</summary>
    public void SetSlotTimer(string id, float fill, Color color)
    {
        timerId = id; timerFill = fill; timerColor = color;
        for (int i = 0; i < barTimers.Count; i++)
        {
            bool on = timerFill >= 0f && items[i] != null && items[i].id == timerId;
            barTimers[i].enabled = on;
            if (on) { barTimers[i].fillAmount = Mathf.Clamp01(timerFill); barTimers[i].color = timerColor; }
        }
    }

    static Sprite timerSprite;
    static Sprite TimerSprite()
    {
        if (timerSprite != null) return timerSprite;
        // 동그란 판 (가장자리 부드럽게)
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01((1f - d) * 12f)));
            }
        tex.Apply();
        timerSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        return timerSprite;
    }

    // ------------------------------------------------------------------ 안내 문구
    public static void Toast(string msg, float seconds = 2.5f)
    {
        var inv = EnsureExists();
        if (inv.toastRoutine != null) inv.StopCoroutine(inv.toastRoutine);
        inv.toastRoutine = inv.StartCoroutine(inv.ToastRoutine(msg, seconds));
    }

    IEnumerator ToastRoutine(string msg, float seconds)
    {
        toast.text = Loc.T(msg);
        for (float t = 0; t < 0.2f; t += Time.unscaledDeltaTime) { toastGroup.alpha = t / 0.2f; yield return null; }
        toastGroup.alpha = 1f;
        yield return new WaitForSecondsRealtime(seconds);
        for (float t = 0; t < 0.5f; t += Time.unscaledDeltaTime) { toastGroup.alpha = 1f - t / 0.5f; yield return null; }
        toastGroup.alpha = 0f;
    }

    // ------------------------------------------------------------------ UI
    void Build()
    {
        var canvasGo = new GameObject("InventoryCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 150;   // E 안내(100) 위, 일시정지(그보다 위) 아래
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        // 가방
        bagRoot = new GameObject("Bag", typeof(RectTransform), typeof(RawImage));
        bagRoot.transform.SetParent(canvasGo.transform, false);
        var br = bagRoot.GetComponent<RectTransform>();
        br.anchorMin = br.anchorMax = new Vector2(0.5f, 0f);
        br.pivot = new Vector2(0.5f, 0f);
        br.anchoredPosition = new Vector2(0, 60);
        br.sizeDelta = new Vector2(1100, 420);
        var bagImg = bagRoot.GetComponent<RawImage>();
        bagImg.texture = Resources.Load<Texture2D>("UI/InventoryBag");
        bagImg.color = new Color(1, 1, 1, 0.96f);
        bagImg.raycastTarget = false;

        var title = MakeText(bagRoot.transform, "BAG", 40, new Color(0.85f, 0.72f, 0.5f), TextAnchor.MiddleCenter);
        var tr = title.rectTransform; tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 1f);
        tr.anchoredPosition = new Vector2(0, -85); tr.sizeDelta = new Vector2(600, 60);
        var hint = MakeText(bagRoot.transform, "[Tab] close", 22, new Color(0.7f, 0.6f, 0.45f, 0.8f), TextAnchor.MiddleRight);
        var hr = hint.rectTransform; hr.anchorMin = hr.anchorMax = new Vector2(1f, 0f);
        hr.anchoredPosition = new Vector2(-190, 60); hr.sizeDelta = new Vector2(300, 40);
        var swapHint = MakeText(bagRoot.transform, "Click a slot, then another slot to move it  /  outside the bag: Left = drop all, Right = drop one", 20, new Color(0.7f, 0.6f, 0.45f, 0.8f), TextAnchor.MiddleCenter);
        var shr = swapHint.rectTransform; shr.anchorMin = shr.anchorMax = new Vector2(0.5f, 1f);
        shr.anchoredPosition = new Vector2(0, -122); shr.sizeDelta = new Vector2(700, 30);

        var slotTex = Resources.Load<Texture2D>("UI/InventorySlot");
        for (int i = 0; i < SlotCount; i++)
        {
            var slot = new GameObject("Slot" + i, typeof(RectTransform), typeof(RawImage));
            slot.transform.SetParent(bagRoot.transform, false);
            var sr = slot.GetComponent<RectTransform>();
            sr.anchorMin = sr.anchorMax = new Vector2(0f, 0.5f);
            sr.sizeDelta = new Vector2(150, 150);
            sr.anchoredPosition = new Vector2(155 + i * 162, -5);
            var si = slot.GetComponent<RawImage>(); si.texture = slotTex; si.raycastTarget = false;
            slotFrames.Add(si);

            var icon = new GameObject("Icon", typeof(RectTransform), typeof(RawImage));
            icon.transform.SetParent(slot.transform, false);
            var ir = icon.GetComponent<RectTransform>(); ir.sizeDelta = new Vector2(120, 120); ir.anchoredPosition = new Vector2(0, 8);
            var ii = icon.GetComponent<RawImage>(); ii.raycastTarget = false;
            slotIcons.Add(ii);

            var name = MakeText(slot.transform, "", 20, new Color(0.9f, 0.82f, 0.65f), TextAnchor.UpperCenter);
            var nr = name.rectTransform; nr.anchorMin = nr.anchorMax = new Vector2(0.5f, 0f);
            nr.pivot = new Vector2(0.5f, 1f); nr.anchoredPosition = new Vector2(0, -6); nr.sizeDelta = new Vector2(170, 50);
            slotNames.Add(name);

            var cnt = MakeText(slot.transform, "", 30, new Color(1f, 0.92f, 0.7f), TextAnchor.LowerRight);
            var cr = cnt.rectTransform; cr.anchorMin = Vector2.zero; cr.anchorMax = Vector2.one; cr.offsetMin = new Vector2(8, 8); cr.offsetMax = new Vector2(-12, -8);
            slotCounts.Add(cnt);
        }

        bagDesc = MakeText(bagRoot.transform, "", 24, new Color(0.85f, 0.75f, 0.55f), TextAnchor.MiddleCenter);
        var dr = bagDesc.rectTransform; dr.anchorMin = dr.anchorMax = new Vector2(0.5f, 0f);
        dr.anchoredPosition = new Vector2(-80, 60); dr.sizeDelta = new Vector2(700, 40);

        // 마우스를 따라다니는 집어 든 아이템 (가방 위에 그려짐)
        var carry = new GameObject("CarryIcon", typeof(RectTransform), typeof(RawImage));
        carry.transform.SetParent(bagRoot.transform, false);
        carryIcon = carry.GetComponent<RawImage>(); carryIcon.raycastTarget = false;
        carryIcon.rectTransform.sizeDelta = new Vector2(110, 110);
        carryCount = MakeText(carry.transform, "", 28, new Color(1f, 0.92f, 0.7f), TextAnchor.LowerRight);
        var ccr = carryCount.rectTransform; ccr.anchorMin = Vector2.zero; ccr.anchorMax = Vector2.one; ccr.offsetMin = new Vector2(0, -6); ccr.offsetMax = new Vector2(10, 0);
        carry.SetActive(false);
        BuildTooltip(canvasGo.transform);

        // ---- 항상 보이는 단축 칸 (화면 왼쪽 아래, 숫자 1~6) — 오른쪽 아래는 스태미나 바
        var bar = new GameObject("Hotbar", typeof(RectTransform));
        bar.transform.SetParent(canvasGo.transform, false);
        var barRt = bar.GetComponent<RectTransform>();
        barRt.anchorMin = barRt.anchorMax = new Vector2(0f, 0f); barRt.pivot = new Vector2(0f, 0f);
        barRt.anchoredPosition = new Vector2(30, 30); barRt.sizeDelta = new Vector2(6 * 92, 92);
        for (int i = 0; i < SlotCount; i++)
        {
            var f = new GameObject("Bar" + i, typeof(RectTransform), typeof(RawImage));
            f.transform.SetParent(bar.transform, false);
            var fr = f.GetComponent<RectTransform>(); fr.anchorMin = fr.anchorMax = new Vector2(0f, 0.5f);
            fr.sizeDelta = new Vector2(84, 84); fr.anchoredPosition = new Vector2(46 + i * 92, 0);
            var fi = f.GetComponent<RawImage>(); fi.texture = slotTex; fi.raycastTarget = false;
            barFrames.Add(fi);
            var ic = new GameObject("Icon", typeof(RectTransform), typeof(RawImage));
            ic.transform.SetParent(f.transform, false);
            var icr = ic.GetComponent<RectTransform>(); icr.sizeDelta = new Vector2(64, 64);
            var ici = ic.GetComponent<RawImage>(); ici.raycastTarget = false; barIcons.Add(ici);
            var tm = new GameObject("Timer", typeof(RectTransform), typeof(Image));
            tm.transform.SetParent(f.transform, false);
            var tmr = tm.GetComponent<RectTransform>(); tmr.sizeDelta = new Vector2(78, 78);
            var tmi = tm.GetComponent<Image>();
            tmi.sprite = TimerSprite();
            tmi.type = Image.Type.Filled; tmi.fillMethod = Image.FillMethod.Radial360;
            tmi.fillOrigin = (int)Image.Origin360.Top; tmi.fillClockwise = true;
            tmi.raycastTarget = false; tmi.enabled = false;
            barTimers.Add(tmi);
            var num = MakeText(f.transform, (i + 1).ToString(), 18, new Color(0.85f, 0.75f, 0.55f), TextAnchor.UpperLeft);
            var nr2 = num.rectTransform; nr2.anchorMin = Vector2.zero; nr2.anchorMax = Vector2.one; nr2.offsetMin = new Vector2(8, 4); nr2.offsetMax = new Vector2(-4, -6);
            var bc = MakeText(f.transform, "", 20, new Color(1f, 0.92f, 0.7f), TextAnchor.LowerRight);
            var bcr = bc.rectTransform; bcr.anchorMin = Vector2.zero; bcr.anchorMax = Vector2.one; bcr.offsetMin = new Vector2(4, 4); bcr.offsetMax = new Vector2(-8, -4);
            barCounts.Add(bc);
        }

        // 조준점 (화면 정가운데 작은 점, 테두리는 어둡게 해서 밝은 벽에서도 보이게)
        crosshair = new GameObject("Crosshair", typeof(RectTransform), typeof(RawImage));
        crosshair.transform.SetParent(canvasGo.transform, false);
        var cht = crosshair.GetComponent<RectTransform>();
        cht.anchorMin = cht.anchorMax = new Vector2(0.5f, 0.5f);
        cht.sizeDelta = new Vector2(12, 12);
        var chi = crosshair.GetComponent<RawImage>();
        chi.texture = MakeDot(32); chi.raycastTarget = false;

        // 안내 문구 (화면 아래 가운데, 가방보다 위)
        var tgo = new GameObject("Toast", typeof(RectTransform), typeof(CanvasGroup));
        tgo.transform.SetParent(canvasGo.transform, false);
        var trt = tgo.GetComponent<RectTransform>();
        trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0f);
        trt.anchoredPosition = new Vector2(0, 520); trt.sizeDelta = new Vector2(1200, 60);
        toastGroup = tgo.GetComponent<CanvasGroup>(); toastGroup.alpha = 0f; toastGroup.blocksRaycasts = false;
        toast = MakeText(tgo.transform, "", 34, new Color(0.95f, 0.88f, 0.72f), TextAnchor.MiddleCenter);
        toast.rectTransform.anchorMin = Vector2.zero; toast.rectTransform.anchorMax = Vector2.one;
        toast.rectTransform.offsetMin = toast.rectTransform.offsetMax = Vector2.zero;
    }

    static Texture2D MakeDot(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r)) / r;   // 0 가운데 ~ 1 가장자리
            float a = Mathf.Clamp01((1f - d) * 6f);                  // 바깥 테두리 부드럽게
            float white = Mathf.Clamp01((0.62f - d) * 8f);           // 안쪽은 흰색, 바깥 링은 검정
            tex.SetPixel(x, y, new Color(white, white * 0.95f, white * 0.88f, a * 0.85f));
        }
        tex.Apply();
        return tex;
    }

    // ------------------------------------------------------------------ 툴팁 (가방에서 아이템 위에 마우스를 올리면 이름 + 사용법)
    GameObject tipRoot;
    RectTransform tipRect, tipCanvas;
    Text tipName, tipBody;
    const float TipWidth = 430f;

    void BuildTooltip(Transform canvas)
    {
        tipCanvas = canvas as RectTransform;
        tipRoot = new GameObject("ItemTooltip", typeof(RectTransform), typeof(Image));
        tipRoot.transform.SetParent(canvas, false);
        tipRect = tipRoot.GetComponent<RectTransform>();
        tipRect.anchorMin = tipRect.anchorMax = new Vector2(0.5f, 0.5f);
        tipRect.pivot = new Vector2(0f, 1f);
        var bg = tipRoot.GetComponent<Image>();
        bg.color = new Color(0.07f, 0.05f, 0.04f, 0.93f);
        bg.raycastTarget = false;
        tipRoot.AddComponent<Outline>().effectColor = new Color(0.6f, 0.45f, 0.25f, 0.8f);

        tipName = MakeText(tipRoot.transform, "", 27, new Color(1f, 0.85f, 0.55f), TextAnchor.UpperLeft);
        var nr = tipName.rectTransform; nr.anchorMin = nr.anchorMax = new Vector2(0f, 1f); nr.pivot = new Vector2(0f, 1f);
        nr.anchoredPosition = new Vector2(16, -12); nr.sizeDelta = new Vector2(TipWidth - 32, 36);
        tipName.fontStyle = FontStyle.Bold;

        tipBody = MakeText(tipRoot.transform, "", 21, new Color(0.9f, 0.84f, 0.72f), TextAnchor.UpperLeft);
        var br = tipBody.rectTransform; br.anchorMin = br.anchorMax = new Vector2(0f, 1f); br.pivot = new Vector2(0f, 1f);
        br.anchoredPosition = new Vector2(16, -52);
        tipBody.horizontalOverflow = HorizontalWrapMode.Wrap;
        tipBody.verticalOverflow = VerticalWrapMode.Overflow;
        tipRoot.SetActive(false);
    }

    void UpdateTooltip(Vector2 screenPos)
    {
        if (tipRoot == null) return;
        int hover = -1;
        for (int i = 0; i < slotFrames.Count; i++)
            if (RectTransformUtility.RectangleContainsScreenPoint(slotFrames[i].rectTransform, screenPos, null)) { hover = i; break; }
        bool show = IsOpen && picked < 0 && hover >= 0 && items[hover] != null;
        if (tipRoot.activeSelf != show) tipRoot.SetActive(show);
        if (!show) return;

        var it = items[hover];
        var data = ItemDatabase.Get(it.id);   // ScriptableObject 데이터 (없으면 아이템에 적힌 설명)
        tipName.text = Loc.T(data != null && !string.IsNullOrEmpty(data.displayName) ? data.displayName : it.displayName);
        tipBody.text = data != null ? data.LocalUsage : Loc.T(it.description);   // 한국어면 데이터의 한국어 사용법

        // 글 길이에 맞춰 상자 높이
        float bodyW = TipWidth - 32f;
        var settings = tipBody.GetGenerationSettings(new Vector2(bodyW, 0f));
        float bodyH = tipBody.cachedTextGeneratorForLayout.GetPreferredHeight(tipBody.text, settings) / tipBody.pixelsPerUnit;
        tipBody.rectTransform.sizeDelta = new Vector2(bodyW, bodyH);
        tipRect.sizeDelta = new Vector2(TipWidth, 52f + bodyH + 16f);

        // 마우스 오른쪽 아래에 (화면 밖으로 나가면 반대쪽으로)
        RectTransformUtility.ScreenPointToLocalPointInRectangle(tipCanvas, screenPos, null, out var local);
        Vector2 half = tipCanvas.rect.size * 0.5f;
        Vector2 p = local + new Vector2(22f, -22f);
        if (p.x + tipRect.sizeDelta.x > half.x) p.x = local.x - 22f - tipRect.sizeDelta.x;
        if (p.y - tipRect.sizeDelta.y < -half.y) p.y = local.y + 22f + tipRect.sizeDelta.y;
        tipRect.anchoredPosition = p;
        tipRect.SetAsLastSibling();
    }

    Text MakeText(Transform parent, string s, int size, Color c, TextAnchor anchor)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text), typeof(Outline));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = font; t.fontSize = size; t.color = c; t.alignment = anchor; t.text = s;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.raycastTarget = false;
        Loc.Bind(t, s);   // 언어 설정
        go.GetComponent<Outline>().effectColor = new Color(0, 0, 0, 0.85f);
        return t;
    }
}

/// <summary>가방에서 던진 아이템: 바닥에 멈추면 물리를 끄고 그 자리에 고정 (밀려다니지 않게)</summary>
public class DroppedItem : MonoBehaviour
{
    /// <summary>멀티: 상대가 던진 걸 내 화면에 보여 주는 복사본 (멈춘 자리는 상대가 알려 줌)</summary>
    public bool remoteCopy;
    Rigidbody rb;
    float still, life;
    void Awake() { rb = GetComponent<Rigidbody>(); }
    void FixedUpdate()
    {
        if (rb == null || rb.isKinematic) { enabled = false; return; }
        life += Time.fixedDeltaTime;
        still = rb.linearVelocity.sqrMagnitude < 0.01f && rb.angularVelocity.sqrMagnitude < 0.05f ? still + Time.fixedDeltaTime : 0f;
        if (still > 0.3f || life > 6f)
        {
            rb.isKinematic = true; enabled = false;
            if (remoteCopy) return;
            var pick = GetComponent<ItemPickup>();
            if (pick != null && pick.itemId == CaneTracker.CaneId) CaneTracker.OnCaneDropped(transform.position);   // 진짜 지팡이 놓은 곳으로 할머니가 걸어옴
            if (pick != null) WorldSync.ItemSettled(pick);   // 멀티: 멈춘 자리를 상대에게 알려 줌
        }
    }
}
