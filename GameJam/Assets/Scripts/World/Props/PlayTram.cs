using UnityEngine;

// 과제 6 트램과 선로 표시등. PlayProps.Task6Tracks가 만든다.
// 6번이 시작되면 트램이 앞 선로 쪽으로 천천히 다가오다가(ApproachFraction까지, 부드럽게 출발해 부드럽게 선다),
// 레버가 당겨지면(pull) 옆 선로 표시 쪽으로, 그대로 두거나 시간이 다 되면 앞 선로 표시 쪽으로
// RunSeconds 동안 감속하며 가서 표시 앞 StopGap만큼 떨어진 곳에 선다. 고른 쪽 표시등이 서서히 켜진다.
// 선택 뒤 길은 3차 베지어다: 지금 자리에서 지금 진행 방향으로 출발해, 서는 자리에 그 선로 방향(SideTrackDir)으로
// 들어간다. 길이를 따라 고르게 움직이고(호 길이 표), 몸통 방향은 늘 길의 접선을 따른다. 앞 선로는 직진이다.
// 다가오던 속도를 이어 받아 출발하므로 레버를 당긴 순간 멈칫하지 않는다.
// GameFlow의 공개 이벤트만 듣는다. 새 판(1번 시작)이면 처음 자리로 돌아간다. Tram이 비면 표시등만 다룬다.
// 시간은 Time.unscaledDeltaTime 기준.
public class PlayTram : MonoBehaviour
{
    public int TaskNumber = 6;
    public string PullAction = "pull";
    public string NoneAction = "none";

    [Header("트램 (비면 표시등만)")]
    public Transform Tram;
    // 트램 루트에서 몸통 가운데까지(월드, 처음 자세 기준).
    public Vector3 CenterOffset;
    // 진행 방향으로 잰 몸통 길이의 절반.
    public float HalfLength = 1.4f;

    [Header("표시 자리(월드)")]
    public Vector3 MainMarker;
    public Vector3 SideMarker;
    // 옆 선로(표시가 있는 곧은 조각)가 뻗은 방향(월드). 비면 지금 자리에서 옆 표시를 잇는 방향을 쓴다.
    public Vector3 SideTrackDir;
    // 표시 앞에서 멈출 여유(트램 앞면부터).
    public float StopGap = 1.0f;

    [Header("움직임")]
    [Range(0f, 1f)] public float ApproachFraction = 0.5f;
    // 다가오기에 걸리는 시간(과제 6의 대사와 15초 선택 시간 안에 끝난다).
    public float ApproachSeconds = 14f;
    // 선택 뒤 표시 앞에 서기까지. 선택 뒤 장면(TaskStation.AfterSeconds) 안에 끝나게 한다.
    public float RunSeconds = 3f;

    [Header("표시등")]
    public Renderer MainLamp;
    public Renderer SideLamp;
    public Material LampOff;
    public Material LampOn;
    // 표시등이 밝아지는 빠르기(클수록 빠름).
    public float LampRate = 6f;

    enum Phase { Idle, Approach, Run }

    [Header("처음 자리")]
    // 실행이 시작되면 트램을 진행 반대쪽(터널 쪽)으로 이만큼 물려 두어, 6번에서 다가오는 것이 보이게 한다.
    public float StartBack = 0f;

    // 실행 중 상태. 플레이 중 스크립트가 다시 컴파일돼도 이어지게 직렬화해 둔다(편집 시점에는 쓰지 않는다).
    [SerializeField, HideInInspector] Phase phase = Phase.Idle;
    [SerializeField, HideInInspector] int route; // 0 아직, 1 앞 선로, 2 옆 선로
    [SerializeField, HideInInspector] Vector3 startPos, startCenter, center, approachGoal, stopPoint, firstDir, legFrom;
    [SerializeField, HideInInspector] Quaternion startRot;
    [SerializeField, HideInInspector] float yaw, goalYaw, legT;
    [SerializeField, HideInInspector] bool hasStart;
    [SerializeField, HideInInspector] float mainLevel, sideLevel;
    // 선택 뒤 길(베지어 네 점, 호 길이 표, 처음 속도)과 다가오는 속도, 6번에서 행동을 받는 때를 봤는가.
    [SerializeField, HideInInspector] Vector3 b0, b1, b2, b3;
    [SerializeField, HideInInspector] float[] arc;
    [SerializeField, HideInInspector] float runLength, runV0, speed;
    [SerializeField, HideInInspector] bool sawAccepting;
    const int ArcSteps = 32;
    GameFlow flow;
    Color offBase, offEmit, onBase, onEmit;

    void Awake()
    {
        mainLevel = sideLevel = 0f;
        RememberStart();
    }

    void OnEnable()
    {
        PropGlow.Read(LampOff, out offBase, out offEmit);
        PropGlow.Read(LampOn, out onBase, out onEmit);
        if (MainLamp != null && LampOn != null) MainLamp.sharedMaterial = LampOn;
        if (SideLamp != null && LampOn != null) SideLamp.sharedMaterial = LampOn;
        ApplyLamps();
        RememberStart();
    }

    void RememberStart()
    {
        if (hasStart || Tram == null || !Application.isPlaying) return;
        Vector3 c0 = Tram.position + CenterOffset;
        firstDir = Flat(MainMarker - c0);
        if (firstDir == Vector3.zero) firstDir = Flat(Tram.forward);
        if (firstDir == Vector3.zero) firstDir = Vector3.forward;
        startPos = Tram.position - firstDir * Mathf.Max(0f, StartBack);
        startRot = Tram.rotation;
        startCenter = startPos + CenterOffset;
        center = startCenter;
        Tram.SetPositionAndRotation(startPos, startRot);
        float travel = Mathf.Max(0f, Distance2D(startCenter, MainMarker) - HalfLength - StopGap);
        approachGoal = startCenter + firstDir * travel * Mathf.Clamp01(ApproachFraction);
        hasStart = true;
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
        if (n == 1) ResetTram();
        if (n != TaskNumber) return;
        route = 0;
        sawAccepting = false;
        if (Tram != null && hasStart) BeginLeg(Phase.Approach, approachGoal, 0f);
    }

    void OnTaskEnded(int n)
    {
        if (n == TaskNumber && route == 0) Choose(1);
    }

    void OnActionReceived(int task, string id)
    {
        if (task != TaskNumber || string.IsNullOrEmpty(id)) return;
        if (Same(id, PullAction)) Choose(2);
        else if (Same(id, NoneAction)) Choose(1);
    }

    void Choose(int r)
    {
        if (route != 0) return;
        route = r;
        if (Tram == null || !hasStart) return;

        // 지금 진행 방향(다가오는 동안은 firstDir)과 들어갈 선로 방향.
        Vector3 heading = Quaternion.Euler(0f, yaw, 0f) * firstDir;
        Vector3 target = r == 2 ? SideMarker : MainMarker;
        Vector3 dir = r == 2 ? Flat(SideTrackDir) : firstDir;
        if (dir != Vector3.zero && Vector3.Dot(dir, firstDir) < 0f) dir = -dir; // 조각이 거꾸로 놓였으면 진행 쪽으로
        if (dir == Vector3.zero) dir = Flat(target - center);
        if (dir == Vector3.zero) dir = firstDir;
        Vector3 stop = target - dir * (HalfLength + StopGap);
        stop.y = center.y;
        if (Vector3.Dot(stop - center, heading) < 0.05f)
        {
            // 이미 지나쳤으면 그 자리에 선다.
            phase = Phase.Idle;
            speed = 0f;
            return;
        }

        float chord = Distance2D(center, stop);
        b0 = center;
        b1 = center + heading * chord * 0.45f;
        b2 = stop - dir * chord * 0.35f;
        b3 = stop;
        b1.y = b2.y = center.y;
        BuildArc();
        // 다가오던 속도(평균 속도 1 기준)를 이어 받는다.
        runV0 = runLength > 0.01f ? Mathf.Clamp(speed * Mathf.Max(0.1f, RunSeconds) / runLength, 0f, 3f) : 0f;
        BeginLeg(Phase.Run, stop, Vector3.SignedAngle(firstDir, dir, Vector3.up));
    }

    Vector3 Bezier(float u)
    {
        float v = 1f - u;
        return v * v * v * b0 + 3f * v * v * u * b1 + 3f * v * u * u * b2 + u * u * u * b3;
    }

    Vector3 BezierTangent(float u)
    {
        float v = 1f - u;
        return 3f * v * v * (b1 - b0) + 6f * v * u * (b2 - b1) + 3f * u * u * (b3 - b2);
    }

    // 매개변수 u를 고르게 나눈 점까지의 길이 표.
    void BuildArc()
    {
        if (arc == null || arc.Length != ArcSteps + 1) arc = new float[ArcSteps + 1];
        arc[0] = 0f;
        Vector3 prev = b0;
        for (int i = 1; i <= ArcSteps; i++)
        {
            Vector3 p = Bezier(i / (float)ArcSteps);
            arc[i] = arc[i - 1] + Vector3.Distance(prev, p);
            prev = p;
        }
        runLength = arc[ArcSteps];
    }

    // 길이 s에 닿는 매개변수 u.
    float ParamAt(float s)
    {
        if (arc == null || arc.Length != ArcSteps + 1 || runLength <= 1e-5f) return 1f;
        if (s <= 0f) return 0f;
        if (s >= runLength) return 1f;
        int i = 1;
        while (i < ArcSteps && arc[i] < s) i++;
        float seg = arc[i] - arc[i - 1];
        float f = seg > 1e-6f ? (s - arc[i - 1]) / seg : 0f;
        return (i - 1 + f) / ArcSteps;
    }

    void BeginLeg(Phase p, Vector3 goal, float yawGoal)
    {
        phase = p;
        legFrom = center;
        stopPoint = goal;
        goalYaw = yawGoal;
        legT = 0f;
    }

    public void ResetTram()
    {
        phase = Phase.Idle;
        route = 0;
        speed = runV0 = 0f;
        sawAccepting = false;
        mainLevel = sideLevel = 0f;
        ApplyLamps();
        if (Tram == null || !hasStart) return;
        center = startCenter;
        yaw = goalYaw = 0f;
        Tram.SetPositionAndRotation(startPos, startRot);
    }

    void Update()
    {
        if (flow == null) Subscribe();
        float dt = Time.unscaledDeltaTime;

        // 시간이 다 되어 행동을 받는 때가 끝나면(당기지 않음) 바로 앞 선로로 간다. 선택 뒤 장면에서 보이게.
        if (flow != null && route == 0 && flow.CurrentTask == TaskNumber)
        {
            if (flow.AcceptingActions) sawAccepting = true;
            else if (sawAccepting) Choose(1);
        }

        mainLevel = PropGlow.Approach(mainLevel, route == 1 ? 1f : 0f, LampRate, dt);
        sideLevel = PropGlow.Approach(sideLevel, route == 2 ? 1f : 0f, LampRate, dt);
        ApplyLamps();

        if (Tram == null || !hasStart || phase == Phase.Idle) return;

        if (phase == Phase.Approach)
        {
            legT += dt / Mathf.Max(0.1f, ApproachSeconds);
            float k = PropGlow.EaseInOutCubic(legT);
            Vector3 prev = center;
            center = Vector3.LerpUnclamped(legFrom, stopPoint, k);
            if (dt > 1e-5f) speed = Distance2D(prev, center) / dt;
            if (legT >= 1f) { phase = Phase.Idle; speed = 0f; }
        }
        else
        {
            // 출발은 부드럽게 붙고 끝은 길게 감속한다: f(x) = 1 - (1-x)^3 (1+3x) + v0 x (1-x)^3.
            // v0는 다가오던 속도(0이면 멈춘 데서 출발), 가장 빠른 때가 앞쪽 1/3 무렵. 길이를 따라 움직인다.
            legT += dt / Mathf.Max(0.1f, RunSeconds);
            float x = Mathf.Clamp01(legT);
            float a = 1f - x;
            float a3 = a * a * a;
            float k = Mathf.Clamp01(1f - a3 * (1f + 3f * x) + runV0 * x * a3);
            float u = ParamAt(k * runLength);
            center = Bezier(u);
            Vector3 tan = Flat(BezierTangent(u));
            if (tan != Vector3.zero) yaw = Vector3.SignedAngle(firstDir, tan, Vector3.up);
            if (legT >= 1f)
            {
                phase = Phase.Idle;
                speed = 0f;
                center = b3;
                yaw = goalYaw;
            }
        }
        Apply();
    }

    void Apply()
    {
        Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
        Tram.SetPositionAndRotation(center + turn * (startPos - startCenter), turn * startRot);
    }

    void ApplyLamps()
    {
        if (LampOff == null || LampOn == null) return;
        if (MainLamp != null) PropGlow.Set(MainLamp, Color.Lerp(offBase, onBase, mainLevel), Color.Lerp(offEmit, onEmit, mainLevel));
        if (SideLamp != null) PropGlow.Set(SideLamp, Color.Lerp(offBase, onBase, sideLevel), Color.Lerp(offEmit, onEmit, sideLevel));
    }

    static bool Same(string a, string b)
    {
        return !string.IsNullOrEmpty(b) && string.Equals(a.Trim(), b.Trim(), System.StringComparison.OrdinalIgnoreCase);
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude < 1e-6f ? Vector3.zero : v.normalized;
    }

    static float Distance2D(Vector3 a, Vector3 b)
    {
        a.y = b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
