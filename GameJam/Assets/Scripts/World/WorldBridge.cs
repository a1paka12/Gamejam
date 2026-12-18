using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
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
//  2. GameFlow에 WaitBeforeTask 고리가 있으면 채워서, 그 과제 지점에 닿을 때까지 다음 과제를 기다리게 한다.
//     고리가 없으면 과제는 지금처럼 순서대로 자동 진행되고, 여기서는 시점 고정과 클릭 전달만 한다.
//  3. 과제가 시작되면 FixedCameraRig로 그 지점의 CameraPoint에 시점을 고정하고(이동 잠금, 커서 풀림)
//     ClickRaycaster를 켠다. 걷는 동안에는 풀어 준다.
//  4. 고정 시점에서 Clickable을 누르면 GameFlow.SubmitAction(과제 번호, ActionId)를 부른다.
//  5. 받아들여진 행동과 끝난 과제를 WorldDoor에 알려 문을 연다.
//  6. 심사 화면 UI가 3D를 다 가리지 않게 배경 판을 옅게 하고, 3D 과제에서는 화면 버튼을 숨긴다.
//     (GameFlow의 UI 오브젝트를 이름으로 찾아 바꾸는 임시 방법. GameFlow에 스위치가 생기면 끈다.)
//  7. 11번 버튼: 첫 누름 뒤 커서가 3D 버튼 밖에 나갔다 다시 들어오면 "hand"를 보낸다.
//  8. 한 판이 다시 시작되면 플레이어를 처음 자리로 옮기고 문·지점·레버·해치를 되돌린다.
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
    // GameFlow에 WaitBeforeTask 고리가 있으면 써서 지점에 닿을 때까지 기다린다.
    public bool WaitForStations = true;
    public float CameraSeconds = 0.6f;
    public bool ResetWorldOnNewRun = true;

    [Header("화면 UI")]
    // 아래 세 가지는 GameFlow의 UI를 이름("UI Canvas/Background", "UI Canvas/Stage")으로 찾아 바꾼다.
    public bool ControlOverlay = true;
    // 3D에서 하는 과제(문, 레버, 버튼, 파일). 화면 버튼을 숨기고 배경을 거의 비운다.
    public int[] WorldTasks = { 4, 6, 8, 11, 14 };
    [Range(0f, 1f)] public float WorldTaskBackgroundAlpha = 0.15f;
    // 글·화면 과제 동안 배경 판 불투명도. 1이면 3D가 안 보인다.
    [Range(0f, 1f)] public float UiTaskBackgroundAlpha = 0.85f;
    public bool HideButtonsInWorldTasks = true;
    // 걷는 동안 지난 과제 화면을 숨긴다.
    public bool HideUiWhileWalking = true;
    // FixedCameraRig는 이동 스크립트를 끈 뒤에 커서 상태를 저장해서, 풀려난 뒤 커서가 풀린 채로 남는다.
    // 걷기로 돌아갈 때 커서를 다시 잠근다.
    public bool LockCursorAfterExit = true;

    [Header("11번 손 움직임")]
    public int HandTask = 11;
    public string HandWatchAction = "press";
    public string HandAction = "hand";

    // ---------- 상태 ----------
    enum Mode { Ui, Walking, Task }
    Mode mode = Mode.Ui;
    int modeTask;

    readonly HashSet<int> reached = new HashSet<int>();
    readonly Dictionary<int, TaskStation> stations = new Dictionary<int, TaskStation>();
    bool hookInstalled;
    int runsStarted;

    Transform holdPoint;
    Vector3 spawnPos;
    Quaternion spawnRot;

    Image background;
    Color backgroundColor;
    GameObject stage;

    bool handPressed, handOutside, handWasOver;
    float nextButtonSweep;

    static readonly Func<int, IEnumerator> NoWait = null;

    // 지금 고리가 걸려 있는가(인스펙터 확인용).
    public bool HookInstalled => hookInstalled;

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
        if (Rig != null) Rig.ExitFinished += OnRigExited;

        hookInstalled = WaitForStations && SetWaitHook(Flow, WaitBeforeTask);
        if (!hookInstalled && WaitForStations)
            Debug.Log("[WorldBridge] GameFlow에 WaitBeforeTask 고리가 없어 과제가 순서대로 자동 진행됩니다. 시점 고정과 클릭 전달만 합니다.");

        FindOverlay();
        // 시작 뉴스·안내문은 화면 UI다. 커서를 풀고 걷기를 잠가 둔다.
        EnterUiMode();
    }

    void OnDestroy()
    {
        if (Flow == null) return;
        Flow.TaskStarted -= OnTaskStarted;
        Flow.TaskEnded -= OnTaskEnded;
        Flow.ActionReceived -= OnActionReceived;
        if (Rig != null) Rig.ExitFinished -= OnRigExited;
        if (hookInstalled) SetWaitHook(Flow, NoWait);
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

    // GameFlow의 공개 필드(또는 속성) WaitBeforeTask(Func<int, IEnumerator>)를 채운다. 없으면 false.
    static bool SetWaitHook(GameFlow gf, Func<int, IEnumerator> wait)
    {
        const BindingFlags bf = BindingFlags.Public | BindingFlags.Instance;
        var t = typeof(GameFlow);
        var f = t.GetField("WaitBeforeTask", bf);
        if (f != null && f.FieldType == typeof(Func<int, IEnumerator>))
        {
            f.SetValue(gf, wait);
            return true;
        }
        var p = t.GetProperty("WaitBeforeTask", bf);
        if (p != null && p.CanWrite && p.PropertyType == typeof(Func<int, IEnumerator>))
        {
            p.SetValue(gf, wait);
            return true;
        }
        return false;
    }

    // ---------- 고리: 과제 n 앞에서 기다리기 ----------
    IEnumerator WaitBeforeTask(int n)
    {
        if (n == 1 && runsStarted > 0 && ResetWorldOnNewRun) ResetWorld();
        if (!stations.ContainsKey(n) || reached.Contains(n)) yield break;

        EnterWalking();
        while (!reached.Contains(n)) yield return null;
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

    void OnRigExited()
    {
        if (!LockCursorAfterExit || mode != Mode.Walking || !Application.isFocused) return;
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
    void EnterUiMode()
    {
        mode = Mode.Ui;
        modeTask = 0;
        HoldHere();
        SetRaycaster(false);
        SetOverlay(1f, true);
    }

    void EnterWalking()
    {
        mode = Mode.Walking;
        modeTask = 0;
        SetRaycaster(false);
        if (Rig != null) Rig.Exit(CameraSeconds);
        SetOverlay(0f, !HideUiWhileWalking);
    }

    void EnterTask(int n)
    {
        mode = Mode.Task;
        modeTask = n;
        handPressed = handOutside = handWasOver = false;

        if (stations.TryGetValue(n, out var st) && st != null && st.CameraPoint != null && Rig != null)
            Rig.Enter(st.CameraPoint, CameraSeconds);
        else
            HoldHere();

        SetRaycaster(true);
        bool world = IsWorldTask(n);
        SetOverlay(world ? WorldTaskBackgroundAlpha : UiTaskBackgroundAlpha, true);
        // GameFlow에 배경 스위치가 생기면 그쪽도 맞춰 준다(없으면 아무것도 안 함).
        SetFlowFloat("TaskBackgroundAlpha", world ? WorldTaskBackgroundAlpha : UiTaskBackgroundAlpha);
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

    void SetRaycaster(bool on)
    {
        if (Raycaster != null) Raycaster.Active = on;
    }

    bool IsWorldTask(int n)
    {
        if (WorldTasks == null) return false;
        foreach (int w in WorldTasks) if (w == n) return true;
        return false;
    }

    // ---------- 화면 UI 다루기(임시) ----------
    void FindOverlay()
    {
        if (Flow == null) return;
        var canvas = Flow.transform.Find("UI Canvas");
        if (canvas == null) return;
        var bg = canvas.Find("Background");
        background = bg != null ? bg.GetComponent<Image>() : null;
        // GameFlow가 과제 화면마다 배경 불투명도를 TaskBackgroundAlpha로 바꾸므로, 찾을 때의 알파를 기준으로 삼으면
        // 두 번 곱해진다. 기준 색은 늘 불투명으로 둔다.
        if (background != null) { backgroundColor = background.color; backgroundColor.a = 1f; }
        var st = canvas.Find("Stage");
        stage = st != null ? st.gameObject : null;
    }

    void SetOverlay(float alpha, bool showStage)
    {
        if (!ControlOverlay) return;
        if (background == null || stage == null) FindOverlay();
        if (background != null)
        {
            var c = backgroundColor;
            c.a = backgroundColor.a * Mathf.Clamp01(alpha);
            background.color = c;
        }
        if (stage != null && stage.activeSelf != showStage) stage.SetActive(showStage);
    }

    void SetFlowFloat(string name, float value)
    {
        if (Flow == null) return;
        var f = typeof(GameFlow).GetField(name, BindingFlags.Public | BindingFlags.Instance);
        if (f != null && f.FieldType == typeof(float)) f.SetValue(Flow, value);
    }

    // GameFlow에 공개 속성 AcceptingActions가 있으면 행동을 받는 동안만 클릭을 켠다.
    // 없으면 과제 내내 켜 둔다(대사 중 클릭은 GameFlow가 무시하지만 해치처럼 스스로 움직이는 물건은 움직인다).
    static PropertyInfo acceptingProp;
    static bool acceptingLooked;

    bool ClicksAllowed()
    {
        if (!acceptingLooked)
        {
            acceptingLooked = true;
            var p = typeof(GameFlow).GetProperty("AcceptingActions", BindingFlags.Public | BindingFlags.Instance);
            if (p != null && p.PropertyType == typeof(bool) && p.CanRead) acceptingProp = p;
        }
        if (acceptingProp == null || Flow == null) return true;
        return (bool)acceptingProp.GetValue(Flow);
    }

    void LateUpdate()
    {
        if (mode != Mode.Task) return;
        SetRaycaster(ClicksAllowed());

        // GameFlow는 화면을 만든 뒤 조금 있다가 버튼을 붙이므로 계속 살핀다.
        if (ControlOverlay && HideButtonsInWorldTasks && IsWorldTask(modeTask) && stage != null && Time.unscaledTime >= nextButtonSweep)
        {
            nextButtonSweep = Time.unscaledTime + 0.05f;
            foreach (var b in stage.GetComponentsInChildren<Button>(false)) b.gameObject.SetActive(false);
        }

        if (modeTask == HandTask) TrackHand();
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
    // 씬 뷰에 과제 지점 구역, 이름, 고정 시점을 그린다(팀원이 진짜 맵에 옮길 때 보라고).
    void OnDrawGizmos()
    {
        foreach (var s in FindObjectsByType<TaskStation>(FindObjectsSortMode.None))
        {
            var col = s.GetComponent<BoxCollider>();
            Gizmos.color = new Color(0.4f, 0.85f, 0.8f, 0.35f);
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
            Handles.Label(s.transform.position + Vector3.up * 2.2f, s.name);
        }
    }
#endif
}
