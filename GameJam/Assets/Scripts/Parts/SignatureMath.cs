using System.Collections.Generic;
using UnityEngine;

// 서명 획을 다듬는 순수 계산. 씬이나 컴포넌트에 기대지 않는다.
public static class SignatureMath
{
    // 열린 곡선의 Chaikin 모서리 깎기. 양 끝점은 그대로 두고, 반복마다 각 선분을 1/4·3/4 지점의 두 점으로 바꾼다.
    public static List<Vector2> Chaikin(IList<Vector2> points, int iterations)
    {
        var result = Copy(points);
        if (iterations <= 0 || result.Count < 3) return result;

        for (int it = 0; it < iterations; it++)
        {
            int n = result.Count;
            var next = new List<Vector2>(n * 2);
            next.Add(result[0]);
            for (int i = 0; i < n - 1; i++)
            {
                Vector2 a = result[i];
                Vector2 b = result[i + 1];
                next.Add(a * 0.75f + b * 0.25f);
                next.Add(a * 0.25f + b * 0.75f);
            }
            next.Add(result[n - 1]);
            result = next;
        }
        return result;
    }

    // 선을 따라 spacing 간격으로 점을 다시 찍는다. 첫 점과 끝점은 남긴다.
    public static List<Vector2> Resample(IList<Vector2> points, float spacing)
    {
        if (points == null || points.Count < 2 || !(spacing > 0f)) return Copy(points);

        var result = new List<Vector2>();
        Vector2 prev = points[0];
        result.Add(prev);
        float acc = 0f;

        for (int i = 1; i < points.Count; i++)
        {
            Vector2 cur = points[i];
            float d = Vector2.Distance(prev, cur);
            while (d > 1e-6f && acc + d >= spacing)
            {
                float t = (spacing - acc) / d;
                Vector2 q = prev + (cur - prev) * t;
                result.Add(q);
                prev = q;
                d = Vector2.Distance(prev, cur);
                acc = 0f;
            }
            acc += d;
            prev = cur;
        }

        // 끝점이 마지막으로 찍은 점에 너무 가까우면 그 점을 끝점으로 바꿔 간격이 고르게 남게 한다.
        Vector2 last = points[points.Count - 1];
        if (result.Count == 1 || Vector2.Distance(result[result.Count - 1], last) > spacing * 0.35f)
            result.Add(last);
        else
            result[result.Count - 1] = last;
        return result;
    }

    // 목록을 얕게 복사한다. null이면 빈 목록.
    static List<Vector2> Copy(IList<Vector2> points)
    {
        var list = new List<Vector2>(points == null ? 0 : points.Count);
        if (points != null) for (int i = 0; i < points.Count; i++) list.Add(points[i]);
        return list;
    }
}
