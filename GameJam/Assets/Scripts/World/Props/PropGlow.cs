using UnityEngine;

// 소품 런타임 컴포넌트가 같이 쓰는 도우미: 표시등 밝기(MaterialPropertyBlock)와 감속 곡선.
// 재질 에셋은 건드리지 않고 렌더러마다 색만 덮어쓴다.
public static class PropGlow
{
    static MaterialPropertyBlock block;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    // 재질에 적힌 바탕색과 발광색을 읽는다(없으면 검정).
    public static void Read(Material m, out Color baseColor, out Color emission)
    {
        baseColor = Color.black;
        emission = Color.black;
        if (m == null) return;
        if (m.HasProperty(BaseColorId)) baseColor = m.GetColor(BaseColorId);
        else if (m.HasProperty(ColorId)) baseColor = m.GetColor(ColorId);
        if (m.HasProperty(EmissionId)) emission = m.GetColor(EmissionId);
    }

    // 렌더러 하나의 바탕색과 발광색을 바꾼다. 재질에 _EMISSION이 켜져 있어야 발광이 보인다.
    public static void Set(Renderer r, Color baseColor, Color emission)
    {
        if (r == null) return;
        if (block == null) block = new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        block.SetColor(BaseColorId, baseColor);
        block.SetColor(ColorId, baseColor);
        block.SetColor(EmissionId, emission);
        r.SetPropertyBlock(block);
    }

    // 여러 재질이 달린 렌더러에서 index번째 재질만 바꾼다.
    public static void Set(Renderer r, int index, Color baseColor, Color emission)
    {
        if (r == null) return;
        if (index < 0) { Set(r, baseColor, emission); return; }
        if (block == null) block = new MaterialPropertyBlock();
        r.GetPropertyBlock(block, index);
        block.SetColor(BaseColorId, baseColor);
        block.SetColor(ColorId, baseColor);
        block.SetColor(EmissionId, emission);
        r.SetPropertyBlock(block, index);
    }

    // 지수 감속: 매 프레임 목표 쪽으로 남은 거리의 일정 비율만큼 다가간다(프레임률과 무관).
    public static float Approach(float current, float target, float rate, float dt)
    {
        return Mathf.Lerp(current, target, 1f - Mathf.Exp(-rate * Mathf.Max(0f, dt)));
    }

    public static float EaseOutCubic(float x)
    {
        x = Mathf.Clamp01(x);
        float a = 1f - x;
        return 1f - a * a * a;
    }

    public static float EaseInOutCubic(float x)
    {
        x = Mathf.Clamp01(x);
        return x < 0.5f ? 4f * x * x * x : 1f - Mathf.Pow(-2f * x + 2f, 3f) / 2f;
    }
}
