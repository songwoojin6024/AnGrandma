using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 게임 시작할 때 집 바닥을 읽어서 할머니가 걸어 다닐 NavMesh 를 만듦 (별도 패키지 없이).
/// 문짝, 플레이어, 할머니는 제외해서 문이 닫혀 있어도 문 위치로 길이 이어짐 (할머니가 문을 열고 지나감).
/// </summary>
[DefaultExecutionOrder(-100)]
public class NavMeshBaker : MonoBehaviour
{
    public static Bounds HouseBounds { get; private set; }

    [Tooltip("집 전체를 담는 부모 오브젝트 (GrandmaHouse)")]
    public Transform houseRoot;
    public float agentRadius = 0.25f;
    public float agentHeight = 1.6f;
    public float stepHeight = 0.35f;
    [Tooltip("에디터에서 미리 구운 NavMesh (Tools > Grandma House > Bake NavMesh). 있으면 이걸 사용")]
    public NavMeshData bakedData;
    public Bounds bakedBounds;

    void Awake()
    {
        if (bakedData != null)
        {
            HouseBounds = bakedBounds;
            navInstance = NavMesh.AddNavMeshData(bakedData);
            return;
        }
        var data = Build(out Bounds hb);
        HouseBounds = hb;
        if (data != null) navInstance = NavMesh.AddNavMeshData(data);
    }

    NavMeshDataInstance navInstance;
    void OnDestroy() { navInstance.Remove(); }   // 플레이 종료 시 정리 (leaked navmesh 경고 방지)

    /// <summary>집을 읽어서 NavMeshData 를 만듦 (에디터 굽기 / 실행 중 굽기 공용)</summary>
    public NavMeshData Build(out Bounds houseBounds)
    {
        houseBounds = default;
        if (houseRoot == null) houseRoot = GameObject.Find("GrandmaHouse")?.transform;
        if (houseRoot == null) { Debug.LogError("[NavMesh] GrandmaHouse 를 찾을 수 없음"); return null; }

        var rs = houseRoot.GetComponentsInChildren<Renderer>();
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        houseBounds = b;
        b.Expand(2f);

        var markups = new List<NavMeshBuildMarkup>();
        foreach (var d in FindObjectsByType<Door>(FindObjectsSortMode.None))
            markups.Add(new NavMeshBuildMarkup { root = d.transform, ignoreFromBuild = true });
        foreach (var p in FindObjectsByType<FirstPersonController>(FindObjectsSortMode.None))
            markups.Add(new NavMeshBuildMarkup { root = p.transform, ignoreFromBuild = true });
        foreach (var g in FindObjectsByType<GrandmaAI>(FindObjectsSortMode.None))
            markups.Add(new NavMeshBuildMarkup { root = g.transform, ignoreFromBuild = true });

        var sources = new List<NavMeshBuildSource>();
        NavMeshBuilder.CollectSources(b, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);

        var settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = agentRadius;
        settings.agentHeight = agentHeight;
        settings.agentClimb = stepHeight;

        var data = NavMeshBuilder.BuildNavMeshData(settings, sources, b, Vector3.zero, Quaternion.identity);
        Debug.Log($"[NavMesh] 생성 완료 (소스 {sources.Count}개)");
        return data;
    }
}
