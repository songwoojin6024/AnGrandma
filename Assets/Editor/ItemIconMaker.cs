using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools → Grandma House → 4. 게임 → Make Cane Icon / Make Key Icon
/// 지팡이 / 열쇠 3D 모델을 카메라로 찍어서 인벤토리 아이콘(Resources/UI/Icon_Cane.png, Icon_Key.png)을 새로 만듦.
///  - 대각선으로 눕히고 (손잡이가 오른쪽 위), 배경은 투명
///  - 검은 배경 / 흰 배경으로 두 번 찍어서 투명도를 계산 → 어떤 렌더 설정이든 깔끔하게 투명
/// 원래 아이콘은 Icon_..._old.png 로 한 번 백업해 둠.
/// </summary>
public static class ItemIconMaker
{
    const string CaneModel = "Assets/Models/cane/walking_stick_snake.glb";
    const string KeyModel = "Assets/Models/Key/rust_key.glb";
    const string CaneOut = "Assets/Resources/UI/Icon_Cane.png";
    const string KeyOut = "Assets/Resources/UI/Icon_Key.png";
    const int Size = 512;
    const int Layer = 31;

    [MenuItem("Tools/Grandma House/4. 게임/Make Cane Icon (지팡이 아이콘 찍기)")]
    static void MakeCaneIcon() => Make(CaneModel, CaneOut, new Vector3(1f, 1f, 0f), true, false);

    // 열쇠: 고리는 왼쪽 아래, 이빨은 오른쪽 위 (살짝 기울임), 넓은 면이 정면
    [MenuItem("Tools/Grandma House/4. 게임/Make Key Icon (열쇠 아이콘 찍기)")]
    static void MakeKeyIcon() => Make(KeyModel, KeyOut, new Vector3(1f, 0.35f, 0f), false, true);

    static void Make(string modelPath, string outPath, Vector3 dir, bool handleAtDir, bool faceFlat)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (asset == null) { Debug.LogError("[Icon] 모델 없음: " + modelPath); return; }

        // 백업 (처음 한 번만)
        string backup = outPath.Replace(".png", "_old.png");
        if (File.Exists(outPath) && !File.Exists(backup)) AssetDatabase.CopyAsset(outPath, backup);

        var tex = Render(asset, dir, handleAtDir, faceFlat);
        File.WriteAllBytes(outPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
        var ti = AssetImporter.GetAtPath(outPath) as TextureImporter;
        if (ti != null && !ti.alphaIsTransparency) { ti.alphaIsTransparency = true; ti.SaveAndReimport(); }
        Debug.Log("[Icon] 아이콘을 새로 만들었어요: " + outPath + " (원래 것은 " + Path.GetFileName(backup) + ")");
    }

    /// <summary>모델을 화면 방향 dir 로 눕혀서 찍음 (손잡이 = 넓은 쪽이 dir 쪽 끝)</summary>
    static Texture2D Render(GameObject asset, Vector3 dir, bool handleAtDir, bool faceFlat)
    {
        Vector3 farAway = new Vector3(0f, -5000f, 0f);   // 집 조명에 영향 안 받게 멀리
        var root = new GameObject("__IconRoot") { hideFlags = HideFlags.HideAndDontSave };
        root.transform.position = farAway;
        var model = (GameObject)Object.Instantiate(asset, root.transform);
        model.hideFlags = HideFlags.HideAndDontSave;
        model.transform.localPosition = Vector3.zero;
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;

        // 1) 가장 긴 축을 dir 방향으로
        Bounds b = BoundsOf(root);
        Vector3 longAxis = b.size.x >= b.size.y && b.size.x >= b.size.z ? Vector3.right : b.size.y >= b.size.z ? Vector3.up : Vector3.forward;
        dir = dir.normalized;
        model.transform.rotation = Quaternion.FromToRotation(longAxis, dir) * model.transform.rotation;
        // 2) 손잡이(옆으로 더 넓게 퍼진 끝)가 원하는 쪽 끝에 오게
        bool handleNowAtDir = EndSpread(root, dir) >= EndSpread(root, -dir);
        if (handleNowAtDir != handleAtDir)
            model.transform.rotation = Quaternion.AngleAxis(180f, Vector3.forward) * model.transform.rotation;
        // 3) 막대 축으로 돌려서 잘 보이는 면이 정면에 오게
        if (faceFlat)
        {
            // 화면에 보이는 면적이 가장 넓은 각도 (납작한 열쇠는 넓은 면이 정면)
            float best = -1f, bestAng = 0f;
            var baseRot = model.transform.rotation;
            for (float ang = 0f; ang < 180f; ang += 10f)
            {
                model.transform.rotation = Quaternion.AngleAxis(ang, dir) * baseRot;
                var bb = BoundsOf(root);
                float area = bb.size.x * bb.size.y / Mathf.Max(0.0001f, bb.size.z + 0.05f * bb.size.magnitude);
                if (area > best) { best = area; bestAng = ang; }
            }
            model.transform.rotation = Quaternion.AngleAxis(bestAng, dir) * baseRot;
        }
        else model.transform.rotation = Quaternion.AngleAxis(35f, dir) * model.transform.rotation;
        b = BoundsOf(root);

        // 카메라 (정면에서 직교 투영)
        var camGo = new GameObject("__IconCam") { hideFlags = HideFlags.HideAndDontSave };
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.cullingMask = 1 << Layer;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = 100f;
        cam.allowHDR = false;
        cam.allowMSAA = true;
        float extent = Mathf.Max(b.extents.x, b.extents.y);
        cam.orthographicSize = extent * 1.12f;
        cam.transform.position = b.center - Vector3.forward * (b.extents.z + 5f);
        cam.transform.rotation = Quaternion.identity;

        // 조명 (위 왼쪽에서 주광 + 아래에서 약한 보조광)
        var key = MakeLight(Quaternion.Euler(35f, 30f, 0f), 1.4f, new Color(1f, 0.93f, 0.82f));
        var fill = MakeLight(Quaternion.Euler(-20f, -150f, 0f), 0.5f, new Color(0.75f, 0.8f, 1f));

        var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
        cam.targetTexture = rt;
        var black = Capture(cam, rt, Color.black);
        var white = Capture(cam, rt, Color.white);

        // 검은 배경 / 흰 배경 차이로 투명도 계산
        var outTex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        var pb = black.GetPixels(); var pw = white.GetPixels(); var po = new Color[pb.Length];
        for (int i = 0; i < pb.Length; i++)
        {
            float a = 1f - Mathf.Clamp01(((pw[i].r - pb[i].r) + (pw[i].g - pb[i].g) + (pw[i].b - pb[i].b)) / 3f);
            po[i] = a > 0.003f ? new Color(pb[i].r / a, pb[i].g / a, pb[i].b / a, a) : new Color(0, 0, 0, 0);
        }
        outTex.SetPixels(po);
        outTex.Apply();

        cam.targetTexture = null;
        rt.Release();
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(black);
        Object.DestroyImmediate(white);
        Object.DestroyImmediate(key);
        Object.DestroyImmediate(fill);
        Object.DestroyImmediate(camGo);
        Object.DestroyImmediate(root);
        return outTex;
    }

    static Texture2D Capture(Camera cam, RenderTexture rt, Color bg)
    {
        cam.backgroundColor = bg;
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var t = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        t.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
        t.Apply();
        RenderTexture.active = prev;
        return t;
    }

    static GameObject MakeLight(Quaternion rot, float intensity, Color color)
    {
        var go = new GameObject("__IconLight") { hideFlags = HideFlags.HideAndDontSave };
        go.transform.rotation = rot;
        var l = go.AddComponent<Light>();
        l.type = LightType.Directional;
        l.intensity = intensity;
        l.color = color;
        l.cullingMask = 1 << Layer;
        l.shadows = LightShadows.None;
        return go;
    }

    static Bounds BoundsOf(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // dir 쪽 끝 15% 구간의 정점들이 옆으로 얼마나 퍼져 있는지 (손잡이 찾기)
    static float EndSpread(GameObject go, Vector3 dir)
    {
        Bounds b = BoundsOf(go);
        float half = Vector3.Dot(b.extents, new Vector3(Mathf.Abs(dir.x), Mathf.Abs(dir.y), Mathf.Abs(dir.z)));
        float cut = Vector3.Dot(b.center, dir) + half * 0.7f;
        float maxSide = 0f;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            var m = mf.sharedMesh; if (m == null) continue;
            var v = m.vertices;
            for (int i = 0; i < v.Length; i += 4)
            {
                var w = mf.transform.TransformPoint(v[i]);
                if (Vector3.Dot(w, dir) < cut) continue;
                var side = Vector3.ProjectOnPlane(w - b.center, dir).magnitude;
                if (side > maxSide) maxSide = side;
            }
        }
        return maxSide;
    }
}
