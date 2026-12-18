using System.Collections;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 벽 아래쪽에 붙이는 환기구 해치. ModelPrefab(Assets/Models/VentHatch.fbx)이 있으면 그 모델을 쓰고,
/// 없으면 기본 도형으로 만들어진다.
/// 오브젝트의 앞쪽(+Z)이 벽 바깥을 향하게 놓는다. 덮개는 위쪽 경첩을 축으로 젖혀진다.
/// 과제 8의 "다른 길"로 쓰도록 Clickable(ActionId = hatch)이 함께 붙는다.
/// </summary>
[DisallowMultipleComponent]
public class VentHatch : MonoBehaviour
{
    [Header("모델 (비우면 상자 도형으로 만든다)")]
    [Tooltip("Assets/Models/VentHatch.fbx. 안에 이름이 Lid 인 오브젝트(원점 = 위쪽 경첩 축)가 있어야 한다.")]
    public GameObject ModelPrefab;

    [Header("재질 (비우면 아래 색으로 만든다)")]
    [Tooltip("모델의 Hatch_Frame 슬롯과 상자 도형의 테두리·덮개 틀")]
    public Material FrameMaterial;
    [Tooltip("모델의 Hatch_Slat 슬롯과 상자 도형의 살·나사")]
    public Material SlatMaterial;
    [Tooltip("모델의 Hatch_Inside 슬롯과 상자 도형의 안쪽 면")]
    public Material InsideMaterial;

    [Header("크기 (미터) - 상자 도형과 클릭 영역에 쓴다")]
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

    const string ModelChildName = "Model";

    Transform _hinge;
    Quaternion _rest = Quaternion.identity; // 덮개가 완전히 닫혔을 때의 회전
    Coroutine _swing;

    void Awake()
    {
        _hinge = transform.Find("Hinge"); // 상자 도형
        if (_hinge != null)
        {
            _rest = Quaternion.identity;
            return;
        }
        Transform model = transform.Find(ModelChildName);
        if (model != null) _hinge = FindDeep(model, "Lid");
        if (_hinge != null) _rest = ModelLidRest();
        else Build();
    }

    Quaternion LidRotation(float angle)
    {
        return _rest * Quaternion.Euler(-angle, 0f, 0f);
    }

    Quaternion ModelLidRest()
    {
        Transform src = ModelPrefab != null ? FindDeep(ModelPrefab.transform, "Lid") : null;
        return src != null ? src.localRotation : Quaternion.identity;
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
        if (_hinge != null) _hinge.localRotation = LidRotation(AjarAngle);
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
            _hinge.localRotation = LidRotation(Mathf.Lerp(from, target, k));
            yield return null;
        }
        _hinge.localRotation = LidRotation(target);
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

        Material frameMat = FrameMaterial != null ? FrameMaterial : MakeMat(FrameColor, 0.65f, 0.35f, Color.black);
        Material slatMat = SlatMaterial != null ? SlatMaterial : MakeMat(SlatColor, 0.7f, 0.4f, Color.black);
        Material holeMat = InsideMaterial != null ? InsideMaterial : MakeMat(new Color(0.02f, 0.03f, 0.03f), 0f, 0.1f, GlowColor * 0.15f);

        if (!BuildFromModel(frameMat, slatMat, holeMat))
            BuildBoxes(w, h, d, rim, bar, frameMat, slatMat, holeMat);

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

    /// <summary>
    /// ModelPrefab 을 자식으로 놓고 Lid 를 경첩으로 쓴다. 모델이 없거나 Lid 가 없으면 false.
    /// 모델 축: 원점 = 구멍 중심의 벽면, 앞 = +Z, Lid 원점 = 위쪽 경첩 축(0, 0.316, 0.042).
    /// </summary>
    bool BuildFromModel(Material frameMat, Material slatMat, Material holeMat)
    {
        if (ModelPrefab == null) return false;
        GameObject model = Instantiate(ModelPrefab, transform, false);
        model.name = ModelChildName;
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one;

        Transform lid = FindDeep(model.transform, "Lid");
        if (lid == null)
        {
            Kill(model);
            return false;
        }

        // 재질 슬롯 이름으로 갈라 입힌다
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                string n = mats[i] != null ? mats[i].name : "";
                if (n.Contains("Hatch_Inside")) mats[i] = holeMat;
                else if (n.Contains("Hatch_Slat")) mats[i] = slatMat;
                else mats[i] = frameMat;
            }
            r.sharedMaterials = mats;
        }

        _hinge = lid;
        _rest = ModelLidRest();
        _hinge.localRotation = LidRotation(AjarAngle);
        return true;
    }

    void BuildBoxes(float w, float h, float d, float rim, float bar, Material frameMat, Material slatMat, Material holeMat)
    {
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
        _rest = Quaternion.identity;
        _hinge.localRotation = LidRotation(AjarAngle);
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        if (root.name == name) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform t = FindDeep(root.GetChild(i), name);
            if (t != null) return t;
        }
        return null;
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
        VentHatch hatch = go.AddComponent<VentHatch>();
        hatch.ModelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/VentHatch.fbx");
        hatch.Build();
        Undo.RegisterCreatedObjectUndo(go, "환기구 해치 만들기");
        Selection.activeGameObject = go;
    }
#endif
}
