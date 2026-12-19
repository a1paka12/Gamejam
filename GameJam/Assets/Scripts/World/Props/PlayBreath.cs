using UnityEngine;

// 누를 수 있는 물건의 발광을 느리게 숨 쉬듯 밝혔다 줄인다(코사인 곡선, 기본 2.5초 한 번). 판정에는 관여하지 않는다.
// 렌더러마다 MaterialPropertyBlock으로 바꿔 재질 에셋을 공유하는 다른 물건은 그대로 둔다. Time.unscaledTime 기준.
public class PlayBreath : MonoBehaviour
{
    public Renderer[] Targets;
    // Targets[i]에서 바꿀 재질 번호(-1이면 렌더러 전체).
    public int[] Slots;
    public float Period = 2.5f;
    // 재질 발광색에 곱하는 밝기 범위.
    public float Min = 0.35f;
    public float Max = 1.0f;
    // 여러 개가 같이 숨 쉬지 않게 어긋나게 하는 값(초).
    public float Offset;

    Color[] baseColor, emission;

    void OnEnable() { Init(); }

    void Init()
    {
        int n = Targets != null ? Targets.Length : 0;
        baseColor = new Color[n];
        emission = new Color[n];
        for (int i = 0; i < n; i++)
        {
            Material m = null;
            var r = Targets[i];
            if (r != null)
            {
                int slot = Slot(i);
                var ms = r.sharedMaterials;
                m = slot >= 0 && slot < ms.Length ? ms[slot] : r.sharedMaterial;
            }
            PropGlow.Read(m, out baseColor[i], out emission[i]);
        }
    }

    void Update()
    {
        if (Targets == null) return;
        if (emission == null || emission.Length != Targets.Length) Init();
        float x = (Time.unscaledTime + Offset) / Mathf.Max(0.2f, Period);
        float k = Mathf.Lerp(Min, Max, 0.5f - 0.5f * Mathf.Cos(x * Mathf.PI * 2f));
        for (int i = 0; i < Targets.Length; i++)
            if (Targets[i] != null) PropGlow.Set(Targets[i], Slot(i), baseColor[i], emission[i] * k);
    }

    int Slot(int i) { return Slots != null && i < Slots.Length ? Slots[i] : -1; }
}
