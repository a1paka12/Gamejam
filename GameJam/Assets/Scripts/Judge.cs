using System.Collections.Generic;
using UnityEngine;

// LLM은 점수만 매긴다. 합격·실격은 여기서 정한다(서사 브리프 13절, 나 안).
// 기계 점수 = 고른 정도 × 0.75 + 예측 일치 × 0.25. 70 이상이면 인간 실격(위장 성공).
public static class Judge
{
    public static Verdict Evaluate(IEnumerable<ScoreResult> results, int anomalies, int predictionCount)
    {
        var sums = new float[AxisInfo.Count];
        var counts = new int[AxisInfo.Count];

        if (results != null)
        {
            foreach (var r in results)
            {
                if (r == null || r.Scores == null) continue;
                int n = Mathf.Min(r.Scores.Length, AxisInfo.Count);
                for (int i = 0; i < n; i++)
                {
                    if (r.Scores[i] < 0f) continue;
                    sums[i] += Mathf.Clamp(r.Scores[i], 0f, 100f);
                    counts[i]++;
                }
            }
        }

        var avgs = new float[AxisInfo.Count];
        float mean = 0f;
        for (int i = 0; i < AxisInfo.Count; i++)
        {
            avgs[i] = counts[i] > 0 ? sums[i] / counts[i] : 50f;
            mean += avgs[i];
        }
        mean /= AxisInfo.Count;

        float variance = 0f;
        for (int i = 0; i < AxisInfo.Count; i++)
        {
            float d = avgs[i] - mean;
            variance += d * d;
        }
        variance /= AxisInfo.Count; // 모표준편차(6으로 나눔)
        float std = Mathf.Sqrt(variance);

        float uniformity = UniformityOf(std);

        int predictions = Mathf.Max(0, predictionCount);
        int anomalyCount = Mathf.Max(0, anomalies);
        float match = predictions > 0
            ? Mathf.Clamp(100f * (1f - (float)anomalyCount / predictions), 0f, 100f)
            : 100f;

        float w = GameConfig.PredictionWeight;
        float machine = Mathf.Clamp(uniformity * (1f - w) + match * w, 0f, 100f);

        return new Verdict
        {
            AxisAverages = avgs,
            StdDev = std,
            Uniformity = uniformity,
            PredictionMatch = match,
            Anomalies = anomalyCount,
            PredictionCount = predictions,
            Consistency = match,
            MachineScore = machine,
            IsMachine = machine >= GameConfig.MachineThreshold,
        };
    }

    // 고른 정도. 서명 매끄럽게 하기(다른 작업)도 같은 값을 쓴다.
    public static float UniformityOf(float stdDev)
    {
        return Mathf.Clamp(100f - stdDev * GameConfig.StdPenalty, 0f, 100f);
    }
}
