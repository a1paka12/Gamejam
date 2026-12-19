using UnityEngine;

// 세트 안 감시 카메라. 같은 오브젝트의 Camera를 화면이 아니라 RenderTexture(640×360)에만 그리고,
// 그 영상을 Screen.SetIdleFeed(rt, Label)로 모니터의 평소 화면에 넘긴다. Screen이 비면 그리지 않는다.
// 성능: 그림자·후처리·HDR·MSAA를 끄고, 초당 FramesPerSecond번만 카메라를 켜서 그린다(0이면 매 프레임).
// 켜 둔 프레임에만 URP가 그리므로 Camera.Render를 부르지 않는다. 실행이 끝나면 RenderTexture를 지운다.
[RequireComponent(typeof(Camera))]
public class PlayCctv : MonoBehaviour
{
    public MonitorScreen Screen;
    public string Label;

    public int Width = 640;
    public int Height = 360;
    public float FramesPerSecond = 12f;

    Camera cam;
    RenderTexture rt;
    MonitorScreen fedTo;
    float next;

    void Awake() { Init(); }

    // 플레이 중 다시 컴파일되면 cam이 비므로 OnEnable·Update에서도 확인한다.
    void OnEnable() { Init(); }

    void Init()
    {
        if (cam != null) return;
        cam = GetComponent<Camera>();
        if (cam == null) return;
        cam.enabled = false;
        cam.allowHDR = false;
        cam.allowMSAA = false;
        cam.useOcclusionCulling = false;
        cam.depth = -50f;
        TurnOffUrpExtras(cam);
    }

    // URP 카메라 추가 데이터가 있으면 그림자·후처리를 끈다(URP 어셈블리를 직접 참조하지 않으려고 이름으로 찾는다).
    static void TurnOffUrpExtras(Camera c)
    {
        var data = c.GetComponent("UniversalAdditionalCameraData");
        if (data == null) return;
        var t = data.GetType();
        foreach (var name in new[] { "renderShadows", "renderPostProcessing", "requiresDepthTexture", "requiresColorTexture" })
        {
            var p = t.GetProperty(name);
            if (p == null || !p.CanWrite || p.PropertyType != typeof(bool)) continue;
            try { p.SetValue(data, false); } catch { }
        }
    }

    void Feed()
    {
        if (Screen == fedTo) return;
        if (fedTo != null) fedTo.SetIdleFeed(null, null);
        fedTo = Screen;
        if (Screen == null) return;
        if (rt == null)
        {
            rt = new RenderTexture(Mathf.Max(16, Width), Mathf.Max(16, Height), 16, RenderTextureFormat.ARGB32)
            {
                name = "CCTV " + Label,
                antiAliasing = 1,
                useMipMap = false
            };
            rt.Create();
            cam.targetTexture = rt;
        }
        Screen.SetIdleFeed(rt, Label);
    }

    void Update()
    {
        if (cam == null) { Init(); if (cam == null) return; }
        Feed();
        if (rt == null || fedTo == null) { cam.enabled = false; return; }
        if (FramesPerSecond <= 0f) { cam.enabled = true; return; }
        float now = Time.unscaledTime;
        if (now >= next)
        {
            cam.enabled = true; // 이 프레임에 한 번 그린다
            next = now + 1f / FramesPerSecond;
        }
        else cam.enabled = false;
    }

    void OnDestroy()
    {
        if (fedTo != null) fedTo.SetIdleFeed(null, null);
        if (cam != null) cam.targetTexture = null;
        if (rt != null)
        {
            rt.Release();
            Destroy(rt);
            rt = null;
        }
    }
}
