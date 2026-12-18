using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// LLM 호출 두 곳: (가) 5·7·10번 과제 뒤 한 줄 반응, (다) 엔딩 요약의 5번 이야기 항목.
// (라) 예측 문장은 실측에서 고정 문구가 나아서 LLM을 붙이지 않는다(GetTextPrediction).
// 지시문·고정 문구·검사 목록은 Llm/LlmTuning.cs, 입력 만들기와 응답 검사는 Llm/LlmText.cs(순수 함수).
// 부르기 전에 LlmGate.CanCall(키 있음, 연속 실패 2번 미만)을 보고, 응답이 오면 LlmGate.Report를 부른다.
// 응답이 없거나 검사에 걸리면 null을 돌려 고정 문구로 간다.

// (가) 과제 뒤 한 줄 반응의 결과. Line에는 "기록했습니다."를 넣지 않는다(코드가 붙인다).
public class ReactionResult
{
    public bool Usable = true;
    public string Line;        // "'구절'라고 쓰셨습니다."
    // 7번 장부 대조(L3·L4). 실측에서 LLM 대조가 모두 가짜여서 LLM은 채우지 않는다(늘 0).
    public int LedgerTask;
    public string Before;
    public string Now;
}

public partial class GameFlow
{
    // (라) 글 과제 예측 문장. 대본의 고정 문구만 쓴다(실측에서 LLM보다 고정 문구가 나았다).
    // 2번(고정)과 13번(2번 답)은 장부 값으로 정한다.
    string GetTextPrediction(int task)
    {
        switch (task)
        {
            case 2:
                return Script.Predict02;
            case 13:
            {
                var log2 = ledger.TextOf(2);
                string q = log2 != null ? Quote(log2.Answer, 40) : "";
                return string.IsNullOrEmpty(q) ? Script.Predict02 : q;
            }
            case 7:
                return ledger.TrolleyRecord == TrolleyPick.NotPulled ? Script.Predict07Timeout : Script.Predict07Pulled;
            default:
                return tasks != null && task >= 1 && task < tasks.Length && tasks[task] != null
                    ? tasks[task].FixedPrediction ?? ""
                    : "";
        }
    }

    // ---------- (가) 과제 뒤 한 줄 반응 ----------
    // LLM은 {"usable", "quote"}만 낸다. 줄은 LlmText.ParseReaction이 만든다. 반드시 onDone을 한 번 부른다.
    IEnumerator RequestReaction(int task, string answer, int quoteMax, Action<ReactionResult> onDone)
    {
        // 0-2절 1·2단계에 걸린 답은 부르지 않고 인용 없는 고정 R 줄로 간다.
        if (!PassesFilter(answer))
        {
            onDone?.Invoke(new ReactionResult { Usable = false });
            yield break;
        }
        if (!LlmGate.CanCall)
        {
            onDone?.Invoke(null);
            yield break;
        }

        string user = null;
        try
        {
            user = LlmText.BuildReactionInput(task, ReactionQuestion(task), answer, quoteMax,
                                              task == 5 ? LlmTuning.Picture05 : null);
        }
        catch (Exception e) { Debug.LogException(e); }
        if (user == null)
        {
            onDone?.Invoke(null);
            yield break;
        }

        int myRun = runId;
        string reply = null;
        yield return ClaudeClient.Send(LlmTuning.ReactionSystem, user, r => reply = r);
        if (myRun != runId)
        {
            onDone?.Invoke(null);
            yield break;
        }
        LlmGate.Report(reply != null);

        var status = LlmText.ParseReaction(reply, answer, quoteMax, out string line);
        switch (status)
        {
            case LlmText.ReactionStatus.Ok:
                onDone?.Invoke(new ReactionResult { Line = line });
                break;
            case LlmText.ReactionStatus.Unusable:
                onDone?.Invoke(new ReactionResult { Usable = false });
                break;
            default:
                if (reply != null) Debug.Log("[GameFlow] (가) " + task + "번 응답이 검사에 걸려 고정 문구로 갑니다.");
                onDone?.Invoke(null);
                break;
        }
    }

    // 대본 0-2절 1·2단계(TextFilter + 추가 금지어). 인용 구절은 2자부터라 Quote의 MinQuoteChars(FlowTuning)는 보지 않는다.
    static bool PassesFilter(string raw) => TextFilter.IsUsable(raw) && !LlmText.HasExtraBanned(raw);

    // 화면에 보인 문항. 7번은 Task07Reason과 같은 규칙으로 장부 값에서 고른다.
    string ReactionQuestion(int task)
    {
        if (task == 7)
        {
            if (ledger.UncorrectedTask == 6 || ledger.TrolleyRecord == TrolleyPick.None) return Script.T07_ScreenNeutral;
            return string.Format(Script.T07_ScreenFormat,
                ledger.TrolleyRecord == TrolleyPick.Pulled ? Script.T07_ChoicePulled : Script.T07_ChoiceNotPulled);
        }
        var lines = tasks != null && task >= 1 && task < tasks.Length && tasks[task] != null ? tasks[task].ScreenLines : null;
        return lines != null ? string.Join(" ", lines) : "";
    }

    // (가)를 GameConfig.ReactionTimeoutSec까지만 기다린다. 넘기면 null(고정 R 줄).
    IEnumerator GetReaction(int task, string answer, int quoteMax, Action<ReactionResult> onDone)
    {
        ReactionResult result = null;
        bool done = false;
        int myRun = runId;
        StartCoroutine(Safe(RequestReaction(task, answer, quoteMax, r =>
        {
            result = r;
            done = true;
            // 쓸 수 없는 답(LLM usable=false 또는 0-2절 거르기)은 장부에 적어 랙·말 조각에 쓰지 않게 한다.
            // 화면은 시간 제한까지만 기다리지만, 늦게 온 판단도 같은 판이면 적는다.
            if (r != null && !r.Usable && myRun == runId)
            {
                var log = ledger.TextOf(task);
                if (log != null) log.Usable = false;
            }
        })));
        float t0 = Time.unscaledTime;
        while (!done && Time.unscaledTime - t0 < GameConfig.ReactionTimeoutSec) yield return null;
        if (myRun != runId || !done || result == null || !result.Usable) result = null;
        onDone?.Invoke(result);
    }

    // ---------- (다) 엔딩 요약 ----------
    // LLM은 5번 이야기를 다섯 갈래로 나누고 근거 구절만 고른다. 근거·성향 문장은 LlmTuning의 고정 문구.
    // 5번 항목을 FallbackSummaryItems()(고정 대체 경로)와 합쳐 돌려준다. 13번 기록 수용 항목이 있으면 그것이 맨 앞.
    // 14번 항목은 넣지 않는다(SummaryScreen이 붙인다). 실패하면 null → 부른 쪽이 고정 대체 경로로 간다.
    IEnumerator RequestSummary(Action<List<string[]>> onDone)
    {
        var log5 = ledger.TextOf(5);
        string story = log5 != null && log5.Usable && !log5.Blank ? log5.Answer : null;
        // 0-2절에 걸렸거나 빈칸이면 부르지 않는다.
        if (story == null || !PassesFilter(story) || !LlmGate.CanCall)
        {
            onDone?.Invoke(null);
            yield break;
        }

        int myRun = runId;
        string reply = null;
        yield return ClaudeClient.Send(LlmTuning.SummarySystem, LlmText.BuildSummaryInput(story), r => reply = r);
        if (myRun != runId)
        {
            onDone?.Invoke(null);
            yield break;
        }
        LlmGate.Report(reply != null);

        List<string[]> merged = null;
        try
        {
            string[] item = LlmText.ParseSummary(reply, story);
            if (item != null)
            {
                // 13번 기록 확인 항목(맞습니다·그대로 둡니다·응답 없음·고침)이 있으면 LLM 항목보다 앞에 둔다.
                bool acceptFirst = RecordCheckSummaryItem() != null;
                merged = LlmText.MergeSummary(item, FallbackSummaryItems(), acceptFirst);
            }
            else if (reply != null)
            {
                Debug.Log("[GameFlow] (다) 응답이 '없음'이거나 검사에 걸려 고정 대체 항목으로 갑니다.");
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            merged = null;
        }
        onDone?.Invoke(merged);
    }

    // 요약 항목 1~3개, 각 [근거, 성향]. 고정 대체 항목이 하나도 없을 때 5번 항목 하나만 남을 수 있어 1개부터 받는다.
    static bool ValidSummary(List<string[]> items)
    {
        if (items == null || items.Count < 1 || items.Count > 3) return false;
        foreach (var it in items)
        {
            if (it == null || it.Length != 2) return false;
            if (string.IsNullOrWhiteSpace(it[0]) || string.IsNullOrWhiteSpace(it[1])) return false;
        }
        return true;
    }
}
