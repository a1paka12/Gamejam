using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// 카메라에 붙인다. Active일 때 마우스 왼쪽 클릭을 레이캐스트해 맞은 Clickable의 Clicked를 올린다.
// Active인 동안 마우스가 올라간 Clickable은 살짝 밝아진다(ClickHighlight). 꺼지면 서서히 원래대로.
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
    // 마우스가 올라간 물건을 밝힌다.
    public bool HighlightHover = true;

    Camera cam;

    // 지금 마우스 아래의 누를 수 있는 물건(없으면 null).
    public Clickable Hovered { get; private set; }

    void Awake()
    {
        cam = GetComponent<Camera>();
    }

    void Update()
    {
        Clickable over = Active ? Pick() : null;
        Hovered = over;
        ClickHighlight.Tick(HighlightHover ? over : null, Time.unscaledDeltaTime);

        if (!Active) return;
        var mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
        if (over != null) over.Click();
    }

    void OnDisable()
    {
        Hovered = null;
        ClickHighlight.Tick(null, 1f);
    }

    // 마우스 아래 Clickable(UI 위이거나 누를 수 없으면 null).
    Clickable Pick()
    {
        var mouse = Mouse.current;
        if (mouse == null) return null;
        if (Cursor.lockState == CursorLockMode.Locked) return null;
        if (IgnoreWhenOverUI && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return null;

        var c = cam != null ? cam : Camera.main;
        if (c == null) return null;

        Ray ray = c.ScreenPointToRay(mouse.position.ReadValue());
        if (!Physics.Raycast(ray, out RaycastHit hit, MaxDistance, Mask, QueryTriggerInteraction.Ignore)) return null;

        var target = hit.collider != null ? hit.collider.GetComponentInParent<Clickable>() : null;
        if (target == null || !target.Interactable || !target.isActiveAndEnabled) return null;
        return target;
    }
}
