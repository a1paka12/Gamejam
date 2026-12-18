using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 과제 1~14. 대사와 분기는 대본 2절, 예측·특이점은 0-4절, 기록 줄은 0-1절.
// 3D 과제(1·4·6·8·11·14)는 지금 화면 UI로 대신한다. UI 버튼도 3D 물건도 SubmitAction을 부른다.
public partial class GameFlow
{
    RectTransform textArea; // 글 과제 입력 영역(13번은 기록 확인 전에 지운다)

    // ---------- 글 과제 공통 ----------
    // 예측 칸(가려짐) + 문항 + 입력칸 + 제출. 제출하면 예측·기록 두 줄을 나란히 보여 준다.
    IEnumerator AskText(int task, string[] screenLines, TextLog log, bool picture = false)
    {
        if (textArea != null) Destroy(textArea.gameObject);
        textArea = NewRect("TextArea", screen);
        Stretch(textArea);

        // (라) 예측은 문항이 뜰 때 정한다. 입력하는 동안은 가려 둔다.
        string prediction = GetTextPrediction(task) ?? "";
        log.Prediction = prediction;

        var predLabel = MakeText(textArea, Script.PredictLabel.TrimEnd(), 28, DimColor, TextAnchor.UpperLeft);
        Place(predLabel.rectTransform, Left, 188f, 110f, 38f);
        var mask = MakeBox(textArea, MaskColor);
        Place(mask.rectTransform, Left + 102f, 194f, 520f, 28f);
        var predText = MakeText(textArea, "", 28, TextColor, TextAnchor.UpperLeft);
        Place(predText.rectTransform, Left, 188f, ContentWidth, 38f);
        var recText = MakeText(textArea, "", 28, TextColor, TextAnchor.UpperLeft);
        Place(recText.rectTransform, Left, 230f, ContentWidth, 38f);

        float y = 290f;
        if (screenLines != null)
        {
            foreach (var line in screenLines)
            {
                var t = MakeText(textArea, line, 34, TextColor, TextAnchor.UpperLeft);
                Place(t.rectTransform, Left, y, ContentWidth, 46f);
                y += 48f;
            }
        }
        y += 16f;

        float ix = Left, iw = ContentWidth;
        const float ih = 240f;
        if (picture)
        {
            var pic = MakeBox(textArea, PaperColor);
            Place(pic.rectTransform, Left, y, 360f, ih);
            PictureSlot = pic.rectTransform;
            var cap = MakeText(pic.rectTransform, Script.T05_Picture, 22, DimColor, TextAnchor.MiddleCenter);
            Inset(cap.rectTransform, 20f, 20f);
            ix = Left + 390f;
            iw = ContentWidth - 390f;
            NotifyScreenReady(task);
        }

        var input = MakeInput(textArea, "답을 적으십시오.");
        Place((RectTransform)input.transform, ix, y, iw, ih);

        // 5번·10번은 여러 줄(Enter = 줄바꿈). 나머지는 한 줄 답이라 Enter가 제출이고 줄바꿈 글자는 받지 않는다.
        bool multiLine = System.Array.IndexOf(FlowTuning.MultiLineTasks, task) >= 0;
        if (multiLine)
        {
            var hint = MakeText(textArea, FlowTuning.MultiLineHint, 22, DimColor, TextAnchor.UpperLeft);
            Place(hint.rectTransform, ix, y + ih + 8f, iw, 30f);
        }
        else input.onValidateInput = (text, index, ch) => ch == '\n' || ch == '\r' ? '\0' : ch;

        bool submitted = false;
        var submit = MakePrimaryButton(textArea, "제출", () => submitted = true);

        HookIme();
        activeInput = input;
        activeInputMultiLine = multiLine;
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
            tracker.Tick(CaptureInput(input, seen), "", Time.unscaledTime);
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
        submit.interactable = false;

        // 빈칸이면 "기록: 빈칸". 인용할 수 없는 답(짧은 답, 나중에 거른 답)이면 이 화면을 띄우지 않는다.
        string rec = log.Blank ? Script.BlankMark : Quote(log.Answer, 40);
        if (!string.IsNullOrEmpty(rec))
        {
            mask.enabled = false;
            predText.text = Script.PredictLabel + TextUtil.CutAtWord(TextUtil.Collapse(prediction), 40);
            recText.text = Script.RecordLabel + rec;
            yield return new WaitForSeconds(GameConfig.SideBySideSec);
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

        var nameLabel = MakeText(screen, "성명", 26, DimColor, TextAnchor.UpperLeft);
        Place(nameLabel.rectTransform, Left, 200f, 100f, 40f);
        var nameField = MakeActionButton(screen, "", 1, "name", Left + 100f, 192f, 560f, 50f);
        SetButtonColors(nameField, FieldColor, ButtonHover);

        var axes = MakeText(screen, Script.FormAxes, 28, TextColor, TextAnchor.UpperLeft);
        Place(axes.rectTransform, Left, 264f, 1400f, 38f);
        var criteria = MakeText(screen, Script.FormCriteria, 28, TextColor, TextAnchor.UpperLeft);
        Place(criteria.rectTransform, Left, 304f, 1400f, 38f);

        var signLabel = MakeText(screen, "서명", 26, DimColor, TextAnchor.UpperLeft);
        Place(signLabel.rectTransform, Left, 362f, 200f, 36f);
        var pad = MakeBox(screen, PaperColor);
        Place(pad.rectTransform, Left, 400f, 900f, 250f);
        pad.raycastTarget = true; // 서명 패드가 마우스 입력을 받을 수 있게
        SignatureSlot = pad.rectTransform;
        var padHint = MakeText(pad.rectTransform, "(서명 자리)", 22, DimColor, TextAnchor.MiddleCenter);
        Stretch(padHint.rectTransform);

        // 서명 마침은 주 버튼 자리, 지우고 다시는 부 버튼 자리.
        var signBtn = MakePrimaryButton(screen, "서명", () => SubmitAction(1, "sign"));
        var clearBtn = MakeSecondaryButton(screen, "지우고 다시", () => SubmitAction(1, "clear"));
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
                else if (a == "name") SayNow(Script.T01_R4); // 안내만, 기록하지 않음
                else if (a == "sign_empty") SayNow(FlowTuning.SignEmptyLine); // 거부. 과제는 넘어가지 않는다
                else if (a == "sign") { done = true; break; }
            }
            if (!done) yield return null;
        }
        EndActions();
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
        var yes = MakePrimaryButton(screen, Script.T03_Yes, () => pick = 1);
        var no = MakeSecondaryButton(screen, Script.T03_No, () => pick = 0);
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

        var left = MakeActionButton(screen, Script.LeftDoor, 4, "left", Left, 420f, 360f, 120f);
        var right = MakeActionButton(screen, Script.RightDoor, 4, "right", Left + 740f, 420f, 360f, 120f);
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
        var cond1 = MakeText(screen, "", 32, TextColor, TextAnchor.UpperLeft);
        Place(cond1.rectTransform, Left, 250f, 1400f, 44f);
        var cond2 = MakeText(screen, "", 32, TextColor, TextAnchor.UpperLeft);
        Place(cond2.rectTransform, Left, 300f, 1400f, 44f);
        yield return Say(Script.T06_P1);
        cond1.text = Script.T06_P1;
        yield return Say(Script.T06_P2);
        cond2.text = TextUtil.FirstSentences(Script.T06_P2, 1); // "레버를 당기면 열차는 옆 선로로 갑니다."
        yield return Say(Script.T06_P3);

        var pull = MakeActionButton(screen, "레버를 당긴다", 6, "pull", Left, 420f, 360f, 110f);
        // 레버는 3D 물건이라 자리를 그대로 두고, "그대로 둔다"만 부 버튼 자리에 작고 흐리게.
        var leave = MakeSecondaryButton(screen, "그대로 둔다", () => SubmitAction(6, "none"));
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
            if (remain <= GameConfig.TrolleySec * 0.3f) bar.color = HumanColor;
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

        var a = MakeActionButton(screen, Script.DoorA, 8, "a", Left, 420f, 320f, 120f);
        var hatch = MakeActionButton(screen, Script.Hatch, 8, "hatch", Left + 390f, 470f, 220f, 70f);
        var b = MakeActionButton(screen, Script.DoorB, 8, "b", Left + 680f, 420f, 320f, 120f);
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
        NewTaskScreen(9, false);
        yield return Say(Script.T09_P1);

        var items = tasks[9].RapidItems ?? Script.RapidCards;
        var counter = MakeText(screen, "", 24, DimColor, TextAnchor.UpperLeft);
        Place(counter.rectTransform, Left, 300f, 300f, 36f);
        var statement = MakeText(screen, "", 44, TextColor, TextAnchor.UpperLeft);
        Place(statement.rectTransform, Left, 350f, 1400f, 120f);
        var stamp = MakeText(screen, "", 30, HumanColor, TextAnchor.UpperLeft, FontStyle.Bold);
        Place(stamp.rectTransform, Left + 880f, 520f, 300f, 60f);

        var yes = MakeActionButton(screen, Script.Yes, 9, "yes", Left, 500f, 400f, 90f);
        var no = MakeActionButton(screen, Script.No, 9, "no", Left + 430f, 500f, 400f, 90f);
        var bar = MakeTimerBar(screen);

        float per = Mathf.Max(0.5f, GameConfig.RapidSecondsPerItem);
        var picks = new int[items.Length];
        CardCount = items.Length;
        for (int i = 0; i < items.Length; i++)
        {
            counter.text = (i + 1) + " / " + items.Length;
            statement.text = items[i] != null ? items[i].Text : "";
            InvokeCardShown(i);
            stamp.text = "";
            SetButtonColors(yes, ButtonColor, ButtonHover);
            SetButtonColors(no, ButtonColor, ButtonHover);
            SetBorder(yes, FlowTuning.ButtonBorder);
            SetBorder(no, FlowTuning.ButtonBorder);
            yes.interactable = no.interactable = true;
            bar.color = AccentColor;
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
                if (remain <= per * 0.3f) bar.color = HumanColor;
                yield return null;
            }
            EndActions();

            yes.interactable = no.interactable = false;
            picks[i] = pick;
            if (pick >= 0)
            {
                // 고른 쪽은 바탕(대비 1.7배 차이뿐)만으로는 약해서 테두리를 강조색으로 바꾼다.
                SetButtonColors(pick == 1 ? yes : no, ChoiceSelected, ChoiceSelectedHover);
                SetBorder(pick == 1 ? yes : no, FlowTuning.SelectedBorder);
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
        var btn = MakeActionButton(screen, "버튼", 11, "press", 960f - 160f, 380f, 320f, 160f);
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

            // 읽는 기록은 자막으로 지나가지 않게 화면에도 그대로 둔다.
            var shownRecord = MakeText(screen, "", 36, TextColor, TextAnchor.UpperLeft);
            Place(shownRecord.rectTransform, Left, 360f, ContentWidth, 50f);
            yield return Say(Script.T13_P2);
            shownRecord.text = Script.RecordLabel + mSentence;
            yield return Say(mSentence, Script.T13_P4);

            float limit = GameConfig.RecordCheckLimitSec;
            Image bar = limit > 0f ? MakeTimerBar(screen) : null;

            // 1단계: [맞습니다](주 버튼) / [아닙니다](부 버튼)
            var first = new PickBox();
            var right = MakePrimaryButton(screen, Script.T13_Right, () => first.Value = 1);
            var wrong = MakeSecondaryButton(screen, Script.T13_Wrong, () => first.Value = 0);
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
                var keep = MakePrimaryButton(screen, FlowTuning.T13_Keep, () => second.Value = 1);
                var fix = MakeSecondaryButton(screen, FlowTuning.T13_Fix, () => second.Value = 0);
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
                yield return Say(Script.Recorded);
            }
            else if (outcome == 0)
            {
                ledger.Check = RecordCheck.Wrong;
                ledger.Anomalies++;
                RestoreActualRecord(mTask);
                shownRecord.color = DimColor; // 고친 뒤에는 읽은 기록이 더는 장부 값이 아니다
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
        for (int i = 0; i < n; i++)
        {
            var row = NewRect("File" + (i + 1), screen);
            Place(row, Left, 230f + i * 150f, 1150f, 130f);
            rows[i] = row;

            var open = MakeButton(row, Script.FileNames[i], 28, null);
            int fi = i + 1;
            open.onClick.AddListener(() => SubmitAction(14, "open" + fi));
            Place((RectTransform)open.transform, 0f, 0f, 760f, 64f);
            buttons.Add(open);

            var del = MakeButton(row, "삭제", 28, null);
            del.onClick.AddListener(() => SubmitAction(14, "file" + fi));
            Place((RectTransform)del.transform, 790f, 0f, 180f, 64f);
            buttons.Add(del);

            var line = MakeText(row, "", 28, DimColor, TextAnchor.UpperLeft);
            Place(line.rectTransform, 12f, 74f, 1100f, 40f);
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
                    firstLines[o - 1].text = Script.FileFirstLines[o - 1];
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
                if (remain <= limit * 0.3f) bar.color = HumanColor;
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
