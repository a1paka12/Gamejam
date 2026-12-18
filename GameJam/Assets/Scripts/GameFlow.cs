using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// 게임 흐름 전체와 화면을 코드로 만든다. 씬에는 아무것도 붙이지 않아도 재생하면 뜬다.
// 타이틀 → 문항 여섯 개 → 판정 → (클리어면) 마지막 선택 → 엔딩 → 다시 하기
public class GameFlow : MonoBehaviour
{
    // ---------- 색 ----------
    static readonly Color BgColor = new Color32(0x10, 0x12, 0x16, 0xFF);
    static readonly Color FieldColor = new Color32(0x18, 0x1C, 0x22, 0xFF);
    static readonly Color FieldDisabled = new Color32(0x14, 0x16, 0x1A, 0xFF);
    static readonly Color TextColor = new Color32(0xD9, 0xDD, 0xE2, 0xFF);
    static readonly Color DimColor = new Color32(0x7C, 0x85, 0x90, 0xFF);
    static readonly Color AccentColor = new Color32(0x86, 0xB5, 0xAB, 0xFF);
    static readonly Color HumanColor = new Color32(0xC4, 0x92, 0x80, 0xFF);
    static readonly Color ButtonColor = new Color32(0x24, 0x29, 0x31, 0xFF);
    static readonly Color ButtonHover = new Color32(0x2F, 0x36, 0x40, 0xFF);
    static readonly Color ButtonPressed = new Color32(0x1C, 0x20, 0x26, 0xFF);
    static readonly Color ChoiceSelected = new Color32(0x35, 0x52, 0x4D, 0xFF);
    static readonly Color ChoiceSelectedHover = new Color32(0x3E, 0x5E, 0x58, 0xFF);

    // ---------- 문구 ----------
    const string GameTitle = "인간 실격";
    const string IntroText =
        "그 애가 사라진 지 석 달이 지났다. 마지막으로 들은 소식은, 그 애가 '그 안'에 있다는 것뿐이었다.\n" +
        "그 안에는 기계만 들어갈 수 있다. 나는 기계를 싫어한다.\n" +
        "그래도 오늘은 기계인 척 심사를 받기로 했다.";
    const string IntroHint = "여섯 문항에 답하십시오. 대답이 고를수록 기계로 판정됩니다.";

    const string ClearVerdict = "인간 실격 — 통과";
    const string ClearVerdictSub = "입국을 허가합니다.";
    const string FailVerdict = "인간 합격 — 입장 거부";
    const string FailVerdictSub = "당신은 인간입니다. 들어갈 수 없습니다.";

    const string FinalPrompt =
        "문이 열렸다. 안쪽은 조용했다.\n" +
        "그 애를 찾으려면 여기서도 계속 이렇게 대답해야 한다.";
    const string StayMachineLabel = "기계로 남는다";
    const string GoHumanLabel = "인간으로 돌아간다";

    const string StayMachineEnding =
        "나는 안으로 들어갔다. 묻는 말에는 고르게 대답했다.\n" +
        "복도 끝에서 그 애를 만났다. 그 애도 고르게 대답했다.\n" +
        "우리 중 누가 먼저 그렇게 된 건지는 아무도 묻지 않았다.";
    const string GoHumanEnding =
        "나는 문 앞에서 돌아섰다. 심사 기록은 지워지지 않았다.\n" +
        "'인간 실격' 한 줄은 그대로 남아 있다.\n" +
        "그 애가 안에서 무엇으로 판정받았는지는 끝내 알지 못했다.";
    const string GameOverTitle = "입장 거부";
    const string GameOverEnding =
        "심사관은 내가 인간이라고 했다. 맞는 말이었는데 문은 열리지 않았다.\n" +
        "돌아오는 길에 그 대답들을 다시 떠올려 봤다.\n" +
        "어느 대답이 나를 사람으로 만들었는지 나도 알 수 없었다.";

    // ---------- 상태 ----------
    Font font;
    RectTransform stage;      // 1920x1080 고정 영역. 모든 배치는 이 안의 왼쪽 위 기준.
    RectTransform screen;     // 지금 화면. 화면이 바뀌면 통째로 지운다.
    RectTransform sidePanel;  // 문항 화면 오른쪽 육각형. 문항 사이에는 유지한다.
    HexagonGraphic miniHex;
    Text[] miniLabels;
    Coroutine typing;

    List<Question> questions;
    readonly List<ScoreResult> results = new List<ScoreResult>();
    string[] answers;
    Texture2D inkblot;
    int finalPick; // 0 = 기계로 남는다, 1 = 인간으로 돌아간다

    // ---------- 시작 ----------
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (FindAnyObjectByType<GameFlow>() != null) return;
        new GameObject("GameFlow").AddComponent<GameFlow>();
    }

    void Awake()
    {
        font = Font.CreateDynamicFontFromOSFont(
            new[] { "Apple SD Gothic Neo", "Malgun Gothic", "NanumGothic", "Arial" }, 32);
        EnsureEventSystem();
        BuildCanvas();
    }

    void Start()
    {
        StartCoroutine(Run());
    }

    void OnDestroy()
    {
        if (inkblot != null) Destroy(inkblot);
    }

    void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem");
        go.AddComponent<EventSystem>();
        var module = go.AddComponent<InputSystemUIInputModule>();
        if (module.actionsAsset == null) module.AssignDefaultActions();
    }

    void BuildCanvas()
    {
        var canvasGo = new GameObject("UI Canvas", typeof(RectTransform));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        // Expand: 화면 비율이 달라도 1920x1080 영역이 항상 다 들어간다.
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        canvasGo.AddComponent<GraphicRaycaster>();

        var bg = NewRect("Background", canvasGo.transform);
        Stretch(bg);
        var bgImg = bg.gameObject.AddComponent<Image>();
        bgImg.color = BgColor;
        bgImg.raycastTarget = false;

        stage = NewRect("Stage", canvasGo.transform);
        stage.anchorMin = stage.anchorMax = new Vector2(0.5f, 0.5f);
        stage.pivot = new Vector2(0.5f, 0.5f);
        stage.anchoredPosition = Vector2.zero;
        stage.sizeDelta = new Vector2(1920f, 1080f);
    }

    // ---------- 전체 흐름 ----------
    IEnumerator Run()
    {
        while (true)
        {
            ResetRun();
            yield return TitleScreen();

            BuildSidePanel();
            for (int i = 0; i < questions.Count; i++)
                yield return QuestionScreen(i);
            DestroySidePanel();

            Verdict verdict = null;
            try { verdict = Judge.Evaluate(results); }
            catch (Exception e) { Debug.LogException(e); }
            if (verdict == null) verdict = FallbackVerdict();

            bool offline = results.Exists(r => r != null && r.Offline);
            yield return VerdictScreen(verdict, offline);

            if (verdict.IsMachine)
            {
                yield return FinalChoiceScreen();
                if (finalPick == 0) yield return EndingScreen(StayMachineLabel, StayMachineEnding, AccentColor);
                else yield return EndingScreen(GoHumanLabel, GoHumanEnding, TextColor);
            }
            else
            {
                yield return EndingScreen(GameOverTitle, GameOverEnding, HumanColor);
            }
        }
    }

    void ResetRun()
    {
        questions = Questions.Build();
        results.Clear();
        answers = new string[questions.Count];
        if (inkblot != null) Destroy(inkblot);
        int seed = Environment.TickCount ^ Guid.NewGuid().GetHashCode();
        inkblot = InkblotGenerator.Generate(seed, 256);
    }

    // ---------- 타이틀 ----------
    IEnumerator TitleScreen()
    {
        NewScreen();

        var title = MakeText(screen, GameTitle, 120, TextColor, TextAnchor.MiddleCenter, FontStyle.Bold);
        PlaceCenter(title.rectTransform, 960f, 320f, 1600f, 160f);

        var intro = MakeText(screen, IntroText, 32, TextColor, TextAnchor.UpperCenter);
        intro.lineSpacing = 1.5f;
        PlaceCenter(intro.rectTransform, 960f, 560f, 1600f, 200f);

        var hint = MakeText(screen, IntroHint, 24, DimColor, TextAnchor.MiddleCenter);
        PlaceCenter(hint.rectTransform, 960f, 720f, 1600f, 40f);

        bool started = false;
        var start = MakeButton(screen, "심사 받기", 34, () => started = true);
        PlaceCenter((RectTransform)start.transform, 960f, 840f, 320f, 84f);

        yield return new WaitUntil(() => started);
    }

    // ---------- 문항 ----------
    IEnumerator QuestionScreen(int index)
    {
        Question q = questions[index];
        NewScreen();

        const float left = 120f;
        const float width = 1100f;

        var title = MakeText(screen, q.Title, 30, AccentColor, TextAnchor.UpperLeft);
        Place(title.rectTransform, left, 70f, width - 200f, 44f);

        var progress = MakeText(screen, $"{index + 1} / {questions.Count}", 26, DimColor, TextAnchor.UpperRight);
        Place(progress.rectTransform, left + width - 200f, 72f, 200f, 40f);

        var prompt = MakeText(screen, "", 36, TextColor, TextAnchor.UpperLeft);
        Place(prompt.rectTransform, left, 140f, width, 190f);

        float top = 350f;
        float inputX = left, inputW = width, inputH = 300f;

        if (q.Kind == QuestionKind.Inkblot && inkblot != null)
        {
            var imgRt = NewRect("Inkblot", screen);
            var raw = imgRt.gameObject.AddComponent<RawImage>();
            raw.texture = inkblot;
            raw.raycastTarget = false;
            Place(imgRt, left, top, 320f, 320f);
            inputX = left + 350f;
            inputW = width - 350f;
            inputH = 320f;
        }

        string choice = null;
        var choiceButtons = new List<Button>();
        InputField input;

        if (q.Kind == QuestionKind.Choice && q.Choices != null && q.Choices.Length > 0)
        {
            float bw = 400f, gap = 24f;
            for (int c = 0; c < q.Choices.Length; c++)
            {
                string label = q.Choices[c];
                var b = MakeButton(screen, label, 30, null);
                Place((RectTransform)b.transform, left + c * (bw + gap), top, bw, 72f);
                choiceButtons.Add(b);
            }
            top += 96f;
            inputH = 240f;
        }

        input = MakeInput(screen, q.Kind == QuestionKind.Choice ? "먼저 위에서 하나를 고르십시오." : "답을 적으십시오.");
        Place((RectTransform)input.transform, inputX, top, inputW, inputH);

        float bottom = top + inputH + 28f;
        var status = MakeText(screen, "", 28, DimColor, TextAnchor.UpperLeft);
        Place(status.rectTransform, left, bottom, width - 280f, 150f);

        bool submitted = false;
        var submit = MakeButton(screen, "제출", 32, null);
        Place((RectTransform)submit.transform, left + width - 240f, bottom, 240f, 76f);

        // 선택지 버튼: 고르면 색이 바뀌고 입력칸이 열린다.
        if (choiceButtons.Count > 0)
        {
            input.interactable = false;
            for (int c = 0; c < choiceButtons.Count; c++)
            {
                int ci = c;
                choiceButtons[c].onClick.AddListener(() =>
                {
                    choice = q.Choices[ci];
                    for (int k = 0; k < choiceButtons.Count; k++)
                    {
                        if (k == ci) SetButtonColors(choiceButtons[k], ChoiceSelected, ChoiceSelectedHover);
                        else SetButtonColors(choiceButtons[k], ButtonColor, ButtonHover);
                    }
                    input.interactable = true;
                    if (input.placeholder is Text ph) ph.text = "왜 그렇게 골랐는지 적으십시오.";
                    input.ActivateInputField();
                    status.text = "";
                });
            }
        }

        submit.onClick.AddListener(() =>
        {
            if (submitted) return;
            if (choiceButtons.Count > 0 && choice == null)
            {
                status.color = DimColor;
                status.text = "먼저 하나를 고르십시오.";
                return;
            }
            if (string.IsNullOrWhiteSpace(input.text))
            {
                status.color = DimColor;
                status.text = "답을 적으십시오.";
                return;
            }
            submitted = true;
        });

        StopTyping();
        typing = StartCoroutine(TypeText(prompt, q.Prompt));
        if (q.Kind != QuestionKind.Choice) input.ActivateInputField();

        yield return new WaitUntil(() => submitted);

        // 입력 잠그기
        StopTyping();
        prompt.text = q.Prompt;
        input.interactable = false;
        submit.interactable = false;
        foreach (var b in choiceButtons) b.interactable = false;

        string answer = input.text.Trim();
        // 재확인 문항이 비교할 수 있게 고른 선택지도 같이 남긴다.
        answers[index] = string.IsNullOrEmpty(choice) ? answer : choice + ". " + answer;

        string previous = null;
        if (q.Kind == QuestionKind.Consistency && q.CompareWith >= 0 && q.CompareWith < answers.Length)
            previous = answers[q.CompareWith];

        // 채점. Scorer가 끝내 콜백을 안 부르면 시간 초과로 넘어간다.
        ScoreResult res = null;
        bool done = false;
        try
        {
            StartCoroutine(Scorer.Score(q, choice, answer, previous, r => { res = r; done = true; }));
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            done = true;
        }

        float t0 = Time.unscaledTime;
        float limit = GameConfig.RequestTimeoutSec + 15f;
        status.color = DimColor;
        while (!done && Time.unscaledTime - t0 < limit)
        {
            int dots = 1 + (int)((Time.unscaledTime - t0) * 2.5f) % 3;
            status.text = "판독 중" + new string('.', dots);
            yield return null;
        }

        if (res == null) res = FallbackResult();
        results.Add(res);
        UpdateMiniHex();

        string comment = string.IsNullOrWhiteSpace(res.Comment) ? "기록되었습니다." : res.Comment.Trim();
        status.color = TextColor;
        status.text = "심사관: " + comment;
        yield return new WaitForSeconds(Mathf.Clamp(1.5f + comment.Length * 0.06f, 2.5f, 5f));
    }

    // ---------- 오른쪽 작은 육각형 ----------
    void BuildSidePanel()
    {
        DestroySidePanel();
        sidePanel = NewRect("SidePanel", stage);
        Stretch(sidePanel);

        var head = MakeText(sidePanel, "판독 기록", 26, DimColor, TextAnchor.UpperCenter);
        PlaceCenter(head.rectTransform, 1580f, 150f, 440f, 40f);

        miniHex = MakeHex(sidePanel, 1580f, 440f, 300f, out miniLabels, 22);
        miniHex.SetValuesInstant(new float[AxisInfo.Count]);
        RefreshLabels(miniLabels, null);

        var note = MakeText(sidePanel, "여섯 축이 고를수록 기계에 가깝게 판정됩니다.", 22, DimColor, TextAnchor.UpperCenter);
        PlaceCenter(note.rectTransform, 1580f, 700f, 460f, 70f);
    }

    void DestroySidePanel()
    {
        if (sidePanel != null) Destroy(sidePanel.gameObject);
        sidePanel = null;
        miniHex = null;
        miniLabels = null;
    }

    void UpdateMiniHex()
    {
        if (miniHex == null) return;
        float[] vals = CurrentAverages(out bool[] measured);
        miniHex.SetValues(vals);
        RefreshLabels(miniLabels, measured, vals);
    }

    // 지금까지 결과로 Judge를 불러 축 평균을 얻는다. 아직 한 번도 채점되지 않은 축은 0으로 둔다.
    float[] CurrentAverages(out bool[] measured)
    {
        var vals = new float[AxisInfo.Count];
        measured = new bool[AxisInfo.Count];
        if (results.Count == 0) return vals;

        Verdict v = null;
        try { v = Judge.Evaluate(results); }
        catch (Exception e) { Debug.LogException(e); }
        if (v == null || v.AxisAverages == null) return vals;

        for (int a = 0; a < AxisInfo.Count; a++)
        {
            foreach (var r in results)
            {
                if (r != null && r.Scores != null && a < r.Scores.Length && r.Scores[a] >= 0f)
                {
                    measured[a] = true;
                    break;
                }
            }
            if (measured[a] && a < v.AxisAverages.Length) vals[a] = v.AxisAverages[a];
        }
        return vals;
    }

    // ---------- 판정 ----------
    IEnumerator VerdictScreen(Verdict v, bool offline)
    {
        NewScreen();

        var head = MakeText(screen, "판정", 30, DimColor, TextAnchor.UpperLeft);
        Place(head.rectTransform, 120f, 70f, 600f, 44f);

        float[] avgs = v.AxisAverages ?? new float[AxisInfo.Count];
        var hex = MakeHex(screen, 540f, 560f, 560f, out Text[] labels, 28);
        hex.SetValuesInstant(new float[AxisInfo.Count]);
        hex.SetValues(avgs);
        var all = new bool[AxisInfo.Count];
        for (int i = 0; i < all.Length; i++) all[i] = true;
        RefreshLabels(labels, all, avgs);

        bool machine = v.IsMachine;
        var verdictText = MakeText(screen, machine ? ClearVerdict : FailVerdict, 64,
            machine ? AccentColor : HumanColor, TextAnchor.UpperLeft, FontStyle.Bold);
        Place(verdictText.rectTransform, 1060f, 220f, 800f, 90f);

        var sub = MakeText(screen, machine ? ClearVerdictSub : FailVerdictSub, 30, TextColor, TextAnchor.UpperLeft);
        Place(sub.rectTransform, 1060f, 320f, 800f, 50f);

        string names = "축 편차 (표준편차)\n일관성\n기계 점수";
        string values =
            v.StdDev.ToString("0.0") + "\n" +
            (v.Consistency >= 0f ? v.Consistency.ToString("0") : "—") + "\n" +
            v.MachineScore.ToString("0") + " / " + GameConfig.MachineThreshold.ToString("0");
        var nameText = MakeText(screen, names, 30, DimColor, TextAnchor.UpperLeft);
        nameText.lineSpacing = 1.5f;
        Place(nameText.rectTransform, 1060f, 430f, 440f, 200f);
        var valueText = MakeText(screen, values, 30, TextColor, TextAnchor.UpperRight);
        valueText.lineSpacing = 1.5f;
        Place(valueText.rectTransform, 1500f, 430f, 220f, 200f);

        var hint = MakeText(screen,
            "축이 고를수록, 같은 질문에 같은 답을 할수록 기계 점수가 오릅니다.",
            22, DimColor, TextAnchor.UpperLeft);
        Place(hint.rectTransform, 1060f, 650f, 760f, 70f);

        if (offline)
        {
            var off = MakeText(screen, "오프라인 채점", 20, DimColor, TextAnchor.LowerRight);
            Place(off.rectTransform, 1500f, 1020f, 380f, 36f);
        }

        bool next = false;
        var btn = MakeButton(screen, "계속", 32, () => next = true);
        Place((RectTransform)btn.transform, 1060f, 820f, 280f, 80f);

        yield return new WaitUntil(() => next);
    }

    // ---------- 마지막 선택 (클리어일 때만) ----------
    IEnumerator FinalChoiceScreen()
    {
        NewScreen();

        var prompt = MakeText(screen, "", 36, TextColor, TextAnchor.UpperCenter);
        prompt.lineSpacing = 1.5f;
        PlaceCenter(prompt.rectTransform, 960f, 420f, 1500f, 200f);
        StopTyping();
        typing = StartCoroutine(TypeText(prompt, FinalPrompt));

        int pick = -1;
        var stay = MakeButton(screen, StayMachineLabel, 32, () => pick = 0);
        PlaceCenter((RectTransform)stay.transform, 760f, 680f, 360f, 84f);
        var leave = MakeButton(screen, GoHumanLabel, 32, () => pick = 1);
        PlaceCenter((RectTransform)leave.transform, 1160f, 680f, 360f, 84f);

        yield return new WaitUntil(() => pick >= 0);
        StopTyping();
        finalPick = pick;
    }

    // ---------- 엔딩 ----------
    IEnumerator EndingScreen(string heading, string body, Color headingColor)
    {
        NewScreen();

        var title = MakeText(screen, heading, 56, headingColor, TextAnchor.MiddleCenter, FontStyle.Bold);
        PlaceCenter(title.rectTransform, 960f, 300f, 1600f, 90f);

        var text = MakeText(screen, "", 32, TextColor, TextAnchor.UpperCenter);
        text.lineSpacing = 1.6f;
        PlaceCenter(text.rectTransform, 960f, 520f, 1600f, 240f);
        StopTyping();
        typing = StartCoroutine(TypeText(text, body, 0.045f));

        bool again = false;
        var btn = MakeButton(screen, "다시 하기", 32, () => again = true);
        PlaceCenter((RectTransform)btn.transform, 960f, 820f, 300f, 84f);

        yield return new WaitUntil(() => again);
        StopTyping();
    }

    // ---------- 비상용 값 (계약 쪽이 실패했을 때만) ----------
    static ScoreResult FallbackResult()
    {
        var scores = new float[AxisInfo.Count];
        for (int i = 0; i < scores.Length; i++) scores[i] = -1f;
        return new ScoreResult
        {
            Scores = scores,
            Consistency = -1f,
            Comment = "기록이 끊겼습니다. 다음으로 넘어갑니다.",
            Offline = true,
        };
    }

    static Verdict FallbackVerdict()
    {
        return new Verdict
        {
            AxisAverages = new float[AxisInfo.Count],
            StdDev = 0f,
            Consistency = 0f,
            MachineScore = 0f,
            IsMachine = false,
        };
    }

    // ---------- 글자 찍기 ----------
    IEnumerator TypeText(Text t, string s, float perChar = 0.035f)
    {
        t.text = "";
        if (string.IsNullOrEmpty(s)) yield break;
        for (int i = 1; i <= s.Length; i++)
        {
            t.text = s.Substring(0, i);
            char c = s[i - 1];
            yield return new WaitForSeconds(c == '\n' ? perChar * 8f : perChar);
        }
        typing = null;
    }

    void StopTyping()
    {
        if (typing != null) StopCoroutine(typing);
        typing = null;
    }

    // ---------- UI 만들기 도우미 ----------
    void NewScreen()
    {
        StopTyping();
        if (screen != null) Destroy(screen.gameObject);
        screen = NewRect("Screen", stage);
        Stretch(screen);
        if (sidePanel != null) sidePanel.SetAsLastSibling();
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5; // UI
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    // stage 왼쪽 위에서 (x, y)만큼 떨어진 곳에 w×h. y는 아래로 갈수록 커진다.
    static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    // 중심이 (cx, cy)가 되게 놓는다. 좌표계는 Place와 같다.
    static void PlaceCenter(RectTransform rt, float cx, float cy, float w, float h)
    {
        Place(rt, cx - w * 0.5f, cy - h * 0.5f, w, h);
    }

    Text MakeText(Transform parent, string s, int size, Color c, TextAnchor align, FontStyle style = FontStyle.Normal)
    {
        var rt = NewRect("Text", parent);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = c;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.supportRichText = false;
        t.lineSpacing = 1.25f;
        t.raycastTarget = false;
        t.text = s;
        return t;
    }

    Button MakeButton(Transform parent, string label, int size, Action onClick)
    {
        var rt = NewRect("Button", parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = Color.white; // 실제 색은 ColorBlock이 칠한다
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        SetButtonColors(b, ButtonColor, ButtonHover);

        var t = MakeText(rt, label, size, TextColor, TextAnchor.MiddleCenter);
        Stretch(t.rectTransform);

        if (onClick != null) b.onClick.AddListener(() => onClick());
        return b;
    }

    static void SetButtonColors(Selectable s, Color normal, Color hover)
    {
        var cb = ColorBlock.defaultColorBlock;
        cb.normalColor = normal;
        cb.highlightedColor = hover;
        cb.pressedColor = ButtonPressed;
        cb.selectedColor = normal;
        cb.disabledColor = new Color(normal.r * 0.7f, normal.g * 0.7f, normal.b * 0.7f, 1f);
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.08f;
        s.colors = cb;
    }

    InputField MakeInput(Transform parent, string placeholder)
    {
        var rt = NewRect("Input", parent);
        rt.gameObject.SetActive(false); // 다 꾸민 뒤 켠다

        var img = rt.gameObject.AddComponent<Image>();
        img.color = Color.white;

        var text = MakeText(rt, "", 30, TextColor, TextAnchor.UpperLeft);
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.lineSpacing = 1.2f;
        Inset(text.rectTransform, 24f, 18f);

        var ph = MakeText(rt, placeholder, 28, DimColor, TextAnchor.UpperLeft, FontStyle.Italic);
        ph.verticalOverflow = VerticalWrapMode.Truncate;
        Inset(ph.rectTransform, 24f, 18f);

        var input = rt.gameObject.AddComponent<InputField>();
        input.targetGraphic = img;
        input.textComponent = text;
        input.placeholder = ph;
        input.lineType = InputField.LineType.MultiLineNewline;
        input.characterLimit = 400;
        input.customCaretColor = true;
        input.caretColor = TextColor;
        input.caretWidth = 2;
        input.selectionColor = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.35f);
        input.navigation = new Navigation { mode = Navigation.Mode.None };

        var cb = ColorBlock.defaultColorBlock;
        cb.normalColor = FieldColor;
        cb.highlightedColor = FieldColor;
        cb.pressedColor = FieldColor;
        cb.selectedColor = FieldColor;
        cb.disabledColor = FieldDisabled;
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.08f;
        input.colors = cb;

        rt.gameObject.SetActive(true);
        return input;
    }

    static void Inset(RectTransform rt, float x, float y)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(x, y);
        rt.offsetMax = new Vector2(-x, -y);
    }

    // 중심 (cx, cy), 지름 size인 육각형과 축 라벨 여섯 개.
    HexagonGraphic MakeHex(Transform parent, float cx, float cy, float size, out Text[] labels, int labelSize)
    {
        var rt = NewRect("Hexagon", parent);
        var hex = rt.gameObject.AddComponent<HexagonGraphic>();
        hex.raycastTarget = false;
        PlaceCenter(rt, cx, cy, size, size);

        labels = new Text[AxisInfo.Count];
        float labelRadius = size * 0.5f + labelSize * 2.2f;
        for (int i = 0; i < AxisInfo.Count; i++)
        {
            var t = MakeText(rt, AxisInfo.Names[i], labelSize, TextColor, TextAnchor.MiddleCenter);
            var lrt = t.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
            lrt.pivot = new Vector2(0.5f, 0.5f);
            lrt.sizeDelta = new Vector2(labelSize * 7f, labelSize * 3f);
            lrt.anchoredPosition = HexagonGraphic.Corner(i, labelRadius);
            labels[i] = t;
        }
        return hex;
    }

    static void RefreshLabels(Text[] labels, bool[] measured, float[] values = null)
    {
        if (labels == null) return;
        for (int i = 0; i < labels.Length && i < AxisInfo.Count; i++)
        {
            bool has = measured != null && i < measured.Length && measured[i] && values != null && i < values.Length;
            labels[i].text = AxisInfo.Names[i] + "\n" + (has ? values[i].ToString("0") : "—");
            labels[i].color = has ? TextColor : DimColor;
        }
    }
}
