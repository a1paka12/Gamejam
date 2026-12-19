using System.Collections.Generic;
using UnityEngine;

// HUD 선·틀의 모양 계산(순수 계산, Unity 실행 없이 시험할 수 있다). HudLine·HudFrame이 이 결과로 메시를 만든다.
// 좌표는 왼쪽 위 기준(x 오른쪽, y 아래, 캔버스 단위). 사각형 하나는 꼭짓점 넷(시계 방향)으로 내보낸다.
public static class HudGeometry
{
    // 꺾은선을 사각형 띠들로. progress(0~1)만큼 앞에서부터, width 굵기, dot > 0이면 그린 끝에 네모 점.
    // 가로·세로 선은 좌표가 정수면 [y, y + width]를 덮는다.
    // gaps: x 구간(x = 시작, y = 끝) 목록. 그 구간 안에서는 선을 긋지 않는다(버튼 자리에서 선을 끊는다). null이면 끊지 않는다.
    public static void LineQuads(IList<Vector2> pts, float width, float progress, float dot, List<Vector2> quads,
        IList<Vector2> gaps = null)
    {
        quads.Clear();
        if (pts == null || pts.Count < 2 || progress <= 0f || width <= 0f) return;
        float h = width * 0.5f;
        float total = 0f;
        for (int i = 1; i < pts.Count; i++) total += Vector2.Distance(pts[i - 1], pts[i]);
        float draw = total * Mathf.Clamp01(progress);
        float walked = 0f;
        Vector2 last = pts[0];
        Vector2 off = new Vector2(h, h);
        for (int i = 1; i < pts.Count && walked < draw; i++)
        {
            Vector2 a = pts[i - 1], b = pts[i];
            float seg = Vector2.Distance(a, b);
            if (seg < 0.0001f) continue;
            float take = Mathf.Min(seg, draw - walked);
            if (take <= 0f) break;
            Vector2 dir = (b - a) / seg;
            Vector2 end = a + dir * take;
            // 꺾인 곳이 비지 않게 앞뒤로 반 굵기만큼 늘인다(첫 점·마지막 점은 늘이지 않는다).
            Vector2 s = i > 1 ? a - dir * h : a;
            Vector2 e = take < seg || i == pts.Count - 1 ? end : end + dir * h;
            Vector2 n = new Vector2(-dir.y, dir.x) * h;
            if (gaps == null || gaps.Count == 0) AddQuad(quads, s + off, e + off, n);
            else AddOutsideGaps(quads, s, e, off, n, gaps);
            walked += take;
            last = end;
        }
        if (dot > 0f)
        {
            float d = dot * 0.5f;
            Vector2 c = last + off;
            quads.Add(new Vector2(c.x - d, c.y - d));
            quads.Add(new Vector2(c.x + d, c.y - d));
            quads.Add(new Vector2(c.x + d, c.y + d));
            quads.Add(new Vector2(c.x - d, c.y + d));
        }
    }

    static void AddQuad(List<Vector2> quads, Vector2 s, Vector2 e, Vector2 n)
    {
        quads.Add(s - n);
        quads.Add(s + n);
        quads.Add(e + n);
        quads.Add(e - n);
    }

    // s→e 조각에서 gaps의 x 구간에 들어가는 부분을 빼고 나머지만 띠로 넣는다.
    static void AddOutsideGaps(List<Vector2> quads, Vector2 s, Vector2 e, Vector2 off, Vector2 n, IList<Vector2> gaps)
    {
        float t0 = 0f;
        var cuts = new List<Vector2>(); // 조각 위의 매개변수 구간(0~1)
        float dx = e.x - s.x;
        for (int g = 0; g < gaps.Count; g++)
        {
            float gx0 = Mathf.Min(gaps[g].x, gaps[g].y), gx1 = Mathf.Max(gaps[g].x, gaps[g].y);
            if (Mathf.Abs(dx) < 0.0001f)
            {
                if (s.x >= gx0 && s.x <= gx1) return; // 세로 조각이 통째로 구간 안
                continue;
            }
            float a = (gx0 - s.x) / dx, b = (gx1 - s.x) / dx;
            if (a > b) { float tmp = a; a = b; b = tmp; }
            a = Mathf.Max(a, 0f);
            b = Mathf.Min(b, 1f);
            if (b > a) cuts.Add(new Vector2(a, b));
        }
        cuts.Sort((p, q) => p.x.CompareTo(q.x));
        foreach (var c in cuts)
        {
            if (c.x > t0) AddQuad(quads, Vector2.Lerp(s, e, t0) + off, Vector2.Lerp(s, e, c.x) + off, n);
            t0 = Mathf.Max(t0, c.y);
        }
        if (t0 < 1f) AddQuad(quads, Vector2.Lerp(s, e, t0) + off, e + off, n);
    }

    // 모서리를 깎은 사각형의 꼭짓점(왼쪽 위에서 시계 방향). cut: 왼쪽 위, 오른쪽 위, 오른쪽 아래, 왼쪽 아래.
    public static void FramePolygon(float w, float h, Vector4 cut, List<Vector2> poly)
    {
        poly.Clear();
        if (w <= 0f || h <= 0f) return;
        float m = Mathf.Min(w, h) * 0.5f;
        float a = Mathf.Clamp(cut.x, 0f, m), b = Mathf.Clamp(cut.y, 0f, m), c = Mathf.Clamp(cut.z, 0f, m), d = Mathf.Clamp(cut.w, 0f, m);
        poly.Add(new Vector2(0f, a));
        if (a > 0f) poly.Add(new Vector2(a, 0f));
        poly.Add(new Vector2(w - b, 0f));
        if (b > 0f) poly.Add(new Vector2(w, b));
        poly.Add(new Vector2(w, h - c));
        if (c > 0f) poly.Add(new Vector2(w - c, h));
        poly.Add(new Vector2(d, h));
        if (d > 0f) poly.Add(new Vector2(0f, h - d));
    }

    // 틀 테두리: 변마다 안쪽으로 edge 굵기의 띠(사각형 꼭짓점 넷씩).
    public static void FrameEdgeQuads(List<Vector2> poly, float edge, List<Vector2> quads)
    {
        quads.Clear();
        if (poly == null || poly.Count < 3 || edge <= 0f) return;
        int n = poly.Count;
        for (int i = 0; i < n; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % n];
            Vector2 dv = b - a;
            float len = dv.magnitude;
            if (len < 0.0001f) continue;
            Vector2 dir = dv / len;
            Vector2 inward = new Vector2(-dir.y, dir.x) * edge; // 시계 방향(y 아래)이라 안쪽
            quads.Add(a);
            quads.Add(b);
            quads.Add(b + inward);
            quads.Add(a + inward);
        }
    }

    // 화면에서 1픽셀 아래로 가늘어지지 않게 한 굵기(작은 창에서 선이 끊기거나 사라지지 않게).
    public static float MinPixelWidth(float width, float scaleFactor)
    {
        if (scaleFactor <= 0.0001f) return width;
        return Mathf.Max(width, 1f / scaleFactor);
    }
}
