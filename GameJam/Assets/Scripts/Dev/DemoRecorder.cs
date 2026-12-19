#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

// 데모 영상 녹화(실시간). 메뉴 Tools/심사/데모 녹화 시작(DemoRecorderMenu)으로 켜고, AutoTour가 데모 모드에서 만든다.
// 저장: <프로젝트>/Logs/DemoRec/<yyyyMMdd_HHmmss>/
//   frames/f000000.jpg …  게임 뷰 최종 화면(UI 오버레이 포함), JPG
//   frames.csv            index,time,tag (time = 녹화 시작부터 실제 경과 초)
//   audio.wav             AudioListener 전체 믹스, 16bit 스테레오
//   meta.json, DONE       끝나면
//
// 캡처 길(게임이 느려지지 않게)
//   프레임 끝(WaitForEndOfFrame) → ScreenCapture.CaptureScreenshotIntoRenderTexture(RT 고리 3장)
//   → AsyncGPUReadback(기다리지 않음, Update에서 끝난 것만 거둠) → 작업 스레드 3개가 뒤집기·색 보정·JPG 인코딩·파일 쓰기.
//   캡처 간격은 최소 1/30초. 읽기 대기 4개 또는 인코딩 대기 8개가 차면 그 프레임은 건너뛰고 csv에도 쓰지 않는다.
//
// 뒤집힘·색 공간 확인(Calibrate)
//   녹화 전에 한 프레임 동안 맨 위에 시험판(위 띠 빨강, 아래 띠 파랑, 가운데 회색 0.5)을 띄우고 같은 프레임을
//   위 길과 ScreenCapture.CaptureScreenshotAsTexture(기준, Texture2D 방향·색)로 함께 뜬다.
//   빨간 띠가 읽어 온 배열의 어느 쪽에 있는지로 뒤집기를, 회색 칸 값이 기준 값과 같은지/선형 값인지로 보정표를 정한다.
//   EditorPrefs DemoRec.Flip(-1 자동, 0, 1), DemoRec.Gamma(-1 자동, 0 그대로, 1 선형→sRGB, 2 sRGB→선형)로 덮어쓸 수 있다.
[DefaultExecutionOrder(1100)]
public class DemoRecorder : MonoBehaviour
{
    // ---------- 설정 ----------
    public const string PrefOn = "DemoRec.On";                 // 메뉴가 켜고, Play가 끝나면 메뉴가 지운다(한 번만)
    public const string PrefStopAfter12 = "DemoRec.StopAfter12"; // 기본 true
    public const string PrefLastFolder = "DemoRec.LastFolder";
    public const string PrefQuality = "DemoRec.Quality";       // JPG 품질, 기본 92
    public const string PrefFps = "DemoRec.Fps";               // 캡처 상한, 기본 30
    public const string PrefFlip = "DemoRec.Flip";
    public const string PrefGamma = "DemoRec.Gamma";
    public const string SessionGameViewOk = "DemoRec.GameViewOk";     // 메뉴가 남기는 게임 뷰 고정 결과
    public const string SessionGameViewNote = "DemoRec.GameViewNote";

    public const int TargetW = 1920, TargetH = 1080;
    const int RtRing = 3;
    const int MaxInflight = 4;
    const int MaxQueued = 8;
    const int Workers = 3;

    public static DemoRecorder Current { get; private set; }
    public static bool Requested => EditorPrefs.GetBool(PrefOn, false);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Current = null; }

    // AutoTour가 데모 모드로 깨어날 때 부른다. 폴더는 곧바로 만들어진다(Folder).
    public static DemoRecorder Begin(Func<string> tagSource)
    {
        if (Current != null) return Current;
        var go = new GameObject("DemoRecorder");
        DontDestroyOnLoad(go);
        var r = go.AddComponent<DemoRecorder>();
        r.TagSource = tagSource;
        return r;
    }

    public Func<string> TagSource;
    public string Folder => folder;
    public bool Finalized => finalized;

    // ---------- 상태 ----------
    // 재컴파일(도메인 다시 읽기) 뒤에는 이 표시가 false로 돌아온다. 그때는 아무것도 하지 않고 꺼진다.
    [NonSerialized] bool alive;
    [NonSerialized] bool recording, finalized;
    [NonSerialized] string folder, framesDir, logPath;
    [NonSerialized] StreamWriter csv;
    [NonSerialized] float t0Real;
    [NonSerialized] long baseTs;
    [NonSerialized] int width, height, quality;
    [NonSerialized] float interval, nextCapture;
    [NonSerialized] RenderTexture[] rts;
    [NonSerialized] List<RenderTexture> retired;
    [NonSerialized] int rtNext;

    struct Pending
    {
        public AsyncGPUReadbackRequest Req;
        public float Time;
        public string Tag;
        public int W, H;
    }
    [NonSerialized] Queue<Pending> pending;

    sealed class Job
    {
        public int Index;
        public byte[] Data;
        public int W, H;
    }
    [NonSerialized] Queue<Job> jobs;
    [NonSerialized] object jobGate;
    [NonSerialized] Stack<byte[]> pool;
    [NonSerialized] Thread[] workers;
    [NonSerialized] volatile bool workersStop;
    [NonSerialized] int written, failed, inWork;
    [NonSerialized] string lastWorkerError;

    [NonSerialized] int frameIndex, dropped, sizeChanges;
    [NonSerialized] float firstFrameTime = -1f, lastFrameTime;

    // 뒤집기·색
    [NonSerialized] bool flip;
    [NonSerialized] int gammaMode; // 0 그대로, 1 선형→sRGB, 2 sRGB→선형
    [NonSerialized] byte[] lut;
    [NonSerialized] string calibNote = "";

    // 소리
    [NonSerialized] DemoAudioSink sink;
    [NonSerialized] DemoAudioTap tap;
    [NonSerialized] float nextListenerCheck;
    [NonSerialized] string audioNote = "";

    [NonSerialized] string stopReason = "";
    [NonSerialized] bool gameViewOk;
    [NonSerialized] string gameViewNote = "";
    [NonSerialized] bool loggedSize;

    // ---------- 수명 ----------
    void Awake()
    {
        Current = this;
        alive = true;
        quality = Mathf.Clamp(EditorPrefs.GetInt(PrefQuality, 92), 50, 100);
        float fps = Mathf.Clamp(EditorPrefs.GetFloat(PrefFps, 30f), 5f, 60f);
        interval = 1f / fps;
        gameViewOk = SessionState.GetBool(SessionGameViewOk, false);
        gameViewNote = SessionState.GetString(SessionGameViewNote, "");

        string project = Path.GetDirectoryName(Application.dataPath);
        folder = Path.Combine(project, "Logs", "DemoRec", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        framesDir = Path.Combine(folder, "frames");
        logPath = Path.Combine(folder, "rec_log.txt");
        try
        {
            Directory.CreateDirectory(framesDir);
            File.WriteAllText(logPath, "", Encoding.UTF8);
            EditorPrefs.SetString(PrefLastFolder, folder);
        }
        catch (Exception e) { Debug.LogException(e); }

        pending = new Queue<Pending>();
        jobs = new Queue<Job>();
        jobGate = new object();
        pool = new Stack<byte[]>();
        retired = new List<RenderTexture>();

        AssemblyReloadEvents.beforeAssemblyReload += OnBeforeReload;
        Log("녹화 폴더 " + folder + ", 게임 뷰 고정 " + (gameViewOk ? "됨" : "안 됨") +
            (string.IsNullOrEmpty(gameViewNote) ? "" : " (" + gameViewNote + ")"));
    }

    void Start()
    {
        if (!alive) return;
        StartCoroutine(Run());
    }

    void OnDestroy()
    {
        AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeReload;
        if (alive) StopNow(string.IsNullOrEmpty(stopReason) ? "녹화 오브젝트가 지워짐" : stopReason);
        if (Current == this) Current = null;
    }

    void OnApplicationQuit()
    {
        if (alive) StopNow("Play 끝");
    }

    void OnBeforeReload()
    {
        // 스크립트가 다시 읽히면 스레드·버퍼가 사라진다. 그 전에 파일을 닫아 둔다.
        if (alive) StopNow("스크립트 재컴파일");
        alive = false;
    }

    void Update()
    {
        if (!alive)
        {
            enabled = false; // 재컴파일 뒤: 조용히 멈춘다
            return;
        }
        if (finalized) return;
        try
        {
            Collect(false);
            if (recording && Time.realtimeSinceStartup >= nextListenerCheck)
            {
                nextListenerCheck = Time.realtimeSinceStartup + 0.5f;
                AttachTap();
            }
        }
        catch (Exception e)
        {
            Log("Update 예외: " + e.Message);
            Debug.LogException(e);
        }
    }

    // ---------- 녹화 흐름 ----------
    IEnumerator Run()
    {
        // 게임 뷰 크기가 자리 잡을 때까지 두 프레임.
        yield return null;
        yield return null;
        width = Screen.width;
        height = Screen.height;
        Log("첫 프레임 화면 " + width + "x" + height + (width == TargetW && height == TargetH ? " (1920x1080 맞음)" : " (1920x1080 아님. 이 크기 그대로 찍는다)"));
        MakeTargets();

        yield return Calibrate();
        if (finalized) yield break;

        StartWorkers();

        baseTs = Stopwatch.GetTimestamp();
        t0Real = Time.realtimeSinceStartup;
        nextCapture = 0f;
        try
        {
            csv = new StreamWriter(Path.Combine(folder, "frames.csv"), false, new UTF8Encoding(false));
            csv.WriteLine("index,time,tag");
        }
        catch (Exception e) { Log("frames.csv 열기 실패: " + e.Message); }
        StartAudio();
        recording = true;
        Log("녹화 시작. 캡처 상한 " + (1f / interval).ToString("0") + "fps, JPG " + quality);

        var eof = new WaitForEndOfFrame();
        while (!finalized)
        {
            yield return eof;
            if (!recording || finalized) continue;
            try { TryCapture(); }
            catch (Exception e)
            {
                Log("캡처 예외: " + e.Message);
                Debug.LogException(e);
            }
        }
    }

    void MakeTargets()
    {
        if (rts != null) retired.AddRange(rts);
        rts = new RenderTexture[RtRing];
        for (int i = 0; i < RtRing; i++)
        {
            rts[i] = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = "DemoRec RT " + i,
                hideFlags = HideFlags.HideAndDontSave,
            };
            rts[i].Create();
        }
    }

    void TryCapture()
    {
        float now = Time.realtimeSinceStartup - t0Real;
        if (now < nextCapture) return;
        nextCapture += interval;
        if (nextCapture <= now) nextCapture = now + interval * 0.5f;

        if (Screen.width != width || Screen.height != height)
        {
            sizeChanges++;
            Log("화면 크기가 바뀜 " + width + "x" + height + " → " + Screen.width + "x" + Screen.height + ". 새 크기로 계속 찍는다");
            width = Screen.width;
            height = Screen.height;
            MakeTargets();
        }
        if (pending.Count >= MaxInflight || QueueLength() >= MaxQueued)
        {
            dropped++;
            return;
        }

        var rt = rts[rtNext++ % rts.Length];
        ScreenCapture.CaptureScreenshotIntoRenderTexture(rt);
        var req = AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32);
        string tag = "";
        try { tag = TagSource != null ? TagSource() ?? "" : ""; }
        catch (Exception) { tag = "?"; }
        pending.Enqueue(new Pending { Req = req, Time = now, Tag = Clean(tag), W = width, H = height });
    }

    static string Clean(string s) => (s ?? "").Replace(',', ' ').Replace('\n', ' ').Replace('\r', ' ');

    int QueueLength()
    {
        lock (jobGate) return jobs.Count + inWork;
    }

    // 끝난 읽기를 순서대로 거둔다. final이면 남은 것도 기다려서 거둔다.
    void Collect(bool final)
    {
        if (pending == null) return;
        while (pending.Count > 0)
        {
            var p = pending.Peek();
            if (!p.Req.done)
            {
                if (!final) return;
                p.Req.WaitForCompletion();
            }
            pending.Dequeue();
            if (p.Req.hasError)
            {
                dropped++;
                continue;
            }
            if (!final && QueueLength() >= MaxQueued)
            {
                dropped++;
                continue;
            }
            var data = p.Req.GetData<byte>();
            int need = p.W * p.H * 4;
            if (data.Length < need)
            {
                dropped++;
                continue;
            }
            byte[] buf = Rent(need);
            NativeArray<byte>.Copy(data, 0, buf, 0, need);

            int index = frameIndex++;
            if (firstFrameTime < 0f) firstFrameTime = p.Time;
            lastFrameTime = p.Time;
            if (!loggedSize)
            {
                loggedSize = true;
                Log("첫 녹화 프레임 " + p.W + "x" + p.H + ", Screen " + Screen.width + "x" + Screen.height + ", t " + p.Time.ToString("0.000"));
            }
            try
            {
                csv?.WriteLine(index + "," + p.Time.ToString("0.0000", CultureInfo.InvariantCulture) + "," + p.Tag);
                if (index % 30 == 29) csv?.Flush();
            }
            catch (Exception e) { Log("csv 쓰기 실패: " + e.Message); }
            lock (jobGate)
            {
                jobs.Enqueue(new Job { Index = index, Data = buf, W = p.W, H = p.H });
                Monitor.Pulse(jobGate);
            }
        }
    }

    byte[] Rent(int size)
    {
        lock (jobGate)
        {
            while (pool.Count > 0)
            {
                var b = pool.Pop();
                if (b.Length == size) return b;
            }
        }
        return new byte[size];
    }

    // ---------- 작업 스레드 ----------
    void StartWorkers()
    {
        workersStop = false;
        workers = new Thread[Workers];
        for (int i = 0; i < Workers; i++)
        {
            workers[i] = new Thread(WorkerLoop) { IsBackground = true, Name = "DemoRec jpg " + i };
            workers[i].Start();
        }
    }

    void WorkerLoop()
    {
        while (true)
        {
            Job job = null;
            lock (jobGate)
            {
                while (jobs.Count == 0 && !workersStop) Monitor.Wait(jobGate, 200);
                if (jobs.Count == 0 && workersStop) return;
                if (jobs.Count > 0)
                {
                    job = jobs.Dequeue();
                    inWork++;
                }
            }
            if (job == null) continue;
            try
            {
                Process(job);
                Interlocked.Increment(ref written);
            }
            catch (Exception e)
            {
                Interlocked.Increment(ref failed);
                lastWorkerError = e.Message;
            }
            finally
            {
                lock (jobGate)
                {
                    inWork--;
                    if (pool.Count < MaxQueued + MaxInflight + Workers) pool.Push(job.Data);
                }
            }
        }
    }

    void Process(Job job)
    {
        byte[] d = job.Data;
        int w = job.W, h = job.H, stride = w * 4;
        if (flip)
        {
            var row = new byte[stride];
            for (int y = 0; y < h / 2; y++)
            {
                int a = y * stride, b = (h - 1 - y) * stride;
                Buffer.BlockCopy(d, a, row, 0, stride);
                Buffer.BlockCopy(d, b, d, a, stride);
                Buffer.BlockCopy(row, 0, d, b, stride);
            }
        }
        var l = lut;
        if (l != null)
        {
            for (int i = 0; i < d.Length; i += 4)
            {
                d[i] = l[d[i]];
                d[i + 1] = l[d[i + 1]];
                d[i + 2] = l[d[i + 2]];
            }
        }
        byte[] jpg = ImageConversion.EncodeArrayToJPG(d, GraphicsFormat.R8G8B8A8_UNorm, (uint)w, (uint)h, 0, quality);
        File.WriteAllBytes(Path.Combine(framesDir, "f" + job.Index.ToString("000000") + ".jpg"), jpg);
    }

    // ---------- 뒤집힘·색 확인 ----------
    IEnumerator Calibrate()
    {
        int prefFlip = EditorPrefs.GetInt(PrefFlip, -1);
        int prefGamma = EditorPrefs.GetInt(PrefGamma, -1);
        flip = SystemInfo.graphicsUVStartsAtTop; // 추정값(시험이 실패하면 이대로)
        gammaMode = 0;

        GameObject card = null;
        Texture2D reference = null;
        string note = "";
        try { card = BuildTestCard(); }
        catch (Exception e) { note = "시험판 만들기 실패: " + e.Message; }

        if (card != null)
        {
            yield return null;
            yield return null;
            yield return new WaitForEndOfFrame();
            AsyncGPUReadbackRequest req = default;
            bool ok = false;
            try
            {
                ScreenCapture.CaptureScreenshotIntoRenderTexture(rts[0]);
                req = AsyncGPUReadback.Request(rts[0], 0, TextureFormat.RGBA32);
                reference = ScreenCapture.CaptureScreenshotAsTexture();
                ok = true;
            }
            catch (Exception e) { note = "시험 캡처 실패: " + e.Message; }
            Destroy(card);

            if (ok)
            {
                req.WaitForCompletion();
                try
                {
                    if (req.hasError) note = "시험 읽기 오류";
                    else note = Analyze(req.GetData<byte>().ToArray(), width, height, reference);
                }
                catch (Exception e) { note = "시험 분석 실패: " + e.Message; }
            }
        }
        if (reference != null) Destroy(reference);

        if (prefFlip == 0 || prefFlip == 1) { flip = prefFlip == 1; note += " / 뒤집기는 EditorPrefs 값 " + prefFlip; }
        if (prefGamma >= 0 && prefGamma <= 2) { gammaMode = prefGamma; note += " / 색 보정은 EditorPrefs 값 " + prefGamma; }
        lut = BuildLut(gammaMode);
        calibNote = note;
        Log("시험판: " + note + " → 뒤집기 " + flip + ", 색 보정 " + GammaName(gammaMode) +
            ", 색 공간 " + QualitySettings.activeColorSpace + ", graphicsUVStartsAtTop " + SystemInfo.graphicsUVStartsAtTop +
            ", API " + SystemInfo.graphicsDeviceType);
    }

    static string GammaName(int g) => g == 1 ? "선형→sRGB" : g == 2 ? "sRGB→선형" : "그대로";

    GameObject BuildTestCard()
    {
        var go = new GameObject("DemoRec 시험판");
        DontDestroyOnLoad(go);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 32767;
        void Box(string n, Vector2 min, Vector2 max, Color c)
        {
            var b = new GameObject(n, typeof(RectTransform));
            b.transform.SetParent(go.transform, false);
            var rt = (RectTransform)b.transform;
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var img = b.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
        }
        Box("바탕", Vector2.zero, Vector2.one, Color.black);
        Box("위 빨강", new Vector2(0f, 0.85f), Vector2.one, Color.red);
        Box("아래 파랑", Vector2.zero, new Vector2(1f, 0.15f), Color.blue);
        Box("회색 0.5", new Vector2(0.35f, 0.35f), new Vector2(0.65f, 0.65f), new Color(0.5f, 0.5f, 0.5f, 1f));
        return go;
    }

    // data: 읽어 온 RGBA 배열(행 0이 배열 맨 앞). reference: 같은 프레임의 Texture2D(행 0 = 화면 아래).
    // EncodeArrayToJPG는 Texture2D와 같이 행 0을 아래로 본다. 그래서 "빨간 띠(화면 위)가 배열 끝쪽"이면 그대로, 앞쪽이면 뒤집는다.
    string Analyze(byte[] data, int w, int h, Texture2D reference)
    {
        var sb = new StringBuilder();
        Color32 Px(int x, int y)
        {
            int i = (y * w + x) * 4;
            return new Color32(data[i], data[i + 1], data[i + 2], 255);
        }
        Color32 rowLow = Px(w / 2, Mathf.Max(0, h / 20));          // 배열 앞쪽
        Color32 rowHigh = Px(w / 2, Mathf.Min(h - 1, h - 1 - h / 20)); // 배열 끝쪽
        Color32 mid = Px(w / 2, h / 2);
        bool redHigh = rowHigh.r > 150 && rowHigh.b < 100 && rowLow.b > 150 && rowLow.r < 100;
        bool redLow = rowLow.r > 150 && rowLow.b < 100 && rowHigh.b > 150 && rowHigh.r < 100;
        sb.Append("배열 앞 ").Append(Fmt(rowLow)).Append(", 끝 ").Append(Fmt(rowHigh)).Append(", 가운데 ").Append(Fmt(mid));
        if (redHigh) flip = false;
        else if (redLow) flip = true;
        else sb.Append(" (빨강·파랑 띠를 못 찾아 뒤집기는 추정값)");

        // 기준(화면에 보이는 값). Texture2D가 있으면 그 가운데 값, 없으면 sRGB 0.5 = 128(UI 색은 sRGB 값으로 들어간다).
        int target = 128;
        if (reference != null)
        {
            try
            {
                var c = reference.GetPixel(reference.width / 2, reference.height / 2);
                target = Mathf.RoundToInt(c.r * 255f);
                var top = reference.GetPixel(reference.width / 2, reference.height - 1 - reference.height / 20);
                sb.Append(", 기준 Texture2D ").Append(reference.width).Append('x').Append(reference.height)
                  .Append(" 가운데 ").Append(target).Append(" 위쪽 ").Append(top.r > 0.6f && top.b < 0.4f ? "빨강" : "빨강 아님");
            }
            catch (Exception e) { sb.Append(", 기준 읽기 실패 ").Append(e.Message); }
        }
        int v = mid.g;
        int none = Mathf.Abs(v - target);
        int enc = Mathf.Abs(Mathf.RoundToInt(LinearToSrgb(v / 255f) * 255f) - target);
        int dec = Mathf.Abs(Mathf.RoundToInt(SrgbToLinear(v / 255f) * 255f) - target);
        if (none <= enc && none <= dec) gammaMode = 0;
        else if (enc < dec) gammaMode = 1;
        else gammaMode = 2;
        sb.Append(", 회색 ").Append(v).Append(" 대 기준 ").Append(target);
        return sb.ToString();
    }

    static string Fmt(Color32 c) => "(" + c.r + "," + c.g + "," + c.b + ")";

    static float LinearToSrgb(float x)
    {
        x = Mathf.Clamp01(x);
        return x <= 0.0031308f ? 12.92f * x : 1.055f * Mathf.Pow(x, 1f / 2.4f) - 0.055f;
    }

    static float SrgbToLinear(float x)
    {
        x = Mathf.Clamp01(x);
        return x <= 0.04045f ? x / 12.92f : Mathf.Pow((x + 0.055f) / 1.055f, 2.4f);
    }

    static byte[] BuildLut(int mode)
    {
        if (mode == 0) return null;
        var t = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            float x = i / 255f;
            float y = mode == 1 ? LinearToSrgb(x) : SrgbToLinear(x);
            t[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(y * 255f), 0, 255);
        }
        return t;
    }

    // ---------- 소리 ----------
    void StartAudio()
    {
        int sr = AudioSettings.outputSampleRate;
        sink = new DemoAudioSink(Path.Combine(folder, "audio.wav"), sr, baseTs);
        if (!sink.Start(out string why))
        {
            audioNote = "audio.wav 열기 실패: " + why;
            Log(audioNote);
            sink = null;
            return;
        }
        AttachTap();
        AudioSettings.GetDSPBufferSize(out int len, out int num);
        Log("소리 " + sr + "Hz, DSP 버퍼 " + len + "x" + num + ", 듣는 곳 " + (tap != null ? tap.name : "없음"));
    }

    // 켜진 AudioListener에 받개를 붙인다. 듣는 곳이 바뀌면 옮긴다.
    void AttachTap()
    {
        if (sink == null) return;
        AudioListener active = null;
        foreach (var l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
            if (l != null && l.isActiveAndEnabled) { active = l; break; }
        if (active == null)
        {
            if (tap != null) Log("켜진 AudioListener가 없다(소리 끊김은 무음으로 메운다)");
            DetachTap();
            return;
        }
        if (tap != null && tap.gameObject == active.gameObject) return;
        DetachTap();
        tap = active.GetComponent<DemoAudioTap>();
        if (tap == null) tap = active.gameObject.AddComponent<DemoAudioTap>();
        tap.hideFlags = HideFlags.DontSave;
        tap.Sink = sink;
        Log("소리 받개를 " + active.name + "에 붙임");
    }

    void DetachTap()
    {
        if (tap == null) return;
        tap.Sink = null;
        Destroy(tap);
        tap = null;
    }

    // ---------- 끝내기 ----------
    // 여러 번 불러도 한 번만 한다. 남은 읽기와 인코딩을 기다린 뒤 파일을 닫고 meta.json·DONE을 쓴다.
    public void StopNow(string reason)
    {
        if (finalized) return;
        finalized = true;
        stopReason = reason ?? "";
        bool wasRecording = recording;
        recording = false;
        var sw = Stopwatch.StartNew();
        try
        {
            if (wasRecording)
            {
                try { AsyncGPUReadback.WaitAllRequests(); } catch (Exception e) { Log("읽기 기다림 실패: " + e.Message); }
                Collect(true);
            }
            StopWorkers();
            try { csv?.Flush(); csv?.Dispose(); } catch (Exception e) { Log("csv 닫기 실패: " + e.Message); }
            csv = null;

            double audioCallback = double.NaN;
            long audioFrames = 0;
            int audioRate = AudioSettings.outputSampleRate;
            int srcCh = 0;
            long padded = 0, overflow = 0;
            if (sink != null)
            {
                DetachTap();
                audioCallback = sink.FirstSampleCallbackSec();
                string err = sink.Close();
                if (!string.IsNullOrEmpty(err)) audioNote += " 쓰기 오류: " + err;
                audioFrames = sink.FramesWritten;
                audioRate = sink.SampleRate;
                srcCh = sink.SourceChannels;
                padded = sink.PaddedFrames;
                overflow = sink.OverflowFrames;
                sink = null;
            }
            AudioSettings.GetDSPBufferSize(out int len, out int num);
            double latency = audioRate > 0 ? (double)len * num / audioRate : 0.0;
            double audioStart = double.IsNaN(audioCallback) ? double.NaN : audioCallback + latency;
            double offset = double.IsNaN(audioStart) || firstFrameTime < 0f ? 0.0 : audioStart - firstFrameTime;

            WriteMeta(audioRate, srcCh, audioFrames, audioStart, offset, latency, padded, overflow);
            File.WriteAllText(Path.Combine(folder, "DONE"), stopReason + "\n", Encoding.UTF8);
            Log("끝(" + stopReason + "). 프레임 " + frameIndex + "장, 건너뜀 " + dropped + ", 쓰기 실패 " + failed +
                ", 소리 " + (audioRate > 0 ? (audioFrames / (double)audioRate).ToString("0.0") : "0") + "초, 정리 " +
                sw.ElapsedMilliseconds + "ms. 폴더 " + folder);
        }
        catch (Exception e)
        {
            Log("끝내기 예외: " + e.Message);
            Debug.LogException(e);
        }
        finally
        {
            ReleaseTargets();
        }
    }

    void StopWorkers()
    {
        if (workers == null) return;
        lock (jobGate)
        {
            workersStop = true;
            Monitor.PulseAll(jobGate);
        }
        foreach (var t in workers)
        {
            try
            {
                if (!t.Join(30000)) Log("인코딩 스레드가 30초 안에 끝나지 않음");
            }
            catch (Exception e) { Log("스레드 기다림 실패: " + e.Message); }
        }
        workers = null;
        if (!string.IsNullOrEmpty(lastWorkerError)) Log("마지막 인코딩 오류: " + lastWorkerError);
    }

    void ReleaseTargets()
    {
        void Kill(RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            Destroy(rt);
        }
        if (rts != null) foreach (var rt in rts) Kill(rt);
        rts = null;
        if (retired != null) foreach (var rt in retired) Kill(rt);
        retired?.Clear();
    }

    void WriteMeta(int rate, int srcCh, long audioFrames, double audioStart, double offset, double latency, long padded, long overflow)
    {
        var ci = CultureInfo.InvariantCulture;
        string F(double v) => double.IsNaN(v) || double.IsInfinity(v) ? "null" : v.ToString("0.0000", ci);
        float dur = firstFrameTime >= 0f ? lastFrameTime - firstFrameTime + interval : 0f;
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append("  \"width\": ").Append(width).Append(",\n");
        sb.Append("  \"height\": ").Append(height).Append(",\n");
        sb.Append("  \"requested\": \"").Append(TargetW).Append('x').Append(TargetH).Append("\",\n");
        sb.Append("  \"game_view_fixed\": ").Append(gameViewOk ? "true" : "false").Append(",\n");
        sb.Append("  \"game_view_note\": ").Append(Json(gameViewNote)).Append(",\n");
        sb.Append("  \"frames\": ").Append(frameIndex).Append(",\n");
        sb.Append("  \"frames_written\": ").Append(written).Append(",\n");
        sb.Append("  \"frames_failed\": ").Append(failed).Append(",\n");
        sb.Append("  \"frames_dropped\": ").Append(dropped).Append(",\n");
        sb.Append("  \"size_changes\": ").Append(sizeChanges).Append(",\n");
        sb.Append("  \"capture_fps_cap\": ").Append(F(1.0 / interval)).Append(",\n");
        sb.Append("  \"first_frame_time\": ").Append(F(firstFrameTime < 0f ? double.NaN : firstFrameTime)).Append(",\n");
        sb.Append("  \"last_frame_time\": ").Append(F(firstFrameTime < 0f ? double.NaN : lastFrameTime)).Append(",\n");
        sb.Append("  \"duration_sec\": ").Append(F(dur)).Append(",\n");
        sb.Append("  \"average_fps\": ").Append(F(dur > 0f ? frameIndex / dur : 0.0)).Append(",\n");
        sb.Append("  \"jpg_quality\": ").Append(quality).Append(",\n");
        sb.Append("  \"flip\": ").Append(flip ? "true" : "false").Append(",\n");
        sb.Append("  \"gamma\": ").Append(Json(GammaName(gammaMode))).Append(",\n");
        sb.Append("  \"calibration\": ").Append(Json(calibNote)).Append(",\n");
        sb.Append("  \"color_space\": ").Append(Json(QualitySettings.activeColorSpace.ToString())).Append(",\n");
        sb.Append("  \"graphics_api\": ").Append(Json(SystemInfo.graphicsDeviceType.ToString())).Append(",\n");
        sb.Append("  \"sample_rate\": ").Append(rate).Append(",\n");
        sb.Append("  \"channels\": 2,\n");
        sb.Append("  \"source_channels\": ").Append(srcCh).Append(",\n");
        sb.Append("  \"audio_frames\": ").Append(audioFrames).Append(",\n");
        sb.Append("  \"audio_duration_sec\": ").Append(F(rate > 0 ? audioFrames / (double)rate : 0.0)).Append(",\n");
        sb.Append("  \"audio_padded_sec\": ").Append(F(rate > 0 ? padded / (double)rate : 0.0)).Append(",\n");
        sb.Append("  \"audio_overflow_frames\": ").Append(overflow).Append(",\n");
        sb.Append("  \"audio_latency_est_sec\": ").Append(F(latency)).Append(",\n");
        sb.Append("  \"audio_start_time\": ").Append(F(audioStart)).Append(",\n");
        sb.Append("  \"audio_offset_sec\": ").Append(F(offset)).Append(",\n");
        sb.Append("  \"audio_note\": ").Append(Json(audioNote)).Append(",\n");
        sb.Append("  \"stop_reason\": ").Append(Json(stopReason)).Append(",\n");
        sb.Append("  \"unity\": ").Append(Json(Application.unityVersion)).Append('\n');
        sb.Append("}\n");
        File.WriteAllText(Path.Combine(folder, "meta.json"), sb.ToString(), new UTF8Encoding(false));
    }

    static string Json(string s)
    {
        if (s == null) return "null";
        var sb = new StringBuilder("\"");
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }

    void Log(string msg)
    {
        string line = "[DemoRec] " + msg;
        Debug.Log(line);
        if (string.IsNullOrEmpty(logPath)) return;
        try { File.AppendAllText(logPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + "\n", Encoding.UTF8); }
        catch (Exception) { }
    }
}
#endif
