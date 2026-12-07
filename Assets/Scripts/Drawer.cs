using System.Collections;
using UnityEngine;

/// <summary>
/// 서랍. E 로 열고 닫음. 가구 몸통 중심에서 서랍 쪽(앞쪽)으로 미끄러져 나옴.
/// 안에 아이템(ItemPickup)을 넣어두면 서랍과 같이 움직임.
/// </summary>
public class Drawer : MonoBehaviour
{
    [Tooltip("얼마나 빠지는지 (서랍 깊이 대비 비율)")]
    public float openAmount = 0.65f;
    public float speed = 6f;
    [Tooltip("튀어나온 서랍도 최소한 이만큼은 열림 (서랍 깊이 대비 비율)")]
    public float minOpenAmount = 0.25f;

    public bool IsOpen { get; private set; }
    Vector3 closedPos, openPos;
    Coroutine moving;

    public Vector3 Center => Bounds().center;
    /// <summary>서랍이 빠지는 앞쪽 방향</summary>
    public Vector3 Front { get; private set; }
    /// <summary>서랍 범위 (안에 든 아이템 제외)</summary>
    public Bounds DrawerBounds => Bounds();

    void Start()
    {
        // 좁은 상자 안은 손전등 소프트 섀도우가 통째로 덮어 안이 안 보인다. 이 메시만 그림자를 안 받게 해서 비춘 안쪽이 보이게.
        foreach (var r in GetComponentsInChildren<Renderer>())
            r.receiveShadows = false;

        Bounds mine = Bounds();
        // 가구 전체(서랍이 달린 물체) 중심 → 서랍 중심 방향 = 앞쪽
        Transform furniture = transform.parent != null ? transform.parent : transform;
        var spot = GetComponentInParent<HidingSpot>();
        if (spot != null) furniture = spot.transform;
        Bounds all = BoundsOf(furniture);
        Vector3 dir = Vector3.ProjectOnPlane(mine.center - all.center, Vector3.up);
        // 손잡이가 있으면 "서랍 몸통 → 손잡이" 방향이 정확한 앞쪽 (옆에 달린 서랍도 앞으로 빠지게)
        Renderer handle = null, body = null;
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            string n = r.name.ToLower();
            if (n.Contains("handle") || n.Contains("ruchka")) handle = r;
            else if (r.GetComponentInParent<ItemPickup>() == null && body == null) body = r;
        }
        if (handle != null && body != null) dir = Vector3.ProjectOnPlane(handle.bounds.center - body.bounds.center, Vector3.up);
        if (dir.sqrMagnitude < 1e-4f) dir = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        dir = Mathf.Abs(dir.x) > Mathf.Abs(dir.z) ? new Vector3(Mathf.Sign(dir.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(dir.z));
        float depth = Mathf.Abs(Vector3.Dot(mine.size, new Vector3(Mathf.Abs(dir.x), 0, Mathf.Abs(dir.z))));
        Front = dir;
        closedPos = transform.position;
        // 원래부터 몸통 밖으로 튀어나와 있는 서랍은 조금만 열림 (안쪽에 서랍 길이의 35% 이상은 남게)
        float dist = depth * openAmount;
        if (BodyFront(furniture, dir, out float bodyFront))
        {
            float drawerBack = Vector3.Dot(mine.center, dir) - depth * 0.5f;
            float inside = bodyFront - drawerBack;   // 지금 몸통 안에 들어가 있는 길이
            dist = Mathf.Clamp(inside - depth * 0.35f, depth * minOpenAmount, dist);
        }
        openPos = closedPos + dir * dist;
    }

    public void Toggle()
    {
        IsOpen = !IsOpen;
        if (moving != null) StopCoroutine(moving);
        moving = StartCoroutine(Move(IsOpen ? openPos : closedPos));
        WorldSync.DrawerChanged(this);   // 멀티: 상대 화면에서도 열고 닫힘
    }

    IEnumerator Move(Vector3 target)
    {
        while ((transform.position - target).sqrMagnitude > 0.00001f)
        {
            transform.position = Vector3.Lerp(transform.position, target, Time.deltaTime * speed);
            yield return null;
        }
        transform.position = target;
        moving = null;
    }

    /// <summary>아이템을 서랍 안에 넣음 (서랍 바닥 가운데)</summary>
    public void PutInside(Transform item)
    {
        Bounds b = Bounds();
        item.SetParent(transform, true);
        var rs = item.GetComponentsInChildren<Renderer>();
        Bounds ib = rs.Length > 0 ? rs[0].bounds : new Bounds(item.position, Vector3.zero);
        foreach (var r in rs) ib.Encapsulate(r.bounds);
        item.position += new Vector3(b.center.x, b.min.y + b.size.y * 0.25f, b.center.z) - new Vector3(ib.center.x, ib.min.y, ib.center.z);
    }

    Bounds Bounds()
    {
        bool any = false; Bounds b = new Bounds(transform.position, Vector3.one * 0.1f);
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r.GetComponentInParent<ItemPickup>() != null) continue;   // 안에 든 아이템은 제외
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    // 가구 몸통(서랍 제외)의 앞면 위치 (dir 방향)
    static bool BodyFront(Transform furniture, Vector3 dir, out float front)
    {
        front = float.MinValue; bool any = false;
        foreach (var r in furniture.GetComponentsInChildren<Renderer>())
        {
            if (r.GetComponentInParent<Drawer>() != null || r.GetComponentInParent<ItemPickup>() != null) continue;
            var b = r.bounds;
            front = Mathf.Max(front, Vector3.Dot(b.center, dir) + Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(dir.x), 0, Mathf.Abs(dir.z)))));
            any = true;
        }
        return any;
    }

    static Bounds BoundsOf(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.one);
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }
}
