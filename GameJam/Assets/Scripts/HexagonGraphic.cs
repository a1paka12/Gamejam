using UnityEngine;
using UnityEngine.UI;

// 여섯 축 레이더 차트. 배경 격자 육각형 + 값 다각형을 메시로 직접 그린다.
// 꼭짓점 순서는 Axis 순서이고, 0번 축이 맨 위에서 시작해 시계 방향으로 돈다.
[RequireComponent(typeof(CanvasRenderer))]
public class HexagonGraphic : Graphic
{
    const int N = 6;

    public Color gridColor = new Color(1f, 1f, 1f, 0.12f);
    public Color spokeColor = new Color(1f, 1f, 1f, 0.08f);
    public Color fillColor = new Color(0.50f, 0.70f, 0.66f, 0.35f);
    public Color outlineColor = new Color(0.50f, 0.70f, 0.66f, 0.95f);

    public int gridRings = 4;
    public float gridLineWidth = 1.5f;
    public float outlineWidth = 3f;

    // 값이 바뀔 때 부드럽게 따라가게 한다. 초당 이동량(0~100 단위).
    public bool animate = true;
    public float animateSpeed = 120f;

    readonly float[] target = new float[N];
    readonly float[] shown = new float[N];

    // 0~100 값 여섯 개. 음수는 0으로 본다.
    public void SetValues(float[] values0to100)
    {
        for (int i = 0; i < N; i++)
        {
            float v = (values0to100 != null && i < values0to100.Length) ? values0to100[i] : 0f;
            target[i] = Mathf.Clamp(v, 0f, 100f);
            if (!animate) shown[i] = target[i];
        }
        SetVerticesDirty();
    }

    // 애니메이션 없이 바로 그 값으로 그린다.
    public void SetValuesInstant(float[] values0to100)
    {
        SetValues(values0to100);
        for (int i = 0; i < N; i++) shown[i] = target[i];
        SetVerticesDirty();
    }

    // 육각형 반지름(캔버스 단위). 라벨 배치용.
    public float Radius => Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * 0.5f;

    // i번 축 방향의 점. 중심 기준 로컬 좌표.
    public static Vector2 Corner(int i, float radius)
    {
        float deg = 90f - 60f * i;
        float rad = deg * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * radius;
    }

    void Update()
    {
        if (!animate) return;
        bool changed = false;
        float step = animateSpeed * Time.unscaledDeltaTime;
        for (int i = 0; i < N; i++)
        {
            if (!Mathf.Approximately(shown[i], target[i]))
            {
                shown[i] = Mathf.MoveTowards(shown[i], target[i], step);
                changed = true;
            }
        }
        if (changed) SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect r = GetPixelAdjustedRect();
        Vector2 c = r.center;
        float radius = Mathf.Min(r.width, r.height) * 0.5f - outlineWidth;
        if (radius <= 0f) return;

        Color tint = color;

        // 격자 고리
        for (int ring = 1; ring <= gridRings; ring++)
        {
            float rr = radius * ring / gridRings;
            for (int i = 0; i < N; i++)
                AddLine(vh, c + Corner(i, rr), c + Corner((i + 1) % N, rr), gridLineWidth, gridColor * tint);
        }

        // 바큇살
        for (int i = 0; i < N; i++)
            AddLine(vh, c, c + Corner(i, radius), gridLineWidth, spokeColor * tint);

        // 값 다각형
        var pts = new Vector2[N];
        for (int i = 0; i < N; i++)
            pts[i] = c + Corner(i, radius * shown[i] / 100f);

        int centerIndex = vh.currentVertCount;
        AddVert(vh, c, fillColor * tint);
        for (int i = 0; i < N; i++) AddVert(vh, pts[i], fillColor * tint);
        for (int i = 0; i < N; i++)
            vh.AddTriangle(centerIndex, centerIndex + 1 + i, centerIndex + 1 + (i + 1) % N);

        for (int i = 0; i < N; i++)
            AddLine(vh, pts[i], pts[(i + 1) % N], outlineWidth, outlineColor * tint);
    }

    static void AddVert(VertexHelper vh, Vector2 p, Color col)
    {
        UIVertex v = UIVertex.simpleVert;
        v.position = new Vector3(p.x, p.y, 0f);
        v.color = col;
        vh.AddVert(v);
    }

    // 두 점 사이 두께 있는 선. 꼭짓점 이음새가 비지 않게 양끝을 반 두께만큼 늘린다.
    static void AddLine(VertexHelper vh, Vector2 a, Vector2 b, float width, Color col)
    {
        Vector2 d = b - a;
        float len = d.magnitude;
        if (len < 0.0001f) return;
        d /= len;
        Vector2 n = new Vector2(-d.y, d.x) * (width * 0.5f);
        Vector2 ext = d * (width * 0.5f);
        a -= ext;
        b += ext;

        int i0 = vh.currentVertCount;
        AddVert(vh, a + n, col);
        AddVert(vh, b + n, col);
        AddVert(vh, b - n, col);
        AddVert(vh, a - n, col);
        vh.AddTriangle(i0, i0 + 1, i0 + 2);
        vh.AddTriangle(i0, i0 + 2, i0 + 3);
    }
}
