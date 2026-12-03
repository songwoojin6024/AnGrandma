using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 탈출 엔딩 (흔들의자 엔딩)
///  1) 현관을 나가 몇 걸음 걸으면 1~2걸음 사이에 화면이 검게 바뀜
///  2) 텅 빈 거실, 흔들의자가 혼자 천천히 흔들림
///  3) 지팡이를 잃은 할머니가 비틀거리며 들어와 의자에 털썩 앉음 → 의자가 크게 흔들림
///  4) "삐걱... 흔들의자가 다시 움직인다."  → 화면이 어두워지고 YOU ESCAPED
///  5) 이번 탈출 시간 (최고 기록이면 NEW RECORD!) → MAIN MENU 를 누르면 메인 메뉴로
/// EscapeZone 이 EscapeEnding.Play(player) 로 시작.
/// </summary>
public class EscapeEnding : MonoBehaviour
{
    public static bool Playing { get; private set; }

    // 엔딩 장면 밝기 (1 = 그대로). 낮을수록 어둡고, 의자 근처만 촛불처럼 은은하게
    const float EndingLightScale = 0.22f;
    const float EndingVignette = 0.82f;

    const string MainMenuScene = "MainMenu";

    FirstPersonController player;
    float escapeTime;   // 게임 시작부터 탈출까지 (일시정지 시간 제외)
    Canvas canvas;
    Image fade;
    Text endText;

    public static void Play(FirstPersonController p)
    {
        if (Playing) return;
        Playing = true;
        var go = new GameObject("EscapeEnding");
        var e = go.AddComponent<EscapeEnding>();
        e.player = p;
        e.escapeTime = Time.timeSinceLevelLoad;   // 시간은 게임 중엔 안 보이고 끝나고만 보여 줌
        e.StartCoroutine(e.Run());
    }

    void OnDestroy() { Playing = false; }

    IEnumerator Run()
    {
        GrandmaAI.EndGame();   // 할머니 멈춤, 심장소리 끊김
        BuildUI();

        // 1) 아직 걸을 수 있는 채로 1~2걸음 동안 화면이 검게
        yield return Fade(0f, 1f, 0.9f);

        if (player != null)
        {
            player.enabled = false;
            foreach (var c in player.GetComponentsInChildren<Camera>(true)) c.enabled = false;
            foreach (var l in player.GetComponentsInChildren<AudioListener>(true)) l.enabled = false;
        }
        HideHud();
        HideItems();

        var grandma = GrandmaAI.Instance;
        var chair = FindFirstObjectByType<RockingChair>();
        if (grandma == null || grandma.seatPoint == null)
        {
            yield return EndCard();
            yield break;
        }

        // 2) 의자 정면에서 비스듬히 비추는 카메라 (처음 버전 각도)
        Transform seat = grandma.seatPoint;
        DarkenScene(seat.position);
        Vector3 seatFwd = Vector3.ProjectOnPlane(seat.forward, Vector3.up).normalized;
        Vector3 seatRight = Vector3.Cross(Vector3.up, seatFwd);

        Vector3 look = seat.position + Vector3.up * 0.55f;
        Vector3 camDir = (seatFwd - seatRight * 0.45f).normalized;
        float camDist = 2.8f;
        if (Physics.Raycast(look, camDir, out RaycastHit hit, camDist + 0.3f, ~0, QueryTriggerInteraction.Ignore))
            camDist = Mathf.Max(1.4f, hit.distance - 0.3f);
        Vector3 camStart = look + camDir * camDist + Vector3.up * 0.55f;
        Vector3 camEnd = look + camDir * (camDist - 0.5f) + Vector3.up * 0.45f;   // 천천히 다가감

        // 할머니는 화면 오른쪽(카메라 쪽으로 조금 앞)에서 출발 → 등을 보이며 의자 쪽으로 걸어감
        Vector3 camRight = Vector3.Cross(Vector3.up, -camDir).normalized;   // 카메라 기준 오른쪽
        Vector3 rightSide = new Vector3(seat.position.x, seat.position.y, seat.position.z) + camRight * 3.2f + camDir * 1.0f;
        Vector3 start = grandma.EndingStartPoint(rightSide, camDir);

        var camGo = new GameObject("EndingCamera", typeof(Camera), typeof(AudioListener));
        var cam = camGo.GetComponent<Camera>();
        cam.fieldOfView = 50f;
        cam.nearClipPlane = 0.05f;
        camGo.transform.position = camStart;
        camGo.transform.LookAt(look);
        StartCoroutine(Dolly(camGo.transform, camStart, camEnd, look, 16f));

        bool puppet = grandma.IsPuppet;   // 멀티 참가자: 할머니는 방장 화면 그대로 따라옴
        if (!puppet) grandma.PrepareEnding(start, seat.position);

        // 텅 빈 의자가 혼자 흔들리는 장면
        yield return Fade(1f, 0f, 1.4f);
        yield return new WaitForSeconds(2.5f);

        // 3) 할머니가 비틀거리며 들어와 털썩 앉음
        bool sat = false;
        if (!puppet) grandma.StartCoroutine(grandma.EndingWalkAndSit(() => sat = true));
        float wait = 0f;
        // 참가자: 방장 할머니가 의자에 거의 다 와서 앉을 때까지 (최대 15초)
        while (!sat && wait < 15f)
        {
            wait += Time.deltaTime;
            if (puppet && wait > 1f && Vector3.Distance(grandma.transform.position, seat.position) < 0.35f) sat = true;
            yield return null;
        }

        if (chair != null) StartCoroutine(BigRock(chair));
        yield return new WaitForSeconds(0.9f);

        // 4) 문구 → 어두워짐 → YOU ESCAPED
        string msg = Loc.Pick(GrandmaAI.SitDownMessageEn, string.IsNullOrEmpty(grandma.sitDownMessage) ? "삐걱... 흔들의자가 다시 움직인다." : grandma.sitDownMessage);
        AmbientMessage.Show(msg);
        yield return new WaitForSeconds(3.5f);
        yield return Fade(0f, 1f, 2f);   // 문구는 검은 화면 위에 남았다가 사라짐
        yield return new WaitForSeconds(2.2f);
        yield return EndCard();
    }

    // 엔딩은 어둡게: 모든 조명 / 주변광을 낮추고, 의자 위에만 작은 불빛 + 화면 가장자리 어둡게
    void DarkenScene(Vector3 seatPos)
    {
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            l.intensity *= EndingLightScale;
        RenderSettings.ambientIntensity *= EndingLightScale;
        RenderSettings.ambientLight *= EndingLightScale;
        RenderSettings.ambientSkyColor *= EndingLightScale;
        RenderSettings.ambientEquatorColor *= EndingLightScale;
        RenderSettings.ambientGroundColor *= EndingLightScale;
        RenderSettings.reflectionIntensity *= EndingLightScale;

        var lg = new GameObject("EndingCandle");
        lg.transform.position = seatPos + Vector3.up * 1.9f;
        var candle = lg.AddComponent<Light>();
        candle.type = LightType.Point;
        candle.color = new Color(1f, 0.62f, 0.32f);
        candle.range = 3.2f;
        candle.intensity = 1.6f;
        candle.shadows = LightShadows.Soft;
        lg.AddComponent<LightFlicker>().interval = new Vector2(4f, 10f);

        // 화면 가장자리 어둡게 (페이드 아래)
        var v = new GameObject("Vignette", typeof(RectTransform), typeof(RawImage));
        v.transform.SetParent(canvas.transform, false);
        v.transform.SetSiblingIndex(0);
        var vr = v.GetComponent<RectTransform>();
        vr.anchorMin = Vector2.zero; vr.anchorMax = Vector2.one;
        vr.offsetMin = new Vector2(-40, -40); vr.offsetMax = new Vector2(40, 40);
        var vi = v.GetComponent<RawImage>();
        vi.texture = MakeVignette(256);
        vi.color = new Color(1, 1, 1, EndingVignette);
        vi.raycastTarget = false;
    }

    static Texture2D MakeVignette(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f) / size - 0.5f, dy = (y + 0.5f) / size - 0.5f;
            float d = Mathf.Sqrt(dx * dx + dy * dy) / 0.7071f;
            tex.SetPixel(x, y, new Color(0, 0, 0, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, d))));
        }
        tex.Apply();
        return tex;
    }

    IEnumerator EndCard()
    {
        fade.color = Color.black;
        endText.gameObject.SetActive(true);
        for (float t = 0f; t < 1.5f; t += Time.unscaledDeltaTime)
        {
            SetTextAlpha(Mathf.SmoothStep(0f, 1f, t / 1.5f));
            endText.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.08f, 1f, t / 1.5f);
            yield return null;
        }
        SetTextAlpha(1f);
        yield return new WaitForSecondsRealtime(0.8f);

        // 탈출 시간 (+ 최고 기록이면 NEW RECORD!)
        bool record = EscapeRecord.Submit(escapeTime);
        var font = endText.font;
        var timeText = MakeText(canvas.transform, Loc.F("ESCAPE TIME   {0}", EscapeRecord.Format(escapeTime)), font, 46, new Color(0.85f, 0.78f, 0.64f, 0f), new Vector2(0, -170));
        Text recText = record ? MakeText(canvas.transform, "NEW RECORD!", font, 40, new Color(0.95f, 0.72f, 0.3f, 0f), new Vector2(0, -235)) : null;
        for (float t = 0f; t < 0.8f; t += Time.unscaledDeltaTime)
        {
            float a = Mathf.SmoothStep(0f, 1f, t / 0.8f);
            SetAlpha(timeText, a);
            if (recText != null) SetAlpha(recText, a);
            yield return null;
        }
        SetAlpha(timeText, 1f);
        if (recText != null) SetAlpha(recText, 1f);
        yield return new WaitForSecondsRealtime(0.6f);

        // MAIN MENU 버튼 (마우스 클릭 또는 Enter / Space)
        var menuText = MakeText(canvas.transform, "MAIN MENU", font, 52, new Color(0.78f, 0.7f, 0.58f, 0f), new Vector2(0, -350));
        var line = new GameObject("Line", typeof(RectTransform), typeof(Image));
        line.transform.SetParent(menuText.transform, false);
        var lr = line.GetComponent<RectTransform>();
        lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
        lr.anchoredPosition = new Vector2(0, -32);
        var lineImg = line.GetComponent<Image>();
        lineImg.raycastTarget = false;
        lineImg.color = new Color(0.95f, 0.85f, 0.7f, 0f);
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;

        float hover = 0f, shown = 0f, time = 0f;
        while (true)
        {
            float dt = Time.unscaledDeltaTime;
            time += dt;
            if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            shown = Mathf.MoveTowards(shown, 1f, dt * 1.5f);
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            float w = menuText.preferredWidth + 40f;
            Vector2 mp = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            Vector2 local;
            bool over = mouse != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(menuText.rectTransform, mp, null, out local)
                        && Mathf.Abs(local.x) < w * 0.5f && Mathf.Abs(local.y) < 45f;
            hover = Mathf.MoveTowards(hover, over ? 1f : 0f, dt * 6f);
            float h = hover * hover * (3f - 2f * hover);
            menuText.color = Color.Lerp(new Color(0.78f, 0.7f, 0.58f, shown), new Color(1f, 0.93f, 0.8f, shown), h);
            lr.sizeDelta = new Vector2(w * h, 3f);
            lineImg.color = new Color(0.95f, 0.85f, 0.7f, 0.8f * h * shown);
            if (recText != null) recText.rectTransform.localScale = Vector3.one * (1f + 0.04f * Mathf.Sin(time * 4f));   // NEW RECORD! 살짝 두근거림

            bool click = over && mouse != null && mouse.leftButton.wasPressedThisFrame;
            bool key = kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame);
            if (shown > 0.6f && (click || key)) break;
            yield return null;
        }

        // 전부 어두워지며 메인 메뉴로
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime)
        {
            float a = 1f - t;
            SetTextAlpha(a); SetAlpha(timeText, a); SetAlpha(menuText, a);
            if (recText != null) SetAlpha(recText, a);
            lineImg.color = new Color(0.95f, 0.85f, 0.7f, 0f);
            yield return null;
        }
        yield return new WaitForSecondsRealtime(0.3f);
        LoadMainMenu();
    }

    static void SetAlpha(Text t, float a) { var c = t.color; c.a = a; t.color = c; }

    void SetTextAlpha(float a)
    {
        var c = endText.color; c.a = a; endText.color = c;
        foreach (var t in endText.GetComponentsInChildren<Text>()) { var cc = t.color; cc.a = a * (t == endText ? 1f : 0.8f); t.color = cc; }
    }

    // 앉을 때 의자가 조금 더 크게 흔들렸다가 원래대로 (속도는 그대로)
    static IEnumerator BigRock(RockingChair chair)
    {
        float baseAngle = chair.angle;
        for (float t = 0f; t < 3f; t += Time.deltaTime)
        {
            float k = 1f - t / 3f;
            chair.angle = baseAngle * (1f + 0.6f * k * k);
            yield return null;
        }
        chair.angle = baseAngle;
    }

    static IEnumerator Dolly(Transform cam, Vector3 from, Vector3 to, Vector3 look, float time)
    {
        for (float t = 0f; t < time && cam != null; t += Time.deltaTime)
        {
            cam.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / time));
            cam.rotation = Quaternion.Slerp(cam.rotation, Quaternion.LookRotation(look - cam.position), Time.deltaTime * 4f);
            yield return null;
        }
    }

    IEnumerator Fade(float from, float to, float time)
    {
        for (float t = 0f; t < time; t += Time.unscaledDeltaTime)
        {
            fade.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / time)));
            yield return null;
        }
        fade.color = new Color(0f, 0f, 0f, to);
    }

    // 엔딩 장면에 아이템이 안 보이게: 바닥 / 가구 위 아이템, 설치한 곰덫, 접시 조각, 날아가던 물건, 달걀 얼룩
    static void HideItems()
    {
        foreach (var p in FindObjectsByType<ItemPickup>(FindObjectsSortMode.None)) p.gameObject.SetActive(false);
        foreach (var t in FindObjectsByType<BearTrap>(FindObjectsSortMode.None)) t.gameObject.SetActive(false);
        foreach (var s in FindObjectsByType<PlateShard>(FindObjectsSortMode.None)) s.gameObject.SetActive(false);
        foreach (var e in FindObjectsByType<EggProjectile>(FindObjectsSortMode.None)) e.gameObject.SetActive(false);
        foreach (var e in FindObjectsByType<PlateProjectile>(FindObjectsSortMode.None)) e.gameObject.SetActive(false);
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            if (r.name == "EggSplat") r.gameObject.SetActive(false);
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.name == "DrawerHintLight") l.gameObject.SetActive(false);   // 서랍 틈 빛도 끔
    }

    // 인벤토리 칸, E 안내 등 화면 UI 숨기기 (엔딩 화면과 분위기 문구만 남김)
    void HideHud()
    {
        foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (c == canvas || c.isRootCanvas == false) continue;
            if (c.GetComponentInParent<AmbientMessage>() != null) continue;
            c.enabled = false;
        }
    }

    void BuildUI()
    {
        var go = new GameObject("EndingCanvas", typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 140;   // 분위기 문구(150) 는 이 위에 보이게
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        var f = new GameObject("Fade", typeof(RectTransform), typeof(Image));
        f.transform.SetParent(go.transform, false);
        var fr = f.GetComponent<RectTransform>(); fr.anchorMin = Vector2.zero; fr.anchorMax = Vector2.one; fr.offsetMin = new Vector2(-40, -40); fr.offsetMax = new Vector2(40, 40);   // 화면보다 살짝 크게 (가장자리 줄 방지)
        fade = f.GetComponent<Image>();
        fade.color = new Color(0, 0, 0, 0);
        fade.raycastTarget = false;

        var font = Resources.Load<Font>("Fonts/Cinzel");
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        endText = MakeText(go.transform, "YOU ESCAPED", font, 110, new Color(0.9f, 0.82f, 0.66f, 0f), new Vector2(0, 30));
        var sub = MakeText(endText.transform, "with Grandma's cane", font, 40, new Color(0.65f, 0.58f, 0.48f, 0f), new Vector2(0, -110));
        sub.rectTransform.anchorMin = sub.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        endText.gameObject.SetActive(false);
    }

    static Text MakeText(Transform parent, string s, Font font, int size, Color c, Vector2 pos)
    {
        var go = new GameObject(s, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var r = go.GetComponent<RectTransform>();
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = pos;
        r.sizeDelta = new Vector2(1600, size * 1.6f);
        var t = go.GetComponent<Text>();
        t.font = font; t.text = s; t.fontSize = size; t.color = c;
        Loc.Bind(t, s);   // 언어 설정
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    static void LoadMainMenu()
    {
        Time.timeScale = 1f;
        if (Application.CanStreamedLevelBeLoaded(MainMenuScene)) { SceneManager.LoadScene(MainMenuScene); return; }
#if UNITY_EDITOR
        foreach (var guid in UnityEditor.AssetDatabase.FindAssets(MainMenuScene + " t:Scene"))
        {
            var path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileNameWithoutExtension(path) != MainMenuScene) continue;
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            return;
        }
#endif
        var scene = SceneManager.GetActiveScene();
        SceneManager.LoadScene(scene.buildIndex >= 0 ? scene.buildIndex : 0);
    }
}
