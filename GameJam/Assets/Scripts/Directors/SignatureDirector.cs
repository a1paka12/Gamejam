using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 과제 1 서명란에 직접 그리는 패드를 넣고, 그린 서명을 구획 문 옆 패널과 판정 화면에 다시 보여 준다.
// 대본 과제 1 "매끄러워지는 서명", 세계 문서 2절 문 옆 패널, 8절 장치.
// GameFlow 오브젝트에 AddComponent<SignatureDirector>() 한 줄이면 붙는다. GameFlow의 공개 이벤트와 슬롯만 쓴다.
//
// 문 옆 패널 자리(세계 문서 2절 동선 표)
//  과제 3 뒤  로비 → 구획 A   상한 0
//  과제 5 뒤  A → B          상한 1
//  과제 7 뒤  B → C          상한 2
//  과제 11 뒤 C → 서버실      상한 3
//  판정 화면                 상한 4
// 지금은 3D 맵이 없어서, 해당 과제가 끝날 때 화면 오른쪽 위에 작은 패널을 잠깐 띄운다.
// 흐름(GameFlow.Run)은 서명이 있는 판(HasSignature)에서 FlowTuning.DoorPauseSec만큼 기다려 패널이 다음 화면과 겹치지 않게 한다.
// 잉크가 없을 때의 [서명]은 GameFlow가 SignAllowed 고리로 물어 거부한다(이 컴포넌트가 고리를 채운다).
public class SignatureDirector : MonoBehaviour
{
    // 패널이 떠 있는 시간(페이드 포함).
    public float PanelSeconds = 1.8f;
    const float FadeSeconds = 0.25f;

    // 문 옆 패널을 띄우는 과제 번호와 그 자리 상한.
    static readonly int[] DoorAfterTask = { 3, 5, 7, 11 };
    static readonly int[] DoorCap = { 0, 1, 2, 3 };
    const int VerdictCap = 4;

    // 서류 바탕(PaperColor)이 어두워서 잉크는 밝게 칠한다.
    static readonly Color Ink = FlowTuning.TextColor;
    static readonly Color PanelFrame = FlowTuning.MaskColor;
    static readonly Color PanelScreen = FlowTuning.BgColor;
    static readonly Color PanelBolt = FlowTuning.FaintColor;
    static readonly Color Divider = FlowTuning.MaskColor;

    GameFlow flow;
    bool hooked;

    // 과제 1 화면에 있는 것들. 화면이 바뀌면 GameFlow가 통째로 지우므로 Unity null이 된다.
    SignaturePad pad;
    readonly List<Text> padHints = new List<Text>();

    // 한 판의 상태.
    List<List<Vector2>> strokes;     // 서명을 마친 시점의 획(0~1 좌표). 없으면 null
    float aspect = 3.6f;             // 그린 패드의 가로/세로
    int level;                        // 지금까지 오른 매끄럽게 하기 단계(0~4)
    int lastStartedTask;

    // 문 옆 패널.
    Canvas overlay;
    RectTransform overlayStage;
    GameObject panel;
    Coroutine panelRoutine;

    // ---------- 붙이기 ----------
    void OnEnable()
    {
        TryHook();
    }

    void Update()
    {
        if (!hooked) TryHook();
    }

    void OnDisable()
    {
        Unhook();
        HidePanel();
    }

    void TryHook()
    {
        if (hooked) return;
        if (flow == null) flow = GetComponent<GameFlow>();
        if (flow == null) flow = GameFlow.Instance;
        if (flow == null) return;
        flow.TaskStarted += OnTaskStarted;
        flow.TaskEnded += OnTaskEnded;
        flow.ScreenReady += OnScreenReady;
        flow.ActionReceived += OnActionReceived;
        flow.SignAllowed = SignAllowed;
        hooked = true;
    }

    void Unhook()
    {
        if (!hooked) return;
        if (flow != null)
        {
            flow.TaskStarted -= OnTaskStarted;
            flow.TaskEnded -= OnTaskEnded;
            flow.ScreenReady -= OnScreenReady;
            flow.ActionReceived -= OnActionReceived;
            if (flow.SignAllowed == (System.Func<bool>)SignAllowed) flow.SignAllowed = null;
        }
        hooked = false;
    }

    // ---------- 이벤트 ----------
    void OnTaskStarted(int task)
    {
        // 과제 번호가 되돌아가면 새 판이다(다시 시작, DebugStartTask 포함).
        if (task <= lastStartedTask) ResetRun();
        lastStartedTask = task;
    }

    void OnTaskEnded(int task)
    {
        if (task == 1)
        {
            // "sign"을 못 받고 끝난 경우(다른 경로로 넘어감)에도 패드에 남은 획을 챙긴다.
            if (strokes == null) SaveStrokes();
            pad = null;
            padHints.Clear();
            return;
        }

        int door = System.Array.IndexOf(DoorAfterTask, task);
        if (door < 0) return;
        Advance(DoorCap[door]);
        if (HasStrokes) ShowPanel();
    }

    void OnScreenReady(int id)
    {
        if (id == 1) SetUpPad();
        else if (id == GameFlow.VerdictScreenId) ShowVerdict();
    }

    void OnActionReceived(int task, string actionId)
    {
        if (task != 1) return;
        if (actionId == "clear")
        {
            if (pad != null) pad.Clear();
        }
        else if (actionId == "sign")
        {
            // 잉크가 없으면 GameFlow가 "sign_empty"로 바꿔 보낸다. 여기 오는 "sign"은 잉크가 있을 때뿐이지만 한 번 더 본다.
            if (pad != null && !pad.HasInk) return;
            SaveStrokes();
            if (pad != null)
            {
                pad.enabled = false; // 서명을 마친 뒤로는 더 그려지지 않는다
                var img = pad.GetComponent<Image>();
                if (img != null) img.raycastTarget = false;
            }
        }
    }

    void LateUpdate()
    {
        if (pad == null) return;
        bool ink = pad.HasInk;
        foreach (var h in padHints) if (h != null) h.enabled = !ink;
    }

    // GameFlow.SignAllowed 고리. 과제 1 패드가 있으면 잉크가 있을 때만 [서명]을 받는다. 패드가 없으면(만들기 실패 등) 늘 받는다.
    bool SignAllowed() => pad == null || pad.HasInk;

    // 이 판에 서명이 남았는가(문 옆 패널을 띄우는 판). GameFlow가 패널 대기 여부를 정할 때 본다.
    public bool HasSignature => HasStrokes;

    // ---------- 과제 1 ----------
    void SetUpPad()
    {
        var slot = flow != null ? flow.SignatureSlot : null;
        if (slot == null) return;

        padHints.Clear();
        foreach (var t in slot.GetComponentsInChildren<Text>(true)) padHints.Add(t);

        pad = SignaturePad.Create(slot);
        if (pad == null) return;
        var g = pad.Display;
        if (g != null)
        {
            g.color = Ink;
            g.Thickness = 4f;
        }

        Rect r = slot.rect;
        if (r.width > 0f && r.height > 0f) aspect = r.width / r.height;
        // [서명] 버튼은 GameFlow.SignButton으로 공개된다. 잉크 없을 때의 거부는 흐름 쪽(SignAllowed)이 하므로 덮개를 쓰지 않는다.
    }

    void SaveStrokes()
    {
        if (pad == null) return;
        var copy = pad.CopyStrokes();
        copy.RemoveAll(s => s == null || s.Count == 0);
        strokes = copy;
    }

    bool HasStrokes => strokes != null && strokes.Count > 0;

    // ---------- 단계 ----------
    // 새 단계 = max(앞 단계, min(구간 단계, 그 자리 상한)). 고른 정도를 낼 수 없으면 앞 단계 그대로.
    void Advance(int cap)
    {
        if (flow == null || !flow.TryCurrentUniformity(out float u)) return;
        level = NextLevel(level, u, cap);
    }

    public static int NextLevel(int previous, float uniformity, int cap)
    {
        return Mathf.Clamp(Mathf.Max(previous, Mathf.Min(BandOf(uniformity), cap)), 0, 4);
    }

    // 40 미만 0, 40 이상 1, 50 이상 2, 60 이상 3, 70 이상 4.
    public static int BandOf(float uniformity)
    {
        if (uniformity >= 70f) return 4;
        if (uniformity >= 60f) return 3;
        if (uniformity >= 50f) return 2;
        if (uniformity >= 40f) return 1;
        return 0;
    }

    void ResetRun()
    {
        strokes = null;
        level = 0;
        pad = null;
        padHints.Clear();
        HidePanel();
    }

    // ---------- 판정 화면 ----------
    // 서명란 왼쪽에 처음 서명(0단계), 오른쪽에 마지막 서명을 나란히 둔다. 설명 글은 넣지 않는다.
    void ShowVerdict()
    {
        HidePanel();
        Advance(VerdictCap);
        var slot = flow != null ? flow.VerdictSignatureSlot : null;
        if (slot == null || !HasStrokes) return;

        var left = Half(slot, 0f, 0.5f, "FirstSignature");
        var right = Half(slot, 0.5f, 1f, "LastSignature");
        MakeSignature(left, 0, 3f, 14f);
        MakeSignature(right, level, 3f, 14f);

        var line = NewRect("Divider", slot);
        line.anchorMin = new Vector2(0.5f, 0.12f);
        line.anchorMax = new Vector2(0.5f, 0.88f);
        line.sizeDelta = new Vector2(2f, 0f);
        line.anchoredPosition = Vector2.zero;
        var img = line.gameObject.AddComponent<Image>();
        img.color = Divider;
        img.raycastTarget = false;
    }

    static RectTransform Half(RectTransform parent, float x0, float x1, string name)
    {
        var rt = NewRect(name, parent);
        rt.anchorMin = new Vector2(x0, 0f);
        rt.anchorMax = new Vector2(x1, 1f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return rt;
    }

    // parent 안에 그린 패드와 같은 가로세로 비로 서명을 그린다(찌그러지지 않게).
    SignatureGraphic MakeSignature(RectTransform parent, int smooth, float thickness, float inset)
    {
        var box = NewRect("SignatureBox", parent);
        box.anchorMin = Vector2.zero;
        box.anchorMax = Vector2.one;
        box.offsetMin = new Vector2(inset, inset);
        box.offsetMax = new Vector2(-inset, -inset);

        var fit = NewRect("Fit", box);
        var fitter = fit.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fitter.aspectRatio = Mathf.Max(0.1f, aspect);

        var g = SignaturePad.CreateDisplay(fit, strokes, smooth);
        if (g != null)
        {
            g.color = Ink;
            g.Thickness = thickness;
        }
        return g;
    }

    // ---------- 문 옆 패널 ----------
    void ShowPanel()
    {
        HidePanel();
        EnsureOverlay();

        panel = new GameObject("DoorPanel", typeof(RectTransform));
        var rt = (RectTransform)panel.transform;
        rt.SetParent(overlayStage, false);
        // 1920x1080 왼쪽 위 기준 (1380, 632)에 420x150. 보조 칼럼의 기록 칸(y 228~620) 아래, 자막(y 808) 위,
        // 오른쪽 끝은 여백 안(1800).
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(1380f, -632f);
        rt.sizeDelta = new Vector2(420f, 150f);
        var group = panel.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;

        var frame = panel.AddComponent<Image>();
        frame.color = PanelFrame;
        frame.raycastTarget = false;

        // 모서리 나사 넷.
        Bolt(rt, new Vector2(0f, 1f), new Vector2(7f, -7f));
        Bolt(rt, new Vector2(1f, 1f), new Vector2(-7f, -7f));
        Bolt(rt, new Vector2(0f, 0f), new Vector2(7f, 7f));
        Bolt(rt, new Vector2(1f, 0f), new Vector2(-7f, 7f));

        var screen = NewRect("Screen", rt);
        screen.anchorMin = Vector2.zero;
        screen.anchorMax = Vector2.one;
        screen.offsetMin = new Vector2(16f, 16f);
        screen.offsetMax = new Vector2(-16f, -16f);
        var screenImg = screen.gameObject.AddComponent<Image>();
        screenImg.color = PanelScreen;
        screenImg.raycastTarget = false;

        MakeSignature(screen, level, 2.5f, 8f);

        panelRoutine = StartCoroutine(PlayPanel(group));
    }

    IEnumerator PlayPanel(CanvasGroup group)
    {
        float total = Mathf.Max(PanelSeconds, FadeSeconds * 2f + 0.1f);
        float t = 0f;
        while (t < total && group != null)
        {
            t += Time.unscaledDeltaTime;
            // 켜질 때도 꺼질 때도 감속(1-(1-x)^3)해서 끝에서 툭 멈추지 않게 한다.
            float a = 1f;
            if (t < FadeSeconds) a = EaseOut(t / FadeSeconds);
            else if (t > total - FadeSeconds) a = 1f - EaseOut(1f - Mathf.Max(0f, (total - t) / FadeSeconds));
            group.alpha = a;
            yield return null;
        }
        panelRoutine = null;
        HidePanel();
    }

    void HidePanel()
    {
        if (panelRoutine != null)
        {
            StopCoroutine(panelRoutine);
            panelRoutine = null;
        }
        if (panel != null) Destroy(panel);
        panel = null;
    }

    static float EaseOut(float x)
    {
        x = Mathf.Clamp01(x);
        float u = 1f - x;
        return 1f - u * u * u;
    }

    static void Bolt(RectTransform parent, Vector2 corner, Vector2 offset)
    {
        var b = NewRect("Bolt", parent);
        b.anchorMin = b.anchorMax = corner;
        b.pivot = new Vector2(0.5f, 0.5f);
        b.anchoredPosition = offset;
        b.sizeDelta = new Vector2(5f, 5f);
        var img = b.gameObject.AddComponent<Image>();
        img.color = PanelBolt;
        img.raycastTarget = false;
    }

    // 심사 화면(정렬 10)보다 위에 뜨는 캔버스. 입력은 받지 않는다(GraphicRaycaster 없음).
    void EnsureOverlay()
    {
        if (overlay != null) return;
        var go = new GameObject("SignatureOverlay", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        overlay = go.AddComponent<Canvas>();
        overlay.renderMode = RenderMode.ScreenSpaceOverlay;
        overlay.sortingOrder = 20;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        overlayStage = NewRect("Stage", go.transform);
        overlayStage.anchorMin = overlayStage.anchorMax = new Vector2(0.5f, 0.5f);
        overlayStage.pivot = new Vector2(0.5f, 0.5f);
        overlayStage.anchoredPosition = Vector2.zero;
        overlayStage.sizeDelta = new Vector2(1920f, 1080f);
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }
}
