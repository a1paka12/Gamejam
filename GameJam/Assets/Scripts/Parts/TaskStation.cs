using UnityEngine;

// 과제 지점. 트리거 콜라이더에 붙이고, 플레이어(CharacterController가 있는 오브젝트)가 들어오면 Entered로 알린다.
public class TaskStation : MonoBehaviour
{
    // 대본의 과제 번호(1~14).
    public int TaskNumber;
    // 과제 중 카메라가 옮겨 갈 고정 시점.
    public Transform CameraPoint;
    // true면 한 번 들어온 뒤로는 다시 알리지 않는다(ResetStation으로 되돌림).
    public bool FireOnce = true;

    bool fired;

    // 플레이어가 어느 과제 지점에든 들어오면 올라오는 이벤트.
    public static event System.Action<TaskStation> Entered;

    // 이미 알렸는가.
    public bool HasFired => fired;

    // 다시 알릴 수 있게 되돌린다.
    public void ResetStation() => fired = false;

    void Reset()
    {
        var col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Awake()
    {
        var col = GetComponent<Collider>();
        if (col == null)
            Debug.LogWarning($"TaskStation {name}: 트리거 콜라이더가 없습니다.", this);
        else if (!col.isTrigger)
            col.isTrigger = true;
    }

    void OnTriggerEnter(Collider other)
    {
        if (other == null || !isActiveAndEnabled) return;
        if (FireOnce && fired) return;
        if (other.GetComponentInParent<CharacterController>() == null) return;

        fired = true;
        Entered?.Invoke(this);
    }
}
