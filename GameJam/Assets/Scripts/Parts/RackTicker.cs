using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 랙 패널 안에서 문장들이 아래에서 위로 천천히 흐르게 한다. 흐린 회색 legacy Text, 강조 없음.
public class RackTicker : MonoBehaviour
{
    // 위로 흐르는 속도(캔버스 단위/초).
    public float Speed = 18f;
    // 글자 크기.
    public int FontSize = 22;
    // 줄 사이 간격(캔버스 단위).
    public float LineGap = 16f;
    // 좌우 여백.
    public float SidePadding = 12f;
    // 글자 색. 흐린 회색.
    public Color TextColor = new Color(0.62f, 0.62f, 0.62f, 0.6f);

    readonly List<string> lines = new List<string>();
    readonly List<Text> live = new List<Text>();
    readonly Stack<Text> pool = new Stack<Text>();
    Font font;
    int nextIndex;
    bool running;
    bool needsPrefill;

    RectTransform Area => (RectTransform)transform;

    // 지금 흐르고 있는가.
    public bool IsRunning => running;

    // parent를 꽉 채우는 티커를 만든다(넘친 글자는 잘라 보인다). font가 null이면 OS 한글 글꼴을 쓴다.
    public static RackTicker Create(RectTransform parent, Font font)
    {
        if (parent == null) return null;

        var go = new GameObject("RackTicker", typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        go.AddComponent<RectMask2D>();

        var t = go.AddComponent<RackTicker>();
        t.font = font != null ? font : DefaultFont();
        return t;
    }

    // 흘릴 문장을 바꾸고 처음부터 다시 흘린다. 화면은 미리 채워 둔다. 비면 멈춘다.
    public void SetLines(IList<string> newLines)
    {
        lines.Clear();
        if (newLines != null)
            foreach (var s in newLines)
                if (!string.IsNullOrWhiteSpace(s)) lines.Add(s);

        ClearLive();
        nextIndex = 0;
        running = lines.Count > 0;
        needsPrefill = running;
        if (running) Prefill();
    }

    // 흐름을 멈추고 문장을 모두 감춘다(판정 화면에서 랙이 꺼질 때).
    public void Stop()
    {
        running = false;
        needsPrefill = false;
        ClearLive();
    }

    void Update()
    {
        if (!running || lines.Count == 0) return;
        float h = Area.rect.height;
        if (h <= 0f) return;
        if (needsPrefill) { Prefill(); return; }

        float dy = Speed * Time.deltaTime;
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var rt = live[i].rectTransform;
            rt.anchoredPosition += new Vector2(0f, dy);
            if (rt.anchoredPosition.y > h) Recycle(i);
        }

        // 가장 아래 줄이 간격만큼 올라왔으면 다음 줄을 아래에서 들인다.
        if (live.Count == 0) Spawn(0f);
        else
        {
            var lowest = live[live.Count - 1].rectTransform;
            if (lowest.anchoredPosition.y >= LineGap) Spawn(lowest.anchoredPosition.y - LineGap);
        }
    }

    // 위에서 아래까지 줄을 미리 깔아 둔다. 영역 높이가 아직 0이면 다음 Update에서 다시 한다.
    void Prefill()
    {
        float h = Area.rect.height;
        if (h <= 0f) return;
        needsPrefill = false;
        float y = h;
        int guard = 0;
        while (y > 0f && guard++ < 200)
        {
            var t = Spawn(y);
            if (t == null) break;
            y = t.rectTransform.anchoredPosition.y - LineGap;
        }
    }

    // 새 줄의 위쪽 가장자리를 영역 아래 기준 topY에 둔다. 새 줄은 live 끝(가장 아래)에 붙는다.
    Text Spawn(float topY)
    {
        if (lines.Count == 0) return null;
        string s = lines[nextIndex % lines.Count];
        nextIndex = (nextIndex + 1) % lines.Count;

        var t = pool.Count > 0 ? pool.Pop() : MakeText();
        t.gameObject.SetActive(true);
        t.text = s;
        t.font = font;
        t.fontSize = FontSize;
        t.color = TextColor;

        var rt = t.rectTransform;
        rt.sizeDelta = new Vector2(-SidePadding * 2f, FontSize * 1.4f);
        float ph = t.cachedTextGenerator != null ? t.preferredHeight : 0f;
        float height = Mathf.Max(FontSize * 1.4f, ph);
        rt.sizeDelta = new Vector2(-SidePadding * 2f, height);
        // 새 줄의 위쪽이 topY에 오도록 피벗(아래)을 내린다.
        rt.anchoredPosition = new Vector2(0f, topY - height);

        live.Add(t);
        return t;
    }

    Text MakeText()
    {
        var go = new GameObject("Line", typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(transform, false);
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);

        var t = go.AddComponent<Text>();
        t.raycastTarget = false;
        t.alignment = TextAnchor.UpperLeft;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.supportRichText = false;
        return t;
    }

    void Recycle(int index)
    {
        var t = live[index];
        live.RemoveAt(index);
        t.gameObject.SetActive(false);
        pool.Push(t);
    }

    void ClearLive()
    {
        for (int i = live.Count - 1; i >= 0; i--) Recycle(i);
    }

    float LineHeightGuess() => FontSize * 1.4f;

    static Font DefaultFont()
    {
        return Font.CreateDynamicFontFromOSFont(
            new[] { "Apple SD Gothic Neo", "Malgun Gothic", "NanumGothic", "Arial" }, 32);
    }
}
