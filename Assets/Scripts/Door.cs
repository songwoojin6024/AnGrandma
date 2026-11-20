using System.Collections;
using UnityEngine;

/// <summary>
/// 문짝(small_door, big_door_left/right 등)에 붙이는 스크립트.
/// 시작할 때 문 가장자리에 경첩(Hinge)을 자동으로 만들고, Toggle() 하면 그 경첩을 축으로 열리고 닫힘.
///  - 외문: 문고리 반대쪽이 경첩
///  - 양문: 두 문짝의 바깥쪽 가장자리가 경첩 (가운데가 갈라짐)
///  - 여는 사람 기준으로 항상 "앞쪽(밀어서)" 열림
/// </summary>
public class Door : MonoBehaviour
{
    public enum HingeSide { Auto, Min, Max }

    [Tooltip("열리는 각도")]
    public float openAngle = 90f;
    [Tooltip("열리는 속도")]
    public float speed = 4f;
    [Tooltip("Auto: 외문은 문고리 반대쪽, 양문은 바깥쪽. 경첩이 잘못된 쪽이면 Min/Max 로 직접 지정")]
    public HingeSide hingeSide = HingeSide.Auto;
    [Tooltip("문고리 높이 (문 높이 대비 비율). [E] 안내가 이 높이에 뜸")]
    [Range(0f, 1f)] public float handleHeight = 0.62f;

    public bool IsOpen { get; private set; }

    [Tooltip("가구 문 (냉장고 등): 여는 사람 쪽으로 열리고, 할머니는 길 가다 열지 않음")]
    public bool furnitureDoor;

    [Header("잠금 (현관)")]
    [Tooltip("잠겨 있으면 keyId 아이템이 있어야 열 수 있음. 열쇠는 쓰면 없어짐")]
    public bool locked;
    public string keyId = "front_key";

    /// <summary>열쇠로 잠금 해제 시도. 성공하면 true</summary>
    public bool TryUnlock()
    {
        if (!locked) return true;
        var inv = Inventory.EnsureExists();
        if (!inv.Remove(keyId)) { Inventory.Toast("It's locked. I need a key."); StartCoroutine(Rattle()); return false; }
        locked = false;
        Inventory.Toast("Unlocked!");
        return true;
    }

    // 잠긴 문 덜컹거림
    IEnumerator Rattle()
    {
        if (hinge == null || moving != null) yield break;
        Quaternion start = hinge.rotation;
        for (float t = 0; t < 0.3f; t += Time.deltaTime)
        {
            hinge.rotation = start * Quaternion.Euler(0, Mathf.Sin(t * 60f) * 1.5f, 0);
            yield return null;
        }
        hinge.rotation = start;
    }

    /// <summary>문고리 위치(월드). 문이 열려도 문짝을 따라 움직임. [E] 안내 표시에 사용.</summary>
    public Vector3 HandlePosition => transform.TransformPoint(handleLocal);

    Transform hinge;
    Quaternion closedRot, openRot;   // 월드 회전 (부모가 뒤집혀 있어도 안전하게)
    Coroutine moving;
    Vector3 handleLocal;

    void Awake()
    {
        Bounds b = GetBounds(transform);

        // 문 폭 방향 = 월드 X/Z 중 더 긴 쪽
        Vector3 widthAxis = b.size.x > b.size.z ? Vector3.right : Vector3.forward;
        float half = Vector3.Dot(b.extents, widthAxis);

        // 이 에셋의 외문은 문고리가 Min 쪽에 있어서 경첩은 Max 쪽
        bool atMax = hingeSide != HingeSide.Min;
        if (hingeSide == HingeSide.Auto)
        {
            var partner = FindPartnerLeaf();
            if (partner != null)
            {
                // 양문: 두 문짝의 가운데에서 먼 쪽이 경첩
                float mid = (Vector3.Dot(b.center, widthAxis) + Vector3.Dot(GetBounds(partner).center, widthAxis)) * 0.5f;
                atMax = Vector3.Dot(b.center, widthAxis) > mid;
            }
        }

        Vector3 pivot = b.center + widthAxis * (atMax ? half : -half);
        pivot.y = b.min.y;

        hinge = new GameObject(name + "_Hinge").transform;
        hinge.SetPositionAndRotation(pivot, Quaternion.identity);
        hinge.SetParent(transform.parent, true);
        transform.SetParent(hinge, true);

        closedRot = hinge.rotation;
        openRot = closedRot;

        // 문고리 = 경첩 반대쪽 가장자리 근처, 높이는 handleHeight 비율
        Vector3 handle = b.center + widthAxis * (atMax ? -half * 0.75f : half * 0.75f);
        handle.y = b.min.y + b.size.y * handleHeight;
        handleLocal = transform.InverseTransformPoint(handle);
    }

    /// <summary>viewerPos(여는 사람 위치) 기준으로 앞쪽으로 열리거나 닫힘</summary>
    public void Toggle(Vector3 viewerPos)
    {
        if (locked) return;   // 잠긴 문은 할머니도 못 엶 (현관)
        if (!IsOpen)
        {
            // +각도/-각도 중 문짝이 여는 사람에게서 멀어지는 쪽을 고름
            Vector3 c = GetBounds(transform).center;
            Vector3 away = c - viewerPos; away.y = 0f;
            Vector3 rel = c - hinge.position;
            Vector3 movedPlus = Quaternion.Euler(0f, openAngle, 0f) * rel - rel;
            float sign = Vector3.Dot(movedPlus, away) >= 0f ? 1f : -1f;
            if (furnitureDoor) sign = -sign;   // 가구 문은 내 쪽으로 당겨서 엶
            openRot = Quaternion.Euler(0f, sign * openAngle, 0f) * closedRot;
        }

        IsOpen = !IsOpen;
        if (moving != null) StopCoroutine(moving);
        moving = StartCoroutine(RotateTo(IsOpen ? openRot : closedRot));
    }

    public void Toggle()
    {
        var cam = Camera.main;
        Toggle(cam != null ? cam.transform.position : transform.position + transform.forward);
    }

    IEnumerator RotateTo(Quaternion target)
    {
        while (Quaternion.Angle(hinge.rotation, target) > 0.5f)
        {
            hinge.rotation = Quaternion.Slerp(hinge.rotation, target, Time.deltaTime * speed);
            yield return null;
        }
        hinge.rotation = target;
        moving = null;
    }

    Transform FindPartnerLeaf()
    {
        // 상대 문짝이 먼저 경첩 밑으로 옮겨졌을 수도 있으니 부모 아래 전체에서 Door 를 찾음
        if (transform.parent == null) return null;
        foreach (var d in transform.parent.GetComponentsInChildren<Door>())
            if (d != this) return d.transform;
        return null;
    }

    static Bounds GetBounds(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
