using System;using System.Linq;using System.IO;using UnityEngine;using UnityEngine.Rendering;using UnityEngine.Rendering.Universal;using UnityEngine.SceneManagement;using UnityEditor;using UnityEditor.SceneManagement;
namespace GameJam.B4.Editor{
[InitializeOnLoad] static class B4StripLightsAndFog {
 const string Flag="Library/B4StripLightsAndFog.request",Root="Assets/B4Environment";
 [Serializable]class Status{public int stripFixtures,stripPoints,volumetricLights,zones,existingLights;public bool saved,existingIntensitiesUnchanged,fogRendererAdded;public float density;public string phase;}
 static B4StripLightsAndFog(){if(File.Exists(Flag))EditorApplication.update+=Auto;}
 static Type Lookup(string n)=>AppDomain.CurrentDomain.GetAssemblies().Select(x=>x.GetType(n)).FirstOrDefault(t=>t!=null);
 static void Auto(){
  if(!File.Exists(Flag)||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;
  var fog=Lookup("VolumetricFogVolumeComponent");
  if(fog==null||!File.Exists("Library/B4AmbientFinal.json")||!File.ReadAllText("Library/B4AmbientFinal.json").TrimStart().StartsWith("{"))return;
  File.Delete(Flag);EditorApplication.update-=Auto;
  try{Run();}catch(Exception e){File.WriteAllText("Library/B4StripLightsAndFog.json",e.ToString());Debug.LogException(e);}
 }
 [MenuItem("Tools/B4/Apply Linear Lights and Haze")]
 static void Run(){
  var scene=SceneManager.GetSceneByPath("Assets/Scenes/B4_FirstPerson.unity");if(!scene.isLoaded)scene=EditorSceneManager.OpenScene("Assets/Scenes/B4_FirstPerson.unity",OpenSceneMode.Additive);
  SceneManager.SetActiveScene(scene);var roots=scene.GetRootGameObjects();var env=roots.Single(x=>x.name.StartsWith("B4 • Control Rooms"));
  var oldExtras=roots.Where(x=>x.name=="B4 Directional Practical Spill"||x.name=="B4 Strip Light and Local Haze").ToArray();
  var old=roots.Where(x=>!oldExtras.Contains(x)).SelectMany(x=>x.GetComponentsInChildren<Light>(true)).ToArray();var intensity=old.Select(x=>x.intensity).ToArray();
  foreach(var x in oldExtras)UnityEngine.Object.DestroyImmediate(x);
  var group=new GameObject("B4 Strip Light and Local Haze");var report=new Status{existingLights=old.Length,density=.016f,phase="strip and local haze"};
  RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.136f,.163f,.180f);
  var fogT=Lookup("VolumetricFogVolumeComponent");var extra=Lookup("VolumetricAdditionalLight");var featureT=Lookup("VolumetricFogRendererFeature");
  if(fogT==null||extra==null||featureT==null)throw new Exception("Downloaded shader is not compiled.");
  var renderer=AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");if(!renderer)throw new Exception("PC renderer missing");
  var feature=renderer.rendererFeatures.FirstOrDefault(f=>f&&f.GetType()==featureT);
  if(!feature){
    feature=(ScriptableRendererFeature)ScriptableObject.CreateInstance(featureT);feature.name="B4 Soft Volumetric Haze";AssetDatabase.AddObjectToAsset(feature,renderer);renderer.rendererFeatures.Add(feature);
    var so=new SerializedObject(renderer);var map=so.FindProperty("m_RendererFeatureMap");
    if(map!=null&&AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature,out string guid,out long id)){map.arraySize=renderer.rendererFeatures.Count;map.GetArrayElementAtIndex(map.arraySize-1).longValue=id;so.ApplyModifiedPropertiesWithoutUndo();}
    EditorUtility.SetDirty(renderer);
  }
  feature.SetActive(true);EditorUtility.SetDirty(feature);report.fogRendererAdded=renderer.rendererFeatures.Contains(feature);
  var profilePath=Root+"/Lighting/B4_LowDensityHaze.asset";var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
  if(!profile){profile=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(profile,profilePath);}
  var fog=profile.components.FirstOrDefault(x=>x&&x.GetType()==fogT);
  if(!fog){fog=profile.Add(fogT,false);AssetDatabase.AddObjectToAsset(fog,profile);}
  void Param<T>(string key,T v){if(fogT.GetField(key)?.GetValue(fog) is VolumeParameter<T> p)p.Override(v);}
  Param("enabled",true);Param("enableAdditionalLightsContribution",true);Param("enableMainLightContribution",false);Param("enableAPVContribution",false);Param("density",report.density);Param("distance",14f);Param("attenuationDistance",48f);Param("baseHeight",1.54f);Param("maximumHeight",4.66f);Param("maxSteps",24);Param("blurIterations",1);
  EditorUtility.SetDirty(fog);EditorUtility.SetDirty(profile);
  void Zone(string n,Vector3 center,Vector3 size){
    var o=new GameObject(n);o.transform.SetParent(group.transform,false);o.transform.position=center;
    var b=o.AddComponent<BoxCollider>();b.isTrigger=true;b.size=size;
    var v=o.AddComponent<Volume>();v.isGlobal=false;v.blendDistance=.48f;v.priority=22;v.sharedProfile=profile;report.zones++;
  }
  Zone("Faint haze • corridors and control stations",new Vector3(-5.65f,3.12f,51.9f),new Vector3(10.4f,3.05f,97.7f));
  Zone("Faint haze • original control desk",new Vector3(-9.15f,3.1f,-10.5f),new Vector3(4.45f,3.1f,4.9f));
  void Strip(string name,Vector3 center,Vector3 axis,float length,float total,Color color,bool scatter,bool bar){
    var root=new GameObject("Strip • "+name);root.transform.SetParent(group.transform,false);root.transform.position=center;
    for(int i=0;i<3;i++){
      var o=new GameObject("Diffuse "+(i+1));o.transform.SetParent(root.transform,false);o.transform.localPosition=axis*(length*(i-1)/3f);
      var l=o.AddComponent<Light>();l.type=LightType.Point;l.range=4.65f;l.color=color;l.intensity=total*(i==1?.40f:.30f);l.shadows=LightShadows.None;report.stripPoints++;
      if(scatter&&i==1){var v=o.AddComponent(extra);extra.GetProperty("Scattering")?.SetValue(v,.73f);extra.GetProperty("Anisotropy")?.SetValue(v,.25f);extra.GetProperty("Radius")?.SetValue(v,.37f);report.volumetricLights++;}
    }
    if(bar){
      var o=GameObject.CreatePrimitive(PrimitiveType.Cube);o.name="Linear diffuser";o.transform.SetParent(root.transform,false);o.transform.localPosition=Vector3.up*.075f;o.transform.localScale=new Vector3(.21f,.045f,length);
      UnityEngine.Object.DestroyImmediate(o.GetComponent<Collider>());var m=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/B4_Ceiling_Diffuser.mat");if(m)o.GetComponent<MeshRenderer>().sharedMaterial=m;
    }
    report.stripFixtures++;
  }
  foreach(var r in env.GetComponentsInChildren<MeshRenderer>(true)){
    var n=r.name.ToLowerInvariant().Replace("_"," ");var b=r.bounds;
    bool room=n.Contains("observation room")||n.StartsWith("ceiling light")&&b.center.x<-7.4f;
    bool corridor=n.Contains("corridor ceiling fixture");
    if(!(corridor||room&&(n.Contains("ceiling fixture")||n.Contains("interior luminaire")||n.StartsWith("ceiling light"))))continue;
    var p=b.center;p.y=Mathf.Clamp(b.min.y-.07f,4.23f,4.71f);
    var axis=b.size.x>b.size.z?Vector3.right:Vector3.forward;
    bool scat=report.volumetricLights<8&&(corridor||b.center.z>0);
    Strip(r.name,p,axis,Mathf.Clamp(Mathf.Max(b.size.x,b.size.z),.65f,1.8f),room?1.64f:1.90f,new Color(.91f,.95f,1f),scat,false);
  }
  foreach(var l in old.Where(x=>x.name.StartsWith("Corridor to Control")&&x.name.Contains("soft white"))){
    var p=l.transform.position;p.y=4.73f;Strip(l.name,p,Vector3.forward,1.2f,1.55f,new Color(.94f,.97f,1f),false,true);
  }
  var cam=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Camera>()).First(x=>x.CompareTag("MainCamera"));
  var data=cam.GetUniversalAdditionalCameraData();data.renderPostProcessing=true;data.requiresDepthTexture=true;
  report.existingIntensitiesUnchanged=old.Select(x=>x.intensity).SequenceEqual(intensity);
  if(report.stripFixtures<12||!report.existingIntensitiesUnchanged||!report.fogRendererAdded)throw new Exception("Strip or fog verification failed.");
  EditorSceneManager.MarkSceneDirty(scene);report.saved=EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
  File.WriteAllText("Library/B4StripLightsAndFog.json",JsonUtility.ToJson(report,true));
  Debug.Log("[B4] Strip lights, limited low-density haze and lobby ambient saved.");
 }
}}
