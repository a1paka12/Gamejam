using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// uGUI(legacy Text, InputField)를 코드로 만드는 도우미와 자막·기록 줄.
public partial class GameFlow
{
    // ---------- 색 ----------
    static readonly Color BgColor = new Color32(0x10, 0x12, 0x16, 0xFF);
    static readonly Color PaperColor = new Color32(0x16, 0x19, 0x1E, 0xFF);
    static readonly Color FieldColor = new Color32(0x18, 0x1C, 0x22, 0xFF);
    static readonly Color FieldDisabled = new Color32(0x14, 0x16, 0x1A, 0xFF);
    static readonly Color MaskColor = new Color32(0x2A, 0x2F, 0x37, 0xFF);
    static readonly Color TextColor = new Color32(0xD9, 0xDD, 0xE2, 0xFF);
    static readonly Color DimColor = new Color32(0x7C, 0x85, 0x90, 0xFF);
    static readonly Color AccentColor = new Color32(0x86, 0xB5, 0xAB, 0xFF);
    static readonly Color HumanColor = new Color32(0xC4, 0x92, 0x80, 0xFF);
    static readonly Color ButtonColor = new Color32(0x24, 0x29, 0x31, 0xFF);
    static readonly Color ButtonHover = new Color32(0x2F, 0x36, 0x40, 0xFF);
    static readonly Color ButtonPressed = new Color32(0x1C, 0x20, 0x26, 0xFF);
    static readonly Color ChoiceSelected = new Color32(0x35, 0x52, 0x4D, 0xFF);
    static readonly Color ChoiceSelectedHover = new Color32(0x3E, 0x5E, 0x58, 0xFF);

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
    Text recordLine;        // 과제 끝 기록 줄
    Coroutine typing;
    Button primaryButton;   // 지금 화면의 주 버튼(Enter가 누른다). 없으면 null
    InputField activeInput; // 지금 받는 글 입력칸. 없으면 null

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

    // ---------- 화면 틀 ----------
    void NewScreen()
    {
        StopTyping();
        if (screen != null) Destroy(screen.gameObject);
        screen = NewRect("Screen", stage);
        Stretch(screen);
        subtitle = null;
        recordLine = null;
        primaryButton = null;
        activeInput = null;
        ClearSlots();
    }

    // 과제 화면 공통: (서류면) 양식 머리, 진행 표시, 자막, 기록 줄, (12~14) 랙 자리.
    void NewTaskScreen(int task, bool form)
    {
        NewScreen();

        if (form) MakeFormHeader(screen, Left, 50f);

        var progress = MakeText(screen, task.ToString("00") + " / " + Tasks.Count, 24, DimColor, TextAnchor.UpperRight);
        Place(progress.rectTransform, 1600f, 56f, 200f, 36f);

        subtitle = MakeText(screen, "", 34, TextColor, TextAnchor.UpperCenter);
        PlaceCenter(subtitle.rectTransform, 960f, SubtitleY + 40f, 1600f, 90f);

        recordLine = MakeText(screen, "", 24, DimColor, TextAnchor.UpperLeft);
        Place(recordLine.rectTransform, Left, RecordY, 1680f, 40f);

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
        subtitle.text = "";
        for (int i = 1; i <= line.Length; i++)
        {
            subtitle.text = line.Substring(0, i);
            yield return new WaitForSeconds(GameConfig.TypeCharSec);
        }
        yield return new WaitForSeconds(HoldFor(line));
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
        typing = StartCoroutine(TypeText(subtitle, line));
    }

    // 과제 끝 기록 줄. 끝에 누적 특이점이 붙는다.
    // quick: 예측대로 한 과제(정정하지 않는 한 곳 포함)는 짧게 두고 바로 넘어간다.
    IEnumerator ShowRecord(string body, bool quick = false)
    {
        if (recordLine != null) recordLine.text = body + ledger.RecordLineSuffix();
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
            if (recordLine != null) recordLine.text = FlowTuning.CorrectingLabel + new string('.', dots);
            yield return null;
        }
        if (recordLine != null) recordLine.text = "";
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

        var t = MakeText(rt, label, size, TextColor, TextAnchor.MiddleCenter);
        Stretch(t.rectTransform);

        if (onClick != null) b.onClick.AddListener(() => onClick());
        // 누른 버튼이 선택된 채 남으면 Enter가 UI 모듈의 Submit으로 그 버튼을 한 번 더 누른다. 선택을 풀어 둔다.
        b.onClick.AddListener(DeselectUi);
        return b;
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
        Place((RectTransform)b.transform, FlowTuning.PrimaryX, FlowTuning.PrimaryY, FlowTuning.PrimaryW, FlowTuning.PrimaryH);
        primaryButton = b;
        return b;
    }

    // 주 버튼과 떨어진 자리에 더 작고 흐리게 두는 버튼. Enter와 이어지지 않는다.
    Button MakeSecondaryButton(Transform parent, string label, Action onClick)
    {
        var b = MakeButton(parent, label, FlowTuning.SecondaryFontSize, onClick);
        SetButtonColors(b, FlowTuning.SecondaryColor, FlowTuning.SecondaryHover);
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
        if (EnterBelongsToInput(kb)) return;
        b.onClick.Invoke();
    }

    // 글 입력칸이 포커스를 가진 동안 Enter는 줄바꿈이다(입력칸은 여러 줄). 제출은 버튼, Ctrl/Cmd+Enter,
    // 또는 입력칸 밖을 누른 뒤의 Enter. 한글을 조합 중이면 Ctrl/Cmd+Enter도 받지 않는다(조합 확정용 Enter).
    bool EnterBelongsToInput(UnityEngine.InputSystem.Keyboard kb)
    {
        if (activeInput == null || !activeInput.isFocused) return false;
        if (!string.IsNullOrEmpty(imeComposition)) return true;
        bool modifier = kb.ctrlKey.isPressed || kb.leftCommandKey.isPressed || kb.rightCommandKey.isPressed;
        return !modifier;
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
