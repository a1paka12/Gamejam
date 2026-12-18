using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// 말 조각(대본 11절)과 서버실 랙 문장(대본 12절)을 심사 흐름에 붙인다.
// GameFlow의 공개 이벤트(TaskStarted, TaskEnded, ScreenReady, ActionReceived, CardShown, ChoicesShown)와
// RackSlot, HatchButton, CardCount, Ledger만 쓴다. 화면 글자로 버튼이나 카드를 찾지 않는다.
// GameFlow 오브젝트에 AddComponent<WhisperDirector>() 하면 된다.
//
// 과제별
//  4  : 화면 4초 뒤 조각 1, 문 버튼이 뜨고 1초 뒤(조각 1이 사라지고 0.5초 이상 지나서) 조각 2
//  7·10·12 : 3막 일반 조각 3~6개
//  8  : 화면 2초 뒤 조각 1, 문이 뜬 뒤 3초 이상 손을 놓고 있으면 2초 간격으로 조각 2~4, 해치에 다가가면 조각 5
//  9  : 열 장 중 다섯 장, 카드가 뜨고 0.4초 뒤(그 전에 답하면 건너뜀)
//  11 : 첫 누름 뒤 RackLines.Task11Times에 맞춰, 두 번째 누름에서 멈춤
//  13 : 플레이어 말 앞 6~10자 3~6개(없으면 3막 일반)
//  12~14 랙: 12는 Base만 + ★ 줄 한 번(8~10초), 13·14는 플레이어 말 두 줄이 섞인다
// 1~3, 5, 6, 14와 판정 뒤에는 조각을 띄우지 않는다.
public class WhisperDirector : MonoBehaviour
{
    public static WhisperDirector Instance { get; private set; }

    // ---------- 값 (대본 11·12절, 정해지지 않은 것은 여기서 정함) ----------
    public float HoldSec = 1.5f;            // 떠 있는 시간
    public float EraseSec = 0.5f;           // 끝 글자부터 다 지워지는 시간
    public float Task4FirstSec = 4f;        // 걷기 시작(화면) 4초 뒤
    public float Task4ForkDelaySec = 1f;    // 갈림길(문 버튼이 뜬 때) 1초 뒤
    public float Task4MinGapSec = 0.5f;     // 4번 조각 1이 다 지워진 뒤 조각 2까지 최소 간격
    public float Task8FirstSec = 2f;        // 방에 들어서고 2초
    public float Task8IdleSec = 3f;         // 이만큼 멈춰 있으면
    public float Task8IdleStepSec = 2f;     // 이 간격으로
    public float Task8HatchNearPx = 60f;    // 해치 버튼에서 이만큼(1920 기준) 안으로 오면 다가간 것
    public float Task9DelaySec = 0.4f;      // 카드가 뜨고
    public int Task9Cards = 5;              // 열 장 중
    public int Act3Min = 3, Act3Max = 6;    // 3막 과제당 조각 수
    public float Act3FirstSec = 5f;         // 글 과제 첫 조각(화면이 뜨고)
    public float Act3GapMin = 6f, Act3GapMax = 10f;
    public int RackCount12 = 33;            // 12번 랙 목록 길이(★·감정 줄 제한 뒤 남는 Base 33줄 한 바퀴)
    public int RackCount13 = 35;            // 13·14번(Base 33 + 플레이어 2)
    public float StarDelaySec = 8f;         // 12번 들어서고 ★ 줄까지
    public float StarWaitSec = 3f;          // 8초 뒤 처음 들어오는 줄을 ★로 바꾼다. 줄 간격이 약 2.6초라 8~10.6초 사이에 뜬다

    // ---------- 상태 ----------
    GameFlow flow;
    Font font;
    WhisperOverlay overlay;
    RackTicker ticker;
    readonly List<RectTransform> avoid = new List<RectTransform>();
    System.Random rng = new System.Random();

    int planTask;         // 지금 조각·랙을 돌리는 과제. 0이면 없음
    bool task4Picked, task4Fork;
    bool task8Picked, task8Hatch;
    bool task4ChoicesUp, task8ChoicesUp;
    int task9Answers;
    HashSet<int> task9Chosen;
    int task11Presses;

    // ---------- 시작과 끝 ----------
    void Awake()
    {
        Instance = this;
        // 심사 흐름과 같은 방법으로 같은 글꼴을 얻는다.
        font = Font.CreateDynamicFontFromOSFont(
            new[] { "Apple SD Gothic Neo", "Malgun Gothic", "NanumGothic", "Arial" }, 32);
    }

    void Start() => Hook();

    void OnEnable()
    {
        if (flow == null) Hook();
    }

    void OnDisable()
    {
        ClearAll();
        Unhook();
    }

    void OnDestroy()
    {
        Unhook();
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (flow == null)
        {
            Hook();
            if (flow == null) return;
        }
        // 과제 밖(뉴스, 안내문, 판정 이후)에는 아무것도 남기지 않는다.
        if (flow.CurrentTask == 0 && (planTask != 0 || ticker != null || (overlay != null && overlay.LiveCount > 0)))
            ClearAll();
    }

    void Hook()
    {
        if (flow != null) return;
        var f = GetComponent<GameFlow>();
        if (f == null) f = GameFlow.Instance;
        if (f == null) return;

        flow = f;
        flow.TaskStarted += OnTaskStarted;
        flow.TaskEnded += OnTaskEnded;
        flow.ScreenReady += OnScreenReady;
        flow.ActionReceived += OnAction;
        flow.CardShown += OnCardShown;
        flow.ChoicesShown += OnChoicesShown;

        if (overlay == null)
            overlay = WhisperOverlay.Create(transform, font, flow.transform, 11); // 심사 캔버스(10) 위
    }

    void Unhook()
    {
        if (flow == null) return;
        flow.TaskStarted -= OnTaskStarted;
        flow.TaskEnded -= OnTaskEnded;
        flow.ScreenReady -= OnScreenReady;
        flow.ActionReceived -= OnAction;
        flow.CardShown -= OnCardShown;
        flow.ChoicesShown -= OnChoicesShown;
        flow = null;
    }

    // ---------- 이벤트 ----------
    void OnTaskStarted(int n)
    {
        ClearAll();
        if (n == 1)
        {
            // 새 판. 조각 순서와 자리를 판마다 바꾼다.
            int seed = System.Environment.TickCount;
            rng = new System.Random(seed);
            if (overlay != null) overlay.SetSeed(seed ^ 0x5bd1e995);
        }
    }

    void OnTaskEnded(int n) => ClearAll();

    void OnScreenReady(int id)
    {
        if (id == GameFlow.VerdictScreenId)
        {
            ClearAll(); // 판정부터 조각 0개, 랙도 꺼진다
            return;
        }
        if (flow == null || id != flow.CurrentTask || id == planTask) return;
        BeginTask(id);
    }

    void OnAction(int task, string id)
    {
        if (task != planTask || string.IsNullOrEmpty(id)) return;
        switch (task)
        {
            case 4:
                if (id == "left" || id == "right") task4Picked = true;
                break;
            case 8:
                if (id == "a" || id == "b" || id == "hatch") task8Picked = true;
                break;
            case 9:
                if (id == "yes" || id == "no") task9Answers++;
                break;
            case 11:
                if (id == "press")
                {
                    task11Presses++;
                    if (task11Presses == 1) StartCoroutine(Plan11());
                }
                break;
        }
    }

    // 4번·8번 선택지가 화면에 떴다.
    void OnChoicesShown(int task)
    {
        if (task != planTask) return;
        if (task == 4) task4ChoicesUp = true;
        else if (task == 8) task8ChoicesUp = true;
    }

    // 9번 카드가 떴다(card는 0부터). 고른 다섯 장에만 0.4초 뒤.
    void OnCardShown(int card)
    {
        if (planTask != 9 || flow == null) return;
        if (task9Chosen == null) task9Chosen = PickSome(Mathf.Max(1, flow.CardCount), Task9Cards);
        if (task9Chosen.Contains(card)) StartCoroutine(Card9(card, task9Answers));
    }

    // 3D 쪽 신호. "t4_fork": 갈림길 5m 앞(T04.P2가 나올 때), "t8_hatch": 해치 쪽으로 다가감.
    // 화면 UI만 있을 때는 부르지 않아도 버튼 위치로 대신 판단한다.
    public void Cue(string cueId)
    {
        switch (cueId)
        {
            case "t4_fork": if (planTask == 4) task4Fork = true; break;
            case "t8_hatch": if (planTask == 8) task8Hatch = true; break;
        }
    }

    // ---------- 과제별 ----------
    void BeginTask(int n)
    {
        ClearAll();
        planTask = n;

        if (n >= 12) StartRack(n);

        switch (n)
        {
            case 4: StartCoroutine(Plan4()); break;
            case 8: StartCoroutine(Plan8()); break;
            // 9는 카드가 뜰 때(OnCardShown)마다.
            // 11은 첫 누름(OnAction)에서 시작한다.
            case 7:
            case 10:
            case 12:
                StartCoroutine(PlanAct3(RackLines.FragmentsFor(n)));
                break;
            case 13:
            {
                var mine = WhisperLines.EdgePlayerFragments(flow != null ? flow.Ledger : null);
                StartCoroutine(PlanAct3(mine.Count > 0 ? mine.ToArray() : RackLines.FragmentsFor(13)));
                break;
            }
        }
    }

    // 4번: 걷기 시작 4초 뒤 / 갈림길에서 1초 뒤. 고르면 그만.
    IEnumerator Plan4()
    {
        float t0 = Time.unscaledTime;
        yield return Until(() => task4Picked || Time.unscaledTime - t0 >= Task4FirstSec);
        if (task4Picked) yield break;
        Show(RackLines.Task4[0]);
        float firstAt = Time.unscaledTime;

        yield return Until(() => task4Picked || task4Fork || task4ChoicesUp);
        if (task4Picked) yield break;
        float forkAt = Time.unscaledTime;
        yield return Until(() => task4Picked ||
            (Time.unscaledTime - forkAt >= Task4ForkDelaySec && Time.unscaledTime - firstAt >= Task4MinGapSec + HoldSec + EraseSec));
        if (task4Picked) yield break;
        Show(RackLines.Task4[1]);
    }

    // 8번: 2초 뒤 한 조각. 문이 뜬 뒤 멈춰 있으면 2초 간격 세 조각. 해치에 다가가면 한 조각.
    IEnumerator Plan8()
    {
        float t0 = Time.unscaledTime;
        bool firstShown = false, hatchShown = false;
        int next = 1;
        float idleSince = -1f, lastIdleShow = -999f;
        Button hatch = null;

        while (!task8Picked)
        {
            float now = Time.unscaledTime;
            if (!firstShown && now - t0 >= Task8FirstSec)
            {
                firstShown = true;
                Show(RackLines.Task8[0]);
            }

            if (hatch == null && flow != null) hatch = flow.HatchButton;
            bool choiceUp = task8ChoicesUp;
            if (choiceUp)
            {
                if (idleSince < 0f || InputActive()) idleSince = now;
                if (firstShown && next <= 3 && now - idleSince >= Task8IdleSec && now - lastIdleShow >= Task8IdleStepSec)
                {
                    Show(RackLines.Task8[next++]);
                    lastIdleShow = now;
                }
                if (!hatchShown && (task8Hatch || PointerNear(hatch, Task8HatchNearPx)))
                {
                    hatchShown = true;
                    Show(RackLines.Task8[4]);
                }
            }
            else if (!hatchShown && task8Hatch)
            {
                hatchShown = true;
                Show(RackLines.Task8[4]);
            }
            yield return null;
        }
    }

    IEnumerator Card9(int card, int answersBefore)
    {
        float t0 = Time.unscaledTime;
        yield return Until(() => Time.unscaledTime - t0 >= Task9DelaySec || task9Answers != answersBefore);
        if (task9Answers != answersBefore) yield break; // 플레이어가 먼저 눌렀다
        var list = RackLines.Task9;
        Show(list[card % list.Length]);
    }

    // 11번: 첫 누름 뒤 정해진 시각에. 두 번째 누름에서 멈춘다.
    IEnumerator Plan11()
    {
        float t0 = Time.unscaledTime;
        var times = RackLines.Task11Times;
        var lines = RackLines.Task11;
        int n = Mathf.Min(times.Length, lines.Length);
        for (int i = 0; i < n; i++)
        {
            float at = t0 + times[i];
            yield return Until(() => task11Presses >= 2 || Time.unscaledTime >= at);
            if (task11Presses >= 2) yield break;
            Show(lines[i]);
        }
    }

    // 3막 글 과제: 3~6개를 드문드문.
    IEnumerator PlanAct3(string[] pool)
    {
        if (pool == null || pool.Length == 0) yield break;
        var order = new List<string>(pool);
        Shuffle(order);
        int count = rng.Next(Act3Min, Act3Max + 1);

        yield return WaitReal(Act3FirstSec + (float)rng.NextDouble() * 2f);
        for (int i = 0; i < count; i++)
        {
            Show(order[i % order.Count]);
            yield return WaitReal(Act3GapMin + (float)rng.NextDouble() * (Act3GapMax - Act3GapMin));
        }
    }

    // ---------- 랙 ----------
    void StartRack(int n)
    {
        if (flow == null || flow.RackSlot == null) return;
        ticker = RackTicker.Create(flow.RackSlot, font);
        if (ticker == null) return;
        avoid.Add(flow.RackSlot);

        int seed = rng.Next();
        List<string> lines;
        if (n == 12)
        {
            // 12번은 섞지 않는다. 남의 문장과 ★ 줄 한 번.
            lines = RackLines.BuildScreen(null, RackCount12, seed);
        }
        else
        {
            var mine = WhisperLines.RackPlayerLines(flow.Ledger);
            lines = RackLines.BuildScreen(mine, RackCount13, seed);
        }
        ticker.SetLines(lines);

        if (n == 12)
            RackStarLine.Attach(ticker, RackLines.Base[RackLines.ProposalIndex], StarDelaySec, StarWaitSec);
    }

    // ---------- 치우기 ----------
    void ClearAll()
    {
        StopAllCoroutines();
        if (overlay != null) overlay.Clear();
        if (ticker != null)
        {
            ticker.Stop();
            Destroy(ticker.gameObject);
        }
        ticker = null;
        avoid.Clear();
        planTask = 0;
        task4Picked = task4Fork = false;
        task8Picked = task8Hatch = false;
        task4ChoicesUp = task8ChoicesUp = false;
        task9Answers = 0;
        task9Chosen = null;
        task11Presses = 0;
    }

    // ---------- 도우미 ----------
    void Show(string fragment)
    {
        if (overlay == null) return;
        overlay.Show(fragment, HoldSec, EraseSec, avoid);
    }

    static IEnumerator Until(System.Func<bool> done)
    {
        while (!done()) yield return null;
    }

    static IEnumerator WaitReal(float sec)
    {
        float end = Time.unscaledTime + sec;
        while (Time.unscaledTime < end) yield return null;
    }

    HashSet<int> PickSome(int total, int k)
    {
        var all = new List<int>();
        for (int i = 0; i < total; i++) all.Add(i);
        Shuffle(all);
        var set = new HashSet<int>();
        for (int i = 0; i < Mathf.Min(k, all.Count); i++) set.Add(all[i]);
        return set;
    }

    void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            T tmp = list[i]; list[i] = list[j]; list[j] = tmp;
        }
    }

    // 마우스가 움직이거나 누르고 있거나 키를 누르고 있으면 멈춰 있지 않은 것.
    static bool InputActive()
    {
        var m = Mouse.current;
        if (m != null)
        {
            if (m.delta.ReadValue().sqrMagnitude > 1f) return true;
            if (m.leftButton.isPressed || m.rightButton.isPressed) return true;
        }
        var k = Keyboard.current;
        if (k != null && k.anyKey.isPressed) return true;
        return false;
    }

    // 마우스가 버튼 둘레 padRef(1920 기준) 안에 있는가. Overlay 캔버스라 월드 좌표가 곧 화면 픽셀이다.
    static readonly Vector3[] corners = new Vector3[4];
    static bool PointerNear(Button b, float padRef)
    {
        if (b == null || Mouse.current == null) return false;
        var c = b.GetComponentInParent<Canvas>();
        if (c == null || c.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) return false;
        float pad = padRef * c.rootCanvas.scaleFactor;
        ((RectTransform)b.transform).GetWorldCorners(corners);
        Vector2 p = Mouse.current.position.ReadValue();
        return p.x >= corners[0].x - pad && p.x <= corners[2].x + pad &&
               p.y >= corners[0].y - pad && p.y <= corners[2].y + pad;
    }
}
