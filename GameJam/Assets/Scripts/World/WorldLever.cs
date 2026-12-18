using UnityEngine;
using UnityEngine.InputSystem;

// 과제 6 레버. 손잡이의 Clickable(ActionId "grab")을 누르면 잡고(WorldBridge가 "grab"을 넘긴다),
// 누른 채 마우스를 아래로 끌어 끝까지 내리면 "pull"을 보낸다. 끝까지 못 내리고 놓으면 제자리로 돌아간다.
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
    // 마우스 1픽셀당 도는 각도.
    public float DegreesPerPixel = 0.25f;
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
            float dy = m.delta.ReadValue().y;
            angle = Mathf.Clamp(angle - dy * DegreesPerPixel, UpAngle, DownAngle);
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
