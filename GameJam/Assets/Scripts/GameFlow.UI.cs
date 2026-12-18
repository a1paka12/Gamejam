using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// uGUI(legacy Text, InputField)를 코드로 만드는 도우미와 자막·기록 줄.
public partial class GameFlow
{
    // ---------- 색 ----------
    // 값은 FlowTuning 한곳에 있다.
    static Color BgColor => FlowTuning.BgColor;
    static Color PaperColor => FlowTuning.PaperColor;
    static Color FieldColor => FlowTuning.FieldColor;
    static Color FieldDisabled => FlowTuning.FieldDisabled;
    static Color MaskColor => FlowTuning.MaskColor;
    static Color TextColor => FlowTuning.TextColor;
    static Color DimColor => FlowTuning.DimColor;
    static Color AccentColor => FlowTuning.AccentColor;
    static Color HumanColor => FlowTuning.HumanColor;
    static Color ButtonColor => FlowTuning.ButtonColor;
    static Color ButtonHover => FlowTuning.ButtonHover;
    static Color ButtonPressed => FlowTuning.ButtonPressed;
    static Color ChoiceSelected => FlowTuning.ChoiceSelected;
    static Color ChoiceSelectedHover => FlowTuning.ChoiceSelectedHover;

    // ---------- 배치 ----------
    const float Left = 120f;
    const float ContentWidth = 1100f;
    const float SubtitleY = 830f;
    const float RecordY = 935f;
    const float BarY = 1010f;

    Font font;
    RectTransform stage;    // 1920x1080 고정 영역. 모든 배치는 이 안의 왼쪽 위 기준.
    RectTransform screen;   // 지금 화면. 화면이 바뀌면 통째로 지운다.
    Text subtitle;          // 심사관 자막
    Text recordLine;        // 과제 끝 기록 줄(사실 기록 부분, 작고 흐리게)
    Text recordCount;       // 기록 줄 끝의 "특이점 n건"(크고 밝게)
    int recordSerial;       // 기록 줄을 바꿀 때마다 늘린다. 늦게 지우는 코루틴이 남의 글을 지우지 않게
    int anomaliesAtScreen;  // 이 과제 화면이 뜰 때의 특이점 수(늘었으면 숫자를 강조한다)
    Coroutine typing;
    Button primaryButton;   // 지금 화면의 주 버튼(Enter가 누른다). 없으면 null
    InputField activeInput; // 지금 받는 글 입력칸. 없으면 null
    bool activeInputMultiLine; // 지금 입력칸이 여러 줄 과제(5, 10)인가. 그러면 Enter는 줄바꿈
    bool composingLastFrame;   // 직전 프레임에 한글 조합 중이었나(조합 확정용 Enter를 제출로 받지 않으려고)

    // 배경 판. 과제 화면에서는 TaskBackgroundAlpha, 그 밖의 화면(뉴스, 안내문, 판정 이후)에서는 불투명.
    // 걷는 씬에서 WorldBridge가 TaskBackgroundAlpha를 낮춰 3D가 비쳐 보이게 한다.
    public float TaskBackgroundAlpha = 1f;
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
        background = bgImg;

        stage = NewRect("Stage", canvasGo.transform);
        stage.anchorMin = stage.anchorMax = new Vector2(0.5f, 0.5f);
        stage.pivot = new Vector2(0.5f, 0.5f);
        stage.anchoredPosition = Vector2.zero;
        stage.sizeDelta = new Vector2(1920f, 1080f);
    }

    // ---------- 화면 틀 ----------
    void NewScreen()
    {
        StopTyping();
        if (activeInput != null) SetIme(false);
        if (screen != null) Destroy(screen.gameObject);
        screen = NewRect("Screen", stage);
        Stretch(screen);
        subtitle = null;
        recordLine = null;
        recordCount = null;
        primaryButton = null;
        activeInput = null;
        activeInputMultiLine = false;
        carriedRecord = null;
        heldSerial = -1;
        SignButton = null;
        HatchButton = null;
        SetBackgroundAlpha(1f);
        ClearSlots();
    }

    void SetBackgroundAlpha(float a)
    {
        if (background == null) return;
        var c = BgColor;
        c.a = BgColor.a * Mathf.Clamp01(a);
        background.color = c;
    }

    // 과제 화면 공통: (서류면) 양식 머리, 진행 표시, 자막, 기록 줄, (12~14) 랙 자리.
    void NewTaskScreen(int task, bool form)
    {
        string carry = carriedRecord;
        int carryCount = carriedCount;
        float carryAt = carriedShownAt;
        NewScreen();
        SetBackgroundAlpha(TaskBackgroundAlpha);

        if (form) MakeFormHeader(screen, Left, 50f);

        var progress = MakeText(screen, task.ToString("00") + " / " + Tasks.Count, 24, DimColor, TextAnchor.UpperRight);
        Place(progress.rectTransform, 1600f, 56f, 200f, 36f);

        subtitle = MakeText(screen, "", 34, TextColor, TextAnchor.UpperCenter);
        PlaceCenter(subtitle.rectTransform, 960f, SubtitleY + 40f, 1600f, 90f);

        recordLine = MakeText(screen, "", 24, DimColor, TextAnchor.UpperLeft);
        recordLine.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(recordLine.rectTransform, Left, RecordY, 1680f, 40f);
        recordCount = MakeText(screen, "", FlowTuning.RecordCountFontSize, TextColor, TextAnchor.UpperLeft);
        recordCount.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(recordCount.rectTransform, Left, RecordY + FlowTuning.RecordCountOffsetY, 400f, 50f);
        anomaliesAtScreen = ledger.Anomalies;
        if (!string.IsNullOrEmpty(carry))
        {
            // 앞 과제의 기록 줄을 이어서 띄운다. 이 과제의 첫 대사가 나올 때 지운다.
            SetRecordLine(carry, carryCount);
            heldSerial = recordSerial;
            heldShownAt = carryAt;
        }

        if (task >= 12)
        {
            var rack = NewRect("RackSlot", screen);
            Place(rack, 1340f, 200f, 480f, 580f);
            RackSlot = rack;
        }

        // 1번(서명란)과 5번(그림)은 슬롯을 만든 뒤 따로 알린다.
        if (task != 1 && task != 5) NotifyScreenReady(task);
    }

    // 양식 머리 세 줄. 높이 약 120.
    void MakeFormHeader(Transform parent, float x, float y)
    {
        var no = MakeText(parent, Script.FormNumber, 22, DimColor, TextAnchor.UpperLeft);
        Place(no.rectTransform, x, y, 600f, 30f);
        var title = MakeText(parent, Script.FormTitle, 34, TextColor, TextAnchor.UpperLeft, FontStyle.Bold);
        Place(title.rectTransform, x, y + 30f, 900f, 48f);
        var note = MakeText(parent, Script.FormNote, 22, DimColor, TextAnchor.UpperLeft);
        Place(note.rectTransform, x, y + 82f, 900f, 32f);
    }

    // ---------- 자막 ----------
    // 심사관 한 줄을 찍고 읽을 시간만큼 기다린다.
    IEnumerator Say(string line)
    {
        if (subtitle == null || string.IsNullOrEmpty(line)) yield break;
        StopTyping();
        ReleaseHeldRecord();
        subtitle.text = "";
        LineSound(line);
        for (int i = 1; i <= line.Length; i++)
        {
            subtitle.text = line.Substring(0, i);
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

    // 기록 줄: 사실 기록은 작고 흐리게, 끝의 "특이점 n건"만 크고 밝게. flash면 숫자를 강조색에서 본문색으로.
    void SetRecordLine(string body, int anomalies, bool flash = false)
    {
        recordSerial++;
        if (recordLine == null) return;
        recordLine.text = body + " · ";
        if (recordCount == null) return;
        recordCount.text = "특이점 " + anomalies + "건";
        Place(recordCount.rectTransform, Left + recordLine.preferredWidth + 2f, RecordY + FlowTuning.RecordCountOffsetY, 400f, 50f);
        recordCount.color = TextColor;
        if (flash) StartCoroutine(FlashCount(recordCount, recordSerial));
    }

    // 기록 줄 자리에 글 한 줄만(정정 중 표시 등). "특이점 n건"은 지운다.
    void SetRecordRaw(string text)
    {
        recordSerial++;
        if (recordLine != null) recordLine.text = text;
        if (recordCount != null) recordCount.text = "";
    }

    IEnumerator FlashCount(Text t, int serial)
    {
        float t0 = Time.unscaledTime;
        float hold = FlowTuning.RecordCountFlashHoldSec, fade = FlowTuning.RecordCountFlashFadeSec;
        while (t != null && serial == recordSerial)
        {
            float e = Time.unscaledTime - t0;
            if (e >= hold + fade)
            {
                t.color = TextColor;
                yield break;
            }
            t.color = Color.Lerp(AccentColor, TextColor, e <= hold ? 0f : (e - hold) / fade);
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
        LineSound(line);
        typing = StartCoroutine(TypeText(subtitle, line));
    }

    // 과제 끝 기록 줄. 끝에 누적 특이점이 붙는다.
    // quick: 예측대로 한 과제(정정하지 않는 한 곳 포함)는 짧게 두고 바로 넘어간다. 기록 줄 자체는 다음 과제 화면이
    // 이어받아 첫 대사가 나올 때까지(최소 RecordMinVisibleSec) 남는다.
    IEnumerator ShowRecord(string body, bool quick = false)
    {
        // 이 과제에서 특이점이 늘었으면 숫자를 잠깐 강조한다.
        SetRecordLine(body, ledger.Anomalies, ledger.Anomalies > anomaliesAtScreen);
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
        while (Time.unscaledTime - t0 < dur)
        {
            int dots = Mathf.Min(3, Mathf.FloorToInt((Time.unscaledTime - t0) / FlowTuning.CorrectionDotSec));
            SetRecordRaw(FlowTuning.CorrectingLabel + new string('.', dots));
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

    Image MakeBox(Transform parent, Color c)
    {
        var rt = NewRect("Box", parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        return img;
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
        SetBorder(b, FlowTuning.ButtonBorder); // 글자보다 먼저 만들어 글자 뒤에 깔린다

        var t = MakeText(rt, label, size, TextColor, TextAnchor.MiddleCenter);
        Stretch(t.rectTransform);

        // 생긴 직후 FlowTuning.ButtonArmSec 동안은 누름을 받지 않는다(같은 자리에 이어 생긴 버튼이 더블클릭의
        // 두 번째 클릭을 받지 않게). Enter도 onClick을 거치므로 같이 막힌다.
        float armAt = Time.unscaledTime + FlowTuning.ButtonArmSec;
        if (onClick != null) b.onClick.AddListener(() =>
        {
            if (Time.unscaledTime < armAt) return;
            onClick();
        });
        // 누른 버튼이 선택된 채 남으면 Enter가 UI 모듈의 Submit으로 그 버튼을 한 번 더 누른다. 선택을 풀어 둔다.
        b.onClick.AddListener(DeselectUi);
        return b;
    }

    // 버튼 테두리. 버튼 바탕은 ColorBlock이 CanvasRenderer 색으로 칠하므로(Outline 효과를 쓰면 테두리까지 같이 어두워진다)
    // 자식 Image 네 개로 안쪽 가장자리에 선을 긋는다. 자식은 버튼 색칠의 영향을 받지 않는다.
    static void SetBorder(Selectable b, Color c)
    {
        if (b == null) return;
        var frame = b.transform.Find("Border") as RectTransform;
        if (frame == null)
        {
            frame = NewRect("Border", b.transform);
            Stretch(frame);
            float w = FlowTuning.BorderWidth;
            Edge(frame, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -w), Vector2.zero);  // 위
            Edge(frame, new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, w));   // 아래
            Edge(frame, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(w, 0f));   // 왼쪽
            Edge(frame, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-w, 0f), Vector2.zero);  // 오른쪽
        }
        foreach (var img in frame.GetComponentsInChildren<Image>(true)) img.color = c;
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

    // 넘어가는 버튼. 모든 화면에서 같은 자리·크기·모양이고, Enter가 누른다.
    Button MakePrimaryButton(Transform parent, string label, Action onClick)
    {
        var b = MakeButton(parent, label, FlowTuning.PrimaryFontSize, onClick);
        SetButtonColors(b, FlowTuning.PrimaryColor, FlowTuning.PrimaryHover);
        SetBorder(b, FlowTuning.PrimaryBorder);
        Place((RectTransform)b.transform, FlowTuning.PrimaryX, FlowTuning.PrimaryY, FlowTuning.PrimaryW, FlowTuning.PrimaryH);
        primaryButton = b;
        return b;
    }

    // 주 버튼과 떨어진 자리에 더 작고 흐리게 두는 버튼. Enter와 이어지지 않는다.
    Button MakeSecondaryButton(Transform parent, string label, Action onClick)
    {
        var b = MakeButton(parent, label, FlowTuning.SecondaryFontSize, onClick);
        SetButtonColors(b, FlowTuning.SecondaryColor, FlowTuning.SecondaryHover);
        SetBorder(b, FlowTuning.SecondaryBorder);
        var t = b.GetComponentInChildren<Text>();
        if (t != null) t.color = FlowTuning.SecondaryTextColor;
        Place((RectTransform)b.transform, FlowTuning.SecondaryX, FlowTuning.SecondaryY, FlowTuning.SecondaryW, FlowTuning.SecondaryH);
        return b;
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
        var b = MakeButton(parent, label, 30, () => SubmitAction(task, actionId));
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

    // 화면 아래 가로로 줄어드는 막대. 숫자 초읽기는 쓰지 않는다(대본 0-3절).
    Image MakeTimerBar(Transform parent)
    {
        var back = NewRect("TimerBar", parent);
        var backImg = back.gameObject.AddComponent<Image>();
        backImg.color = FieldColor;
        backImg.raycastTarget = false;
        Place(back, Left, BarY, 1680f, 8f);

        var fillRt = NewRect("Fill", back);
        Stretch(fillRt);
        var fill = fillRt.gameObject.AddComponent<Image>();
        fill.color = AccentColor;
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

        var input = rt.gameObject.AddComponent<HangulInputGuard>(); // Mac 한글 첫 자모 겹침을 막는 InputField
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

    // 중심 (cx, cy), 지름 size인 육각형과 축 이름 여섯 개. 수치는 쓰지 않는다(대본 3절).
    HexagonGraphic MakeHex(Transform parent, float cx, float cy, float size, int labelSize)
    {
        var rt = NewRect("Hexagon", parent);
        var hex = rt.gameObject.AddComponent<HexagonGraphic>();
        hex.raycastTarget = false;
        PlaceCenter(rt, cx, cy, size, size);

        float labelRadius = size * 0.5f + labelSize * 1.8f;
        for (int i = 0; i < AxisInfo.Count; i++)
        {
            var t = MakeText(rt, AxisInfo.Names[i], labelSize, TextColor, TextAnchor.MiddleCenter);
            var lrt = t.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
            lrt.pivot = new Vector2(0.5f, 0.5f);
            lrt.sizeDelta = new Vector2(labelSize * 7f, labelSize * 2f);
            lrt.anchoredPosition = HexagonGraphic.Corner(i, labelRadius);
        }
        return hex;
    }
}
