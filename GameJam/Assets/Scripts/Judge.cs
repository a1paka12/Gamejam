using System.Collections.Generic;
using UnityEngine;

// LLM은 점수만 매긴다. 합격·실격은 여기서 정한다(서사 브리프 13절, 나 안).
// 기계 점수 = 고른 정도 × (1 − PredictionWeight) + 예측 일치 × PredictionWeight. MachineThreshold 이상이면 인간 실격(위장 성공).
// 고른 정도 = clamp(100 − 표준편차 × StdPenalty, 0, 100). 여섯 축 평균이 AxisMeanFloor 미만이면 예측을 다 맞혀도 기계 점수 0(탈락).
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

        float uniformity = Mathf.Clamp(100f - std * GameConfig.StdPenalty, 0f, 100f);
        // 전부 낮은 점수로 고르게 맞춘 판(빈칸, 한 줄 답)은 기계로 보지 않는다.
        bool belowFloor = mean < GameConfig.AxisMeanFloor;
        if (belowFloor) uniformity = 0f;

        int predictions = Mathf.Max(0, predictionCount);
        int anomalyCount = Mathf.Max(0, anomalies);
        float match = predictions > 0
            ? Mathf.Clamp(100f * (1f - (float)anomalyCount / predictions), 0f, 100f)
            : 100f;

        float w = GameConfig.PredictionWeight;
        float machine = Mathf.Clamp(uniformity * (1f - w) + match * w, 0f, 100f);
        // 예측 비중이 0.7이라 고른 정도를 0으로만 두면 빈칸 + 3D 예측 전부 따름이 70점이 된다.
        // 기준선과 10점도 안 떨어지므로 글 답이 하한 미만이면 아예 탈락시킨다.
        if (belowFloor) machine = 0f;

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

    // 서명 매끄럽게 하기가 쓰는 고른 정도. 판정과 계수가 다르다(GameConfig 참고).
    public static float UniformityOf(float stdDev)
    {
        return Mathf.Clamp(100f - stdDev * GameConfig.SignatureStdPenalty, 0f, 100f);
    }
}
