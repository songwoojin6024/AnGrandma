using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 인벤토리 (낡은 가방). Tab 으로 열고 닫음. 게임은 멈추지 않음 (할머니는 계속 움직임!)
/// 가방이 열려 있으면 마우스 커서가 나오고, 칸을 클릭 → 다른 칸 클릭 하면 두 칸의 아이템 위치가 바뀜.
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
    }

    void OnDestroy() { if (Instance == this) { Instance = null; IsOpen = false; } }

    void Update()
    {
        // 화면 가운데 조준점: 일시정지 / 숨어 있을 때 / 컷신(조작 불가) 중엔 숨김
        if (player == null) player = FindFirstObjectByType<FirstPersonController>();
        if (crosshair != null)
            crosshair.SetActive(!PauseMenu.IsPaused && player != null && player.enabled && !HidingSpot.IsHidden(player));

        var kb = Keyboard.current;
        if (kb == null || PauseMenu.IsPaused) return;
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
        picked = -1;
        FirstPersonController.SetCursorLocked(!open);   // 열면 마우스 커서로 클릭
        Refresh();
    }

    // 칸 클릭: 첫 클릭 = 집기, 두 번째 클릭 = 그 칸과 위치 바꾸기 (같은 칸 다시 클릭 = 취소)
    void HandleMouse()
    {
        var mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
        Vector2 pos = mouse.position.ReadValue();
        int hit = -1;
        for (int i = 0; i < slotFrames.Count; i++)
            if (RectTransformUtility.RectangleContainsScreenPoint(slotFrames[i].rectTransform, pos, null)) { hit = i; break; }
        if (hit < 0) { picked = -1; Refresh(); return; }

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
        Toast("Picked up: " + item.displayName);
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
            slotIcons[i].enabled = has;
            slotNames[i].text = has ? items[i].displayName : "";
            slotCounts[i].text = has && items[i].count > 1 ? "x" + items[i].count : "";
            if (has) slotIcons[i].texture = Resources.Load<Texture2D>("UI/" + items[i].icon);

            barIcons[i].enabled = has;
            if (has) barIcons[i].texture = slotIcons[i].texture;
            barCounts[i].text = slotCounts[i].text;
            barFrames[i].color = i == Selected ? new Color(1f, 0.85f, 0.45f, 1f) : new Color(1f, 1f, 1f, 0.75f);
            barFrames[i].rectTransform.localScale = Vector3.one * (i == Selected ? 1.12f : 1f);
            // 가방 칸: 집어 든 칸은 주황, 손에 든 칸은 금색
            slotFrames[i].color = i == picked ? new Color(1f, 0.6f, 0.25f, 1f) : i == Selected ? new Color(1f, 0.88f, 0.55f, 1f) : Color.white;
            slotFrames[i].rectTransform.localScale = Vector3.one * (i == picked ? 1.08f : 1f);
        }
        var sel = SelectedItem;
        if (bagDesc != null) bagDesc.text = sel != null ? sel.displayName + (sel.description != "" ? "  -  " + sel.description : "") : "";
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
        toast.text = msg;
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
        var swapHint = MakeText(bagRoot.transform, "Click a slot, then another slot to move it", 20, new Color(0.7f, 0.6f, 0.45f, 0.8f), TextAnchor.MiddleCenter);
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

    Text MakeText(Transform parent, string s, int size, Color c, TextAnchor anchor)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text), typeof(Outline));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = font; t.fontSize = size; t.color = c; t.alignment = anchor; t.text = s;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.raycastTarget = false;
        go.GetComponent<Outline>().effectColor = new Color(0, 0, 0, 0.85f);
        return t;
    }
}
