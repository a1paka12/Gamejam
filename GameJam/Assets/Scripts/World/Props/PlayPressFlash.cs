using System.Collections;
using UnityEngine;

// 같은 오브젝트의 Clickable이 눌리면 받침 표시등을 잠깐 밝히고, PushTarget(팀원 버튼 모델)을 살짝 눌렀다 놓는다.
// 판정에는 관여하지 않는다. PushTarget은 실행 중에만 움직이고 끝나면 제자리로 돌린다.
// 눌림은 빠르게 감속하며 들어가고, 풀림은 지수로 서서히 돌아온다(Time.unscaledDeltaTime 기준).
[RequireComponent(typeof(Clickable))]
public class PlayPressFlash : MonoBehaviour
{
    public Renderer Lamp;
    public Material LampOff;
    public Material LampOn;
    public Light Glow;
    public float GlowIntensity = 1.0f;

    // 눌릴 때 움직일 모델(비면 안 움직인다)과 월드 기준 거리.
    public Transform PushTarget;
    public Vector3 PushWorld = new Vector3(0f, -0.012f, 0f);

    public float PressSeconds = 0.07f;
    // 풀릴 때 빠르기(클수록 빨리 돌아온다).
    public float ReleaseRate = 7f;

    Clickable self;
    [SerializeField, HideInInspector] Vector3 rest;
    [SerializeField, HideInInspector] bool hasRest;
    Coroutine routine;
    Color offBase, offEmit, onBase, onEmit;

    void Awake()
    {
        if (PushTarget != null) { rest = PushTarget.position; hasRest = true; }
    }

    // 플레이 중 다시 컴파일돼도 이어지게 참조·색은 OnEnable에서 다시 잡는다.
    void OnEnable()
    {
        self = GetComponent<Clickable>();
        PropGlow.Read(LampOff, out offBase, out offEmit);
        PropGlow.Read(LampOn, out onBase, out onEmit);
        if (Lamp != null && LampOn != null) Lamp.sharedMaterial = LampOn;
        Show(0f);
        Clickable.Clicked += OnClicked;
    }

    void OnDisable()
    {
        Clickable.Clicked -= OnClicked;
        routine = null;
        Show(0f);
    }

    void OnClicked(Clickable c)
    {
        if (c == null || c != self) return;
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(Flash());
    }

    IEnumerator Flash()
    {
        float press = Mathf.Max(0.01f, PressSeconds);
        for (float t = 0f; t < press; t += Time.unscaledDeltaTime)
        {
            Show(PropGlow.EaseOutCubic(t / press));
            yield return null;
        }
        float k = 1f;
        Show(k);
        while (k > 0.002f)
        {
            k = PropGlow.Approach(k, 0f, ReleaseRate, Time.unscaledDeltaTime);
            Show(k);
            yield return null;
        }
        Show(0f);
        routine = null;
    }

    void Show(float k)
    {
        if (Lamp != null && LampOff != null && LampOn != null)
            PropGlow.Set(Lamp, Color.Lerp(offBase, onBase, k), Color.Lerp(offEmit, onEmit, k));
        if (Glow != null)
        {
            Glow.intensity = GlowIntensity * k;
            Glow.enabled = k > 0.01f;
        }
        if (PushTarget != null && hasRest) PushTarget.position = rest + PushWorld * k;
    }
}
