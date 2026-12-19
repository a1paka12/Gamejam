using UnityEngine;

// 문 옆 작은 표시등. 문이 닫혀 있으면 어두운 붉은 점, 열리면 밝은 흰빛으로 서서히 바뀐다(지수 감속).
// 열림은 WorldDoor.IsOpen으로 읽고, Door가 없으면 Watch가 처음 자리에서 움직인 거리로 판단한다.
// 새 판에서 문이 닫히면 같은 방식으로 다시 붉어진다. Time.unscaledDeltaTime 기준.
public class PlayDoorLamp : MonoBehaviour
{
    public WorldDoor Door;
    public Transform Watch;
    public float MovedThreshold = 0.05f;

    public Renderer Lens;
    public Light Glow;
    public float GlowIntensity = 0.45f;

    public Color ClosedBase = new Color(0.16f, 0.03f, 0.025f);
    public Color ClosedEmission = new Color(0.5f, 0.07f, 0.05f);
    public Color OpenBase = new Color(0.85f, 0.88f, 0.9f);
    public Color OpenEmission = new Color(2.2f, 2.3f, 2.4f);
    public float Rate = 4f;

    [SerializeField, HideInInspector] float level;
    [SerializeField, HideInInspector] Vector3 watchRest;
    [SerializeField, HideInInspector] bool hasRest;

    void Awake()
    {
        if (Watch == null && Door != null) Watch = Door.transform;
        if (Watch != null && !hasRest) { watchRest = Watch.position; hasRest = true; }
        level = IsOpen() ? 1f : 0f;
    }

    void OnEnable() { Apply(); }

    bool IsOpen()
    {
        if (Door != null) return Door.IsOpen;
        return hasRest && Watch != null && (Watch.position - watchRest).sqrMagnitude > MovedThreshold * MovedThreshold;
    }

    void Update()
    {
        float before = level;
        level = PropGlow.Approach(level, IsOpen() ? 1f : 0f, Rate, Time.unscaledDeltaTime);
        if (Mathf.Abs(level - before) > 0.001f) Apply();
    }

    void Apply()
    {
        if (Lens != null) PropGlow.Set(Lens, Color.Lerp(ClosedBase, OpenBase, level), Color.Lerp(ClosedEmission, OpenEmission, level));
        if (Glow != null)
        {
            Glow.color = Color.Lerp(new Color(1f, 0.25f, 0.2f), new Color(0.92f, 0.95f, 1f), level);
            Glow.intensity = Mathf.Lerp(0.04f, GlowIntensity, level);
        }
    }
}
