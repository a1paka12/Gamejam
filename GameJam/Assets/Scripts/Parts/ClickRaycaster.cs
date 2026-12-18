using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// 카메라에 붙인다. Active일 때 마우스 왼쪽 클릭을 레이캐스트해 맞은 Clickable의 Clicked를 올린다.
public class ClickRaycaster : MonoBehaviour
{
    // true일 때만 클릭을 읽는다(과제 중 고정 시점에서 켠다).
    public bool Active;
    // 레이 길이.
    public float MaxDistance = 50f;
    // 레이가 맞을 레이어.
    public LayerMask Mask = ~0;
    // 커서가 UI 위에 있으면 무시한다.
    public bool IgnoreWhenOverUI = true;

    Camera cam;

    void Awake()
    {
        cam = GetComponent<Camera>();
    }

    void Update()
    {
        if (!Active) return;
        var mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
        if (IgnoreWhenOverUI && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

        var c = cam != null ? cam : Camera.main;
        if (c == null) return;

        Ray ray = c.ScreenPointToRay(mouse.position.ReadValue());
        if (!Physics.Raycast(ray, out RaycastHit hit, MaxDistance, Mask, QueryTriggerInteraction.Ignore)) return;

        var target = hit.collider != null ? hit.collider.GetComponentInParent<Clickable>() : null;
        if (target != null) target.Click();
    }
}
