using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

// 걷기와 심사를 잇는다. 씬에 하나 둔다.
//
// 하는 일
//  1. 플레이어가 TaskStation 구역에 들어선 것을 기억한다.
//  2. GameFlow.WaitBeforeTask 고리를 채워서, 그 과제 지점에 닿을 때까지 다음 과제를 기다리게 한다.
//  3. 과제가 시작되면 시점을 옮긴다.
//     글 과제(GameFlow.IsFormTask): 화면(UiGroup)을 가린 채 그 지점의 모니터(TaskStation.Screen.ViewPoint, 없으면
//       CameraPoint)로 다가가고(0.9초), 닿으면 모니터를 "live"로 두고 화면을 0.25초에 띄운다. 바탕은 불투명(TaskBackgroundAlpha 1).
//     맵 과제: 바탕을 비우고(TaskBackgroundAlpha 0) 자막·진행 표시가 보이게 화면을 띄운 채 CameraPoint로 옮긴다(0.8초).
//       선택이 끝나면(행동을 받는 시간이 끝나면) 그 지점에 AfterPoint가 있으면 짧은 암전 컷으로 그리로 가서
//       AfterSeconds 동안 보여 주고, 다시 암전 컷으로 원래 고정 시점에 돌아온다(AfterShot).
//     같은 자리에서 이어지는 과제(1·2·3, 6→7, 9·10, 12·13)는 물러나지 않는다.
//  4. 걸을 차례가 되면 화면을 0.18초에 지우고 모니터를 "idle"로 되돌린 뒤 물러난다(0.7초).
//  5. 고정 시점에서 Clickable을 누르면 GameFlow.SubmitAction(과제 번호, ActionId)를 부른다.
//  6. 받아들여진 행동과 끝난 과제를 WorldDoor에 알려 문을 연다.
//  7. 11번 버튼: 첫 누름 뒤 커서가 3D 버튼 밖에 나갔다 다시 들어오면 "hand"를 보낸다.
//  8. 한 판이 다시 시작되면 플레이어를 처음 자리로 옮기고 문·지점·레버·해치를 되돌린다.
//  9. 걷는 동안의 조준점과 첫 조작 안내(WorldHud)를 붙인다.
// 화면 투명도는 여기서만 바꾼다. 과제가 아닌 화면(뉴스, 안내문, 판정 이후)에서는 늘 불투명하게 다 보인다.
[DefaultExecutionOrder(-50)]
public class WorldBridge : MonoBehaviour
{
    [Header("연결")]
    // 비우면 씬에서 찾는다.
    public GameFlow Flow;
    public FixedCameraRig Rig;
    public ClickRaycaster Raycaster;
    // 플레이어(CharacterController가 붙은 오브젝트). 다시 시작할 때 처음 자리로 옮긴다.
    public CharacterController Player;

    [Header("진행")]
    // GameFlow의 WaitBeforeTask 고리를 써서 지점에 닿을 때까지 기다린다.
    public bool WaitForStations = true;
    public bool ResetWorldOnNewRun = true;

    [Header("시간(초)")]
    public float ApproachSeconds = 0.9f;   // 모니터로 다가가기
    public float MapMoveSeconds = 0.8f;    // 맵 과제 시점으로 옮기기
    public float CutFadeSeconds = 0.18f;   // 선택 뒤 장면 컷의 암전·밝아짐 한 번
    public float RetreatSeconds = 0.7f;    // 물러나기
    public float UiInSeconds = 0.25f;      // 화면 켜짐
    public float UiOutSeconds = 0.18f;     // 화면 꺼짐
    // 고정 시점이 걷기 자리에서 이만큼 넘게 떨어져 있고 화면이 다 덮고 있으면 화면 뒤에서 바로 돌린다(새 판 시작 등).
    public float FarSnapDistance = 6f;

    [Header("화면 UI")]
    // 맵 과제에서 화면 버튼을 숨긴다(물건을 직접 누른다).
    public bool HideButtonsInWorldTasks = true;
    // 걷는 동안 지난 과제 화면을 숨긴다.
    public bool HideUiWhileWalking = true;
    // 걷기로 돌아갈 때 커서를 다시 잠근다(창에 초점이 있을 때만. 없으면 화면을 누르면 이동 스크립트가 잠근다).
    public bool LockCursorAfterExit = true;

    [Header("개발자 방 뉴스(씬에 DevRoom이 있을 때)")]
    public float NewsBlackOutSeconds = 0.6f;   // 마지막 뉴스로 들어갈 때 지금 화면을 암전
    public float NewsRevealSeconds = 0.9f;     // 방·입구에서 밝아지기
    public float NewsApproachSeconds = 1.1f;   // 책상 모니터로 다가가기
    public float NewsBackSeconds = 0.5f;       // 모니터에서 물러나기
    public float NewsLeaveFadeSeconds = 0.7f;  // 물러나며 암전
    public float NewsLightSeconds = 0.4f;      // 모니터가 켜지며 방이 밝아지기

    [Header("오프닝(씬에 'TitlePoint'가 있을 때: 창구 앞에서 부스 안 드론을 마주 본다)")]
    // 오프닝 동안 깔아 두는 판의 알파. UI는 선형 색 공간에서 섞이므로 화면에 보이는 밝기는 (1-알파)^(1/2.2)만큼 남는다.
    // 0.62 → 선형 0.38 → 화면 밝기 약 64%(시안처럼 배경이 보이되 제목이 또렷하게). 판 색은 OpeningTint(짙은 푸른 회색)라
    // 장면이 푸른 회색 쪽으로 눌린다.
    public float OpeningDim = 0.62f;
    public Color OpeningTint = new Color32(0x0E, 0x15, 0x20, 0xFF);
    public float OpeningRevealSeconds = 1.2f;  // 처음 검은 판에서 그 어둡기까지
    public float OpeningPushMeters = 0.15f;    // 카메라를 앞으로 미는 거리
    public float OpeningPushSeconds = 20f;     // 그 시간(부드럽게 출발해 부드럽게 선다)
    public float OpeningOutSeconds = 0.4f;     // 오프닝이 끝나면 검은 판을 1로
    public const string TitlePointName = "TitlePoint";

    [Header("11번 손 움직임")]
    public int HandTask = 11;
    public string HandWatchAction = "press";
    public string HandAction = "hand";

    // ---------- 상태 ----------
    // Approach: 글 과제 지점에 닿아 모니터로 다가가는 중(과제는 아직 시작 전, 화면은 가려 둔다).
    // News: 개발자 방에서 뉴스를 보는 중(화면 투명도는 뉴스 쪽 흐름이 정한다).
    // Lobby: 시작 뉴스가 끝나 입구에서 조작을 돌려받은 뒤, 1번 지점을 기다리기 전.
    enum Mode { Ui, Walking, Approach, Task, News, Lobby }
    Mode mode = Mode.Ui;
    int modeTask;

    readonly HashSet<int> reached = new HashSet<int>();
    readonly Dictionary<int, TaskStation> stations = new Dictionary<int, TaskStation>();
    bool hookInstalled;
    int runsStarted;

    Transform holdPoint;
    Vector3 spawnPos;
    Quaternion spawnRot;

    GameObject stage;
    WorldHud hud;

    // 화면(UiGroup) 투명도 움직임
    float uiFrom, uiTo = 1f, uiStart, uiDur;
    bool uiTween;

    Coroutine shot;           // 지금 시점 연출(과제 들어가기, 걷기로 나오기)
    bool shotBusy;            // 그 연출이 아직 도는 중인가
    bool lastTaskWasMap;      // 바로 앞 과제가 맵 과제였나(맵 → 글이면 화면 바탕이 바뀌므로 한 번 가렸다 띄운다)
    Coroutine after;          // 선택 뒤 장면
    bool afterBusy;
    bool afterDark;           // 선택 뒤 장면이 검은 판을 쓰는 중
    float afterEndsAt;        // 선택 뒤 장면이 끝날 예정 시각
    bool acceptSeen, afterDone;
    MonitorScreen liveScreen; // 지금 "live"로 둔 모니터

    bool handPressed, handOutside, handWasOver;
    float nextButtonSweep;

    // 개발자 방 뉴스
    DevRoom room;
    Image black;
    float blackFrom, blackTo, blackStart, blackDur;
    bool blackTween;
    bool newsHookSeen;
    float startedAt;
    float finalLeftAt = -1f;
    bool skipNextReset;
    int lobbyScreenId;
    float[] lightBase;
    bool lightsDriven, feedOn;
    float lightFrom, lightTo, lightStart, lightDur, lightLevel;
    float noiseSeed;

    // 오프닝 배경
    Transform titlePoint, titleHold;
    bool openingShown;
    float openingAt;
    Color blackTint = Color.black; // 검은 판 색(오프닝 동안만 OpeningTint)

    // 지금 고리가 걸려 있는가(인스펙터 확인용).
    public bool HookInstalled => hookInstalled;

    CanvasGroup Group => Flow != null ? Flow.UiGroup : null;
    static float Now => Time.unscaledTime;

    // ---------- 시작 ----------
    void Awake()
    {
        if (Rig == null) Rig = FindAnyObjectByType<FixedCameraRig>();
        if (Raycaster == null) Raycaster = FindAnyObjectByType<ClickRaycaster>();
        if (Player == null) Player = FindAnyObjectByType<CharacterController>();
        if (Player != null)
        {
            spawnPos = Player.transform.position;
            spawnRot = Player.transform.rotation;
        }
        FixUiInputModule();

        holdPoint = new GameObject("WorldBridge HoldPoint").transform;
        holdPoint.SetParent(transform, false);

        hud = GetComponent<WorldHud>();
        if (hud == null) hud = gameObject.AddComponent<WorldHud>();
        hud.UsePlayer(Player);

        // 개발자 방이 있으면 첫 프레임부터 검게 둔다(입구 복도가 한 프레임도 보이지 않게).
        noiseSeed = UnityEngine.Random.Range(0f, 100f);
        room = FindAnyObjectByType<DevRoom>();
        if (room != null && !RoomReady())
        {
            Debug.LogWarning("[WorldBridge] DevRoom의 ViewPoint·Screen·Screen.ViewPoint 또는 FixedCameraRig가 비어 있어 뉴스는 전체 화면으로만 나옵니다.", room);
            room = null;
        }
        if (room != null)
        {
            BuildBlack();
            SetBlack(1f, 0f);
        }
    }

    void OnEnable()
    {
        TaskStation.Entered += OnStationEntered;
        Clickable.Clicked += OnClicked;
    }

    void OnDisable()
    {
        TaskStation.Entered -= OnStationEntered;
        Clickable.Clicked -= OnClicked;
    }

    void Start()
    {
        if (Flow == null) Flow = GameFlow.Instance != null ? GameFlow.Instance : FindAnyObjectByType<GameFlow>();
        if (Flow == null)
        {
            Debug.LogWarning("[WorldBridge] 씬에 GameFlow가 없습니다. CharacterController가 있는 씬에서는 자동으로 만들어지지 않으니 직접 두십시오.", this);
            return;
        }

        CollectStations();
        Flow.TaskStarted += OnTaskStarted;
        Flow.TaskEnded += OnTaskEnded;
        Flow.ActionReceived += OnActionReceived;
        Flow.ScreenReady += OnScreenReady;
        if (Rig != null) Rig.ExitFinished += OnRigExited;

        if (WaitForStations)
        {
            Flow.WaitBeforeTask = WaitBeforeTask;
            hookInstalled = true;
        }

        FindStage();
        startedAt = Now;
        if (room != null)
        {
            // 개발자 방 모니터는 뉴스 전용: 과제 모니터의 HUD 바탕 틀을 띄우지 않는다.
            if (room.Screen != null) room.Screen.NewsOnly = true;
            Flow.NewsEnter = final => Guarded(NewsEnterBody(final), "NewsEnter");
            Flow.NewsFeedReady = OnNewsFeedReady;
            Flow.NewsApproach = () => Guarded(NewsApproachBody(), "NewsApproach");
            Flow.NewsLeave = final => Guarded(NewsLeaveBody(final), "NewsLeave");
            // 검은 판 뒤에서 조작을 잠그고 뉴스 고리를 기다린다.
            mode = Mode.News;
            HoldHere();
            SetRaycaster(false);
            Flow.TaskBackgroundAlpha = 1f;

            // 오프닝 배경: 씬 생성기가 둔 'TitlePoint'(개발자 방 창구 앞, 부스 안 드론을 마주 보는 자리)가 있으면
            // 오프닝 화면의 검은 바탕을 비우고 그 3D 장면을 어둡게 깔아 보여 준다(TickOpening).
            var tp = GameObject.Find(TitlePointName);
            if (tp != null && Rig != null)
            {
                titlePoint = tp.transform;
                titleHold = new GameObject("WorldBridge TitleHold").transform;
                titleHold.SetParent(transform, false);
                Flow.OpeningBackdropAlpha = 0f;
            }
        }
        // 시작 뉴스·안내문은 화면 UI다. 커서를 풀고 걷기를 잠가 둔다.
        else EnterUiMode();
    }

    void OnDestroy()
    {
        if (Flow == null) return;
        Flow.TaskStarted -= OnTaskStarted;
        Flow.TaskEnded -= OnTaskEnded;
        Flow.ActionReceived -= OnActionReceived;
        Flow.ScreenReady -= OnScreenReady;
        if (Rig != null) Rig.ExitFinished -= OnRigExited;
        if (hookInstalled) Flow.WaitBeforeTask = null;
        if (room != null)
        {
            Flow.NewsEnter = null;
            Flow.NewsFeedReady = null;
            Flow.NewsApproach = null;
            Flow.NewsLeave = null;
        }
        RestoreLights();
        // 화면이 투명한 채 남지 않게 한다.
        var g = Group;
        if (g != null)
        {
            g.alpha = 1f;
            g.blocksRaycasts = true;
        }
        if (stage != null && !stage.activeSelf) stage.SetActive(true);
    }

    void CollectStations()
    {
        stations.Clear();
        foreach (var s in FindObjectsByType<TaskStation>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (s == null || s.TaskNumber <= 0) continue;
            // 같은 번호가 여럿이면 CameraPoint가 있는 쪽을 쓴다.
            if (!stations.TryGetValue(s.TaskNumber, out var old) || (old.CameraPoint == null && s.CameraPoint != null))
                stations[s.TaskNumber] = s;
        }
    }

    // ---------- 고리: 과제 n 앞에서 기다리기 ----------
    IEnumerator WaitBeforeTask(int n)
    {
        // 시작 뉴스가 검은 동안 이미 되돌렸으면(개발자 방) 다시 하지 않는다(걷기 시작한 플레이어를 끌어오지 않게).
        if (n == 1 && runsStarted > 0 && ResetWorldOnNewRun && !skipNextReset) ResetWorld();
        if (n == 1) skipNextReset = false;
        if (stations.ContainsKey(n) && !reached.Contains(n))
        {
            EnterWalking();
            while (!reached.Contains(n)) yield return null;
        }

        // 글 과제는 모니터에 도착한 뒤에 시작한다(화면이 켜진 뒤 첫 대사가 찍히게).
        if (GameFlow.IsFormTask(n)) yield return PreApproach(n);
    }

    // 과제 n이 시작되기 전에 그 지점의 모니터(없으면 CameraPoint)로 다가간다. 이미 그 자리면 바로 끝난다.
    // 선택 뒤 장면(6번)이 돌고 있으면 끝날 때까지 기다린다. 어느 경우에도 정해진 시간 안에 끝나 진행을 막지 않는다.
    IEnumerator PreApproach(int n)
    {
        if (Rig == null || !stations.TryGetValue(n, out var st) || st == null) yield break;
        var target = st.FormViewPoint;
        if (target == null) yield break;

        float afterLimit = Mathf.Max(Now, afterEndsAt) + 2f;
        while (afterBusy && Now < afterLimit) yield return null;
        if (afterBusy) StopAfter();
        if (!NeedsMove(target)) yield break;

        mode = Mode.Approach;
        modeTask = 0;
        StopShot();
        SetRaycaster(false);
        FadeUi(0f, 0f);
        ApplyStage();
        ApproachTo(st, target);
        float until = Now + ApproachSeconds + 1f;
        while (Rig.IsMoving && Now < until) yield return null;
    }

    // 모니터면 화면 가운데를 바라보며, 화면이 뷰를 채우는 시야각으로 다가간다.
    void ApproachTo(TaskStation st, Transform target)
    {
        var screen = st != null ? st.Screen : null;
        if (screen != null && screen.ViewPoint == target)
            Rig.Enter(target, ApproachSeconds, screen.FitFov(Rig.Aspect), screen.transform.position);
        else
            Rig.Enter(target, ApproachSeconds);
    }

    void OnStationEntered(TaskStation s)
    {
        if (s == null) return;
        reached.Add(s.TaskNumber);
    }

    // ---------- GameFlow 이벤트 ----------
    void OnTaskStarted(int n)
    {
        if (n == 1)
        {
            if (!hookInstalled && runsStarted > 0 && ResetWorldOnNewRun) ResetWorld();
            runsStarted++;
        }
        EnterTask(n);
    }

    void OnTaskEnded(int n)
    {
        foreach (var d in FindObjectsByType<WorldDoor>(FindObjectsSortMode.None)) d.NotifyTaskEnded(n);
        if (n >= Tasks.Count) EnterUiMode(); // 판정·요약·제안은 화면 UI
    }

    void OnActionReceived(int task, string id)
    {
        foreach (var d in FindObjectsByType<WorldDoor>(FindObjectsSortMode.None)) d.NotifyAction(task, id);
        if (task == HandTask && id == HandWatchAction) handPressed = true;
    }

    void OnScreenReady(int id)
    {
        // 판정 화면은 늘 다 보이게(어느 경로로 와도).
        if (id == GameFlow.VerdictScreenId && mode != Mode.Ui) EnterUiMode();
    }

    void OnRigExited()
    {
        if (!LockCursorAfterExit || (mode != Mode.Walking && mode != Mode.Lobby) || !Application.isFocused) return;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void OnClicked(Clickable c)
    {
        if (c == null || mode != Mode.Task || Flow == null) return;
        int task = c.TaskNumber > 0 ? c.TaskNumber : Flow.CurrentTask;
        if (task != Flow.CurrentTask || string.IsNullOrEmpty(c.ActionId)) return;
        Flow.SubmitAction(task, c.ActionId);
    }

    // ---------- 모드 ----------
    // 과제가 아닌 화면: 그 자리에 시점을 고정하고 화면을 바로 다 띄운다.
    void EnterUiMode() => EnterUiMode(0f);

    void EnterUiMode(float fadeSeconds)
    {
        mode = Mode.Ui;
        modeTask = 0;
        StopShot();
        StopAfter();
        HoldHere();
        SetRaycaster(false);
        if (Flow != null) Flow.TaskBackgroundAlpha = 1f;
        IdleLiveScreen();
        FadeUi(1f, fadeSeconds);
        ApplyStage();
    }

    void EnterWalking()
    {
        mode = Mode.Walking;
        modeTask = 0;
        SetRaycaster(false);
        StartShot(WalkShot());
    }

    void EnterTask(int n)
    {
        mode = Mode.Task;
        modeTask = n;
        handPressed = handOutside = handWasOver = false;
        acceptSeen = afterDone = false;
        StopShot();
        ApplyStage();

        stations.TryGetValue(n, out var st);
        bool form = GameFlow.IsFormTask(n);
        // 과제 화면은 이 직후(같은 프레임)에 바탕 불투명도를 읽어 만들어진다.
        if (Flow != null) Flow.TaskBackgroundAlpha = form ? 1f : 0f;

        if (form)
        {
            // 옮겨 가야 하면 새 화면(불투명)이 맵 위에 툭 뜨지 않게 바로 가린다.
            var target = st != null ? st.FormViewPoint : null;
            if (afterBusy || lastTaskWasMap || (target != null && NeedsMove(target))) FadeUi(0f, 0f);
            StartShot(FormShot(st));
        }
        else StartShot(MapShot(st));
        lastTaskWasMap = !form;
    }

    // 글 과제: 모니터로 다가간 뒤 화면을 띄운다.
    IEnumerator FormShot(TaskStation st)
    {
        while (afterBusy) yield return null;

        var screen = st != null ? st.Screen : null;
        var target = st != null ? st.FormViewPoint : null;
        if (target == null || Rig == null) HoldHere();
        else if (NeedsMove(target))
        {
            FadeUi(0f, 0f);
            ApproachTo(st, target);
            float until = Now + ApproachSeconds + 1f;
            while (Rig.IsMoving && Now < until) yield return null;
        }

        if (liveScreen != null && liveScreen != screen) IdleLiveScreen();
        // 모니터가 뷰를 채운 뒤 화면(HUD)을 띄운다. 모니터는 그동안 평소 화면(HUD와 같은 자리의 바탕 틀) 그대로 두고,
        // 화면이 다 뜬 뒤에(불투명한 바탕이 덮은 뒤에) 비운다. 그래야 두 글자가 엇갈려 겹쳐 보이는 순간이 없다.
        var g = Group;
        bool rising = g != null && g.alpha < 0.99f;
        FadeUi(1f, UiInSeconds);
        if (screen != null && screen.ViewPoint == target)
        {
            if (rising)
            {
                float until = Now + UiInSeconds;
                while (Now < until) yield return null;
            }
            screen.SetMode("live");
            liveScreen = screen;
        }
    }

    // 맵 과제: 자막·진행 표시가 보이게 화면을 띄운 채 CameraPoint로 옮긴다.
    IEnumerator MapShot(TaskStation st)
    {
        while (afterBusy) yield return null;

        IdleLiveScreen();
        FadeUi(1f, UiInSeconds);
        var cp = st != null ? st.CameraPoint : null;
        if (cp != null && Rig != null)
        {
            if (NeedsMove(cp)) Rig.Enter(cp, MapMoveSeconds);
        }
        else HoldHere();
    }

    // 걷기로: 화면을 지우고 모니터를 평소로 돌린 뒤 물러난다.
    IEnumerator WalkShot()
    {
        while (afterBusy) yield return null;

        var g = Group;
        bool covered = g != null && g.alpha > 0.99f && Flow != null && Flow.CurrentTask == 0;
        if (Rig != null && Rig.IsFixed)
        {
            float far = (Rig.CameraPosition - Rig.HomePosition).magnitude;
            // 불투명한 화면(안내문 등)이 덮고 있고 멀면 화면 뒤에서 바로 돌린다. 거의 같은 자리여도 바로.
            if ((covered && far > FarSnapDistance) || far < 0.02f) Rig.Exit(0f);
        }

        // 화면이 사라지는 동안 뒤의 모니터는 이미 평소 화면이다(빈 검은 화면이 한 프레임 비치지 않게).
        if (liveScreen != null) liveScreen.SetModeNow("idle");
        if (HideUiWhileWalking && g != null && g.alpha > 0.001f)
        {
            FadeUi(0f, UiOutSeconds);
            float until = Now + UiOutSeconds;
            while (Now < until) yield return null;
        }
        else if (HideUiWhileWalking) FadeUi(0f, 0f);

        IdleLiveScreen();
        if (Rig != null) Rig.Exit(RetreatSeconds);
        ApplyStage();
    }

    // 선택 뒤 장면: 날아가지 않고 컷으로 바꾼다(AfterPoint는 벽 너머라 옮겨 가면 벽을 뚫는다).
    // 짧게 어두워짐 → 검은 동안 AfterPoint로 바로 → 밝아짐 → AfterSeconds 동안 보여 줌(밝아지는 시간 포함)
    // → 다시 어두워짐 → 검은 동안 원래 고정 시점(보통 그 과제의 CameraPoint)으로 바로 → 밝아짐.
    // 검은 판(캔버스 9)은 3D와 걷기 표시만 덮고 과제 자막(캔버스 10)은 덮지 않아 자막이 끊기지 않는다.
    // 과제 진행은 GameFlow가 따로 이어 간다. 다음 연출(7번 모니터로 다가가기 등)은 밝아진 뒤에 시작한다.
    IEnumerator AfterShot(TaskStation st)
    {
        afterBusy = true;
        StopShot();
        EnsureBlack();
        float fade = Mathf.Max(0.02f, CutFadeSeconds);
        float hold = Mathf.Max(0.5f, st.AfterSeconds);
        afterEndsAt = Now + fade * 3f + hold;
        Transform back = Rig.IsFixed ? Rig.Target : null;
        if (back == null || back == st.AfterPoint) back = st.CameraPoint;

        afterDark = true;
        SetBlack(1f, fade);
        float until = Now + fade;
        while (Now < until) yield return null;
        SetBlack(1f, 0f);
        Rig.Enter(st.AfterPoint, 0f);
        SetBlack(0f, fade);

        until = Now + hold;
        while (Now < until) yield return null;

        SetBlack(1f, fade);
        until = Now + fade;
        while (Now < until) yield return null;
        SetBlack(1f, 0f);
        if (back != null) Rig.Enter(back, 0f);
        else Rig.Exit(0f);
        SetBlack(0f, fade);
        until = Now + fade;
        while (Now < until) yield return null;

        afterDark = false;
        afterBusy = false;
        after = null;
    }

    // 검은 판이 없으면(개발자 방이 없는 씬) 만든다.
    void EnsureBlack()
    {
        if (black != null) return;
        BuildBlack();
        SetBlackAlpha(0f);
    }

    void TryAfterShot(int n)
    {
        if (Rig == null || !stations.TryGetValue(n, out var st) || st == null || st.AfterPoint == null) return;
        if (after != null) StopCoroutine(after);
        after = StartCoroutine(AfterShot(st));
    }

    void StartShot(IEnumerator routine)
    {
        StopShot();
        if (!isActiveAndEnabled) return;
        shotBusy = true;
        shot = StartCoroutine(Shot(routine));
    }

    // 연출 본체를 돌리고 끝나면 표시를 내린다(첫 프레임에 바로 끝나도 맞게).
    IEnumerator Shot(IEnumerator body)
    {
        while (body.MoveNext()) yield return body.Current;
        shotBusy = false;
    }

    void StopShot()
    {
        if (shot != null) StopCoroutine(shot);
        shot = null;
        shotBusy = false;
    }

    void StopAfter()
    {
        if (after != null) StopCoroutine(after);
        after = null;
        afterBusy = false;
        // 어두운 채 멈췄으면 뉴스 밖에서는 TickNews가 걷어 낸다.
        afterDark = false;
    }

    // 지금 시점(가 있거나 가는 중)이 target과 다른가.
    bool NeedsMove(Transform target)
    {
        if (Rig == null || target == null) return false;
        if (!Rig.IsFixed || Rig.Target == null) return true;
        var cur = Rig.Target;
        if (cur == target) return false;
        return (cur.position - target.position).sqrMagnitude > 0.0025f || Quaternion.Angle(cur.rotation, target.rotation) > 1f;
    }

    // 지금 카메라 자리에서 시점을 고정한다(이동 잠금, 커서 풀림).
    void HoldHere()
    {
        if (Rig == null) return;
        if (Rig.IsFixed) return; // 이미 고정이면 그 자리 그대로
        var cam = Rig.CameraTransform != null ? Rig.CameraTransform : Rig.transform;
        holdPoint.SetPositionAndRotation(cam.position, cam.rotation);
        Rig.Enter(holdPoint, 0f);
    }

    void IdleLiveScreen()
    {
        if (liveScreen != null) liveScreen.SetMode("idle");
        liveScreen = null;
    }

    void SetRaycaster(bool on)
    {
        if (Raycaster != null) Raycaster.Active = on;
    }

    // ---------- 화면 투명도 ----------
    // 화면 전체(UiGroup)를 seconds 동안 to로. 0초면 바로. 감속 곡선(1-(1-t)^3).
    void FadeUi(float to, float seconds)
    {
        var g = Group;
        if (g == null) return;
        to = Mathf.Clamp01(to);
        if (seconds <= 0f || Mathf.Abs(g.alpha - to) < 0.001f)
        {
            uiTween = false;
            uiTo = to;
            g.alpha = to;
            ApplyGroupFlags();
            return;
        }
        if (uiTween && Mathf.Approximately(uiTo, to)) return; // 이미 그쪽으로 가는 중
        uiFrom = g.alpha;
        uiTo = to;
        uiStart = Now;
        // 반쯤 와 있으면 남은 만큼만 걸린다.
        uiDur = Mathf.Max(0.02f, seconds * Mathf.Abs(to - uiFrom));
        uiTween = true;
        ApplyGroupFlags();
    }

    void TickUi()
    {
        var g = Group;
        if (g == null) return;
        if (uiTween)
        {
            float t = Mathf.Clamp01((Now - uiStart) / uiDur);
            float u = 1f - t;
            g.alpha = Mathf.Lerp(uiFrom, uiTo, 1f - u * u * u);
            if (t >= 1f)
            {
                g.alpha = uiTo;
                uiTween = false;
            }
        }
        ApplyGroupFlags();
        ApplyStage();
    }

    // 다 떠 있을 때만 클릭을 받는다(다가가는 중·뜨는 중·걷는 중에는 받지 않는다).
    void ApplyGroupFlags()
    {
        var g = Group;
        if (g == null) return;
        bool block = !uiTween && uiTo >= 0.999f;
        if (g.blocksRaycasts != block) g.blocksRaycasts = block;
    }

    // 걷는 동안 화면이 다 지워졌으면 화면 오브젝트를 꺼서 보이지 않는 버튼·입력칸이 Enter 등을 받지 않게 한다.
    void ApplyStage()
    {
        if (stage == null) FindStage();
        if (stage == null) return;
        var g = Group;
        bool hidden = (mode == Mode.Walking || mode == Mode.Approach) && HideUiWhileWalking && !uiTween && uiTo <= 0.001f && (g == null || g.alpha <= 0.001f);
        if (stage.activeSelf == hidden) stage.SetActive(!hidden);
    }

    void FindStage()
    {
        var g = Group;
        if (g == null) return;
        var st = g.transform.Find("Stage");
        stage = st != null ? st.gameObject : null;
    }

    // ---------- 개발자 방 뉴스 ----------
    bool RoomReady() => room != null && room.ViewPoint != null && room.Screen != null && room.Screen.ViewPoint != null && Rig != null;

    // 고리 본체를 한 걸음씩 돌리며 예외를 잡는다. 예외가 나면 로그를 남기고 검은 판을 걷은 뒤 바로 돌아온다.
    IEnumerator Guarded(IEnumerator body, string what)
    {
        newsHookSeen = true;
        while (true)
        {
            object cur;
            try
            {
                if (!body.MoveNext()) yield break;
                cur = body.Current;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                AbortNews(what + " 예외");
                yield break;
            }
            yield return cur;
        }
    }

    // 뉴스 연출을 그만두고 화면 모드로 돌린다(검은 판은 반드시 걷는다).
    void AbortNews(string why)
    {
        Debug.LogWarning("[WorldBridge] 개발자 방 연출을 건너뜀: " + why, this);
        finalLeftAt = -1f;
        newsHookSeen = true;
        SetBlack(0f, 0f);
        RestoreLights();
        if (mode == Mode.News) EnterUiMode();
    }

    // (final) 방에 앉은 시점으로 들어간다. 마지막 뉴스면 지금 화면을 먼저 암전한다. 밝아지면 돌아온다.
    IEnumerator NewsEnterBody(bool final)
    {
        finalLeftAt = -1f;
        if (!RoomReady())
        {
            AbortNews("DevRoom 참조가 비어 있음");
            yield break;
        }
        mode = Mode.News;
        modeTask = 0;
        StopShot();
        StopAfter();
        SetRaycaster(false);
        IdleLiveScreen();
        if (Flow != null) Flow.TaskBackgroundAlpha = 1f;

        if (black.color.a < 0.99f || blackTo < 0.99f)
        {
            SetBlack(1f, NewsBlackOutSeconds);
            FadeUi(0f, NewsBlackOutSeconds);
            float until = Now + NewsBlackOutSeconds;
            while (Now < until) yield return null;
        }
        SetBlack(1f, 0f);
        FadeUi(0f, 0f);

        // 방: 모니터는 꺼진 채, 방 빛도 꺼 둔다(영상이 오면 켜진다).
        CaptureLights();
        feedOn = false;
        LightTo(0f, 0f);
        room.Screen.SetFullFeed(null);
        room.Screen.SetMode("off");
        Rig.Enter(room.ViewPoint, 0f, room.ViewFov);

        SetBlack(0f, NewsRevealSeconds);
        float end = Now + NewsRevealSeconds;
        while (Now < end) yield return null;
    }

    // 뉴스 영상이 첫 프레임을 냈을 때(도입 → 유지로 바뀔 때 다시), 끝날 때 null.
    void OnNewsFeedReady(Texture tex)
    {
        newsHookSeen = true;
        try
        {
            if (room == null || room.Screen == null) return;
            if (tex != null)
            {
                room.Screen.SetFullFeed(tex);
                room.Screen.SetMode("idle");
                if (!feedOn)
                {
                    feedOn = true;
                    LightTo(1f, NewsLightSeconds);
                }
            }
            else
            {
                feedOn = false;
                room.Screen.SetFullFeed(null);
                room.Screen.SetMode("off");
                RestoreLights();
            }
        }
        catch (Exception e) { Debug.LogException(e); }
    }

    // 책상 모니터로 다가간다(화면 가운데를 바라보며, 화면이 가득 차는 시야각으로). 도착하면 화면을 띄우며 돌아온다.
    IEnumerator NewsApproachBody()
    {
        if (!RoomReady()) yield break;
        mode = Mode.News;
        var scr = room.Screen;
        Rig.Enter(scr.ViewPoint, NewsApproachSeconds, scr.FitFov(Rig.Aspect), scr.transform.position);
        float until = Now + NewsApproachSeconds + 1f;
        while (Rig.IsMoving && Now < until) yield return null;
        // 뉴스 화면이 이 뒤 0.25초에 켜진다. 화면 전체(UiGroup)도 같은 시간에 띄운다.
        FadeUi(1f, UiInSeconds);
    }

    // (final) 모니터에서 물러나며 암전. 시작 뉴스면 검은 동안 입구로 되돌리고 밝아지며 조작을 돌려준 뒤 돌아온다.
    // 마지막 뉴스면 검은 채로 돌아온다(새 판의 NewsEnter가 검은 상태에서 이어 받는다).
    IEnumerator NewsLeaveBody(bool final)
    {
        if (!RoomReady())
        {
            AbortNews("DevRoom 참조가 비어 있음");
            yield break;
        }
        mode = Mode.News;
        FadeUi(0f, UiOutSeconds);
        Rig.Enter(room.ViewPoint, NewsBackSeconds, room.ViewFov);
        SetBlack(1f, NewsLeaveFadeSeconds);
        float until = Now + NewsLeaveFadeSeconds;
        while (Now < until) yield return null;
        SetBlack(1f, 0f);
        FadeUi(0f, 0f);

        if (final)
        {
            finalLeftAt = Now;
            yield break;
        }

        // 검은 동안: 고정 시점을 풀고(카메라는 플레이어 머리로) 세상을 되돌리며 플레이어를 시작 자리로.
        room.Screen.SetMode("off");
        mode = Mode.Lobby;
        modeTask = 0;
        if (Rig.IsFixed) Rig.Exit(0f);
        ResetWorld();
        skipNextReset = true;
        lobbyScreenId = stage != null && stage.transform.childCount > 0
            ? stage.transform.GetChild(stage.transform.childCount - 1).GetInstanceID() : 0;
        FadeUi(0f, 0f);
        ApplyStage();

        SetBlack(0f, NewsRevealSeconds);
        float end = Now + NewsRevealSeconds;
        while (Now < end) yield return null;
    }

    // 오프닝 화면(Flow.InOpening)이 떠 있는 동안: 카메라를 TitlePoint에 바로 놓고, 검은 판을 OpeningDim까지 걷고,
    // OpeningPushSeconds에 걸쳐 OpeningPushMeters만큼 앞으로 민다. 오프닝이 끝나면 검은 판을 1로 올린다
    // (그 뒤는 뉴스 고리 NewsEnter가 검은 채로 이어 받는다). 새 판의 오프닝에서도 같다. 조작은 내내 잠겨 있다.
    void TickOpening()
    {
        if (titlePoint == null || room == null || Flow == null || Rig == null || black == null) return;
        bool on = Flow.InOpening && mode == Mode.News;
        if (on && !openingShown)
        {
            openingShown = true;
            openingAt = Now;
            titleHold.SetPositionAndRotation(titlePoint.position, titlePoint.rotation);
            Rig.Enter(titleHold, 0f);
            blackTint = OpeningTint; // 다 덮인 검은 판 뒤에서 바꾼다
            SetBlack(1f, 0f);
            SetBlack(Mathf.Clamp01(OpeningDim), OpeningRevealSeconds);
        }
        else if (!on && openingShown)
        {
            openingShown = false;
            if (mode == Mode.News) SetBlack(1f, OpeningOutSeconds);
        }
        // 오프닝이 끝나 판이 다 덮였거나(또는 뉴스 밖으로 나갔으면) 판 색을 검정으로 되돌린다.
        if (!openingShown && blackTint != Color.black && ((!blackTween && black.color.a > 0.99f) || mode != Mode.News))
        {
            blackTint = Color.black;
            SetBlackAlpha(black.color.a);
        }

        if (openingShown && Rig.IsFixed && !Rig.IsMoving && Rig.Target == titleHold)
        {
            float x = Mathf.Clamp01((Now - openingAt) / Mathf.Max(0.1f, OpeningPushSeconds));
            float k = x * x * (3f - 2f * x);
            var cam = Rig.CameraTransform != null ? Rig.CameraTransform : Rig.transform;
            cam.SetPositionAndRotation(titlePoint.position + titlePoint.forward * (OpeningPushMeters * k), titlePoint.rotation);
        }
    }

    // 매 프레임: 검은 판, 방 빛, 방에 앉은 동안의 숨 쉬는 흔들림.
    void TickNews()
    {
        if (black != null)
        {
            if (blackTween)
            {
                float t = Mathf.Clamp01((Now - blackStart) / blackDur);
                float u = 1f - t;
                SetBlackAlpha(Mathf.Lerp(blackFrom, blackTo, 1f - u * u * u));
                if (t >= 1f) blackTween = false;
            }
            // 뉴스 밖에서는 검은 판이 남지 않게(선택 뒤 장면의 컷 암전은 그쪽이 걷는다).
            if (mode != Mode.News && mode != Mode.Lobby && !afterDark && blackTo > 0f) SetBlack(0f, 0.3f);
        }

        if (room == null) return;

        if (lightsDriven && room.ScreenLights != null && lightBase != null)
        {
            if (lightDur > 0f)
            {
                float t = Mathf.Clamp01((Now - lightStart) / lightDur);
                float u = 1f - t;
                lightLevel = Mathf.Lerp(lightFrom, lightTo, 1f - u * u * u);
                if (t >= 1f) lightDur = 0f;
            }
            // 영상이 나오는 동안 세기가 아주 약하게 일렁인다(느린 잡음 두 겹, ±8% 안쪽).
            float flicker = 1f;
            if (feedOn)
            {
                float a = Mathf.PerlinNoise(noiseSeed, Now * 0.37f) * 2f - 1f;
                float b = Mathf.PerlinNoise(noiseSeed + 17.3f, Now * 1.13f) * 2f - 1f;
                flicker = 1f + 0.08f * Mathf.Clamp(0.7f * a + 0.3f * b, -1f, 1f);
            }
            int n = Mathf.Min(room.ScreenLights.Length, lightBase.Length);
            for (int i = 0; i < n; i++)
                if (room.ScreenLights[i] != null) room.ScreenLights[i].intensity = lightBase[i] * lightLevel * flicker;
        }

        // 방 의자에 앉은 동안: 위치 ±4mm, 회전 ±0.15도의 느린 흔들림. 마우스 시점은 잠겨 있다.
        if (mode == Mode.News && Rig != null && Rig.IsFixed && !Rig.IsMoving && Rig.Target == room.ViewPoint)
        {
            var cam = Rig.CameraTransform != null ? Rig.CameraTransform : Rig.transform;
            var vp = room.ViewPoint;
            float t = Now * 0.23f;
            Vector3 off = new Vector3(Breath(0f, t), Breath(3.1f, t), Breath(6.7f, t)) * 0.004f;
            Quaternion tilt = Quaternion.Euler(Breath(11.9f, t * 0.8f) * 0.15f, Breath(15.2f, t * 0.8f) * 0.15f, 0f);
            cam.SetPositionAndRotation(vp.position + vp.rotation * off, vp.rotation * tilt);
        }
    }

    float Breath(float lane, float t) => Mathf.PerlinNoise(noiseSeed + lane, t) * 2f - 1f;

    void CaptureLights()
    {
        if (room == null || room.ScreenLights == null) return;
        if (lightBase == null || lightBase.Length != room.ScreenLights.Length)
        {
            lightBase = new float[room.ScreenLights.Length];
            for (int i = 0; i < lightBase.Length; i++)
                lightBase[i] = room.ScreenLights[i] != null ? room.ScreenLights[i].intensity : 0f;
        }
        lightsDriven = true;
    }

    void LightTo(float level, float seconds)
    {
        lightFrom = lightLevel;
        lightTo = level;
        lightStart = Now;
        lightDur = seconds;
        if (seconds <= 0f) lightLevel = level;
    }

    // 방 빛을 씬의 원래 세기로 돌리고 더는 움직이지 않는다.
    void RestoreLights()
    {
        if (room != null && room.ScreenLights != null && lightBase != null)
        {
            int n = Mathf.Min(room.ScreenLights.Length, lightBase.Length);
            for (int i = 0; i < n; i++)
                if (room.ScreenLights[i] != null) room.ScreenLights[i].intensity = lightBase[i];
        }
        lightsDriven = false;
        lightLevel = 1f;
        lightDur = 0f;
    }

    // 전체 화면 검은 판. 과제·뉴스 UI 캔버스(10)보다 아래, 걷기 표시(8)보다 위.
    void BuildBlack()
    {
        var go = new GameObject("News Fade", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9;
        var img = new GameObject("Black", typeof(RectTransform)).AddComponent<Image>();
        img.transform.SetParent(go.transform, false);
        var r = img.rectTransform;
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
        img.raycastTarget = false;
        img.color = Color.black;
        black = img;
    }

    // 검은 판을 seconds 동안 to로(감속). 0초면 바로.
    void SetBlack(float to, float seconds)
    {
        if (black == null) return;
        to = Mathf.Clamp01(to);
        if (seconds <= 0f)
        {
            blackTween = false;
            blackTo = to;
            SetBlackAlpha(to);
            return;
        }
        if (blackTween && Mathf.Approximately(blackTo, to)) return;
        blackFrom = black.color.a;
        blackTo = to;
        blackStart = Now;
        blackDur = Mathf.Max(0.02f, seconds);
        blackTween = true;
    }

    void SetBlackAlpha(float a)
    {
        var c = blackTint;
        c.a = Mathf.Clamp01(a);
        black.color = c;
        bool on = c.a > 0.001f;
        if (black.enabled != on) black.enabled = on;
    }

    // ---------- 매 프레임 ----------
    void LateUpdate()
    {
        if (Flow != null) Guard();
        TickUi();
        TickOpening();
        TickNews();

        if (hud != null)
        {
            hud.Walking = (mode == Mode.Walking || mode == Mode.Lobby) && (Rig == null || !Rig.IsFixed);
            if (hud.ViewCamera == null) hud.ViewCamera = ViewCamera();
        }

        if (mode != Mode.Task || Flow == null) return;

        bool map = !GameFlow.IsFormTask(modeTask);
        bool accepting = Flow.AcceptingActions;
        SetRaycaster(map && accepting && !afterBusy);

        // 맵 과제에서 행동을 받는 시간이 끝나면(골랐거나 제한 시간이 지났거나) 선택 뒤 장면.
        if (map)
        {
            if (accepting) acceptSeen = true;
            else if (acceptSeen && !afterDone)
            {
                afterDone = true;
                TryAfterShot(modeTask);
            }
        }

        // GameFlow는 화면을 만든 뒤 조금 있다가 버튼을 붙이므로 계속 살핀다.
        if (map && HideButtonsInWorldTasks && stage != null && Now >= nextButtonSweep)
        {
            nextButtonSweep = Now + 0.05f;
            foreach (var b in stage.GetComponentsInChildren<Button>(false)) b.gameObject.SetActive(false);
        }

        if (modeTask == HandTask) TrackHand();
    }

    // 화면이 투명한 채 남는 경로를 막는다.
    void Guard()
    {
        // 과제 밖(판정 이후, 새 판의 뉴스)인데 과제 상태로 남아 있으면 화면 모드로.
        if (mode == Mode.Task && Flow.CurrentTask == 0) EnterUiMode();
        var g = Group;
        if (g == null) return;
        // 화면 모드는 늘 다 보인다.
        if (mode == Mode.Ui && (uiTo < 1f || (!uiTween && g.alpha < 1f))) FadeUi(1f, 0f);
        // 과제 중인데 시점 연출이 끝났는데도 가려져 있으면 띄운다.
        if (mode == Mode.Task && !shotBusy && !afterBusy && uiTo < 1f) FadeUi(1f, UiInSeconds);

        // 개발자 방: 고리가 끝내 오지 않거나(UI 쪽이 고리를 쓰지 않음) 마지막 뉴스 뒤 새 판이 오지 않으면 풀어 준다.
        // 오프닝 화면(체크 상자)이 떠 있는 동안은 기다림 시간을 세지 않는다.
        if (mode == Mode.News && !newsHookSeen && Flow != null && Flow.InOpening) startedAt = Now;
        // 새 판의 오프닝도 플레이어가 누를 때까지 기다리므로, 마지막 뉴스 뒤 6초 기다림을 그 동안 세지 않는다.
        if (mode == Mode.News && finalLeftAt > 0f && Flow != null && Flow.InOpening) finalLeftAt = Now;
        if (mode == Mode.News && !newsHookSeen && Now - startedAt > 3f) AbortNews("뉴스 고리가 3초 안에 오지 않음");
        if (mode == Mode.News && finalLeftAt > 0f && Now - finalLeftAt > 6f) AbortNews("마지막 뉴스 뒤 새 판이 오지 않음");
        // 입구에서 기다리는 중 GameFlow가 새 화면(창구 앞 안내문 등)을 띄우면 화면 모드로 띄워 보여 준다.
        if (mode == Mode.Lobby && stage != null && stage.transform.childCount > 0)
        {
            var last = stage.transform.GetChild(stage.transform.childCount - 1);
            if (last.GetInstanceID() != lobbyScreenId && last.gameObject.activeSelf) EnterUiMode(UiInSeconds);
        }
    }

    Camera ViewCamera()
    {
        if (Rig != null)
        {
            var t = Rig.CameraTransform != null ? Rig.CameraTransform : Rig.transform;
            var c = t.GetComponent<Camera>();
            if (c != null) return c;
        }
        if (Raycaster != null)
        {
            var c = Raycaster.GetComponent<Camera>();
            if (c != null) return c;
        }
        return Camera.main;
    }

    // 11번: 첫 누름 뒤 커서가 3D 버튼 밖으로 나갔다 다시 들어오면 손 움직임 1회.
    void TrackHand()
    {
        bool over = PointerOverAction(HandTask, HandWatchAction);
        if (handPressed)
        {
            if (handWasOver && !over) handOutside = true;
            if (over && handOutside)
            {
                handOutside = false;
                if (Flow != null) Flow.SubmitAction(HandTask, HandAction);
            }
        }
        handWasOver = over;
    }

    bool PointerOverAction(int task, string actionId)
    {
        var mouse = Mouse.current;
        if (mouse == null) return false;
        Camera c = Raycaster != null ? Raycaster.GetComponent<Camera>() : null;
        if (c == null) c = Camera.main;
        if (c == null) return false;
        Ray ray = c.ScreenPointToRay(mouse.position.ReadValue());
        float dist = Raycaster != null ? Raycaster.MaxDistance : 50f;
        LayerMask mask = Raycaster != null ? Raycaster.Mask : (LayerMask)~0;
        if (!Physics.Raycast(ray, out RaycastHit hit, dist, mask, QueryTriggerInteraction.Ignore)) return false;
        var target = hit.collider != null ? hit.collider.GetComponentInParent<Clickable>() : null;
        return target != null && target.TaskNumber == task &&
               string.Equals(target.ActionId, actionId, StringComparison.OrdinalIgnoreCase);
    }

    // ---------- 다시 시작 ----------
    public void ResetWorld()
    {
        reached.Clear();
        StopAfter();
        IdleLiveScreen();
        // 고정 시점은 화면(새 판의 안내문)이 덮고 있는 동안 원래 자리로 바로 돌린다. 플레이어를 옮기면 카메라도 따라온다.
        if (Rig != null && Rig.IsFixed && Group != null && Group.alpha > 0.99f) Rig.Exit(0f);
        foreach (var s in FindObjectsByType<TaskStation>(FindObjectsInactive.Include, FindObjectsSortMode.None)) s.ResetStation();
        foreach (var d in FindObjectsByType<WorldDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None)) d.ResetDoor();
        foreach (var l in FindObjectsByType<WorldLever>(FindObjectsInactive.Include, FindObjectsSortMode.None)) l.ResetLever();
        foreach (var h in FindObjectsByType<VentHatch>(FindObjectsInactive.Include, FindObjectsSortMode.None)) h.ResetHatch();

        if (Player != null)
        {
            bool was = Player.enabled;
            Player.enabled = false;
            Player.transform.SetPositionAndRotation(spawnPos, spawnRot);
            Player.enabled = was;
            var walker = Player.GetComponent<WorldWalker>();
            if (walker != null) walker.ResetLook();
        }
    }

    // EventSystem의 UI 입력 모듈에 동작이 비어 있으면 기본 동작을 넣는다(에디터 코드로 만든 씬 대비).
    static void FixUiInputModule()
    {
        var module = FindAnyObjectByType<InputSystemUIInputModule>();
        if (module != null && module.actionsAsset == null) module.AssignDefaultActions();
    }

#if UNITY_EDITOR
    // 씬 뷰에 과제 지점 구역, 이름, 고정 시점, 모니터 시점, 선택 뒤 시점을 그린다.
    void OnDrawGizmos()
    {
        foreach (var s in FindObjectsByType<TaskStation>(FindObjectsSortMode.None))
        {
            var col = s.GetComponent<BoxCollider>();
            Gizmos.color = new Color(0.8f, 0.82f, 0.85f, 0.35f);
            if (col != null)
            {
                Gizmos.matrix = s.transform.localToWorldMatrix;
                Gizmos.DrawWireCube(col.center, col.size);
                Gizmos.matrix = Matrix4x4.identity;
            }
            if (s.CameraPoint != null)
            {
                Gizmos.color = new Color(0.95f, 0.75f, 0.4f, 0.8f);
                Gizmos.DrawLine(s.transform.position, s.CameraPoint.position);
                Gizmos.DrawRay(s.CameraPoint.position, s.CameraPoint.forward * 0.8f);
            }
            if (s.Screen != null && s.Screen.ViewPoint != null)
            {
                Gizmos.color = new Color(0.55f, 0.8f, 1f, 0.8f);
                Gizmos.DrawLine(s.Screen.ViewPoint.position, s.Screen.transform.position);
            }
            if (s.AfterPoint != null)
            {
                Gizmos.color = new Color(1f, 0.5f, 0.4f, 0.8f);
                Gizmos.DrawRay(s.AfterPoint.position, s.AfterPoint.forward * 0.8f);
            }
            Handles.Label(s.transform.position + Vector3.up * 2.2f, s.name);
        }
    }
#endif
}
