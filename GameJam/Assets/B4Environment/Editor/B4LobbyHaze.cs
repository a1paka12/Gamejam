using System;using System.IO;using System.Linq;using UnityEngine;using UnityEngine.Rendering;using UnityEngine.Rendering.Universal;using UnityEngine.SceneManagement;using UnityEditor;using UnityEditor.SceneManagement;
namespace GameJam.B4.Editor{
[InitializeOnLoad] static class B4LobbyHaze {
 const string F="Library/B4LobbyHaze.request",R="Library/B4LobbyHaze.txt",P="Assets/B4Environment/Lighting/B4_LobbyPracticalHaze.asset";
 static B4LobbyHaze(){if(File.Exists(F))EditorApplication.update+=Poll;}
 static void Poll(){if(Application.isPlaying||EditorApplication.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating||!File.Exists(F))return;EditorApplication.update-=Poll;File.Delete(F);try{Run();}catch(Exception e){File.WriteAllText(R,e.ToString());Debug.LogException(e);}}
 [MenuItem("Tools/B4/Apply Subtle Lobby Haze")]
 static void Run(){
   var sc=SceneManager.GetSceneByPath("Assets/Scenes/B4_FirstPerson.unity");
   if(!sc.isLoaded||SceneManager.sceneCount>1){
     for(int i=0;i<SceneManager.sceneCount;i++){if(SceneManager.GetSceneAt(i).isDirty)throw new Exception("The active scene has unsaved changes; nothing was overwritten.");}
     sc=EditorSceneManager.OpenScene("Assets/Scenes/B4_FirstPerson.unity",OpenSceneMode.Single);
   }
   if(sc.isDirty)throw new Exception("B4_FirstPerson has unsaved changes; nothing was overwritten.");
   SceneManager.SetActiveScene(sc);
   if(!File.Exists("Library/B4_FirstPerson_BeforeLobbyHaze.unity"))File.Copy(sc.path,"Library/B4_FirstPerson_BeforeLobbyHaze.unity");
   var roots=sc.GetRootGameObjects();var src=roots.SelectMany(o=>o.GetComponentsInChildren<Camera>()).First(c=>c.CompareTag("MainCamera"));
   var light=roots.Single(x=>x.name=="B4 Continuous Practical Fixtures").GetComponentsInChildren<Light>().Single(x=>x.name.StartsWith("Ceiling_Light_01"));
   var fog=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("VolumetricFogVolumeComponent")).FirstOrDefault(t=>t!=null);
   var lamp=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("VolumetricAdditionalLight")).FirstOrDefault(t=>t!=null);
   if(fog==null||lamp==null)throw new Exception("The existing URP fog feature is not loaded.");
   var amb=RenderSettings.ambientLight;float intensity=light.intensity;var q=light.transform.position;
   Vector3 eye=q+new Vector3(-1.15f,-1.63f,-2.75f),look=q+new Vector3(0,-.38f,.46f);
   var rd=AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
   var ff=rd.rendererFeatures.Single(f=>f&&f.GetType().Name=="VolumetricFogRendererFeature");
   var so=new SerializedObject(ff);so.FindProperty("downsampleDepthShader").objectReferenceValue=AssetDatabase.LoadAssetAtPath<Shader>("Packages/com.cqf.urpvolumetricfog/Shaders/DownsampleDepth.shader");so.FindProperty("volumetricFogShader").objectReferenceValue=AssetDatabase.LoadAssetAtPath<Shader>("Packages/com.cqf.urpvolumetricfog/Shaders/VolumetricFog.shader");so.ApplyModifiedPropertiesWithoutUndo();
   ff.Create();rd.SetDirty();EditorUtility.SetDirty(ff);EditorUtility.SetDirty(rd);
   var oldZone=roots.FirstOrDefault(x=>x.name=="B4 Lobby Practical Haze");
   if(oldZone)oldZone.SetActive(false);
   Capture(src,eye,look,"Library/B4LobbyAirBefore.png");
   if(oldZone)oldZone.SetActive(true);
   var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(P);if(!profile){profile=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(profile,P);}
   var effect=profile.components.FirstOrDefault(x=>x&&x.GetType()==fog);if(!effect){effect=profile.Add(fog,false);AssetDatabase.AddObjectToAsset(effect,profile);}
   void Param<T>(string name,T val){if(fog.GetField(name)?.GetValue(effect) is VolumeParameter<T> p)p.Override(val);else throw new Exception(name);}
   Param("enabled",true);Param("enableMainLightContribution",false);Param("enableAPVContribution",false);Param("enableAdditionalLightsContribution",true);
   Param("density",.014f);Param("distance",9f);Param("attenuationDistance",56f);Param("baseHeight",3.18f);Param("maximumHeight",5.22f);Param("enableGround",true);Param("groundHeight",2.9f);Param("maxSteps",24);Param("blurIterations",1);
   var s=light.GetComponent(lamp);if(!s)s=light.gameObject.AddComponent(lamp);
   lamp.GetProperty("Scattering").SetValue(s,3.4f);lamp.GetProperty("Anisotropy").SetValue(s,.28f);lamp.GetProperty("Radius").SetValue(s,.48f);
   var zone=roots.FirstOrDefault(x=>x.name=="B4 Lobby Practical Haze");if(!zone)zone=new GameObject("B4 Lobby Practical Haze");
   zone.transform.position=new Vector3(-3.75f,3.26f,-7.75f);var box=zone.GetComponent<BoxCollider>();if(!box)box=zone.AddComponent<BoxCollider>();box.isTrigger=true;box.size=new Vector3(6.7f,3.8f,11.4f);
   var v=zone.GetComponent<Volume>();if(!v)v=zone.AddComponent<Volume>();v.isGlobal=false;v.priority=23;v.blendDistance=1.4f;v.sharedProfile=profile;
   EditorUtility.SetDirty(profile);EditorUtility.SetDirty(effect);
   if(RenderSettings.ambientLight!=amb||light.intensity!=intensity)throw new Exception("Ambient or the fixture brightness changed.");
   EditorSceneManager.MarkSceneDirty(sc);bool saved=EditorSceneManager.SaveScene(sc);AssetDatabase.SaveAssets();
   Capture(src,eye,look,"Library/B4LobbyAirAfter.png");
   File.WriteAllText(R,$"saved={saved}; density=.014; volumeLocal={!v.isGlobal}; fixture={light.name}; lobbyAmbientUnchanged={RenderSettings.ambientLight==amb}; oldFixtureIntensityUnchanged={light.intensity==intensity}");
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
