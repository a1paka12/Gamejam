using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 같은 오브젝트의 Clickable이 눌리면 잠깐 눌려 들어갔다 나온다(버튼 손맛). 판정에는 관여하지 않는다.
// 들어갈 때는 빠르게 감속, 나올 때는 천천히 감속한다(직선 보간 없음, Time.unscaledDeltaTime 기준).
[RequireComponent(typeof(Clickable))]
public class WorldClickFeedback : MonoBehaviour
{
    // 로컬 기준으로 들어갈 거리.
    public Vector3 Push = new Vector3(0f, -0.02f, 0f);
    public float Seconds = 0.12f;

    Clickable self;
    Vector3 rest;
    Coroutine routine;

    void Awake()
    {
        self = GetComponent<Clickable>();
        rest = transform.localPosition;
    }

    void OnEnable() { Clickable.Clicked += OnClicked; }
    void OnDisable()
    {
        Clickable.Clicked -= OnClicked;
        transform.localPosition = rest;
        routine = null;
    }

    void OnClicked(Clickable c)
    {
        if (c != self) return;
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(Bump());
    }

    IEnumerator Bump()
    {
        float down = Mathf.Max(0.01f, Seconds * 0.35f);
        float up = Mathf.Max(0.01f, Seconds * 1.4f);
        for (float t = 0f; t < down; t += Time.unscaledDeltaTime)
        {
            float u = 1f - t / down;
            transform.localPosition = rest + Push * (1f - u * u * u);
            yield return null;
        }
        for (float t = 0f; t < up; t += Time.unscaledDeltaTime)
        {
            float u = 1f - t / up;
            transform.localPosition = rest + Push * (u * u * u);
            yield return null;
        }
        transform.localPosition = rest;
        routine = null;
    }
}

// 마우스가 올라간 Clickable의 렌더러를 살짝 밝힌다. 재질은 바꾸지 않고 MaterialPropertyBlock의 색만 바꾼다.
// ClickRaycaster가 매 프레임 Tick을 부른다. 밝기는 1 - exp(-k t)로 오르내린다.
public static class ClickHighlight
{
    // 밝힐 때 흰색 쪽으로 섞는 정도.
    public const float Lift = 0.16f;
    const float Rate = 16f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");

    class Entry
    {
        public Renderer[] Renderers;
        public float Amount;
    }

    static readonly Dictionary<Clickable, Entry> entries = new Dictionary<Clickable, Entry>();
    static readonly List<Clickable> done = new List<Clickable>();
    static MaterialPropertyBlock block;

    public static void Tick(Clickable hovered, float dt)
    {
        if (hovered != null && !entries.ContainsKey(hovered))
        {
            var e = Make(hovered);
            if (e != null) entries[hovered] = e;
        }
        if (entries.Count == 0) return;

        float k = 1f - Mathf.Exp(-Rate * Mathf.Max(0f, dt));
        done.Clear();
        foreach (var kv in entries)
        {
            var e = kv.Value;
            float to = kv.Key == hovered && kv.Key != null ? 1f : 0f;
            e.Amount = Mathf.Lerp(e.Amount, to, k);
            if (to == 0f && e.Amount < 0.01f) e.Amount = 0f;
            Paint(e);
            if (to == 0f && e.Amount == 0f) done.Add(kv.Key);
        }
        foreach (var c in done) entries.Remove(c);
    }

    // 물건이 꺼지거나 없어질 때 원래 색으로 돌린다.
    public static void Forget(Clickable c)
    {
        if (c == null || !entries.TryGetValue(c, out var e)) return;
        e.Amount = 0f;
        Paint(e);
        entries.Remove(c);
    }

    static Entry Make(Clickable c)
    {
        Renderer[] rs = c.HighlightRenderers != null && c.HighlightRenderers.Length > 0
            ? c.HighlightRenderers
            : c.GetComponentsInChildren<Renderer>(false);
        var list = new List<Renderer>();
        foreach (var r in rs)
            if (r != null && (r is MeshRenderer || r is SkinnedMeshRenderer) && ColorProp(r.sharedMaterial) != 0) list.Add(r);
        if (list.Count == 0) return null;
        return new Entry { Renderers = list.ToArray() };
    }

    static int ColorProp(Material m)
    {
        if (m == null) return 0;
        return m.HasProperty(BaseColorId) ? BaseColorId : m.HasProperty(ColorId) ? ColorId : 0;
    }

    // 바탕색은 매번 지금 재질에서 읽는다(눌림 표시등처럼 재질이 바뀌는 물건도 있다). 다 꺼지면 블록을 비운다.
    static void Paint(Entry e)
    {
        if (block == null) block = new MaterialPropertyBlock();
        for (int i = 0; i < e.Renderers.Length; i++)
        {
            var r = e.Renderers[i];
            if (r == null) continue;
            if (e.Amount <= 0f)
            {
                r.SetPropertyBlock(null);
                continue;
            }
            var m = r.sharedMaterial;
            int id = ColorProp(m);
            if (id == 0) continue;
            var b = m.GetColor(id);
            var c = Color.Lerp(b, Color.white, Lift * e.Amount);
            c.a = b.a;
            block.Clear();
            block.SetColor(id, c);
            r.SetPropertyBlock(block);
        }
    }
}
