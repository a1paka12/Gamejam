using UnityEngine;
using UnityEngine.UI;

// 맵 안의 모니터 화면. 글 과제에서 카메라가 ViewPoint로 다가가면 화면이 뷰를 채우고, 그 위에 과제 화면(UI)이 뜬다.
// 평소에는 꺼진 화면이 아니라 과제 화면(HUD)의 바탕 틀이 떠 있다: 네 모서리 꺾쇠, 왼쪽 위 제목과 밑줄, 바닥글.
// ViewPoint에 서면 화면이 뷰를 꼭 채워(FillRatio 1) 캔버스 1단위가 HUD 1단위와 같은 자리에 온다. 그래서 HUD가 뜰 때
// 제목·밑줄·꺾쇠는 그 자리에 그대로 있고 내용만 새로 나타난다.
// [약속] 아래 공개 항목의 이름과 모양은 다른 코드가 쓰고 있으니 바꾸지 않는다. 속은 자유롭게 채운다.
//
// 만드는 것(이 오브젝트의 +Z가 화면 안쪽, 보는 사람은 -Z 쪽에 선다)
//   <name>               MonitorScreen
//     ViewPoint          로컬 (0, 0, -d), 화면을 정면으로 본다
//     Canvas             월드 공간 캔버스(UI 기본 재질, 빛을 받지 않으니 화면처럼 스스로 빛나 보인다)
//       Panel            화면 판(순검정)
//       Idle             평소 내용: HUD 바탕 틀(꺾쇠, 제목, 밑줄, 바닥글). 옛 양식 조각(번호·안내·빈 칸 줄)은 꺼 둔다
//       Beat             11번 입력 상태: 상태 글자, 가는 가로선(Flat), 잡음 선(Noise, 조각 여러 개)
//       Off              꺼짐 덮개
// 편집 중에 만든 내용은 씬에 그대로 저장된다. 글꼴(운영체제 글꼴이면 저장되지 않는다)과 빠진 조각은 실행 시작 때 다시 채운다.
public class MonitorScreen : MonoBehaviour
{
    // 카메라가 여기 서면(위치·방향) 화면이 뷰를 채운다.
    public Transform ViewPoint;
    // 화면 크기(미터).
    public float Width = 0.5f;
    public float Height = 0.28f;

    // ViewPoint에서 이 세로 시야각, 16:9 뷰일 때 화면이 가로를 FillRatio만큼 채운다. 리그가 다가갈 때 이 값(FitFov)을 쓴다.
    // 1이면 화면(16:9)이 뷰를 꼭 채워 HUD와 1:1로 겹친다. ViewPoint 거리는 씬에 구워져 있어도 시야각은 실행 중에 이 값으로 맞춘다.
    public const float ViewFov = 44f;
    public const float FillRatio = 1f;
    // 세로로는 이만큼 안쪽까지만 채운다(화면 비율이 16:9보다 높아도 위아래가 잘리지 않게).
    const float HeightFillMax = 1f;

    // 뉴스 전용 모니터(개발자 방)는 HUD 바탕 틀을 띄우지 않고(영상이 없으면 검은 판), 다가갈 때도 옛 비율로 테두리가 조금 보이게 선다.
    const float NewsFillRatio = 0.88f;
    const float NewsHeightFillMax = 0.96f;
    bool newsOnly;

    public bool NewsOnly
    {
        get => newsOnly;
        set
        {
            newsOnly = value;
            var hud = transform.Find("Canvas/Idle/Hud");
            if (hud != null && hud.gameObject.activeSelf == value) hud.gameObject.SetActive(!value);
        }
    }

    // 캔버스 가로를 1920 단위로 둔다(과제 화면 UI와 같은 자리에 글자가 오게).
    const float CanvasWidth = 1920f;
    const int NoiseSegments = 72;

    [SerializeField] Canvas canvas;
    [SerializeField] Image panel;
    [SerializeField] CanvasGroup idleGroup;
    [SerializeField] CanvasGroup beatGroup;
    [SerializeField] CanvasGroup offGroup;
    [SerializeField] Text beatText;
    [SerializeField] RectTransform flatLine;
    [SerializeField] RectTransform noiseRoot;
    [SerializeField] string mode = "idle";
    [SerializeField] int beatState;

    // 평소 화면에 띄울 감시 카메라 영상(실행 중에만, SetIdleFeed로 넣는다).
    Texture feedTex;
    string feedLabel = "";
    CanvasGroup feedGroup;
    RawImage feedImage;
    RawImage feedScan;
    Text feedText;
    RawImage feedRec;
    bool feedFull;  // true면 테두리·글자·점 없이 판 전체를 영상으로 채운다(개발자 방 뉴스)
    static Texture2D scanTex, dotTex;
    // 녹화 중 표시 점(공통 기준의 붉은 기 #C8543F).
    static readonly Color RecColor = new Color32(0xC8, 0x54, 0x3F, 0xFF);

    RectTransform[] noise;
    float noiseSeed;
    float noiseClock;
    float noiseVisible;

    // ---------- 만들기 ----------
    // 화면 판과 평소 내용, ViewPoint를 만들어 돌려준다. center는 화면 가운데(월드), forward는 화면이 바라보는 쪽(보는 사람 쪽).
    // 편집 중(에디터 메뉴)에도 불린다.
    public static MonitorScreen Create(Transform parent, string name, Vector3 center, Vector3 forward, float width, float height)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
        go.transform.SetPositionAndRotation(center, Quaternion.LookRotation(-forward.normalized, Vector3.up));
        // 크기가 바뀐 부모(모니터 모델 등) 아래에 붙여도 화면 크기는 미터 그대로가 되게 한다.
        if (parent != null)
        {
            var ls = parent.lossyScale;
            go.transform.localScale = new Vector3(Inv(ls.x), Inv(ls.y), Inv(ls.z));
        }
        var m = go.AddComponent<MonitorScreen>();
        m.Width = Mathf.Max(0.05f, width);
        m.Height = Mathf.Max(0.03f, height);
        var vp = new GameObject("ViewPoint").transform;
        vp.SetParent(go.transform, false);
        vp.localPosition = new Vector3(0f, 0f, -m.ViewDistance());
        vp.localRotation = Quaternion.identity;
        m.ViewPoint = vp;
        m.Build();
        m.Apply(true);
        return m;
    }

    static float Inv(float v) => Mathf.Abs(v) < 1e-4f ? 1f : 1f / v;

    // ViewFov·16:9에서 가로 FillRatio를 채우는 거리. 세로가 넘치면 세로에 맞춰 물러선다.
    //   d = max( W / (FillRatio · 2·tan(ViewFov/2) · 16/9),  H / (HeightFillMax · 2·tan(ViewFov/2)) )
    public float ViewDistance()
    {
        float tanHalf = Mathf.Tan(ViewFov * 0.5f * Mathf.Deg2Rad);
        float byWidth = Width / (FillRatio * 2f * tanHalf * (16f / 9f));
        float byHeight = Height / (HeightFillMax * 2f * tanHalf);
        return Mathf.Max(byWidth, byHeight);
    }

    // ViewPoint에 선 카메라(화면비 aspect)가 쓸 세로 시야각. 16:9이면 ViewFov, 화면비가 좁으면 넓혀서 화면 전체가 들어오게 한다.
    public float FitFov(float aspect)
    {
        if (aspect < 0.1f) aspect = 16f / 9f;
        float d = ViewPoint != null ? Vector3.Distance(ViewPoint.position, transform.position) : ViewDistance();
        d = Mathf.Max(0.02f, d);
        float fill = newsOnly ? NewsFillRatio : FillRatio;
        float fillH = newsOnly ? NewsHeightFillMax : HeightFillMax;
        float tanByWidth = Width / (fill * 2f * d) / aspect;
        float tanByHeight = Height / (fillH * 2f * d);
        float fov = 2f * Mathf.Atan(Mathf.Max(tanByWidth, tanByHeight)) * Mathf.Rad2Deg;
        return Mathf.Clamp(fov, 10f, 100f);
    }

    // ---------- 바꾸기 ----------
    // 화면에 띄울 내용을 바꾼다. "idle"(평소: 양식 머리), "live"(과제 중: UI가 덮으므로 비운다), "beat"(11번: 입력 상태), "off".
    // SetMode와 같되 서서히 바뀌지 않고 바로 바꾼다(과제 화면이 사라지기 전에 평소 화면을 미리 깔아 둘 때).
    public void SetModeNow(string mode)
    {
        SetMode(mode);
        Apply(true);
    }

    public void SetMode(string mode)
    {
        string m = string.IsNullOrEmpty(mode) ? "idle" : mode.Trim().ToLowerInvariant();
        if (m != "idle" && m != "live" && m != "beat" && m != "off") m = "idle";
        if (m == "beat" && this.mode != "beat") beatState = 0;
        this.mode = m;
        if (!Application.isPlaying) Apply(true);
        else ApplyBeatText();
    }

    // 평소("idle") 화면에 양식 머리 대신 띄울 영상. 화면 가득 채우되 비율을 지키고 넘치는 쪽은 잘라 낸다.
    // label은 왼쪽 위 작은 고정폭 글자(예: "CAM 02"). feed가 null이면 원래 양식 머리로 돌아간다.
    // "live"·"beat"·"off"에서는 감추고 "idle"로 돌아오면 다시 보인다.
    public void SetIdleFeed(Texture feed, string label)
    {
        feedFull = false;
        PutFeed(feed, label);
    }

    // SetIdleFeed와 같되 테두리 안쪽 여백·라벨·녹화 점·주사선 없이 판 전체를 영상으로 채운다(개발자 방 뉴스).
    // null이면 원래 양식 머리로 돌아간다.
    public void SetFullFeed(Texture feed)
    {
        feedFull = true;
        PutFeed(feed, "");
    }

    void PutFeed(Texture feed, string label)
    {
        feedTex = feed;
        feedLabel = label ?? "";
        if (feed != null) EnsureFeed();
        if (feedImage != null) feedImage.texture = feed;
        if (feedText != null) feedText.text = feedLabel;
        LayoutFeed();
        FitFeed();
        if (!Application.isPlaying) Apply(true);
    }

    // 감시 카메라 모드와 가득 채움 모드의 차이(여백, 라벨, 점, 주사선).
    void LayoutFeed()
    {
        if (feedImage == null) return;
        float inset = feedFull ? 0f : 18f;
        foreach (var r in new[] { feedImage.rectTransform, feedScan != null ? feedScan.rectTransform : null })
        {
            if (r == null) continue;
            r.offsetMin = new Vector2(inset, inset);
            r.offsetMax = new Vector2(-inset, -inset);
        }
        if (feedScan != null) feedScan.gameObject.SetActive(!feedFull);
        if (feedText != null) feedText.gameObject.SetActive(!feedFull);
        if (feedRec != null) feedRec.gameObject.SetActive(!feedFull);
    }

    // "beat" 때 쓰는 입력 상태. 0 = 대기, 1 = 첫 입력 받음(측정 중), 2 = 둘째 입력 받음(기록).
    public void SetBeatState(int state)
    {
        beatState = Mathf.Clamp(state, 0, 2);
        ApplyBeatText();
        if (!Application.isPlaying) Apply(true);
    }

    // ---------- 실행 ----------
    void Awake()
    {
        if (!Application.isPlaying) return;
        Build();
        noiseSeed = Random.Range(0f, 200f);
        Apply(true);
    }

    void Update()
    {
        Apply(false);
        if (mode == "beat" && beatState == 1 || noiseVisible > 0.001f) UpdateNoise();
    }

    // 글자·판의 목표 투명도로 다가간다. instant면 바로 놓는다. 1 - exp(-k t) 감속.
    void Apply(bool instant)
    {
        if (idleGroup == null || beatGroup == null || offGroup == null) return;
        float idleTo = mode == "idle" && feedTex == null ? 1f : 0f;
        float feedTo = mode == "idle" && feedTex != null ? 1f : 0f;
        float beatTo = mode == "beat" ? 1f : 0f;
        float offTo = mode == "off" ? 1f : 0f;
        float flatTo = mode == "beat" && beatState == 0 ? 1f : 0f;
        float noiseTo = mode == "beat" && beatState == 1 ? 1f : 0f;

        // "live"에서는 UI가 0.25초에 걸쳐 뜨므로 평소 글자도 그만큼에 사라진다.
        float k = instant ? 1f : 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
        idleGroup.alpha = Step(idleGroup.alpha, idleTo, k);
        if (feedGroup != null)
        {
            feedGroup.alpha = Step(feedGroup.alpha, feedTo, k);
            bool on = feedGroup.alpha > 0.001f || feedTo > 0f;
            if (feedGroup.gameObject.activeSelf != on) feedGroup.gameObject.SetActive(on);
            if (on) FitFeed();
        }
        beatGroup.alpha = Step(beatGroup.alpha, beatTo, k);
        offGroup.alpha = Step(offGroup.alpha, offTo, k);
        if (flatLine != null)
        {
            var g = flatLine.GetComponent<Image>();
            if (g != null) { var c = g.color; c.a = Step(c.a, flatTo * 0.6f, k); g.color = c; }
        }
        noiseVisible = Step(noiseVisible, noiseTo, instant ? 1f : 1f - Mathf.Exp(-5f * Time.unscaledDeltaTime));
        if (noiseRoot != null)
        {
            bool on = noiseVisible > 0.001f;
            if (noiseRoot.gameObject.activeSelf != on) noiseRoot.gameObject.SetActive(on);
        }
    }

    static float Step(float a, float b, float k)
    {
        float r = Mathf.Lerp(a, b, k);
        return Mathf.Abs(r - b) < 0.002f ? b : r;
    }

    void ApplyBeatText()
    {
        if (beatText == null) return;
        beatText.text = beatState == 0 ? "입력 대기" : beatState == 1 ? "측정 중" : "기록";
        beatText.color = FlowTuning.TextColor;
    }

    // 잡음 선: 2차원 펄린 잡음을 x와 시간으로 읽고, 시간이 흐르는 속도도 잡음으로 흔들어 일정한 주기가 보이지 않게 한다.
    void UpdateNoise()
    {
        if (noiseRoot == null) return;
        if (noise == null || noise.Length != NoiseSegments) CollectNoise();
        if (noise == null) return;

        float dt = Time.unscaledDeltaTime;
        float rate = 0.18f + 0.22f * Mathf.PerlinNoise(noiseSeed + 13.7f, Time.unscaledTime * 0.071f);
        noiseClock += dt * rate;

        float w = noiseRoot.rect.width;
        float h = noiseRoot.rect.height;
        if (w < 1f) return;
        float step = w / NoiseSegments;
        Vector2 prev = Vector2.zero;
        for (int i = 0; i <= NoiseSegments; i++)
        {
            float x = i * step;
            float n = Mathf.PerlinNoise(noiseSeed + i * 0.093f, noiseClock) - 0.5f;
            n += 0.45f * (Mathf.PerlinNoise(noiseSeed + 71.3f + i * 0.31f, noiseClock * 1.7f + 5.1f) - 0.5f);
            // 양 끝은 가는 가로선으로 모인다.
            float edge = Mathf.SmoothStep(0f, 1f, Mathf.Min(i, NoiseSegments - i) / 8f);
            var p = new Vector2(x, n * h * 0.9f * edge);
            if (i > 0)
            {
                var seg = noise[i - 1];
                Vector2 d = p - prev;
                seg.anchoredPosition = (prev + p) * 0.5f;
                seg.sizeDelta = new Vector2(d.magnitude + 1.5f, 3f);
                seg.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            }
            prev = p;
        }
        var cg = noiseRoot.GetComponent<CanvasGroup>();
        if (cg != null) cg.alpha = noiseVisible;
    }

    void CollectNoise()
    {
        if (noiseRoot == null) { noise = null; return; }
        noise = new RectTransform[NoiseSegments];
        for (int i = 0; i < NoiseSegments; i++)
        {
            var t = noiseRoot.Find("S" + i) as RectTransform;
            if (t == null)
            {
                var img = NewImage(noiseRoot, "S" + i, FlowTuning.TextColor);
                t = img.rectTransform;
                t.anchorMin = t.anchorMax = new Vector2(0f, 0.5f);
                t.pivot = new Vector2(0.5f, 0.5f);
            }
            noise[i] = t;
        }
    }

    // 영상의 보이는 부분(uvRect)을 화면 비율에 맞춰 가운데에서 잘라 낸다.
    void FitFeed()
    {
        if (feedImage == null) return;
        var r = feedImage.rectTransform.rect;
        if (feedTex == null || feedTex.width <= 0 || feedTex.height <= 0 || r.width < 1f || r.height < 1f)
        {
            feedImage.uvRect = new Rect(0f, 0f, 1f, 1f);
            return;
        }
        float ta = (float)feedTex.width / feedTex.height;
        float pa = r.width / r.height;
        if (ta > pa)
        {
            float w = pa / ta;
            feedImage.uvRect = new Rect((1f - w) * 0.5f, 0f, w, 1f);
        }
        else
        {
            float h = ta / pa;
            feedImage.uvRect = new Rect(0f, (1f - h) * 0.5f, 1f, h);
        }
        if (feedScan != null) feedScan.uvRect = new Rect(0f, 0f, 1f, r.height / 4f);
    }

    // 영상 층: 판 바로 위, 양식 글자 아래. 실행 중에 처음 쓸 때 만든다.
    //   Feed(CanvasGroup) / Video(RawImage, 화면 가득) / Scan(4단위마다 아주 옅은 가로줄) / Label / Rec(붉은 점)
    void EnsureFeed()
    {
        if (feedGroup != null) return;
        if (canvas == null) Build();
        var canvasT = (RectTransform)canvas.transform;
        var root = Child(canvasT, "Feed");
        Stretch(root);
        if (panel != null) root.SetSiblingIndex(panel.transform.GetSiblingIndex() + 1);
        feedGroup = Group(root);
        feedGroup.alpha = 0f;

        float inset = 18f; // 판 테두리 안쪽
        feedImage = Raw(root, "Video", null, Color.white);
        Stretch(feedImage.rectTransform);
        feedImage.rectTransform.offsetMin = new Vector2(inset, inset);
        feedImage.rectTransform.offsetMax = new Vector2(-inset, -inset);

        if (scanTex == null)
        {
            scanTex = new Texture2D(1, 4, TextureFormat.RGBA32, false);
            scanTex.wrapMode = TextureWrapMode.Repeat;
            scanTex.filterMode = FilterMode.Point;
            scanTex.SetPixels32(new[] { new Color32(0, 0, 0, 255), new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0) });
            scanTex.Apply(false, true);
        }
        feedScan = Raw(root, "Scan", scanTex, new Color(1f, 1f, 1f, 0.07f));
        Stretch(feedScan.rectTransform);
        feedScan.rectTransform.offsetMin = new Vector2(inset, inset);
        feedScan.rectTransform.offsetMax = new Vector2(-inset, -inset);

        feedText = Label(root, "Label", feedLabel, UiFonts.Mono, 34, FlowTuning.DimColor, 64f, 52f, 900f, 46f, TextAnchor.UpperLeft);

        if (dotTex == null)
        {
            const int n = 32;
            dotTex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            dotTex.wrapMode = TextureWrapMode.Clamp;
            float c = (n - 1) * 0.5f, rr = n * 0.5f - 1f;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(rr - d + 0.5f) * 255f));
            }
            dotTex.SetPixels32(px);
            dotTex.Apply(false, true);
        }
        var rec = Raw(root, "Rec", dotTex, RecColor);
        feedRec = rec;
        var rt = rec.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-64f, -58f);
        rt.sizeDelta = new Vector2(26f, 26f);
    }

    static RawImage Raw(Transform parent, string name, Texture tex, Color color)
    {
        var r = Child(parent, name);
        var img = r.GetComponent<RawImage>();
        if (img == null) img = r.gameObject.AddComponent<RawImage>();
        img.texture = tex;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    // ---------- 조립(편집 중에도 실행 중에도 같은 결과, 이미 있는 조각은 다시 쓴다) ----------
    void Build()
    {
        float ch = CanvasWidth * Height / Mathf.Max(0.01f, Width);

        var canvasT = Child(transform, "Canvas");
        canvasT.localPosition = new Vector3(0f, 0f, -0.002f); // 모니터 모델 면 바로 앞
        canvasT.localRotation = Quaternion.identity;
        canvasT.localScale = Vector3.one * (Width / CanvasWidth);
        canvasT.sizeDelta = new Vector2(CanvasWidth, ch);
        canvas = canvasT.GetComponent<Canvas>();
        if (canvas == null) canvas = canvasT.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        // 판
        panel = Img(canvasT, "Panel", FlowTuning.BgColor);
        Stretch(panel.rectTransform);
        // 옛 테두리 4줄은 HUD에 없으므로 끈다(씬에 구워진 것이 있으면).
        foreach (var n in new[] { "Edge T", "Edge B", "Edge L", "Edge R" }) Hide(panel.transform, n);

        // 평소: HUD 바탕 틀. 좌표는 GameFlow.UI의 1920x1080 stage와 같고, 캔버스 높이가 1080과 다르면 세로 가운데에 맞춘다.
        var idleT = Child(canvasT, "Idle");
        Stretch(idleT);
        idleGroup = Group(idleT);
        foreach (var n in new[] { "Number", "Title", "Note", "Rule" }) Hide(idleT, n);
        for (int i = 0; i < 5; i++) { Hide(idleT, "Field " + i + " Label"); Hide(idleT, "Field " + i); }
        BuildHudIdle(idleT, (ch - 1080f) * 0.5f);
        idleT.Find("Hud").gameObject.SetActive(!newsOnly);

        // 11번 입력 상태
        var beatT = Child(canvasT, "Beat");
        Stretch(beatT);
        beatGroup = Group(beatT);
        beatText = Label(beatT, "State", "입력 대기", UiFonts.Body, 84, FlowTuning.TextColor, 0f, ch * 0.30f, CanvasWidth, 110f, TextAnchor.MiddleCenter);
        var flatImg = Line(beatT, "Flat", FlowTuning.DimColor, 240f, ch * 0.62f, CanvasWidth - 480f, 3f);
        flatLine = flatImg.rectTransform;
        noiseRoot = Child(beatT, "Noise");
        noiseRoot.anchorMin = noiseRoot.anchorMax = new Vector2(0f, 1f);
        noiseRoot.pivot = new Vector2(0f, 0.5f);
        noiseRoot.anchoredPosition = new Vector2(240f, -ch * 0.62f);
        noiseRoot.sizeDelta = new Vector2(CanvasWidth - 480f, ch * 0.22f);
        Group(noiseRoot);
        // 잡음 선 조각은 실행 중 처음 쓸 때 만든다(11번 모니터만 쓴다).

        // 꺼짐
        var offT = Child(canvasT, "Off");
        Stretch(offT);
        offGroup = Group(offT);
        var offImg = Img(offT, "Dark", Color.black);
        Stretch(offImg.rectTransform);

        ApplyBeatText();
    }

    // HUD 바탕 틀(GameFlow.UI의 BuildBrackets·BuildTitle 오른쪽 밑줄·BuildFoot2와 같은 좌표·색·글꼴).
    // 진행 눈금·"특이점"·단말 번호처럼 과제마다 바뀌는 것은 넣지 않는다(HUD가 뜰 때 그것만 새로 나타난다).
    void BuildHudIdle(RectTransform idleT, float oy)
    {
        var hud = Child(idleT, "Hud");
        Stretch(hud);
        Font f = GameFlow.HudFont != null ? GameFlow.HudFont : UiFonts.Mono;
        const float L = 48f, R = 1872f, T = 176f, B = 904f, ah = 80f, av = 40f;
        var bc = FlowTuning.BracketColor;
        HudLineAt(hud, "Bracket TL", bc, 1f, oy, new Vector2(L, T + av), new Vector2(L, T), new Vector2(L + ah, T));
        HudLineAt(hud, "Bracket TR", bc, 1f, oy, new Vector2(R - ah, T), new Vector2(R, T), new Vector2(R, T + av));
        HudLineAt(hud, "Bracket BL", bc, 1f, oy, new Vector2(L, B - av), new Vector2(L, B), new Vector2(L + ah, B));
        HudLineAt(hud, "Bracket BR", bc, 1f, oy, new Vector2(R - ah, B), new Vector2(R, B), new Vector2(R, B - av));
        HudLineAt(hud, "Rule Bright", FlowTuning.TextColor, 2f, oy, new Vector2(80f, 119f), new Vector2(160f, 119f));
        HudLineAt(hud, "Rule", FlowTuning.RuleColor, 1f, oy, new Vector2(160f, 120f), new Vector2(520f, 120f),
            new Vector2(532f, 132f), new Vector2(672f, 132f));
        HudLineAt(hud, "Rule Sub", FlowTuning.MaskColor, 1f, oy, new Vector2(532f, 140f), new Vector2(600f, 140f));
        HudLineAt(hud, "Rule Right", FlowTuning.RuleColor, 1f, oy, new Vector2(1600f, 120f), new Vector2(1792f, 120f));
        HudLineAt(hud, "Rule Right Bright", FlowTuning.TextColor, 2f, oy, new Vector2(1792f, 119f), new Vector2(1872f, 119f));
        // 줄 간격은 HUD 글(MakeText)과 같은 1.25(한 줄 글의 세로 자리도 같아지게).
        Label(hud, "Title", Script.FormTitle, f, 32, FlowTuning.TextColor, 80f, 56f + oy, 800f, 48f, TextAnchor.MiddleLeft).lineSpacing = 1.25f;
        Label(hud, "Foot L", "B4 · 출입 심사 구역", f, 20, FlowTuning.FaintColor, 80f, 1032f + oy, 900f, 20f, TextAnchor.MiddleLeft).lineSpacing = 1.25f;
        Label(hud, "Foot R", "개체 미분류", f, 20, FlowTuning.FaintColor, 972f, 1032f + oy, 900f, 20f, TextAnchor.MiddleRight).lineSpacing = 1.25f;
    }

    static void HudLineAt(RectTransform parent, string name, Color color, float width, float oy, params Vector2[] pts)
    {
        var r = Child(parent, name);
        Stretch(r);
        var l = r.GetComponent<HudLine>();
        if (l == null) l = r.gameObject.AddComponent<HudLine>();
        l.raycastTarget = false;
        l.color = color;
        l.Width = width;
        for (int i = 0; i < pts.Length; i++) pts[i].y += oy;
        l.SetPoints(pts);
    }

    // 옛 조각이 있으면 끈다(씬에 구워진 것을 지우지 않고 감춘다).
    static void Hide(Transform parent, string name)
    {
        var t = parent.Find(name);
        if (t != null && t.gameObject.activeSelf) t.gameObject.SetActive(false);
    }

    // ---------- 도우미 ----------
    static RectTransform Child(Transform parent, string name)
    {
        var t = parent.Find(name) as RectTransform;
        if (t != null) return t;
        var old = parent.Find(name);
        if (old != null) return old.gameObject.AddComponent<RectTransform>();
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.pivot = new Vector2(0.5f, 0.5f);
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
        r.localRotation = Quaternion.identity;
        r.localScale = Vector3.one;
    }

    static CanvasGroup Group(RectTransform r)
    {
        var g = r.GetComponent<CanvasGroup>();
        if (g == null) g = r.gameObject.AddComponent<CanvasGroup>();
        g.interactable = false;
        g.blocksRaycasts = false;
        return g;
    }

    static Image NewImage(Transform parent, string name, Color color)
    {
        var r = Child(parent, name);
        var img = r.GetComponent<Image>();
        if (img == null) img = r.gameObject.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static Image Img(Transform parent, string name, Color color) => NewImage(parent, name, color);

    // 왼쪽 위 기준 (x, y)에 가로 w, 두께 h인 선.
    static Image Line(Transform parent, string name, Color color, float x, float y, float w, float h)
    {
        var img = NewImage(parent, name, color);
        var r = img.rectTransform;
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
        r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y);
        r.sizeDelta = new Vector2(w, h);
        return img;
    }

    static void Edge(RectTransform parent, string name, Color color, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 thick, float inset)
    {
        var img = NewImage(parent, name, color);
        var r = img.rectTransform;
        r.anchorMin = aMin;
        r.anchorMax = aMax;
        r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = pos;
        // 가로선은 양 끝을 inset만큼 줄이고, 세로선은 위아래를 줄인다.
        r.sizeDelta = thick.y > 0f ? new Vector2(-inset * 2f, thick.y) : new Vector2(thick.x, -inset * 2f);
    }

    static Text Label(Transform parent, string name, string text, Font font, int size, Color color,
                      float x, float y, float w, float h, TextAnchor align)
    {
        var r = Child(parent, name);
        var t = r.GetComponent<Text>();
        if (t == null) t = r.gameObject.AddComponent<Text>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.supportRichText = false;
        t.raycastTarget = false;
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
        r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y);
        r.sizeDelta = new Vector2(w, h);
        return t;
    }
}
