using UnityEngine;
using UnityEngine.InputSystem;

// 시험용 씬의 최소 1인칭 이동. 진짜 맵에서는 팀원의 B4FirstPerson을 그대로 쓰고 이건 쓰지 않는다.
// WASD·방향키 이동, Shift 달리기, 마우스 시점. Esc로 커서를 풀고, 화면을 누르면 다시 잠근다.
// FixedCameraRig가 고정 시점 동안 이 컴포넌트를 끈다(DisableWhileFixed).
[RequireComponent(typeof(CharacterController))]
public class WorldWalker : MonoBehaviour
{
    // 머리(카메라) Transform. 비우면 자식 카메라.
    public Transform View;
    public float WalkSpeed = 3.0f;
    public float SprintSpeed = 4.6f;
    public float LookSensitivity = 0.1f;
    public float Gravity = -20f;

    CharacterController cc;
    float pitch;
    float vy;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        if (View == null)
        {
            var cam = GetComponentInChildren<Camera>();
            if (cam != null) View = cam.transform;
        }
    }

    void OnEnable()
    {
        // 고정 시점에서 돌아오면 카메라 각도가 되살아나 있으니 그 각도에서 이어 간다.
        if (View != null)
        {
            float x = View.localEulerAngles.x;
            pitch = x > 180f ? x - 360f : x;
        }
        if (Application.isFocused) Lock();
    }

    void OnDisable()
    {
        if (Cursor.lockState == CursorLockMode.Locked) Unlock();
    }

    static void Lock() { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
    static void Unlock() { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }

    // 순간이동 뒤 시점을 정면으로 되돌린다.
    public void ResetLook()
    {
        pitch = 0f;
        vy = 0f;
        if (View != null) View.localRotation = Quaternion.identity;
    }

    void Update()
    {
        var k = Keyboard.current;
        var m = Mouse.current;
        if (k != null && k.escapeKey.wasPressedThisFrame) { Unlock(); return; }
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            if (m != null && m.leftButton.wasPressedThisFrame) Lock();
            return;
        }

        if (m != null)
        {
            Vector2 d = m.delta.ReadValue();
            transform.Rotate(0f, d.x * LookSensitivity, 0f);
            pitch = Mathf.Clamp(pitch - d.y * LookSensitivity, -85f, 85f);
            if (View != null) View.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }
        if (k == null || cc == null || !cc.enabled) return;

        float x = (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1f : 0f) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1f : 0f);
        float z = (k.wKey.isPressed || k.upArrowKey.isPressed ? 1f : 0f) - (k.sKey.isPressed || k.downArrowKey.isPressed ? 1f : 0f);
        float speed = k.leftShiftKey.isPressed ? SprintSpeed : WalkSpeed;
        Vector3 move = Vector3.ClampMagnitude(transform.right * x + transform.forward * z, 1f) * speed;

        if (cc.isGrounded && vy < 0f) vy = -2f;
        vy += Gravity * Time.deltaTime;
        cc.Move((move + Vector3.up * vy) * Time.deltaTime);
    }
}
