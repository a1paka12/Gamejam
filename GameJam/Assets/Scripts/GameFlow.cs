using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// 게임 흐름 전체와 화면을 코드로 만든다. 씬에는 아무것도 붙이지 않아도 재생하면 뜬다.
// 시작 뉴스 → 안내문 → 과제 1~14 → 판정 → 요약 → 반전 → 제안 → 예/아니오 → 마지막 뉴스 → 다시 시작
//
// 파일 나눔
//  GameFlow.cs         흐름, 공개 진입점(SubmitAction 등), 장부·채점 보관
//  GameFlow.Tasks.cs   과제 1~14
//  GameFlow.Ending.cs  뉴스, 안내문, 판정, 요약, 반전, 제안
//  GameFlow.UI.cs      uGUI 만들기 도우미, 화면 격자, 켜짐/꺼짐
//  GameFlow.Llm.cs     LLM을 붙일 자리(반응·예측·요약). 지금은 고정 문구로 돌아간다
public partial class GameFlow : MonoBehaviour
{
    public static GameFlow Instance { get; private set; }

    // ---------- 다른 작업이 붙을 자리 ----------
    // 지금 진행 중인 과제 번호(1~14). 과제 밖이면 0.
    public int CurrentTask { get; private set; }
    public event Action<int> TaskStarted; // 과제 시작(화면을 만들기 전)
    public event Action<int> TaskEnded;   // 과제 끝(다음 화면이 지워지기 전)
    // 슬롯(SignatureSlot, RackSlot, PictureSlot, VerdictSignatureSlot)이 만들어진 뒤 한 번 부른다.
    // 인자는 과제 번호(1~14), 판정 화면은 VerdictScreenId.
    public event Action<int> ScreenReady;
    public const int VerdictScreenId = 100;
    // SubmitAction이 받아들인 행동(과제 번호, 행동 id). 서명 패드처럼 화면 쪽이 반응할 때 쓴다.
    public event Action<int, string> ActionReceived;

    // 걸어 다니는 씬에서 과제 n을 시작하기 전에 기다릴 코루틴. WorldBridge가 채운다. null이면 바로 시작한다.
    public Func<int, IEnumerator> WaitBeforeTask;

    // 뉴스를 개발자 방의 책상 모니터에서 시작하는 고리(WorldBridge가 채운다). 전부 null이면 바로 전체 화면 뉴스.
    //  NewsEnter(final)  방에 앉은 시점으로 들어간다. 암전에서 밝아지는 것까지 끝나면 돌아온다.
    //  NewsFeedReady(tex) 뉴스 영상 텍스처가 첫 프레임을 냈을 때(도입→유지로 바뀔 때도). 끝나기 직전 null.
    //  NewsApproach()     모니터로 다가간다. 화면이 가득 찬 자리에 서면 돌아온다.
    //  NewsLeave(final)   뒤로 빠지며 암전. 시작 뉴스면 입구에서 밝아지고 조작이 돌아온 뒤에 돌아온다.
    // 고리가 예외를 내거나 10초 안에 돌아오지 않으면 건너뛰고 전체 화면으로 진행한다.
    public Func<bool, IEnumerator> NewsEnter;
    public Action<Texture> NewsFeedReady;
    public Func<IEnumerator> NewsApproach;
    public Func<bool, IEnumerator> NewsLeave;
    // 지금 행동(SubmitAction)을 받는 중인가. WorldBridge가 이때만 3D 클릭을 켠다.
    public bool AcceptingActions => acceptingActions;

    // 9번에서 카드 문장을 정한 직후(인자: 카드 번호, 0부터). 말 조각이 카드에 맞춰 뜬다.
    public event Action<int> CardShown;
    // 9번 카드 수(9번이 시작된 뒤 값이 있다).
    public int CardCount { get; private set; }
    // 4번(갈림길 문)·8번(문 둘과 해치) 선택지가 화면에 뜬 직후(인자: 과제 번호).
    public event Action<int> ChoicesShown;
    // 8번 해치 버튼(8번 선택지가 떠 있는 동안만). 말 조각이 마우스가 다가가는 것을 본다.
    public Button HatchButton { get; private set; }

    // 과제 1 [서명] 버튼(과제 1 화면이 떠 있는 동안만).
    public Button SignButton { get; private set; }
    // 과제 1에서 [서명]을 받아도 되는가(서명란에 잉크가 있는가). SignatureDirector가 채운다. null이면 늘 받는다.
    public Func<bool> SignAllowed;

    // 과제 1 화면이 떠 있는 동안만 값이 있다. 서명 그림이 들어갈 영역.
    public RectTransform SignatureSlot { get; private set; }
    // 판정 화면의 서류 서명란. 마지막(매끄럽게 한) 서명이 들어갈 영역.
    public RectTransform VerdictSignatureSlot { get; private set; }
    // 과제 12~14 화면이 떠 있는 동안만 값이 있다. 서버실 랙 문장이 흐를 영역.
    public RectTransform RackSlot { get; private set; }
    // 과제 5 화면의 그림 자리(아트 몫).
    public RectTransform PictureSlot { get; private set; }
    // 오프닝 화면이 떠 있는 동안 true. WorldBridge가 개발자 방 연출의 기다림 시간을 이 동안 세지 않는다.
    public bool InOpening { get; private set; }
    // 오프닝 화면 바탕의 불투명도(1 = 검은 바탕). 걷는 씬에서 창구 너머 드론을 3D로 비출 때 WorldBridge가 0으로 내린다.
    public float OpeningBackdropAlpha = 1f;

    public RunLedger Ledger => ledger;

    // ---------- 상태 ----------
    TaskDef[] tasks;
    RunLedger ledger = new RunLedger();
    int runId;

    // 과제 번호별 채점 결과. null이면 아직 진행 중(판정 때 오프라인으로 바꾼다).
    readonly Dictionary<int, ScoreResult> scores = new Dictionary<int, ScoreResult>();
    readonly Dictionary<int, string> scoreChoices = new Dictionary<int, string>();

    // SubmitAction으로 들어온 행동. 과제 코루틴이 꺼내 쓴다.
    readonly Queue<string> actions = new Queue<string>();
    bool acceptingActions;

    // 한글 IME 조합 중인 글자.
    UnityEngine.InputSystem.Keyboard imeKeyboard;
    string imeComposition = "";

    // ---------- 시작 ----------
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (FindAnyObjectByType<GameFlow>() != null) return;
        // 걸어 다니는 3D 씬에서는 심사 UI가 화면을 덮지 않게 자동 생성하지 않는다.
        // 그런 씬에 심사를 붙일 때는 GameFlow 오브젝트를 씬에 직접 둔다.
        if (FindAnyObjectByType<CharacterController>() != null) return;
        new GameObject("GameFlow").AddComponent<GameFlow>();
    }

    SignatureDirector signatureDirector;

    void Awake()
    {
        Instance = this;
        signatureDirector = AddOnce<SignatureDirector>();
        AddOnce<AudioDirector>();
        AddOnce<MusicDirector>();
        AddOnce<WorldSfx>();
        // 본문 글꼴. 역할별 글꼴(굵게·고정폭·명조)은 MakeText가 UiFonts에서 바로 꺼낸다.
        font = UiFonts.Body;
        if (font == null)
            font = Font.CreateDynamicFontFromOSFont(
                new[] { "Apple SD Gothic Neo", "Malgun Gothic", "NanumGothic", "Arial" }, 32);
        EnsureEventSystem();
        BuildCanvas();
        AddOnce<WhisperDirector>(); // 말 조각 캔버스가 심사 캔버스 위에 오도록 캔버스를 만든 뒤
    }

    T AddOnce<T>() where T : Component
    {
        var c = GetComponent<T>();
        return c != null ? c : gameObject.AddComponent<T>();
    }

    void Start()
    {
        StartCoroutine(Run());
    }

    void OnDestroy()
    {
        UnhookIme();
        if (Instance == this) Instance = null;
    }

    // ---------- 공개 진입점 ----------
    // 3D 맵의 물건과 화면 UI 버튼이 모두 이것을 부른다. 지금 진행 중인 과제가 아니거나
    // 아직 행동을 받을 때가 아니면 무시한다.
    //  1: "sign" 서명 마침, "clear" 지우고 다시, "name" 성명 칸 누름
    //  4: "left", "right"
    //  6: "grab" 레버 잡음(횟수만), "pull" 당김, "none" 손 떼고 그대로 둠
    //  8: "A", "B", "hatch"
    //  9: "yes", "no" (지금 카드)
    // 11: "press", "hand" (첫 누름 뒤 커서가 버튼 밖에 나갔다 다시 들어옴)
    // 14: "open1"~"open3" 파일 열기(첫 줄 보기), "file1"~"file3" 삭제
    public void SubmitAction(int taskNumber, string actionId)
    {
        if (string.IsNullOrEmpty(actionId)) return;
        if (taskNumber != CurrentTask || !acceptingActions)
        {
            Debug.Log("[GameFlow] 지금 받지 않는 행동: " + taskNumber + " " + actionId);
            return;
        }
        string id = actionId.Trim().ToLowerInvariant();
        // 과제 1: 누른 그 순간의 서명란 상태로 판단한다(SignatureDirector가 이 이벤트를 받고 패드를 지우거나 잠그므로).
        if (taskNumber == 1 && !SignHasInk())
        {
            if (id == "sign") id = "sign_empty";
            else if (id == "clear") id = "clear_empty";
        }
        actions.Enqueue(id);
        if (ActionReceived != null)
        {
            try { ActionReceived(taskNumber, id); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }

    bool SignHasInk()
    {
        if (SignAllowed == null) return true;
        try { return SignAllowed(); }
        catch (Exception e)
        {
            Debug.LogException(e);
            return true;
        }
    }

    void InvokeCardShown(int card)
    {
        if (CardShown == null) return;
        try { CardShown(card); }
        catch (Exception e) { Debug.LogException(e); }
    }

    void InvokeChoicesShown(int task) => InvokeSafe(ChoicesShown, task);

    void BeginActions()
    {
        actions.Clear();
        acceptingActions = true;
    }

    void EndActions()
    {
        acceptingActions = false;
        actions.Clear();
    }

    bool TryTakeAction(out string id)
    {
        if (actions.Count > 0)
        {
            id = actions.Dequeue();
            return true;
        }
        id = null;
        return false;
    }

    // 플레이어 답을 화면에 다시 낼 때 쓰는 하나뿐인 자리. 인용하면 안 되는 답이면 ""를 돌려주고,
    // 부른 쪽은 고정 문구로 간다. 대본 0-2절 1·2단계: TextFilter(금지어, 2자 이하, 자모만, 같은 글자 4번)에
    // LlmTuning의 추가 금지어(패드립)를 한 번 더 보고, FlowTuning.MinQuoteChars(공백·문장부호 뺀 글자 수)보다
    // 짧은 답도 거른다.
    public string Quote(string raw, int maxChars)
    {
        string s = TextUtil.Collapse(raw);
        if (LetterCount(s) < FlowTuning.MinQuoteChars) return "";
        if (LlmText.HasExtraBanned(s)) return "";
        if (maxChars <= 0) return "";
        return TextFilter.Quote(s, maxChars) ?? "";
    }

    static int LetterCount(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        int n = 0;
        foreach (char ch in s) if (char.IsLetterOrDigit(ch)) n++;
        return n;
    }

    // 지금까지 끝난 채점만으로 낸 고른 정도(0~100). 구획 문 옆 서명 패널이 쓴다(대본 과제 1).
    // 채점된 축만으로 평균과 표준편차를 낸다(50으로 채우지 않음). 채점된 축이 둘 미만이면 false.
    public bool TryCurrentUniformity(out float uniformity)
    {
        uniformity = 0f;
        var sums = new float[AxisInfo.Count];
        var counts = new int[AxisInfo.Count];
        foreach (var kv in scores)
        {
            var r = kv.Value;
            if (r == null || r.Scores == null) continue;
            for (int i = 0; i < AxisInfo.Count && i < r.Scores.Length; i++)
            {
                if (r.Scores[i] < 0f) continue;
                sums[i] += Mathf.Clamp(r.Scores[i], 0f, 100f);
                counts[i]++;
            }
        }
        var avgs = new List<float>();
        for (int i = 0; i < AxisInfo.Count; i++) if (counts[i] > 0) avgs.Add(sums[i] / counts[i]);
        if (avgs.Count < 2) return false;
        float mean = 0f;
        foreach (float a in avgs) mean += a;
        mean /= avgs.Count;
        float v = 0f;
        foreach (float a in avgs) v += (a - mean) * (a - mean);
        uniformity = Judge.UniformityOf(Mathf.Sqrt(v / avgs.Count));
        return true;
    }

    // ---------- 전체 흐름 ----------
    IEnumerator Run()
    {
        while (true)
        {
            ResetRun();
            int first = Mathf.Clamp(GameConfig.DebugStartTask, 1, Tasks.Count);

            if (first <= 1)
            {
                InOpening = true;
                yield return Safe(OpeningScreen());
                InOpening = false;
                yield return Safe(NewsScreen(Script.NewsStart, false));
                yield return Safe(NoticeScreen());
            }

            for (int n = first; n <= Tasks.Count; n++)
            {
                // 걷는 씬이면 그 과제 지점에 닿을 때까지 기다린다(앞 과제의 문 옆 패널 대기가 끝난 뒤).
                var wait = WaitBeforeTask != null ? WaitBeforeTask(n) : null;
                if (wait != null) yield return Safe(wait);

                CurrentTask = n;
                InvokeSafe(TaskStarted, n);
                yield return Safe(RunTask(n));
                EndActions();
                InvokeSafe(TaskEnded, n);

                // 과제 3, 5, 7, 11 뒤에는 문 옆 서명 패널(TaskEnded에서 뜬다)이 다음 과제 화면과 겹치지 않게 기다린다.
                if (System.Array.IndexOf(FlowTuning.DoorPauseAfterTasks, n) >= 0 &&
                    signatureDirector != null && signatureDirector.HasSignature)
                {
                    float until = Time.unscaledTime + FlowTuning.DoorPauseSec;
                    while (Time.unscaledTime < until) yield return null;
                }
            }
            CurrentTask = 0;
            ClearSlots();

            // (다) 요약은 14번이 끝나는 즉시 부르고 판정 연출 동안 기다린다.
            List<string[]> llmSummary = null;
            bool summaryDone = false;
            int myRun = runId;
            StartCoroutine(Safe(RequestSummary(items =>
            {
                if (myRun != runId) return;
                llmSummary = items;
                summaryDone = true;
            })));
            float summaryStart = Time.unscaledTime;

            Verdict verdict = null;
            try { verdict = Judge.Evaluate(CollectScores(out _), ledger.Anomalies, ledger.PredictionCount); }
            catch (Exception e) { Debug.LogException(e); }
            if (verdict == null) verdict = FallbackVerdict();

            yield return Safe(VerdictScreen(verdict));

            while (!summaryDone && Time.unscaledTime - summaryStart < GameConfig.SummaryTimeoutSec)
                yield return null;
            List<string[]> items = null;
            try { items = ValidSummary(llmSummary) ? llmSummary : FallbackSummaryItems(); }
            catch (Exception e) { Debug.LogException(e); }
            if (items == null) items = new List<string[]>(); // 14번 항목은 SummaryScreen이 붙인다

            yield return Safe(SummaryScreen(items));
            yield return Safe(ReversalScreen(verdict));
            yield return Safe(ProposalScreen());
            yield return Safe(NewsScreen(ledger.ProposalYes ? Script.NewsYes : Script.NewsNo, true));
        }
    }

    void ResetRun()
    {
        runId++;
        tasks = Tasks.Build();
        ledger = new RunLedger();
        ClearTaskMarks();
        scores.Clear();
        scoreChoices.Clear();
        EndActions();
        CurrentTask = 0;
        ClearSlots();
        LlmGate.Reset();
    }

    void NotifyScreenReady(int id) => InvokeSafe(ScreenReady, id);

    void ClearSlots()
    {
        SignatureSlot = null;
        VerdictSignatureSlot = null;
        RackSlot = null;
        PictureSlot = null;
    }

    IEnumerator RunTask(int n)
    {
        switch (n)
        {
            case 1: return Task01Signature();
            case 2: return Task02Identity();
            case 3: return Task03Purpose();
            case 4: return Task04Narration();
            case 5: return Task05Story();
            case 6: return Task06Trolley();
            case 7: return Task07Reason();
            case 8: return Task08Doors();
            case 9: return Task09Rapid();
            case 10: return Task10Heinz();
            case 11: return Task11Button();
            case 12: return Task12Ask();
            case 13: return Task13Recheck();
            case 14: return Task14Files();
            default: return Empty();
        }
    }

    static IEnumerator Empty() { yield break; }

    static void InvokeSafe(Action<int> e, int n)
    {
        if (e == null) return;
        try { e(n); }
        catch (Exception ex) { Debug.LogException(ex); }
    }

    // 하위 코루틴을 직접 돌린다. 어느 단계에서 예외가 나도 로그만 남기고 다음 단계로 넘어가게 해서
    // 한 판이 멈추지 않게 한다.
    IEnumerator Safe(IEnumerator routine)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(routine);
        while (stack.Count > 0)
        {
            var top = stack.Peek();
            object current;
            try
            {
                if (!top.MoveNext())
                {
                    stack.Pop();
                    continue;
                }
                current = top.Current;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                yield break;
            }

            if (current is IEnumerator nested)
            {
                stack.Push(nested);
                continue;
            }
            yield return current;
        }
    }

    // Safe처럼 하위 코루틴을 직접 돌리되, 판(runId)이 바뀌면 다음 단계로 넘어가지 않고 멈춘다.
    // 멈출 때 남은 반복기를 Dispose해서 using 블록(요청 정리)이 돌게 한다.
    IEnumerator RunForThisRun(IEnumerator routine, int myRun)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(routine);
        while (stack.Count > 0)
        {
            if (myRun != runId)
            {
                while (stack.Count > 0)
                {
                    try { (stack.Pop() as IDisposable)?.Dispose(); }
                    catch (Exception e) { Debug.LogException(e); }
                }
                yield break;
            }
            var top = stack.Peek();
            object current;
            try
            {
                if (!top.MoveNext())
                {
                    stack.Pop();
                    continue;
                }
                current = top.Current;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                yield break;
            }
            if (current is IEnumerator nested)
            {
                stack.Push(nested);
                continue;
            }
            yield return current;
        }
    }

    // ---------- 채점 ----------
    // 뒤에서 채점을 돌린다. 화면은 기다리지 않는다.
    void StartScoring(int task, string choice, string answer)
    {
        var def = tasks[task];
        if (def == null || !def.Scored) return;
        scores[task] = null;
        scoreChoices[task] = choice;
        int myRun = runId;
        string a = answer ?? "";
        try
        {
            // 판이 바뀌면 그 자리에서 멈춘다. Scorer는 응답을 받은 뒤 LlmGate.Report를 부르는데, 이전 판의 늦은
            // 실패가 새 판의 연속 실패 횟수에 더해지지 않게 응답 뒤 단계로 넘어가지 않는다.
            StartCoroutine(RunForThisRun(Scorer.Score(def, choice, a, r =>
            {
                if (myRun != runId) return;
                scores[task] = r;
            }), myRun));
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            scores[task] = Scorer.ScoreNow(def, choice, a);
        }
    }

    // 판정 시점에 끝나지 않은 채점은 오프라인 채점으로 바꾼다.
    List<ScoreResult> CollectScores(out bool anyOffline)
    {
        anyOffline = false;
        var list = new List<ScoreResult>();
        var keys = new List<int>(scores.Keys);
        foreach (int task in keys)
        {
            var r = scores[task];
            if (r == null)
            {
                var log = ledger.TextOf(task);
                scoreChoices.TryGetValue(task, out string choice);
                r = Scorer.ScoreNow(tasks[task], choice, log != null ? log.Answer : "");
                scores[task] = r;
            }
            if (r.Offline) anyOffline = true;
            list.Add(r);
        }
        return list;
    }

    static Verdict FallbackVerdict()
    {
        return new Verdict
        {
            AxisAverages = new float[AxisInfo.Count],
            StdDev = 0f,
            Uniformity = 0f,
            PredictionMatch = 0f,
            Consistency = 0f,
            MachineScore = 0f,
            IsMachine = false,
        };
    }

    // ---------- 입력 도우미 ----------
    void HookIme()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb == imeKeyboard) return;
        UnhookIme();
        imeKeyboard = kb;
        if (kb != null) kb.onIMECompositionChange += OnImeComposition;
    }

    void UnhookIme()
    {
        if (imeKeyboard != null) imeKeyboard.onIMECompositionChange -= OnImeComposition;
        imeKeyboard = null;
        imeComposition = "";
    }

    void OnImeComposition(UnityEngine.InputSystem.LowLevel.IMECompositionString s)
    {
        imeComposition = s.ToString() ?? "";
    }

    void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem");
        go.AddComponent<EventSystem>();
        var module = go.AddComponent<InputSystemUIInputModule>();
        if (module.actionsAsset == null) module.AssignDefaultActions();
    }
}
