using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 서명 획들을 일정 굵기의 선으로 그리는 uGUI 그래픽. 단계(0~4)가 오를수록 획이 닳아 둥글어진다.
[RequireComponent(typeof(CanvasRenderer))]
public class SignatureGraphic : MaskableGraphic
{
    // 단계별 다시 찍기 간격(사각형 짧은 변에 대한 비율). 성기게 찍을수록 꺾인 곳이 크게 깎인다.
    static readonly float[] SpacingByLevel = { 0f, 0.015f, 0.035f, 0.06f, 0.10f };
    // 단계별로 양 끝점을 이웃 점 쪽으로 당기는 비율. 삐친 끝이 짧아진다.
    static readonly float[] WearByLevel = { 0f, 0f, 0.25f, 0.45f, 0.6f };
    const int JoinSegments = 8;
    const int MaxVerts = 60000;

    readonly List<List<Vector2>> strokes = new List<List<Vector2>>();
    int smoothLevel;
    [SerializeField] float thickness = 3f;

    // 선 굵기(캔버스 단위). 기본 3.
    public float Thickness
    {
        get => thickness;
        set { thickness = Mathf.Max(0.1f, value); SetVerticesDirty(); }
    }

    // 지금 매끄럽게 하기 단계(0~4).
    public int SmoothLevel => smoothLevel;

    // 그릴 획을 바꾼다. 좌표는 이 RectTransform 안의 0~1 비율. 넘긴 목록은 복사해 둔다.
    public void SetStrokes(IList<List<Vector2>> newStrokes)
    {
        strokes.Clear();
        if (newStrokes != null)
        {
            for (int i = 0; i < newStrokes.Count; i++)
            {
                var s = newStrokes[i];
                if (s == null || s.Count == 0) continue;
                strokes.Add(new List<Vector2>(s));
            }
        }
        SetVerticesDirty();
    }

    // 매끄럽게 하기 단계를 0~4로 정한다.
    public void SetSmoothLevel(int level)
    {
        smoothLevel = Mathf.Clamp(level, 0, 4);
        SetVerticesDirty();
    }

    // 획마다 다듬은 뒤 선분 사각형과 둥근 이음매로 메시를 만든다.
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (strokes.Count == 0) return;

        Rect r = rectTransform.rect;
        if (r.width <= 0f || r.height <= 0f) return;

        float half = Mathf.Max(0.05f, thickness * 0.5f);
        float minDim = Mathf.Min(r.width, r.height);
        Color32 c = color;

        for (int s = 0; s < strokes.Count; s++)
        {
            var src = strokes[s];
            var pts = new List<Vector2>(src.Count);
            for (int i = 0; i < src.Count; i++)
                pts.Add(new Vector2(r.xMin + src[i].x * r.width, r.yMin + src[i].y * r.height));

            pts = Smooth(pts, smoothLevel, minDim);
            if (pts.Count == 0) continue;

            if (pts.Count == 1)
            {
                if (vh.currentVertCount + JoinSegments + 1 > MaxVerts) return;
                AddDisc(vh, pts[0], half, c);
                continue;
            }

            for (int i = 0; i < pts.Count - 1; i++)
            {
                if (vh.currentVertCount + 4 > MaxVerts) return;
                AddSegment(vh, pts[i], pts[i + 1], half, c);
            }
            for (int i = 0; i < pts.Count; i++)
            {
                if (vh.currentVertCount + JoinSegments + 1 > MaxVerts) break;
                AddDisc(vh, pts[i], half, c);
            }
        }
    }

    // 단계에 맞춰 성기게 다시 찍고, 끝을 닳게 하고, Chaikin을 건다.
    static List<Vector2> Smooth(List<Vector2> pts, int level, float minDim)
    {
        if (level <= 0 || pts.Count < 2) return pts;

        float spacing = minDim * SpacingByLevel[level];
        if (spacing > 0f) pts = SignatureMath.Resample(pts, spacing);

        float wear = WearByLevel[level];
        int n = pts.Count;
        if (wear > 0f && n >= 3)
        {
            pts[0] = Vector2.Lerp(pts[0], pts[1], wear);
            pts[n - 1] = Vector2.Lerp(pts[n - 1], pts[n - 2], wear);
        }
        return SignatureMath.Chaikin(pts, level);
    }

    static void AddSegment(VertexHelper vh, Vector2 a, Vector2 b, float half, Color32 c)
    {
        Vector2 d = b - a;
        float len = d.magnitude;
        if (len < 1e-4f) return;
        Vector2 n = new Vector2(-d.y, d.x) / len * half;

        int i0 = vh.currentVertCount;
        vh.AddVert(Vert(a - n, c));
        vh.AddVert(Vert(a + n, c));
        vh.AddVert(Vert(b + n, c));
        vh.AddVert(Vert(b - n, c));
        vh.AddTriangle(i0, i0 + 1, i0 + 2);
        vh.AddTriangle(i0, i0 + 2, i0 + 3);
    }

    static void AddDisc(VertexHelper vh, Vector2 center, float radius, Color32 c)
    {
        int i0 = vh.currentVertCount;
        vh.AddVert(Vert(center, c));
        for (int k = 0; k < JoinSegments; k++)
        {
            float ang = k * Mathf.PI * 2f / JoinSegments;
            vh.AddVert(Vert(center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius, c));
        }
        for (int k = 0; k < JoinSegments; k++)
            vh.AddTriangle(i0, i0 + 1 + k, i0 + 1 + (k + 1) % JoinSegments);
    }

    static UIVertex Vert(Vector2 p, Color32 c)
    {
        var v = UIVertex.simpleVert;
        v.position = new Vector3(p.x, p.y, 0f);
        v.color = c;
        return v;
    }
}
