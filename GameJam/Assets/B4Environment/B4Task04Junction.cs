using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Events;

namespace GameJam.B4
{
    // T04 scene handoff. The story controller may subscribe without owning locomotion.
    public sealed class B4Task04Junction : MonoBehaviour
    {
        [SerializeField] Transform decisionView;
        [SerializeField] B4SlidingDoor leftDoor;
        [SerializeField] B4SlidingDoor rightDoor;
        [SerializeField] UnityEvent<string> onChoice = new UnityEvent<string>();
        public string Choice { get; private set; }
        public bool IsChoosing => player != null && Choice == null;

        B4FirstPerson player;
        Transform view;
        Vector3 oldPosition;
        Quaternion oldRotation;
        Camera lens;
        float oldFov;

        public void Configure(Transform decision, B4SlidingDoor left, B4SlidingDoor right)
        { decisionView=decision;leftDoor=left;rightDoor=right; }

        void OnTriggerEnter(Collider other)
        {
            var controller = other.GetComponent<B4FirstPerson>();
            if (controller) BeginChoice(controller);
        }
        public bool BeginChoice(B4FirstPerson controller)
        {
            if (!controller || player || Choice != null || !decisionView || !controller.view || !leftDoor || !rightDoor) return false;
            player=controller;
            view=player.view;
            oldPosition=view.localPosition;
            oldRotation=view.localRotation;
            lens=view.GetComponent<Camera>();
            if(lens){oldFov=lens.fieldOfView;lens.fieldOfView=62f;}
            player.enabled=false;
            view.SetPositionAndRotation(decisionView.position,decisionView.rotation);
            return true;
        }
        void Update()
        {
            if (!IsChoosing || !lens) return;
            var mouse=Mouse.current;
            if(mouse==null || !mouse.leftButton.wasPressedThisFrame) return;
            if(!Physics.Raycast(lens.ScreenPointToRay(mouse.position.ReadValue()),out var h,12f,~0,QueryTriggerInteraction.Ignore))return;
            var door=h.collider.GetComponentInParent<B4SlidingDoor>();
            if(door==leftDoor || door==rightDoor) Select(door);
        }
        public bool Select(B4SlidingDoor door)
        {
            if(!IsChoosing || (door!=leftDoor && door!=rightDoor))return false;
            Choice=door==leftDoor?"Left":"Right";
            if(!door.IsOpen)door.Toggle(player.transform);
            onChoice.Invoke(Choice);
            if(isActiveAndEnabled)StartCoroutine(ResumeAfterDoor(door.duration));
            return true;
        }
        IEnumerator ResumeAfterDoor(float duration){yield return new WaitForSeconds(Mathf.Max(.05f,duration));RestorePlayer();}
        void OnDisable(){RestorePlayer();}
        void RestorePlayer()
        {
            if(!player)return;
            if(view){view.localPosition=oldPosition;view.localRotation=oldRotation;}
            if(lens)lens.fieldOfView=oldFov;
            var p=player;player=null;p.enabled=true;
        }
    }
}
