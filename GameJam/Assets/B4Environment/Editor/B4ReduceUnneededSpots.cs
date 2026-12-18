using System;using System.IO;using System.Linq;using System.Collections.Generic;using UnityEngine;using UnityEngine.Rendering;using UnityEngine.Rendering.Universal;using UnityEngine.SceneManagement;using UnityEditor;using UnityEditor.SceneManagement;
namespace GameJam.B4.Editor{
[InitializeOnLoad] static class B4ReduceUnneededSpots{
 const string F="Library/B4ReduceUnneededSpots.request",R="Library/B4ReduceUnneededSpots.txt",P="Assets/B4Environment/Lighting/";
 static B4ReduceUnneededSpots(){if(File.Exists(F))EditorApplication.update+=Poll;}
 static void Poll(){if(Application.isPlaying||EditorApplication.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating||!File.Exists(F))return;EditorApplication.update-=Poll;File.Delete(F);try{Run();}catch(Exception e){File.WriteAllText(R,e.ToString());Debug.LogException(e);}}
 [MenuItem("Tools/B4/Replace Redundant Cone Lights")]
 static void Run(){
   var sc=SceneManager.GetSceneByPath("Assets/Scenes/B4_FirstPerson.unity");if(!sc.isLoaded||sc.isDirty)throw new Exception("Open and save B4_FirstPerson first.");
   if(!File.Exists("Library/B4_FirstPerson_BeforeSpotReview.unity"))File.Copy(sc.path,"Library/B4_FirstPerson_BeforeSpotReview.unity");
   var roots=sc.GetRootGameObjects();
   var env=roots.Single(x=>x.name.StartsWith("B4 ")&&x.name.Contains("Control Rooms"));
   var src=roots.SelectMany(o=>o.GetComponentsInChildren<Camera>()).First(c=>c.CompareTag("MainCamera"));
   var lights=roots.SelectMany(o=>o.GetComponentsInChildren<Light>()).Where(l=>l.enabled&&l.lightmapBakeType!=LightmapBakeType.Baked&&l.type==LightType.Spot).ToArray();
   var cookie=AssetDatabase.LoadAssetAtPath<Cubemap>(P+"B4_DownwardSoftRect.asset");if(!cookie)throw new Exception("Downward cookie unavailable.");
   var target=roots.Single(x=>x.name=="B4 Continuous Practical Fixtures").GetComponentsInChildren<Light>().Single(x=>x.name.StartsWith("Ceiling_Light_01"));
   var rails=env.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name=="PLACEHOLDER_Robot_2").Select(r=>r.bounds).First();
   var lenses=env.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name.Replace("_"," ").IndexOf("ceiling light",StringComparison.OrdinalIgnoreCase)>=0).ToArray();
   var notes=new List<string>();int c=0,d=0;var ambient=RenderSettings.ambientLight;
   var original=lights.Length;if(original<8)throw new Exception("No unreviewed fixtures.");
   var views=new (string,Vector3,Vector3)[]{("Lobby",new Vector3(-4.0f,3.12f,-6.2f),new Vector3(-4.0f,3.5f,-13.6f)),("Lens",target.transform.position+new Vector3(-1.15f,-1.63f,-2.75f),target.transform.position+new Vector3(0,-.38f,.46f)),("LobbyDesk",new Vector3(-4.58f,3.15f,-10.45f),new Vector3(-7.03f,3.1f,-10.45f))};
   foreach(var v in views)Capture(src,v.Item2,v.Item3,"Library/B4SpotBefore"+v.Item1+".png");
   foreach(var l in lights){
    var p=l.transform.position;float down=-l.transform.forward.y;string details=$"{l.name}; {p.ToString("F2")}; down={down:F2}";
    float Flat(Vector3 a,Vector3 b)=>Vector2.Distance(new Vector2(a.x,a.z),new Vector2(b.x,b.z));
    if(Flat(target.transform.position,p)<.32f && Mathf.Abs(p.y-target.transform.position.y)<.65f){
     l.enabled=false;d++;notes.Add("duplicate next to marked lens, disabled: "+details);continue;
    }
    var rr=lenses.OrderBy(r=>Flat(r.bounds.center,p)).FirstOrDefault();
    bool sameRail=Mathf.Abs(p.x-rails.center.x)<1.05f&&p.z>=rails.min.z&&p.z<=rails.max.z;
    bool lens=rr&&rr.bounds.center.y>4.0f&&rr.bounds.size.y<.65f&&Flat(rr.bounds.center,p)<.73f&&Mathf.Max(rr.bounds.size.x,rr.bounds.size.z)>.65f;
    bool row=p.z>=-2f&&p.z<2f&&p.y>4.45f&&p.x<-2.9f&&p.x>-6.0f;
    if(p.y>4.15f&&((down>.62f&&(lens||row||sameRail))||down>.83f&&p.x<-7.55f&&p.x>-10.8f)){
     bool isX=lens&&rr.bounds.size.x>rr.bounds.size.z;
     l.type=LightType.Point;l.cookie=cookie;l.range=Mathf.Min(l.range,5.7f);l.transform.rotation=Quaternion.LookRotation(isX?Vector3.right:Vector3.forward,Vector3.up);
     c++;notes.Add("soft rectangular/downward: "+details+" / "+(lens?rr.name:row?"entrance ceiling row":sameRail?"original linear rail":"control desk ceiling"));
    }else notes.Add("preserved aimed/accent light: "+details);
   }
   if(RenderSettings.ambientLight!=ambient||c+d==0)throw new Exception("No validated changes or ambient changed.");
   EditorSceneManager.MarkSceneDirty(sc);bool saved=EditorSceneManager.SaveScene(sc);AssetDatabase.SaveAssets();
   foreach(var v in views)Capture(src,v.Item2,v.Item3,"Library/B4SpotAfter"+v.Item1+".png");
   File.WriteAllText(R,$"saved={saved}; audited={original}; replaced={c}; duplicateDisabled={d}; remainingSpots={original-c-d}; lobbyAmbientUnchanged=True\n"+string.Join("\n",notes));
 }
 static void Capture(Camera src,Vector3 from,Vector3 to,string file){
  var go=new GameObject("Fixture QA camera"){hideFlags=HideFlags.HideAndDontSave};var cam=go.AddComponent<Camera>();cam.CopyFrom(src);cam.enabled=false;cam.aspect=16f/9f;cam.fieldOfView=66;
  cam.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.EveryFrame);cam.GetUniversalAdditionalCameraData().volumeLayerMask=src.GetUniversalAdditionalCameraData().volumeLayerMask;cam.GetUniversalAdditionalCameraData().renderPostProcessing=true;cam.GetUniversalAdditionalCameraData().requiresDepthTexture=true;
  cam.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from,Vector3.up));
  var rt=RenderTexture.GetTemporary(960,540,24,RenderTextureFormat.ARGB32);var old=RenderTexture.active;Texture2D t=null;
  try{RenderPipeline.SubmitRenderRequest(cam,new RenderPipeline.StandardRequest{destination=rt});RenderTexture.active=rt;
   t=new Texture2D(960,540,TextureFormat.RGB24,false);t.ReadPixels(new Rect(0,0,960,540),0,0);t.Apply();File.WriteAllBytes(file,t.EncodeToPNG());}
  finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);if(t)UnityEngine.Object.DestroyImmediate(t);UnityEngine.Object.DestroyImmediate(go);}
 }


}}
