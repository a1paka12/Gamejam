using System.Collections;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 벽 아래쪽에 붙이는 환기구 해치. 모델 파일 없이 기본 도형으로 만들어진다.
/// 오브젝트의 앞쪽(+Z)이 벽 바깥을 향하게 놓는다. 덮개는 위쪽 경첩을 축으로 젖혀진다.
/// 과제 8의 "다른 길"로 쓰도록 Clickable(ActionId = hatch)이 함께 붙는다.
/// </summary>
[DisallowMultipleComponent]
public class VentHatch : MonoBehaviour
{
    [Header("크기 (미터)")]
    public float Width = 0.9f;
    public float Height = 0.6f;
    public float Depth = 0.05f;
    public int Slats = 5;

    [Header("색")]
    public Color FrameColor = new Color(0.20f, 0.22f, 0.24f);
    public Color SlatColor = new Color(0.27f, 0.29f, 0.31f);
    public Color GlowColor = new Color(0.55f, 0.75f, 0.70f);

    [Header("움직임")]
    [Tooltip("처음부터 살짝 열려 있는 각도. 틈으로 안쪽 빛이 샌다.")]
    public float AjarAngle = 7f;
    public float OpenAngle = 105f;
    public float OpenSeconds = 0.6f;
    [Tooltip("틈으로 새는 빛의 세기. 0이면 빛을 두지 않는다.")]
    public float GlowIntensity = 0.6f;

    /// <summary>덮개가 다 열렸는가.</summary>
    public bool IsOpen { get; private set; }

    Transform _hinge;
    Coroutine _swing;

    void Awake()
    {
        _hinge = transform.Find("Hinge");
        if (_hinge == null) Build();
    }

    void OnEnable() { Clickable.Clicked += OnClicked; }
    void OnDisable() { Clickable.Clicked -= OnClicked; }

    void OnClicked(Clickable c)
    {
        if (c != null && c.gameObject == gameObject) Open();
    }

    /// <summary>덮개를 젖혀 연다.</summary>
    public void Open()
    {
        if (IsOpen || _hinge == null) return;
        IsOpen = true;
        if (_swing != null) StopCoroutine(_swing);
        _swing = StartCoroutine(Swing(OpenAngle));
    }

    /// <summary>덮개를 처음 상태(살짝 열림)로 되돌린다.</summary>
    public void ResetHatch()
    {
        if (_swing != null) StopCoroutine(_swing);
        IsOpen = false;
        if (_hinge != null) _hinge.localRotation = Quaternion.Euler(-AjarAngle, 0f, 0f);
    }

    IEnumerator Swing(float target)
    {
        float from = AjarAngle;
        float t = 0f;
        float dur = Mathf.Max(0.05f, OpenSeconds);
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            k = 1f - (1f - k) * (1f - k); // 끝에서 느려진다
            _hinge.localRotation = Quaternion.Euler(-Mathf.Lerp(from, target, k), 0f, 0f);
            yield return null;
        }
        _hinge.localRotation = Quaternion.Euler(-target, 0f, 0f);
        _swing = null;
    }

    /// <summary>자식 도형을 지우고 지금 값으로 다시 만든다.</summary>
    [ContextMenu("다시 만들기")]
    public void Build()
    {
        for (int i = transform.childCount - 1; i >= 0; i--) Kill(transform.GetChild(i).gameObject);

        float w = Mathf.Max(0.2f, Width);
        float h = Mathf.Max(0.2f, Height);
        float d = Mathf.Max(0.01f, Depth);
        float rim = 0.05f;   // 벽에 고정된 테두리 굵기
        float bar = 0.03f;   // 덮개 틀 굵기

        Material frameMat = MakeMat(FrameColor, 0.65f, 0.35f, Color.black);
        Material slatMat = MakeMat(SlatColor, 0.7f, 0.4f, Color.black);
        Material holeMat = MakeMat(new Color(0.02f, 0.03f, 0.03f), 0f, 0.1f, GlowColor * 0.15f);

        // 안쪽 어두운 면
        Box("Hole", transform, new Vector3(0f, 0f, -0.004f), new Vector3(w, h, 0.008f), holeMat);

        // 벽에 고정된 테두리
        Transform rimRoot = Empty("Rim", transform, Vector3.zero);
        Box("Top", rimRoot, new Vector3(0f, h / 2f + rim / 2f, d / 2f), new Vector3(w + rim * 2f, rim, d), frameMat);
        Box("Bottom", rimRoot, new Vector3(0f, -h / 2f - rim / 2f, d / 2f), new Vector3(w + rim * 2f, rim, d), frameMat);
        Box("Left", rimRoot, new Vector3(-w / 2f - rim / 2f, 0f, d / 2f), new Vector3(rim, h, d), frameMat);
        Box("Right", rimRoot, new Vector3(w / 2f + rim / 2f, 0f, d / 2f), new Vector3(rim, h, d), frameMat);
        // 모서리 나사 네 개
        float sx = w / 2f + rim / 2f, sy = h / 2f + rim / 2f;
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = new Vector3((i % 2 == 0 ? -sx : sx), (i < 2 ? sy : -sy), d + 0.003f);
            Box("Screw" + i, rimRoot, p, new Vector3(0.018f, 0.018f, 0.006f), slatMat);
        }

        // 덮개: 위쪽 경첩을 축으로 돈다
        _hinge = Empty("Hinge", transform, new Vector3(0f, h / 2f, d + 0.006f));
        Transform lid = Empty("Lid", _hinge, new Vector3(0f, -h / 2f, 0f));
        float lz = 0.012f;
        Box("LidTop", lid, new Vector3(0f, h / 2f - bar / 2f, 0f), new Vector3(w, bar, lz), frameMat);
        Box("LidBottom", lid, new Vector3(0f, -h / 2f + bar / 2f, 0f), new Vector3(w, bar, lz), frameMat);
        Box("LidLeft", lid, new Vector3(-w / 2f + bar / 2f, 0f, 0f), new Vector3(bar, h - bar * 2f, lz), frameMat);
        Box("LidRight", lid, new Vector3(w / 2f - bar / 2f, 0f, 0f), new Vector3(bar, h - bar * 2f, lz), frameMat);

        int n = Mathf.Clamp(Slats, 2, 12);
        float inner = h - bar * 2f;
        float step = inner / n;
        for (int i = 0; i < n; i++)
        {
            float y = -inner / 2f + step * (i + 0.5f);
            GameObject s = Box("Slat" + i, lid, new Vector3(0f, y, 0f), new Vector3(w - bar * 2f, step * 0.62f, 0.008f), slatMat);
            s.transform.localRotation = Quaternion.Euler(38f, 0f, 0f);
        }
        _hinge.localRotation = Quaternion.Euler(-AjarAngle, 0f, 0f);

        // 틈으로 새는 빛
        if (GlowIntensity > 0f)
        {
            Transform g = Empty("Glow", transform, new Vector3(0f, -h * 0.25f, 0.06f));
            Light l = g.gameObject.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = GlowColor;
            l.intensity = GlowIntensity;
            l.range = Mathf.Max(w, h) * 1.6f;
            l.shadows = LightShadows.None;
        }

        // 클릭 영역
        BoxCollider col = GetComponent<BoxCollider>();
        if (col == null) col = gameObject.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0f, d / 2f);
        col.size = new Vector3(w + rim * 2f, h + rim * 2f, d + 0.06f);

        Clickable click = GetComponent<Clickable>();
        if (click == null)
        {
            click = gameObject.AddComponent<Clickable>();
            click.ActionId = "hatch";
            click.TaskNumber = 8;
        }
        IsOpen = false;
    }

    static Transform Empty(string name, Transform parent, Vector3 localPos)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        return go.transform;
    }

    static GameObject Box(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Kill(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        MeshRenderer r = go.GetComponent<MeshRenderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
        return go;
    }

    static Material MakeMat(Color color, float metallic, float smoothness, Color emission)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        if (sh == null) return null;
        Material m = new Material(sh);
        m.color = color;
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (emission.maxColorComponent > 0f && m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
        }
        return m;
    }

    static void Kill(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

#if UNITY_EDITOR
    [MenuItem("GameObject/심사/환기구 해치", false, 10)]
    static void CreateFromMenu(MenuCommand cmd)
    {
        GameObject go = new GameObject("VentHatch");
        GameObjectUtility.SetParentAndAlign(go, cmd.context as GameObject);
        SceneView sv = SceneView.lastActiveSceneView;
        if (sv != null && cmd.context == null) go.transform.position = sv.pivot;
        go.AddComponent<VentHatch>().Build();
        Undo.RegisterCreatedObjectUndo(go, "환기구 해치 만들기");
        Selection.activeGameObject = go;
    }
#endif
}
