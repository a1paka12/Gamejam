using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// uGUI(legacy Text, InputField)를 코드로 만드는 도우미와 화면 틀.
//
// 시안 "Screen-only HUD"(art-source/ui-ref/hud_screen_only_neodgm.png). 1920x1080 stage, 왼쪽 위 기준, y는 아래로.
//  바탕       순검정, 80 간격의 거의 안 보이는 격자, 가운데 영역(x 48~1872, y 176~904) 네 모서리에 꺾쇠
//  제목       x 80, y 56 "비인간 개체 출입 심사서"(32). 밑줄 y 120(왼쪽 80만 밝게), x 520에서 사선으로 한 단 내려가
//             x 532~672에 14칸 눈금과 "02 / 14"
//  오른쪽 위  "특이점 n건"(16)과 밑줄(오른쪽 끝 80만 밝게), 그 아래 기록 줄
//  예측 꼬리표 x 80, y 368: 세로 막대 · 예측 글(16) · 사선으로 올랐다 내려와 점으로 끝나는 선 · 아래에 대기/일치/정정
//  질문       가운데 큰 글(48), 아래 끝 y 456
//  심사관 말  질문 아래 한 줄(32, y 480~608). 원형 표식(320, 936)이 말할 때 밝아진다
//  긴 선      y 640(가운데 x 716~1208은 한 단 올라 628), 왼쪽 끝만 밝게. 오른쪽 끝 x 1416~1504에 >> 버튼
//  입력 상자  x 448~1528, y 888~984(여러 줄 과제는 688~984). 플레이어 답 전용
//  맨 아래 줄 y 1032: B4 · 출입 심사 구역 · 단말 NN ........ 개체 미분류
// 3D 위(맵 과제): 격자 없이 위·아래만 어둡게, 심사관 말은 아래(y 896~960)에 선과 함께, 안내는 왼쪽 위 칸.
public partial class GameFlow
{
    // ---------- 색 ----------
    // 값은 FlowTuning 한곳에 있다.
    static Color BgColor => FlowTuning.BgColor;
    static Color PaperColor => FlowTuning.PaperColor;
    static Color FieldColor => FlowTuning.FieldColor;
    static Color MaskColor => FlowTuning.MaskColor;
    static Color TextColor => FlowTuning.TextColor;
    static Color DimColor => FlowTuning.DimColor;
    static Color FaintColor => FlowTuning.FaintColor;
    static Color PanelColor => FlowTuning.PanelColor;
    static Color CellColor => FlowTuning.CellColor;
    static Color Line2Color => FlowTuning.Line2Color;
    static Color AlertColor => FlowTuning.AlertColor;
    static Color HumanColor => FlowTuning.HumanColor;
    static Color Clear(Color c, float a) => new Color(c.r, c.g, c.b, a);

    // ---------- 배치 ----------
    const float StageW = 1920f, StageH = 1080f;
    const float PadX = 80f;
    const float Right = 1872f;                    // 오른쪽 끝(1920 - 48)
    const float FrameL = 48f, FrameR = 1872f, FrameT = 176f, FrameB = 904f, BracketH = 80f, BracketV = 40f;
    const float TitleY = 56f, RuleY = 120f;
    const float TagX = 80f, TagY = 368f, TagYWorld = 600f, TagMaxW = 340f; // 꼬리표 선 끝은 최대 x 460(5번 그림 꺾쇠 472 앞)
    const float QX = 416f, QW = 1088f, QBottom = 456f, QTop = 176f;
    const float SpeechY = 480f, SpeechH = 128f;
    const float LineY = 640f, LineX0 = 416f, LineX1 = 1504f;
    const float ArrowW = 88f, BtnH = 48f, BtnTop = 616f;
    const float BoxX = 448f, BoxW = 1080f, BoxY = 888f, BoxH = 96f, BoxYMulti = 688f;
    const float EmblemCX = 320f, EmblemCY = 936f, EmblemSize = 208f;
    const float SpeechBX = 472f, SpeechBY = 896f, SpeechBW = 1056f, SpeechBH = 64f, SpeechBLineY = 976f;
    const float Foot2Y = 1032f;
    const float CondX = 80f, CondY = 192f, CondW = 480f;
    const float RackX = 1544f, RackY = 192f, RackW = 296f, RackH = 400f;
    // 5번 그림: 질문(32) 아래 가운데 16:9로 크게. 말은 그 아래 한 줄, 긴 선과 >>, 입력 상자(세 줄).
    // (그림 960x540: 질문 아래 끝 192, 그림 y 200~740, 말 y 752~800, 긴 선 y 828, 입력 상자 y 864~1024 세 줄)
    const float Pic5QBottom = 192f, Pic5X = 480f, Pic5Y = 200f, Pic5W = 960f, Pic5H = 540f, Pic5LineY = 828f, Pic5BoxY = 864f,
        Pic5BoxBottom = 1024f;

    const int SizeTag = 20;      // 작은 꼬리표·바닥글(픽셀 글꼴이 뭉개지지 않는 최소 크기)
    const int SizeBody = 32;
    const int SizeQuestion = 48;
    const int SizeSubtitle = 32;

    // 글자 역할. 본편은 Neo둥근모 Pro 하나(있으면). 없으면 UiFonts의 역할 글꼴로 대신한다.
    // Display는 오프닝 제목(굵은 산세리프, IBM Plex Sans KR SemiBold) 전용.
    enum TextRole { Body, Bold, Mono, Serif, Display }

    // 심사관 말 자리: 질문 아래(가운데) 또는 화면 아래(원형 표식 옆).
    enum SpeechAt { None, Center, Bottom }

    Font font;              // 본문 글꼴(UiFonts.Body). 역할 글꼴이 없을 때 대신 쓴다
    Canvas rootCanvas;
    RectTransform canvasRect;
    RectTransform stage;    // 1920x1080 고정 영역. 모든 배치는 이 안의 왼쪽 위 기준.
    RectTransform screen;   // 지금 화면. 화면이 바뀌면 서서히 지운다.
    CanvasGroup screenGroup;
    Text subtitle;          // 심사관 말
    Text recordLine;        // 과제 끝 기록 줄·"장부 정정 중"(오른쪽 위 특이점 아래, 작고 흐리게)
    int recordSerial;       // 기록 줄을 바꿀 때마다 늘린다. 늦게 지우는 코루틴이 남의 글을 지우지 않게
    int anomaliesAtScreen;  // 이 과제 화면이 뜰 때의 특이점 수(늘었으면 정정으로 친다)
    Coroutine typing;
    Button primaryButton;   // 지금 화면의 주 버튼(Enter가 누른다). 없으면 null
    InputField activeInput; // 지금 받는 글 입력칸. 없으면 null
    bool activeInputMultiLine; // 지금 입력칸이 여러 줄 과제(5, 10)인가. 그러면 Enter는 줄바꿈
    bool composingLastFrame;   // 직전 프레임에 한글 조합 중이었나(조합 확정용 Enter를 제출로 받지 않으려고)
    int activeInputFocus = -1; // 입력칸 테두리 색을 마지막으로 칠한 초점 상태(-1 모름)

    // 지금 화면의 모양.
    int screenTask;         // 이 화면의 과제 번호(뉴스·안내·판정 이후는 0)
    bool mapStyle;          // 맵 과제
    bool overWorld;         // 맵 과제이고 바탕이 비쳐 3D가 보인다(TaskBackgroundAlpha < 0.5)
    bool hasLongLine;       // 가운데 긴 선이 있다(버튼은 그 오른쪽 끝에 선다)
    float longLineY = LineY; // 긴 선 높이(5번은 그림 아래로 내린다)
    readonly List<HudLine> longLines = new List<HudLine>(); // 긴 선(회색 + 밝은 조각). 버튼 자리에서 끊는다
    SpeechAt speechAt;
    float lastCharAt = -10f;

    // 원형 표식(심사관).
    Image emblem;
    RawImage emblemGlow;
    float emblemLit = -1f;

    // 위 줄.
    readonly Image[] tickFill = new Image[14];
    Text countText, singLabel, singNum, singUnit;

    // 기록(판정 화면에서만 14줄).
    class LedgerRow
    {
        public Image Fill;
        public Text No, Body;
        public RawImage Seal;      // 봉인 빗금 띠
        public float SealW;        // 봉인됐을 때 띠 길이(글 길이에 비례, 120 ~ 칸 폭의 70%)
        public float SealK = -1f;  // 0 읽힘 ~ 1 봉인. -1이면 아직 칠하지 않음(처음엔 목표 값으로 바로)
        public Color BodyColor;
    }
    readonly LedgerRow[] ledgerRows = new LedgerRow[14];
    Text ledgerCount;
    bool ledgerShown;

    // 과제별 상태(판마다 비운다): 0 남음, 1 끝남, 2 정정(그 과제에서 특이점이 늘었다). 기록 글은 ShowRecord의 문자열.
    readonly int[] taskState = new int[15];
    readonly string[] taskRecord = new string[15];

    void ClearTaskMarks()
    {
        lastMarkedTask = 0;
        lastMarkedAt = -100f;
        Array.Clear(taskState, 0, taskState.Length);
        Array.Clear(taskRecord, 0, taskRecord.Length);
    }

    // 배경 판. 과제 화면에서는 TaskBackgroundAlpha, 그 밖의 화면(뉴스, 안내문, 판정 이후)에서는 불투명.
    // 걷는 씬에서 WorldBridge가 TaskBackgroundAlpha를 정한다(글 과제 1, 맵 과제 0).
    public float TaskBackgroundAlpha = 1f;
    // 화면 전체(바탕 포함)의 CanvasGroup. alpha로 통째로 띄우고 지운다. [약속] 이름을 바꾸지 않는다.
    // 맵 쪽(WorldBridge)이 움직이므로 이 파일은 alpha를 건드리지 않는다. 화면 안쪽의 나타남은 screenGroup이 한다.
    public CanvasGroup UiGroup { get; private set; }
    // 화면이 주 무대인 글 과제인가(1,2,3,5,7,9,10,12,13). 나머지(4,6,8,11,14)는 맵의 물건을 누르는 과제다. [약속]
    public static bool IsFormTask(int task) => task == 1 || task == 2 || task == 3 || task == 5 || task == 7
        || task == 9 || task == 10 || task == 12 || task == 13;
    Image background;

    // 기록 줄은 다음 과제의 첫 대사가 나올 때까지(그래도 최소 FlowTuning.RecordMinVisibleSec) 남긴다.
    string carriedRecord;   // 마지막 ShowRecord의 사실 기록 부분. 다음 과제 화면이 이어받는다
    int carriedCount;       // 그때의 특이점 수
    float carriedShownAt;
    int heldSerial = -1;    // 이어받아 띄운 기록 줄의 recordSerial. 첫 대사가 나오면 지운다. 없으면 -1
    float heldShownAt;

    void BuildCanvas()
    {
        var canvasGo = new GameObject("UI Canvas", typeof(RectTransform));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        // 가는 선이 픽셀 격자에 맞게(작은 창에서 선이 군데군데 빠지지 않게).
        canvas.pixelPerfect = true;
        rootCanvas = canvas;
        canvasRect = (RectTransform)canvasGo.transform;

        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(StageW, StageH);
        // Expand: 화면 비율이 달라도 1920x1080 영역이 항상 다 들어간다. 바탕(Background)은 캔버스 전체를 덮는다.
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        canvasGo.AddComponent<GraphicRaycaster>();
        // 화면 전체의 투명도. 맵 쪽(WorldBridge)이 모니터로 다가간 뒤 화면을 서서히 띄울 때 쓴다.
        UiGroup = canvasGo.AddComponent<CanvasGroup>();

        var bg = NewRect("Background", canvasGo.transform);
        Stretch(bg);
        var bgImg = bg.gameObject.AddComponent<Image>();
        bgImg.color = BgColor;
        bgImg.raycastTarget = false;
        background = bgImg;

        stage = NewRect("Stage", canvasGo.transform);
        stage.anchorMin = stage.anchorMax = new Vector2(0.5f, 0.5f);
        stage.pivot = new Vector2(0.5f, 0.5f);
        stage.anchoredPosition = Vector2.zero;
        stage.sizeDelta = new Vector2(StageW, StageH);
    }

    // 가는 선 두께(캔버스 단위). 실제 화면에서 1픽셀 이상이 되게: max(1, ceil(1 / scaleFactor)).
    float LineW
    {
        get
        {
            float s = rootCanvas != null ? rootCanvas.scaleFactor : 1f;
            if (s <= 0.0001f) s = 1f;
            return Mathf.Max(1f, Mathf.Ceil(1f / s));
        }
    }

    // ---------- 화면 틀 ----------
    // 앞 화면과 새 화면은 한 프레임도 겹쳐 보이지 않는다.
    //  - 앞 화면이 지금 안 보이면(맵 쪽이 UiGroup을 내려 둔 걷기·다가가기 뒤 등) 바로 지운다.
    //  - 보이면 FlowTuning.ScreenOutSec에 걸쳐 지우고, 새 화면은 그게 끝난 뒤부터 ScreenInSec에 걸쳐 띄운다.
    void NewScreen()
    {
        StopTyping();
        StopNewsVideo();
        newsHidden = false;
        tintSerial++;
        if (activeInput != null) SetIme(false);
        float inDelay = 0f;
        if (screen != null)
        {
            var og = screen.GetComponent<CanvasGroup>();
            float shown = (UiGroup != null ? UiGroup.alpha : 1f) * (og != null ? og.alpha : 1f);
            if (shown < 0.02f)
            {
                screen.name = "ScreenOut";
                screen.gameObject.SetActive(false);
                Destroy(screen.gameObject);
            }
            else
            {
                RetireScreen(screen);
                inDelay = FlowTuning.ScreenOutSec;
            }
        }
        screen = NewRect("Screen", stage);
        Stretch(screen);
        screenGroup = screen.gameObject.AddComponent<CanvasGroup>();
        screenGroup.alpha = 0f;
        screenGroup.blocksRaycasts = false;
        screen.localScale = Vector3.one * FlowTuning.ScreenInScale;
        StartCoroutine(ScreenIn(screen, screenGroup, inDelay));

        subtitle = null;
        recordLine = null;
        primaryButton = null;
        activeInput = null;
        activeInputMultiLine = false;
        activeInputFocus = -1;
        carriedRecord = null;
        heldSerial = -1;
        SignButton = null;
        HatchButton = null;
        screenTask = 0;
        mapStyle = false;
        overWorld = false;
        hasLongLine = false;
        longLineY = LineY;
        longLines.Clear();
        speechAt = SpeechAt.None;
        emblem = null;
        emblemGlow = null;
        emblemLit = -1f;
        predTag = null;
        countText = singLabel = singNum = singUnit = null;
        ledgerShown = false;
        ledgerReveal = false;
        ledgerCount = null;
        for (int i = 0; i < 14; i++) { tickFill[i] = null; ledgerRows[i] = null; }
        SetBackgroundAlpha(1f);
        ClearSlots();
    }

    void RetireScreen(RectTransform old)
    {
        old.name = "ScreenOut";
        var g = old.GetComponent<CanvasGroup>();
        if (g == null) g = old.gameObject.AddComponent<CanvasGroup>();
        g.interactable = false;
        g.blocksRaycasts = false;
        StartCoroutine(ScreenOut(old, g));
    }

    IEnumerator ScreenIn(RectTransform rt, CanvasGroup g, float delay = 0f)
    {
        // 앞 화면이 다 사라질 때까지 기다린다(그동안 새 화면은 알파 0, 누름 없음).
        float until = Time.unscaledTime + delay;
        while (delay > 0f && Time.unscaledTime < until)
        {
            if (g == null || rt == null) yield break;
            yield return null;
        }
        float t = 0f, dur = Mathf.Max(0.01f, FlowTuning.ScreenInSec);
        while (t < dur)
        {
            if (g == null || rt == null) yield break;
            // 뉴스를 방의 모니터에서 보는 동안은 화면을 숨긴 채(알파 0, 입력 없음) 기다렸다가, 풀리면 그때부터 켠다.
            if (newsHidden && rt == screen)
            {
                g.alpha = 0f;
                g.blocksRaycasts = false;
                yield return null;
                continue;
            }
            g.blocksRaycasts = true;
            t += Time.unscaledDeltaTime;
            float k = EaseOutCubic(t / dur);
            g.alpha = k;
            // 3D 위에 얹는 화면은 선이 화면 끝에 붙어 있어야 하므로 키우지 않는다.
            float s = rt == screen && overWorld ? 1f : Mathf.LerpUnclamped(FlowTuning.ScreenInScale, 1f, k);
            rt.localScale = new Vector3(s, s, 1f);
            yield return null;
        }
        if (g != null) g.alpha = 1f;
        if (rt != null) rt.localScale = Vector3.one;
    }

    IEnumerator ScreenOut(RectTransform rt, CanvasGroup g)
    {
        float from = g != null ? g.alpha : 1f;
        float t = 0f, dur = Mathf.Max(0.01f, FlowTuning.ScreenOutSec);
        while (t < dur && g != null)
        {
            t += Time.unscaledDeltaTime;
            g.alpha = from * (1f - EaseOutCubic(t / dur));
            yield return null;
        }
        if (rt != null) Destroy(rt.gameObject);
    }

    static float EaseOutCubic(float x)
    {
        x = Mathf.Clamp01(x);
        float u = 1f - x;
        return 1f - u * u * u;
    }

    static float EaseInOutCubic(float x)
    {
        x = Mathf.Clamp01(x);
        return x < 0.5f ? 4f * x * x * x : 1f - Mathf.Pow(-2f * x + 2f, 3f) * 0.5f;
    }

    void SetBackgroundAlpha(float a)
    {
        if (background == null) return;
        var c = BgColor;
        c.a = BgColor.a * Mathf.Clamp01(a);
        background.color = c;
    }

    // 과제 화면. 글 과제와 맵 없는 씬의 맵 과제는 격자 바탕 HUD, 3D가 비치는 맵 과제는 위·아래만 어둡게 한 HUD.
    void NewTaskScreen(int task, bool form)
    {
        string carry = carriedRecord;
        int carryCount = carriedCount;
        float carryAt = carriedShownAt;
        NewScreen();
        screenTask = task;
        mapStyle = !form;
        overWorld = mapStyle && TaskBackgroundAlpha < 0.5f;
        SetBackgroundAlpha(TaskBackgroundAlpha);
        anomaliesAtScreen = ledger.Anomalies;

        BuildHudBase(overWorld);
        BuildTitle(task);
        BuildPredTag(overWorld ? TagYWorld : TagY);
        if (task >= 12) BuildRack(task, overWorld);

        // 1번(서명란)과 14번(파일 줄)은 가운데를 쓰므로 말은 아래로. 3D 위도 가운데를 비워 둔다.
        bool bottom = overWorld || task == 1 || task == 14;
        BuildEmblem();
        BuildSpeech(bottom ? SpeechAt.Bottom : SpeechAt.Center);
        // 5번은 그림이 질문 아래 가운데를 크게 차지한다. 말은 그림 아래 한 줄, 긴 선과 >>는 그 아래로 내린다.
        if (task == 5)
        {
            longLineY = Pic5LineY;
            if (subtitle != null) Place(subtitle.rectTransform, QX, Pic5Y + Pic5H + 12f, QW, 48f);
        }
        if (!overWorld) BuildLongLine();
        if (form) BuildFoot2(task);

        if (!string.IsNullOrEmpty(carry))
        {
            // 앞 과제의 기록 줄을 이어서 띄운다. 이 과제의 첫 대사가 나올 때 지운다.
            SetRecordLine(carry, carryCount);
            heldSerial = recordSerial;
            heldShownAt = carryAt;
        }

        // 1번(서명란)과 5번(그림)은 슬롯을 만든 뒤 따로 알린다.
        if (task != 1 && task != 5) NotifyScreenReady(task);
    }

    static string MonoNo(string label, int n) => label + n.ToString("00");
    static string ProgressText(int done) => done.ToString("00") + " / " + Tasks.Count.ToString("00");

    // 과제 화면의 버튼·글이 놓일 부모.
    RectTransform Body => screen;

    // ---------- HUD 바탕 ----------
    void BuildHudBase(bool over)
    {
        if (!over && FlowTuning.ShowGrid)
        {
            // 격자는 메시 선(불투명 GridColor, 화면에서 1픽셀). 텍스처를 타일로 깔면 작은 창에서 선이 띄엄띄엄 빠진다.
            var g = NewRect("Grid", screen);
            Stretch(g);
            for (float x = FlowTuning.GridStep; x < StageW; x += FlowTuning.GridStep)
                MakeHudLine(g, FlowTuning.GridColor, 1f, new Vector2(x, 0f), new Vector2(x, StageH));
            for (float y = FlowTuning.GridStep; y < StageH; y += FlowTuning.GridStep)
                MakeHudLine(g, FlowTuning.GridColor, 1f, new Vector2(0f, y), new Vector2(StageW, y));
        }
        else
        {
            // 3D 위: 위·아래만 어둡게 해서 제목과 말이 읽히게.
            var top = MakeShade(0f, 0f, 260f, FlowTuning.ShadeTopAlpha, true);
            Bleed(top.rectTransform, true, true, true, false);
            var bot = MakeShade(0f, 780f, 300f, FlowTuning.ShadeBottomAlpha, false);
            Bleed(bot.rectTransform, true, true, false, true);
        }
        BuildBrackets(screen);
    }

    void BuildBrackets(Transform parent)
    {
        var c = FlowTuning.BracketColor;
        MakeHudLine(parent, c, 1f, new Vector2(FrameL, FrameT + BracketV), new Vector2(FrameL, FrameT), new Vector2(FrameL + BracketH, FrameT));
        MakeHudLine(parent, c, 1f, new Vector2(FrameR - BracketH, FrameT), new Vector2(FrameR, FrameT), new Vector2(FrameR, FrameT + BracketV));
        MakeHudLine(parent, c, 1f, new Vector2(FrameL, FrameB - BracketV), new Vector2(FrameL, FrameB), new Vector2(FrameL + BracketH, FrameB));
        MakeHudLine(parent, c, 1f, new Vector2(FrameR - BracketH, FrameB), new Vector2(FrameR, FrameB), new Vector2(FrameR, FrameB - BracketV));
    }

    RawImage MakeShade(float x, float y, float h, float alpha, bool darkTop)
    {
        var rt = NewRect("Shade", screen);
        Place(rt, x, y, StageW, h);
        var img = rt.gameObject.AddComponent<RawImage>();
        img.texture = GradientTexture();
        img.color = Clear(Color.black, alpha);
        // 텍스처는 아래 0 → 위 1. 위가 짙으면 그대로, 아래가 짙으면 뒤집는다.
        img.uvRect = darkTop ? new Rect(0f, 0f, 1f, 1f) : new Rect(0f, 1f, 1f, -1f);
        img.raycastTarget = false;
        return img;
    }

    // ---------- HUD 선 ----------
    // parent를 꽉 채우는 선. 점은 parent 왼쪽 위 기준.
    HudLine MakeHudLine(Transform parent, Color c, float width, params Vector2[] pts)
    {
        var rt = NewRect("HudLine", parent);
        Stretch(rt);
        var l = rt.gameObject.AddComponent<HudLine>();
        l.raycastTarget = false;
        l.color = c;
        l.Width = width;
        l.SetPoints(pts);
        return l;
    }

    // 선을 왼쪽에서 감속하며 긋는다(delay 뒤 LineDrawSec).
    void DrawLine(HudLine l, float delay = 0f)
    {
        if (l == null) return;
        l.Progress = 0f;
        StartCoroutine(DrawLineCo(l, delay, FlowTuning.LineDrawSec));
    }

    static IEnumerator DrawLineCo(HudLine l, float delay, float dur)
    {
        float t0 = Time.unscaledTime + delay;
        dur = Mathf.Max(0.01f, dur);
        while (l != null)
        {
            float e = (Time.unscaledTime - t0) / dur;
            l.Progress = e <= 0f ? 0f : EaseOutCubic(e);
            if (e >= 1f) yield break;
            yield return null;
        }
    }

    // 선이 닿은 뒤 글자를 띄운다.
    void ShowAfter(Component c, float delay)
    {
        if (c == null) return;
        var g = c.GetComponent<CanvasGroup>();
        if (g == null) g = c.gameObject.AddComponent<CanvasGroup>();
        g.alpha = 0f;
        g.interactable = false;
        g.blocksRaycasts = false;
        StartCoroutine(ShowAfterCo(g, delay));
    }

    static IEnumerator ShowAfterCo(CanvasGroup g, float delay)
    {
        float until = Time.unscaledTime + delay;
        while (g != null && Time.unscaledTime < until) yield return null;
        yield return FadeIn(g, FlowTuning.TextInSec);
    }

    // ---------- 제목과 진행 ----------
    void BuildTitle(int task)
    {
        var bright = MakeHudLine(screen, TextColor, 2f, new Vector2(PadX, RuleY - 1f), new Vector2(PadX + 80f, RuleY - 1f));
        var rule = MakeHudLine(screen, FlowTuning.RuleColor, 1f, new Vector2(PadX + 80f, RuleY), new Vector2(520f, RuleY),
            new Vector2(532f, RuleY + 12f), new Vector2(672f, RuleY + 12f));
        var sub = MakeHudLine(screen, MaskColor, 1f, new Vector2(532f, RuleY + 20f), new Vector2(600f, RuleY + 20f));
        DrawLine(bright);
        DrawLine(rule, 0.04f);
        DrawLine(sub, 0.12f);

        var title = MakeText(screen, Script.FormTitle, 32, TextColor, TextAnchor.MiddleLeft);
        title.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(title.rectTransform, PadX, TitleY, 800f, 48f);
        ShowAfter(title, FlowTuning.LineDrawSec * 0.4f);

        countText = MakeText(screen, "", SizeTag, DimColor, TextAnchor.MiddleRight, TextRole.Mono);
        Place(countText.rectTransform, 472f, 92f, 200f, 20f);
        ShowAfter(countText, FlowTuning.LineDrawSec);
        var ticks = NewRect("Ticks", screen);
        Stretch(ticks);
        for (int i = 0; i < 14; i++)
        {
            var tick = MakeBox(ticks, MaskColor);
            Place(tick.rectTransform, 534f + i * 10f, 116f, 8f, 4f);
            tickFill[i] = tick;
        }
        ShowAfter(ticks, FlowTuning.LineDrawSec * 0.8f);

        // 오른쪽 위: 특이점 n건과 밑줄(오른쪽 끝만 밝게). 그 아래 기록 줄.
        var right = NewRect("Right", screen);
        Stretch(right);
        singUnit = MakeText(right, "건", SizeTag, TextColor, TextAnchor.MiddleLeft);
        singNum = MakeText(right, "0", SizeTag, TextColor, TextAnchor.MiddleLeft, TextRole.Mono);
        singLabel = MakeText(right, "특이점", SizeTag, TextColor, TextAnchor.MiddleLeft);
        var rRule = MakeHudLine(screen, FlowTuning.RuleColor, 1f, new Vector2(1600f, RuleY), new Vector2(Right - 80f, RuleY));
        var rBright = MakeHudLine(screen, TextColor, 2f, new Vector2(Right - 80f, RuleY - 1f), new Vector2(Right, RuleY - 1f));
        DrawLine(rRule, 0.04f);
        DrawLine(rBright, 0.2f);
        ShowAfter(right, FlowTuning.LineDrawSec * 0.6f);

        recordLine = MakeText(screen, "", SizeTag, FaintColor, TextAnchor.UpperRight, TextRole.Mono);
        recordLine.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(recordLine.rectTransform, Right - 900f, 132f, 900f, 20f);

        SetSing(ledger.Anomalies, false);
        RefreshTicks();
    }

    // 오른쪽 끝부터: "건" · 숫자 · "특이점".
    void LayoutTopRight()
    {
        if (singUnit == null) return;
        float x = Right;
        float w = Mathf.Ceil(singUnit.preferredWidth);
        Place(singUnit.rectTransform, x - w, 92f, w + 4f, 20f);
        x -= w + 4f;
        w = Mathf.Ceil(singNum.preferredWidth);
        Place(singNum.rectTransform, x - w, 92f, w + 4f, 20f);
        x -= w + 8f;
        w = Mathf.Ceil(singLabel.preferredWidth);
        Place(singLabel.rectTransform, x - w, 92f, w + 4f, 20f);
    }

    void SetSing(int anomalies, bool flash)
    {
        if (singNum == null) return;
        singNum.text = anomalies.ToString();
        singNum.color = TextColor;
        LayoutTopRight();
        if (flash) StartCoroutine(FlashCount(singNum, ++singSerial));
    }
    int singSerial;

    // 눈금: 끝남·지금 밝게, 정정 붉게, 남음 꺼진 회색.
    void RefreshTicks()
    {
        int done = 0;
        for (int i = 0; i < 14; i++)
        {
            int n = i + 1;
            int st = n < taskState.Length ? taskState[n] : 0;
            if (st != 0) done++;
            if (tickFill[i] == null) continue;
            bool now = st == 0 && n == screenTask;
            tickFill[i].color = st == 2 ? AlertColor : st == 1 ? FlowTuning.TickDoneColor : now ? TextColor : MaskColor;
        }
        if (countText != null) countText.text = ProgressText(screenTask > 0 ? screenTask : done);
    }

    // ---------- 예측 꼬리표 ----------
    // 세로 막대 · 글 한 줄(16) · 아래 선(사선으로 한 단 올랐다 내려와 점으로 끝남) · 상태(대기/일치/정정).
    // 글 과제: 문항이 뜰 때 예측을 빗금으로 가려 띄우고(대기), 제출하면 연다. 과제가 끝나면(ShowRecord) 일치/정정.
    // 맵 과제(1·4·6·8·11): 과제가 끝날 때 기록 글과 일치/정정을 띄운다. 9·14번(예측 없음)은 띄우지 않는다.
    class PredTagParts
    {
        public RectTransform Root;
        public CanvasGroup Group;
        public Image Bar;
        public Text Line1, Status;
        public RawImage Seal;
        public HudLine Path;
        public float Y;
        public bool Shown;
        public string Full;
    }
    PredTagParts predTag;

    void BuildPredTag(float y)
    {
        var p = new PredTagParts { Y = y };
        p.Root = NewRect("PredTag", screen);
        Stretch(p.Root);
        p.Group = p.Root.gameObject.AddComponent<CanvasGroup>();
        p.Group.alpha = 0f;
        p.Group.blocksRaycasts = false;
        p.Bar = MakeBox(p.Root, TextColor);
        Place(p.Bar.rectTransform, TagX, y, 2f, 32f);
        p.Line1 = MakeText(p.Root, "", SizeTag, TextColor, TextAnchor.MiddleLeft);
        p.Line1.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(p.Line1.rectTransform, TagX + 16f, y, TagMaxW, 32f);
        p.Seal = MakeHatch(p.Root, TagX + 16f, y + 10f, 120f, 12f);
        p.Seal.enabled = false;
        p.Path = MakeHudLine(p.Root, DimColor, 1f);
        p.Path.DotSize = 4f;
        p.Status = MakeText(p.Root, "", SizeTag, DimColor, TextAnchor.MiddleLeft);
        Place(p.Status.rectTransform, TagX + 16f, y + 44f, 200f, 20f);
        predTag = p;
    }

    void ShowPredTag(string line1, bool sealedText, string status, bool alert)
    {
        var p = predTag;
        if (p == null) return;
        p.Full = line1 ?? "";
        Ellipsize(p.Line1, p.Full, TagMaxW);
        float w = Mathf.Min(TagMaxW, Mathf.Ceil(p.Line1.preferredWidth));
        if (sealedText)
        {
            float sw = Mathf.Round(Mathf.Clamp(w * 0.8f, 96f, TagMaxW));
            Place(p.Seal.rectTransform, TagX + 16f, p.Y + 10f, sw, 12f);
            p.Seal.uvRect = new Rect(0f, 0f, sw / 12f, 1f);
            p.Seal.enabled = true;
            p.Line1.text = "";
            w = sw;
        }
        else p.Seal.enabled = false;
        LayoutTagPath(w);
        SetPredStatus(status, alert);
        if (!p.Shown)
        {
            p.Shown = true;
            StartCoroutine(FadeIn(p.Group, FlowTuning.TextInSec));
            DrawLine(p.Path);
        }
    }

    void LayoutTagPath(float textW)
    {
        var p = predTag;
        float y = p.Y;
        float end = Mathf.Clamp(TagX + 16f + textW + 24f, 380f, TagX + 16f + TagMaxW + 24f);
        float a = end - 108f;
        p.Path.SetPoints(new Vector2(TagX, y + 34f), new Vector2(a, y + 34f), new Vector2(a + 12f, y + 22f),
            new Vector2(end - 28f, y + 22f), new Vector2(end - 16f, y + 36f), new Vector2(end, y + 36f));
    }

    // 가린 예측을 연다.
    void UnsealPredTag()
    {
        var p = predTag;
        if (p == null || !p.Shown) return;
        p.Seal.enabled = false;
        Ellipsize(p.Line1, p.Full, TagMaxW);
        LayoutTagPath(Mathf.Min(TagMaxW, Mathf.Ceil(p.Line1.preferredWidth)));
    }

    void SetPredStatus(string status, bool alert)
    {
        if (predTag == null) return;
        predTag.Status.text = status ?? "";
        predTag.Status.color = alert ? AlertColor : status == "대기" ? DimColor : TextColor;
    }

    static bool TagOnRecord(int task) => task != 9 && task != 14;

    // ---------- 심사관(원형 표식과 말) ----------
    void BuildEmblem()
    {
        var gl = NewRect("EmblemGlow", screen);
        PlaceCenter(gl, EmblemCX, EmblemCY, 192f, 192f);
        emblemGlow = gl.gameObject.AddComponent<RawImage>();
        emblemGlow.texture = RadialTexture();
        emblemGlow.color = Clear(Color.white, 0f);
        emblemGlow.raycastTarget = false;

        var rt = NewRect("Emblem", screen);
        PlaceCenter(rt, EmblemCX, EmblemCY, EmblemSize, EmblemSize);
        emblem = rt.gameObject.AddComponent<Image>();
        emblem.sprite = EmblemSprite();
        emblem.preserveAspect = true;
        emblem.raycastTarget = false;
        emblem.color = Clear(Color.white, 0f);
        emblem.enabled = emblem.sprite != null;
        emblemLit = 0f;
    }

    // 쉴 때는 숨 쉬듯 밝기가 오가고, 글자가 찍히는 동안 밝아져 맥동한다(크기는 그대로).
    void UpdateEmblem()
    {
        if (emblem == null || emblemLit < 0f) return;
        float now = Time.unscaledTime;
        bool talking = now - lastCharAt < 0.15f;
        float breath = 0.5f + 0.5f * Mathf.Sin(now * Mathf.PI * 2f / Mathf.Max(0.1f, FlowTuning.EmblemBreathSec));
        float target = talking
            ? FlowTuning.EmblemTalk * (0.88f + 0.12f * Mathf.PerlinNoise(now * 6f, 0.3f))
            : Mathf.Lerp(FlowTuning.EmblemIdleLow, FlowTuning.EmblemIdleHigh, breath);
        emblemLit = Mathf.Lerp(emblemLit, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * (talking ? 14f : 4f)));
        emblem.color = Clear(Color.white, emblemLit);
        if (emblemGlow != null)
            emblemGlow.color = Clear(Color.white, FlowTuning.EmblemGlowAlpha * Mathf.InverseLerp(0.3f, 1f, emblemLit));
    }

    void BuildSpeech(SpeechAt at)
    {
        speechAt = at;
        if (at == SpeechAt.Center)
        {
            subtitle = MakeText(screen, "", SizeSubtitle, TextColor, TextAnchor.MiddleCenter);
            Place(subtitle.rectTransform, QX, SpeechY, QW, SpeechH);
        }
        else if (at == SpeechAt.Bottom)
        {
            subtitle = MakeText(screen, "", SizeSubtitle, TextColor, TextAnchor.MiddleLeft);
            Place(subtitle.rectTransform, SpeechBX, SpeechBY, SpeechBW, SpeechBH);
            var l = MakeHudLine(screen, FlowTuning.RuleColor, 1f, new Vector2(BoxX + 88f, SpeechBLineY), new Vector2(BoxX + BoxW, SpeechBLineY));
            var b = MakeHudLine(screen, TextColor, 2f, new Vector2(BoxX, SpeechBLineY - 1f), new Vector2(BoxX + 88f, SpeechBLineY - 1f));
            DrawLine(b);
            DrawLine(l, 0.06f);
        }
        if (subtitle != null)
        {
            subtitle.resizeTextForBestFit = true;
            subtitle.resizeTextMinSize = 16;
            subtitle.resizeTextMaxSize = SizeSubtitle;
            subtitle.verticalOverflow = VerticalWrapMode.Truncate;
        }
    }

    // ---------- 가운데 긴 선 ----------
    void BuildLongLine()
    {
        hasLongLine = true;
        float y = longLineY;
        var l = MakeHudLine(screen, FlowTuning.RuleColor, 1f, new Vector2(LineX0, y), new Vector2(704f, y),
            new Vector2(716f, y - 12f), new Vector2(1208f, y - 12f), new Vector2(1220f, y), new Vector2(LineX1, y));
        var b = MakeHudLine(screen, TextColor, 2f, new Vector2(LineX0, y - 1f), new Vector2(LineX0 + 88f, y - 1f));
        DrawLine(b);
        DrawLine(l, 0.04f);
        longLines.Add(l);
        longLines.Add(b);
    }

    // 긴 선은 어떤 버튼의 사각형 안도 지나가지 않는다. 선 높이(솟은 부분 포함)에 걸친 버튼마다 좌우 8씩 넓힌
    // x 구간에서 선을 끊는다. 구간 사이가 80보다 좁으면 하나로 잇는다(버튼 둘 사이에 짧은 조각이 남지 않게).
    static readonly Vector3[] btnCorners = new Vector3[4];
    readonly List<Vector2> lineGaps = new List<Vector2>();
    void UpdateLineGaps()
    {
        if (longLines.Count == 0 || screen == null) return;
        lineGaps.Clear();
        float top = longLineY - 14f, bottom = longLineY + 2f;
        foreach (var sk in skins)
        {
            if (sk.B == null || !sk.B.gameObject.activeInHierarchy) continue;
            if (!sk.B.transform.IsChildOf(screen)) continue;
            ((RectTransform)sk.B.transform).GetWorldCorners(btnCorners);
            Vector3 a = screen.InverseTransformPoint(btnCorners[0]), c = screen.InverseTransformPoint(btnCorners[2]);
            float yTop = StageH * 0.5f - c.y, yBot = StageH * 0.5f - a.y;
            if (yBot < top || yTop > bottom) continue;
            lineGaps.Add(new Vector2(Mathf.Round(a.x + StageW * 0.5f) - 8f, Mathf.Round(c.x + StageW * 0.5f) + 8f));
        }
        lineGaps.Sort((p, q) => p.x.CompareTo(q.x));
        for (int i = lineGaps.Count - 1; i > 0; i--)
        {
            if (lineGaps[i].x - lineGaps[i - 1].y < 80f)
            {
                lineGaps[i - 1] = new Vector2(lineGaps[i - 1].x, Mathf.Max(lineGaps[i - 1].y, lineGaps[i].y));
                lineGaps.RemoveAt(i);
            }
        }
        foreach (var l in longLines) if (l != null) l.SetGaps(lineGaps);
    }

    // ---------- 맨 아래 줄 ----------
    // 단말 번호: 01 = 과제 1~3, 02 = 5, 03 = 7, 04 = 9·10, 05 = 12·13. 그 밖(판정)은 번호 없이.
    void BuildFoot2(int task)
    {
        int term = task <= 3 ? 1 : task == 5 ? 2 : task == 7 ? 3 : task == 9 || task == 10 ? 4 : task == 12 || task == 13 ? 5 : 0;
        string left = "B4 · 출입 심사 구역" + (term > 0 && task > 0 ? " · 단말 " + term.ToString("00") : "");
        var l = MakeText(screen, left, SizeTag, FaintColor, TextAnchor.MiddleLeft, TextRole.Mono);
        Place(l.rectTransform, PadX, Foot2Y, 900f, 20f);
        var r = MakeText(screen, "개체 미분류", SizeTag, FaintColor, TextAnchor.MiddleRight, TextRole.Mono);
        Place(r.rectTransform, Right - 900f, Foot2Y, 900f, 20f);
    }

    // ---------- 왼쪽 위 안내 칸(3D 위) ----------
    // x 80, y 192, 폭 480. 꼬리표 "문항 NN"과 밑줄, 그 아래 글 줄들. 뒤에 3D가 비쳐도 읽히게 반투명 판.
    RectTransform BuildCond(int task)
    {
        var p = NewRect("Cond", screen);
        Place(p, CondX, CondY, CondW, 48f);
        var plateRt = NewRect("Plate", p);
        Stretch(plateRt);
        plateRt.offsetMin = new Vector2(-16f, -12f);
        plateRt.offsetMax = new Vector2(16f, 12f);
        var plate = plateRt.gameObject.AddComponent<HudFrame>();
        plate.raycastTarget = false;
        plate.FillColor = Clear(Color.black, 0.8f); // 선형 합성: 0.8이어야 sRGB로 절반쯤 어두워진다
        plate.EdgeColor = MaskColor;
        plate.SetCut(0f, 12f, 0f, 0f);
        var lab = MakeText(p, MonoNo("문항 ", task), SizeTag, FaintColor, TextAnchor.MiddleLeft, TextRole.Mono);
        Place(lab.rectTransform, 0f, 0f, 300f, 20f);
        var l = MakeHudLine(p, FlowTuning.RuleColor, 1f, new Vector2(80f, 28f), new Vector2(CondW, 28f));
        var b = MakeHudLine(p, TextColor, 2f, new Vector2(0f, 27f), new Vector2(80f, 27f));
        DrawLine(b);
        DrawLine(l, 0.04f);
        return p;
    }

    // 안내 칸 높이를 안의 글에 맞춘다(위 40 + 글 + 아래 8).
    static void FitCond(RectTransform cond, params Text[] lines)
    {
        if (cond == null) return;
        float y = 40f;
        foreach (var t in lines)
        {
            if (t == null) continue;
            Place(t.rectTransform, 0f, y, CondW, 40f); // 폭을 먼저 정해야 줄 높이를 잴 수 있다
            float h = string.IsNullOrEmpty(t.text) ? 0f : Mathf.Ceil(Mathf.Max(40f, t.preferredHeight));
            Place(t.rectTransform, 0f, y, CondW, Mathf.Max(1f, h));
            y += h;
        }
        cond.sizeDelta = new Vector2(CondW, y + 8f);
    }

    // ---------- RACK(12~14번) ----------
    void BuildRack(int task, bool over)
    {
        var lab = MakeText(screen, MonoNo("RACK ", task), SizeTag, FaintColor, TextAnchor.MiddleLeft, TextRole.Mono);
        Place(lab.rectTransform, RackX, RackY, 200f, 20f);
        var l = MakeHudLine(screen, FlowTuning.RuleColor, 1f, new Vector2(RackX + 80f, RackY + 28f), new Vector2(RackX + RackW, RackY + 28f));
        var b = MakeHudLine(screen, TextColor, 2f, new Vector2(RackX, RackY + 27f), new Vector2(RackX + 80f, RackY + 27f));
        DrawLine(b);
        DrawLine(l, 0.04f);
        var slot = NewRect("RackSlot", screen);
        Place(slot, RackX, RackY + 40f, RackW, RackH);
        if (over)
        {
            var g = slot.gameObject.AddComponent<CanvasGroup>();
            g.alpha = FlowTuning.Rack14Alpha + 0.25f;
            g.interactable = false;
            g.blocksRaycasts = false;
        }
        RackSlot = slot;
    }

    // ---------- 기록(판정 화면) ----------
    // 14줄. 번호(16) · 기록 글(16, 넘치면 말줄임) · 상태 네모(끝남 회색, 정정 붉음). 줄 사이 옅은 선.
    // 기록 글은 ShowRecord의 문자열에서 앞의 "기록 NN · "만 뗀 것. 과제 중에는 기록부를 두지 않는다(힌트가 되지 않게).
    // 판정 화면에서는 빗금으로 덮인 채 시작해 위에서부터 한 줄씩 열린다.
    const float LedgerReadSec = 3f;
    const float LedgerRevealStep = 0.08f;
    int lastMarkedTask;          // 마지막으로 끝난 과제
    float lastMarkedAt = -100f;
    bool ledgerReveal;           // 판정 화면: 봉인을 푼다
    float ledgerRevealAt;
    const float LedgerRowH = 44f;
    const int LedgerFont = 24;

    void BuildLedger(float x, float y, float w)
    {
        var p = NewRect("Ledger", screen);
        Place(p, x, y, w, 40f + 14f * LedgerRowH);
        var head = MakeText(p, TagOf(Script.RecordLabel), SizeTag, FaintColor, TextAnchor.MiddleLeft, TextRole.Mono);
        Place(head.rectTransform, 0f, 0f, 200f, 20f);
        ledgerCount = MakeText(p, "", SizeTag, FaintColor, TextAnchor.MiddleRight, TextRole.Mono);
        Place(ledgerCount.rectTransform, w - 200f, 0f, 200f, 20f);
        var l = MakeHudLine(p, FlowTuning.RuleColor, 1f, new Vector2(80f, 28f), new Vector2(w, 28f));
        var b = MakeHudLine(p, TextColor, 2f, new Vector2(0f, 27f), new Vector2(80f, 27f));
        DrawLine(b);
        DrawLine(l, 0.04f);
        float top = 40f;
        for (int i = 0; i < 14; i++)
        {
            float ry = top + i * LedgerRowH;
            var r = new LedgerRow();
            r.No = MakeText(p, (i + 1).ToString("00"), LedgerFont, FaintColor, TextAnchor.MiddleLeft, TextRole.Mono);
            Place(r.No.rectTransform, 0f, ry, 48f, LedgerRowH);
            r.Body = MakeText(p, "", LedgerFont, DimColor, TextAnchor.MiddleLeft);
            r.Body.horizontalOverflow = HorizontalWrapMode.Overflow;
            Place(r.Body.rectTransform, 56f, ry, w - 56f - 32f, LedgerRowH);
            var sealRt = NewRect("Seal", p);
            Place(sealRt, 56f, Mathf.Round(ry + LedgerRowH * 0.5f - 6f), 0f, 12f);
            r.Seal = sealRt.gameObject.AddComponent<RawImage>();
            r.Seal.texture = HatchTexture();
            r.Seal.color = MaskColor;
            r.Seal.raycastTarget = false;
            r.Fill = MakeBox(p, MaskColor);
            Place(r.Fill.rectTransform, w - 12f, Mathf.Round(ry + LedgerRowH * 0.5f - 4f), 8f, 8f);
            if (i < 13) Line(p, 0f, ry + LedgerRowH - LineW, w, true, Line2Color);
            ledgerRows[i] = r;
        }
        ledgerShown = true;
        ledgerReveal = screenTask == 0; // 판정 화면(과제 밖)에서만 푼다
        ledgerRevealAt = Time.unscaledTime + 0.4f;
        RefreshLedger();
    }

    void RefreshLedger()
    {
        if (!ledgerShown) return;
        int done = 0;
        for (int i = 0; i < 14; i++)
        {
            int n = i + 1;
            int st = taskState[n];
            if (st != 0) done++;
            var r = ledgerRows[i];
            if (r == null || r.Body == null) continue;
            string text = StripRecordPrefix(taskRecord[n]);
            float maxW = r.Body.rectTransform.rect.width;
            r.Body.text = text;
            r.SealW = string.IsNullOrEmpty(text) ? 0f
                : Mathf.Round(Mathf.Clamp(r.Body.preferredWidth, 120f, maxW * 0.7f));
            Ellipsize(r.Body, text, maxW);
            r.BodyColor = st == 2 ? TextColor : DimColor;
            PaintSeal(r, n, true);
            r.Fill.color = st == 2 ? AlertColor : st == 1 ? DimColor : MaskColor;
        }
        if (ledgerCount != null) ledgerCount.text = ProgressText(done);
    }

    static string StripRecordPrefix(string body)
    {
        if (string.IsNullOrEmpty(body)) return "";
        if (!body.StartsWith("기록 ", StringComparison.Ordinal)) return body;
        int i = body.IndexOf(" · ", StringComparison.Ordinal);
        return i >= 0 ? body.Substring(i + 3) : body;
    }

    // 폭을 넘으면 끝을 잘라 "…"를 붙인다.
    static void Ellipsize(Text t, string s, float maxW)
    {
        t.text = s ?? "";
        if (string.IsNullOrEmpty(s) || maxW <= 0f || t.preferredWidth <= maxW) return;
        int n = s.Length;
        while (n > 1)
        {
            n--;
            t.text = s.Substring(0, n).TrimEnd() + "…";
            if (t.preferredWidth <= maxW) return;
        }
    }

    // n번 줄이 지금 봉인돼야 하는가(1) 읽혀야 하는가(0).
    float SealTarget(int n)
    {
        if (taskState[n] == 0) return 0f; // 아직 빈 줄
        if (ledgerReveal) return Time.unscaledTime >= ledgerRevealAt + (n - 1) * LedgerRevealStep ? 0f : 1f;
        if (n != lastMarkedTask) return 1f;
        return screenTask == n || Time.unscaledTime < lastMarkedAt + LedgerReadSec ? 0f : 1f;
    }

    // 봉인 정도에 따라 글 알파와 빗금 띠 길이를 칠한다. instant면 목표 값으로 바로(처음 그릴 때).
    void PaintSeal(LedgerRow r, int n, bool instant)
    {
        if (r == null || r.Body == null || r.Seal == null) return;
        float target = SealTarget(n);
        // 판정 화면은 모두 덮인 채 시작해 차례로 열린다.
        if (instant && r.SealK < 0f) r.SealK = ledgerReveal && taskState[n] != 0 ? 1f : target;
        else if (!instant) r.SealK = Mathf.Lerp(r.SealK, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 9f));
        if (Mathf.Abs(r.SealK - target) < 0.002f) r.SealK = target;
        float k = Mathf.Clamp01(r.SealK);
        var c = r.BodyColor;
        c.a *= Mathf.Clamp01(1f - k * 1.6f); // 글이 먼저 사라지고
        r.Body.color = c;
        float w = Mathf.Round(r.SealW * EaseOutCubic(k)); // 띠가 감속하며 덮인다
        var rt = r.Seal.rectTransform;
        rt.sizeDelta = new Vector2(w, rt.sizeDelta.y);
        r.Seal.uvRect = new Rect(0f, 0f, Mathf.Max(0.01f, w / 12f), rt.sizeDelta.y / 12f);
        r.Seal.enabled = w >= 1f;
    }

    void UpdateLedgerSeals()
    {
        if (!ledgerShown) return;
        for (int i = 0; i < 14; i++) PaintSeal(ledgerRows[i], i + 1, false);
    }

    // 과제 하나가 끝났다(ShowRecord). 정정이면 붉은 눈금, 예측 꼬리표는 정정.
    void MarkTask(int task, string body, bool corrected)
    {
        if (task < 1 || task >= taskState.Length) return;
        taskState[task] = corrected ? 2 : 1;
        taskRecord[task] = body;
        lastMarkedTask = task;
        lastMarkedAt = Time.unscaledTime;
        RefreshTicks();
        RefreshLedger();
        if (predTag != null && TagOnRecord(task))
        {
            if (!predTag.Shown) ShowPredTag(StripRecordPrefix(body), false, "", false);
            SetPredStatus(corrected ? "정정" : "일치", corrected);
        }
    }

    // ---------- 여백 덮기 ----------
    // 캔버스가 Expand라 화면 비율이 16:9가 아니면 stage(1920x1080) 밖에 여백이 생긴다.
    // 등록한 사각형은 지정한 변을 그 여백 끝까지 늘린다(매 프레임 맞춘다).
    class BleedItem
    {
        public RectTransform Rt;
        public Vector2 Min, Max;
        public bool L, R, T, B;
        public Vector2 Applied = new Vector2(-1f, -1f); // 마지막으로 늘린 여백(같으면 다시 쓰지 않는다)
    }
    readonly List<BleedItem> bleeds = new List<BleedItem>();

    void Bleed(RectTransform rt, bool l, bool r, bool t, bool b)
    {
        if (rt == null) return;
        var item = new BleedItem { Rt = rt, Min = rt.offsetMin, Max = rt.offsetMax, L = l, R = r, T = t, B = b };
        bleeds.Add(item);
        ApplyBleed(item, BleedExtra());
    }

    Vector2 BleedExtra()
    {
        if (canvasRect == null) return Vector2.zero;
        var s = canvasRect.rect.size;
        return new Vector2(Mathf.Max(0f, (s.x - StageW) * 0.5f), Mathf.Max(0f, (s.y - StageH) * 0.5f));
    }

    static void ApplyBleed(BleedItem it, Vector2 ex)
    {
        if (it.Applied == ex) return;
        it.Applied = ex;
        it.Rt.offsetMin = new Vector2(it.Min.x - (it.L ? ex.x : 0f), it.Min.y - (it.B ? ex.y : 0f));
        it.Rt.offsetMax = new Vector2(it.Max.x + (it.R ? ex.x : 0f), it.Max.y + (it.T ? ex.y : 0f));
    }

    void UpdateBleeds()
    {
        if (bleeds.Count == 0) return;
        var ex = BleedExtra();
        for (int i = bleeds.Count - 1; i >= 0; i--)
        {
            var it = bleeds[i];
            if (it.Rt == null) { bleeds.RemoveAt(i); continue; }
            ApplyBleed(it, ex);
        }
    }

    // ---------- 텍스처(코드로 만든다) ----------
    static Texture2D hatchTex, gradTex, radialTex;
    static Sprite emblemSprite;
    static bool emblemTried;

    static Texture2D NewTex(string name, int w, int h, TextureWrapMode wrap, FilterMode filter)
    {
        return new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            name = name, wrapMode = wrap, filterMode = filter, hideFlags = HideFlags.DontSave,
        };
    }

    // 12x12: 135도 빗금, 6픽셀 칠하고 6픽셀 비운다. 반복해서 깐다.
    static Texture2D HatchTexture()
    {
        if (hatchTex != null) return hatchTex;
        const int n = 12;
        var t = NewTex("Hatch", n, n, TextureWrapMode.Repeat, FilterMode.Bilinear);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                t.SetPixel(x, y, new Color(1f, 1f, 1f, ((x + y) % n) < n / 2 ? 1f : 0f));
        t.Apply(false, false);
        hatchTex = t;
        return t;
    }

    // 세로 그라데이션: 아래 0 → 위 1(감속 곡선).
    static Texture2D GradientTexture()
    {
        if (gradTex != null) return gradTex;
        const int n = 64;
        var t = NewTex("Gradient", 1, n, TextureWrapMode.Clamp, FilterMode.Bilinear);
        for (int y = 0; y < n; y++) t.SetPixel(0, y, new Color(1f, 1f, 1f, EaseInOutCubic(y / (n - 1f))));
        t.Apply(false, false);
        gradTex = t;
        return t;
    }

    // 가운데가 밝고 가장자리로 사라지는 원(표식 뒤 빛, 붉은 점 빛).
    static Texture2D RadialTexture()
    {
        if (radialTex != null) return radialTex;
        const int n = 64;
        var t = NewTex("Radial", n, n, TextureWrapMode.Clamp, FilterMode.Bilinear);
        float c = (n - 1) * 0.5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Clamp01(Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c);
                float a = 1f - d;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        t.Apply(false, false);
        radialTex = t;
        return t;
    }

    // 원형 표식(Resources/UI/emblem, 흰색에 알파가 밝기). 없으면 null(표식 없이 말만).
    static Sprite EmblemSprite()
    {
        if (emblemSprite != null || emblemTried) return emblemSprite;
        emblemTried = true;
        var tex = Resources.Load<Texture2D>("UI/emblem");
        if (tex == null)
        {
            Debug.LogWarning("[GameFlow] Resources/UI/emblem 그림이 없어 심사관 표식 없이 띄웁니다.");
            return null;
        }
        emblemSprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        emblemSprite.name = "Emblem";
        return emblemSprite;
    }

    RawImage MakeHatch(Transform parent, float x, float y, float w, float h)
    {
        var rt = NewRect("Seal", parent);
        Place(rt, x, y, w, h);
        var img = rt.gameObject.AddComponent<RawImage>();
        img.texture = HatchTexture();
        img.color = MaskColor;
        img.uvRect = new Rect(0f, 0f, w / 12f, h / 12f);
        img.raycastTarget = false;
        return img;
    }

    // ---------- 자막 ----------
    // 심사관 한 줄을 찍고 읽을 시간만큼 기다린다.
    IEnumerator Say(string line)
    {
        if (subtitle == null || string.IsNullOrEmpty(line)) yield break;
        StopTyping();
        ReleaseHeldRecord();
        TintSubtitleFor(line);
        subtitle.text = "";
        LineSound(line);
        for (int i = 1; i <= line.Length; i++)
        {
            subtitle.text = line.Substring(0, i);
            lastCharAt = Time.unscaledTime;
            CharSound();
            yield return new WaitForSeconds(GameConfig.TypeCharSec);
        }
        yield return new WaitForSeconds(HoldFor(line));
    }

    // 심사관 대사 소리(AudioDirector). 뉴스·안내문 글에는 부르지 않는다.
    static void LineSound(string line)
    {
        try { AudioDirector.LineStarted?.Invoke(line); }
        catch (Exception e) { Debug.LogException(e); }
    }

    static void CharSound()
    {
        try { AudioDirector.CharTyped?.Invoke(); }
        catch (Exception e) { Debug.LogException(e); }
    }

    // "정정했습니다."가 든 줄은 자막을 붉은 기로 찍고, 다 찍힌 뒤 잠깐 두었다가 본문색으로 돌린다.
    static readonly string CorrectionWord = FirstSentence(Script.Corrected);
    int tintSerial;

    static string FirstSentence(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        int i = s.IndexOf('.');
        return i >= 0 ? s.Substring(0, i + 1) : s;
    }

    void TintSubtitleFor(string line)
    {
        tintSerial++;
        if (subtitle == null) return;
        subtitle.color = TextColor;
        if (string.IsNullOrEmpty(line) || string.IsNullOrEmpty(CorrectionWord)) return;
        if (line.IndexOf(CorrectionWord, StringComparison.Ordinal) < 0) return;
        float hold = line.Length * GameConfig.TypeCharSec + FlowTuning.AlertHoldSec;
        StartCoroutine(TintText(subtitle, tintSerial, hold));
    }

    IEnumerator TintText(Text t, int serial, float hold)
    {
        float t0 = Time.unscaledTime;
        float fade = Mathf.Max(0.01f, FlowTuning.AlertFadeSec);
        while (t != null && serial == tintSerial)
        {
            float e = Time.unscaledTime - t0;
            if (e >= hold + fade)
            {
                t.color = TextColor;
                yield break;
            }
            t.color = Color.Lerp(AlertColor, TextColor, e <= hold ? 0f : EaseInOutCubic((e - hold) / fade));
            yield return null;
        }
    }

    // 이어받아 띄운 앞 과제 기록 줄을 지운다. 뜬 지 RecordMinVisibleSec이 안 됐으면 그때 지운다.
    void ReleaseHeldRecord()
    {
        if (heldSerial < 0) return;
        int serial = heldSerial;
        heldSerial = -1;
        float clearAt = heldShownAt + FlowTuning.RecordMinVisibleSec;
        if (Time.unscaledTime >= clearAt)
        {
            if (serial == recordSerial) SetRecordRaw("");
        }
        else StartCoroutine(ClearRecordAt(recordLine, serial, clearAt));
    }

    IEnumerator ClearRecordAt(Text line, int serial, float at)
    {
        while (Time.unscaledTime < at) yield return null;
        if (line != null && line == recordLine && serial == recordSerial) SetRecordRaw("");
    }

    // 기록 줄(오른쪽 위, 고정폭 16): 과제 끝 기록 문자열. 특이점 수는 그 위에, 늘었으면 붉은 기로.
    void SetRecordLine(string body, int anomalies, bool flash = false)
    {
        recordSerial++;
        if (recordLine != null) recordLine.text = body;
        if (singNum != null && (flash || singNum.text != anomalies.ToString())) SetSing(anomalies, flash);
    }

    // 기록 줄 자리에 글 한 줄만(정정 중 표시 등).
    void SetRecordRaw(string text)
    {
        recordSerial++;
        if (recordLine != null) recordLine.text = text;
    }

    IEnumerator FlashCount(Text t, int serial)
    {
        float t0 = Time.unscaledTime;
        float hold = FlowTuning.RecordCountFlashHoldSec, fade = Mathf.Max(0.01f, FlowTuning.RecordCountFlashFadeSec);
        while (t != null && serial == singSerial)
        {
            float e = Time.unscaledTime - t0;
            if (e >= hold + fade)
            {
                t.color = TextColor;
                yield break;
            }
            t.color = Color.Lerp(AlertColor, TextColor, e <= hold ? 0f : EaseInOutCubic((e - hold) / fade));
            yield return null;
        }
    }

    IEnumerator Say(params string[] lines)
    {
        if (lines == null) yield break;
        foreach (var l in lines) yield return Say(l);
    }

    static float HoldFor(string line) => Mathf.Clamp(0.6f + (line ?? "").Length * 0.045f, 1.2f, 3.2f);

    // 기다리지 않고 자막만 바꾼다(행동을 받는 중에 나오는 안내 줄).
    void SayNow(string line)
    {
        if (subtitle == null) return;
        StopTyping();
        ReleaseHeldRecord();
        TintSubtitleFor(line);
        LineSound(line);
        typing = StartCoroutine(TypeText(subtitle, line));
    }

    // 과제 끝 기록 줄. 특이점 수, 진행 눈금, 예측 꼬리표의 일치/정정도 함께 바뀐다.
    // quick: 예측대로 한 과제(정정하지 않는 한 곳 포함)는 짧게 두고 바로 넘어간다. 기록 줄 자체는 다음 과제 화면이
    // 이어받아 첫 대사가 나올 때까지(최소 RecordMinVisibleSec) 남는다.
    IEnumerator ShowRecord(string body, bool quick = false)
    {
        bool corrected = ledger.Anomalies > anomaliesAtScreen;
        SetRecordLine(body, ledger.Anomalies, corrected);
        MarkTask(CurrentTask, body, corrected);
        carriedRecord = body;
        carriedCount = ledger.Anomalies;
        carriedShownAt = Time.unscaledTime;
        yield return new WaitForSeconds(quick ? FlowTuning.FollowRecordHoldSec : GameConfig.RecordLineHoldSec);
    }

    // 예측과 다르게 했을 때 반응 줄 전에 멈춘다. 기록 줄 자리에 "장부 정정 중"이 점 세 개까지 늘어난다.
    IEnumerator CorrectionPause()
    {
        float t0 = Time.unscaledTime;
        float dur = FlowTuning.CorrectionPauseSec;
        int shown = -1;
        while (Time.unscaledTime - t0 < dur)
        {
            int dots = Mathf.Min(3, Mathf.FloorToInt((Time.unscaledTime - t0) / FlowTuning.CorrectionDotSec));
            if (dots != shown)
            {
                shown = dots;
                SetRecordRaw(FlowTuning.CorrectingLabel + new string('.', dots));
            }
            yield return null;
        }
        SetRecordRaw("");
    }

    IEnumerator TypeText(Text t, string s, float perChar = -1f)
    {
        if (perChar <= 0f) perChar = GameConfig.TypeCharSec;
        t.text = "";
        if (string.IsNullOrEmpty(s)) yield break;
        for (int i = 1; i <= s.Length; i++)
        {
            if (t == null) yield break;
            t.text = s.Substring(0, i);
            if (t == subtitle) lastCharAt = Time.unscaledTime;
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

    // 숫자 표기: 정수 초(버림), 11번만 소수 첫째 자리(버림).
    static string Sec(float s) => Mathf.FloorToInt(Mathf.Max(0f, s)).ToString();
    static string Sec1(float s)
    {
        float v = Mathf.Floor(Mathf.Max(0f, s) * 10f) / 10f;
        return v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
    }

    // ---------- UI 만들기 ----------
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

    // 부모 왼쪽 위에서 (x, y)만큼 떨어진 곳에 w×h. y는 아래로 갈수록 커진다.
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

    // ---------- 글꼴 ----------
    // 본편 글꼴은 Resources/Fonts/NeoDunggeunmoPro-Regular(픽셀 글꼴) 하나. 없으면 UiFonts의 역할 글꼴(IBM Plex 등)로 대신한다.
    // 고르는 곳은 여기 한곳. 한글 누락 글자의 대체 목록은 Editor/FontSetup이 임포트 설정에 넣는다.
    const string HudFontPath = "Fonts/NeoDunggeunmoPro-Regular";
    static Font hudFont;
    static bool hudFontTried;

    public static Font HudFont
    {
        get
        {
            if (hudFont != null) return hudFont;
            if (hudFontTried) return null;
            hudFontTried = true;
            hudFont = Resources.Load<Font>(HudFontPath);
            if (hudFont == null)
            {
                Debug.LogWarning("[GameFlow] Resources/" + HudFontPath + " 글꼴이 없어 IBM Plex 글꼴로 대신합니다.");
                return null;
            }
            // 픽셀 글꼴은 글자 텍스처를 보간하지 않아야 또렷하다. 글자 텍스처가 다시 만들어질 때마다 맞춘다.
            Font.textureRebuilt += OnFontTexture;
            OnFontTexture(hudFont);
            return hudFont;
        }
    }

    static void OnFontTexture(Font f)
    {
        if (f == null || f != hudFont || f.material == null || f.material.mainTexture == null) return;
        f.material.mainTexture.filterMode = FilterMode.Point;
    }

    Font FontFor(TextRole role)
    {
        if (role == TextRole.Display)
        {
            var d = UiFonts.BodyBold;
            return d != null ? d : font;
        }
        var hud = HudFont;
        if (hud != null) return hud;
        Font f;
        switch (role)
        {
            case TextRole.Bold: f = UiFonts.BodyBold; break;
            case TextRole.Mono: f = UiFonts.Mono; break;
            case TextRole.Serif: f = UiFonts.Serif; break;
            default: f = UiFonts.Body; break;
        }
        if (f == null) f = font;
        if (f == null) f = UiFonts.Body;
        return f;
    }

    Text MakeText(Transform parent, string s, int size, Color c, TextAnchor align, TextRole role = TextRole.Body)
    {
        var rt = NewRect("Text", parent);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = FontFor(role);
        t.fontSize = size;
        t.fontStyle = FontStyle.Normal; // 굵기는 글꼴로. 가짜 굵기를 쓰지 않는다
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

    // 칸 꼬리표(성명, 서명, 대조 등): 16, 아주 흐림.
    Text MakeLab(Transform parent, string s, float x, float y, float w = 200f)
    {
        var t = MakeText(parent, s, SizeTag, FaintColor, TextAnchor.MiddleLeft, TextRole.Mono);
        Place(t.rectTransform, x, y, w, 20f);
        return t;
    }

    // "예측: " → "예측". 꼬리표는 칸으로 나뉘므로 쌍점을 뗀다.
    static string TagOf(string label) => (label ?? "").Trim().TrimEnd(':').Trim();

    Image MakeBox(Transform parent, Color c)
    {
        var rt = NewRect("Box", parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        return img;
    }

    // 가는 선 하나(가로면 높이, 세로면 폭이 LineW). 좌표는 픽셀 격자에 맞춰 반올림.
    Image Line(Transform parent, float x, float y, float len, bool horizontal, Color? color = null)
    {
        var img = MakeBox(parent, color ?? MaskColor);
        img.name = "Line";
        float w = LineW;
        if (horizontal) Place(img.rectTransform, Mathf.Round(x), Mathf.Round(y), Mathf.Round(len), w);
        else Place(img.rectTransform, Mathf.Round(x), Mathf.Round(y), w, Mathf.Round(len));
        return img;
    }

    // HUD 틀 칸: 바탕과 1px 테두리, 오른쪽 위 모서리를 깎는다.
    HudFrame MakeFrame(Transform parent, float x, float y, float w, float h, Color fill, Color edge, float cutTopRight = 14f,
        float cutBottomLeft = 0f)
    {
        var rt = NewRect("Frame", parent);
        Place(rt, x, y, w, h);
        var f = rt.gameObject.AddComponent<HudFrame>();
        f.raycastTarget = false;
        f.FillColor = fill;
        f.EdgeColor = edge;
        f.EdgeWidth = LineW;
        f.SetCut(0f, cutTopRight, 0f, cutBottomLeft);
        return f;
    }

    // 판(뉴스 방송 표시처럼 HUD가 아닌 화면용). 1px 테두리 사각형.
    RectTransform BuildPanel(string name, Transform parent, float x, float y, float w, float h, Color bg)
    {
        var p = NewRect(name, parent);
        Place(p, x, y, w, h);
        var img = p.gameObject.AddComponent<Image>();
        img.color = bg;
        img.raycastTarget = false;
        AddFrame(p, MaskColor, LineW, "Border");
        return p;
    }

    // ---------- 버튼 ----------
    // 모서리를 깎은 HUD 틀(HudFrame). 색은 Selectable의 색칠을 끄고 UpdateSkins가 매 프레임 칠한다.
    //  Arrow    : ">>"(넘어가기). 남색 채움, 밝은 테두리, 오른쪽 위 모서리 깎임. 하는 일은 버튼 왼쪽 선 위 작은 글씨로.
    //  Choice   : 글자가 곧 선택인 버튼(예/아니오, 문, 서명). 어두운 바탕·흐린 테두리, 올리거나 고르면 남색으로 채워진다.
    //  Secondary: 부 버튼(지우고 다시, 삭제). 테두리만. 올리면 밝아진다.
    //  Field    : 1번 성명 칸. 입력 상자 모양.
    enum ButtonLook { Choice, Secondary, Field, Arrow }

    class Skin
    {
        public Button B;
        public HudFrame Frame;
        public Text Label;
        public ButtonLook Look;
        public float Born;
        public bool Over, Down, Chosen;
        public float Hover, Press, ChosenK;
    }
    readonly List<Skin> skins = new List<Skin>();

    Button MakeButton(Transform parent, string label, int size, Action onClick, ButtonLook look = ButtonLook.Choice)
    {
        var rt = NewRect("Button", parent);
        var frame = rt.gameObject.AddComponent<HudFrame>(); // 채움. 알파 0이어도 누름은 받는다
        frame.EdgeWidth = look == ButtonLook.Arrow ? 1f : LineW;
        switch (look)
        {
            case ButtonLook.Arrow: frame.SetCut(0f, 14f, 0f, 0f); break;
            case ButtonLook.Choice: frame.SetCut(0f, 12f, 0f, 0f); break;
            case ButtonLook.Secondary: frame.SetCut(0f, 8f, 0f, 0f); break;
            default: frame.SetCut(0f, 0f, 0f, 12f); break;
        }
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = frame;
        b.transition = Selectable.Transition.None;
        b.navigation = new Navigation { mode = Navigation.Mode.None };

        var t = MakeText(rt, label, size, FaintColor, look == ButtonLook.Field ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter,
            look == ButtonLook.Choice || look == ButtonLook.Arrow ? TextRole.Bold : TextRole.Body);
        Stretch(t.rectTransform);
        if (look == ButtonLook.Field) t.rectTransform.offsetMin = new Vector2(24f, 0f);

        var skin = new Skin { B = b, Frame = frame, Label = t, Look = look, Born = Time.unscaledTime };
        skins.Add(skin);
        AddPointerEvent(rt.gameObject, EventTriggerType.PointerEnter, () => skin.Over = true);
        AddPointerEvent(rt.gameObject, EventTriggerType.PointerExit, () => { skin.Over = false; skin.Down = false; });
        AddPointerEvent(rt.gameObject, EventTriggerType.PointerDown, () => skin.Down = true);
        AddPointerEvent(rt.gameObject, EventTriggerType.PointerUp, () => skin.Down = false);
        PaintSkin(skin, 0f);

        // 생긴 직후 FlowTuning.ButtonArmSec 동안은 누름을 받지 않는다(같은 자리에 이어 생긴 버튼이 더블클릭의
        // 두 번째 클릭을 받지 않게). Enter도 onClick을 거치므로 같이 막힌다. 그동안 테두리·글자가 흐린 색에서 밝아진다.
        float armAt = Time.unscaledTime + FlowTuning.ButtonArmSec;
        if (onClick != null) b.onClick.AddListener(() =>
        {
            if (Time.unscaledTime < armAt) return;
            onClick();
        });
        // 누른 버튼이 선택된 채 남으면 Enter가 UI 모듈의 Submit으로 그 버튼을 한 번 더 누른다. 선택을 풀어 둔다.
        b.onClick.AddListener(DeselectUi);

        // 서서히 나타난다(누름을 받기 시작하는 ButtonArmSec보다 짧다).
        var g = rt.gameObject.AddComponent<CanvasGroup>();
        g.alpha = 0f;
        StartCoroutine(FadeIn(g, FlowTuning.ButtonInSec));
        return b;
    }

    // 고른 쪽(9번 등): 누름을 받지 않아도 채운 채로 둔다.
    void SetChosen(Button b, bool on)
    {
        foreach (var s in skins) if (s.B == b) s.Chosen = on;
    }

    void UpdateSkins()
    {
        if (skins.Count == 0) return;
        float dt = Time.unscaledDeltaTime;
        // 지수 감속. ButtonHoverSec에 약 95%까지 간다.
        float k = 1f - Mathf.Exp(-dt * 3f / Mathf.Max(0.01f, FlowTuning.ButtonHoverSec));
        for (int i = skins.Count - 1; i >= 0; i--)
        {
            var s = skins[i];
            if (s.B == null) { skins.RemoveAt(i); continue; }
            if (!s.B.gameObject.activeInHierarchy) continue;
            bool live = s.B.IsInteractable();
            s.Hover = Mathf.Lerp(s.Hover, live && s.Over ? 1f : 0f, k);
            s.Press = Mathf.Lerp(s.Press, live && s.Over && s.Down ? 1f : 0f, k);
            s.ChosenK = Mathf.Lerp(s.ChosenK, s.Chosen ? 1f : 0f, k);
            PaintSkin(s, EaseOutCubic((Time.unscaledTime - s.Born) / Mathf.Max(0.01f, FlowTuning.ButtonArmSec)));
        }
    }

    void PaintSkin(Skin s, float arm)
    {
        bool live = s.B.IsInteractable();
        Color fill, edge, label;
        switch (s.Look)
        {
            case ButtonLook.Arrow:
                if (live)
                {
                    fill = Color.Lerp(FlowTuning.NavyDim, FlowTuning.NavyColor, arm);
                    fill = Color.Lerp(fill, FlowTuning.NavyHover, s.Hover);
                    fill = Color.Lerp(fill, FlowTuning.NavyDim, 0.5f * s.Press);
                    edge = Color.Lerp(Color.Lerp(MaskColor, FlowTuning.NavyEdge, arm), TextColor, s.Hover);
                    label = Color.Lerp(FaintColor, TextColor, arm);
                }
                else
                {
                    fill = FlowTuning.NavyDim;
                    edge = MaskColor;
                    label = FaintColor;
                }
                break;
            case ButtonLook.Secondary:
            {
                Color baseLabel = live ? Color.Lerp(FaintColor, DimColor, arm) : FaintColor;
                edge = Color.Lerp(MaskColor, DimColor, s.Hover);
                label = Color.Lerp(baseLabel, TextColor, s.Hover);
                fill = Color.Lerp(BgColor, FlowTuning.ChoiceFill, s.Press); // 불투명(뒤의 선이 비치지 않게)
                break;
            }
            case ButtonLook.Field:
                edge = Color.Lerp(MaskColor, DimColor, s.Hover);
                label = TextColor;
                fill = live ? FieldColor : FlowTuning.FieldDisabled;
                break;
            default:
            {
                float on = Mathf.Max(s.Hover, s.ChosenK);
                if (live)
                {
                    fill = Color.Lerp(FlowTuning.ChoiceFill, FlowTuning.NavyColor, on);
                    fill = Color.Lerp(fill, FlowTuning.NavyDim, 0.5f * s.Press);
                    edge = Color.Lerp(Color.Lerp(MaskColor, DimColor, arm), TextColor, on);
                    label = Color.Lerp(Color.Lerp(FaintColor, TextColor, arm), TextColor, on);
                }
                else
                {
                    // 꺼진 선택지: 고른 쪽은 테두리가 밝고 채움이 조금 밝다(남색), 다른 쪽은 흐리다. 채움은 늘 불투명.
                    fill = Color.Lerp(FlowTuning.ChoiceOffFill, FlowTuning.NavyColor, s.ChosenK);
                    edge = Color.Lerp(Line2Color, TextColor, s.ChosenK);
                    label = Color.Lerp(FaintColor, TextColor, s.ChosenK);
                }
                break;
            }
        }
        if (s.Frame != null)
        {
            s.Frame.FillColor = fill;
            s.Frame.EdgeColor = edge;
        }
        if (s.Label != null) s.Label.color = label;
    }

    static IEnumerator FadeIn(CanvasGroup g, float dur)
    {
        float t = 0f;
        dur = Mathf.Max(0.01f, dur);
        while (t < dur)
        {
            if (g == null) yield break;
            t += Time.unscaledDeltaTime;
            g.alpha = EaseOutCubic(t / dur);
            yield return null;
        }
        if (g != null) g.alpha = 1f;
    }

    // 입력칸 테두리(초점 표시). HUD 틀이면 그 테두리 색, 아니면 자식 Image 네 개.
    void SetBorder(Selectable b, Color c)
    {
        if (b == null) return;
        if (b.targetGraphic is HudFrame hf)
        {
            hf.EdgeColor = c;
            return;
        }
        var frame = b.transform.Find("Border") as RectTransform;
        if (frame == null) frame = AddFrame((RectTransform)b.transform, c, LineW, "Border");
        foreach (var img in frame.GetComponentsInChildren<Image>(true)) img.color = c;
    }

    // parent 안쪽 가장자리에 width 굵기의 선 네 개.
    static RectTransform AddFrame(RectTransform parent, Color c, float width, string name)
    {
        var frame = NewRect(name, parent);
        Stretch(frame);
        float w = width;
        Edge(frame, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -w), Vector2.zero);  // 위
        Edge(frame, new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, w));   // 아래
        Edge(frame, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(w, 0f));   // 왼쪽
        Edge(frame, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-w, 0f), Vector2.zero);  // 오른쪽
        foreach (var img in frame.GetComponentsInChildren<Image>(true)) img.color = c;
        return frame;
    }

    static void Edge(RectTransform parent, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
    {
        var rt = NewRect("Edge", parent);
        rt.anchorMin = aMin;
        rt.anchorMax = aMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = oMin;
        rt.offsetMax = oMax;
        var img = rt.gameObject.AddComponent<Image>();
        img.raycastTarget = false;
    }

    static void DeselectUi()
    {
        var es = EventSystem.current;
        if (es != null && !es.alreadySelecting) es.SetSelectedGameObject(null);
    }

    // 글자 폭 + 좌우 ButtonPadX, 최소 minW.
    static float FitWidth(Button b, float minW)
    {
        var t = b.GetComponentInChildren<Text>();
        float w = t != null ? t.preferredWidth : 0f;
        return Mathf.Max(minW, Mathf.Ceil(w + FlowTuning.ButtonPadX * 2f));
    }

    // 버튼 자리: 가운데 긴 선이 있으면 그 오른쪽 끝(선 위에 걸친다), 없으면 화면 오른쪽 아래.
    float FootRight => hasLongLine ? LineX1 : Right;
    float FootTop => hasLongLine ? longLineY - (LineY - BtnTop) : 968f;

    // >> 버튼(넘어가기, Enter가 누른다). 하는 일(제출·계속 등)은 버튼 왼쪽 선 위에 작은 글씨로.
    // 글씨는 버튼의 둘째 자식이라 버튼과 함께 숨고 사라진다(버튼 글자를 읽는 쪽은 첫 Text ">>"를 본다).
    Button MakeArrowButton(Transform parent, string caption, Action onClick)
    {
        var b = MakeButton(parent, ">>", 32, onClick, ButtonLook.Arrow);
        Place((RectTransform)b.transform, FootRight - ArrowW, FootTop, ArrowW, BtnH);
        if (!string.IsNullOrEmpty(caption))
        {
            var cap = MakeText(b.transform, caption, SizeTag, DimColor, TextAnchor.MiddleRight);
            cap.name = "Caption";
            cap.horizontalOverflow = HorizontalWrapMode.Overflow;
            Place(cap.rectTransform, -216f, -12f, 200f, 20f);
        }
        primaryButton = b;
        return b;
    }

    // 글자가 곧 선택인 주 버튼(예, 맞습니다, 서명, 다시 시작). 버튼 자리 오른쪽 끝, Enter가 누른다.
    Button MakePrimaryButton(Transform parent, string label, Action onClick)
    {
        var b = MakeButton(parent, label, FlowTuning.PrimaryFontSize, onClick);
        float w = FitWidth(b, FlowTuning.PrimaryMinW);
        Place((RectTransform)b.transform, FootRight - w, FootTop, w, BtnH);
        primaryButton = b;
        return b;
    }

    // 주 버튼 왼쪽 ButtonGap에 두는 버튼. Enter와 이어지지 않는다.
    // equal이면 주 버튼과 대등한 선택지(3번 예/아니오, 13번 맞습니다/아닙니다 등)라 같은 모양으로 그린다.
    Button MakeSecondaryButton(Transform parent, string label, Action onClick, bool equal = false)
    {
        var look = equal ? ButtonLook.Choice : ButtonLook.Secondary;
        int size = equal ? FlowTuning.PrimaryFontSize : FlowTuning.SecondaryFontSize;
        var b = MakeButton(parent, label, size, onClick, look);
        float w = FitWidth(b, equal ? FlowTuning.PrimaryMinW : FlowTuning.SecondaryMinW);
        float right = FootRight;
        if (primaryButton != null) right = ((RectTransform)primaryButton.transform).anchoredPosition.x - FlowTuning.ButtonGap;
        Place((RectTransform)b.transform, right - w, FootTop, w, BtnH);
        return b;
    }

    // 버튼 자리에 버튼 여럿을 오른쪽부터(마지막 것이 오른쪽 끝) 나란히.
    void LayoutFoot(params Button[] buttons)
    {
        float right = FootRight;
        for (int i = buttons.Length - 1; i >= 0; i--)
        {
            var b = buttons[i];
            if (b == null) continue;
            float w = FitWidth(b, FlowTuning.PrimaryMinW);
            Place((RectTransform)b.transform, right - w, FootTop, w, BtnH);
            right -= w + FlowTuning.ButtonGap;
        }
    }

    // ---------- Enter = 주 버튼 ----------
    void Update()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb == null) return;
        if (!kb.enterKey.wasPressedThisFrame && !kb.numpadEnterKey.wasPressedThisFrame) return;
        var b = primaryButton;
        if (b == null || !b.isActiveAndEnabled || !b.interactable) return;
        if (EnterBelongsToInput()) return;
        b.onClick.Invoke();
    }

    void LateUpdate()
    {
        composingLastFrame = activeInput != null && activeInput.isFocused && CurrentComposition().Length > 0;

        UpdateBleeds();
        UpdateSkins();
        UpdateLineGaps();
        UpdateEmblem();
        UpdateLedgerSeals();

        // 입력칸 초점 표시: 초점이 있으면 테두리가 밝다.
        if (activeInput != null)
        {
            int focus = activeInput.isFocused ? 1 : 0;
            if (focus != activeInputFocus)
            {
                activeInputFocus = focus;
                SetBorder(activeInput, focus == 1 ? DimColor : MaskColor);
            }
        }
    }

    // 입력칸이 포커스를 가진 동안:
    //  - 여러 줄 과제(5, 10): Enter는 줄바꿈. 제출은 버튼(입력칸 밖을 누른 뒤의 Enter도 된다)
    //  - 한 줄 과제(2, 3, 7, 12, 13): Enter가 제출. 단 한글 조합 중(이번 프레임 또는 직전 프레임)의 Enter는
    //    조합 확정만 하고 제출하지 않는다
    bool EnterBelongsToInput()
    {
        if (activeInput == null || !activeInput.isFocused) return false;
        if (activeInputMultiLine) return true;
        return composingLastFrame || CurrentComposition().Length > 0;
    }

    // 지금 입력칸의 조합 문자열. 입력칸이 그리는 것과 같은 곳(입력 모듈의 BaseInput)에서 읽고,
    // 입력칸이 HangulInputGuard가 아니면 Input System의 조합 이벤트 값을 쓴다.
    string CurrentComposition()
    {
        var g = activeInput as HangulInputGuard;
        if (g != null) return g.Composition;
        return imeComposition ?? "";
    }

    // ---------- 한글 IME ----------
    // 입력칸을 켤 때 IME를 미리 켜고 후보 창 자리를 입력칸에 맞춘다. 입력칸이 없어지면 끈다.
    // (legacy InputField는 BaseInput.imeCompositionMode = On만 하는데, 이 프로젝트는 Input System 전용이라
    //  Input System 쪽 IME 켜기도 함께 부른다. 이것으로 첫 자모 겹침이 사라지는지는 에디터에서 쳐 봐야 안다.)
    void SetIme(bool on, InputField field = null)
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb == null) return;
        try
        {
            kb.SetIMEEnabled(on);
            if (on && field != null)
            {
                var corners = new Vector3[4];
                ((RectTransform)field.transform).GetWorldCorners(corners);
                // Overlay 캔버스라 월드 좌표가 화면 픽셀(왼쪽 아래 기준). IME 좌표는 왼쪽 위 기준이다.
                kb.SetIMECursorPosition(new Vector2(corners[1].x + 24f, Screen.height - corners[1].y + 60f));
            }
        }
        catch (Exception e) { Debug.LogException(e); }
    }

    // 버튼 하나가 SubmitAction(task, id)를 부르게 한다.
    Button MakeActionButton(Transform parent, string label, int task, string actionId, float x, float y, float w, float h)
    {
        var b = MakeButton(parent, label, FlowTuning.PrimaryFontSize, () => SubmitAction(task, actionId));
        Place((RectTransform)b.transform, x, y, w, h);
        return b;
    }

    static void AddPointerEvent(GameObject go, EventTriggerType type, Action action)
    {
        var trigger = go.GetComponent<EventTrigger>();
        if (trigger == null) trigger = go.AddComponent<EventTrigger>();
        var entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(_ => action());
        trigger.triggers.Add(entry);
    }

    // 가로로 줄어드는 막대(높이 3, 바탕 꺼진 회색, 채움 밝은 회백색). 숫자 초읽기는 쓰지 않는다(대본 0-3절).
    // 3D 위는 아래 말 선 밑, 그 밖은 가운데 긴 선 밑.
    Image MakeTimerBar(Transform parent)
    {
        if (overWorld) return MakeTimerBar(screen, BoxX, SpeechBLineY + 12f, BoxW);
        return MakeTimerBar(screen, LineX0, longLineY + 20f, LineX1 - LineX0);
    }

    Image MakeTimerBar(Transform parent, float x, float y, float w)
    {
        var back = NewRect("TimerBar", parent);
        Place(back, x, y, w, 3f);
        var backImg = back.gameObject.AddComponent<Image>();
        backImg.color = MaskColor;
        backImg.raycastTarget = false;

        var fillRt = NewRect("Fill", back);
        Stretch(fillRt);
        var fill = fillRt.gameObject.AddComponent<Image>();
        fill.color = TextColor;
        fill.raycastTarget = false;
        SetBar(fill, 1f);
        return fill;
    }

    static void SetBar(Image fill, float ratio)
    {
        if (fill == null) return;
        var rt = fill.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    // 입력 상자: 어두운 회색 HUD 틀(왼쪽 아래 모서리 사선), 위 테두리 양 끝 밝게, 그 아래 짧은 선. 글자 32.
    // 초점이 가면 테두리가 밝아진다(LateUpdate). singleLine이면 글을 세로 가운데에 둔다(상자 높이 96 기준).
    InputField MakeInput(Transform parent, string placeholder, bool singleLine = false)
    {
        var rt = NewRect("Input", parent);
        rt.gameObject.SetActive(false); // 다 꾸민 뒤 켠다

        var frame = rt.gameObject.AddComponent<HudFrame>();
        frame.FillColor = FieldColor;
        frame.EdgeColor = MaskColor;
        frame.EdgeWidth = LineW;
        frame.SetCut(0f, 0f, 0f, 16f);
        AnchoredBox(rt, TextColor, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(52f, 2f));
        AnchoredBox(rt, TextColor, new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(52f, 2f));
        AnchoredBox(rt, MaskColor, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(88f, -16f), new Vector2(224f, 1f));

        float padY = singleLine ? 28f : 24f;
        var text = MakeText(rt, "", SizeBody, TextColor, TextAnchor.UpperLeft);
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.lineSpacing = 1.2f;
        Inset(text.rectTransform, 24f, padY);

        var ph = MakeText(rt, placeholder, SizeBody, FaintColor, TextAnchor.UpperLeft);
        ph.verticalOverflow = VerticalWrapMode.Truncate;
        Inset(ph.rectTransform, 24f, padY);

        var input = rt.gameObject.AddComponent<HangulInputGuard>(); // Mac 한글 첫 자모 겹침을 막는 InputField
        input.targetGraphic = frame;
        input.transition = Selectable.Transition.None;
        input.textComponent = text;
        input.placeholder = ph;
        input.lineType = InputField.LineType.MultiLineNewline;
        input.characterLimit = 400;
        input.customCaretColor = true;
        input.caretColor = TextColor;
        input.caretWidth = 2;
        input.selectionColor = Clear(TextColor, 0.06f); // 선형 합성이라 0.06이 sRGB 0.28쯤
        input.navigation = new Navigation { mode = Navigation.Mode.None };

        rt.gameObject.SetActive(true);
        return input;
    }

    // 부모의 한 꼭짓점(anchor)에 붙는 작은 상자(입력 상자의 밝은 끝선 등).
    void AnchoredBox(RectTransform parent, Color c, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var img = MakeBox(parent, c);
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    static void Inset(RectTransform rt, float x, float y)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(x, y);
        rt.offsetMax = new Vector2(-x, -y);
    }

    // 중심 (cx, cy), 지름 size인 육각형과 축 이름 여섯 개. 수치는 쓰지 않는다(대본 3절).
    HexagonGraphic MakeHex(Transform parent, float cx, float cy, float size, int labelSize)
    {
        var rt = NewRect("Hexagon", parent);
        var hex = rt.gameObject.AddComponent<HexagonGraphic>();
        hex.raycastTarget = false;
        // 무채색: 격자·바큇살은 선 색, 값 다각형은 밝은 회백색 반투명 채움과 밝은 선.
        hex.gridColor = MaskColor;
        hex.spokeColor = Clear(MaskColor, 0.7f);
        hex.fillColor = Clear(TextColor, 0.06f);
        hex.outlineColor = Clear(TextColor, 0.9f);
        hex.gridLineWidth = Mathf.Max(1f, LineW);
        hex.outlineWidth = 2f;
        PlaceCenter(rt, cx, cy, size, size);

        float labelRadius = size * 0.5f + labelSize * 1.6f;
        for (int i = 0; i < AxisInfo.Count; i++)
        {
            var t = MakeText(rt, AxisInfo.Names[i], labelSize, DimColor, TextAnchor.MiddleCenter);
            var lrt = t.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
            lrt.pivot = new Vector2(0.5f, 0.5f);
            lrt.sizeDelta = new Vector2(labelSize * 6f, labelSize * 2f);
            lrt.anchoredPosition = HexagonGraphic.Corner(i, labelRadius);
        }
        return hex;
    }
}
