using UnityEngine;
using UnityEngine.UI;

// 3D 공간에 뜨는 글자판(문 이름, 파일 이름 등). 실행할 때 월드 공간 캔버스와 legacy Text를 만든다.
// 오브젝트의 앞(+Z)에서 읽히게 놓인다. 클릭을 막지 않는다.
public class WorldLabel : MonoBehaviour
{
    [TextArea] public string Text = "";
    public int FontSize = 48;
    public Color Color = new Color(0.82f, 0.86f, 0.9f);
    // 글자판 크기(미터).
    public Vector2 Size = new Vector2(1.2f, 0.3f);

    const float PixelsPerMeter = 200f;
    static Font font;

    Text label;

    void Awake()
    {
        if (font == null)
            font = Font.CreateDynamicFontFromOSFont(new[] { "Apple SD Gothic Neo", "Malgun Gothic", "NanumGothic", "Arial" }, 32);

        var go = new GameObject("LabelCanvas", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        // 캔버스는 -Z 쪽을 앞으로 그리므로 뒤집어 +Z에서 읽히게 한다.
        go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        go.transform.localScale = Vector3.one / PixelsPerMeter;
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = Size * PixelsPerMeter;

        var tgo = new GameObject("Text", typeof(RectTransform));
        tgo.transform.SetParent(go.transform, false);
        var trt = (RectTransform)tgo.transform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        label = tgo.AddComponent<Text>();
        label.font = font;
        label.fontSize = FontSize;
        label.color = Color;
        label.alignment = TextAnchor.MiddleCenter;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        label.supportRichText = false;
        label.text = Text;
    }

    public void SetText(string s)
    {
        Text = s ?? "";
        if (label != null) label.text = Text;
    }
}
