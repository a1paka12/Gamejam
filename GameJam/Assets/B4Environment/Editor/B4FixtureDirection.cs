using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace GameJam.B4.Editor {
[InitializeOnLoad] public static class B4FixtureDirection {
 const string F="Library/B4FixtureDirection.request", Report="Library/B4FixtureDirection.json";
 const string ScenePath="Assets/Scenes/B4_FirstPerson.unity", Base="Assets/B4Environment";
 static B4FixtureDirection(){if(File.Exists(F))EditorApplication.update+=Tick;}
 static void Tick(){
   if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating||!File.Exists(F))return;
   EditorApplication.update-=Tick;File.Delete(F);Apply();
 }
 [Serializable] class Evidence {
  public bool saved,lobbyAmbientUnchanged,lobbyOldLightsUnchanged;
  public int groupedFixtures,disabledFill,disabledDuplicates,markedFixtureCount,newSpots,backroomLights;
  public float intensityMultiplier=2f;
  public string[] markedFixtures, views;
 }
 [MenuItem("Tools/B4/Apply Fixture Direction and Brightness")]
 public static void Apply(){
  try{Run();}catch(Exception e){File.WriteAllText(Report,e.ToString());Debug.LogException(e);if(Application.isBatchMode)throw;}
 }
 static string Norm(string n)=>n.ToLowerInvariant().Replace("_"," ");
 static Cubemap Cookie(){
  string path=Base+"/Lighting/B4_LongPracticalDownward.asset";
  var c=AssetDatabase.LoadAssetAtPath<Cubemap>(path);if(c)return c;
  const int d=64;
  c=new Cubemap(d,TextureFormat.RGBA32,false){name="B4 elongated downward practical",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
  for(int f=0;f<6;f++){
   var pixels=new Color[d*d];
   for(int y=0;y<d;y++)for(int x=0;x<d;x++){
    float u=2*(x+.5f)/d-1,v=2*(y+.5f)/d-1;
    Vector3 k=f==0?new Vector3(1,-v,-u):f==1?new Vector3(-1,-v,u):f==2?new Vector3(u,1,v):f==3?new Vector3(u,-1,-v):f==4?new Vector3(u,-v,1):new Vector3(-u,-v,-1);
    float down=Mathf.Max(-k.y,.001f);
    float ellipse=Mathf.Sqrt(Mathf.Pow(k.x/(down*.84f),2)+Mathf.Pow(k.z/(down*1.72f),2));
    float w=k.y>=0?0:1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.27f,1.33f,ellipse));
    pixels[y*d+x]=new Color(w,w,w,w);
   }c.SetPixels(pixels,(CubemapFace)f);
  }
  c.Apply();AssetDatabase.CreateAsset(c,path);return c;
 }
 static void Direction(Light l,Vector3 axis,Cubemap map,float power,float range){
  l.type=LightType.Point;l.cookie=map;l.intensity=power;l.range=range;l.shadows=LightShadows.None;
  l.transform.rotation=Quaternion.LookRotation(axis,Vector3.up);
  l.color=new Color(.949f,.972f,1f);
 }
 static void Run(){
  var scene=SceneManager.GetSceneByPath(ScenePath);
  if(!scene.isLoaded){if(!Application.isBatchMode&&SceneManager.GetActiveScene().isDirty)throw new Exception("Save any edits in the current Unity scene before applying.");scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);}
  if(scene.isDirty)throw new Exception("The scene contains unsaved changes; no changes were made.");
  SceneManager.SetActiveScene(scene);
  string backup="Library/B4_FirstPerson_BeforeFixtureDirection.unity";
  if(!File.Exists(backup))File.Copy(ScenePath,backup);
  var rs=scene.GetRootGameObjects();
  var env=rs.Single(x=>x.name.StartsWith("B4 ")&&x.name.Contains("Control Rooms"));
  var strip=rs.Single(x=>x.name=="B4 Strip Light and Local Haze");
  var shape=rs.Single(x=>x.name=="B4 Motivated Light Pools");
  if(rs.Any(x=>x.name=="B4 Continuous Practical Fixtures"))throw new Exception("Fixture adjustment has already been applied; no values were doubled again.");
  var src=rs.SelectMany(x=>x.GetComponentsInChildren<Camera>()).First(x=>x.CompareTag("MainCamera"));
  var views=new (string,Vector3,Vector3)[]{
    ("Corridor",new Vector3(-3.15f,3.12f,8.8f),new Vector3(-3.15f,3.2f,14.6f)),
    ("Control",new Vector3(-7.16f,3.08f,16.22f),new Vector3(-10.62f,3.06f,16.22f)),
    ("LongCorridor",new Vector3(-3.15f,3.14f,43.9f),new Vector3(-3.15f,3.32f,51.0f)),
    ("LobbyCeiling",new Vector3(-4.06f,3.15f,-9.05f),new Vector3(-3.25f,4.4f,-12.9f))
  };
  foreach(var v in views)Capture(src,v.Item2,v.Item3,"Library/B4PracticalBefore"+v.Item1+".png");
  var ev=new Evidence();var amb=RenderSettings.ambientLight;
  var lobby=rs.SelectMany(x=>x.GetComponentsInChildren<Light>(true)).Where(x=>x.transform.position.z<5f).ToArray();
  var lobbyOld=lobby.Select(x=>(x.intensity,x.enabled)).ToArray();
  var container=new GameObject("B4 Continuous Practical Fixtures");
  var map=Cookie();
  var emitPath=Base+"/Materials/B4_ContinuousPracticalDiffuser.mat";var emit=AssetDatabase.LoadAssetAtPath<Material>(emitPath);
  var diffuser=AssetDatabase.LoadAssetAtPath<Material>(Base+"/Materials/B4_Ceiling_Diffuser.mat");
  if(!diffuser)throw new Exception("Original fixture lens is missing.");
  if(!emit){emit=new Material(diffuser){name="B4 Continuous Practical Diffuser"};AssetDatabase.CreateAsset(emit,emitPath);}
  emit.EnableKeyword("_EMISSION");emit.SetColor("_EmissionColor",new Color(.82f,.89f,.98f)*1.35f);EditorUtility.SetDirty(emit);
  var meshes=env.GetComponentsInChildren<MeshRenderer>(true);
  var strips=strip.transform.Cast<Transform>().Where(x=>x.name.StartsWith("Strip ")).ToArray();
  var old=rs.Where(r=>r!=strip&&r!=shape).SelectMany(r=>r.GetComponentsInChildren<Light>(true)).Where(l=>l.enabled&&l.transform.position.z>5f).ToArray();
  var fixtures=new List<(Vector3,Light)>();
  void Dress(MeshRenderer r){if(!r)return;var ms=r.sharedMaterials;bool any=false;for(int i=0;i<ms.Length;i++)if(ms[i]==diffuser){ms[i]=emit;any=true;}if(any){r.sharedMaterials=ms;PrefabUtility.RecordPrefabInstancePropertyModifications(r);}}
  Light Consolidate(Light[] sources,Vector3 axis,float cap){
   var c=sources[sources.Length/2];float total=sources.Where(x=>x.enabled).Sum(x=>x.intensity);
   foreach(var t in sources)if(t!=c&&t.enabled){t.enabled=false;ev.disabledDuplicates++;}
   Direction(c,axis,map,Mathf.Min(total,cap)*ev.intensityMultiplier,6.25f);
   ev.groupedFixtures++;fixtures.Add((c.transform.position,c));return c;
  }
  foreach(var tr in strips){
   var ls=tr.GetComponentsInChildren<Light>(true);if(ls.Length!=3||tr.position.z<=5f)continue;
   var axis=(ls[2].transform.position-ls[0].transform.position).normalized;
   var part=tr.name.Substring(tr.name.IndexOf('•')+1).Trim();
   var rr=meshes.FirstOrDefault(m=>m.name==part);
   if(rr)Dress(rr);else foreach(var m in tr.GetComponentsInChildren<MeshRenderer>())Dress(m);
   Consolidate(ls,axis,3f);
  }
  var shapes=shape.GetComponentsInChildren<Light>(true).Where(x=>x.transform.position.z>5f).ToArray();
  foreach(var prefix in new[]{"Entrance key strip","Door threshold strip"}){
   var sources=shapes.Where(x=>x.name.StartsWith(prefix)).OrderBy(x=>x.transform.position.z).ToArray();if(sources.Length!=3)continue;
   var c=Consolidate(sources,Vector3.forward,2.7f);
   var bar=shape.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(m=>m.name.StartsWith(prefix));
   if(bar){
    Physics.SyncTransforms();
    if(Physics.Raycast(new Vector3(c.transform.position.x,3.74f,c.transform.position.z),Vector3.up,out var hit,2f,~0,QueryTriggerInteraction.Ignore)){
      float y=hit.point.y;bar.transform.position=new Vector3(c.transform.position.x,y-.021f,c.transform.position.z);c.transform.position=new Vector3(c.transform.position.x,y-.18f,c.transform.position.z);
    }else{
      bar.transform.position=new Vector3(c.transform.position.x,4.39f,c.transform.position.z);c.transform.position=new Vector3(c.transform.position.x,4.22f,c.transform.position.z);
    }
    Dress(bar);
   }
  }
  foreach(var l in old.Concat(shapes.Where(l=>l.name=="Door soft side bounce"||l.name=="Control counter reflection sheet"||l.name=="Control monitor blue edge"))){
   var n=Norm(l.name);var pos=l.transform.position;
   if(n.Contains("backroom neutral light")||n.Contains("soft light beyond glass")){l.intensity*=2;ev.backroomLights++;continue;}
   if(!(n.Contains("corridor")||n.Contains("observation room")||n.Contains("lobby key")||n.Contains("door soft side bounce")||n.Contains("counter reflection")||n.Contains("monitor blue edge")))continue;
   var target=fixtures.OrderBy(x=>Vector3.Distance(pos,x.Item1)).First();
   float dist=Vector3.Distance(pos,target.Item1);
   if(dist>4.9f){l.intensity*=2;continue;}
   target.Item2.intensity+=l.intensity*2f;
   l.enabled=false;ev.disabledFill++;
  }
  // Direct light follows the exact lens mesh on the original lobby ceiling luminaires.
  var names=new List<string>();
  foreach(var r in meshes.Where(r=>Norm(r.name).StartsWith("ceiling light")&&r.bounds.center.z<5f&&r.bounds.center.x>-7.35f&&r.bounds.center.y>4.25f)){
   var b=r.bounds;if(!r.sharedMaterials.Contains(diffuser))continue;
   Dress(r);
   var g=new GameObject(r.name+" | downward practical");g.transform.SetParent(container.transform);
   g.transform.position=new Vector3(b.center.x,b.min.y-.10f,b.center.z);
   Direction(g.AddComponent<Light>(),b.size.x>b.size.z?Vector3.right:Vector3.forward,map,.72f,4.7f);
   names.Add(r.name+" "+b.center.ToString("F2"));
  }
  ev.markedFixtures=names.ToArray();ev.markedFixtureCount=names.Count;
  ev.newSpots=container.GetComponentsInChildren<Light>().Count(x=>x.type==LightType.Spot);
  ev.lobbyAmbientUnchanged=RenderSettings.ambientLight==amb;
  ev.lobbyOldLightsUnchanged=lobby.Select(x=>(x.intensity,x.enabled)).SequenceEqual(lobbyOld);
  if(ev.groupedFixtures<20||ev.markedFixtureCount==0||!ev.lobbyAmbientUnchanged||!ev.lobbyOldLightsUnchanged)throw new Exception("Fixture validation failed: "+JsonUtility.ToJson(ev));
  EditorSceneManager.MarkSceneDirty(scene);ev.saved=EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
  var shots=new List<string>();foreach(var v in views){var f="Library/B4PracticalAfter"+v.Item1+".png";try{Capture(src,v.Item2,v.Item3,f);shots.Add(v.Item1);}catch(Exception e){Debug.LogException(e);}}
  ev.views=shots.ToArray();File.WriteAllText(Report,JsonUtility.ToJson(ev,true));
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
