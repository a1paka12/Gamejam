using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

// 걷는 동안의 화면 표시. WorldBridge가 붙이고 매 프레임 Walking·ViewCamera를 넣어 준다.
//  - 화면 가운데 작은 조준점(지름 5px, 아주 옅게). 걷는 중이고 커서가 잠겨 있을 때만 보인다
//    (Esc나 창 초점을 잃어 커서가 풀리면 숨고, 화면을 눌러 다시 잠기면 돌아온다).
//  - 누를 수 있는 물건(문 등)을 가리키면 점이 작은 고리로 바뀐다.
//  - 처음 걷게 될 때 한 번만 화면 아래에 조작 안내 한 줄을 3초 동안 옅게 띄운다.
// GameFlow의 캔버스(UiGroup)와 따로 자기 캔버스를 쓴다.
public class WorldHud : MonoBehaviour
{
    // 걷는 중인가(WorldBridge가 넣는다).
    public bool Walking;
    // 조준점이 가리키는 곳을 볼 카메라(비우면 Camera.main).
    public Camera ViewCamera;
    // 이 거리 안의 누를 수 있는 물건을 가리키면 고리로 바뀐다. 플레이어에 B4FirstPerson이 있으면 그 interactRange를 쓴다.
    public float InteractRange = 3f;
    // 가리키면 고리로 바뀌는 컴포넌트 이름(팀원 코드는 직접 참조하지 않고 이름으로 본다).
    public string[] PressableTypeNames = { "B4SlidingDoor" };
    // 조작 안내(이 한 줄 말고 다른 안내문은 넣지 않는다).
    public string Hint = "이동 W A S D · 시점 마우스";
    public float HintSeconds = 3f;

    const float DotSize = 5f;
    const float RingSize = 18f;
    const float DotAlpha = 0.38f;
    const float RingAlpha = 0.55f;
    const float HintAlpha = 0.55f;

    Canvas canvas;
    Image dot, ring;
    Text hint;
    float shown;      // 조준점 전체 투명도(0~1)
    float hover;      // 고리 쪽으로 바뀐 정도(0~1)
    bool hintStarted;
    float hintStart;

    static Sprite dotSprite, ringSprite;

    // 플레이어(B4FirstPerson의 interactRange를 읽는다).
    public void UsePlayer(Component player)
    {
        if (player == null) return;
        foreach (var mb in player.GetComponents<MonoBehaviour>())
        {
            if (mb == null || mb.GetType().Name != "B4FirstPerson") continue;
            var f = mb.GetType().GetField("interactRange", BindingFlags.Public | BindingFlags.Instance);
            if (f != null && f.FieldType == typeof(float)) InteractRange = (float)f.GetValue(mb);
        }
    }

    void Awake()
    {
        var go = new GameObject("World HUD", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 8;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f;
        var group = go.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;

        if (dotSprite == null) dotSprite = MakeSprite(64, 0f);
        if (ringSprite == null) ringSprite = MakeSprite(64, 0.78f);

        dot = MakeImage(go.transform, "Dot", dotSprite, DotSize);
        ring = MakeImage(go.transform, "Ring", ringSprite, RingSize);

        var hgo = new GameObject("Hint", typeof(RectTransform));
        hgo.transform.SetParent(go.transform, false);
        var hr = (RectTransform)hgo.transform;
        hr.anchorMin = hr.anchorMax = new Vector2(0.5f, 0f);
        hr.pivot = new Vector2(0.5f, 0f);
        hr.anchoredPosition = new Vector2(0f, 92f);
        hr.sizeDelta = new Vector2(1200f, 40f);
        hint = hgo.AddComponent<Text>();
        hint.font = UiFonts.Body;
        hint.fontSize = 24;
        hint.alignment = TextAnchor.MiddleCenter;
        hint.horizontalOverflow = HorizontalWrapMode.Overflow;
        hint.verticalOverflow = VerticalWrapMode.Overflow;
        hint.raycastTarget = false;
        hint.supportRichText = false;
        hint.text = Hint;
        SetAlpha(hint, FlowTuning.TextColor, 0f);

        Paint();
    }

    void OnDestroy()
    {
        if (canvas != null) Destroy(canvas.gameObject);
    }

    void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        bool locked = Cursor.lockState == CursorLockMode.Locked && Application.isFocused;
        bool visible = Walking && locked;

        // 나타날 때는 조금 천천히, 사라질 때는 빠르게(커서가 풀리면 바로 비켜 준다).
        float rate = visible ? 6f : 18f;
        shown = Approach(shown, visible ? 1f : 0f, rate, dt);

        bool pointing = visible && PointingAtPressable();
        hover = Approach(hover, pointing ? 1f : 0f, 14f, dt);

        // 처음 걷게 될 때 한 번만.
        if (!hintStarted && visible)
        {
            hintStarted = true;
            hintStart = Time.unscaledTime;
        }
        Paint();
    }

    void Paint()
    {
        if (dot == null || ring == null) return;
        float h = hover;
        dot.rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(DotSize, DotSize * 0.6f, h);
        SetAlpha(dot, FlowTuning.TextColor, shown * DotAlpha * (1f - 0.6f * h));
        float rs = Mathf.Lerp(RingSize * 0.6f, RingSize, h);
        ring.rectTransform.sizeDelta = Vector2.one * rs;
        SetAlpha(ring, FlowTuning.TextColor, shown * RingAlpha * h);

        float ha = 0f;
        if (hintStarted)
        {
            float t = Time.unscaledTime - hintStart;
            const float fadeIn = 0.4f, fadeOut = 0.6f;
            if (t < fadeIn) ha = EaseOut(t / fadeIn);
            else if (t < HintSeconds - fadeOut) ha = 1f;
            else if (t < HintSeconds) ha = 1f - EaseIn((t - (HintSeconds - fadeOut)) / fadeOut);
            // 걷기를 멈추면(과제 지점에 닿으면) 같이 물러난다.
            ha *= Mathf.Max(shown, Walking ? 1f : 0f);
        }
        if (hint != null) SetAlpha(hint, FlowTuning.TextColor, ha * HintAlpha);
    }

    bool PointingAtPressable()
    {
        var cam = ViewCamera != null ? ViewCamera : Camera.main;
        if (cam == null || PressableTypeNames == null || PressableTypeNames.Length == 0) return false;
        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (!Physics.Raycast(ray, out RaycastHit hit, InteractRange, ~0, QueryTriggerInteraction.Ignore)) return false;
        for (var t = hit.collider != null ? hit.collider.transform : null; t != null; t = t.parent)
        {
            foreach (var mb in t.GetComponents<MonoBehaviour>())
            {
                if (mb == null || !mb.isActiveAndEnabled) continue;
                string n = mb.GetType().Name;
                foreach (var p in PressableTypeNames) if (n == p) return true;
            }
        }
        return false;
    }

    static float Approach(float a, float b, float rate, float dt)
    {
        float r = Mathf.Lerp(a, b, 1f - Mathf.Exp(-rate * dt));
        return Mathf.Abs(r - b) < 0.003f ? b : r;
    }

    static float EaseOut(float t) { t = Mathf.Clamp01(t); float u = 1f - t; return 1f - u * u * u; }
    static float EaseIn(float t) { t = Mathf.Clamp01(t); return t * t * t; }

    static void SetAlpha(Graphic g, Color c, float a)
    {
        c.a = Mathf.Clamp01(a);
        g.color = c;
        bool on = a > 0.001f;
        if (g.enabled != on) g.enabled = on;
    }

    static Image MakeImage(Transform parent, string name, Sprite sprite, float size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = Vector2.zero;
        r.sizeDelta = Vector2.one * size;
        var img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = false;
        return img;
    }

    // 가장자리를 부드럽게 한 원(inner = 0) 또는 고리(inner = 안쪽 반지름 비율).
    static Sprite MakeSprite(int size, float inner)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        float c = (size - 1) * 0.5f;
        float outerR = size * 0.5f - 1f;
        float innerR = outerR * inner;
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
            float a = Mathf.Clamp01(outerR - d + 0.5f);
            if (inner > 0f) a *= Mathf.Clamp01(d - innerR + 0.5f);
            px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }
}
