using UnityEngine;

/// <summary>
/// 아이템(열쇠)을 숨길 수 있는 자리 표시. 냉장고 문 안쪽처럼 서랍이 아닌 곳에 씀.
/// 부모(냉장고 문 등)를 따라 움직임. GameSetup 이 서랍과 함께 후보로 사용.
/// </summary>
public class ItemSpot : MonoBehaviour
{
    public void PutInside(Transform item)
    {
        item.SetParent(transform, true);
        var rs = item.GetComponentsInChildren<Renderer>();
        Bounds ib = rs.Length > 0 ? rs[0].bounds : new Bounds(item.position, Vector3.zero);
        foreach (var r in rs) ib.Encapsulate(r.bounds);
        item.position += transform.position - new Vector3(ib.center.x, ib.min.y, ib.center.z);
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(transform.position + Vector3.up * 0.02f, new Vector3(0.12f, 0.04f, 0.12f));
        Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 0.25f);   // 찾기 쉽게 위로 선
    }
}
