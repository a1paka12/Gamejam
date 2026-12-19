using UnityEngine;

// 과제 중 클릭할 수 있는 물건. 콜라이더(또는 자식 콜라이더)와 함께 쓴다. 클릭 판정은 ClickRaycaster가 한다.
public class Clickable : MonoBehaviour
{
    // 무엇을 눌렀는지 알리는 이름(예: "door_left", "lever").
    public string ActionId;
    // 이 물건이 속한 과제 번호.
    public int TaskNumber;
    // false면 눌러도 알리지 않는다.
    public bool Interactable = true;
    // 마우스가 올라왔을 때 살짝 밝힐 렌더러. 비우면 이 오브젝트와 자식의 렌더러(글자판 제외).
    public Renderer[] HighlightRenderers;

    // 어느 Clickable이든 눌리면 올라오는 이벤트.
    public static event System.Action<Clickable> Clicked;

    // 눌림을 알린다. ClickRaycaster가 부르고, UI 버튼 등에서 직접 불러도 된다.
    public void Click()
    {
        if (!Interactable || !isActiveAndEnabled) return;
        Clicked?.Invoke(this);
    }

    void OnDisable() => ClickHighlight.Forget(this);
}
