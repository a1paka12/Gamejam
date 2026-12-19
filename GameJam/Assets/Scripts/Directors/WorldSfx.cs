using System;
using UnityEngine;

// 걸어 다니는 맵의 효과음. 음원 파일 없이 코드로 파형을 만든다.
// GameFlow의 TaskStarted / TaskEnded / ScreenReady / ActionReceived만 들으므로 맵 연결 코드를 고치지 않아도 된다.
//  4 "left"/"right", 8 "a"/"b"  미닫이문(공기 빠지는 소리 + 낮은 모터 + 멈출 때 툭)
//  6 시작                        트램이 다가오는 낮은 진동(점점 커진다)
//  6 "pull"                      레버 철컥, 트램은 옆 선로로 빠지며 멀어진다
//  8 "hatch"                     얇은 철판 삐걱 + 가벼운 쇳소리
// 11 "press"                     묵직한 버튼 딸깍(누름·되돌아옴)
// 14 "open1~3" / "file1~3"       단말 켜지는 짧은 음(열기 B5, 삭제 A5)
// AudioDirector가 모든 행동에 딸깍을 내므로 여기 음량은 낮게 잡는다.
public class WorldSfx : MonoBehaviour
{
    [Header("전체")]
    public bool sfxOn = true;
    [Range(0f, 1f)] public float sfxVolume = 0.5f;

    [Header("소리별")]
    public bool doorOn = true;
    [Range(0f, 1f)] public float doorVolume = 0.35f;
    public bool leverOn = true;
    [Range(0f, 1f)] public float leverVolume = 0.40f;
    public bool tramOn = true;
    [Range(0f, 1f)] public float tramVolume = 0.30f;
    [Tooltip("6번이 시작된 뒤 트램 진동이 가장 커질 때까지의 초")]
    public float tramApproachSec = 22f;
    public bool hatchOn = true;
    [Range(0f, 1f)] public float hatchVolume = 0.30f;
    public bool buttonOn = true;
    [Range(0f, 1f)] public float buttonVolume = 0.35f;
    public bool terminalOn = true;
    [Range(0f, 1f)] public float terminalVolume = 0.22f;

    const int Rate = 44100;
    const double TwoPi = Math.PI * 2.0;

    static AudioClip doorClip, leverClip, hatchClip, buttonClip, termOpenClip, termFileClip, tramClip;

    AudioSource sfx, tram;
    GameFlow flow;
    AudioDirector audioDirector;

    // 트램 상태
    bool tramApproaching;
    float tramStart;
    float tramLevel;       // 0~1
    float tramFadeRate;    // 멀어질 때 초당 감소량
    float tramPitch = 0.85f, tramPitchTarget = 0.85f, tramPitchRate;

    void Awake()
    {
        BuildClips();
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f;

        tram = gameObject.AddComponent<AudioSource>();
        tram.playOnAwake = false;
        tram.loop = true;
        tram.spatialBlend = 0f;
        tram.clip = tramClip;
        tram.volume = 0f;
    }

    void OnDisable()
    {
        Unhook();
        tramApproaching = false;
        tramLevel = 0f;
        if (tram != null) tram.Stop();
    }

    void Update()
    {
        if (flow == null && GameFlow.Instance != null) Hook(GameFlow.Instance);
        if (audioDirector == null) audioDirector = GetComponent<AudioDirector>();
        UpdateTram(Time.unscaledTime, Time.unscaledDeltaTime);
    }

    float Master => audioDirector != null ? audioDirector.masterVolume : 1f;

    // ---------- GameFlow 연결 ----------
    void Hook(GameFlow f)
    {
        flow = f;
        flow.TaskStarted += OnTaskStarted;
        flow.TaskEnded += OnTaskEnded;
        flow.ScreenReady += OnScreenReady;
        flow.ActionReceived += OnActionReceived;
    }

    void Unhook()
    {
        if (flow == null) return;
        flow.TaskStarted -= OnTaskStarted;
        flow.TaskEnded -= OnTaskEnded;
        flow.ScreenReady -= OnScreenReady;
        flow.ActionReceived -= OnActionReceived;
        flow = null;
    }

    void OnTaskStarted(int n)
    {
        if (n == 6) TramArrive();
        else TramLeave(1.5f, 1f);
    }

    void OnTaskEnded(int n)
    {
        if (n == 6) TramLeave(2.5f, 1f); // 당기지 않았으면 그대로 지나간다
    }

    void OnScreenReady(int id)
    {
        if (id == GameFlow.VerdictScreenId) TramLeave(1f, 1f);
    }

    void OnActionReceived(int task, string id)
    {
        if (!sfxOn || string.IsNullOrEmpty(id)) return;
        switch (task)
        {
            case 4:
                if (id == "left" || id == "right") Play(doorOn, doorClip, doorVolume);
                break;
            case 6:
                if (id == "pull")
                {
                    Play(leverOn, leverClip, leverVolume);
                    TramLeave(3f, 0.85f); // 옆 선로로 빠지며 낮아진다
                }
                break;
            case 8:
                if (id == "a" || id == "b") Play(doorOn, doorClip, doorVolume);
                else if (id == "hatch") Play(hatchOn, hatchClip, hatchVolume);
                break;
            case 11:
                if (id == "press") Play(buttonOn, buttonClip, buttonVolume);
                break;
            case 14:
                if (id.StartsWith("open", StringComparison.Ordinal)) Play(terminalOn, termOpenClip, terminalVolume);
                else if (id.StartsWith("file", StringComparison.Ordinal)) Play(terminalOn, termFileClip, terminalVolume);
                break;
        }
    }

    void Play(bool on, AudioClip clip, float vol)
    {
        if (!on || clip == null || sfx == null) return;
        sfx.PlayOneShot(clip, Master * sfxVolume * vol);
    }

    // ---------- 트램 ----------
    void TramArrive()
    {
        tramApproaching = true;
        tramStart = Time.unscaledTime;
        tramPitch = tramPitchTarget = 0.85f;
        if (tram != null && !tram.isPlaying) tram.Play();
    }

    // sec초에 걸쳐 사라진다. pitchMul: 사라지는 동안 음높이를 지금의 몇 배까지 내릴지.
    void TramLeave(float sec, float pitchMul)
    {
        if (!tramApproaching && tramLevel <= 0f) return;
        tramApproaching = false;
        tramFadeRate = tramLevel / Mathf.Max(0.05f, sec);
        tramPitchTarget = tramPitch * pitchMul;
        tramPitchRate = Mathf.Abs(tramPitch - tramPitchTarget) / Mathf.Max(0.05f, sec);
    }

    void UpdateTram(float now, float delta)
    {
        if (tram == null) return;
        if (tramApproaching)
        {
            // 처음 1.5초는 서서히 들어오고, 다가올수록 제곱으로 커진다. 음높이도 조금 오른다.
            float k = Mathf.Clamp01((now - tramStart) / Mathf.Max(0.1f, tramApproachSec));
            float fadeIn = Mathf.Clamp01((now - tramStart) / 1.5f);
            tramLevel = fadeIn * (0.12f + 0.88f * k * k);
            tramPitch = tramPitchTarget = 0.85f + 0.15f * k;
        }
        else
        {
            tramLevel = Mathf.MoveTowards(tramLevel, 0f, tramFadeRate * delta);
            tramPitch = Mathf.MoveTowards(tramPitch, tramPitchTarget, tramPitchRate * delta);
        }
        tram.volume = sfxOn && tramOn ? Master * sfxVolume * tramVolume * tramLevel : 0f;
        tram.pitch = Mathf.Max(0.1f, tramPitch);
        if (!tramApproaching && tramLevel <= 0f && tram.isPlaying) tram.Stop();
    }

    // ---------- 파형 만들기(한 번만) ----------
    // 파이썬 미리듣기 스크립트가 같은 식을 옮겼다. 값을 바꾸면 함께 바꾼다.
    static void BuildClips()
    {
        if (doorClip != null) return;
        doorClip = ToClip("ws_door", Door());
        leverClip = ToClip("ws_lever", Lever());
        hatchClip = ToClip("ws_hatch", Hatch());
        buttonClip = ToClip("ws_button", Button());
        termOpenClip = ToClip("ws_term_open", Terminal(987.77)); // B5
        termFileClip = ToClip("ws_term_file", Terminal(880.00)); // A5
        tramClip = ToClip("ws_tram", TramLoop(), false);
    }

    static AudioClip ToClip(string name, float[] data, bool edgeFade = true)
    {
        if (edgeFade) EdgeFade(data, 0.002, 0.006);
        var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static int N(double sec) => (int)Math.Round(sec * Rate);
    static double White(System.Random r) => r.NextDouble() * 2.0 - 1.0;
    static double LpCoef(double fc) => 1.0 - Math.Exp(-TwoPi * fc / Rate);
    static double Smooth(double x) => x <= 0 ? 0 : x >= 1 ? 1 : x * x * (3 - 2 * x);
    static double Dec(double t, double tau) => t < 0 ? 0 : Math.Exp(-t / tau);

    static void Normalize(double[] d, double peak)
    {
        double mx = 1e-9;
        foreach (var v in d) mx = Math.Max(mx, Math.Abs(v));
        double k = peak / mx;
        for (int i = 0; i < d.Length; i++) d[i] *= k;
    }

    static float[] ToFloat(double[] d, double peak)
    {
        Normalize(d, peak);
        var o = new float[d.Length];
        for (int i = 0; i < d.Length; i++) o[i] = (float)d[i];
        return o;
    }

    static void EdgeFade(float[] d, double inSec, double outSec)
    {
        int fi = Math.Min(d.Length / 2, Math.Max(1, N(inSec)));
        int fo = Math.Min(d.Length / 2, Math.Max(1, N(outSec)));
        for (int i = 0; i < fi; i++) d[i] *= (float)i / fi;
        for (int i = 0; i < fo; i++) d[d.Length - 1 - i] *= (float)i / fo;
    }

    // 미닫이문 1.4초: 공기 빠지는 소리(1.2~5kHz 잡음) + 70→110Hz로 오르는 모터 + 멈출 때 툭.
    static float[] Door()
    {
        int n = N(1.4);
        var r = new System.Random(21);
        var hiss = new double[n];
        var motor = new double[n];
        var thunk = new double[n];
        double hpLow = 0, lp = 0, lowN = 0, mph = 0;
        double aH = LpCoef(1200), aL = LpCoef(5000), aT = LpCoef(400);
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double w = White(r);
            hpLow += aH * (w - hpLow);
            lp += aL * ((w - hpLow) - lp);
            hiss[i] = lp * (1 - Math.Exp(-t / 0.012)) * Math.Exp(-t / 0.28);

            double f = 70 + 40 * Math.Min(t / 1.0, 1.0);
            mph += TwoPi * f / Rate;
            double saw = Math.Sin(mph) + Math.Sin(2 * mph) / 2 + Math.Sin(3 * mph) / 3 + Math.Sin(4 * mph) / 4;
            motor[i] = saw * Smooth(t / 0.12) * (t < 1.05 ? 1.0 : Math.Exp(-(t - 1.05) / 0.06));

            lowN += aT * (White(r) - lowN);
            double tt = t - 1.1;
            if (tt >= 0) thunk[i] = Math.Sin(TwoPi * 58 * tt) * Dec(tt, 0.05) + 5.0 * lowN * Dec(tt, 0.01);
        }
        Normalize(hiss, 1); Normalize(motor, 1); Normalize(thunk, 1);
        var o = new double[n];
        for (int i = 0; i < n; i++) o[i] = 0.5 * hiss[i] + 0.35 * motor[i] + 0.45 * thunk[i];
        return ToFloat(o, 0.9);
    }

    // 레버 0.4초: 쇠 걸쇠 딸깍(2.1·3.4kHz 울림) 뒤 0.07초에 묵직한 철컥(110·260Hz).
    static float[] Lever()
    {
        int n = N(0.4);
        var r = new System.Random(31);
        var click = new double[n];
        var ring = new double[n];
        var clunk = new double[n];
        var clunkN = new double[n];
        double hpLow = 0, lowN = 0;
        double aH = LpCoef(2000), aL = LpCoef(800);
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double w = White(r);
            hpLow += aH * (w - hpLow);
            click[i] = (w - hpLow) * Dec(t, 0.004);
            ring[i] = 0.6 * Math.Sin(TwoPi * 2100 * t) * Dec(t, 0.03) + 0.4 * Math.Sin(TwoPi * 3400 * t) * Dec(t, 0.02);
            lowN += aL * (White(r) - lowN);
            double tt = t - 0.07;
            if (tt >= 0)
            {
                clunk[i] = 0.7 * Math.Sin(TwoPi * 110 * tt) * Dec(tt, 0.06) + 0.3 * Math.Sin(TwoPi * 260 * tt) * Dec(tt, 0.04);
                clunkN[i] = lowN * Dec(tt, 0.015);
            }
        }
        Normalize(click, 1); Normalize(ring, 1); Normalize(clunk, 1); Normalize(clunkN, 1);
        var o = new double[n];
        for (int i = 0; i < n; i++) o[i] = 0.35 * click[i] + 0.3 * ring[i] + 0.6 * clunk[i] + 0.3 * clunkN[i];
        return ToFloat(o, 0.9);
    }

    // 해치 0.9초: 16~60Hz로 떨리는 마찰 펄스가 얇은 철판 울림(1150·2300·3650Hz)을 친다. 끝에 가벼운 쇳소리.
    static float[] Hatch()
    {
        int n = N(0.9);
        var r = new System.Random(41);
        var exc = new double[n];
        double pr = 0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double env = Smooth(t / 0.05) * (t < 0.6 ? 1.0 : Math.Max(0.0, 1.0 - (t - 0.6) / 0.15));
            double rate = 38 + 22 * Math.Sin(TwoPi * 1.3 * t);
            pr += rate / Rate;
            double e = 0.02 * White(r);
            if (pr >= 1) { pr -= 1; e += 0.6 + 0.4 * r.NextDouble(); }
            exc[i] = e * env;
        }
        double[] fr = { 1150, 2300, 3650 }, tau = { 0.018, 0.012, 0.008 }, g = { 1.0, 0.6, 0.35 };
        var creak = new double[n];
        for (int k = 0; k < 3; k++)
        {
            var band = new double[n];
            double rr = Math.Exp(-1.0 / (tau[k] * Rate));
            double c = 2 * rr * Math.Cos(TwoPi * fr[k] / Rate);
            double y1 = 0, y2 = 0;
            for (int i = 0; i < n; i++)
            {
                double y = exc[i] + c * y1 - rr * rr * y2;
                y2 = y1; y1 = y;
                band[i] = y;
            }
            Normalize(band, g[k]);
            for (int i = 0; i < n; i++) creak[i] += band[i];
        }
        var tonk = new double[n];
        for (int i = 0; i < n; i++)
        {
            double tt = (double)i / Rate - 0.72;
            if (tt < 0) continue;
            tonk[i] = 0.5 * Math.Sin(TwoPi * 520 * tt) * Dec(tt, 0.12)
                    + 0.3 * Math.Sin(TwoPi * 1404 * tt) * Dec(tt, 0.08)
                    + 0.2 * Math.Sin(TwoPi * 2610 * tt) * Dec(tt, 0.05);
        }
        Normalize(creak, 1); Normalize(tonk, 1);
        var o = new double[n];
        for (int i = 0; i < n; i++) o[i] = 0.7 * creak[i] + 0.45 * tonk[i];
        return ToFloat(o, 0.9);
    }

    // 버튼 0.3초: 누를 때 75Hz 쿵 + 950Hz 딸깍, 0.16초 뒤 되돌아오는 가벼운 딸깍.
    static float[] Button()
    {
        int n = N(0.3);
        var r = new System.Random(51);
        var o = new double[n];
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double w = White(r);
            double v = 0.8 * Math.Sin(TwoPi * 75 * t) * Dec(t, 0.05)
                     + 0.35 * Math.Sin(TwoPi * 950 * t) * Dec(t, 0.008)
                     + 0.3 * w * Dec(t, 0.003);
            double tt = t - 0.16;
            if (tt >= 0)
                v += 0.2 * Math.Sin(TwoPi * 1300 * tt) * Dec(tt, 0.006)
                   + 0.15 * w * Dec(tt, 0.002)
                   + 0.25 * Math.Sin(TwoPi * 110 * tt) * Dec(tt, 0.03);
            o[i] = v;
        }
        return ToFloat(o, 0.9);
    }

    // 단말 0.32초: 전기 틱 + 0.07초 동안 한 옥타브 올라가 f0에 머무는 짧은 음.
    static float[] Terminal(double f0)
    {
        int n = N(0.32);
        var r = new System.Random(61);
        var o = new double[n];
        double ph = 0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double f = t < 0.07 ? f0 * 0.5 * Math.Pow(2.0, t / 0.07) : f0;
            ph += TwoPi * f / Rate;
            double env = Smooth(t / 0.005) * (t < 0.08 ? 1.0 : Math.Exp(-(t - 0.08) / 0.08));
            o[i] = 0.25 * White(r) * Dec(t, 0.002) + 0.5 * env * (Math.Sin(ph) + 0.15 * Math.Sin(2 * ph));
        }
        return ToFloat(o, 0.9);
    }

    // 트램 4초 고리: 90Hz 아래 잡음 + 32·47Hz 진동, 2.5Hz로 울렁이고 1초마다 레일 이음매 두 번.
    // 사인은 4초에 정수 주기, 잡음은 끝을 앞에 겹쳐 이음매가 없다.
    static float[] TramLoop()
    {
        int n = N(4.0);
        int xf = Rate / 2;
        var r = new System.Random(71);
        var noise = new double[n + xf];
        double l1 = 0, l2 = 0, a = LpCoef(90);
        for (int i = 0; i < noise.Length; i++)
        {
            l1 += a * (White(r) - l1);
            l2 += a * (l1 - l2);
            noise[i] = l2;
        }
        for (int i = 0; i < xf; i++)
        {
            double k = (double)i / xf;
            noise[i] = noise[i] * Math.Sqrt(k) + noise[n + i] * Math.Sqrt(1 - k);
        }
        var nz = new double[n];
        Array.Copy(noise, nz, n);
        Normalize(nz, 1);
        var o = new double[n];
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double rumble = 0.5 * nz[i] + 0.3 * Math.Sin(TwoPi * 32 * t) + 0.15 * Math.Sin(TwoPi * 47 * t);
            double am = 0.75 + 0.25 * Math.Sin(TwoPi * 2.5 * t);
            double tj = t % 1.0;
            double clack = 0.35 * Math.Sin(TwoPi * 140 * tj) * Dec(tj, 0.025)
                         + 0.35 * Math.Sin(TwoPi * 140 * (tj - 0.12)) * Dec(tj - 0.12, 0.025);
            o[i] = rumble * am + clack;
        }
        return ToFloat(o, 0.9);
    }
}
