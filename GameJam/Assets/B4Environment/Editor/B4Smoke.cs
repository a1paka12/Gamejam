using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace GameJam.B4.Editor {
[InitializeOnLoad]
static class B4Smoke {
    const string Key="B4_Smoke_Start";
    const string Trigger="Library/B4SmokeFinal.request";
    const string Look="Library/B4RestoreLook.json";
    static double since;
    static B4FirstPerson player;
    static B4SlidingDoor door;
    static Vector3 beforeDoor;
    static bool moved,look,camera,grounded;
    static int ticks;
    static B4Smoke(){
        EditorApplication.update+=StartIfReady;
        EditorApplication.playModeStateChanged+=State;
        if(SessionState.GetBool(Key,false)&&EditorApplication.isPlaying) EditorApplication.delayCall+=BeginSteps;
    }
    static void StartIfReady() {
        if(!File.Exists(Trigger)||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode||!File.Exists(Look)||!File.ReadAllText(Look).StartsWith("{"))return;
        File.Delete(Trigger);
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }
    static void State(PlayModeStateChange change) {
        if(change==PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key,false)) {
            BeginSteps();
        }
    }
    static void BeginSteps(){ EditorApplication.update-=Step; since=EditorApplication.timeSinceStartup;player=null;door=null;ticks=0;EditorApplication.update+=Step; }
    static void Finish(string json) {
        File.WriteAllText("Library/B4Smoke.json",json);
        SessionState.SetBool(Key,false); EditorApplication.update-=Step; EditorApplication.ExitPlaymode();
    }
    static void Step(){
        double t=EditorApplication.timeSinceStartup-since;
        if(t<.4)return;
        try {
            if(!player) {
                player=UnityEngine.Object.FindFirstObjectByType<B4FirstPerson>();
                if(!player)throw new Exception("FPS player not found in Play Mode");
                if(!File.Exists("Library/B4FirstPersonPreview.png"))ScreenCapture.CaptureScreenshot(Path.GetFullPath("Library/B4FirstPersonPreview.png"));
                var cc=player.GetComponent<CharacterController>();
                for(int i=0;i<4;i++)cc.Move(Vector3.down*.04f);
                grounded=cc.isGrounded;
                var cam=player.view.GetComponent<Camera>();
                camera=cam&&cam.enabled&&cam.CompareTag("MainCamera")&&Mathf.Abs(cam.aspect-16f/9)<.015f;
                var p=player.transform.position;cc.Move(player.transform.forward*.52f);
                moved=Vector3.Distance(player.transform.position,p)>.35f;
                var prior=player.transform.rotation;player.ApplyLook(new Vector2(100,30));
                look=Quaternion.Angle(prior,player.transform.rotation)>8 && Quaternion.Angle(Quaternion.identity,player.view.localRotation)>2;
                door=UnityEngine.Object.FindObjectsByType<B4SlidingDoor>(FindObjectsSortMode.None).OrderBy(x=>Vector3.Distance(x.transform.position,p)).FirstOrDefault();
                if(!door)throw new Exception("No sliding door found");
                beforeDoor=door.transform.position;door.Toggle(player.transform);
            }
            ticks++; if(t<1.5||ticks<8)return;
            var runtimeCamera=player.view.GetComponent<Camera>();camera=runtimeCamera && runtimeCamera.enabled && runtimeCamera.CompareTag("MainCamera") && Mathf.Abs(runtimeCamera.aspect-16f/9)<.015f;
            bool slide=door.IsOpen&&Vector3.Distance(beforeDoor,door.transform.position)>1.0f;
            var a=new Evidence{player=true,moved=moved,look=look,camera=camera,grounded=grounded,slide=slide,cameraAspect=runtimeCamera.aspect,doors=UnityEngine.Object.FindObjectsByType<B4SlidingDoor>(FindObjectsSortMode.None).Length};
            Debug.Log("[B4] Play Mode smoke: "+JsonUtility.ToJson(a)); Finish(JsonUtility.ToJson(a,true));
        }catch(Exception e){Debug.LogException(e);Finish(e.ToString());}
    }
    [Serializable]class Evidence{public bool player,moved,look,camera,grounded,slide;public int doors;public float cameraAspect;}
}}
