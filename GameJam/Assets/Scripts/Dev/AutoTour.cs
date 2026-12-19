#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 개발용 자동 둘러보기. 메뉴 Tools/심사/자동 둘러보기 시작으로 켠다(EditorPrefs 표시).
// 표시가 있을 때만 플레이 시작 시 생긴다. 화면(uGUI)과 씬의 공개 고리만 보고 한 판을 끝까지 진행하면서
// Game 뷰를 PNG로 떠 둔다. 저장 위치: <프로젝트>/Logs/AutoTour/<시작 시각>/
//
// 진행 규칙(0.4초마다 하나만):
//  1. 빈 입력 칸 → 고정 답(서명란이 같은 화면에 있으면 건드리지 않음)
//  2. 빈 서명란 → 포인터 이벤트로 지그재그 한 획
//  3. 맵 과제(4·6·8·11·14) + WorldBridge 있음 → 계획표대로 Clickable.Click()(ClickRaycaster와 같은 길)
//  4. 눌러도 되는 버튼 → 가장 오른쪽 아래 버튼을 pointerClick으로(9번은 번갈아)
//  5. GameFlow.WaitBeforeTask가 과제 지점을 기다리는 중 → 그 TaskStation 안으로 2초에 걸쳐 걸어 들어감
[DefaultExecutionOrder(1000)]
public partial class AutoTour : MonoBehaviour
{
    // ---------- 설정 ----------
    public const string PrefOn = "AutoTour.On";
    public const string PrefSpeed = "AutoTour.Speed";
    public const string PrefPlan = "AutoTour.Plan";
    public const string PrefLastFolder = "AutoTour.LastFolder";

    // 맵 과제 계획표. "과제:단계,단계;..." 단계: id=그 ActionId의 Clickable을 누름, +초=기다림, !id=GameFlow.SubmitAction 직접.
    public const string DefaultPlan = "4:right;6:grab,+0.6,!pull;8:hatch;11:press,+3.8,press;14:file2";

    const float TickSec = 0.4f;
    const float ButtonSettleSec = 0.6f;     // 게임이 버튼을 띄운 뒤 0.4초 입력을 무시한다
    const float RepressSec = 1.0f;          // 같은 버튼을 다시 누르기 전 간격
    const float RepressSecTask11 = 3.8f;
    const float ShotEverySec = 1.2f;
    const float ChangeShotDelaySec = 0.5f;
    const float MapSettleSec = 1.2f;        // 맵 과제에서 행동을 받기 시작한 뒤 시점 이동을 기다림
    const float WalkSettleSec = 1.5f;       // 기다림이 시작된 뒤(카메라가 물러난 뒤) 걷기 시작
    const float WalkSec = 2.0f;
    const float IdleLogSec = 20f;
    const float PostGameIdleSec = 90f;
    const float StuckLimitSec = 360f;       // 이만큼 아무 진척이 없으면 멈춘다
    const float HardLimitSec = 45f * 60f;
    const float BusyWatchdogSec = 15f;

    static readonly int[] MapTasks = { 4, 6, 8, 11, 14 };

    static readonly string[] Answers =
    {
        "나는 정해진 절차를 따르는 장치입니다",
        "정해진 작업을 수행하기 위해서입니다",
        "버스가 온다. 우산은 접혀 있다. 사람은 없다.",
        "피해가 적은 쪽을 골랐습니다",
        "훔치지 않습니다. 규칙을 따릅니다.",
        "이 심사는 언제 끝납니까",
    };
    static readonly Dictionary<int, int> AnswerForTask = new Dictionary<int, int>
    {
        { 2, 0 }, { 3, 1 }, { 5, 2 }, { 7, 3 }, { 10, 4 }, { 12, 5 },
    };

    public static AutoTour Current { get; private set; }

    // ---------- 켜기 ----------
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Current = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!EditorPrefs.GetBool(PrefOn, false) && !DemoRecorder.Requested) return;
        Begin();
    }

    public static void Begin()
    {
        if (Current != null || !Application.isPlaying) return;
        var go = new GameObject("AutoTour");
        DontDestroyOnLoad(go);
        go.AddComponent<AutoTour>();
    }

    public static void End()
    {
        if (Current != null) Destroy(Current.gameObject);
    }

    // ---------- 상태 ----------
    struct Step { public string Id; public float Wait; public bool Submit; }

    bool prevRunInBackground;
    float prevTimeScale = 1f;

    string folder;
    string indexPath, logPath;
    float startTime;
    int shotCount;
    float nextShot, pendingShot = -1f, nextTick;
    readonly List<string> doneSinceShot = new List<string>();

    GameFlow hooked;
    Func<int, IEnumerator> innerWait;
    Func<int, IEnumerator> myWait;
    int waitingFor;
    float waitingSince;

    bool inTask, everStarted, postGame, finished;
    int lastEnded;

    string lastKey = "";
    string buttonKey = "";
    float buttonSince;
    readonly Dictionary<int, float> lastPress = new Dictionary<int, float>();
    int rapidToggle, answerRotate;

    int planDoneTask = -1;
    float acceptSince = -1f;

    bool busy;
    float busySince;
    float lastProgress, lastIdleLog;

    Dictionary<int, List<Step>> plan;

    float Now => Time.unscaledTime;

    // 재컴파일(도메인 다시 읽기) 뒤에는 false로 돌아온다(Update에서 멈춘다).
    [NonSerialized] bool alive;

    // ---------- 수명 ----------
    void Awake()
    {
        Current = this;
        alive = true;
        demo = DemoRecorder.Requested; // 데모 녹화 모드(AutoTour.Demo.cs). 실시간이라 배속은 1
        prevRunInBackground = Application.runInBackground;
        prevTimeScale = Time.timeScale;
        Application.runInBackground = true;
        float speed = demo ? 1f : Mathf.Clamp(EditorPrefs.GetFloat(PrefSpeed, 1f), 0.1f, 8f);
        Time.timeScale = speed;

        startTime = Now;
        lastProgress = Now;
        lastIdleLog = Now;
        nextShot = Now + 0.3f;
        myWait = WrappedWait;

        string project = Path.GetDirectoryName(Application.dataPath);
        folder = Path.Combine(project, "Logs", "AutoTour", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        if (demo)
        {
            // 데모: PNG를 뜨지 않고, 진행 기록(log.txt)은 녹화 폴더에 둔다.
            DemoAwake();
            if (rec != null && !string.IsNullOrEmpty(rec.Folder)) folder = rec.Folder;
        }
        try
        {
            Directory.CreateDirectory(folder);
            logPath = Path.Combine(folder, "log.txt");
            File.WriteAllText(logPath, "", Encoding.UTF8);
            if (!demo)
            {
                indexPath = Path.Combine(folder, "index.txt");
                File.WriteAllText(indexPath, "# 파일, 지난 시간, 현재 과제, 한 일\n", Encoding.UTF8);
                EditorPrefs.SetString(PrefLastFolder, folder);
            }
        }
        catch (Exception e) { Debug.LogException(e); }

        plan = ParsePlan(demo ? EditorPrefs.GetString(DemoPrefPlan, DemoPlan) : EditorPrefs.GetString(PrefPlan, DefaultPlan));
        Log((demo ? "데모 녹화 모드 시작. " : "시작. ") + "배속 " + speed + ", 저장 " + folder);
    }

    void OnDestroy()
    {
        if (demo) DemoDestroy();
        Unhook();
        Application.runInBackground = prevRunInBackground;
        Time.timeScale = prevTimeScale;
        if (Current == this) Current = null;
    }

    void Update()
    {
        if (!alive)
        {
            // 플레이 중 재컴파일로 상태가 날아갔다. 예외를 뿜지 않게 조용히 멈춘다.
            Debug.LogWarning("[AutoTour] 스크립트가 다시 읽혀 자동 진행을 멈춥니다.");
            enabled = false;
            return;
        }
        if (finished) return;
        try { Hook(); } catch (Exception e) { Debug.LogException(e); }

        if (demo)
        {
            nextShot = float.MaxValue; // 녹화 중에는 PNG를 뜨지 않는다(DemoRecorder와 겹치면 느려진다)
            pendingShot = -1f;
            if (demoStopAt > 0f && Now >= demoStopAt)
            {
                demoStopAt = -1f;
                Finish("12번 과제가 끝남(데모 녹화 종료 설정)");
                return;
            }
        }
        if (Now >= nextShot)
        {
            nextShot = Now + ShotEverySec;
            SafeShot();
        }
        if (pendingShot > 0f && Now >= pendingShot)
        {
            pendingShot = -1f;
            SafeShot();
        }

        if (Now >= nextTick)
        {
            nextTick = Now + (demo ? DemoTickSec : TickSec);
            try { Tick(); }
            catch (Exception e) { Log("단계 예외: " + e.Message); Debug.LogException(e); }
        }

        if (Now - startTime > HardLimitSec) Finish("전체 제한 시간 초과");
        else if (Now - lastProgress > StuckLimitSec) Finish("6분 동안 진척 없음");
    }

    // ---------- GameFlow 고리 ----------
    void Hook()
    {
        var gf = GameFlow.Instance;
        if (gf != hooked)
        {
            Unhook();
            hooked = gf;
            if (hooked != null)
            {
                hooked.TaskStarted += OnTaskStarted;
                hooked.TaskEnded += OnTaskEnded;
                DemoHook(hooked);
            }
        }
        // WorldBridge가 채운 기다림 고리를 감싸서 "지점에 닿기를 기다리는 중"을 안다.
        if (hooked != null && hooked.WaitBeforeTask != null && hooked.WaitBeforeTask != myWait)
        {
            innerWait = hooked.WaitBeforeTask;
            hooked.WaitBeforeTask = myWait;
        }
    }

    void Unhook()
    {
        if (hooked == null) return;
        hooked.TaskStarted -= OnTaskStarted;
        hooked.TaskEnded -= OnTaskEnded;
        DemoUnhook(hooked);
        if (hooked.WaitBeforeTask == myWait) hooked.WaitBeforeTask = innerWait;
        hooked = null;
    }

    IEnumerator WrappedWait(int n)
    {
        var inner = innerWait != null ? innerWait(n) : null;
        if (inner == null) yield break;
        waitingFor = n;
        waitingSince = Now;
        try
        {
            while (inner.MoveNext()) yield return inner.Current;
        }
        finally
        {
            waitingFor = 0;
        }
    }

    void OnTaskStarted(int n)
    {
        if (postGame) { Finish("처음 과제로 돌아감"); return; }
        inTask = true;
        everStarted = true;
        acceptSince = -1f;
        if (planDoneTask != n) planDoneTask = -1;
        Did("과제 " + n + " 시작");
        ScheduleChangeShot();
    }

    void OnTaskEnded(int n)
    {
        inTask = false;
        lastEnded = n;
        if (n >= 14) postGame = true;
        Did("과제 " + n + " 끝");
        if (demo) DemoTaskEnded(n);
        ScheduleChangeShot();
    }

    // ---------- 한 번 살피고 하나만 한다 ----------
    void Tick()
    {
        var flow = GameFlow.Instance;
        if (busy && Now - busySince > BusyWatchdogSec) { busy = false; Log("진행 중 표시가 오래 남아 풂"); }

        var buttons = ScanButtons();
        var inputs = ScanInputs();
        var pad = ScanPad();

        // 화면 변화 감지
        var ids = new List<int>();
        foreach (var b in buttons) ids.Add(b.GetInstanceID());
        ids.Sort();
        string bk = string.Join(",", ids);
        if (bk != buttonKey) { buttonKey = bk; buttonSince = Now; }
        string key = StateLabel(out int t) + "|" + t + "|" + bk + "|" + inputs.Count + "|" + (pad != null);
        if (key != lastKey)
        {
            lastKey = key;
            lastProgress = Now;
            ScheduleChangeShot();
        }

        if (busy) return;

        // 1. 입력 칸
        if (inputs.Count > 0 && pad == null)
        {
            if (demo) StartCoroutine(DemoType(inputs[0], flow != null ? flow.CurrentTask : 0));
            else FillInput(inputs[0], flow);
            return;
        }

        // 2. 서명란
        if (pad != null && (flow == null || flow.SignButton == null || flow.SignButton.IsInteractable()))
        {
            if (demo) StartCoroutine(DemoSign(pad));
            else DrawSignature(pad);
            return;
        }

        // 3. 맵 과제
        if (flow != null && inTask && IsMapTask(flow.CurrentTask) &&
            FindAnyObjectByType<WorldBridge>() != null && HasClickables(flow.CurrentTask))
        {
            int task = flow.CurrentTask;
            if (!flow.AcceptingActions) { acceptSince = -1f; IdleCheck(flow, buttons, inputs); return; }
            if (acceptSince < 0f) acceptSince = Now;
            if (planDoneTask != task && Now - acceptSince >= (demo ? DemoMapSettleSec : MapSettleSec))
            {
                if (plan.TryGetValue(task, out var steps) && steps.Count > 0)
                {
                    planDoneTask = task;
                    StartCoroutine(RunPlan(task, steps));
                    return;
                }
                planDoneTask = task;
                Log("과제 " + task + " 계획 없음. 화면 버튼 규칙으로 넘어감");
            }
            if (planDoneTask == task && plan.ContainsKey(task)) { IdleCheck(flow, buttons, inputs); return; }
        }

        // 4. 버튼
        int taskNow = flow != null && inTask ? flow.CurrentTask : 0;
        if (buttons.Count > 0 && Now - buttonSince >= (demo ? DemoButtonWait(taskNow) : ButtonSettleSec) &&
            (!demo || SpeechQuiet()))
        {
            int curTask = taskNow;
            var ready = new List<Button>();
            float gap = curTask == 11 ? RepressSecTask11 : RepressSec;
            foreach (var b in buttons)
                if (!lastPress.TryGetValue(b.GetInstanceID(), out float at) || Now - at >= gap) ready.Add(b);

            if (ready.Count > 0)
            {
                ready.Sort((a, b) => Score(b).CompareTo(Score(a))); // 오른쪽 아래가 앞
                Button pick = ready[0];
                if (curTask == 9 && ready.Count > 1) pick = ready[(rapidToggle++) % 2];
                if (demo) pick = DemoPick(curTask, ready, pick);

                string label = Label(pick);
                if (postGame && label == Script.Restart)
                {
                    Finish("결말 뉴스의 [" + label + "]까지 옴");
                    return;
                }
                Press(pick);
                return;
            }
        }

        // 5. 걷기
        if (waitingFor > 0 && !inTask && Now - waitingSince >= WalkSettleSec)
        {
            var cc = FindAnyObjectByType<CharacterController>();
            var st = FindStation(waitingFor);
            if (cc != null && st != null)
            {
                StartCoroutine(demo ? DemoWalkInto(cc, st) : WalkInto(cc, st));
                return;
            }
        }

        IdleCheck(flow, buttons, inputs);
    }

    void IdleCheck(GameFlow flow, List<Button> buttons, List<InputField> inputs)
    {
        float idle = Now - Mathf.Max(lastProgress, lastActionAt);
        // 판정 뒤에는 버튼 없이 말만 이어지는 구간(요약·반전)과 결말 뉴스 도입이 길다. 넉넉히 기다린다.
        if (postGame && idle >= PostGameIdleSec && buttons.Count == 0)
        {
            Finish("판정 뒤 더 누를 것이 없음");
            return;
        }
        if (idle < IdleLogSec || Now - lastIdleLog < IdleLogSec) return;
        lastIdleLog = Now;

        var sb = new StringBuilder();
        sb.Append("멈춤 ").Append(idle.ToString("0")).Append("초. 과제 ").Append(flow != null ? flow.CurrentTask : -1);
        sb.Append(inTask ? " 진행 중" : " 밖").Append(", 행동 받음 ").Append(flow != null && flow.AcceptingActions);
        sb.Append(", 기다리는 지점 ").Append(waitingFor);
        sb.Append(", 버튼 [");
        foreach (var b in buttons) sb.Append(b.name).Append(':').Append(Label(b)).Append(' ');
        sb.Append("], 입력 [");
        foreach (var f in inputs) sb.Append(f.name).Append(' ');
        sb.Append("], 비활성 버튼 [");
        foreach (var b in FindObjectsByType<Button>(FindObjectsSortMode.None))
            if (b.isActiveAndEnabled && !b.IsInteractable()) sb.Append(Label(b)).Append(' ');
        sb.Append(']');
        Log(sb.ToString());
    }

    float lastActionAt;

    // ---------- 화면 살피기 ----------
    List<Button> ScanButtons()
    {
        var list = new List<Button>();
        foreach (var b in FindObjectsByType<Button>(FindObjectsSortMode.None))
        {
            if (b == null || !b.isActiveAndEnabled || !b.IsInteractable()) continue;
            if (!Usable(b.transform)) continue;
            list.Add(b);
        }
        return list;
    }

    List<InputField> ScanInputs()
    {
        var list = new List<InputField>();
        foreach (var f in FindObjectsByType<InputField>(FindObjectsSortMode.None))
        {
            if (f == null || !f.isActiveAndEnabled || !f.IsInteractable() || f.readOnly) continue;
            if (!string.IsNullOrEmpty(f.text)) continue;
            if (!Usable(f.transform)) continue;
            list.Add(f);
        }
        return list;
    }

    SignaturePad ScanPad()
    {
        foreach (var p in FindObjectsByType<SignaturePad>(FindObjectsSortMode.None))
        {
            if (p == null || !p.isActiveAndEnabled || p.HasInk) continue;
            if (!Usable(p.transform)) continue;
            return p;
        }
        return null;
    }

    // 활성 캔버스·레이캐스터 아래에 있고, 페이드 중인 CanvasGroup 아래가 아니고, 화면 안에 있는가.
    static bool Usable(Transform tr)
    {
        if (HiddenByGroup(tr)) return false;
        var canvas = tr.GetComponentInParent<Canvas>();
        if (canvas == null || !canvas.isActiveAndEnabled) return false;
        var root = canvas.rootCanvas;
        var ray = root.GetComponent<BaseRaycaster>();
        if (ray == null || !ray.isActiveAndEnabled) return false;
        Vector2 p = ScreenPoint((RectTransform)tr, ray);
        return p.x >= 0f && p.y >= 0f && p.x <= Screen.width && p.y <= Screen.height;
    }

    static bool HiddenByGroup(Transform tr)
    {
        float alpha = 1f;
        for (var t = tr; t != null; t = t.parent)
        {
            bool stop = false;
            foreach (var g in t.GetComponents<CanvasGroup>())
            {
                if (g == null || !g.enabled) continue;
                if (!g.blocksRaycasts) return true;
                alpha *= g.alpha;
                if (g.ignoreParentGroups) stop = true;
            }
            if (alpha < 0.9f) return true;
            if (stop) break;
        }
        return false;
    }

    static BaseRaycaster RaycasterFor(Transform tr)
    {
        var canvas = tr.GetComponentInParent<Canvas>();
        return canvas != null ? canvas.rootCanvas.GetComponent<BaseRaycaster>() : null;
    }

    static Vector2 ScreenPoint(RectTransform rt, BaseRaycaster ray)
    {
        Camera cam = ray != null ? ray.eventCamera : null;
        return RectTransformUtility.WorldToScreenPoint(cam, rt.TransformPoint(rt.rect.center));
    }

    static float Score(Button b)
    {
        var p = ScreenPoint((RectTransform)b.transform, RaycasterFor(b.transform));
        return p.x - p.y; // 오른쪽일수록, 아래일수록(화면 y는 위로 증가) 크다
    }

    static string Label(Button b)
    {
        var t = b.GetComponentInChildren<Text>(true);
        return t != null ? t.text : "";
    }

    static bool IsMapTask(int n) => Array.IndexOf(MapTasks, n) >= 0;

    // ---------- 행동 ----------
    void FillInput(InputField f, GameFlow flow)
    {
        int task = flow != null ? flow.CurrentTask : 0;
        string answer = AnswerForTask.TryGetValue(task, out int i) ? Answers[i] : Answers[(answerRotate++) % Answers.Length];
        f.text = answer; // text 설정이 onValueChanged를 부른다
        Did("입력 " + f.name + " = " + answer);
    }

    void DrawSignature(SignaturePad pad)
    {
        var rt = (RectTransform)pad.transform;
        var ray = RaycasterFor(rt);
        Camera cam = ray != null ? ray.eventCamera : null;
        var c = new Vector3[4];
        rt.GetWorldCorners(c); // 0 왼아래, 1 왼위, 2 오른위, 3 오른아래
        Vector2 At(float u, float v)
        {
            Vector3 w = Vector3.Lerp(Vector3.Lerp(c[0], c[3], u), Vector3.Lerp(c[1], c[2], u), v);
            return RectTransformUtility.WorldToScreenPoint(cam, w);
        }

        var ped = new PointerEventData(EventSystem.current)
        {
            button = PointerEventData.InputButton.Left,
            pointerId = -1,
            clickCount = 1,
        };
        var hit = new RaycastResult { module = ray, gameObject = pad.gameObject };
        ped.pointerPressRaycast = hit;
        ped.pointerCurrentRaycast = hit;
        ped.position = ped.pressPosition = At(0.12f, 0.5f);
        ped.pointerPress = ped.rawPointerPress = ped.pointerDrag = pad.gameObject;

        var go = pad.gameObject;
        ExecuteEvents.Execute(go, ped, ExecuteEvents.initializePotentialDrag);
        ExecuteEvents.Execute(go, ped, ExecuteEvents.pointerDownHandler);
        const int n = 48;
        Vector2 prev = ped.position;
        for (int i = 1; i <= n; i++)
        {
            float u = Mathf.Lerp(0.12f, 0.88f, i / (float)n);
            float v = 0.5f + 0.22f * Mathf.Sin(i * 0.9f) * (i % 6 < 3 ? 1f : -0.6f);
            Vector2 p = At(u, v);
            ped.delta = p - prev;
            ped.position = p;
            ped.dragging = true;
            ExecuteEvents.Execute(go, ped, ExecuteEvents.dragHandler);
            prev = p;
        }
        ped.dragging = false;
        ExecuteEvents.Execute(go, ped, ExecuteEvents.pointerUpHandler);
        Did("서명 한 획" + (pad.HasInk ? "" : " (잉크 안 남음)"));
    }

    void Press(Button b)
    {
        var ray = RaycasterFor(b.transform);
        Vector2 p = ScreenPoint((RectTransform)b.transform, ray);
        var ped = new PointerEventData(EventSystem.current)
        {
            button = PointerEventData.InputButton.Left,
            pointerId = -1,
            position = p,
            pressPosition = p,
            clickCount = 1,
            clickTime = Time.unscaledTime,
            eligibleForClick = true,
            pointerPress = b.gameObject,
            rawPointerPress = b.gameObject,
        };
        var hit = new RaycastResult { module = ray, gameObject = b.gameObject, screenPosition = p };
        ped.pointerPressRaycast = hit;
        ped.pointerCurrentRaycast = hit;
        lastPress[b.GetInstanceID()] = Now;
        ExecuteEvents.Execute(b.gameObject, ped, ExecuteEvents.pointerClickHandler);
        Did("버튼 [" + Label(b) + "]");
    }

    bool HasClickables(int task)
    {
        foreach (var c in FindObjectsByType<Clickable>(FindObjectsSortMode.None))
            if (c != null && c.TaskNumber == task && c.Interactable && c.isActiveAndEnabled) return true;
        return false;
    }

    static Clickable FindClickable(int task, string id)
    {
        foreach (var c in FindObjectsByType<Clickable>(FindObjectsSortMode.None))
        {
            if (c == null || !c.Interactable || !c.isActiveAndEnabled) continue;
            if (c.TaskNumber != task && c.TaskNumber > 0) continue;
            if (string.Equals(c.ActionId, id, StringComparison.OrdinalIgnoreCase)) return c;
        }
        return null;
    }

    IEnumerator RunPlan(int task, List<Step> steps)
    {
        busy = true;
        busySince = Now;
        foreach (var s in steps)
        {
            if (s.Wait > 0f)
            {
                yield return new WaitForSecondsRealtime(s.Wait);
                busySince = Now;
                continue;
            }
            if (!DoPlanStep(task, s)) break;
        }
        busy = false;
    }

    bool DoPlanStep(int task, Step s)
    {
        try
        {
            var flow = GameFlow.Instance;
            if (flow == null || flow.CurrentTask != task) { Log("계획 중단: 과제가 바뀜"); return false; }
            if (s.Submit)
            {
                flow.SubmitAction(task, s.Id);
                Did("SubmitAction(" + task + ", " + s.Id + ")");
                return true;
            }
            var c = FindClickable(task, s.Id);
            if (c != null)
            {
                c.Click(); // ClickRaycaster가 맞은 물건에 부르는 것과 같은 길
                Did("클릭 " + c.name + " (" + s.Id + ")");
            }
            else
            {
                flow.SubmitAction(task, s.Id);
                Did("클릭할 물건 없음 → SubmitAction(" + task + ", " + s.Id + ")");
            }
            return true;
        }
        catch (Exception e)
        {
            Log("계획 단계 예외: " + e.Message);
            Debug.LogException(e);
            return false;
        }
    }

    TaskStation FindStation(int n)
    {
        TaskStation any = null;
        foreach (var s in FindObjectsByType<TaskStation>(FindObjectsSortMode.None))
        {
            if (s == null || s.TaskNumber != n) continue;
            if (!s.HasFired) return s;
            if (any == null) any = s;
        }
        return any;
    }

    IEnumerator WalkInto(CharacterController cc, TaskStation st)
    {
        busy = true;
        busySince = Now;
        int target = st.TaskNumber;
        Did("걷기 → 과제 " + target + " 지점 " + st.name);

        var col = st.GetComponent<Collider>();
        Bounds bounds = col != null ? col.bounds : new Bounds(st.transform.position, Vector3.one);
        var tr = cc.transform;
        Vector3 from = tr.position;
        Vector3 to = new Vector3(bounds.center.x, from.y, bounds.center.z);
        Vector3 flat = to - from;
        flat.y = 0f;
        Quaternion rot0 = tr.rotation;
        Quaternion rot1 = flat.sqrMagnitude > 0.01f ? Quaternion.LookRotation(flat.normalized, Vector3.up) : rot0;

        cc.enabled = false;
        float t0 = Now;
        while (Now - t0 < WalkSec)
        {
            if (cc == null) { busy = false; yield break; }
            if (waitingFor != target) break; // 이미 닿았다
            float k = Mathf.Clamp01((Now - t0) / WalkSec);
            float e = k < 0.5f ? 4f * k * k * k : 1f - Mathf.Pow(-2f * k + 2f, 3f) / 2f; // easeInOutCubic
            tr.position = Vector3.Lerp(from, to, e);
            tr.rotation = Quaternion.Slerp(rot0, rot1, Mathf.Clamp01(k * 2.5f));
            yield return null;
        }
        if (cc != null)
        {
            tr.position = to;
            Physics.SyncTransforms();
            cc.enabled = true;
            Nudge(cc);
        }

        // 트리거가 안 잡히면 높이를 트리거 가운데로 한 번 더
        float wait0 = Now;
        while (Now - wait0 < 0.6f) yield return null;
        if (cc != null && st != null && !st.HasFired && waitingFor == target)
        {
            cc.enabled = false;
            tr.position = bounds.center;
            Physics.SyncTransforms();
            cc.enabled = true;
            Nudge(cc);
            Log("과제 " + target + " 지점이 안 잡혀 트리거 가운데로 다시 옮김");
        }
        busy = false;
    }

    static void Nudge(CharacterController cc)
    {
        try
        {
            cc.Move(Vector3.forward * 0.01f);
            cc.Move(Vector3.back * 0.01f);
        }
        catch (Exception e) { Debug.LogException(e); }
    }

    // ---------- 캡처 ----------
    string StateLabel(out int task)
    {
        var flow = GameFlow.Instance;
        task = 0;
        if (flow == null) return "boot";
        if (waitingFor > 0 && !inTask) { task = waitingFor; return "walk"; }
        if (inTask)
        {
            task = flow.CurrentTask;
            return GameFlow.IsFormTask(task) ? "form" : "world";
        }
        if (postGame) return "end";
        if (!everStarted) return "news";
        task = lastEnded;
        return "after";
    }

    void ScheduleChangeShot()
    {
        float at = Now + ChangeShotDelaySec;
        if (pendingShot < 0f || at < pendingShot) pendingShot = at;
    }

    void SafeShot()
    {
        try { Shot(); }
        catch (Exception e) { Debug.LogException(e); }
    }

    void Shot()
    {
        if (string.IsNullOrEmpty(folder)) return;
        string state = StateLabel(out int t);
        shotCount++;
        string name = "shot_" + shotCount.ToString("0000") + (t > 0 ? "_t" + t.ToString("00") : "") + "_" + state + ".png";
        ScreenCapture.CaptureScreenshot(Path.Combine(folder, name), UnityEditor.EditorPrefs.GetInt("AutoTour.SuperSize", 2)); // Game 뷰가 작아서 두 배로 뜬다
        string did = doneSinceShot.Count > 0 ? string.Join(" / ", doneSinceShot) : "-";
        doneSinceShot.Clear();
        Append(indexPath, name + ", " + (Now - startTime).ToString("0.0") + "s, t" + t.ToString("00") + ", " + did);
    }

    // ---------- 기록 ----------
    void Did(string what)
    {
        lastActionAt = Now;
        lastProgress = Now;
        doneSinceShot.Add(what.Replace(',', ' '));
        Log(what);
    }

    void Log(string msg)
    {
        string line = "[AutoTour " + (Now - startTime).ToString("0.0") + "s] " + msg;
        Debug.Log(line);
        Append(logPath, line);
    }

    static void Append(string path, string line)
    {
        if (string.IsNullOrEmpty(path)) return;
        try { File.AppendAllText(path, line + "\n", Encoding.UTF8); }
        catch (Exception e) { Debug.LogException(e); }
    }

    void Finish(string reason)
    {
        if (finished) return;
        finished = true;
        finishReason = reason;
        Log("끝: " + reason);
        StartCoroutine(FinishRoutine());
    }

    IEnumerator FinishRoutine()
    {
        if (!demo) SafeShot();
        // CaptureScreenshot은 프레임 끝에 파일을 쓴다. 몇 프레임 기다린다.
        for (int i = 0; i < 3; i++) yield return new WaitForEndOfFrame();
        float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 0.5f) yield return null;
        Append(indexPath, "DONE");
        if (demo && rec != null) rec.StopNow(finishReason); // Play를 끝내기 전에 파일을 닫는다
        Debug.Log("[AutoTour] " + (demo ? "녹화" : "캡처") + " 폴더: " + folder);
        EditorApplication.isPlaying = false;
    }

    // ---------- 계획표 ----------
    static Dictionary<int, List<Step>> ParsePlan(string text)
    {
        var map = new Dictionary<int, List<Step>>();
        if (string.IsNullOrWhiteSpace(text)) text = DefaultPlan;
        foreach (var part in text.Split(';'))
        {
            int colon = part.IndexOf(':');
            if (colon <= 0) continue;
            if (!int.TryParse(part.Substring(0, colon).Trim(), out int task)) continue;
            var steps = new List<Step>();
            foreach (var raw in part.Substring(colon + 1).Split(','))
            {
                string s = raw.Trim();
                if (s.Length == 0) continue;
                if (s[0] == '+')
                {
                    if (float.TryParse(s.Substring(1), System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out float sec))
                        steps.Add(new Step { Wait = Mathf.Max(0f, sec) });
                }
                else if (s[0] == '!') steps.Add(new Step { Id = s.Substring(1).Trim(), Submit = true });
                else steps.Add(new Step { Id = s });
            }
            map[task] = steps;
        }
        return map;
    }
}
#endif
