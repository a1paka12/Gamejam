using UnityEngine;

// 로르샤흐 풍 좌우 대칭 잉크 반점을 절차적으로 만든다.
// 왼쪽 절반에서 랜덤 워커가 잉크 방울을 찍고, 필드를 좌우로 합친 뒤 노이즈를 섞어 임계값으로 자른다.
public static class InkblotGenerator
{
    static readonly Color32 Paper = new Color32(222, 218, 208, 255);
    static readonly Color32 Ink = new Color32(18, 18, 22, 255);

    public static Texture2D Generate(int seed, int size = 256)
    {
        size = Mathf.Max(32, size);
        var rng = new System.Random(seed);
        var field = new float[size * size];
        int half = size / 2;
        float s = size / 256f; // 크기 비율. 256 기준으로 짠 값을 늘이고 줄인다.

        // 큰 덩어리: 가운데 선 근처에서 출발해 바깥쪽으로 퍼지는 워커
        int walkers = 5 + rng.Next(4);
        for (int w = 0; w < walkers; w++)
        {
            float x = half - (float)rng.NextDouble() * size * 0.12f;
            float y = size * (0.18f + 0.64f * (float)rng.NextDouble());
            float angle = Mathf.PI + ((float)rng.NextDouble() - 0.5f) * 2.4f; // 대체로 왼쪽으로
            float radius = (10f + (float)rng.NextDouble() * 12f) * s;
            int steps = 25 + rng.Next(40);

            for (int k = 0; k < steps; k++)
            {
                Splat(field, size, x, y, radius, 1f);

                angle += ((float)rng.NextDouble() - 0.5f) * 1.1f;
                float step = (2f + (float)rng.NextDouble() * 4f) * s;
                x += Mathf.Cos(angle) * step;
                y += Mathf.Sin(angle) * step;
                radius *= 0.96f + (float)rng.NextDouble() * 0.05f;
                radius = Mathf.Max(radius, 3f * s);

                float margin = radius + 6f * s;
                x = Mathf.Clamp(x, margin, half + 4f * s);
                y = Mathf.Clamp(y, margin, size - margin);

                // 가끔 옆으로 가는 가지를 친다
                if (rng.NextDouble() < 0.08)
                {
                    float bx = x, by = y, ba = angle + ((float)rng.NextDouble() - 0.5f) * 2.5f;
                    float br = radius * 0.6f;
                    int bsteps = 6 + rng.Next(10);
                    for (int b = 0; b < bsteps; b++)
                    {
                        Splat(field, size, bx, by, br, 0.9f);
                        bx += Mathf.Cos(ba) * 3f * s;
                        by += Mathf.Sin(ba) * 3f * s;
                        br *= 0.9f;
                        if (br < 1.5f * s) break;
                        bx = Mathf.Clamp(bx, br + 2f, half);
                        by = Mathf.Clamp(by, br + 2f, size - br - 2f);
                    }
                }
            }
        }

        // 가운데 척추: 두 반쪽이 이어지게
        int spine = 6 + rng.Next(6);
        for (int k = 0; k < spine; k++)
        {
            if (rng.NextDouble() < 0.35) continue; // 구슬 꿰듯 똑같이 늘어서지 않게 몇 개는 건너뛴다
            float y = size * (0.2f + 0.6f * k / Mathf.Max(1, spine - 1));
            Splat(field, size, half, y, (6f + (float)rng.NextDouble() * 10f) * s, 1f);
        }

        // 튄 방울
        int drops = 10 + rng.Next(14);
        for (int k = 0; k < drops; k++)
        {
            float x = size * (0.06f + 0.42f * (float)rng.NextDouble());
            float y = size * (0.08f + 0.84f * (float)rng.NextDouble());
            Splat(field, size, x, y, (2.5f + (float)rng.NextDouble() * 5f) * s, 1.3f);
        }

        // 노이즈 오프셋. 시드마다 다르게.
        float ox = (float)rng.NextDouble() * 1000f;
        float oy = (float)rng.NextDouble() * 1000f;
        float f1 = 0.035f / s, f2 = 0.12f / s;

        const float threshold = 0.55f;
        const float soft = 0.06f;

        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < half + (size & 1); x++)
            {
                int mx = size - 1 - x;
                // 좌우를 합쳐서 대칭으로 만든다
                float v = field[y * size + x] + field[y * size + mx];
                float n = (Mathf.PerlinNoise(ox + x * f1, oy + y * f1) - 0.5f) * 0.5f
                        + (Mathf.PerlinNoise(ox + 300f + x * f2, oy + 300f + y * f2) - 0.5f) * 0.25f;
                v += n * Mathf.Clamp01(v * 2f); // 잉크 근처만 가장자리를 흔든다

                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(threshold - soft, threshold + soft, v));
                Color32 col = Color32.Lerp(Paper, Ink, a);
                pixels[y * size + x] = col;
                pixels[y * size + mx] = col;
            }
        }

        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Inkblot_" + seed,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };
        tex.SetPixels32(pixels);
        tex.Apply(false);
        return tex;
    }

    // 둥근 방울 하나를 필드에 더한다. 가운데가 가장 진하다.
    static void Splat(float[] field, int size, float cx, float cy, float r, float strength)
    {
        if (r <= 0.5f) return;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r));
        int x1 = Mathf.Min(size - 1, Mathf.CeilToInt(cx + r));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - r));
        int y1 = Mathf.Min(size - 1, Mathf.CeilToInt(cy + r));
        float r2 = r * r;
        for (int y = y0; y <= y1; y++)
        {
            float dy = y - cy;
            for (int x = x0; x <= x1; x++)
            {
                float dx = x - cx;
                float d2 = dx * dx + dy * dy;
                if (d2 >= r2) continue;
                float k = 1f - d2 / r2;
                field[y * size + x] += k * k * strength;
            }
        }
    }
}
