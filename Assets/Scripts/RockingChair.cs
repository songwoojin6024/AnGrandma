using UnityEngine;

/// <summary>흔들의자를 앞뒤로 천천히 흔듦. seatPoint 의 오른쪽 축을 기준으로 바닥 가운데를 중심으로 회전.</summary>
public class RockingChair : MonoBehaviour
{
    public Transform seatPoint;
    public float angle = 5f;
    public float speed = 1.3f;

    Vector3 pivot;
    float current;
    float phase;   // 흔든 진행도 (속도를 바꿔도 튀지 않게 누적)

    void Start()
    {
        var rs = GetComponentsInChildren<Renderer>();
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        pivot = new Vector3(b.center.x, b.min.y, b.center.z);
    }

    void Update()
    {
        if (seatPoint == null) return;
        phase += Time.deltaTime * speed;
        float target = Mathf.Sin(phase) * angle;
        transform.RotateAround(pivot, seatPoint.right, target - current);
        current = target;
    }
}
