using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Grandma House > Fix Rocking Chair
/// 씬의 western_rocking_chair 를 실제 크기(높이 1.1m)로 줄이고 거실 바닥 위에 놓음.
/// </summary>
public static class ChairSetupTool
{
    const float Height = 1.1f;
    static readonly Vector3 Spot = new Vector3(15.5f, 0f, -9.5f);   // 거실 위쪽 구석

    [MenuItem("Tools/Grandma House/3. 캐릭터/Fix Rocking Chair")]
    static void Fix()
    {
        var chair = GameObject.Find("western_rocking_chair");
        if (chair == null) { Debug.LogError("[Chair] western_rocking_chair 를 씬에서 찾을 수 없음"); return; }
        Undo.RecordObject(chair.transform, "Fix Rocking Chair");

        chair.name = "RockingChair";
        chair.transform.position = Spot;
        var b = Bounds(chair);
        if (b.size.y > 0.0001f) chair.transform.localScale *= Height / b.size.y;

        b = Bounds(chair);
        chair.transform.position += new Vector3(Spot.x - b.center.x, -b.min.y, Spot.z - b.center.z);

        foreach (var mf in chair.GetComponentsInChildren<MeshFilter>())
            if (mf.GetComponent<Collider>() == null) Undo.AddComponent<MeshCollider>(mf.gameObject).sharedMesh = mf.sharedMesh;

        Selection.activeGameObject = chair;
        EditorSceneManager.MarkSceneDirty(chair.scene);
        Debug.Log("[Chair] 흔들의자 크기/위치 맞춤 완료. 방향은 회전 도구(E)로 Y축만 돌려서 맞추세요.");
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
