using System;
using UnityEngine;

// 소리 담당. 음원 파일 없이 코드로 파형을 만들어 낸다.
// GameFlow 오브젝트에 AddComponent<AudioDirector>() 하면 GameFlow.Instance의 공개 이벤트만 듣는다.
// 심사관 대사 소리는 GameFlow.Say에서 LineStarted / CharTyped를 불러 줘야 난다(없어도 나머지 소리는 난다).
public class AudioDirector : MonoBehaviour
{
    // 대사가 화면에 찍히기 시작할 때 / 한 글자 찍힐 때 부른다. GameFlow.UI.cs의 Say에서 부르는 자리.
    public static Action<string> LineStarted;
    public static Action CharTyped;

    [Header("전체")]
    [Range(0f, 1f)] public float masterVolume = 0.6f;

    [Header("심사관 대사")]
    public bool lineBlipOn = true;
    [Range(0f, 1f)] public float lineBlipVolume = 0.22f;
    public bool charTickOn = false;
    [Range(0f, 1f)] public float charTickVolume = 0.05f;

    [Header("기록·정정")]
    public bool recordToneOn = true;
    [Range(0f, 1f)] public float recordToneVolume = 0.28f;

    [Header("배경 웅웅거림")]
    public bool ambientOn = true;
    [Range(0f, 1f)] public float ambientVolume = 0.10f;
    [Range(0f, 1f)] public float ambientServerRoomVolume = 0.18f; // 과제 12~14
    public float ambientFadeOutSec = 1f;                          // 판정 화면

    [Header("딸깍")]
    public bool clickOn = true;
    [Range(0f, 1f)] public float clickVolume = 0.18f;

    const int Rate = 44100;

    static AudioClip blipClip, tickClip, recordClip, correctClip, clickClip, ambientClip;

    AudioSource sfx, ambient;
    AudioListener ownListener;
    GameFlow flow;
    float ambientLevel;   // 0~1, 지금 값
    float ambientTarget;  // 0~1, 목표 값(볼륨 필드 기준)
    float ambientRate;    // 초당 변화량
    bool serverRoom;
    float listenerCheckAt;

    void Awake()
    {
        BuildClips();

        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f;

        ambient = gameObject.AddComponent<AudioSource>();
        ambient.playOnAwake = false;
        ambient.loop = true;
        ambient.spatialBlend = 0f;
        ambient.clip = ambientClip;
        ambient.volume = 0f;
    }

    void OnEnable()
    {
        LineStarted += OnLineStarted;
        CharTyped += OnCharTyped;
    }

    void OnDisable()
    {
        LineStarted -= OnLineStarted;
        CharTyped -= OnCharTyped;
        Unhook();
    }

    void Start()
    {
        EnsureListener();
        ambientTarget = 1f;
        ambientRate = 1f / 1.5f; // 시작할 때 1.5초에 걸쳐 올라온다
        ambient.Play();
    }

    void Update()
    {
        if (flow == null && GameFlow.Instance != null) Hook(GameFlow.Instance);

        if (Time.unscaledTime >= listenerCheckAt)
        {
            listenerCheckAt = Time.unscaledTime + 2f;
            EnsureListener();
        }

        ambientLevel = Mathf.MoveTowards(ambientLevel, ambientTarget, ambientRate * Time.unscaledDeltaTime);
        float baseVol = serverRoom ? ambientServerRoomVolume : ambientVolume;
        ambient.volume = ambientOn ? masterVolume * baseVol * ambientLevel : 0f;
    }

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
        serverRoom = n >= 12 && n <= 14;
        // 판정 뒤 다시 시작했을 때 배경을 되살린다.
        if (ambientTarget < 1f)
        {
            ambientTarget = 1f;
            ambientRate = 1f / 1.5f;
        }
    }

    void OnTaskEnded(int n) { }

    void OnScreenReady(int id)
    {
        if (id != GameFlow.VerdictScreenId) return;
        serverRoom = false;
        ambientTarget = 0f;
        ambientRate = 1f / Mathf.Max(0.05f, ambientFadeOutSec);
    }

    void OnActionReceived(int task, string actionId)
    {
        if (clickOn) Play(clickClip, clickVolume, UnityEngine.Random.Range(0.96f, 1.04f));
    }

    // ---------- 공개 진입점(메인이 직접 불러도 된다) ----------
    public void OnLineStarted(string line)
    {
        if (string.IsNullOrEmpty(line)) return;
        if (recordToneOn && line.Contains("정정")) { Play(correctClip, recordToneVolume); return; }
        if (recordToneOn && line.Contains("기록했")) { Play(recordClip, recordToneVolume); return; }
        if (lineBlipOn) Play(blipClip, lineBlipVolume);
    }

    public void OnCharTyped()
    {
        if (charTickOn) Play(tickClip, charTickVolume, UnityEngine.Random.Range(0.95f, 1.05f));
    }

    void Play(AudioClip clip, float vol, float pitch = 1f)
    {
        if (clip == null || sfx == null) return;
        sfx.pitch = pitch;
        sfx.PlayOneShot(clip, masterVolume * vol);
    }

    // 씬에 AudioListener가 없으면 하나 둔다. 나중에 다른 게 생기면 내 것을 지운다.
    void EnsureListener()
    {
        var all = FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
        int others = 0;
        foreach (var l in all) if (l != ownListener && l.enabled) others++;
        if (others == 0 && ownListener == null) ownListener = gameObject.AddComponent<AudioListener>();
        else if (others > 0 && ownListener != null) { Destroy(ownListener); ownListener = null; }
    }

    // ---------- 파형 만들기(한 번만) ----------
    static void BuildClips()
    {
        if (blipClip != null) return;
        blipClip = Make("ad_blip", 0.075f, (t, i) => Mathf.Sin(2f * Mathf.PI * 1320f * t) * Mathf.Exp(-t * 55f));
        tickClip = Make("ad_tick", 0.012f, (t, i) => Mathf.Sin(2f * Mathf.PI * 3000f * t) * Mathf.Exp(-t * 400f));
        recordClip = Make("ad_record", 0.22f, (t, i) => Tone(t, 330f, 14f));
        correctClip = Make("ad_correct", 0.42f, (t, i) =>
            Tone(t, 330f, 14f) + (t >= 0.2f ? Tone(t - 0.2f, 294f, 14f) : 0f));
        var rng = new System.Random(7);
        clickClip = Make("ad_click", 0.025f, (t, i) =>
            ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 300f) * 0.6f
            + Mathf.Sin(2f * Mathf.PI * 1800f * t) * Mathf.Exp(-t * 250f) * 0.5f);
        ambientClip = MakeAmbient();
    }

    // 사인파 + 약한 2배음, 빠른 감쇠. 낮고 건조한 단음.
    static float Tone(float t, float f, float decay) =>
        (Mathf.Sin(2f * Mathf.PI * f * t) + 0.25f * Mathf.Sin(4f * Mathf.PI * f * t)) * Mathf.Exp(-t * decay) * 0.8f;

    static AudioClip Make(string name, float sec, Func<float, int, float> gen)
    {
        int n = Mathf.Max(8, Mathf.RoundToInt(sec * Rate));
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = gen((float)i / Rate, i);
        ApplyEdgeFade(data, 0.002f, 0.004f);
        var clip = AudioClip.Create(name, n, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // 시작·끝 짧은 페이드로 딸깍 소음을 막는다.
    static void ApplyEdgeFade(float[] d, float inSec, float outSec)
    {
        int fi = Mathf.Min(d.Length / 2, Mathf.Max(1, Mathf.RoundToInt(inSec * Rate)));
        int fo = Mathf.Min(d.Length / 2, Mathf.Max(1, Mathf.RoundToInt(outSec * Rate)));
        for (int i = 0; i < fi; i++) d[i] *= (float)i / fi;
        for (int i = 0; i < fo; i++) d[d.Length - 1 - i] *= (float)i / fo;
    }

    // 4초 고리: 저역 통과 잡음 + 50Hz 험(정수 주기라 이음매가 없다). 잡음은 끝을 앞에 겹쳐 잇는다.
    static AudioClip MakeAmbient()
    {
        const float sec = 4f;
        int n = Mathf.RoundToInt(sec * Rate);     // 50Hz × 4초 = 200주기, 정수
        int xf = Rate / 2;                        // 0.5초 겹침
        var rng = new System.Random(11);
        var noise = new float[n + xf];
        float lp1 = 0f, lp2 = 0f;
        const float a = 0.02f;                    // 한 극 저역 통과 두 번(약 140Hz 아래)
        for (int i = 0; i < noise.Length; i++)
        {
            float w = (float)rng.NextDouble() * 2f - 1f;
            lp1 += a * (w - lp1);
            lp2 += a * (lp1 - lp2);
            noise[i] = lp2;
        }
        // 꼬리(n..n+xf)를 머리(0..xf)에 등전력으로 겹친다.
        for (int i = 0; i < xf; i++)
        {
            float k = (float)i / xf;
            noise[i] = noise[i] * Mathf.Sqrt(k) + noise[n + i] * Mathf.Sqrt(1f - k);
        }
        float peak = 1e-6f;
        for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(noise[i]));

        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float hum = 0.5f * Mathf.Sin(2f * Mathf.PI * 50f * t)
                      + 0.2f * Mathf.Sin(2f * Mathf.PI * 100f * t)
                      + 0.08f * Mathf.Sin(2f * Mathf.PI * 150f * t);
            data[i] = (noise[i] / peak) * 0.55f + hum * 0.45f;
        }
        var clip = AudioClip.Create("ad_ambient", n, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
