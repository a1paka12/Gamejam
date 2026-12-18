using UnityEngine;
using UnityEngine.InputSystem;

namespace GameJam.B4
{
[RequireComponent(typeof(CharacterController))]
public sealed class B4FirstPerson : MonoBehaviour
{
    public Transform view;
    public float walkSpeed=3.1f, sprintSpeed=4.65f, mouseSensitivity=.10f, gravity=-20f, jumpHeight=.7f, interactRange=3f;
    CharacterController cc; Vector3 spawn; Quaternion facing; float pitch, vy; Camera lens; int vw,vh;
    const float TargetAspect=16f/9f;
    Vector3 viewRest;
    float gaitPhase, gaitWeight;
    void LateUpdate() {
        UpdateViewport();
        if(!view || !cc) return;
        float dt=Time.deltaTime;
        var velocity=cc.velocity;velocity.y=0;
        float speed=velocity.magnitude;
        float moving=cc.isGrounded && Cursor.lockState==CursorLockMode.Locked ? Mathf.Clamp01((speed-.08f)/2.65f) : 0f;
        gaitWeight=Mathf.Lerp(gaitWeight,moving,1f-Mathf.Exp(-9f*dt));
        if(moving>.01f)gaitPhase+=2f*Mathf.PI*Mathf.Lerp(1.50f,2.35f,Mathf.InverseLerp(0,sprintSpeed,speed))*dt;
        float side=Mathf.Sin(gaitPhase*.5f), step=Mathf.Sin(gaitPhase);
        view.localPosition=viewRest+new Vector3(side*.017f,step*.024f,0)*gaitWeight;
        view.localRotation=Quaternion.Euler(pitch+step*.18f*gaitWeight,0,side*.32f*gaitWeight);
    }
    void UpdateViewport() {
        if(!lens) return;
        int w=Screen.width,h=Screen.height; if(w<1||h<1)return;
        if(w!=vw||h!=vh) {
            float a=(float)w/h;
            if(a>TargetAspect){float x=TargetAspect/a; lens.rect=new Rect((1-x)/2f,0,x,1);}
            else {float y=a/TargetAspect;lens.rect=new Rect(0,(1-y)/2f,1,y);}
            vw=w;vh=h;
        }
        if(Mathf.Abs(lens.aspect-TargetAspect)>.001f)lens.aspect=TargetAspect;
    }
    void Awake() { cc=GetComponent<CharacterController>(); spawn=transform.position; facing=transform.rotation; lens=view?view.GetComponent<Camera>():null; if(view)viewRest=view.localPosition; UpdateViewport(); }
    void OnEnable() { if (Application.isFocused) Lock(); }
    void OnDisable() { if (Cursor.lockState==CursorLockMode.Locked) Unlock(); }
    void OnApplicationFocus(bool focused) { if (!focused) Unlock(); }
    static void Lock() { Cursor.lockState=CursorLockMode.Locked; Cursor.visible=false; }
    static void Unlock() { Cursor.lockState=CursorLockMode.None; Cursor.visible=true; }
    public void ApplyLook(Vector2 d) { transform.Rotate(0,d.x*mouseSensitivity,0); pitch=Mathf.Clamp(pitch-d.y*mouseSensitivity,-85,85); if(view) view.localRotation=Quaternion.Euler(pitch,0,0); }
    void Update()
    {
        var k=Keyboard.current; var m=Mouse.current;
        if(k!=null && k.escapeKey.wasPressedThisFrame) { Unlock(); return; }
        if(Cursor.lockState!=CursorLockMode.Locked) { if(m!=null && m.leftButton.wasPressedThisFrame) Lock(); return; }
        if(m!=null) ApplyLook(m.delta.ReadValue());
        if(k==null) return;
        if(k.eKey.wasPressedThisFrame && view && Physics.Raycast(view.position,view.forward,out RaycastHit h,interactRange,~0,QueryTriggerInteraction.Ignore)) { var door=h.collider.GetComponentInParent<B4SlidingDoor>(); if(door) door.Toggle(transform); }
        if(k.rKey.wasPressedThisFrame || transform.position.y < spawn.y-10) { cc.enabled=false; transform.SetPositionAndRotation(spawn,facing); cc.enabled=true; pitch=vy=gaitWeight=gaitPhase=0; if(view) view.localRotation=Quaternion.identity; return; }
        float x=(k.dKey.isPressed||k.rightArrowKey.isPressed?1:0)-(k.aKey.isPressed||k.leftArrowKey.isPressed?1:0);
        float z=(k.wKey.isPressed||k.upArrowKey.isPressed?1:0)-(k.sKey.isPressed||k.downArrowKey.isPressed?1:0);
        Vector3 move=Vector3.ClampMagnitude(transform.right*x+transform.forward*z,1)*(k.leftShiftKey.isPressed?sprintSpeed:walkSpeed);
        if(cc.isGrounded) { if(vy<0)vy=-2; if(k.spaceKey.wasPressedThisFrame) vy=Mathf.Sqrt(-2*gravity*jumpHeight); }
        vy+=gravity*Time.deltaTime; var flags=cc.Move((move+Vector3.up*vy)*Time.deltaTime);
        if((flags&CollisionFlags.Above)!=0 && vy>0) vy=0;
    }
}
}

