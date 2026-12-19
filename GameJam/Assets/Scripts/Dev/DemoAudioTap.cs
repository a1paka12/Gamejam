#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using UnityEngine;

// 데모 녹화용 소리 받기. AudioListener가 붙은 오브젝트에 DemoRecorder가 붙인다.
// AudioListener 오브젝트의 OnAudioFilterRead는 전체 믹스를 받는다. 받은 값은 건드리지 않고 복사만 한다(소리는 그대로 난다).
// 주의: 이 함수는 오디오 스레드에서 불린다. Unity API를 부르지 않는다.
public class DemoAudioTap : MonoBehaviour
{
    [NonSerialized] public DemoAudioSink Sink;

    void OnAudioFilterRead(float[] data, int channels)
    {
        var s = Sink;
        if (s != null) s.Push(data, channels);
    }
}

// 오디오 스레드 → 고리 버퍼 → 쓰기 스레드 → 16bit 스테레오 WAV.
// 시각은 녹화 시작(DemoRecorder.t0)과 같은 기준의 Stopwatch 초로 잰다.
public sealed class DemoAudioSink
{
    public int SampleRate { get; }
    public int SourceChannels { get; private set; }
    public long FramesWritten => Interlocked.Read(ref framesTotal);
    public long PaddedFrames => Interlocked.Read(ref padded);
    public long OverflowFrames => Interlocked.Read(ref overflow);
    public int Callbacks => callbacks;

    readonly object gate = new object();
    readonly float[] ring;          // L,R 교대
    int head, count;
    long framesTotal, padded, overflow;
    int callbacks;
    readonly double[] starts = new double[512]; // 콜백마다 (지금 시각 - 지금까지 받은 길이). 첫 512개의 가운데 값이 소리 0번 표본의 시각이다
    int startCount;
    double baseline = double.NaN;

    readonly long baseTs;
    readonly string path;
    FileStream fs;
    Thread writer;
    volatile bool stopping;
    long dataBytes;
    string error;

    // 콜백이 이만큼 넘게 끊기면(듣는 오브젝트가 꺼졌다 켜짐 등) 끊긴 만큼 무음을 넣어 영상과 맞춘다.
    const double GapPadSec = 0.15;

    public DemoAudioSink(string path, int sampleRate, long baseTimestamp)
    {
        this.path = path;
        SampleRate = Mathf.Max(8000, sampleRate);
        baseTs = baseTimestamp;
        ring = new float[SampleRate * 2 * 10]; // 10초
    }

    double NowSec() => (Stopwatch.GetTimestamp() - baseTs) / (double)Stopwatch.Frequency;

    public bool Start(out string why)
    {
        try
        {
            fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16);
            WriteHeader(0);
            writer = new Thread(WriterLoop) { IsBackground = true, Name = "DemoRec audio" };
            writer.Start();
            why = "";
            return true;
        }
        catch (Exception e)
        {
            why = e.Message;
            try { fs?.Dispose(); } catch { }
            fs = null;
            return false;
        }
    }

    // 오디오 스레드.
    public void Push(float[] data, int channels)
    {
        if (stopping || data == null || channels <= 0) return;
        double now = NowSec();
        int frames = data.Length / channels;
        lock (gate)
        {
            SourceChannels = channels;
            callbacks++;
            if (startCount < starts.Length) starts[startCount++] = now - (double)framesTotal / SampleRate;
            else if (double.IsNaN(baseline)) baseline = Median(starts, startCount);

            // 끊김 메우기(기준이 정해진 뒤에만)
            if (!double.IsNaN(baseline))
            {
                long expect = (long)((now - baseline) * SampleRate);
                long gap = expect - framesTotal;
                if (gap > (long)(GapPadSec * SampleRate))
                {
                    for (long i = 0; i < gap; i++) Put(0f, 0f);
                    framesTotal += gap;
                    padded += gap;
                }
            }

            for (int f = 0; f < frames; f++)
            {
                int i = f * channels;
                float l = data[i];
                float r = channels > 1 ? data[i + 1] : l;
                Put(l, r);
            }
            framesTotal += frames;
        }
    }

    void Put(float l, float r)
    {
        if (count + 2 > ring.Length)
        {
            // 가득 참: 가장 오래된 것을 버린다(쓰기 스레드가 멈춘 경우뿐)
            head = (head + 2) % ring.Length;
            count -= 2;
            overflow++;
        }
        int tail = (head + count) % ring.Length;
        ring[tail] = l;
        ring[(tail + 1) % ring.Length] = r;
        count += 2;
    }

    void WriterLoop()
    {
        var buf = new float[SampleRate]; // 0.5초 분량(스테레오)
        var bytes = new byte[buf.Length * 2];
        while (true)
        {
            int n;
            lock (gate)
            {
                n = Mathf.Min(count, buf.Length);
                for (int i = 0; i < n; i++) buf[i] = ring[(head + i) % ring.Length];
                head = (head + n) % ring.Length;
                count -= n;
            }
            if (n > 0) WriteSamples(buf, n, bytes);
            else if (stopping) break;
            else Thread.Sleep(20);
        }
    }

    void WriteSamples(float[] buf, int n, byte[] bytes)
    {
        if (fs == null) return;
        for (int i = 0; i < n; i++)
        {
            float v = buf[i];
            if (v > 1f) v = 1f; else if (v < -1f) v = -1f;
            short s = (short)Mathf.RoundToInt(v * 32767f);
            bytes[i * 2] = (byte)(s & 0xff);
            bytes[i * 2 + 1] = (byte)((s >> 8) & 0xff);
        }
        try
        {
            fs.Write(bytes, 0, n * 2);
            dataBytes += n * 2;
        }
        catch (Exception e) { error = e.Message; }
    }

    // 소리 0번 표본이 (녹화 시작 기준) 언제 불렸는가. 콜백이 아직 없으면 NaN.
    public double FirstSampleCallbackSec()
    {
        lock (gate)
        {
            if (!double.IsNaN(baseline)) return baseline;
            return startCount > 0 ? Median(starts, startCount) : double.NaN;
        }
    }

    public string Close()
    {
        stopping = true;
        try { writer?.Join(5000); } catch { }
        try
        {
            if (fs != null)
            {
                fs.Flush();
                fs.Seek(0, SeekOrigin.Begin);
                WriteHeader(dataBytes);
                fs.Dispose();
            }
        }
        catch (Exception e) { error = e.Message; }
        fs = null;
        return error ?? "";
    }

    void WriteHeader(long data)
    {
        const int ch = 2, bits = 16;
        int byteRate = SampleRate * ch * bits / 8;
        uint riff = (uint)Math.Min(uint.MaxValue, 36 + data);
        uint dataLen = (uint)Math.Min(uint.MaxValue, data);
        using (var ms = new MemoryStream(44))
        using (var w = new BinaryWriter(ms))
        {
            w.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
            w.Write(riff);
            w.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E' });
            w.Write(new[] { (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
            w.Write(16);
            w.Write((short)1);
            w.Write((short)ch);
            w.Write(SampleRate);
            w.Write(byteRate);
            w.Write((short)(ch * bits / 8));
            w.Write((short)bits);
            w.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
            w.Write(dataLen);
            w.Flush();
            fs.Write(ms.GetBuffer(), 0, (int)ms.Length);
        }
    }

    static double Median(double[] a, int n)
    {
        if (n <= 0) return double.NaN;
        var c = new double[n];
        Array.Copy(a, c, n);
        Array.Sort(c);
        return c[n / 2];
    }
}
#endif
