using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 현관 바깥쪽. 진짜 지팡이를 가진 채로 여기까지 나가면 탈출 성공.
/// (현관 문 두 짝은 Door 의 locked 로 잠겨 있고, 각각 현관 열쇠 1개로 열림)
/// </summary>
public class EscapeZone : MonoBehaviour
{
    [Tooltip("현관 문 기준 바깥 방향 (월드)")]
    public Vector3 outward = Vector3.back;
    public float width = 3f;
    public float depth = 1.2f;

    bool done;
    float msgCooldown;

    void Update()
    {
        if (done) return;
        msgCooldown -= Time.deltaTime;
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
        {
            Vector3 d = p.transform.position - transform.position;
            float along = Vector3.Dot(d, outward.normalized);
            float side = Vector3.Dot(d, Vector3.Cross(Vector3.up, outward.normalized));
            if (along < 0f || along > depth + 3f || Mathf.Abs(side) > width) continue;

            var inv = Inventory.EnsureExists();
            if (inv.Has("cane_real")) { StartCoroutine(Win(p)); return; }
            if (msgCooldown <= 0f)
            {
                Inventory.Toast(inv.Has("cane_fake") ? "This cane is fake... I need Grandma's REAL cane!" : "I can't leave without Grandma's cane!");
                msgCooldown = 3f;
            }
        }
    }

    IEnumerator Win(FirstPersonController p)
    {
        done = true;
        foreach (var fp in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None)) fp.enabled = false;
        var c = new GameObject("EscapeCanvas", typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 300;
        var bg = new GameObject("BG", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(c.transform, false);
        var br = bg.GetComponent<RectTransform>(); br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one;
        var img = bg.GetComponent<Image>();
        var txt = new GameObject("Text", typeof(RectTransform), typeof(Text));
        txt.transform.SetParent(c.transform, false);
        var tr = txt.GetComponent<RectTransform>(); tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
        var t = txt.GetComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.text = "YOU ESCAPED!\n<size=40>with Grandma's cane</size>"; t.fontSize = 90; t.alignment = TextAnchor.MiddleCenter;
        t.color = new Color(0.95f, 0.85f, 0.6f);
        for (float k = 0; k < 1.5f; k += Time.deltaTime) { img.color = new Color(0, 0, 0, k / 1.5f * 0.85f); yield return null; }
        yield return new WaitForSeconds(4f);
        var scene = SceneManager.GetActiveScene();
        if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
#if UNITY_EDITOR
        else UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#endif
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(0, 1, 0, 0.4f);
        Gizmos.DrawWireCube(transform.position + outward.normalized * (depth * 0.5f), new Vector3(width, 2f, width));
    }
}
