using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 말 조각을 띄우는 화면 맨 위 캔버스. 조각은 화면 좌우 가장자리의 빈자리에 떠서 1.5초 머물고,
// 끝 글자부터 한 글자씩 지워지며 사라진다(대본 11절). 흐린 회색 legacy Text, 강조·떨림·소리 없음.
// 입력을 받지 않는다(레이캐스터 없음, raycastTarget 끔). 심사 화면의 버튼·입력칸·글·랙 자리와 겹치는 자리는 쓰지 않는다.
public class WhisperOverlay : MonoBehaviour
{
    // 글자 크기, 색. 랙 문장(RackTicker)과 같은 흐린 회색.
    public int FontSize = 20;
    public Color TextColor = new Color(0.62f, 0.62f, 0.62f, 0.6f);

    // 놓을 수 있는 자리. 1920x1080 기준, 왼쪽 위에서 아래로. 아래쪽 자막·기록 줄·막대(약 800부터)는 쓰지 않는다.
    public float TopY = 120f;
    public float BottomY = 780f;
    public float RowStep = 44f;
    public float EdgeMargin = 28f;   // 화면 끝에서 띄우는 거리
    public float ClearPad = 18f;     // 다른 것과 떨어뜨리는 거리

    const float StageW = 1920f, StageH = 1080f;

    RectTransform stage;
    Font font;
    Transform obstacleRoot;
    readonly List<Text> live = new List<Text>();
    System.Random rng = new System.Random();

    // parent 아래에 맨 위 캔버스를 만든다. obstacleRoot 아래의 화면 UI(Overlay 캔버스)를 피해서 놓는다.
    public static WhisperOverlay Create(Transform parent, Font font, Transform obstacleRoot, int sortingOrder)
    {
        var go = new GameObject("Whisper Canvas", typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        // 심사 화면과 같은 기준(1920x1080, Expand)이라 좌표가 그대로 맞는다.
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(StageW, StageH);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        var stageGo = new GameObject("Stage", typeof(RectTransform));
        stageGo.layer = 5;
        var st = (RectTransform)stageGo.transform;
        st.SetParent(go.transform, false);
        st.anchorMin = st.anchorMax = new Vector2(0.5f, 0.5f);
        st.pivot = new Vector2(0.5f, 0.5f);
        st.anchoredPosition = Vector2.zero;
        st.sizeDelta = new Vector2(StageW, StageH);

        var o = go.AddComponent<WhisperOverlay>();
        o.stage = st;
        o.font = font;
        o.obstacleRoot = obstacleRoot;
        return o;
    }

    public void SetSeed(int seed) => rng = new System.Random(seed);

    // 떠 있는 조각 수.
    public int LiveCount => live.Count;

    // 조각 하나를 빈 가장자리에 띄운다. 빈자리가 없거나 글이 비면 띄우지 않고 false.
    // extraObstacles는 화면 UI 밖에서 피해야 할 영역(랙 자리 등). null이어도 된다.
    public bool Show(string fragment, float holdSec, float eraseSec, IList<RectTransform> extraObstacles)
    {
        if (string.IsNullOrWhiteSpace(fragment) || stage == null) return false;
        string s = fragment.Trim();

        var t = MakeText(s);
        float w = t.preferredWidth;
        if (w <= 1f) w = s.Length * FontSize;
        w += 4f;
        float h = FontSize * 1.5f;

        if (!TryFindSpot(w, h, extraObstacles, out Vector2 at))
        {
            Destroy(t.gameObject);
            return false;
        }

        var rt = t.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(at.x, -at.y);
        rt.sizeDelta = new Vector2(w, h);

        live.Add(t);
        StartCoroutine(Life(t, s, holdSec, eraseSec));
        return true;
    }

    // 떠 있는 조각과 진행 중인 지우기를 모두 치운다.
    public void Clear()
    {
        StopAllCoroutines();
        foreach (var t in live) if (t != null) Destroy(t.gameObject);
        live.Clear();
    }

    void OnDisable() => Clear();

    // 1.5초 머문 뒤 끝 글자부터 한 글자씩 지운다(입력칸에서 지울 때와 같은 모양). 흐려지지 않는다.
    IEnumerator Life(Text t, string s, float hold, float erase)
    {
        yield return new WaitForSecondsRealtime(Mathf.Max(0f, hold));
        int n = s.Length;
        float step = Mathf.Max(0.01f, erase / Mathf.Max(1, n));
        int k = n;
        while (k > 0)
        {
            k--;
            if (k > 0 && char.IsHighSurrogate(s[k - 1])) k--; // 서로게이트 쌍은 함께 지운다
            if (t == null) yield break;
            t.text = s.Substring(0, k);
            yield return new WaitForSecondsRealtime(step);
        }
        live.Remove(t);
        if (t != null) Destroy(t.gameObject);
    }

    Text MakeText(string s)
    {
        var go = new GameObject("Whisper", typeof(RectTransform));
        go.layer = 5;
        var rt = (RectTransform)go.transform;
        rt.SetParent(stage, false);
        var t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = FontSize;
        t.fontStyle = FontStyle.Normal;
        t.color = TextColor;
        // 왼쪽 정렬: 지워질 때 첫 글자 자리가 그대로 있다.
        t.alignment = TextAnchor.MiddleLeft;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.supportRichText = false;
        t.raycastTarget = false;
        t.text = s;
        return t;
    }

    // 좌우 가장자리 후보 중 아무것과도 겹치지 않는 자리 하나를 고른다. 좌표는 1920x1080, 왼쪽 위 기준(y 아래로).
    bool TryFindSpot(float w, float h, IList<RectTransform> extra, out Vector2 at)
    {
        var blocks = CollectObstacles(extra);
        var free = new List<Vector2>();
        for (float y = TopY; y + h <= BottomY; y += RowStep)
        {
            var left = new Vector2(EdgeMargin, y);
            var right = new Vector2(StageW - EdgeMargin - w, y);
            if (IsFree(new Rect(left.x, left.y, w, h), blocks)) free.Add(left);
            if (right.x > left.x && IsFree(new Rect(right.x, right.y, w, h), blocks)) free.Add(right);
        }
        if (free.Count == 0)
        {
            at = Vector2.zero;
            return false;
        }
        at = free[rng.Next(free.Count)];
        return true;
    }

    bool IsFree(Rect r, List<Rect> blocks)
    {
        var padded = new Rect(r.x - ClearPad, r.y - ClearPad, r.width + ClearPad * 2f, r.height + ClearPad * 2f);
        foreach (var b in blocks) if (b.Overlaps(padded)) return false;
        return true;
    }

    // 화면 UI 중 보이는 것(글이 있는 Text, 이미지, 버튼·입력칸)과 떠 있는 조각, 추가 영역.
    // 화면 전체를 덮는 배경은 뺀다. 3D 월드 캔버스는 화면 좌표가 아니라서 뺀다.
    List<Rect> CollectObstacles(IList<RectTransform> extra)
    {
        var list = new List<Rect>();
        if (obstacleRoot != null)
        {
            foreach (var g in obstacleRoot.GetComponentsInChildren<Graphic>(false))
            {
                if (g == null || !g.enabled) continue;
                if (g.transform.IsChildOf(transform)) continue;
                var c = g.canvas;
                if (c == null || c.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                if (g is Text tx && string.IsNullOrWhiteSpace(tx.text)) continue;
                var r = ToStage(g.rectTransform);
                if (r.width * r.height > StageW * StageH * 0.4f) continue;
                list.Add(r);
            }
        }
        foreach (var t in live) if (t != null) list.Add(ToStage(t.rectTransform));
        if (extra != null)
            foreach (var rt in extra) if (rt != null) list.Add(ToStage(rt));
        return list;
    }

    readonly Vector3[] corners = new Vector3[4];

    // Overlay 캔버스의 월드 좌표는 화면 픽셀이다. 이 캔버스의 Stage로 옮긴 뒤 왼쪽 위 기준으로 바꾼다.
    Rect ToStage(RectTransform rt)
    {
        rt.GetWorldCorners(corners);
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = stage.InverseTransformPoint(corners[i]);
            minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
            minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
        }
        return new Rect(minX + StageW * 0.5f, StageH * 0.5f - maxY, maxX - minX, maxY - minY);
    }
}
