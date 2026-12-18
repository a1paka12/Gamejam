using System.Collections;
using UnityEngine;

// 같은 오브젝트의 Clickable이 눌리면 잠깐 눌려 들어갔다 나온다(버튼 손맛). 판정에는 관여하지 않는다.
[RequireComponent(typeof(Clickable))]
public class WorldClickFeedback : MonoBehaviour
{
    // 로컬 기준으로 들어갈 거리.
    public Vector3 Push = new Vector3(0f, -0.02f, 0f);
    public float Seconds = 0.12f;

    Clickable self;
    Vector3 rest;
    Coroutine routine;

    void Awake()
    {
        self = GetComponent<Clickable>();
        rest = transform.localPosition;
    }

    void OnEnable() { Clickable.Clicked += OnClicked; }
    void OnDisable()
    {
        Clickable.Clicked -= OnClicked;
        transform.localPosition = rest;
        routine = null;
    }

    void OnClicked(Clickable c)
    {
        if (c != self) return;
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(Bump());
    }

    IEnumerator Bump()
    {
        float half = Mathf.Max(0.01f, Seconds * 0.5f);
        for (float t = 0f; t < half; t += Time.deltaTime)
        {
            transform.localPosition = rest + Push * (t / half);
            yield return null;
        }
        for (float t = 0f; t < half; t += Time.deltaTime)
        {
            transform.localPosition = rest + Push * (1f - t / half);
            yield return null;
        }
        transform.localPosition = rest;
        routine = null;
    }
}
