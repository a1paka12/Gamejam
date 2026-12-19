using UnityEngine;

// 과제 11 입력 상태를 옆 모니터에 띄운다. 11번이 시작되면 "beat" 화면의 대기(0),
// 첫 press가 받아들여지면 측정 중(1), 둘째 press면 기록(2). 과제가 끝나면 "idle"로 돌린다.
// 지난 시간은 띄우지 않는다(시간 감각이 과제다). Screen이 비면 아무 일도 하지 않는다.
// GameFlow.Instance의 공개 이벤트만 듣는다.
public class PlayBeatStatus : MonoBehaviour
{
    public MonitorScreen Screen;
    public int TaskNumber = 11;
    public string PressAction = "press";

    GameFlow flow;
    int presses;
    bool active;

    void Update()
    {
        if (flow == null) Subscribe();
    }

    void OnDisable() { Unsubscribe(); }
    void OnDestroy() { Unsubscribe(); }

    void Subscribe()
    {
        var gf = GameFlow.Instance;
        if (gf == null || gf == flow) return;
        Unsubscribe();
        flow = gf;
        flow.TaskStarted += OnTaskStarted;
        flow.TaskEnded += OnTaskEnded;
        flow.ActionReceived += OnActionReceived;
    }

    void Unsubscribe()
    {
        if (flow == null) return;
        flow.TaskStarted -= OnTaskStarted;
        flow.TaskEnded -= OnTaskEnded;
        flow.ActionReceived -= OnActionReceived;
        flow = null;
    }

    void OnTaskStarted(int n)
    {
        if (n == TaskNumber)
        {
            presses = 0;
            active = true;
            if (Screen == null) return;
            Screen.SetMode("beat");
            Screen.SetBeatState(0);
        }
        else if (active)
        {
            // 끝 알림을 놓친 채 다음 과제로 넘어갔으면 평소 화면으로 돌린다.
            active = false;
            if (Screen != null) Screen.SetMode("idle");
        }
    }

    void OnActionReceived(int task, string id)
    {
        if (!active || task != TaskNumber || string.IsNullOrEmpty(id)) return;
        if (!string.Equals(id.Trim(), PressAction, System.StringComparison.OrdinalIgnoreCase)) return;
        presses = Mathf.Min(presses + 1, 2);
        if (Screen != null) Screen.SetBeatState(presses);
    }

    void OnTaskEnded(int n)
    {
        if (n != TaskNumber || !active) return;
        active = false;
        if (Screen != null) Screen.SetMode("idle");
    }
}
