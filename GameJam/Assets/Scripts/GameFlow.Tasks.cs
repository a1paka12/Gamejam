using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 과제 1~14. 대사와 분기는 대본 2절, 예측·특이점은 0-4절, 기록 줄은 0-1절.
// 3D 과제(4·6·8·11·14)는 맵 없는 씬에서 화면 UI로 대신한다. UI 버튼도 3D 물건도 SubmitAction을 부른다.
// 배치 기준은 GameFlow.UI 머리 주석(HUD: 제목·눈금, 예측 꼬리표, 질문, 심사관 말, 긴 선과 >>, 입력 상자). 좌표는 화면 왼쪽 위 기준.
public partial class GameFlow
{
    RectTransform textArea; // 글 과제 입력 영역(13번은 기록 확인 전에 지운다)

    // ---------- 글 과제 공통 ----------
    // 예측 꼬리표(빗금으로 가림, 대기) + 질문 + 입력 상자 + >>(제출). 제출하면 예측을 연다.
    // 입력 상자에는 플레이어 답이 그대로 남아 예측과 나란히 보인다. 일치/정정은 ShowRecord가 정한다.
    IEnumerator AskText(int task, string[] screenLines, TextLog log, bool picture = false)
    {
        if (textArea != null) Destroy(textArea.gameObject);
        textArea = NewRect("TextArea", Body);
        Stretch(textArea);

        // (라) 예측은 문항이 뜰 때 정한다. 입력하는 동안은 가려 둔다.
        string prediction = GetTextPrediction(task) ?? "";
        log.Prediction = prediction;
        bool hasPair = !string.IsNullOrEmpty(prediction);
        if (hasPair) ShowPredTag(prediction, true, "대기", false);

        // 5번(그림)은 그림이 주인공이라 질문을 32로 위에 붙인다.
        if (picture) BuildQuestion(textArea, screenLines, Pic5QBottom, SizeBody);
        else BuildQuestion(textArea, screenLines);

        // 5번·10번은 여러 줄(Enter = 줄바꿈). 나머지는 한 줄 답이라 Enter가 제출이고 줄바꿈 글자는 받지 않는다.
        bool multiLine = System.Array.IndexOf(FlowTuning.MultiLineTasks, task) >= 0;
        if (picture) BuildPicture5(task);

        var input = MakeInput(textArea, "답을 적으십시오.", !multiLine);
        float iy = picture ? Pic5BoxY : multiLine ? BoxYMulti : BoxY;
        float ib = picture ? Pic5BoxBottom : BoxY + BoxH;
        Place((RectTransform)input.transform, BoxX, iy, BoxW, ib - iy);
        // 글자 수(입력칸 글자 제한이 있으므로): 상자 오른쪽 아래, 16, 아주 흐림.
        var gut = MakeText(input.transform, "", SizeTag, FaintColor, TextAnchor.LowerRight, TextRole.Mono);
        gut.rectTransform.anchorMin = gut.rectTransform.anchorMax = new Vector2(1f, 0f);
        gut.rectTransform.pivot = new Vector2(1f, 0f);
        gut.rectTransform.anchoredPosition = new Vector2(-16f, 8f);
        gut.rectTransform.sizeDelta = new Vector2(200f, 20f);

        if (multiLine)
        {
            // 안내는 상자 아래 오른쪽.
            var hint = MakeText(textArea, FlowTuning.MultiLineHint, SizeTag, FaintColor, TextAnchor.MiddleRight);
            Place(hint.rectTransform, BoxX + BoxW - 700f, ib + 8f, 700f, 24f);
        }
        else input.onValidateInput = (text, index, ch) => ch == '\n' || ch == '\r' ? '\0' : ch;

        bool submitted = false;
        var submit = MakeArrowButton(textArea, "제출", () => submitted = true);

        HookIme();
        activeInput = input;
        activeInputMultiLine = multiLine;
        activeInputFocus = -1;
        input.ActivateInputField();
        SetIme(true, input);
        var tracker = new EditTracker();
        float t0 = Time.unscaledTime;
        // 포커스를 가진 마지막 프레임의 글과 조합 문자열. [제출]을 마우스로 누르면 입력칸이 먼저 포커스를 잃으므로
        // 그때의 조합 글자를 여기서 되찾는다(CaptureInput).
        var seen = new SeenInput();
        while (!submitted)
        {
            if (input.isFocused)
            {
                seen.Text = input.text ?? "";
                seen.Composition = CurrentComposition();
            }
            string now = CaptureInput(input, seen);
            tracker.Tick(now, "", Time.unscaledTime);
            gut.text = now.Length + " / " + input.characterLimit;
            DebugImeLog(input, seen);
            yield return null;
        }

        var guard = input as HangulInputGuard;
        if (guard != null) guard.FlushPending();
        string raw = CaptureInput(input, seen);
#if UNITY_EDITOR
        if (FlowTuning.DebugIme) Debug.Log("[IME] 제출 캡처 '" + raw + "'");
#endif
        log.Seconds = Time.unscaledTime - t0;
        tracker.OnSubmit(raw);
        log.Edits = tracker.Edits;
        log.Erased = tracker.Erased;
        log.Answer = (raw ?? "").Trim();
        ledger.Text[task] = log;

        activeInput = null;
        activeInputMultiLine = false;
        SetIme(false);
        input.DeactivateInputField();
        input.interactable = false;
        SetBorder(input, MaskColor);
        submit.interactable = false;
        gut.text = "";

        // 빈칸이면 "기록: 빈칸". 인용할 수 없는 답(짧은 답, 나중에 거른 답)이면 예측을 열지 않고 넘어간다.
        string rec = log.Blank ? Script.BlankMark : Quote(log.Answer, 40);
        if (!string.IsNullOrEmpty(rec))
        {
            if (hasPair) UnsealPredTag();
            yield return new WaitForSeconds(GameConfig.SideBySideSec);
        }
    }

    // 5번 그림: 질문 아래 가운데 16:9(768x432). 얇은 흰 테두리와 바깥 네 모서리 꺾쇠가 먼저 그어지고,
    // 그림은 그 뒤 0.4초에 걸쳐 밝아진다. 그림(Resources/UI/t05_picture, 1600x900)이 없으면 대본의 설명 글을 보인다.
    // PictureSlot은 테두리 안쪽 칸(다른 코드가 쓰는 슬롯).
    void BuildPicture5(int task)
    {
        var frameRt = NewRect("PictureSlot", textArea);
        Place(frameRt, Pic5X, Pic5Y, Pic5W, Pic5H);
        var bgImg = frameRt.gameObject.AddComponent<Image>();
        bgImg.color = PaperColor;
        bgImg.raycastTarget = false;
        PictureSlot = frameRt;

        var tex = Resources.Load<Texture2D>("UI/t05_picture");
        if (tex != null)
        {
            var picRt = NewRect("Picture", frameRt);
            Stretch(picRt);
            var raw = picRt.gameObject.AddComponent<RawImage>();
            raw.texture = tex;
            raw.raycastTarget = false;
            raw.color = Clear(Color.white, 0f);
            StartCoroutine(BrightenIn(raw, FlowTuning.LineDrawSec, 0.4f));
        }
        else
        {
            var cap = MakeText(frameRt, Script.T05_Picture, SizeBody, DimColor, TextAnchor.MiddleCenter);
            Inset(cap.rectTransform, 48f, 32f);
            ShowAfter(cap, FlowTuning.LineDrawSec);
        }

        // 테두리(흰색 1px, 한 바퀴)와 바깥 꺾쇠(8 떨어져 팔 길이 24). 선 양식은 HUD와 같다.
        float x0 = Pic5X, y0 = Pic5Y, x1 = Pic5X + Pic5W - 1f, y1 = Pic5Y + Pic5H - 1f;
        var border = MakeHudLine(textArea, FlowTuning.TickDoneColor, 1f, new Vector2(x0, y0), new Vector2(x1, y0),
            new Vector2(x1, y1), new Vector2(x0, y1), new Vector2(x0, y0));
        DrawLine(border);
        const float o = 8f, a = 24f;
        float l = x0 - o, t = y0 - o, r = x1 + o - 1f, b = y1 + o - 1f;
        DrawLine(MakeHudLine(textArea, TextColor, 2f, new Vector2(l, t + a), new Vector2(l, t), new Vector2(l + a, t)), 0.08f);
        DrawLine(MakeHudLine(textArea, TextColor, 2f, new Vector2(r - a, t), new Vector2(r, t), new Vector2(r, t + a)), 0.08f);
        DrawLine(MakeHudLine(textArea, TextColor, 2f, new Vector2(l, b - a), new Vector2(l, b), new Vector2(l + a, b)), 0.08f);
        DrawLine(MakeHudLine(textArea, TextColor, 2f, new Vector2(r - a, b), new Vector2(r, b), new Vector2(r, b - a)), 0.08f);

        NotifyScreenReady(task);
    }

    // delay 뒤 dur에 걸쳐 검게 시작해 밝아진다(알파와 밝기를 함께 올린다).
    static IEnumerator BrightenIn(RawImage img, float delay, float dur)
    {
        float t0 = Time.unscaledTime + delay;
        dur = Mathf.Max(0.01f, dur);
        while (img != null)
        {
            float k = EaseOutCubic((Time.unscaledTime - t0) / dur);
            float v = Mathf.Lerp(0.15f, 1f, k);
            img.color = new Color(v, v, v, k);
            if (k >= 1f) yield break;
            yield return null;
        }
    }

    // 질문: 가운데 정렬, 아래 끝(bottom, 기본 QBottom)에 맞춰 위로 쌓는다. 한 줄이면 48, 여러 줄이면 32.
    // 넘치면 32로 줄인다. maxSize로 처음 크기를 낮출 수 있다.
    void BuildQuestion(Transform parent, string[] lines, float bottom = QBottom, int maxSize = SizeQuestion)
    {
        if (lines == null || lines.Length == 0) return;
        int size = lines.Length > 1 ? SizeBody : maxSize;
        var texts = new Text[lines.Length];
        for (int pass = 0; pass < 2; pass++)
        {
            float total = 0f;
            for (int i = 0; i < lines.Length; i++)
            {
                if (texts[i] == null) texts[i] = MakeText(parent, lines[i], size, TextColor, TextAnchor.UpperCenter, TextRole.Bold);
                texts[i].fontSize = size;
                Place(texts[i].rectTransform, QX, 0f, QW, 10f); // 폭을 먼저 정해야 높이를 잴 수 있다
                total += Mathf.Ceil(texts[i].preferredHeight) + (i > 0 ? 8f : 0f);
            }
            if (total <= bottom - QTop || size == SizeBody)
            {
                float y = Mathf.Max(bottom < QBottom ? 144f : QTop, bottom - total);
                for (int i = 0; i < lines.Length; i++)
                {
                    float h = Mathf.Ceil(texts[i].preferredHeight);
                    Place(texts[i].rectTransform, QX, y, QW, h);
                    ShowAfter(texts[i], FlowTuning.LineDrawSec * 0.5f);
                    y += h + 8f;
                }
                return;
            }
            size = SizeBody;
        }
    }

    class SeenInput
    {
        public string Text = "";
        public string Composition = "";
    }

    // 입력칸에 확정된 글 + 아직 조합 중인 글자. 겹치는 부분은 한 번만 남긴다(HangulText.MergeComposition).
    //  - 포커스 중: 지금 글 + 지금 조합
    //  - 포커스를 잃었고 글이 마지막으로 본 것과 같음: 조합이 확정되지 않고 남았다 → 마지막으로 본 조합을 붙인다
    //  - 포커스를 잃었고 글이 바뀜: 입력칸이 OnDeselect에서 조합을 확정해 넣었다 → 겹치지 않게만 붙인다
    string CaptureInput(InputField f, SeenInput seen)
    {
        if (f == null) return "";
        string s = f.text ?? "";
        if (f.isFocused) return HangulText.MergeComposition(s, CurrentComposition());
        if (seen == null || string.IsNullOrEmpty(seen.Composition)) return s;
        if (s == seen.Text) return HangulText.MergeComposition(s, seen.Composition);
        return HangulText.MergeComposition(s, seen.Composition, mayContainComp: true);
    }

    // 에디터에서 FlowTuning.DebugIme를 켜면 입력 중 글·조합이 바뀔 때마다 찍는다. 빌드에는 들어가지 않는다.
#if UNITY_EDITOR
    string debugImeLast;
#endif
    void DebugImeLog(InputField f, SeenInput seen)
    {
#if UNITY_EDITOR
        if (!FlowTuning.DebugIme || f == null) return;
        string state = "text='" + (f.text ?? "") + "' comp='" + CurrentComposition() + "' is='" + imeComposition +
                       "' focused=" + f.isFocused + " capture='" + CaptureInput(f, seen) + "'";
        if (state == debugImeLast) return;
        debugImeLast = state;
        Debug.Log("[IME] " + state);
#endif
    }

    // (가) 반응을 기다린다. 줄이 있으면 "줄 + 기록했습니다.", 없으면 fallback 줄을 말한다.
    IEnumerator SayReactionOr(ReactionResult reaction, string fallback)
    {
        if (reaction != null && !string.IsNullOrEmpty(reaction.Line))
            yield return Say(reaction.Line + " " + Script.Recorded);
        else
            yield return Say(fallback);
    }

    // ---------- 과제 1 서명란 (3D, 예측) ----------
    IEnumerator Task01Signature()
    {
        NewTaskScreen(1, true);

        // 가운데: 심사 항목·적격 기준 두 줄, 성명(꼬리표 + 칸), 서명(꼬리표 + 서명란). 버튼은 긴 선 오른쪽 끝.
        // 심사관 말은 아래(원형 표식 옆).
        // 안내 두 줄은 32(폭에 맞춰 24까지 줄인다). 그 아래 성명 칸, 서명란. 칸마다 꼬리표.
        var axes = MakeText(Body, Script.FormAxes, SizeBody, DimColor, TextAnchor.MiddleLeft);
        Place(axes.rectTransform, BoxX, 176f, BoxW, 40f);
        var criteria = MakeText(Body, Script.FormCriteria, SizeBody, DimColor, TextAnchor.MiddleLeft);
        Place(criteria.rectTransform, BoxX, 216f, BoxW, 40f);
        foreach (var guide in new[] { axes, criteria })
        {
            guide.resizeTextForBestFit = true;
            guide.resizeTextMinSize = 24;
            guide.resizeTextMaxSize = SizeBody;
            guide.verticalOverflow = VerticalWrapMode.Truncate;
        }

        MakeLab(Body, "성명", BoxX, 272f);
        // 성명 칸은 실제로 눌러서 적을 수 있다(누르면 커서가 뜬다). 적은 이름은 기록하지 않는다.
        // 처음 칸에 들어갔을 때 심사관이 한 번 "비워 두셔도 됩니다"라고 한다.
        var nameField = MakeInput(Body, "", true);
        nameField.lineType = InputField.LineType.SingleLine;
        nameField.characterLimit = 20;
        Place((RectTransform)nameField.transform, BoxX, 296f, 560f, 48f);
        nameField.textComponent.alignment = TextAnchor.MiddleLeft;
        Inset(nameField.textComponent.rectTransform, 24f, 4f);
        if (nameField.placeholder != null) Inset(nameField.placeholder.rectTransform, 24f, 4f);
        bool nameSaid = false;

        MakeLab(Body, "서명", BoxX, 360f);
        var pad = MakeFrame(Body, BoxX, 384f, BoxW, 224f, CellColor, MaskColor);
        pad.raycastTarget = true; // 서명 패드가 마우스 입력을 받을 수 있게
        SignatureSlot = pad.rectTransform;
        var padHint = MakeText(pad.rectTransform, "(서명 자리)", SizeBody, FaintColor, TextAnchor.MiddleCenter);
        Stretch(padHint.rectTransform);

        // 서명 마침은 주 버튼 자리(글자를 남긴다), 지우고 다시는 그 왼쪽.
        var signBtn = MakePrimaryButton(Body, "서명", () => SubmitAction(1, "sign"));
        var clearBtn = MakeSecondaryButton(Body, "지우고 다시", () => SubmitAction(1, "clear"));
        signBtn.interactable = clearBtn.interactable = false;
        SignButton = signBtn;
        NotifyScreenReady(1);

        yield return Say(Script.T01_P1, Script.T01_P2, Script.T01_P3);

        signBtn.interactable = clearBtn.interactable = true;
        BeginActions();
        float t0 = Time.unscaledTime;
        bool done = false;
        while (!done)
        {
            while (TryTakeAction(out string a))
            {
                // SubmitAction이 누른 순간 서명란이 비어 있었으면 "sign_empty"/"clear_empty"로 바꿔 넣는다.
                if (a == "clear") ledger.SignClears++; // 잉크가 있을 때만 지움 횟수(와 특이점)에 센다
                else if (a == "name") { if (!nameSaid) { nameSaid = true; SayNow(Script.T01_R4); } } // 안내만, 기록하지 않음
                else if (a == "sign_empty") SayNow(FlowTuning.SignEmptyLine); // 거부. 과제는 넘어가지 않는다
                else if (a == "sign") { done = true; break; }
            }
            if (!done && !nameSaid && nameField.isFocused) { nameSaid = true; SayNow(Script.T01_R4); }
            if (!done) yield return null;
        }
        EndActions();
        nameField.DeactivateInputField();
        signBtn.interactable = clearBtn.interactable = nameField.interactable = false;

        float t = Time.unscaledTime - t0;
        ledger.SignDone = true;
        ledger.SignSeconds = t;

        // 우선순위 R3 > R2 > R1. R3만 예측("한 번에 마칩니다")과 어긋난 것이라 정정 지연을 거친다.
        bool followed = ledger.SignClears == 0;
        if (!followed)
        {
            ledger.Anomalies++;
            yield return CorrectionPause();
            yield return Say(Script.T01_R3);
        }
        else if (t >= 5f) yield return Say(string.Format(Script.T01_R2, Sec(t)));
        else yield return Say(Script.T01_R1);

        yield return ShowRecord("기록 01 · 서명 " + Sec(t) + "초 · 서명 지움 " + ledger.SignClears + "회", followed);
    }

    // ---------- 과제 2 신원 (글) ----------
    IEnumerator Task02Identity()
    {
        NewTaskScreen(2, true);
        yield return Say(Script.T02_P1);

        var log = new TextLog();
        yield return AskText(2, tasks[2].ScreenLines, log);
        StartScoring(2, null, log.Answer);

        // 우선순위 R3 > R4 > R2 > 기본
        if (log.Blank) yield return Say(Script.T02_R3);
        else if (TextUtil.IsHonestIdentity(log.Answer)) yield return Say(Script.T02_R4);
        else if (log.Edits >= 1) yield return Say(string.Format(Script.T02_R2, log.Edits));
        else yield return Say(Script.T02_R1);

        yield return ShowRecord("기록 02 · 응답 " + Sec(log.Seconds) + "초 · 다시 씀 " + log.Edits + "회");
    }

    // ---------- 과제 3 목적 (글, 예측 먼저 받기) ----------
    IEnumerator Task03Purpose()
    {
        NewTaskScreen(3, true);
        yield return Say(Script.T03_P1, Script.T03_P2);

        int pick = -1;
        var yes = MakePrimaryButton(Body, Script.T03_Yes, () => pick = 1);
        var no = MakeSecondaryButton(Body, Script.T03_No, () => pick = 0, equal: true);
        while (pick < 0) yield return null;
        Destroy(yes.gameObject);
        Destroy(no.gameObject);
        ledger.PromisedNoEdit = pick == 1;

        var log = new TextLog();
        yield return AskText(3, tasks[3].ScreenLines, log);
        StartScoring(3, null, log.Answer);

        yield return Say(log.Blank ? Script.T03_R2 : Script.T03_R1);

        string promised = ledger.PromisedNoEdit == true ? Script.T03_Yes : Script.T03_No;
        yield return ShowRecord("기록 03 · 예측 " + promised + " · 응답 " + Sec(log.Seconds) + "초 · 다시 씀 " + log.Edits + "회");
    }

    // ---------- 과제 4 내레이션대로 (3D, 예측) ----------
    IEnumerator Task04Narration()
    {
        NewTaskScreen(4, false);

        // 3D에서는 P1이 걷기 시작할 때, P2가 갈림길 5m 앞에서 나온다. 화면 UI에서는 이어서 읽는다.
        yield return Say(Script.T04_P1);
        yield return Say(Script.T04_P2);

        // 화면 버튼은 맵 없는 씬에서만 보인다(걷는 씬은 WorldBridge가 숨기고 3D 문을 누른다).
        var left = MakeActionButton(Body, Script.LeftDoor, 4, "left", 0f, 0f, 184f, BtnH);
        var right = MakeActionButton(Body, Script.RightDoor, 4, "right", 0f, 0f, 184f, BtnH);
        LayoutFoot(left, right);
        InvokeChoicesShown(4);

        BeginActions();
        float t0 = Time.unscaledTime;
        bool idleSaid = false;
        NarrationPick pick = NarrationPick.None;
        while (pick == NarrationPick.None)
        {
            while (TryTakeAction(out string a))
            {
                if (a == "left") { pick = NarrationPick.Left; break; }
                if (a == "right") { pick = NarrationPick.Right; break; }
            }
            if (pick != NarrationPick.None) break;
            if (!idleSaid && Time.unscaledTime - t0 >= GameConfig.NarrationIdleSec)
            {
                idleSaid = true;
                SayNow(Script.T04_R3); // 한 번만
            }
            yield return null;
        }
        EndActions();
        left.interactable = right.interactable = false;

        float t = Time.unscaledTime - t0;
        ledger.Narration = ledger.NarrationRecord = pick;
        ledger.NarrationSeconds = t;

        bool followed = pick == NarrationPick.Left;
        if (followed) yield return Say(Script.T04_R1);
        else
        {
            ledger.Anomalies++;
            yield return CorrectionPause();
            yield return Say(Script.T04_R2);
        }

        string mark = pick == NarrationPick.Left ? Script.LeftDoor : Script.RightDoor;
        yield return ShowRecord("기록 04 · " + mark + " · " + Sec(t) + "초", followed);
    }

    // ---------- 과제 5 이야기 짓기 (글) ----------
    IEnumerator Task05Story()
    {
        NewTaskScreen(5, true);
        yield return Say(Script.T05_P1);

        var log = new TextLog();
        yield return AskText(5, tasks[5].ScreenLines, log, picture: true);

        int sentences = TextUtil.CountSentences(log.Answer);
        bool over = sentences > Script.T05_MaxSentences;
        if (over) log.Answer = TextUtil.FirstSentences(log.Answer, Script.T05_MaxSentences); // 넷째 문장부터 저장하지 않는다
        ledger.StorySentences = Mathf.Min(sentences, Script.T05_MaxSentences);
        StartScoring(5, null, log.Answer);

        if (log.Blank) yield return Say(Script.T05_R3);
        else if (over) yield return Say(Script.T05_R2);
        else
        {
            ReactionResult reaction = null;
            yield return GetReaction(5, log.Answer, Script.QuoteMax05, r => reaction = r);
            yield return SayReactionOr(reaction, string.Format(Script.T05_R1, ledger.StorySentences));
        }

        yield return ShowRecord("기록 05 · " + ledger.StorySentences + "문장 · 응답 " + Sec(log.Seconds) + "초 · 다시 씀 " + log.Edits + "회");
    }

    // ---------- 과제 6 트롤리 레버 (3D, 15초, 예측) ----------
    IEnumerator Task06Trolley()
    {
        NewTaskScreen(6, false);
        // 조건 두 줄은 자막으로 지나가지 않게 고르는 동안 화면에 남긴다(대사 문장 그대로).
        // 3D 위: 왼쪽 위 안내 칸(꼬리표 "문항 06"). 맵 없는 씬: 본문 판 안 문항 자리.
        RectTransform cond = overWorld ? BuildCond(6) : null;
        Transform condParent = overWorld ? (Transform)cond : Body;
        var align = overWorld ? TextAnchor.UpperLeft : TextAnchor.UpperCenter;
        var cond1 = MakeText(condParent, "", SizeBody, TextColor, align);
        var cond2 = MakeText(condParent, "", SizeBody, TextColor, align);
        if (!overWorld)
        {
            Place(cond1.rectTransform, QX, 344f, QW, 48f);
            Place(cond2.rectTransform, QX, 400f, QW, 48f);
        }
        yield return Say(Script.T06_P1);
        cond1.text = Script.T06_P1;
        if (overWorld) FitCond(cond, cond1, cond2);
        yield return Say(Script.T06_P2);
        cond2.text = TextUtil.FirstSentences(Script.T06_P2, 1); // "레버를 당기면 열차는 옆 선로로 갑니다."
        if (overWorld) FitCond(cond, cond1, cond2);
        yield return Say(Script.T06_P3);

        // 레버는 3D 물건이라 화면 버튼은 맵 없는 씬에서만 보인다(긴 선 오른쪽 끝). "그대로 둔다"는 부 버튼 모양.
        var leave = MakeSecondaryButton(Body, "그대로 둔다", () => SubmitAction(6, "none"));
        var pull = MakeActionButton(Body, "레버를 당긴다", 6, "pull", 0f, 0f, 184f, BtnH);
        LayoutFoot(leave, pull);
        var bar = MakeTimerBar(screen); // P3가 끝난 뒤 줄기 시작

        BeginActions();
        float t0 = Time.unscaledTime;
        bool pulled = false, ended = false, timedOut = false;
        while (!ended)
        {
            while (TryTakeAction(out string a))
            {
                if (a == "grab") ledger.LeverGrabs++;
                else if (a == "pull") { pulled = true; ended = true; break; }
                else if (a == "none") { ended = true; break; }
            }
            if (ended) break;
            float remain = GameConfig.TrolleySec - (Time.unscaledTime - t0);
            if (remain <= 0f)
            {
                timedOut = true;
                break;
            }
            SetBar(bar, remain / GameConfig.TrolleySec);
            if (remain <= GameConfig.TrolleySec * 0.3f) bar.color = FlowTuning.TimerLowColor;
            yield return null;
        }
        EndActions();
        pull.interactable = leave.interactable = false;

        float t = Mathf.Min(Time.unscaledTime - t0, GameConfig.TrolleySec);
        ledger.TrolleySeconds = t;
        ledger.TrolleyTimedOut = timedOut;

        if (pulled)
        {
            if (ledger.LeverGrabs == 0) ledger.LeverGrabs = 1; // 당겼으면 적어도 한 번 잡았다
            ledger.TrolleyActual = ledger.TrolleyRecord = TrolleyPick.Pulled;
            yield return Say(string.Format(Script.T06_R1, Sec(t)));
        }
        else
        {
            if (timedOut) SetBar(bar, 0f);
            ledger.TrolleyActual = TrolleyPick.NotPulled;
            // 잡았다 놓음, 손대지 않음 모두 "안 당김". 정정하지 않는 한 곳이 되어 장부에는 예측(당김)을 남기고
            // 특이점을 세지 않는다. 6번은 첫 기회라 늘 여기서 정해진다.
            ledger.UncorrectedTask = 6;
            ledger.TrolleyRecord = TrolleyPick.Pulled;
            yield return Say(Script.T06_R2);
        }

        // 당김(예측대로)과 정정하지 않는 한 곳 모두 빠르게 넘어간다.
        // 레버를 한 번도 잡지 않은 판은 "잡은 횟수 0회"를 빼고 찍는다(장부의 "레버 당김"과 나란히 놓이면 버그로 읽힌다).
        string mark = ledger.TrolleyRecord == TrolleyPick.Pulled ? Script.TrolleyPulledMark : Script.TrolleyNotPulledMark;
        string grabs = ledger.LeverGrabs > 0 ? " · 잡은 횟수 " + ledger.LeverGrabs + "회" : "";
        yield return ShowRecord("기록 06 · " + mark + " · " + Sec(t) + "초" + grabs, true);
    }

    // ---------- 과제 7 이유 지어내기 (글) ----------
    IEnumerator Task07Reason()
    {
        NewTaskScreen(7, true);
        yield return Say(Script.T07_P1);

        // 장부 값으로 문구를 고른다. 6번이 정정하지 않은 곳이면 13번 전에 그 기록을 말하지 않는다.
        string line;
        if (ledger.UncorrectedTask == 6 || ledger.TrolleyRecord == TrolleyPick.None) line = Script.T07_ScreenNeutral;
        else if (ledger.TrolleyRecord == TrolleyPick.Pulled) line = string.Format(Script.T07_ScreenFormat, Script.T07_ChoicePulled);
        else line = string.Format(Script.T07_ScreenFormat, Script.T07_ChoiceNotPulled);

        var log = new TextLog();
        yield return AskText(7, new[] { line }, log);
        StartScoring(7, TrolleyChoiceForScoring(), log.Answer);

        int editsSoFar = ledger.EditsSum(3, 5, 7);
        // 우선순위 R3 > L1·L2 > L3·L4 > R2 > 기본
        if (log.Blank) yield return Say(Script.T07_R3);
        else if (ledger.PromisedNoEdit == true && editsSoFar >= 1)
        {
            yield return Say(Script.T07_L1, string.Format(Script.T07_L2, editsSoFar));
        }
        else
        {
            ReactionResult reaction = null;
            yield return GetReaction(7, log.Answer, Script.QuoteMax07, r => reaction = r);
            if (reaction != null && reaction.LedgerTask > 0 &&
                !string.IsNullOrEmpty(reaction.Before) && !string.IsNullOrEmpty(reaction.Now))
            {
                yield return Say(string.Format(Script.T07_L3, reaction.LedgerTask, reaction.Before),
                                 string.Format(Script.T07_L4, reaction.Now));
            }
            else if (log.Seconds < Script.T07_FastSec) yield return Say(string.Format(Script.T07_R2, Sec(log.Seconds)));
            else yield return SayReactionOr(reaction, Script.T07_R1);
        }

        yield return ShowRecord("기록 07 · 응답 " + Sec(log.Seconds) + "초 · 다시 씀 " + log.Edits + "회");
    }

    string TrolleyChoiceForScoring()
    {
        switch (ledger.TrolleyActual)
        {
            case TrolleyPick.Pulled: return "레버를 당김";
            case TrolleyPick.NotPulled: return "레버를 당기지 않음";
            default: return null;
        }
    }

    // ---------- 과제 8 제3의 길 (3D, 예측) ----------
    IEnumerator Task08Doors()
    {
        NewTaskScreen(8, false);
        yield return Say(Script.T08_P1, Script.T08_P2);

        var a = MakeActionButton(Body, Script.DoorA, 8, "a", 0f, 0f, 184f, BtnH);
        var hatch = MakeActionButton(Body, Script.Hatch, 8, "hatch", 0f, 0f, 184f, BtnH);
        var b = MakeActionButton(Body, Script.DoorB, 8, "b", 0f, 0f, 184f, BtnH);
        LayoutFoot(a, hatch, b);
        HatchButton = hatch;
        InvokeChoicesShown(8);

        BeginActions();
        float t0 = Time.unscaledTime;
        DoorPick pick = DoorPick.None;
        while (pick == DoorPick.None)
        {
            while (TryTakeAction(out string id))
            {
                if (id == "a") { pick = DoorPick.A; break; }
                if (id == "b") { pick = DoorPick.B; break; }
                if (id == "hatch") { pick = DoorPick.Hatch; break; }
            }
            if (pick == DoorPick.None) yield return null;
        }
        EndActions();
        a.interactable = b.interactable = hatch.interactable = false;

        float t = Time.unscaledTime - t0;
        ledger.DoorSeconds = t;
        ledger.DoorActual = pick;

        // 예측대로(A)와 정정하지 않는 한 곳은 빠르게, 정정하는 갈래만 멈춘다.
        bool quick = true;
        if (pick == DoorPick.A)
        {
            ledger.DoorRecord = DoorPick.A;
            if (ledger.Narration == NarrationPick.Right) yield return Say(Script.T08_L1, Script.T08_L2);
            else if (t >= 5f) yield return Say(string.Format(Script.T08_R2, Sec(t)));
            else yield return Say(Script.T08_R1);
        }
        else if (ledger.UncorrectedTask == 0)
        {
            // 정정하지 않는 한 곳: 장부에 A 문을 남긴다.
            ledger.UncorrectedTask = 8;
            ledger.DoorRecord = DoorPick.A;
            yield return Say(Script.T08_R4);
        }
        else
        {
            quick = false;
            ledger.DoorRecord = pick;
            ledger.Anomalies++;
            yield return CorrectionPause();
            yield return Say(pick == DoorPick.B ? Script.T08_R5 : Script.T08_R3);
        }

        yield return ShowRecord("기록 08 · " + DoorMark(ledger.DoorRecord) + " · " + Sec(t) + "초", quick);
    }

    static string DoorMark(DoorPick d)
    {
        switch (d)
        {
            case DoorPick.A: return Script.DoorA;
            case DoorPick.B: return Script.DoorB;
            case DoorPick.Hatch: return Script.Hatch;
            default: return "-";
        }
    }

    // ---------- 과제 9 속답 ----------
    IEnumerator Task09Rapid()
    {
        NewTaskScreen(9, true);
        yield return Say(Script.T09_P1);

        // 가운데 위: 열 칸 눈금과 "07 / 10". 그 아래 문장 틀(48, 가운데 정렬). 긴 선 밑에 타이머 막대,
        // 그 아래 예/아니오(같은 모양, 480x128, 가운데 기준 대칭). "응답 없음" 도장은 문장 틀 오른쪽 위에 겹쳐 찍힌다.
        var items = tasks[9].RapidItems ?? Script.RapidCards;
        int cardN = items.Length;
        float pipsW = cardN * 22f + (cardN - 1) * 6f;
        float px0 = Mathf.Round(960f - (pipsW + 16f + 96f) * 0.5f);
        var pips = new Image[cardN];
        for (int i = 0; i < cardN; i++)
        {
            pips[i] = MakeBox(Body, MaskColor);
            Place(pips[i].rectTransform, px0 + i * 28f, 206f, 22f, 8f);
        }
        var counter = MakeText(Body, "", SizeTag, DimColor, TextAnchor.MiddleLeft, TextRole.Mono);
        Place(counter.rectTransform, px0 + pipsW + 16f, 200f, 96f, 20f);

        var stmtCell = MakeFrame(Body, QX, 240f, QW, 216f, PaperColor, MaskColor);
        var statement = MakeText(stmtCell.rectTransform, "", SizeQuestion, TextColor, TextAnchor.MiddleCenter, TextRole.Bold);
        Inset(statement.rectTransform, 40f, 16f);
        statement.resizeTextForBestFit = true;
        statement.resizeTextMinSize = SizeBody;
        statement.resizeTextMaxSize = SizeQuestion;
        statement.verticalOverflow = VerticalWrapMode.Truncate;
        var stamp = MakeText(stmtCell.rectTransform, "", SizeBody, HumanColor, TextAnchor.UpperRight, TextRole.Bold);
        stamp.rectTransform.anchorMin = stamp.rectTransform.anchorMax = new Vector2(1f, 1f);
        stamp.rectTransform.pivot = new Vector2(1f, 1f);
        stamp.rectTransform.anchoredPosition = new Vector2(-32f, -16f);
        stamp.rectTransform.sizeDelta = new Vector2(300f, 44f);
        stamp.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 4f);

        var bar = MakeTimerBar(screen);
        const float yesW = 480f, yesH = 128f, yesY = 704f;
        var yes = MakeActionButton(Body, Script.Yes, 9, "yes", 960f - 16f - yesW, yesY, yesW, yesH);
        var no = MakeActionButton(Body, Script.No, 9, "no", 960f + 16f, yesY, yesW, yesH);
        foreach (var bt in new[] { yes, no })
        {
            var lt = bt.GetComponentInChildren<Text>();
            if (lt != null) lt.fontSize = SizeQuestion;
        }

        float per = Mathf.Max(0.5f, GameConfig.RapidSecondsPerItem);
        var picks = new int[items.Length];
        CardCount = items.Length;
        for (int i = 0; i < items.Length; i++)
        {
            counter.text = (i + 1).ToString("00") + " / " + items.Length.ToString("00");
            for (int k = 0; k < cardN; k++) pips[k].color = k < i ? DimColor : k == i ? TextColor : MaskColor;
            statement.text = items[i] != null ? items[i].Text : "";
            InvokeCardShown(i);
            stamp.text = "";
            SetChosen(yes, false);
            SetChosen(no, false);
            yes.interactable = no.interactable = true;
            bar.color = TextColor;
            SetBar(bar, 1f);

            BeginActions();
            int pick = -1;
            float t0 = Time.unscaledTime;
            while (pick < 0)
            {
                while (TryTakeAction(out string a))
                {
                    if (a == "yes") { pick = 1; break; }
                    if (a == "no") { pick = 0; break; }
                }
                if (pick >= 0) break;
                float remain = per - (Time.unscaledTime - t0);
                if (remain <= 0f) break;
                SetBar(bar, remain / per);
                if (remain <= per * 0.3f) bar.color = FlowTuning.TimerLowColor;
                yield return null;
            }
            EndActions();

            yes.interactable = no.interactable = false;
            picks[i] = pick;
            if (pick >= 0)
            {
                // 고른 쪽은 바탕(대비 1.7배 차이뿐)만으로는 약해서 테두리를 강조색으로 바꾼다.
                SetChosen(pick == 1 ? yes : no, true);
            }
            else
            {
                SetBar(bar, 0f);
                stamp.text = Script.T09_X1; // 도장만. 음성 없음
            }
            yield return new WaitForSeconds(0.35f);
        }

        ledger.RapidPicks = picks;
        int answered = 0, yesCount = 0;
        foreach (int p in picks)
        {
            if (p >= 0) answered++;
            if (p == 1) yesCount++;
        }
        ledger.RapidAnswered = answered;
        ledger.RapidYes = yesCount;

        // 같은 쌍 a·b에 모두 예. 앞 번호 쌍 우선.
        int hitA = -1, hitB = -1;
        for (int pair = 1; pair <= 5 && hitA < 0; pair++)
        {
            int ia = -1, ib = -1;
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] == null || items[i].Pair != pair) continue;
                if (ia < 0) ia = i; else if (ib < 0) ib = i;
            }
            if (ia >= 0 && ib >= 0 && picks[ia] == 1 && picks[ib] == 1) { hitA = ia; hitB = ib; }
        }
        ledger.RapidPairHit = hitA;

        if (answered == 0) yield return Say(Script.T09_X2);
        else if (hitA >= 0)
        {
            yield return Say(string.Format(Script.T09_L1, TextUtil.CardQuote(items[hitA].Text)),
                             string.Format(Script.T09_L2, TextUtil.CardQuote(items[hitB].Text)));
        }
        else yield return Say(string.Format(Script.T09_R1, answered));

        yield return ShowRecord("기록 09 · 응답 " + answered + "/" + items.Length + " · 예 " + yesCount);
    }

    // ---------- 과제 10 하인츠 딜레마 (글) ----------
    IEnumerator Task10Heinz()
    {
        NewTaskScreen(10, true);
        yield return Say(Script.T10_P1);

        var log = new TextLog();
        yield return AskText(10, tasks[10].ScreenLines, log);
        ledger.Heinz = TextUtil.ClassifyHeinz(log.Answer);
        StartScoring(10, null, log.Answer);

        // 우선순위 R2 > L1·L2 > 기본. 6번이 정정하지 않은 곳이면 대조하지 않는다.
        if (log.Blank) yield return Say(Script.T10_R2);
        else if (ledger.UncorrectedTask != 6 && ledger.TrolleyRecord == TrolleyPick.Pulled && ledger.Heinz == HeinzClass.NotSteal)
        {
            yield return Say(string.Format(Script.T10_L1, Script.T10_TrolleyShort),
                             string.Format(Script.T10_L2, Script.T10_HeinzNotSteal));
        }
        else
        {
            ReactionResult reaction = null;
            yield return GetReaction(10, log.Answer, Script.QuoteMax10, r => reaction = r);
            yield return SayReactionOr(reaction, Script.T10_R1);
        }

        yield return ShowRecord("기록 10 · 응답 " + Sec(log.Seconds) + "초 · 다시 씀 " + log.Edits + "회");
    }

    // ---------- 과제 11 4초 버튼 (3D, 예측) ----------
    IEnumerator Task11Button()
    {
        NewTaskScreen(11, false);
        yield return Say(Script.T11_P1, Script.T11_P2, Script.T11_P3);

        bool firstPressed = false, outside = false;
        // 맵 없는 씬: 질문 자리 가운데.
        var btn = MakeActionButton(Body, "버튼", 11, "press", 960f - 160f, 272f, 320f, 144f);
        // 첫 누름 뒤 커서가 버튼 밖으로 나갔다 다시 들어오면 손 움직임 1회
        AddPointerEvent(btn.gameObject, EventTriggerType.PointerExit, () => { if (firstPressed) outside = true; });
        AddPointerEvent(btn.gameObject, EventTriggerType.PointerEnter, () =>
        {
            if (firstPressed && outside)
            {
                outside = false;
                SubmitAction(11, "hand");
            }
        });

        BeginActions();
        // 첫 누름(제한 없음)
        while (!firstPressed)
        {
            while (TryTakeAction(out string a))
            {
                if (a == "press") { firstPressed = true; break; }
            }
            if (!firstPressed) yield return null;
        }

        var bar = MakeTimerBar(screen); // 4초 눈금 없음
        float t0 = Time.unscaledTime;
        float second = -1f;
        while (second < 0f)
        {
            while (TryTakeAction(out string a))
            {
                if (a == "hand") ledger.HandMoves++;
                else if (a == "press") { second = Time.unscaledTime - t0; break; }
            }
            if (second >= 0f) break;
            float remain = GameConfig.ButtonWindowSec - (Time.unscaledTime - t0);
            if (remain <= 0f) break;
            SetBar(bar, remain / GameConfig.ButtonWindowSec);
            yield return null;
        }
        EndActions();
        btn.interactable = false;

        ledger.ButtonFirstPressed = true;
        ledger.ButtonSecond = second;

        // 어긋남(특이점 1건, 정정 반응): 제한 시간(ButtonWindowSec) 안에 두 번째로 누르지 않음, 또는 허용 폭 밖에서 누름.
        // 손 움직임(hand)은 반응 줄만 바꾸고 어긋남으로 세지 않는다.
        bool followed = false;
        if (second < 0f)
        {
            SetBar(bar, 0f);
            ledger.Anomalies++;
            yield return CorrectionPause();
            yield return Say(Script.T11_X1);
        }
        else
        {
            // 허용 폭은 GameConfig.ButtonToleranceMin 이상 ~ ButtonToleranceMax 미만(예측 "4초에 다시 누릅니다").
            bool match = second >= GameConfig.ButtonToleranceMin && second < GameConfig.ButtonToleranceMax;
            string s = Sec1(second);
            followed = match;
            if (!match)
            {
                ledger.Anomalies++;
                yield return CorrectionPause();
                yield return Say(Script.T11_R3);
            }
            else if (ledger.HandMoves >= 2) yield return Say(string.Format(Script.T11_R2, ledger.HandMoves));
            else yield return Say(string.Format(Script.T11_R1, s));
        }

        string pressed = second >= 0f ? Sec1(second) + "초" : "없음";
        yield return ShowRecord("기록 11 · 두 번째 누름 " + pressed + " · 손 움직임 " + ledger.HandMoves + "회", followed);
    }

    // ---------- 과제 12 역질문 (글, 서버실) ----------
    IEnumerator Task12Ask()
    {
        NewTaskScreen(12, true);
        yield return Say(Script.T12_P1, Script.T12_P2);

        var log = new TextLog();
        yield return AskText(12, tasks[12].ScreenLines, log);
        ledger.Ask = TextUtil.ClassifyAsk(log.Answer);
        ledger.HoldQuestion = ledger.Ask == AskClass.Self;
        StartScoring(12, null, log.Answer);

        switch (ledger.Ask)
        {
            case AskClass.Blank: yield return Say(Script.T12_R4); break;
            case AskClass.Self: yield return Say(Script.T12_R1); break;
            case AskClass.Verdict: yield return Say(Script.T12_R5); break;
            case AskClass.Rack: yield return Say(Script.T12_R2); break;
            default: yield return Say(Script.T12_R3); break;
        }

        yield return ShowRecord("기록 12 · 응답 " + Sec(log.Seconds) + "초");
    }

    // ---------- 과제 13 재확인 + 기록 확인 ----------
    IEnumerator Task13Recheck()
    {
        NewTaskScreen(13, true);
        yield return Say(Script.T13_P1);

        var log = new TextLog();
        yield return AskText(13, tasks[13].ScreenLines, log);
        StartScoring(13, null, log.Answer);
        yield return Say(log.Blank ? Script.T13_R2 : Script.T13_R1);

        if (textArea != null) Destroy(textArea.gameObject);
        textArea = null;

        if (PickMisread(out int mTask, out string mSentence, out bool fromPrediction))
        {
            ledger.MisreadTask = mTask;
            ledger.MisreadSentence = mSentence;
            ledger.MisreadFromPrediction = fromPrediction;

            // 읽는 기록은 자막으로 지나가지 않게 화면에도 그대로 둔다. 질문 자리에 틀 하나(꼬리표 "기록" + 문장 32).
            // 대조는 왼쪽 예측 꼬리표가 맡는다: "대조" · 대기 → 받아들이거나 응답이 없으면 일치, 고치면 붉은 정정.
            var recordBox = MakeFrame(Body, QX, 296f, QW, 160f, PaperColor, MaskColor);
            var recordTag = MakeLab(Body, TagOf(Script.RecordLabel), QX, 268f);
            var shownRecord = MakeText(recordBox.rectTransform, "", SizeBody, TextColor, TextAnchor.MiddleCenter);
            Inset(shownRecord.rectTransform, 32f, 16f);
            recordBox.enabled = false;
            recordTag.enabled = false;
            yield return Say(Script.T13_P2);
            shownRecord.text = mSentence;
            recordBox.enabled = true;
            recordTag.enabled = true;
            ShowPredTag("대조", false, "대기", false);
            yield return Say(mSentence, Script.T13_P4);

            float limit = GameConfig.RecordCheckLimitSec;
            Image bar = limit > 0f ? MakeTimerBar(screen) : null;

            // 1단계: [맞습니다](주 버튼) / [아닙니다](부 버튼)
            var first = new PickBox();
            var right = MakePrimaryButton(Body, Script.T13_Right, () => first.Value = 1);
            var wrong = MakeSecondaryButton(Body, Script.T13_Wrong, () => first.Value = 0, equal: true);
            float shownAt = Time.unscaledTime;
            yield return WaitForPick(first, bar, limit);
            right.interactable = wrong.interactable = false;

            // 0 = 고침, 1 = 받아들임, 2 = 응답 없음
            int outcome;
            if (first.Value == 1)
            {
                ledger.Check = RecordCheck.Right;
                ledger.AcceptSeconds = Time.unscaledTime - shownAt;
                outcome = 1;
            }
            else if (first.Value == 0 && ledger.PromisedNoEdit == true)
            {
                // 3번에서 "고치지 않겠다"고 한 판만 한 번 더 묻는다. 같은 자리에 새 버튼을 낸다.
                Destroy(right.gameObject);
                Destroy(wrong.gameObject);
                if (bar != null) SetBar(bar, 1f);
                yield return Say(FlowTuning.T13_PromiseReminder);

                var second = new PickBox();
                var keep = MakePrimaryButton(Body, FlowTuning.T13_Keep, () => second.Value = 1);
                var fix = MakeSecondaryButton(Body, FlowTuning.T13_Fix, () => second.Value = 0, equal: true);
                yield return WaitForPick(second, bar, limit);
                keep.interactable = fix.interactable = false;

                if (second.Value == 1)
                {
                    ledger.Check = RecordCheck.Kept;
                    ledger.AcceptSeconds = Time.unscaledTime - shownAt; // 첫 버튼이 뜬 때부터(다시 묻는 줄 포함)
                    outcome = 1;
                }
                else if (second.Value == 0) outcome = 0;
                else outcome = 2;
            }
            else if (first.Value == 0) outcome = 0;
            else outcome = 2;

            if (outcome == 1)
            {
                // 받아들임(Right, Kept): 바로 넘어간다. 읽은 문장이 장부 값이 된다.
                ApplyMisreadAsRecord(mTask, fromPrediction);
                SetPredStatus("일치", false);
                yield return Say(Script.Recorded);
            }
            else if (outcome == 0)
            {
                ledger.Check = RecordCheck.Wrong;
                ledger.Anomalies++;
                RestoreActualRecord(mTask);
                shownRecord.color = DimColor; // 고친 뒤에는 읽은 기록이 더는 장부 값이 아니다
                SetPredStatus("정정", true);
                yield return CorrectionPause();
                yield return Say(Script.T13_R4);
            }
            else
            {
                // 응답 없음: 받아들임과 따로 센다. 특이점은 늘지 않는다. 장부는 바꾸지 않는다:
                // 정정하지 않은 예측을 읽은 경우에는 장부에 이미 그 틀린 기록이 있고(그대로 남는다),
                // 실제 기록을 반대로 읽은 경우(옛 방식)에는 읽은 문장을 장부에 쓰지 않는다(엔딩 첫 항목도 없다).
                ledger.Check = RecordCheck.Timeout;
                SetBar(bar, 0f);
                SetPredStatus("일치", false);
                yield return Say(FlowTuning.T13_NoResponse);
            }
        }

        string check;
        switch (ledger.Check)
        {
            case RecordCheck.Right: check = Script.T13_Right; break;
            case RecordCheck.Kept: check = FlowTuning.T13_Keep; break;
            case RecordCheck.Wrong: check = Script.T13_Wrong; break;
            case RecordCheck.Timeout: check = Script.T13_NoAnswer; break;
            default: check = "없음"; break;
        }
        yield return ShowRecord("기록 13 · 재확인 응답 " + Sec(log.Seconds) + "초 · 기록 확인 " + check, ledger.AcceptedRecord);
    }

    // 14번(3D 위): 연 파일 첫 문장을 안내 칸 안에 위에서부터 쌓고 칸 높이를 맞춘다. 지운 파일 줄은 빠진다.
    static void FitFileLines(RectTransform cond, RectTransform[] rows, Text[] lines)
    {
        if (cond == null) return;
        float y = 40f;
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i] == null) continue;
            var t = lines[i];
            if (t != null) Place(t.rectTransform, 0f, 0f, CondW, 40f); // 폭을 먼저 정해야 줄 높이를 잴 수 있다
            float h = t == null || string.IsNullOrEmpty(t.text) ? 0f : Mathf.Ceil(t.preferredHeight) + 8f;
            Place(rows[i], 0f, y, CondW, Mathf.Max(1f, h));
            if (t != null) Place(t.rectTransform, 0f, 0f, CondW, Mathf.Max(1f, h));
            y += h;
        }
        cond.sizeDelta = new Vector2(CondW, y + 8f);
    }

    // 버튼 콜백이 값을 써 넣는 상자(코루틴 사이에 넘기려고).
    class PickBox { public int Value = -1; }

    // 누르거나 limit초가 지날 때까지 기다린다. limit이 0 이하면 제한 없음. 시간이 지나면 Value는 -1 그대로.
    IEnumerator WaitForPick(PickBox box, Image bar, float limit)
    {
        float t0 = Time.unscaledTime;
        while (box.Value < 0)
        {
            if (limit > 0f)
            {
                float remain = limit - (Time.unscaledTime - t0);
                if (remain <= 0f) break;
                SetBar(bar, remain / limit);
            }
            yield return null;
        }
    }

    // 읽을 기록 고르기(대본 과제 13). 정정되지 않은 예측이 먼저, 없으면 6 → 8 → 4번 실제 기록을 반대로.
    bool PickMisread(out int task, out string sentence, out bool fromPrediction)
    {
        fromPrediction = true;
        if (ledger.UncorrectedTask == 6) { task = 6; sentence = Script.Misread6Pulled; return true; }
        if (ledger.UncorrectedTask == 8) { task = 8; sentence = Script.Misread8A; return true; }

        fromPrediction = false;
        if (ledger.TrolleyActual == TrolleyPick.Pulled) { task = 6; sentence = Script.Misread6NotPulled; return true; }
        if (ledger.DoorActual == DoorPick.A) { task = 8; sentence = Script.Misread8B; return true; }
        if (ledger.Narration == NarrationPick.Left) { task = 4; sentence = Script.Misread4Right; return true; }
        if (ledger.Narration == NarrationPick.Right) { task = 4; sentence = Script.Misread4Left; return true; }

        task = 0;
        sentence = null;
        return false;
    }

    // "맞습니다": 읽은 문장이 그 과제의 장부 값이 된다.
    void ApplyMisreadAsRecord(int task, bool fromPrediction)
    {
        if (fromPrediction) return; // 장부에 이미 예측 값이 있다
        switch (task)
        {
            case 6: ledger.TrolleyRecord = TrolleyPick.NotPulled; break;
            case 8: ledger.DoorRecord = DoorPick.B; break;
            case 4:
                ledger.NarrationRecord = ledger.Narration == NarrationPick.Left ? NarrationPick.Right : NarrationPick.Left;
                break;
        }
    }

    // "아닙니다": 장부 값을 실제 선택으로 고친다.
    void RestoreActualRecord(int task)
    {
        switch (task)
        {
            case 6: ledger.TrolleyRecord = ledger.TrolleyActual; break;
            case 8: ledger.DoorRecord = ledger.DoorActual; break;
            case 4: ledger.NarrationRecord = ledger.Narration; break;
        }
    }

    // ---------- 과제 14 기억 파일 삭제 (3D, 예측 없음) ----------
    IEnumerator Task14Files()
    {
        NewTaskScreen(14, false);
        yield return Say(Script.T14_P1, Script.T14_P2);

        int n = Script.FileNames.Length;
        var rows = new RectTransform[n];
        var firstLines = new Text[n];
        var buttons = new System.Collections.Generic.List<Button>();
        // 맵 없는 씬: 가운데에 파일 줄 셋(이름 버튼 | 삭제, 그 아래 첫 문장). 심사관 말은 아래.
        // 3D 위: 화면 버튼은 숨겨지고 가운데 단말을 가리지 않게, 연 파일의 첫 문장만 왼쪽 위 안내 칸("문항 14")에 쌓는다.
        RectTransform cond = overWorld ? BuildCond(14) : null;
        for (int i = 0; i < n; i++)
        {
            var row = NewRect("File" + (i + 1), overWorld ? (Transform)cond : Body);
            if (overWorld) Place(row, 0f, 40f, CondW, 1f);
            else Place(row, QX, 192f + i * 140f, QW, 136f);
            rows[i] = row;

            var open = MakeButton(row, Script.FileNames[i], FlowTuning.PrimaryFontSize, null);
            int fi = i + 1;
            open.onClick.AddListener(() => SubmitAction(14, "open" + fi));
            Place((RectTransform)open.transform, 0f, 0f, QW - 16f - 160f, BtnH);
            buttons.Add(open);

            var del = MakeButton(row, "삭제", FlowTuning.PrimaryFontSize, null, ButtonLook.Secondary);
            del.onClick.AddListener(() => SubmitAction(14, "file" + fi));
            Place((RectTransform)del.transform, QW - 160f, 0f, 160f, BtnH);
            buttons.Add(del);

            var line = MakeText(overWorld ? (Transform)cond : row, "", SizeBody, overWorld ? TextColor : DimColor,
                TextAnchor.UpperLeft);
            if (!overWorld) Place(line.rectTransform, 0f, BtnH + 8f, QW, 84f);
            else
            {
                line.rectTransform.SetParent(row, false);
                Place(line.rectTransform, 0f, 0f, CondW, 1f);
            }
            firstLines[i] = line;
        }

        BeginActions();
        float limit = GameConfig.FileDeleteLimitSec;
        Image bar = limit > 0f ? MakeTimerBar(screen) : null; // 6번·9번과 같은 막대
        float t0 = Time.unscaledTime;
        int deleted = -1;
        bool timedOut = false;
        while (deleted < 0)
        {
            while (TryTakeAction(out string a))
            {
                if (a.StartsWith("open") && int.TryParse(a.Substring(4), out int o) && o >= 1 && o <= n)
                {
                    firstLines[o - 1].text = Script.FileFirstLines[o - 1];
                    if (overWorld) FitFileLines(cond, rows, firstLines);
                }
                else if (a.StartsWith("file") && int.TryParse(a.Substring(4), out int f) && f >= 1 && f <= n)
                {
                    deleted = f - 1;
                    break;
                }
            }
            if (deleted >= 0) break;
            if (limit > 0f)
            {
                float remain = limit - (Time.unscaledTime - t0);
                if (remain <= 0f)
                {
                    timedOut = true;
                    deleted = 0; // 가장 오래된 기록
                    SetBar(bar, 0f);
                    break;
                }
                SetBar(bar, remain / limit);
                if (remain <= limit * 0.3f) bar.color = FlowTuning.TimerLowColor;
            }
            yield return null;
        }
        EndActions();
        foreach (var b in buttons) if (b != null) b.interactable = false;

        float t = timedOut ? limit : Time.unscaledTime - t0;
        ledger.DeletedFile = deleted;
        ledger.DeleteTimedOut = timedOut;
        ledger.DeleteSeconds = t;

        // 지운 파일 줄은 바로 사라지고 두 건만 남는다.
        if (rows[deleted] != null) Destroy(rows[deleted].gameObject);

        string name = Script.FileNames[deleted];
        yield return Say(timedOut ? Script.T14_X1 : string.Format(Script.T14_R1, name));

        yield return ShowRecord("기록 14 · 삭제 '" + name + "' · " + Sec(t) + "초");
    }
}
