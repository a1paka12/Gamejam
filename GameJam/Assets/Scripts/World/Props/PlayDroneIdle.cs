using UnityEngine;

// 개발자 방 창구 안의 심사 드론. PlaySceneBuilder가 팀원 드론(Drone_LODs)을 창 안쪽으로 옮기고 단다.
// 떠 있는 숨쉬기: 위아래 ±Bob(기본 3cm, Period초 한 번), 렌즈가 아주 느리게 좌우 ±Sway도(SwayPeriod초 한 번).
//
// 오프닝 모습(GameFlow.InOpening 동안, 끝난 뒤 HoldAfter초 더): 창구 밖에서 부스 안을 들여다보는 장면.
//  - Lights(드론을 비추는 등)를 LightFade초에 걸쳐 켠다.
//  - HideInOpening(창의 뿌연 유리 판·블라인드 살)을 숨긴다.
//  - RoomLights(방 안 팀원 조명, 씬 생성 때 0.15배로 낮춘 것)를 RoomBoost배로 되돌린다.
// 오프닝이 끝나면 검은 판이 다 덮을 때(WorldBridge.OpeningOutSeconds 0.4초)까지 HoldAfter만큼 기다렸다가 뉴스용(어두운 방,
// 가린 창)으로 한 번에 바꾼다. 그래서 바뀌는 순간은 보이지 않고, 뉴스 고리(NewsEnter)가 검은 채로 방을 이어 받는다.
// GameFlow가 없으면 뉴스용 그대로 둔다. 시간은 Time.unscaled 기준.
public class PlayDroneIdle : MonoBehaviour
{
    public float Bob = 0.03f;
    public float Period = 4.2f;
    public float Sway = 2f;
    public float SwayPeriod = 11f;

    [Header("오프닝 모습")]
    public Light[] Lights;
    public float LightFade = 0.5f;
    public Renderer[] HideInOpening;
    public Light[] RoomLights;
    public float RoomBoost = 1f;
    public float HoldAfter = 0.45f;

    Vector3 basePos;
    Quaternion baseRot;
    float[] baseIntensity, roomBase;
    float level = -1f;
    float seed;
    bool look;          // 지금 오프닝 모습인가
    bool lookApplied;   // 창·방 조명에 마지막으로 적용한 값
    bool hasApplied;
    float lastOpening = -100f;

    void Awake()
    {
        basePos = transform.localPosition;
        baseRot = transform.localRotation;
        seed = Random.Range(0f, 10f);
        baseIntensity = Capture(Lights);
        roomBase = Capture(RoomLights);
    }

    static float[] Capture(Light[] ls)
    {
        int n = ls != null ? ls.Length : 0;
        var a = new float[n];
        for (int i = 0; i < n; i++) a[i] = ls[i] != null ? ls[i].intensity : 0f;
        return a;
    }

    void OnDisable()
    {
        transform.localPosition = basePos;
        transform.localRotation = baseRot;
        ApplyLook(false);
    }

    void Update()
    {
        float now = Time.unscaledTime;
        float t = now + seed;
        float up = Bob * Mathf.Sin(t * Mathf.PI * 2f / Mathf.Max(0.5f, Period));
        float yaw = Sway * Mathf.Sin(t * Mathf.PI * 2f / Mathf.Max(0.5f, SwayPeriod));
        transform.localPosition = basePos + Vector3.up * up;
        transform.localRotation = Quaternion.AngleAxis(yaw, Vector3.up) * baseRot;

        var gf = GameFlow.Instance;
        if (gf != null && gf.InOpening) lastOpening = now;
        look = gf != null && now - lastOpening <= HoldAfter;
        ApplyLook(look);

        if (Lights == null || baseIntensity == null || baseIntensity.Length != Lights.Length) return;
        float want = look ? 1f : 0f;
        if (level < 0f) level = want;
        level = Mathf.MoveTowards(level, want, Time.unscaledDeltaTime / Mathf.Max(0.05f, LightFade));
        if (!look) level = 0f; // 검은 판 뒤에서 한 번에 끈다
        for (int i = 0; i < Lights.Length; i++)
        {
            if (Lights[i] == null) continue;
            Lights[i].intensity = baseIntensity[i] * level;
            bool on = level > 0.001f;
            if (Lights[i].enabled != on) Lights[i].enabled = on;
        }
    }

    // 창 가림과 방 안 조명을 오프닝 모습(true) 또는 뉴스용(false)으로.
    void ApplyLook(bool on)
    {
        if (hasApplied && lookApplied == on) return;
        hasApplied = true;
        lookApplied = on;
        if (HideInOpening != null)
            foreach (var r in HideInOpening) if (r != null) r.enabled = !on;
        if (RoomLights != null && roomBase != null && roomBase.Length == RoomLights.Length)
            for (int i = 0; i < RoomLights.Length; i++)
                if (RoomLights[i] != null) RoomLights[i].intensity = roomBase[i] * (on ? RoomBoost : 1f);
    }
}
