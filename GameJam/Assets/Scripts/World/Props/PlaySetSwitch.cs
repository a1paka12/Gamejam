using UnityEngine;

// 6번 선로 방의 신호기와 전환기. 레버가 당겨지면(pull) 신호기의 켜진 등이 A(앞 선로)에서 B(옆 선로)로 바뀌고,
// 전환기 Target이 세로축으로 TurnDegrees만큼 감속하며 돈다. 그대로 두면 바뀌지 않는다.
// GameFlow의 공개 이벤트만 듣는다(PlayTram과 같은 방식). 새 판(1번 시작)이면 처음 상태로. Time.unscaledDeltaTime 기준.
public class PlaySetSwitch : MonoBehaviour
{
    public int TaskNumber = 6;
    public string PullAction = "pull";

    public Renderer LampA;
    public Renderer LampB;
    public Color LampBase = new Color(0.9f, 0.75f, 0.45f);
    public Color OnEmission = new Color(2.2f, 1.6f, 0.7f);
    public Color OffEmission = new Color(0.04f, 0.03f, 0.02f);
    public Color OffBase = new Color(0.08f, 0.07f, 0.06f);

    public Transform Target;
    public float TurnDegrees = 90f;
    // 따라가는 빠르기(클수록 빠름).
    public float Rate = 4f;

    GameFlow flow;
    [SerializeField, HideInInspector] bool pulled;
    [SerializeField, HideInInspector] float level;      // 0 = A 켜짐, 1 = B 켜짐
    [SerializeField, HideInInspector] float angle;
    [SerializeField, HideInInspector] Quaternion targetRest;
    [SerializeField, HideInInspector] bool hasRest;

    void Awake()
    {
        if (Target != null && !hasRest) { targetRest = Target.localRotation; hasRest = true; }
    }

    void OnEnable() { Apply(); }

    void OnDisable() { Unsubscribe(); }
    void OnDestroy() { Unsubscribe(); }

    void Subscribe()
    {
        var gf = GameFlow.Instance;
        if (gf == null || gf == flow) return;
        Unsubscribe();
        flow = gf;
        flow.TaskStarted += OnTaskStarted;
        flow.ActionReceived += OnActionReceived;
    }

    void Unsubscribe()
    {
        if (flow == null) return;
        flow.TaskStarted -= OnTaskStarted;
        flow.ActionReceived -= OnActionReceived;
        flow = null;
    }

    void OnTaskStarted(int n)
    {
        if (n != 1) return;
        pulled = false;
        level = 0f;
        angle = 0f;
        Apply();
    }

    void OnActionReceived(int task, string id)
    {
        if (task != TaskNumber || string.IsNullOrEmpty(id)) return;
        if (string.Equals(id.Trim(), PullAction, System.StringComparison.OrdinalIgnoreCase)) pulled = true;
    }

    void Update()
    {
        if (flow == null) Subscribe();
        float dt = Time.unscaledDeltaTime;
        float goal = pulled ? 1f : 0f;
        if (Mathf.Abs(level - goal) < 0.0005f && Mathf.Abs(angle - goal * TurnDegrees) < 0.05f) return;
        level = PropGlow.Approach(level, goal, Rate * 1.5f, dt);
        angle = PropGlow.Approach(angle, goal * TurnDegrees, Rate, dt);
        Apply();
    }

    void Apply()
    {
        if (LampA != null) PropGlow.Set(LampA, Color.Lerp(LampBase, OffBase, level), Color.Lerp(OnEmission, OffEmission, level));
        if (LampB != null) PropGlow.Set(LampB, Color.Lerp(OffBase, LampBase, level), Color.Lerp(OffEmission, OnEmission, level));
        if (Target != null && hasRest) Target.localRotation = targetRest * Quaternion.Euler(0f, angle, 0f);
    }
}
