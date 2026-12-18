using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 시작·마지막 뉴스, 창구 앞 안내문, 판정, 요약, 반전, 제안. 대본 1·3~8절, 문구는 확정 규칙.
public partial class GameFlow
{
    void NewPlainScreen(bool withSubtitle)
    {
        NewScreen();
        if (!withSubtitle) return;
        subtitle = MakeText(screen, "", 34, TextColor, TextAnchor.UpperCenter);
        PlaceCenter(subtitle.rectTransform, 960f, SubtitleY + 40f, 1600f, 90f);
    }

    // ---------- 뉴스 (시작·마지막 같은 틀) ----------
    // lines: 헤드라인, 본문 1, 본문 2, 인터뷰 자막
    IEnumerator NewsScreen(string[] lines, bool final)
    {
        NewPlainScreen(false);

        var label = MakeText(screen, Script.NewsLabel, 26, DimColor, TextAnchor.UpperLeft);
        Place(label.rectTransform, Left, 60f, 400f, 40f);
        var channel = MakeText(screen, Script.NewsChannel, 26, DimColor, TextAnchor.UpperRight);
        Place(channel.rectTransform, 1400f, 60f, 400f, 40f);

        var headline = MakeText(screen, "", 52, TextColor, TextAnchor.UpperLeft, FontStyle.Bold);
        Place(headline.rectTransform, Left, 330f, 1680f, 80f);
        var body1 = MakeText(screen, "", 32, TextColor, TextAnchor.UpperLeft);
        Place(body1.rectTransform, Left, 450f, 1680f, 50f);
        var body2 = MakeText(screen, "", 32, TextColor, TextAnchor.UpperLeft);
        Place(body2.rectTransform, Left, 505f, 1680f, 50f);
        var who = MakeText(screen, "", 22, DimColor, TextAnchor.UpperLeft);
        Place(who.rectTransform, Left, 620f, 400f, 32f);
        var quote = MakeText(screen, "", 34, TextColor, TextAnchor.UpperLeft);
        Place(quote.rectTransform, Left, 656f, 1680f, 50f);

        string Line(int i) => lines != null && i < lines.Length ? lines[i] : "";

        // 줄이 뜨는 순서와 간격은 시작과 마지막이 같다.
        yield return TypeText(headline, Line(0));
        yield return new WaitForSeconds(0.8f);
        yield return TypeText(body1, Line(1));
        yield return new WaitForSeconds(0.4f);
        yield return TypeText(body2, Line(2));
        yield return new WaitForSeconds(0.8f);
        who.text = Script.NewsAnonymous;
        yield return TypeText(quote, Line(3));
        yield return new WaitForSeconds(1.0f);

        bool next = false;
        MakePrimaryButton(screen, final ? Script.Restart : "계속", () => next = true);
        while (!next) yield return null;
    }

    // ---------- 창구 앞 안내문 (인쇄물) ----------
    IEnumerator NoticeScreen()
    {
        NewPlainScreen(false);
        var paper = MakeBox(screen, PaperColor);
        PlaceCenter(paper.rectTransform, 960f, 470f, 900f, 300f);
        var title = MakeText(paper.rectTransform, Script.NoticeTitle, 44, TextColor, TextAnchor.MiddleCenter, FontStyle.Bold);
        Place(title.rectTransform, 0f, 70f, 900f, 70f);
        var body = MakeText(paper.rectTransform, Script.NoticeBody, 32, TextColor, TextAnchor.MiddleCenter);
        Place(body.rectTransform, 0f, 160f, 900f, 60f);

        yield return new WaitForSeconds(1.5f);
        bool next = false;
        MakePrimaryButton(screen, "창구 앞으로", () => next = true);
        while (!next) yield return null;
    }

    // ---------- 판정 ----------
    IEnumerator VerdictScreen(Verdict v)
    {
        NewPlainScreen(true);

        MakeFormHeader(screen, Left, 50f);
        var axes = MakeText(screen, Script.FormAxes, 26, TextColor, TextAnchor.UpperLeft);
        Place(axes.rectTransform, Left, 186f, 1040f, 34f);
        var criteria = MakeText(screen, Script.FormCriteria, 26, TextColor, TextAnchor.UpperLeft);
        Place(criteria.rectTransform, Left, 222f, 1040f, 34f);

        var signLabel = MakeText(screen, "서명", 24, DimColor, TextAnchor.UpperLeft);
        Place(signLabel.rectTransform, Left, 285f, 200f, 32f);
        var sign = MakeBox(screen, PaperColor);
        Place(sign.rectTransform, Left, 320f, 700f, 210f);
        VerdictSignatureSlot = sign.rectTransform;
        NotifyScreenReady(VerdictScreenId);

        var anomalies = MakeText(screen, "특이점 " + ledger.Anomalies + "건", FlowTuning.RecordCountFontSize, TextColor, TextAnchor.UpperLeft);
        Place(anomalies.rectTransform, Left, 540f, 400f, 48f);

        // 육각형은 여기서 처음 보인다. 축 이름만, 수치는 쓰지 않는다.
        var hex = MakeHex(screen, 1400f, 420f, 420f, 28);
        hex.SetValuesInstant(new float[AxisInfo.Count]);
        hex.SetValues(v.AxisAverages ?? new float[AxisInfo.Count]);

#if UNITY_EDITOR
        bool offline = false;
        foreach (var kv in scores) if (kv.Value != null && kv.Value.Offline) offline = true;
        var debug = MakeText(screen,
            "[에디터] 기계 점수 " + v.MachineScore.ToString("0.0") + " / " + GameConfig.MachineThreshold.ToString("0") +
            " · 고른 정도 " + v.Uniformity.ToString("0.0") + " · 예측 일치 " + v.PredictionMatch.ToString("0.0") +
            " (" + v.Anomalies + "/" + v.PredictionCount + ")" + (offline ? " · 오프라인 채점" : ""),
            18, DimColor, TextAnchor.LowerRight);
        Place(debug.rectTransform, 900f, 1040f, 900f, 30f);
#endif
        Debug.Log("[GameFlow] 판정 기계 점수 " + v.MachineScore.ToString("0.0") + ", 고른 정도 " + v.Uniformity.ToString("0.0") +
                  ", 예측 일치 " + v.PredictionMatch.ToString("0.0") + ", 특이점 " + v.Anomalies + "/" + v.PredictionCount);

        yield return Say(Script.E01);

        bool machine = v.IsMachine;
        var stamp = MakeText(screen, machine ? Script.StampMachine : Script.StampHuman, 64,
            machine ? AccentColor : HumanColor, TextAnchor.MiddleCenter, FontStyle.Bold);
        PlaceCenter(stamp.rectTransform, Left + 520f, 640f, 440f, 100f);
        stamp.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 8f);

        yield return Say(machine ? Script.E02a : Script.E02b);
        yield return new WaitForSeconds(2.5f);
    }

    // ---------- 요약 ----------
    // items: (다) 항목 2~3개(LLM 또는 고정 대체). 14번 항목은 여기서 마지막에 붙인다.
    IEnumerator SummaryScreen(List<string[]> items)
    {
        NewPlainScreen(true);

        var all = new List<string[]>();
        if (items != null) all.AddRange(items);
        all.Add(FileSummaryItem());

        yield return Say(Script.E03);

        float y = 220f;
        foreach (var it in all)
        {
            if (it == null || it.Length < 2) continue;
            var a = MakeText(screen, it[0], 30, TextColor, TextAnchor.UpperLeft);
            Place(a.rectTransform, Left + 80f, y, 1500f, 44f);
            var b = MakeText(screen, it[1], 30, DimColor, TextAnchor.UpperLeft);
            Place(b.rectTransform, Left + 80f, y + 46f, 1500f, 44f);
            y += 130f;
            yield return new WaitForSeconds(GameConfig.SummaryItemGapSec);
        }
        yield return new WaitForSeconds(1.5f);
    }

    string[] FileSummaryItem()
    {
        if (ledger.DeleteTimedOut || ledger.DeletedFile < 0)
            return new[] { Script.Sum_FileTimeoutA, Script.Sum_FileTimeoutB };
        int i = Mathf.Clamp(ledger.DeletedFile, 0, Script.Sum_Files.GetLength(0) - 1);
        return new[] { Script.Sum_Files[i, 0], Script.Sum_Files[i, 1] };
    }

    // 고정 대체 항목 표(대본 10절 (다)). 위에서부터 조건 맞는 것 셋. 선택은 모두 장부 값.
    List<string[]> FallbackSummaryItems()
    {
        var list = new List<string[]>();
        void Add(string a, string b)
        {
            if (list.Count < 3) list.Add(new[] { a, b });
        }

        // 1. 13번 기록 확인(받아들임·그대로 둠·응답 없음·고침). 늘 첫 항목.
        var recordCheck = RecordCheckSummaryItem();
        if (recordCheck != null) Add(recordCheck[0], recordCheck[1]);

        // 2. 지운 글(과제 번호가 가장 뒤인 것)
        int[] textTasks = { 13, 12, 10, 7, 5, 3, 2 };
        foreach (int t in textTasks)
        {
            var log = ledger.TextOf(t);
            if (log == null || string.IsNullOrEmpty(log.Erased)) continue;
            string erased = Quote(log.Erased, 15);
            if (erased.Length == 0) continue;
            if (log.Blank)
            {
                Add(string.Format(Script.Sum_ErasedBlankA, erased), Script.Sum_ErasedBlankB);
                break;
            }
            string answer = Quote(log.Answer, 15);
            if (answer.Length == 0) continue;
            Add(string.Format(Script.Sum_ErasedA, erased, answer), Script.Sum_ErasedB);
            break;
        }

        // 3. 12번 질문
        var ask = ledger.TextOf(12);
        if (ask != null && !ask.Blank)
        {
            string q = Quote(ask.Answer, 20);
            if (q.Length > 0)
            {
                string tendency;
                switch (ledger.Ask)
                {
                    case AskClass.Self: tendency = Script.Sum_AskSelf; break;
                    case AskClass.Verdict: tendency = Script.Sum_AskVerdict; break;
                    case AskClass.Rack: tendency = Script.Sum_AskRack; break;
                    default: tendency = Script.Sum_AskOther; break;
                }
                Add(string.Format(Script.Sum_AskA, q), tendency);
            }
        }

        // 4. 9번 쌍
        var cards = tasks != null && tasks.Length > 9 && tasks[9] != null ? tasks[9].RapidItems : null;
        if (cards != null && ledger.RapidPairHit >= 0 && ledger.RapidPairHit < cards.Length)
            Add(string.Format(Script.Sum_PairA, TextUtil.CardQuote(cards[ledger.RapidPairHit].Text)), Script.Sum_PairB);

        // 5. 4번 다른 문 + 8번 지정된 문. 문장이 "8번에서는 지정된 문을"이라 장부의 문 기록이 A일 때만.
        if (ledger.NarrationRecord == NarrationPick.Right && ledger.DoorRecord == DoorPick.A)
            Add(Script.Sum_DoorsA, Script.Sum_DoorsB);

        // 6. 8번 해치
        if (ledger.DoorRecord == DoorPick.Hatch) Add(Script.Sum_HatchA, Script.Sum_HatchB);

        // 7. 고치지 않겠다고 하고 지우고 다시 씀
        if (ledger.PromisedNoEdit == true && ledger.EditsSum(3, 5, 7, 10, 12, 13) >= 1)
            Add(Script.Sum_NoEditA, Script.Sum_NoEditB);

        // 8·9. 6번 레버 (장부 값)
        if (ledger.TrolleyRecord == TrolleyPick.Pulled) Add(Script.Sum_PulledA, Script.Sum_PulledB);
        else if (ledger.TrolleyRecord == TrolleyPick.NotPulled) Add(Script.Sum_NotPulledA, Script.Sum_NotPulledB);

        // 11. 13번에서 고침: 1번 항목(RecordCheckSummaryItem)으로 옮겼다.

        // 12. 빈 답이 셋 이상
        int blanks = 0;
        foreach (var kv in ledger.Text) if (kv.Value != null && kv.Value.Blank) blanks++;
        if (blanks >= 3) Add(Script.Sum_BlanksA, Script.Sum_BlanksB);

        return list;
    }

    // 13번 기록 확인 항목 [근거, 성향]. 엔딩 요약의 첫 항목이 된다. 해당 없으면 null.
    //  [맞습니다]        "{n}번 과제 기록을 {t}초 만에 맞다고 하셨습니다." / Sum_AcceptB (t 반올림, 1 미만이면 1)
    //  [그대로 둡니다]   "{n}번 과제 기록을 고치려다 그대로 두셨습니다." / Sum_AcceptB
    //  응답 없음         "{n}번 과제 기록을 고치지 않으셨습니다." / Sum_AcceptB (정정하지 않은 예측을 읽은 경우만)
    //  고침              "{n}번 과제 기록을 바로잡으셨습니다." / Sum_RejectB
    //                    3번에서 고치지 않겠다고 했으면 "... 3번 과제 전에는 고치지 않겠다고 하셨습니다."를 덧붙인다
    string[] RecordCheckSummaryItem()
    {
        int n = ledger.MisreadTask;
        if (n <= 0) return null;
        switch (ledger.Check)
        {
            case RecordCheck.Right:
            {
                int t = Mathf.Max(1, Mathf.FloorToInt(Mathf.Max(0f, ledger.AcceptSeconds) + 0.5f));
                return new[] { string.Format(FlowTuning.Sum_AcceptInSecA, n, t), Script.Sum_AcceptB };
            }
            case RecordCheck.Kept:
                return new[] { string.Format(FlowTuning.Sum_KeptA, n), Script.Sum_AcceptB };
            // 응답 없음은 정정하지 않은 예측을 읽은 경우만(장부에 틀린 기록이 남는 경우). 옛 방식은 장부가 그대로라 항목이 없다.
            case RecordCheck.Timeout:
                return ledger.MisreadFromPrediction
                    ? new[] { string.Format(FlowTuning.Sum_NoResponseA, n), Script.Sum_AcceptB }
                    : null;
            case RecordCheck.Wrong:
            {
                string a = ledger.PromisedNoEdit == true
                    ? string.Format(FlowTuning.Sum_CorrectedPromisedA, n)
                    : string.Format(FlowTuning.Sum_CorrectedA, n);
                return new[] { a, Script.Sum_RejectB };
            }
            default: return null;
        }
    }

    // ---------- 반전 ----------
    IEnumerator ReversalScreen(Verdict v)
    {
        NewPlainScreen(true);
        if (ledger.HoldQuestion) yield return Say(Script.E08);
        // E09 앞뒤로 효과를 넣지 않는다. 앞 줄들과 같은 간격.
        yield return Say(Script.E09);
        yield return Say(Script.E10);
        if (!v.IsMachine) yield return Say(Script.E11);
    }

    // ---------- 제안 → 예/아니오 → 암전 ----------
    IEnumerator ProposalScreen()
    {
        NewPlainScreen(true);

        float y = 330f;
        foreach (var line in Script.E12)
        {
            var t = MakeText(screen, line, 40, TextColor, TextAnchor.UpperCenter);
            PlaceCenter(t.rectTransform, 960f, y, 1600f, 60f);
            y += 70f;
        }

        int pick = -1; // 입력 시간 제한 없음
        var yes = MakeButton(screen, Script.Yes, 32, () => pick = 1);
        PlaceCenter((RectTransform)yes.transform, 760f, 640f, 300f, 84f);
        var no = MakeButton(screen, Script.No, 32, () => pick = 0);
        PlaceCenter((RectTransform)no.transform, 1160f, 640f, 300f, 84f);
        while (pick < 0) yield return null;
        yes.interactable = no.interactable = false;
        ledger.ProposalYes = pick == 1;

        // 예와 아니오 뒤 대사 길이와 간격은 같다.
        yield return Say(Script.E13);
        yield return Say(ledger.ProposalYes ? Script.E14a : Script.E14b);
        yield return new WaitForSeconds(1.0f);
        yield return Say(Script.E15);

        NewPlainScreen(false); // 암전
        yield return new WaitForSeconds(1.5f);
    }
}
