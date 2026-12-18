using UnityEngine;

// 미닫이 문. 스스로 GameFlow를 보지 않고 WorldBridge가 알려 준다.
//  OpenAfterTask: 그 과제가 끝나면 연다(0이면 안 씀).
//  OpenOnTask + OpenOnAction: 그 과제에서 그 행동이 받아들여지면 연다(예: 4, "left").
// 한 판이 다시 시작되면 WorldBridge가 ResetDoor로 닫는다.
public class WorldDoor : MonoBehaviour
{
    public int OpenAfterTask;
    public int OpenOnTask;
    public string OpenOnAction = "";
    public bool OpenAtStart;

    // 열릴 때 움직일 거리(월드 기준).
    public Vector3 Slide = new Vector3(1.4f, 0f, 0f);
    public float Seconds = 0.5f;

    public bool IsOpen { get; private set; }

    Vector3 closedPos;
    bool hasClosedPos;
    float blend;

    void Awake()
    {
        RememberClosed();
        if (OpenAtStart) Open();
    }

    void RememberClosed()
    {
        if (hasClosedPos) return;
        closedPos = transform.position;
        hasClosedPos = true;
    }

    public void Open() { RememberClosed(); IsOpen = true; }

    public void Close() { RememberClosed(); IsOpen = false; }

    // 닫힌 자리에 바로 되돌린다.
    public void ResetDoor()
    {
        RememberClosed();
        IsOpen = OpenAtStart;
        blend = IsOpen ? 1f : 0f;
        transform.position = closedPos + Slide * blend;
    }

    public void NotifyAction(int task, string actionId)
    {
        if (OpenOnTask <= 0 || task != OpenOnTask || string.IsNullOrEmpty(OpenOnAction)) return;
        if (string.Equals(OpenOnAction.Trim(), actionId, System.StringComparison.OrdinalIgnoreCase)) Open();
    }

    public void NotifyTaskEnded(int task)
    {
        if (OpenAfterTask > 0 && task == OpenAfterTask) Open();
    }

    void Update()
    {
        float goal = IsOpen ? 1f : 0f;
        if (Mathf.Approximately(blend, goal)) return;
        blend = Mathf.MoveTowards(blend, goal, Time.deltaTime / Mathf.Max(0.01f, Seconds));
        transform.position = closedPos + Slide * Mathf.SmoothStep(0f, 1f, blend);
    }
}
