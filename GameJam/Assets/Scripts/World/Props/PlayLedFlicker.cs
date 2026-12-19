using UnityEngine;

// 서버 랙 LED가 제각각 불규칙하게 밝아졌다 어두워진다. 등마다 다음 바뀔 때를 무작위(지수 분포)로 뽑아
// 주기가 드러나지 않게 하고, 밝기는 지수 감속으로 따라간다(Time.unscaledDeltaTime 기준).
public class PlayLedFlicker : MonoBehaviour
{
    public Renderer[] Leds;
    // 바뀌는 평균 간격(초).
    public float MeanInterval = 1.6f;
    // 밝기 범위(재질 발광색에 곱한다).
    public float MinLevel = 0.08f;
    public float MaxLevel = 1.0f;
    // 밝기가 따라가는 빠르기.
    public float Rate = 5f;
    public int Seed = 12;

    Color[] baseColor, emission;
    float[] level, target, next;
    System.Random rnd;

    // 플레이 중 다시 컴파일되면 직렬화되지 않은 배열·난수가 비므로 OnEnable과 Update에서 확인해 다시 만든다.
    void OnEnable() { Init(); }

    void Init()
    {
        int n = Leds != null ? Leds.Length : 0;
        baseColor = new Color[n];
        emission = new Color[n];
        level = new float[n];
        target = new float[n];
        next = new float[n];
        rnd = new System.Random(Seed);
        float now = Time.unscaledTime;
        for (int i = 0; i < n; i++)
        {
            var r = Leds[i];
            PropGlow.Read(r != null ? r.sharedMaterial : null, out baseColor[i], out emission[i]);
            level[i] = target[i] = PickLevel();
            next[i] = now + NextGap();
        }
    }

    float PickLevel()
    {
        // 대부분은 켜져 있고 가끔 어두워진다.
        double u = rnd.NextDouble();
        if (u < 0.22) return MinLevel;
        return Mathf.Lerp(MaxLevel * 0.45f, MaxLevel, (float)rnd.NextDouble());
    }

    float NextGap()
    {
        double u = rnd.NextDouble();
        return Mathf.Clamp(-Mathf.Log((float)(1.0 - u) + 1e-4f) * MeanInterval, 0.08f, MeanInterval * 5f);
    }

    void Update()
    {
        if (Leds == null) return;
        if (rnd == null || level == null || level.Length != Leds.Length) Init();
        float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
        for (int i = 0; i < Leds.Length; i++)
        {
            var r = Leds[i];
            if (r == null || !r.isVisible) { if (now >= next[i]) next[i] = now + NextGap(); continue; }
            if (now >= next[i])
            {
                target[i] = PickLevel();
                next[i] = now + NextGap();
            }
            float before = level[i];
            level[i] = PropGlow.Approach(level[i], target[i], Rate, dt);
            if (Mathf.Abs(level[i] - before) > 0.002f) PropGlow.Set(r, baseColor[i], emission[i] * level[i]);
        }
    }
}
