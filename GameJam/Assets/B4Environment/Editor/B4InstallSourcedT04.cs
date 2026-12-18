using System;using System.IO;using System.Linq;using UnityEngine;using UnityEngine.Rendering;using UnityEngine.Rendering.Universal;using UnityEngine.SceneManagement;using UnityEditor;using UnityEditor.SceneManagement;
namespace GameJam.B4.Editor{
public static class B4InstallSourcedT04
{
 const string S="Assets/Scenes/B4_FirstPerson.unity", A="Assets/B4Environment/Sourced/T04/", M="Assets/B4Environment/Materials/";
 [MenuItem("Tools/B4/Use Sourced Doors in T04")]
 public static void Apply(){
  if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play first.");
  var sc=SceneManager.GetSceneByPath(S);if(!sc.isLoaded||sc.isDirty)throw new Exception("Save B4_FirstPerson before applying sourced assets.");
  var root=sc.GetRootGameObjects().Single(o=>o.name=="T04 | Glass Door Junction");
  if(root.transform.Find("Sourced CC0 models"))throw new Exception("Sourced assets already installed.");
  var moving=root.GetComponentsInChildren<B4SlidingDoor>();if(moving.Length!=2)throw new Exception("Expected two doors.");
  var leaf=AssetDatabase.LoadAssetAtPath<GameObject>(A+"Tevy_SteelSecurityDoor_Leaf.fbx");
  var frame=AssetDatabase.LoadAssetAtPath<GameObject>(A+"Tevy_SteelSecurityDoor_Frame.fbx");
  var hatch=AssetDatabase.LoadAssetAtPath<GameObject>(A+"Tevy_InspectionHatch.fbx");
  Material Mat(string n)=>AssetDatabase.LoadAssetAtPath<Material>(M+n+".mat");
  var glass=Mat("B4_ObservationGlass");var metal=Mat("B4_SlidingDoor");var trim=Mat("B4_DarkSlateMetal");
  if(!leaf||!frame||!hatch||!glass||!metal||!trim)throw new Exception("FBX models or existing materials are not loaded.");
  if(!File.Exists("Library/B4_FirstPerson_BeforeSourcedT04.unity"))File.Copy(S,"Library/B4_FirstPerson_BeforeSourcedT04.unity");
  Undo.IncrementCurrentGroup();int grp=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Replace T04 placeholder assets with licensed models");
  try{
   var bucket=new GameObject("Sourced CC0 models");Undo.RegisterCreatedObjectUndo(bucket,"T04 sourced");Undo.SetTransformParent(bucket.transform,root.transform,"T04 sourced");
   int visiblePanes=0;
   void Fit(GameObject model,Transform parent,string n,Vector3 center,Vector3 dims,Material fallback,bool preserveGlass){
    var holder=new GameObject(n);Undo.RegisterCreatedObjectUndo(holder,"T04 sourced");Undo.SetTransformParent(holder.transform,parent,"T04 sourced");holder.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
    var go=(GameObject)PrefabUtility.InstantiatePrefab(model,holder.transform);Undo.RegisterCreatedObjectUndo(go,"T04 FBX instance");
    var rs=go.GetComponentsInChildren<MeshRenderer>();if(rs.Length==0)throw new Exception("No imported meshes in "+n);
    Bounds B(){var b=rs[0].bounds;foreach(var q in rs)b.Encapsulate(q.bounds);return b;}
    var bounds=B();
    if(Mathf.Min(bounds.size.x,Mathf.Min(bounds.size.y,bounds.size.z))<.0001f)throw new Exception("Invalid source size: "+n+" "+bounds);
    holder.transform.localScale=new Vector3(dims.x/bounds.size.x,dims.y/bounds.size.y,dims.z/bounds.size.z);holder.transform.position+=center-B().center;
    foreach(var mr in rs){
     var s=mr.sharedMaterials;
     for(int k=0;k<s.Length;k++){bool pane=preserveGlass&&s[k]&&s[k].name.IndexOf("glass",StringComparison.OrdinalIgnoreCase)>=0;s[k]=pane?glass:fallback;if(pane)visiblePanes++;}
     mr.sharedMaterials=s;PrefabUtility.RecordPrefabInstancePropertyModifications(mr);
    }
   }
   void Hide(Renderer r){Undo.RecordObject(r,"Keep placeholder collider only");r.enabled=false;}
   foreach(var d in moving){
    var p=d.transform.position;var id=p.x<-3.15?"L":"R";
    foreach(var m in d.GetComponentsInChildren<MeshRenderer>())Hide(m);
    foreach(var m in root.GetComponentsInChildren<MeshRenderer>().Where(r=>r.transform.parent==root.transform&&r.name.StartsWith(id+" ")&&(r.name.Contains("frame upright")||r.name.Contains("crossbar")||r.name.Contains("threshold"))))Hide(m);
    Fit(frame,bucket.transform,"Tevy "+id+" frame",p+new Vector3(0,1.277f,0),new Vector3(1.66f,2.55f,.254f),trim,false);
    Fit(leaf,d.transform,"Tevy "+id+" moving leaf",p+new Vector3(0,1.240f,-.035f),new Vector3(1.44f,2.478f,.239f),metal,true);
   }
   foreach(var r in root.GetComponentsInChildren<MeshRenderer>().Where(m=>m.name.StartsWith("Locked inspection hatch")||m.name=="Hatch inset"||m.name=="Hatch pull"))Hide(r);
   Fit(hatch,bucket.transform,"Tevy inspection hatch | locked in T04",new Vector3(-3.15f,1.82f,13.758f),new Vector3(.548f,.582f,.152f),trim,false);
   if(visiblePanes!=2)throw new Exception("Expected two original glass slots, found "+visiblePanes);
   Physics.SyncTransforms();
   bool Verify(B4SlidingDoor d){
    var p=d.transform.position;bool hit=Physics.Raycast(new Vector3(p.x,3.10f,12.45f),Vector3.forward,out var h,2f,~0,QueryTriggerInteraction.Ignore)&&h.collider.GetComponentInParent<B4SlidingDoor>()==d;
    d.transform.position=p+d.slideInWorld;Physics.SyncTransforms();
    bool clear=!Physics.CapsuleCast(new Vector3(p.x,1.84f,12.55f),new Vector3(p.x,2.94f,12.55f),.27f,Vector3.forward,5.46f,~0,QueryTriggerInteraction.Ignore);
    d.transform.position=p;Physics.SyncTransforms();return hit&&clear;
   }
   if(moving.Any(d=>!Verify(d)))throw new Exception("Physics while open/closed failed.");
   EditorSceneManager.MarkSceneDirty(sc);if(!EditorSceneManager.SaveScene(sc))throw new Exception("Could not save B4_FirstPerson.");
   Undo.CollapseUndoOperations(grp);File.WriteAllText("Library/B4Task04Sourced.txt","saved; two sourced steel frames and sliding leaves, two transparent glass slots, sourced hatch, both route colliders passed");
   try{Shot(sc);}catch(Exception e){File.AppendAllText("Library/B4Task04Sourced.txt","\nImage: "+e.Message);}
  }catch{Undo.RevertAllDownToGroup(grp);throw;}
 }
 static void Shot(Scene sc){
  var src=sc.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Camera>()).First(c=>c.CompareTag("MainCamera"));
  var t=sc.GetRootGameObjects().Single(x=>x.name=="T04 | Glass Door Junction").transform.Find("T04 fixed inspection camera");
  var o=new GameObject("Sourced T04 QA camera"){hideFlags=HideFlags.HideAndDontSave};var c=o.AddComponent<Camera>();c.CopyFrom(src);c.enabled=false;c.aspect=16f/9;c.fieldOfView=62;c.transform.SetPositionAndRotation(t.position,t.rotation);
  var cd=c.GetUniversalAdditionalCameraData();cd.renderPostProcessing=true;cd.requiresDepthTexture=true;
  var rt=RenderTexture.GetTemporary(1280,720,24,RenderTextureFormat.ARGB32);var old=RenderTexture.active;Texture2D im=null;
  try{RenderPipeline.SubmitRenderRequest(c,new RenderPipeline.StandardRequest{destination=rt});RenderTexture.active=rt;im=new Texture2D(1280,720,TextureFormat.RGB24,false);im.ReadPixels(new Rect(0,0,1280,720),0,0);im.Apply();File.WriteAllBytes("Library/B4Task04Sourced.png",im.EncodeToPNG());}
  finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);if(im)UnityEngine.Object.DestroyImmediate(im);UnityEngine.Object.DestroyImmediate(o);}
 }
}}
