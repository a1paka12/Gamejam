using UnityEngine;
using UnityEngine.UI;

// 소품에 붙는 작은 글자판(문 표지, 단말 파일 이름, 삭제 글자). 실행할 때 월드 공간 캔버스와 legacy Text를 만든다.
// 글꼴은 UiFonts에서 고르고, 정해진 칸(Size) 안에 들어가게 글자 크기를 줄인다(MaxFontSize~MinFontSize).
// 오브젝트의 앞(+Z)에서 읽힌다. 클릭을 막지 않는다.
public class PlaySign : MonoBehaviour
{
    public enum Face { Body, BodyBold, Mono, Serif }

    [TextArea] public string Text = "";
    public Face Typeface = Face.Body;
    public Color Color = new Color(0.851f, 0.867f, 0.886f); // #D9DDE2
    // 글자 칸 크기(미터).
    public Vector2 Size = new Vector2(0.5f, 0.2f);
    // 글자 크기(캔버스 단위, 1m = PixelsPerMeter).
    public int MaxFontSize = 60;
    public int MinFontSize = 24;
    public TextAnchor Alignment = TextAnchor.MiddleCenter;
    public float LineSpacing = 1.05f;

    const float PixelsPerMeter = 1000f;

    Text label;

    void Awake()
    {
        var go = new GameObject("SignCanvas", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // 캔버스 앞은 -Z라 뒤집는다
        go.transform.localScale = Vector3.one / PixelsPerMeter;
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        ((RectTransform)go.transform).sizeDelta = Size * PixelsPerMeter;

        var tgo = new GameObject("Text", typeof(RectTransform));
        tgo.transform.SetParent(go.transform, false);
        var trt = (RectTransform)tgo.transform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        label = tgo.AddComponent<Text>();
        label.font = PickFont();
        label.color = Color;
        label.alignment = Alignment;
        label.lineSpacing = LineSpacing;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        label.resizeTextForBestFit = true;
        label.resizeTextMaxSize = Mathf.Max(1, MaxFontSize);
        label.resizeTextMinSize = Mathf.Clamp(MinFontSize, 1, Mathf.Max(1, MaxFontSize));
        label.fontSize = Mathf.Max(1, MaxFontSize);
        label.raycastTarget = false;
        label.supportRichText = false;
        label.text = Text;
    }

    Font PickFont()
    {
        switch (Typeface)
        {
            case Face.BodyBold: return UiFonts.BodyBold;
            case Face.Mono: return UiFonts.Mono;
            case Face.Serif: return UiFonts.Serif;
            default: return UiFonts.Body;
        }
    }

    public void SetText(string s)
    {
        Text = s ?? "";
        if (label != null) label.text = Text;
    }

    public void SetColor(Color c)
    {
        Color = c;
        if (label != null) label.color = c;
    }
}
