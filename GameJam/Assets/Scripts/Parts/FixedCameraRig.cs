using System.Collections;
using UnityEngine;

// 플레이어 카메라를 과제 지점의 고정 시점으로 부드럽게 옮겼다가 원래 자리로 되돌린다.
// 고정된 동안(옮겨 가는 중 포함) DisableWhileFixed를 끄고 커서 잠금을 푼다. 나오기가 끝나면 되돌린다.
//
// 움직임: 처음과 끝의 속도가 0이고 앞쪽 1/3 지점에서 가장 빠른 감속형 곡선(직선 보간 없음).
// 방향은 yaw·pitch·roll을 따로 보간해 수평을 지킨다(LevelLerp).
// 옮기는 도중 새 목표가 오면 지금 자리와 지금 속도에서 이어 간다. 시간은 Time.unscaledDeltaTime 기준.
// 시야각(FOV)도 같은 곡선으로 옮긴다. 카메라의 rect와 aspect는 건드리지 않는다(B4FirstPerson이 16:9로 고정한다).
public class FixedCameraRig : MonoBehaviour
{
    // 모니터로 다가갈 때 쓰는 근평면(미터).
    const float NearClipClose = 0.03f;

    // 옮길 카메라 Transform. 비우면 이 오브젝트.
    public Transform CameraTransform;
    // 고정된 동안 끌 스크립트(플레이어 이동·시점 회전 등). 인스펙터에서 지정.
    public Behaviour[] DisableWhileFixed;

    bool isFixed;
    bool moving;
    Coroutine routine;
    Transform target;

    // 원래 자리(부모 기준)와 끄기 전 상태.
    Transform homeParent;
    Vector3 homeLocalPos;
    Quaternion homeLocalRot;
    float homeFov = -1f;
    float homeNear = -1f;
    bool[] savedEnabled;
    CursorLockMode savedLock;
    bool savedVisible;

    // 지금 움직임의 속도(곡선을 이어 붙일 때 쓴다).
    Vector3 lastPos;
    Vector3 velocity;

    // 고정 시점에 있거나 오가는 중인가. Exit가 끝나야 false가 된다.
    public bool IsFixed => isFixed;
    // 지금 옮겨 가는 중인가.
    public bool IsMoving => moving;
    // 지금 가 있거나 가는 중인 고정 시점(나오는 중이거나 걷는 중이면 null).
    public Transform Target => target;

    // 고정 시점에 다 닿았을 때.
    public event System.Action EnterFinished;
    // 원래 자리로 다 돌아왔을 때.
    public event System.Action ExitFinished;

    Transform Cam => CameraTransform != null ? CameraTransform : transform;

    Camera Lens
    {
        get
        {
            var c = Cam.GetComponent<Camera>();
            return c != null ? c : Cam.GetComponentInChildren<Camera>();
        }
    }

    // 걷는 동안의 시야각(고정 중이면 고정 직전 값).
    public float HomeFov
    {
        get
        {
            if (isFixed && homeFov > 0f) return homeFov;
            var lens = Lens;
            return lens != null ? lens.fieldOfView : 60f;
        }
    }

    // 걷기로 돌아갈 자리(월드). 고정 중이 아니면 지금 카메라 자리.
    public Vector3 HomePosition
    {
        get
        {
            if (!isFixed) return Cam.position;
            GetTarget(null, true, out Vector3 p, out _);
            return p;
        }
    }

    // 지금 카메라 자리(월드).
    public Vector3 CameraPosition => Cam.position;

    // 지금 카메라의 화면비(카메라가 없으면 16:9).
    public float Aspect
    {
        get
        {
            var lens = Lens;
            return lens != null && lens.aspect > 0.01f ? lens.aspect : 16f / 9f;
        }
    }

    // cameraPoint의 위치·방향으로 seconds 동안 옮긴다. 이미 고정 중이면 원래 자리는 그대로 두고 새 지점으로 옮긴다.
    // fov가 0보다 크면 그 시야각으로, 아니면 걷는 동안의 시야각으로 옮긴다.
    public void Enter(Transform cameraPoint, float seconds = 0.6f, float fov = 0f)
    {
        hasFocus = false;
        EnterCore(cameraPoint, seconds, fov);
    }

    // Enter와 같되, 옮기는 동안 시선이 lookAt(예: 모니터 화면 가운데)을 향한다. 처음 45% 동안 lookAt 쪽으로 돌아서고
    // 그 뒤로는 lookAt을 계속 바라보며 다가간다. 끝에서는 cameraPoint의 방향과 같아진다(cameraPoint가 lookAt을 보고 있으면).
    public void Enter(Transform cameraPoint, float seconds, float fov, Vector3 lookAt)
    {
        hasFocus = true;
        focus = lookAt;
        EnterCore(cameraPoint, seconds, fov);
    }

    bool hasFocus;
    Vector3 focus;

    void EnterCore(Transform cameraPoint, float seconds, float fov)
    {
        if (cameraPoint == null) return;

        if (!isFixed)
        {
            var cam = Cam;
            homeParent = cam.parent;
            homeLocalPos = cam.localPosition;
            homeLocalRot = cam.localRotation;
            var lens = Lens;
            homeFov = lens != null ? lens.fieldOfView : -1f;
            homeNear = lens != null ? lens.nearClipPlane : -1f;
            // 이동 스크립트를 끄기 전에 커서 상태를 저장한다(끄는 쪽이 OnDisable에서 커서를 풀면 풀린 상태가 저장된다).
            savedLock = Cursor.lockState;
            savedVisible = Cursor.visible;
            SaveAndDisable();
            isFixed = true;
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        target = cameraPoint;
        // 모니터처럼 가까이 다가가는 시점(시야각을 따로 주는 경우)에서는 가까운 면이 잘리지 않게 근평면을 당긴다.
        var l = Lens;
        if (l != null && homeNear > 0f) l.nearClipPlane = fov > 0f ? Mathf.Min(homeNear, NearClipClose) : homeNear;
        StartMove(cameraPoint, seconds, false, fov > 0f ? fov : homeFov);
    }

    // 원래 자리로 seconds 동안 되돌리고, 끝나면 스크립트와 커서를 되살린다. 고정 중이 아니면 아무것도 하지 않는다.
    public void Exit(float seconds = 0.6f)
    {
        if (!isFixed) return;
        target = null;
        hasFocus = false;
        StartMove(null, seconds, true, homeFov);
    }

    void StartMove(Transform point, float seconds, bool exiting, float fov)
    {
        if (routine != null) StopCoroutine(routine);
        routine = null;
        if (!isActiveAndEnabled || seconds <= 0f)
        {
            // 코루틴을 돌릴 수 없거나 바로 옮기라는 뜻이면 바로 끝낸다.
            Snap(point, exiting, fov);
            return;
        }
        routine = StartCoroutine(Move(point, seconds, exiting, fov));
    }

    // 처음 속도 v0(정규화: 1이면 평균 속도)에서 시작해 끝에서 멈추는 곡선. v0가 0~4이면 넘치지 않고 늘 앞으로 간다.
    //   g(t) = 1 - (1-t)^3 (1+3t)       처음·끝 속도 0, t=1/3에서 가장 빠르다(감속이 길다)
    //   f(t) = g(t) + v0 t (1-t)^3
    static float Curve(float t, float v0)
    {
        t = Mathf.Clamp01(t);
        float u = 1f - t;
        float u3 = u * u * u;
        return Mathf.Clamp01(1f - u3 * (1f + 3f * t) + v0 * t * u3);
    }

    IEnumerator Move(Transform point, float seconds, bool exiting, float toFov)
    {
        moving = true;
        var cam = Cam;
        var lens = Lens;
        Vector3 fromPos = cam.position;
        Quaternion fromRot = cam.rotation;
        float fromFov = lens != null ? lens.fieldOfView : toFov;

        // 이미 움직이던 중이면 그 속도의 목표 쪽 성분을 처음 속도로 이어 받는다.
        GetTarget(point, exiting, out Vector3 firstTo, out _);
        Vector3 span = firstTo - fromPos;
        float dist = span.magnitude;
        float v0 = 0f;
        if (dist > 0.01f && velocity.sqrMagnitude > 1e-6f)
            v0 = Mathf.Clamp(Vector3.Dot(velocity, span / dist) * seconds / dist, 0f, 3f);

        bool useFocus = hasFocus && !exiting;
        Vector3 aimAt = focus;
        lastPos = fromPos;
        float t = 0f;
        while (t < 1f)
        {
            float dt = Time.unscaledDeltaTime;
            t = Mathf.Min(1f, t + dt / seconds);
            float k = Curve(t, v0);
            GetTarget(point, exiting, out Vector3 toPos, out Quaternion toRot);
            Vector3 pos = Vector3.LerpUnclamped(fromPos, toPos, k);
            Quaternion rot = LevelLerp(fromRot, toRot, k);
            if (useFocus)
            {
                Vector3 dir = aimAt - pos;
                if (dir.sqrMagnitude > 1e-6f)
                {
                    // 위쪽은 늘 세상 위(바로 위·아래를 볼 때만 지금 위쪽). 기울지 않게 한다.
                    Vector3 up = Mathf.Abs(Vector3.Dot(dir.normalized, Vector3.up)) < 0.98f ? Vector3.up : rot * Vector3.up;
                    Quaternion aim = Quaternion.LookRotation(dir, up);
                    rot = LevelLerp(fromRot, aim, Curve(Mathf.Min(1f, t / 0.45f), 0f));
                }
            }
            cam.SetPositionAndRotation(pos, rot);
            if (lens != null && toFov > 0f) lens.fieldOfView = Mathf.LerpUnclamped(fromFov, toFov, k);
            if (dt > 1e-5f) velocity = (cam.position - lastPos) / dt;
            lastPos = cam.position;
            yield return null;
        }

        routine = null;
        Snap(point, exiting, toFov);
    }

    // 두 자세 사이를 좌우(yaw)·위아래(pitch)·기울기(roll)로 따로 보간한다. 두 자세가 수평이면(roll 0) 가는 내내 수평이다.
    // (Quaternion.Slerp는 yaw와 pitch가 함께 크게 바뀌면 가운데에서 화면이 기운다.)
    static Quaternion LevelLerp(Quaternion a, Quaternion b, float k)
    {
        Vector3 ea = a.eulerAngles, eb = b.eulerAngles;
        return Quaternion.Euler(Mathf.LerpAngle(ea.x, eb.x, k), Mathf.LerpAngle(ea.y, eb.y, k), Mathf.LerpAngle(ea.z, eb.z, k));
    }

    // 목표 자리에 바로 놓고 마무리한다.
    void Snap(Transform point, bool exiting, float fov)
    {
        var cam = Cam;
        var lens = Lens;
        moving = false;
        velocity = Vector3.zero;
        if (lens != null && fov > 0f) lens.fieldOfView = fov;
        if (exiting)
        {
            if (homeParent != null || cam.parent == null)
            {
                cam.localPosition = homeLocalPos;
                cam.localRotation = homeLocalRot;
            }
            if (lens != null && homeFov > 0f) lens.fieldOfView = homeFov;
            if (lens != null && homeNear > 0f) lens.nearClipPlane = homeNear;
            RestoreEnabled();
            Cursor.lockState = savedLock;
            Cursor.visible = savedVisible;
            isFixed = false;
            target = null;
            ExitFinished?.Invoke();
        }
        else
        {
            if (point != null) cam.SetPositionAndRotation(point.position, point.rotation);
            EnterFinished?.Invoke();
        }
    }

    // 나올 때는 부모가 움직였을 수 있으니 매 프레임 원래 자리를 다시 계산한다.
    void GetTarget(Transform point, bool exiting, out Vector3 pos, out Quaternion rot)
    {
        if (!exiting && point != null)
        {
            pos = point.position;
            rot = point.rotation;
        }
        else if (homeParent != null)
        {
            pos = homeParent.TransformPoint(homeLocalPos);
            rot = homeParent.rotation * homeLocalRot;
        }
        else
        {
            pos = homeLocalPos;
            rot = homeLocalRot;
        }
    }

    void SaveAndDisable()
    {
        int n = DisableWhileFixed == null ? 0 : DisableWhileFixed.Length;
        savedEnabled = new bool[n];
        for (int i = 0; i < n; i++)
        {
            var b = DisableWhileFixed[i];
            if (b == null) continue;
            savedEnabled[i] = b.enabled;
            b.enabled = false;
        }
    }

    void RestoreEnabled()
    {
        if (DisableWhileFixed == null || savedEnabled == null) return;
        int n = Mathf.Min(DisableWhileFixed.Length, savedEnabled.Length);
        for (int i = 0; i < n; i++)
            if (DisableWhileFixed[i] != null) DisableWhileFixed[i].enabled = savedEnabled[i];
    }

    void OnDisable()
    {
        // 옮기는 중에 꺼지면 코루틴이 멈추므로 그 자리에서 마무리한다.
        if (routine != null)
        {
            routine = null;
            moving = false;
            velocity = Vector3.zero;
        }
    }
}
