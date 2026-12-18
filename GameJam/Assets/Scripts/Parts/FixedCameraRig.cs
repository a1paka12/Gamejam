using System.Collections;
using UnityEngine;

// 플레이어 카메라를 과제 지점의 고정 시점으로 부드럽게 옮겼다가 원래 자리로 되돌린다.
// 고정된 동안(옮겨 가는 중 포함) DisableWhileFixed를 끄고 커서 잠금을 푼다. 나오기가 끝나면 되돌린다.
public class FixedCameraRig : MonoBehaviour
{
    // 옮길 카메라 Transform. 비우면 이 오브젝트.
    public Transform CameraTransform;
    // 고정된 동안 끌 스크립트(플레이어 이동·시점 회전 등). 인스펙터에서 지정.
    public Behaviour[] DisableWhileFixed;

    bool isFixed;
    bool moving;
    Coroutine routine;

    // 원래 자리(부모 기준)와 끄기 전 상태.
    Transform homeParent;
    Vector3 homeLocalPos;
    Quaternion homeLocalRot;
    bool[] savedEnabled;
    CursorLockMode savedLock;
    bool savedVisible;

    // 고정 시점에 있거나 오가는 중인가. Exit가 끝나야 false가 된다.
    public bool IsFixed => isFixed;
    // 지금 옮겨 가는 중인가.
    public bool IsMoving => moving;

    // 고정 시점에 다 닿았을 때.
    public event System.Action EnterFinished;
    // 원래 자리로 다 돌아왔을 때.
    public event System.Action ExitFinished;

    Transform Cam => CameraTransform != null ? CameraTransform : transform;

    // cameraPoint의 위치·방향으로 seconds 동안 옮긴다. 이미 고정 중이면 원래 자리는 그대로 두고 새 지점으로 옮긴다.
    public void Enter(Transform cameraPoint, float seconds = 0.6f)
    {
        if (cameraPoint == null) return;

        if (!isFixed)
        {
            var cam = Cam;
            homeParent = cam.parent;
            homeLocalPos = cam.localPosition;
            homeLocalRot = cam.localRotation;
            // 이동 스크립트를 끄기 전에 커서 상태를 저장한다(끄는 쪽이 OnDisable에서 커서를 풀면 풀린 상태가 저장된다).
            savedLock = Cursor.lockState;
            savedVisible = Cursor.visible;
            SaveAndDisable();
            isFixed = true;
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        StartMove(cameraPoint, null, seconds, false);
    }

    // 원래 자리로 seconds 동안 되돌리고, 끝나면 스크립트와 커서를 되살린다. 고정 중이 아니면 아무것도 하지 않는다.
    public void Exit(float seconds = 0.6f)
    {
        if (!isFixed) return;
        StartMove(null, homeParent, seconds, true);
    }

    void StartMove(Transform point, Transform parent, float seconds, bool exiting)
    {
        if (routine != null) StopCoroutine(routine);
        if (!isActiveAndEnabled)
        {
            // 코루틴을 돌릴 수 없으면 바로 끝낸다.
            Snap(point, exiting);
            return;
        }
        routine = StartCoroutine(Move(point, seconds, exiting));
    }

    IEnumerator Move(Transform point, float seconds, bool exiting)
    {
        moving = true;
        var cam = Cam;
        Vector3 fromPos = cam.position;
        Quaternion fromRot = cam.rotation;

        float t = 0f;
        while (seconds > 0f && t < 1f)
        {
            t = Mathf.Min(1f, t + Time.deltaTime / seconds);
            float k = Mathf.SmoothStep(0f, 1f, t);
            GetTarget(point, exiting, out Vector3 toPos, out Quaternion toRot);
            cam.SetPositionAndRotation(Vector3.Lerp(fromPos, toPos, k), Quaternion.Slerp(fromRot, toRot, k));
            yield return null;
        }

        routine = null;
        Snap(point, exiting);
    }

    // 목표 자리에 바로 놓고 마무리한다.
    void Snap(Transform point, bool exiting)
    {
        var cam = Cam;
        moving = false;
        if (exiting)
        {
            if (homeParent != null || cam.parent == null)
            {
                cam.localPosition = homeLocalPos;
                cam.localRotation = homeLocalRot;
            }
            RestoreEnabled();
            Cursor.lockState = savedLock;
            Cursor.visible = savedVisible;
            isFixed = false;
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
        }
    }
}
