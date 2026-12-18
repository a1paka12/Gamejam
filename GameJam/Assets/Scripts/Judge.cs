using System.Collections.Generic;
using UnityEngine;

// LLM은 점수만 매긴다. 합격·실격은 여기서 정한다.
public static class Judge
{
    public static Verdict Evaluate(List<ScoreResult> results)
    {
        var sums = new float[AxisInfo.Count];
        var counts = new int[AxisInfo.Count];
        float consSum = 0f;
        int consCount = 0;

        if (results != null)
        {
            foreach (var r in results)
            {
                if (r == null) continue;
                if (r.Scores != null)
                {
                    int n = Mathf.Min(r.Scores.Length, AxisInfo.Count);
                    for (int i = 0; i < n; i++)
                    {
                        if (r.Scores[i] < 0f) continue;
                        sums[i] += Mathf.Clamp(r.Scores[i], 0f, 100f);
                        counts[i]++;
                    }
                }
                if (r.Consistency >= 0f)
                {
                    consSum += Mathf.Clamp(r.Consistency, 0f, 100f);
                    consCount++;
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

        float consistency = consCount > 0 ? consSum / consCount : 50f;
        float uniformity = Mathf.Clamp(100f - std * GameConfig.StdPenalty, 0f, 100f);
        float w = GameConfig.ConsistencyWeight;
        float machine = Mathf.Clamp(uniformity * (1f - w) + consistency * w, 0f, 100f);

        return new Verdict
        {
            AxisAverages = avgs,
            StdDev = std,
            Consistency = consistency,
            MachineScore = machine,
            IsMachine = machine >= GameConfig.MachineThreshold,
        };
    }
}
