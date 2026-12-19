using UnityEngine;

// 과제 지점. 트리거 콜라이더에 붙이고, 플레이어(CharacterController가 있는 오브젝트)가 들어오면 Entered로 알린다.
public class TaskStation : MonoBehaviour
{
    // 대본의 과제 번호(1~14).
    public int TaskNumber;
    // 과제 중 카메라가 옮겨 갈 고정 시점.
    public Transform CameraPoint;
    // 글 과제에서 다가갈 모니터(없으면 CameraPoint만 쓴다). 과제 화면은 이 모니터의 화면으로 보인다.
    public MonitorScreen Screen;
    // 선택이 끝난 뒤 잠깐 보여 줄 시점(없으면 건너뛴다). 예: 6번에서 열차가 움직이는 장면.
    // 암전 컷으로 들어가고 나온다. AfterSeconds는 그 시점에 머무는 시간(밝아지는 시간 포함, 앞뒤 암전 제외).
    public Transform AfterPoint;
    public float AfterSeconds = 3.2f;
    // true면 한 번 들어온 뒤로는 다시 알리지 않는다(ResetStation으로 되돌림).
    public bool FireOnce = true;

    bool fired;

    // 플레이어가 어느 과제 지점에든 들어오면 올라오는 이벤트.
    public static event System.Action<TaskStation> Entered;

    // 이미 알렸는가.
    public bool HasFired => fired;

    // 글 과제에서 카메라가 설 자리: 모니터가 있으면 그 ViewPoint, 없으면 CameraPoint.
    public Transform FormViewPoint => Screen != null && Screen.ViewPoint != null ? Screen.ViewPoint : CameraPoint;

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
