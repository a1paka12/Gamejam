using System;using System.IO;using System.Linq;using UnityEngine;using UnityEngine.Rendering;using UnityEngine.Rendering.Universal;using UnityEngine.SceneManagement;using UnityEditor;using UnityEditor.SceneManagement;
namespace GameJam.B4.Editor{
[InitializeOnLoad] static class B4PracticalCalibration {
 const string Flag="Library/B4PracticalCalibration.request"; const string Path="Assets/B4Environment";
 static B4PracticalCalibration(){if(File.Exists(Flag))EditorApplication.update+=Poll;}
 static void Poll(){if(Application.isPlaying||EditorApplication.isPlaying||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode||!File.Exists(Flag))return;EditorApplication.update-=Poll;File.Delete(Flag);try{Run();}catch(Exception e){File.WriteAllText("Library/B4PracticalCalibration.txt",e.ToString());Debug.LogException(e);}}
 [MenuItem("Tools/B4/Calibrate Practical Light Spread")]
 static void Run(){
  var sc=SceneManager.GetSceneByPath("Assets/Scenes/B4_FirstPerson.unity");if(!sc.isLoaded||sc.isDirty)throw new Exception("Open and save B4_FirstPerson first.");
  var roots=sc.GetRootGameObjects();
  if(roots.Any(x=>x.name=="B4 Corridor and Control Exposure"))throw new Exception("Calibration already saved.");
  var emit=AssetDatabase.LoadAssetAtPath<Material>(Path+"/Materials/B4_ContinuousPracticalDiffuser.mat");
  if(!emit)throw new Exception("Missing fixture lens");
  var unlit=Shader.Find("Universal Render Pipeline/Unlit");if(!unlit)throw new Exception("URP Unlit not found");
  emit.shader=unlit;emit.SetColor("_BaseColor",new Color(1.37f,1.46f,1.55f));EditorUtility.SetDirty(emit);
  var oldMap=AssetDatabase.LoadAssetAtPath<Cubemap>(Path+"/Lighting/B4_LongPracticalDownward.asset");
  const int d=64;var wide=new Cubemap(d,TextureFormat.RGBA32,false){name="Practical rectangular falloff with soft bounce",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
  var aPath=Path+"/Lighting/B4_PracticalWideSoft.asset";
  for(int f=0;f<6;f++){var pixels=new Color[d*d];for(int y=0;y<d;y++)for(int x=0;x<d;x++){
   float u=2*(x+.5f)/d-1,v=2*(y+.5f)/d-1;
   Vector3 q=(f==0?new Vector3(1,-v,-u):f==1?new Vector3(-1,-v,u):f==2?new Vector3(u,1,v):f==3?new Vector3(u,-1,-v):f==4?new Vector3(u,-v,1):new Vector3(-u,-v,-1)).normalized;
   float ax=q.x,az=q.z,dy=-q.y;
   float shape=Mathf.Sqrt(ax*ax/(.92f*.92f)+az*az/(1.55f*1.55f));
   float core=(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,1.05f,shape)))*Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.26f,.60f,dy));
   float diffuse=.23f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.55f,.6f,dy));
   float w=Mathf.Clamp01(core*.76f+diffuse);
   pixels[y*d+x]=new Color(w,w,w,w);
  }wide.SetPixels(pixels,(CubemapFace)f);}
  wide.Apply();var persisted=AssetDatabase.LoadAssetAtPath<Cubemap>(aPath);if(persisted){UnityEngine.Object.DestroyImmediate(wide);wide=persisted;}else AssetDatabase.CreateAsset(wide,aPath);
  var strips=roots.Single(r=>r.name=="B4 Strip Light and Local Haze");var shapeGroup=roots.Single(r=>r.name=="B4 Motivated Light Pools");
  Physics.SyncTransforms();int n=0,moved=0;
  foreach(var l in strips.GetComponentsInChildren<Light>().Concat(shapeGroup.GetComponentsInChildren<Light>()).Where(l=>l.enabled&&l.cookie==oldMap&&l.transform.position.z>5)){
   l.cookie=wide;l.range=7f;n++;
   var parent=l.transform.parent;var bar=parent.name.StartsWith("Strip ")?parent.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(m=>m.name=="Linear diffuser"):null;
   if(!bar)continue;
   var p=l.transform.position;if(Physics.Raycast(new Vector3(p.x,3.59f,p.z),Vector3.up,out var hit,2.4f,~0,QueryTriggerInteraction.Ignore)){
    float y=hit.point.y;bar.transform.position=new Vector3(p.x,y-.024f,p.z);l.transform.position=new Vector3(p.x,y-.17f,p.z);bar.sharedMaterial=emit;moved++;
   }
  }
  var root=new GameObject("B4 Corridor and Control Exposure");
  var vpPath=Path+"/Lighting/B4_CorridorInteriorGrade.asset";var vp=AssetDatabase.LoadAssetAtPath<VolumeProfile>(vpPath);if(!vp){vp=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(vp,vpPath);}
  if(!vp.TryGet<ColorAdjustments>(out var col)){col=vp.Add<ColorAdjustments>(false);AssetDatabase.AddObjectToAsset(col,vp);}col.postExposure.Override(.86f);EditorUtility.SetDirty(vp);EditorUtility.SetDirty(col);
  void Zone(string name,Vector3 center,Vector3 size){var g=new GameObject(name);g.transform.SetParent(root.transform);g.transform.position=center;var b=g.AddComponent<BoxCollider>();b.size=size;b.isTrigger=true;var v=g.AddComponent<Volume>();v.isGlobal=false;v.priority=31;v.blendDistance=1.05f;v.sharedProfile=vp;}
  Zone("Corridor and control rooms only",new Vector3(-12.0f,3.16f,54.3f),new Vector3(27.0f,3.25f,97f));
  var src=roots.SelectMany(x=>x.GetComponentsInChildren<Camera>()).First(x=>x.CompareTag("MainCamera"));
  var fxs=roots.Single(r=>r.name=="B4 Continuous Practical Fixtures").GetComponentsInChildren<Light>();
  var focus=fxs.Single(x=>x.name.StartsWith("Ceiling_Light_01")).transform.position;
  EditorSceneManager.MarkSceneDirty(sc);bool saved=EditorSceneManager.SaveScene(sc);AssetDatabase.SaveAssets();
  Capture(src,new Vector3(-3.15f,3.12f,8.8f),new Vector3(-3.15f,3.2f,14.6f),"Library/B4PracticalFinalCorridor.png");
  Capture(src,new Vector3(-7.16f,3.08f,16.22f),new Vector3(-10.62f,3.06f,16.22f),"Library/B4PracticalFinalControl.png");
  Capture(src,new Vector3(-3.15f,3.14f,43.9f),new Vector3(-3.15f,3.32f,51.0f),"Library/B4PracticalFinalLongCorridor.png");
  Capture(src,focus+new Vector3(-1.15f,-1.63f,-2.75f),focus+new Vector3(0,.05f,.46f),"Library/B4PracticalFinalLobbyCeiling.png");
  File.WriteAllText("Library/B4PracticalCalibration.txt",$"saved={saved}; elongatedLights={n}; ceilingDiffusersAligned={moved}; corridor/control local grade +0.86EV; existing lobby ambient retained");
 }
 static void Capture(Camera src,Vector3 from,Vector3 to,string file){
  var go=new GameObject("Fixture QA camera"){hideFlags=HideFlags.HideAndDontSave};var cam=go.AddComponent<Camera>();cam.CopyFrom(src);cam.enabled=false;cam.aspect=16f/9f;cam.fieldOfView=66;
  cam.GetUniversalAdditionalCameraData().renderPostProcessing=true;cam.GetUniversalAdditionalCameraData().requiresDepthTexture=true;
  cam.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from,Vector3.up));
  var rt=RenderTexture.GetTemporary(960,540,24,RenderTextureFormat.ARGB32);var old=RenderTexture.active;Texture2D t=null;
  try{RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;
   t=new Texture2D(960,540,TextureFormat.RGB24,false);t.ReadPixels(new Rect(0,0,960,540),0,0);t.Apply();File.WriteAllBytes(file,t.EncodeToPNG());}
  finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);if(t)UnityEngine.Object.DestroyImmediate(t);UnityEngine.Object.DestroyImmediate(go);}
 }

}}
