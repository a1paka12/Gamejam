using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// HUD 선. 스프라이트 없이 UI 메시로 꺾은선을 긋는다(모양 계산은 HudGeometry.LineQuads).
// 점 좌표는 이 RectTransform의 왼쪽 위 기준(x 오른쪽, y 아래, 캔버스 단위). GameFlow.Place와 같은 좌표계.
// Progress(0~1)만큼 앞에서부터 그린다(선이 왼쪽에서 그어지며 나타나는 움직임).
// 굵기는 화면에서 1픽셀 아래로 내려가지 않는다(창이 작아 캔버스 1단위가 1픽셀보다 작을 때 선이 끊기지 않게).
// CanvasRenderer가 있어야 그려진다. Image·Text처럼 RequireComponent로 함께 붙인다(Graphic 자체는 붙여 주지 않는다).
[RequireComponent(typeof(CanvasRenderer))]
public class HudLine : MaskableGraphic
{
    readonly List<Vector2> points = new List<Vector2>();
    readonly List<Vector2> gaps = new List<Vector2>();   // 긋지 않는 x 구간(버튼 자리)
    static readonly List<Vector2> quads = new List<Vector2>();
    [SerializeField] float width = 1f;
    [SerializeField] float progress = 1f;
    [SerializeField] float dotSize;   // 0보다 크면 그린 끝에 네모 점
    float builtScale = -1f;

    public float Width
    {
        get => width;
        set { if (!Mathf.Approximately(width, value)) { width = value; SetVerticesDirty(); } }
    }

    public float Progress
    {
        get => progress;
        set
        {
            value = Mathf.Clamp01(value);
            if (!Mathf.Approximately(progress, value)) { progress = value; SetVerticesDirty(); }
        }
    }

    public float DotSize
    {
        get => dotSize;
        set { if (!Mathf.Approximately(dotSize, value)) { dotSize = value; SetVerticesDirty(); } }
    }

    public int PointCount => points.Count;

    // 긋지 않는 x 구간들(x = 시작, y = 끝)을 정한다. 같은 값이면 다시 그리지 않는다.
    public void SetGaps(List<Vector2> newGaps)
    {
        bool same = newGaps != null && newGaps.Count == gaps.Count;
        for (int i = 0; same && i < gaps.Count; i++) same = (gaps[i] - newGaps[i]).sqrMagnitude < 0.25f;
        if (same || (newGaps == null && gaps.Count == 0)) return;
        gaps.Clear();
        if (newGaps != null) gaps.AddRange(newGaps);
        SetVerticesDirty();
    }

    public void SetPoints(params Vector2[] pts)
    {
        points.Clear();
        if (pts != null) points.AddRange(pts);
        SetVerticesDirty();
    }

    float ScaleFactor
    {
        get
        {
            var c = canvas;
            if (c == null) return 1f;
            c = c.rootCanvas;
            return c != null ? c.scaleFactor : 1f;
        }
    }

    // 창 크기가 바뀌어 캔버스 배율이 바뀌면 굵기를 다시 맞춘다.
    void LateUpdate()
    {
        if (!Mathf.Approximately(builtScale, ScaleFactor)) SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        builtScale = ScaleFactor;
        float w = HudGeometry.MinPixelWidth(width, builtScale);
        HudGeometry.LineQuads(points, w, progress, dotSize, quads, gaps);
        var r = rectTransform.rect;
        Color32 c = color;
        for (int q = 0; q + 3 < quads.Count; q += 4)
        {
            int i0 = vh.currentVertCount;
            for (int k = 0; k < 4; k++)
                vh.AddVert(new Vector3(r.xMin + quads[q + k].x, r.yMax - quads[q + k].y, 0f), c, Vector2.zero);
            vh.AddTriangle(i0, i0 + 1, i0 + 2);
            vh.AddTriangle(i0, i0 + 2, i0 + 3);
        }
    }

    // 전체 길이(캔버스 단위).
    public float Length
    {
        get
        {
            float len = 0f;
            for (int i = 1; i < points.Count; i++) len += Vector2.Distance(points[i - 1], points[i]);
            return len;
        }
    }
}
