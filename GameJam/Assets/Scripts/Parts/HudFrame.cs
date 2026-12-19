using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// HUD 틀. 모서리를 사선으로 깎은 사각형의 채움과 테두리를 UI 메시로 그린다(스프라이트·9-슬라이스 없음).
// 모양 계산은 HudGeometry(FramePolygon, FrameEdgeQuads). 크기는 RectTransform을 따른다.
// 테두리는 안쪽으로 EdgeWidth만큼(화면에서 1픽셀 아래로 내려가지 않는다). 채움·테두리 색은 꼭짓점 색으로 넣고,
// Graphic.color는 둘 다에 곱한다. 채움 알파가 0이어도 누름(레이캐스트)은 받는다.
// CanvasRenderer가 있어야 그려진다. Image·Text처럼 RequireComponent로 함께 붙인다(Graphic 자체는 붙여 주지 않는다).
[RequireComponent(typeof(CanvasRenderer))]
public class HudFrame : MaskableGraphic
{
    [SerializeField] Color fillColor = new Color(0f, 0f, 0f, 0f);
    [SerializeField] Color edgeColor = Color.white;
    [SerializeField] float edgeWidth = 1f;
    [SerializeField] Vector4 cut;  // x 왼쪽 위, y 오른쪽 위, z 오른쪽 아래, w 왼쪽 아래
    float builtScale = -1f;

    static readonly List<Vector2> poly = new List<Vector2>();
    static readonly List<Vector2> quads = new List<Vector2>();

    public Color FillColor
    {
        get => fillColor;
        set { if (fillColor != value) { fillColor = value; SetVerticesDirty(); } }
    }

    public Color EdgeColor
    {
        get => edgeColor;
        set { if (edgeColor != value) { edgeColor = value; SetVerticesDirty(); } }
    }

    public float EdgeWidth
    {
        get => edgeWidth;
        set { if (!Mathf.Approximately(edgeWidth, value)) { edgeWidth = value; SetVerticesDirty(); } }
    }

    public void SetCut(float topLeft, float topRight, float bottomRight, float bottomLeft)
    {
        cut = new Vector4(topLeft, topRight, bottomRight, bottomLeft);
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

    void LateUpdate()
    {
        if (!Mathf.Approximately(builtScale, ScaleFactor)) SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        builtScale = ScaleFactor;
        var r = rectTransform.rect;
        HudGeometry.FramePolygon(r.width, r.height, cut, poly);
        if (poly.Count < 3) return;
        Color tint = color;
        Color32 fill = fillColor * tint;
        Color32 edge = edgeColor * tint;

        if (fill.a > 0)
        {
            // 볼록 다각형이라 가운데에서 부채꼴로 나눈다.
            int c0 = vh.currentVertCount;
            vh.AddVert(new Vector3(r.xMin + r.width * 0.5f, r.yMax - r.height * 0.5f, 0f), fill, Vector2.zero);
            for (int i = 0; i < poly.Count; i++) vh.AddVert(ToLocal(r, poly[i]), fill, Vector2.zero);
            for (int i = 0; i < poly.Count; i++) vh.AddTriangle(c0, c0 + 1 + i, c0 + 1 + (i + 1) % poly.Count);
        }

        if (edge.a > 0 && edgeWidth > 0f)
        {
            HudGeometry.FrameEdgeQuads(poly, HudGeometry.MinPixelWidth(edgeWidth, builtScale), quads);
            for (int q = 0; q + 3 < quads.Count; q += 4)
            {
                int e0 = vh.currentVertCount;
                for (int k = 0; k < 4; k++) vh.AddVert(ToLocal(r, quads[q + k]), edge, Vector2.zero);
                vh.AddTriangle(e0, e0 + 1, e0 + 2);
                vh.AddTriangle(e0, e0 + 2, e0 + 3);
            }
        }
    }

    static Vector3 ToLocal(Rect r, Vector2 p) => new Vector3(r.xMin + p.x, r.yMax - p.y, 0f);

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        SetVerticesDirty();
    }
}
