using System;using System.IO;using System.Linq;using System.Collections.Generic;using UnityEngine;using UnityEngine.Rendering;using UnityEngine.Rendering.Universal;using UnityEngine.SceneManagement;using UnityEditor;using UnityEditor.SceneManagement;
namespace GameJam.B4.Editor
{
 public static class B4BuildTask04Junction
 {
  const string Path="Assets/Scenes/B4_FirstPerson.unity", Mat="Assets/B4Environment/Materials/", R="Library/B4Task04Report.txt";
  const float Floor=1.49f,Z=13.92f,L=-4.23f,U=-2.07f;
  [MenuItem("Tools/B4/Build T04 Glass Door Junction")]
  public static void Apply()
  {
   if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Play mode must be stopped.");
   var sc=SceneManager.GetSceneByPath(Path);
   if(!sc.isLoaded)throw new Exception("Open B4_FirstPerson before applying.");
   if(sc.isDirty)throw new Exception("Save the current B4_FirstPerson edits first; the scene was not changed.");
   if(sc.GetRootGameObjects().Any(x=>x.name=="T04 | Glass Door Junction"))throw new Exception("T04 is already installed.");
   if(!File.Exists("Library/B4_FirstPerson_BeforeT04.unity"))File.Copy(Path,"Library/B4_FirstPerson_BeforeT04.unity");
   SceneManager.SetActiveScene(sc);
   var roots=sc.GetRootGameObjects();
   var meshRoot=roots.Single(x=>x.name.StartsWith("B4 ")&&x.name.Contains("Control Rooms"));
   var meshes=meshRoot.GetComponentsInChildren<MeshRenderer>(true);
   var oldFront=meshes.Where(m=>m.name=="CTRL_01_Left_DoorFrame"||m.name=="CTRL_01_Left_DoorLeaf"||m.name.StartsWith("Transition 01 ")).ToArray();
   var hidden=meshes.Where(m=>m.name.StartsWith("02 Observation Room ") && !new[]{"floor","ceiling","left wall","left skirting"}.Any(n=>m.name=="02 Observation Room "+n)).ToArray();
   if(oldFront.Length!=6 || hidden.Length<6 || !meshes.Any(m=>m.name=="CTRL_01_Right_DoorLeaf"))throw new Exception("Unexpected transition or observation-room layout.");
   var wall=meshes.Single(m=>m.name=="01 Entry Corridor left wall").sharedMaterial;
   var floor=meshes.Single(m=>m.name=="01 Entry Corridor floor").sharedMaterial;
   Material Load(string n)=>AssetDatabase.LoadAssetAtPath<Material>(Mat+n+".mat");
   var frame=Load("B4_DarkSlateMetal");var body=Load("B4_SlidingDoor");var glass=Load("B4_ObservationGlass");var glow=Load("B4_ContinuousPracticalDiffuser");
   if(!wall||!floor||!frame||!body||!glass||!glow)throw new Exception("Existing scene materials could not be reused.");
   var src=roots.SelectMany(g=>g.GetComponentsInChildren<Camera>()).First(c=>c.CompareTag("MainCamera"));
   var lighting=AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/B4Environment/Lighting/B4_PracticalWideSoft.asset");
   int before=Undo.GetCurrentGroup();Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Build T04 Glass Door Junction");
   GameObject Make(string n,Transform parent,Vector3 at){
    var x=new GameObject(n);Undo.RegisterCreatedObjectUndo(x,"T04");if(parent)Undo.SetTransformParent(x.transform,parent,"T04");x.transform.position=at;return x;
   }
   GameObject Box(string n,Transform parent,Vector3 at,Vector3 dims,Material m,bool solid=true){
    var x=GameObject.CreatePrimitive(PrimitiveType.Cube);x.name=n;Undo.RegisterCreatedObjectUndo(x,"T04");Undo.SetTransformParent(x.transform,parent,"T04");x.transform.position=at;x.transform.localScale=dims;x.GetComponent<MeshRenderer>().sharedMaterial=m;
    if(!solid)UnityEngine.Object.DestroyImmediate(x.GetComponent<BoxCollider>());return x;
   }
   void Hide(Renderer m){Undo.RecordObject(m.gameObject,"T04 hide old room part");m.gameObject.SetActive(false);PrefabUtility.RecordPrefabInstancePropertyModifications(m.gameObject);}
   try{
    foreach(var m in oldFront.Concat(hidden))Hide(m);
    var layout=Make("T04 | Glass Door Junction",null,Vector3.zero).transform;
    // Retain the existing floor and ceiling; close the old booth frontage.
    Box("Closed former booth frontage",layout,new Vector3(-5.981f,3.147f,16.22f),new Vector3(.14f,3.30f,4.61f),wall);
    Box("Former booth skirting",layout,new Vector3(-5.89f,1.65f,16.22f),new Vector3(.04f,.28f,4.62f),frame,false);
    Box("Divider between choice paths",layout,new Vector3(-3.15f,3.14f,15.40f),new Vector3(.18f,3.30f,2.90f),wall);
    Box("Divider bevel",layout,new Vector3(-3.15f,3.13f,16.85f),new Vector3(.20f,3.29f,.06f),frame,false);
    Box("Shared corridor lintel",layout,new Vector3(-3.15f,4.43f,Z),new Vector3(4.42f,.85f,.23f),wall);
    Box("Left wall closure",layout,new Vector3(-5.208f,2.75f,Z),new Vector3(.37f,2.52f,.23f),wall);
    Box("Right wall closure",layout,new Vector3(-1.092f,2.75f,Z),new Vector3(.37f,2.52f,.23f),wall);
    Box("Center bulkhead",layout,new Vector3(-3.15f,2.75f,Z),new Vector3(.54f,2.52f,.27f),wall);
    Box("Locked inspection hatch | silhouette shared with T08",layout,new Vector3(-3.15f,1.81f,Z-.146f),new Vector3(.56f,.54f,.09f),frame,false);
    Box("Hatch inset",layout,new Vector3(-3.15f,1.81f,Z-.197f),new Vector3(.46f,.43f,.015f),body,false);
    Box("Hatch pull",layout,new Vector3(-3.15f,1.84f,Z-.219f),new Vector3(.16f,.035f,.04f),frame,false);
    void Sign(string label,float x){
      Box(label+" sign plate",layout,new Vector3(x,4.16f,Z-.152f),new Vector3(.54f,.22f,.035f),frame,false);
      var item=Make(label+" text",layout,new Vector3(x,4.16f,Z-.178f));
      var tx=item.AddComponent<TextMesh>();tx.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");if(tx.font)item.GetComponent<MeshRenderer>().sharedMaterial=tx.font.material;
      tx.text=label;tx.anchor=TextAnchor.MiddleCenter;tx.alignment=TextAlignment.Center;tx.fontSize=54;tx.characterSize=.059f;tx.color=new Color(.79f,.87f,.93f);
    }
    B4SlidingDoor Door(string label,float x,int side){
     foreach(float dx in new[]{-.766f,.766f})Box(label+" frame upright",layout,new Vector3(x+dx,2.75f,Z),new Vector3(.126f,2.52f,.27f),frame);
     Box(label+" crossbar",layout,new Vector3(x,3.98f,Z),new Vector3(1.66f,.135f,.27f),frame);
     Box(label+" threshold",layout,new Vector3(x,1.50f,Z),new Vector3(1.42f,.022f,.28f),frame,false);
     var leaf=Make("04 "+label+" | sliding glass leaf",layout,new Vector3(x,Floor,Z));
     void Panel(string n,float dx,float dy,float w,float h,Material m,float depth=.105f,float dz=0)
         => Box(n,leaf.transform,new Vector3(x+dx,Floor+dy,Z+dz),new Vector3(w,h,depth),m,false);
     Panel("Lower kick plate",0,.535f,1.43f,1.07f,body);
     Panel("Upper head plate",0,2.246f,1.43f,.41f,body);
     Panel("Left stile",-.558f,1.55f,.315f,.99f,body);
     Panel("Right stile",.558f,1.55f,.315f,.99f,body);
     Panel("Inspection window",0,1.557f,.813f,.974f,glass,.026f);
     Panel("Window sill",0,1.08f,.876f,.065f,frame,.14f);
     Panel("Window head",0,2.03f,.876f,.067f,frame,.14f);
     Panel("Pull edge",-side*.48f,1.11f,.06f,.295f,frame,.15f,-.08f);
     var col=Undo.AddComponent<BoxCollider>(leaf);col.center=new Vector3(0,1.226f,0);col.size=new Vector3(1.43f,2.452f,.115f);
     var driver=Undo.AddComponent<B4SlidingDoor>(leaf);driver.slideInWorld=Vector3.right*side*1.51f;driver.duration=.46f;
     Sign(label,x);return driver;
    }
    var l=Door("L",L,-1);var r=Door("R",U,1);
    foreach(var x in new[]{L,U}){
      string label=x==L?"L":"R";
      Box("Path "+label+" overhead practical",layout,new Vector3(x,4.806f,15.56f),new Vector3(.16f,.035f,1.42f),glow,false);
      var lamp=Make("Path "+label+" wide downward light",layout,new Vector3(x,4.63f,15.58f));var li=Undo.AddComponent<Light>(lamp);li.type=LightType.Point;li.intensity=2.7f;li.range=4.9f;li.color=new Color(.94f,.966f,1);li.cookie=lighting;
      Box("Path "+label+" wall rib",layout,new Vector3(x+(x==L?-.91f:.91f),3.09f,15.56f),new Vector3(.08f,3.18f,.13f),frame,false);
    }
    Make("T04 P2 prediction anchor | 5 m from doors",layout,new Vector3(-3.15f,3.12f,Z-5f));
    var view=Make("T04 fixed inspection camera",layout,new Vector3(-3.15f,3.13f,10.57f));view.transform.rotation=Quaternion.LookRotation(new Vector3(-3.15f,3.02f,Z)-view.transform.position);
    var hit=Make("T04 arrival | enter fixed view",layout,new Vector3(-3.15f,2.49f,11.38f));
    var trig=Undo.AddComponent<BoxCollider>(hit);trig.isTrigger=true;trig.size=new Vector3(3.98f,1.97f,.62f);
    Undo.AddComponent<B4Task04Junction>(hit).Configure(view.transform,l,r);
    Make("T05 handoff | paths rejoin before next corridor",layout,new Vector3(-3.15f,2.20f,17.53f));
    Physics.SyncTransforms();
    bool Verify(B4SlidingDoor d){
      Vector3 closed=d.transform.position;bool ok=Physics.Raycast(new Vector3(closed.x,3.12f,12.48f),Vector3.forward,out var h,2.0f,~0,QueryTriggerInteraction.Ignore)&&h.collider.GetComponentInParent<B4SlidingDoor>()==d;
      d.transform.position=closed+d.slideInWorld;Physics.SyncTransforms();
      bool clear=!Physics.CapsuleCast(new Vector3(closed.x,1.84f,12.55f),new Vector3(closed.x,2.94f,12.55f),.27f,Vector3.forward,5.46f,~0,QueryTriggerInteraction.Ignore);
      bool grounded=Physics.Raycast(new Vector3(closed.x,2.05f,17.5f),Vector3.down,.8f,~0,QueryTriggerInteraction.Ignore);
      d.transform.position=closed;Physics.SyncTransforms();
      File.AppendAllText(R,$"{d.name}: selectable={ok} openPathClear={clear} ground={grounded}\n");
      return ok&&clear&&grounded;
    }
    File.WriteAllText(R,"T04 corridor check\n");
    bool passL=Verify(l),passR=Verify(r);
    if(!passL||!passR)throw new Exception("Closed-door hit or capsule traversal failed. "+File.ReadAllText(R));
    EditorSceneManager.MarkSceneDirty(sc);if(!EditorSceneManager.SaveScene(sc))throw new Exception("Scene was not saved.");
    Undo.CollapseUndoOperations(group);
    File.AppendAllText(R,"Saved=true; original room/door objects kept inactive; existing next gate preserved; fixed-click wired\n");
    try{Capture(src,view.transform.position,view.transform.rotation,"Library/B4Task04Front.png");Capture(src,new Vector3(L,3.11f,15.35f),Quaternion.LookRotation(new Vector3(.33f,-.04f,1)),"Library/B4Task04Merge.png");}catch(Exception e){File.AppendAllText(R,e.Message);}
   }catch {Undo.RevertAllDownToGroup(group);throw;}
  }
  static void Capture(Camera source,Vector3 pos,Quaternion rot,string file){
   var o=new GameObject("T04 QA camera"){hideFlags=HideFlags.HideAndDontSave};var c=o.AddComponent<Camera>();c.CopyFrom(source);c.enabled=false;c.aspect=16f/9f;c.fieldOfView=62;c.transform.SetPositionAndRotation(pos,rot);
   var data=c.GetUniversalAdditionalCameraData();data.renderPostProcessing=true;data.requiresDepthTexture=true;
   var rt=RenderTexture.GetTemporary(960,540,24,RenderTextureFormat.ARGB32);var active=RenderTexture.active;Texture2D t=null;
   try{RenderPipeline.SubmitRenderRequest(c,new RenderPipeline.StandardRequest{destination=rt});RenderTexture.active=rt;t=new Texture2D(960,540,TextureFormat.RGB24,false);t.ReadPixels(new Rect(0,0,960,540),0,0);t.Apply();File.WriteAllBytes(file,t.EncodeToPNG());}
   finally{RenderTexture.active=active;RenderTexture.ReleaseTemporary(rt);if(t)UnityEngine.Object.DestroyImmediate(t);UnityEngine.Object.DestroyImmediate(o);}
  }
 }
}
