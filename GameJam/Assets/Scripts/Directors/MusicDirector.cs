using System;
using UnityEngine;

// 배경 음악. 음원 파일 없이 오디오 스레드에서 바로 만든다(자식 오브젝트 하나의 OnAudioFilterRead).
// 낮은 지속음(E2·B2·E3) 위에 E단조 5음계(E G A B D) 음이 드문드문 놓인다.
// 기록음 330Hz(E4), 정정음 294Hz(D4), 말 시작음 1320Hz(E6)가 모두 이 음계 안이라 부딪히지 않고,
// 반음 간격이 없는 음계라 어느 음이 겹쳐도 거칠게 울리지 않는다.
//
// 과제가 진행될수록 쓰는 음 수가 줄고 박자·음높이·세기의 흔들림이 지워져 기계처럼 균일해진다.
//  구간 0: 과제 1~3(시작 뉴스·안내문 포함)  1: 4~7  2: 8~11  3: 12~14(서버실, 차가운 음색)
// 구간이 바뀌면 stageChangeSec초에 걸쳐 값이 미끄러지듯 넘어간다.
// 판정 화면에서 stopFadeSec초 만에 꺼지고(AudioDirector 배경과 같은 때), 새 판의 과제가 시작되면 구간 0부터 다시 든다.
// GameFlow 오브젝트에 AddComponent 하면 GameFlow의 공개 이벤트만 듣는다.
public class MusicDirector : MonoBehaviour
{
    [Header("음악")]
    public bool musicOn = true;
    [Range(0f, 1f)] public float musicVolume = 0.10f;
    [Tooltip("구간별 음량 배수. 0: 과제 1~3, 1: 4~7, 2: 8~11, 3: 12~14(서버실)")]
    public float[] stageVolumes = { 1f, 0.95f, 0.9f, 0.9f };
    [Tooltip("한 구간에서 다음 구간으로 넘어가는 데 걸리는 초")]
    public float stageChangeSec = 6f;
    [Tooltip("처음(또는 새 판) 들어올 때 걸리는 초")]
    public float fadeInSec = 3f;
    [Tooltip("판정 화면에서 꺼지는 데 걸리는 초(AudioDirector 배경과 같게)")]
    public float stopFadeSec = 1f;

    GameFlow flow;
    AudioDirector audioDirector;
    GameObject host;
    Synth synth;
    bool playing;
    int lastTask;
    int stage;

    public static int StageOf(int task) => task <= 3 ? 0 : task <= 7 ? 1 : task <= 11 ? 2 : 3;

    void Awake()
    {
        int rate = AudioSettings.outputSampleRate;
        synth = new Synth(rate, Environment.TickCount);

        host = new GameObject("MusicDirector Output");
        host.transform.SetParent(transform, false);
        var src = host.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = true;
        src.spatialBlend = 0f;
        src.volume = 1f;
        // 0으로 찬 짧은 고리를 틀어 둔다. 실제 소리는 필터(FilterHost)가 덮어쓴다.
        var silence = AudioClip.Create("md_silence", 1024, 2, rate, false);
        silence.SetData(new float[2048], 0);
        src.clip = silence;
        host.AddComponent<FilterHost>().synth = synth; // AudioSource 다음에 붙여야 그 소스의 필터가 된다
        src.Play();
    }

    void Start()
    {
        audioDirector = GetComponent<AudioDirector>();
        PushOutput();
        playing = true;
        lastTask = 0;
        stage = 0;
        synth.Restart(0, fadeInSec);
    }

    void OnDisable() => Unhook();

    void OnDestroy()
    {
        if (host != null) Destroy(host);
    }

    void Update()
    {
        if (flow == null && GameFlow.Instance != null) Hook(GameFlow.Instance);
        if (audioDirector == null) audioDirector = GetComponent<AudioDirector>();
        PushOutput();
    }

    void PushOutput()
    {
        // 플레이 중 스크립트가 다시 컴파일되면 synth가 빈다(에디터에서만). 그때는 조용히 넘어간다.
        if (synth == null) return;
        float master = audioDirector != null ? audioDirector.masterVolume : 1f;
        synth.SetOutput(musicOn ? musicVolume * master : 0f, stageVolumes, AudioSettings.outputSampleRate);
    }

    // ---------- GameFlow 연결 ----------
    void Hook(GameFlow f)
    {
        flow = f;
        flow.TaskStarted += OnTaskStarted;
        flow.ScreenReady += OnScreenReady;
    }

    void Unhook()
    {
        if (flow == null) return;
        flow.TaskStarted -= OnTaskStarted;
        flow.ScreenReady -= OnScreenReady;
        flow = null;
    }

    void OnTaskStarted(int n)
    {
        int s = StageOf(n);
        if (!playing)
        {
            playing = true;
            synth.Restart(s, fadeInSec);            // 판정 뒤 새 판: 처음 상태로
        }
        else if (lastTask == 0 && s != stage)
        {
            synth.Restart(s, fadeInSec);            // 중간 과제부터 시작한 판(DebugStartTask)
        }
        else
        {
            synth.SetStage(s, stageChangeSec);
        }
        lastTask = n;
        stage = s;
    }

    void OnScreenReady(int id)
    {
        if (id != GameFlow.VerdictScreenId) return;
        playing = false;
        lastTask = 0;
        synth.Stop(stopFadeSec);
    }

    // ---------- 오디오 스레드 쪽 ----------
    // 자식 오브젝트에 붙는 필터. 받은 버퍼(무음)를 합성한 값으로 덮어쓴다.
    sealed class FilterHost : MonoBehaviour
    {
        public Synth synth;

        void OnAudioFilterRead(float[] data, int channels)
        {
            var s = synth;
            if (s == null) { Array.Clear(data, 0, data.Length); return; }
            s.Render(data, channels);
        }
    }

    // 합성기. 메인 스레드는 명령 메서드만 부르고, 오디오 스레드는 Render만 부른다(둘 다 gate로 잠근다).
    // 파이썬 미리듣기 스크립트가 이 클래스의 식을 그대로 옮겼다. 값을 바꾸면 함께 바꾼다.
    sealed class Synth
    {
        // 구간별 값(0: 과제 1~3, 1: 4~7, 2: 8~11, 3: 12~14). 구간 사이는 직선으로 섞는다.
        static readonly double[] IntervalSec = { 3.4, 4.0, 4.6, 4.0 };   // 음 사이 평균 간격
        static readonly double[] Jitter = { 0.45, 0.25, 0.08, 0.0 };     // 간격 흔들림(±비율)
        static readonly double[] DetuneCents = { 14, 7, 2, 0 };          // 음높이 흔들림(±센트)
        static readonly double[] VelVar = { 0.35, 0.20, 0.06, 0.0 };     // 세기 흔들림(±비율)
        static readonly double[] RestProb = { 0.18, 0.10, 0.03, 0.0 };   // 건너뛰는 자리
        static readonly double[] GraceProb = { 0.25, 0.10, 0.0, 0.0 };   // 머뭇거리듯 하나 더
        static readonly double[] OrderProb = { 0.0, 0.40, 0.85, 1.0 };   // 정해진 순서대로 고를 확률
        static readonly double[] DroneDetune = { 4.0, 2.5, 1.0, 0.0 };   // 지속음 두 겹의 어긋남(센트)
        static readonly double[] DroneWobble = { 0.25, 0.14, 0.05, 0.0 };// 지속음 느린 울렁임 깊이

        // 구간별로 쓰는 음(Hz). E단조 5음계. 기록음 자리(D4·E4)는 비워 둔다.
        static readonly double[][] Pools =
        {
            new[] { 246.94, 392.00, 440.00, 493.88, 587.33, 659.26, 783.99 }, // B3 G4 A4 B4 D5 E5 G5
            new[] { 392.00, 440.00, 493.88, 587.33, 659.26 },                 // G4 A4 B4 D5 E5
            new[] { 493.88, 587.33, 659.26 },                                 // B4 D5 E5
            new[] { 659.26, 493.88 },                                         // E5 B4 번갈아
        };
        static readonly double[] DroneHz = { 82.41, 123.47, 164.81 };     // E2 B2 E3
        static readonly double[] DroneAmp = { 0.5, 0.32, 0.14 };
        const double WhineHz = 1975.53;                                   // B6, 서버실의 가는 전기음
        const double NoteGain = 0.22, DroneGain = 0.30;
        const double TwoPi = Math.PI * 2.0, FourPi = Math.PI * 4.0;
        const int MaxVoices = 12;

        struct Voice
        {
            public bool on;
            public double freq, amp, cold, phase, age, atk, env, dec, mod, modDec;
        }

        readonly object gate = new object();
        readonly Voice[] voices = new Voice[MaxVoices];
        readonly double[] dronePh = new double[6];
        double coldPh0, coldPh1, coldPh2, lfoPh;
        System.Random rng;
        int seed;
        double sr, dt;

        // 상태
        double m, targetStage, stageSec = 6.0;
        double gain, gainTarget, gainStep;
        double outVol, outVolTarget = 0.06, volCoef;
        readonly double[] stageVol = { 1, 1, 1, 1 };
        long t, nextNoteAt, graceAt = -1;
        double graceFreq, graceAmp;
        int cycle, lastIdx = -1;
        bool restartPending;
        int restartStage;
        double fadeIn = 3.0;

        public Synth(int rate, int seed)
        {
            this.seed = seed;
            rng = new System.Random(seed);
            SetRate(rate);
        }

        void SetRate(int rate)
        {
            sr = Math.Max(8000, rate);
            dt = 1.0 / sr;
            volCoef = 1.0 - Math.Exp(-dt / 0.1);
        }

        // ---- 메인 스레드 명령 ----
        public void Restart(int stage, float fadeInSec)
        {
            lock (gate)
            {
                restartPending = true;
                restartStage = Mathf.Clamp(stage, 0, 3);
                fadeIn = Math.Max(0.05, fadeInSec);
            }
        }

        public void SetStage(int stage, float sec)
        {
            lock (gate)
            {
                targetStage = Mathf.Clamp(stage, 0, 3);
                stageSec = Math.Max(0.1, sec);
            }
        }

        public void Stop(float sec)
        {
            lock (gate)
            {
                restartPending = false;
                gainTarget = 0;
                gainStep = dt / Math.Max(0.02, sec);
            }
        }

        public void SetOutput(float vol, float[] stageVolumes, int rate)
        {
            lock (gate)
            {
                outVolTarget = Math.Max(0, vol);
                for (int i = 0; i < 4; i++)
                    stageVol[i] = stageVolumes != null && i < stageVolumes.Length ? Math.Max(0f, stageVolumes[i]) : 1.0;
                if (rate > 0 && Math.Abs(rate - sr) > 0.5) SetRate(rate);
            }
        }

        // ---- 오디오 스레드 ----
        public void Render(float[] data, int channels)
        {
            lock (gate)
            {
                int ch = Math.Max(1, channels);
                int frames = data.Length / ch;
                for (int f = 0; f < frames; f++)
                {
                    float v = (float)Next();
                    int b = f * ch;
                    for (int c = 0; c < ch; c++) data[b + c] = v;
                }
            }
        }

        static double Lerp(double[] a, double m)
        {
            int i = Math.Min(2, Math.Max(0, (int)Math.Floor(m)));
            double f = Math.Min(1.0, Math.Max(0.0, m - i));
            return a[i] * (1 - f) + a[i + 1] * f;
        }

        static double Cents(double c) => Math.Pow(2.0, c / 1200.0);

        double U() => 2.0 * rng.NextDouble() - 1.0;

        double Cold() => Math.Min(1.0, Math.Max(0.0, m - 2.0));

        int StageIndex() => Math.Min(3, Math.Max(0, (int)Math.Floor(m + 0.5)));

        double Next()
        {
            if (restartPending)
            {
                // 소리가 나는 중이면 0.3초 만에 내리고 처음 상태로 돌린 뒤 다시 올린다(뚝 끊기지 않게).
                gainTarget = 0;
                gainStep = dt / 0.3;
                if (gain <= 0)
                {
                    DoReset(restartStage);
                    restartPending = false;
                    gainTarget = 1;
                    gainStep = dt / fadeIn;
                }
            }

            double ms = dt / stageSec;
            m += Math.Max(-ms, Math.Min(ms, targetStage - m));
            gain += Math.Max(-gainStep, Math.Min(gainStep, gainTarget - gain));
            if (gain < 0) gain = 0;
            outVol += (outVolTarget * Lerp(stageVol, m) - outVol) * volCoef;

            if (gain <= 0 && gainTarget <= 0)
            {
                for (int i = 0; i < MaxVoices; i++) voices[i].on = false;
                graceAt = -1;
                return 0.0; // 정적. 박자도 세지 않는다.
            }

            t++;
            if (gainTarget > 0 && t >= nextNoteAt) Schedule();
            if (graceAt >= 0 && t >= graceAt)
            {
                StartVoice(graceFreq, graceAmp, Cold());
                graceAt = -1;
            }
            return (Drone() * DroneGain + Voices() * NoteGain) * gain * outVol;
        }

        void DoReset(int stage)
        {
            m = targetStage = stage;
            for (int i = 0; i < MaxVoices; i++) voices[i].on = false;
            graceAt = -1;
            cycle = 0;
            lastIdx = -1;
            nextNoteAt = t + (long)(1.2 * sr);
            rng = new System.Random(++seed);
        }

        void Schedule()
        {
            var pool = Pools[StageIndex()];
            if (rng.NextDouble() >= Lerp(RestProb, m))
            {
                int idx;
                if (rng.NextDouble() < Lerp(OrderProb, m))
                {
                    idx = cycle % pool.Length;
                    cycle++;
                }
                else
                {
                    idx = rng.Next(pool.Length);
                    if (idx == lastIdx && pool.Length > 1) idx = (idx + 1) % pool.Length;
                }
                lastIdx = idx;
                double det = Lerp(DetuneCents, m);
                double amp = 1.0 + Lerp(VelVar, m) * U();
                StartVoice(pool[idx] * Cents(det * U()), amp, Cold());
                if (pool.Length > 1 && rng.NextDouble() < Lerp(GraceProb, m))
                {
                    int g = idx > 0 ? idx - 1 : idx + 1;
                    graceFreq = pool[g] * Cents(det * U());
                    graceAmp = amp * 0.55;
                    graceAt = t + (long)((0.16 + 0.2 * rng.NextDouble()) * sr);
                }
            }
            double iv = Lerp(IntervalSec, m) * (1.0 + Lerp(Jitter, m) * U());
            nextNoteAt = t + (long)(iv * sr);
        }

        void StartVoice(double freq, double amp, double cold)
        {
            int slot = -1;
            double quietest = double.MaxValue;
            for (int i = 0; i < MaxVoices; i++)
            {
                if (!voices[i].on) { slot = i; break; }
                double lvl = voices[i].env * voices[i].amp;
                if (lvl < quietest) { quietest = lvl; slot = i; }
            }
            double tau = 2.2 + (0.9 - 2.2) * cold;   // 따뜻한 음 2.2초, 차가운 음 0.9초에 걸쳐 사라진다
            voices[slot] = new Voice
            {
                on = true,
                freq = freq,
                amp = amp,
                cold = cold,
                phase = 0,
                age = 0,
                atk = 0.35 + (0.004 - 0.35) * cold, // 따뜻한 음은 천천히, 차가운 음은 바로 선다
                env = 1,
                dec = Math.Exp(-dt / tau),
                mod = 0.9,
                modDec = Math.Exp(-dt / 0.25),
            };
        }

        double Voices()
        {
            double sum = 0;
            for (int i = 0; i < MaxVoices; i++)
            {
                if (!voices[i].on) continue;
                ref Voice v = ref voices[i];
                double a = 1.0;
                if (v.age < v.atk)
                {
                    double s = Math.Sin(0.5 * Math.PI * v.age / v.atk);
                    a = s * s;
                }
                double p = v.phase;
                double w = 0, c = 0;
                if (v.cold < 1) w = Math.Sin(p) + 0.18 * Math.Sin(2 * p) + 0.06 * Math.Sin(3 * p);
                if (v.cold > 0) c = 0.9 * Math.Sin(p + v.mod * Math.Sin(3.5 * p)); // 3.5배 변조: 쇳소리 섞인 기계음
                sum += a * v.env * v.amp * ((1 - v.cold) * w + v.cold * c);

                v.phase += TwoPi * v.freq * dt;
                if (v.phase >= FourPi) v.phase -= FourPi; // 3.5배 변조가 끊기지 않게 4π 단위로 접는다
                v.age += dt;
                v.env *= v.dec;
                v.mod *= v.modDec;
                if (v.age >= v.atk && v.env * v.amp < 1e-4) v.on = false;
            }
            return sum;
        }

        double Drone()
        {
            double c = Cold();
            double w = 0;
            if (c < 1)
            {
                double det = Lerp(DroneDetune, m);
                double wob = Lerp(DroneWobble, m);
                lfoPh += TwoPi * 0.07 * dt;
                if (lfoPh >= TwoPi) lfoPh -= TwoPi;
                double am = 1.0 - wob * 0.5 * (1.0 + Math.Sin(lfoPh));
                double up = Math.Pow(2.0, det / 2400.0), dn = 1.0 / up; // 두 겹을 ±det/2 센트로 벌린다
                double warm = 0;
                for (int k = 0; k < 3; k++)
                {
                    dronePh[2 * k] += TwoPi * DroneHz[k] * up * dt;
                    dronePh[2 * k + 1] += TwoPi * DroneHz[k] * dn * dt;
                    if (dronePh[2 * k] >= TwoPi) dronePh[2 * k] -= TwoPi;
                    if (dronePh[2 * k + 1] >= TwoPi) dronePh[2 * k + 1] -= TwoPi;
                    warm += DroneAmp[k] * 0.5 * (Math.Sin(dronePh[2 * k]) + Math.Sin(dronePh[2 * k + 1]));
                }
                w += (1 - c) * am * warm;
            }
            if (c > 0)
            {
                coldPh0 += TwoPi * DroneHz[0] * dt;
                coldPh1 += TwoPi * DroneHz[1] * dt;
                coldPh2 += TwoPi * WhineHz * dt;
                if (coldPh0 >= TwoPi) coldPh0 -= TwoPi;
                if (coldPh1 >= TwoPi) coldPh1 -= TwoPi;
                if (coldPh2 >= TwoPi) coldPh2 -= TwoPi;
                // 홀수 배음만 있는 속 빈 소리 + 가는 전기음
                double hollow = Math.Sin(coldPh0) - Math.Sin(3 * coldPh0) / 9.0 + Math.Sin(5 * coldPh0) / 25.0;
                w += c * (0.5 * hollow + 0.2 * Math.Sin(coldPh1) + 0.015 * Math.Sin(coldPh2));
            }
            return w;
        }
    }
}
