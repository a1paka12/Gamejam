using UnityEngine;
using UnityEngine.InputSystem;

// 과제 6 레버. 손잡이의 Clickable(ActionId "grab")을 누르면 잡고(WorldBridge가 "grab"을 넘긴다),
// 누르고 있는 동안 레버가 스스로 내려온다(HoldSeconds 동안 누르고 있으면 끝까지). 아래로 끌면 그만큼 더 빨리 내려온다.
// 끝까지 내려오면 "pull"을 보낸다. 그 전에 놓으면 제자리로 돌아간다(잡았다 놓은 것으로만 남는다).
// 마우스를 정확히 얼마나 끌었는지에 기대지 않는다: 화면 해상도와 마우스 감도에 따라 당겨지지 않던 문제 때문.
// 이 컴포넌트는 레버 축(Pivot)에 붙인다. 축의 로컬 X를 중심으로 돈다.
public class WorldLever : MonoBehaviour
{
    public int TaskNumber = 6;
    public string PullAction = "pull";
    // 손잡이에 붙은 Clickable.
    public Clickable Handle;

    public float UpAngle = -35f;
    public float DownAngle = 35f;
    // 이 각도를 넘기면 당긴 것으로 본다.
    public float PullAngle = 28f;
    // 누르고만 있어도 이 시간이면 위에서 PullAngle까지 내려온다.
    public float HoldSeconds = 0.7f;
    // 아래로 끌 때: 화면 높이의 이 비율만큼 끌면 위에서 아래까지 다 내려온다(해상도와 무관).
    public float DragScreenFraction = 0.12f;
    public float ReturnSpeed = 180f;

    float angle;
    bool held;
    bool pulled;

    public bool IsPulled => pulled;

    void Awake() { angle = UpAngle; Apply(); }

    void OnEnable() { Clickable.Clicked += OnClicked; }
    void OnDisable() { Clickable.Clicked -= OnClicked; held = false; }

    void OnClicked(Clickable c)
    {
        if (c == null || c != Handle || pulled) return;
        held = true;
    }

    public void ResetLever()
    {
        held = false;
        pulled = false;
        angle = UpAngle;
        Apply();
    }

    void Update()
    {
        var m = Mouse.current;
        if (held && (m == null || !m.leftButton.isPressed)) held = false;

        if (held && !pulled)
        {
            float holdRate = (PullAngle - UpAngle) / Mathf.Max(0.1f, HoldSeconds);
            float dragDown = Mathf.Max(0f, -m.delta.ReadValue().y); // 아래로 끈 만큼만(위로 끌어도 되돌리지 않는다)
            float perPixel = (DownAngle - UpAngle) / Mathf.Max(1f, Screen.height * DragScreenFraction);
            angle = Mathf.Clamp(angle + holdRate * Time.unscaledDeltaTime + dragDown * perPixel, UpAngle, DownAngle);
            if (angle >= PullAngle) TryPull();
        }
        else if (!pulled && angle > UpAngle)
        {
            angle = Mathf.MoveTowards(angle, UpAngle, ReturnSpeed * Time.deltaTime);
        }
        else if (pulled && angle < DownAngle)
        {
            angle = Mathf.MoveTowards(angle, DownAngle, ReturnSpeed * Time.deltaTime);
        }
        Apply();
    }

    void TryPull()
    {
        held = false;
        var gf = GameFlow.Instance;
        if (gf == null || gf.CurrentTask != TaskNumber) return; // 받지 않는 때면 그냥 되돌아간다

        // GameFlow가 받아들였을 때만(ActionReceived가 바로 불린다) 내려간 채로 둔다.
        string want = (PullAction ?? "").Trim().ToLowerInvariant();
        bool accepted = false;
        System.Action<int, string> onAccepted = (t, id) => { if (t == TaskNumber && id == want) accepted = true; };
        gf.ActionReceived += onAccepted;
        try { gf.SubmitAction(TaskNumber, PullAction); }
        finally { gf.ActionReceived -= onAccepted; }
        pulled = accepted;
    }

    void Apply() { transform.localRotation = Quaternion.Euler(angle, 0f, 0f); }
}
