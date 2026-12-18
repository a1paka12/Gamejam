using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// RectTransform 위에 마우스로 서명을 그리는 패드. 같은 오브젝트나 자식의 SignatureGraphic에 바로 그린다.
// 포인터 이벤트를 받으려면 캔버스에 GraphicRaycaster, 씬에 EventSystem이 있어야 한다.
[RequireComponent(typeof(RectTransform))]
public class SignaturePad : MonoBehaviour,
    IPointerDownHandler, IDragHandler, IPointerUpHandler, IInitializePotentialDragHandler
{
    // 기본 잉크 색.
    public static readonly Color InkColor = new Color(0.08f, 0.08f, 0.10f, 1f);

    // 이 거리(캔버스 단위)보다 덜 움직이면 점을 더하지 않는다.
    public float MinStep = 2f;
    // 전체 점 수 상한. 넘으면 더 그려지지 않는다.
    public int MaxPoints = 4000;

    readonly List<List<Vector2>> strokes = new List<List<Vector2>>();
    List<Vector2> current;
    Vector2 lastLocal;
    int totalPoints;
    int clearCount;
    SignatureGraphic display;

    // 그린 획들. 좌표는 0~1 정규화 값. 패드가 갖고 있는 목록 그대로다.
    public List<List<Vector2>> Strokes => strokes;

    // Clear()를 부른 횟수.
    public int ClearCount => clearCount;

    // 한 획이라도 그렸는가.
    public bool HasInk => strokes.Count > 0;

    // 획을 다 그었거나 지웠을 때 알린다.
    public event System.Action Changed;

    // 실시간으로 그리는 그래픽(같은 오브젝트나 자식). 없으면 null.
    public SignatureGraphic Display
    {
        get
        {
            if (display == null) display = GetComponentInChildren<SignatureGraphic>(true);
            return display;
        }
    }

    RectTransform Rect => (RectTransform)transform;

    // 획 목록을 깊은 복사해 돌려준다(저장·판정 화면용).
    public List<List<Vector2>> CopyStrokes()
    {
        var copy = new List<List<Vector2>>(strokes.Count);
        foreach (var s in strokes) copy.Add(new List<Vector2>(s));
        return copy;
    }

    // 그린 것을 모두 지운다. ClearCount가 1 오른다.
    public void Clear()
    {
        strokes.Clear();
        current = null;
        totalPoints = 0;
        clearCount++;
        Redraw();
        Changed?.Invoke();
    }

    // 드래그 문턱을 없애 누른 직후의 움직임도 획에 들어가게 한다.
    public void OnInitializePotentialDrag(PointerEventData eventData)
    {
        if (eventData != null) eventData.useDragThreshold = false;
    }

    // 왼쪽 버튼을 누르면 새 획을 시작한다.
    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData == null || eventData.button != PointerEventData.InputButton.Left) return;
        if (totalPoints >= MaxPoints) return;
        if (!ToLocal(eventData, out Vector2 local)) return;

        current = new List<Vector2> { Normalize(local) };
        strokes.Add(current);
        totalPoints++;
        lastLocal = local;
        Redraw();
    }

    // 끌면 지금 획에 점을 더한다.
    public void OnDrag(PointerEventData eventData)
    {
        if (current == null || eventData == null || eventData.button != PointerEventData.InputButton.Left) return;
        if (totalPoints >= MaxPoints) return;
        if (!ToLocal(eventData, out Vector2 local)) return;
        if ((local - lastLocal).sqrMagnitude < MinStep * MinStep) return;

        current.Add(Normalize(local));
        totalPoints++;
        lastLocal = local;
        Redraw();
    }

    // 버튼을 떼면 획을 마친다.
    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
        EndStroke();
    }

    void OnDisable()
    {
        EndStroke();
    }

    void EndStroke()
    {
        if (current == null) return;
        if (current.Count == 0) strokes.Remove(current);
        current = null;
        Redraw();
        Changed?.Invoke();
    }

    bool ToLocal(PointerEventData e, out Vector2 local)
    {
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(Rect, e.position, e.pressEventCamera, out local);
    }

    Vector2 Normalize(Vector2 local)
    {
        Rect r = Rect.rect;
        float x = r.width > 0f ? (local.x - r.xMin) / r.width : 0f;
        float y = r.height > 0f ? (local.y - r.yMin) / r.height : 0f;
        return new Vector2(Mathf.Clamp01(x), Mathf.Clamp01(y));
    }

    void Redraw()
    {
        var g = Display;
        if (g != null) g.SetStrokes(strokes);
    }

    // parent를 꽉 채우는 패드(투명 배경으로 클릭을 받음)와 자식 그래픽을 만들어 돌려준다.
    public static SignaturePad Create(RectTransform parent)
    {
        if (parent == null) return null;

        var go = new GameObject("SignaturePad", typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Stretch(rt);

        var bg = go.AddComponent<Image>();
        bg.color = new Color(1f, 1f, 1f, 0f);
        bg.raycastTarget = true;

        var pad = go.AddComponent<SignaturePad>();
        var g = MakeGraphic(rt, "Ink");
        pad.display = g;
        return pad;
    }

    // 보기 전용 서명을 parent에 만든다(문 옆 패널·판정 화면용). 클릭을 받지 않는다.
    public static SignatureGraphic CreateDisplay(RectTransform parent, IList<List<Vector2>> strokes, int smoothLevel)
    {
        if (parent == null) return null;
        var g = MakeGraphic(parent, "Signature");
        g.SetSmoothLevel(smoothLevel);
        g.SetStrokes(strokes);
        return g;
    }

    static SignatureGraphic MakeGraphic(RectTransform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Stretch(rt);
        var g = go.AddComponent<SignatureGraphic>();
        g.raycastTarget = false;
        g.color = InkColor;
        g.Thickness = 3f;
        return g;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
    }
}
