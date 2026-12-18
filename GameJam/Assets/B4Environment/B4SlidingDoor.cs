using UnityEngine;
namespace GameJam.B4
{
public sealed class B4SlidingDoor : MonoBehaviour
{
    public Vector3 slideInWorld;
    public float duration=.46f;
    public bool IsOpen { get; private set; }
    Vector3 closed; float blend;
    void Awake() { closed=transform.position; }
    public void Toggle(Transform observer) {
        var flat=observer.position-closed; flat.y=0;
        if(IsOpen && flat.magnitude < 1.15f) return;
        IsOpen=!IsOpen;
    }
    void Update() {
        float goal=IsOpen?1:0; if(Mathf.Approximately(blend,goal))return;
        blend=Mathf.MoveTowards(blend,goal,Time.deltaTime/Mathf.Max(.01f,duration));
        transform.position=closed+slideInWorld*Mathf.SmoothStep(0,1,blend);
    }
}
}
