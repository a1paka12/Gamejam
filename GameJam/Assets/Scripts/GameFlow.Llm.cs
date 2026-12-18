using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// LLM을 붙일 자리. 지금은 셋 다 고정 문구 경로로 돌아간다(대본 10절 "고정 문구 경로를 먼저 끝까지").
// 붙일 때는 LlmGate.CanCall을 먼저 보고, 끝나면 LlmGate.Report(성공 여부)를 부른다.
// 출력 검사(BANNED, 인용이 원문의 부분 문자열인지 등)에 실패하면 null을 돌려 고정 문구로 가게 한다.

// (가) 과제 뒤 한 줄 반응의 결과. Line에는 "기록했습니다."를 넣지 않는다(코드가 붙인다).
public class ReactionResult
{
    public bool Usable = true;
    public string Line;        // "'구절'라고 쓰셨습니다."
    public int LedgerTask;     // 7번 장부 대조(L3·L4). 없으면 0
    public string Before;
    public string Now;
}

public partial class GameFlow
{
    // (라) 글 과제 예측 문장. 지금은 대본의 고정 문구만 쓴다.
    // LLM을 붙일 때: 문항이 뜰 때 호출을 시작하고 GameConfig.PredictionTimeoutSec 안에 오지 않거나
    // 플레이어가 먼저 제출하면 아래 고정 문구를 쓴다. 2번(고정)과 13번(2번 답)은 부르지 않는다.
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

    // (가) 5·7·10번 한 줄 반응 요청. 지금은 붙이지 않았다: 바로 null.
    IEnumerator RequestReaction(int task, string answer, int quoteMax, Action<ReactionResult> onDone)
    {
        // TODO(LLM): 대본 10절 (가) 지시문, history(7번만), 코드 검사. usable=false면 Usable=false로 돌려준다.
        onDone?.Invoke(null);
        yield break;
    }

    // (가)를 GameConfig.ReactionTimeoutSec까지만 기다린다. 넘기면 null(고정 R 줄).
    IEnumerator GetReaction(int task, string answer, int quoteMax, Action<ReactionResult> onDone)
    {
        ReactionResult result = null;
        bool done = false;
        int myRun = runId;
        StartCoroutine(Safe(RequestReaction(task, answer, quoteMax, r => { result = r; done = true; })));
        float t0 = Time.unscaledTime;
        while (!done && Time.unscaledTime - t0 < GameConfig.ReactionTimeoutSec) yield return null;
        if (myRun != runId || !done || result == null || !result.Usable) result = null;
        onDone?.Invoke(result);
    }

    // (다) 엔딩 성향 서술 요청. 14번 항목은 넣지 않는다(코드가 붙인다). 지금은 바로 null.
    IEnumerator RequestSummary(Action<List<string[]>> onDone)
    {
        // TODO(LLM): 대본 10절 (다) 지시문. 선택은 장부 값만 넘긴다. 항목 2~3개, [근거, 성향].
        onDone?.Invoke(null);
        yield break;
    }

    static bool ValidSummary(List<string[]> items)
    {
        if (items == null || items.Count < 2 || items.Count > 3) return false;
        foreach (var it in items)
        {
            if (it == null || it.Length != 2) return false;
            if (string.IsNullOrWhiteSpace(it[0]) || string.IsNullOrWhiteSpace(it[1])) return false;
        }
        return true;
    }
}
