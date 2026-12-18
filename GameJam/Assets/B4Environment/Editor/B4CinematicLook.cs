using System;using System.IO;using System.Linq;using UnityEngine;using UnityEngine.SceneManagement;using UnityEngine.Rendering;using UnityEngine.Rendering.Universal;using UnityEditor;using UnityEditor.SceneManagement;
namespace GameJam.B4.Editor {
[InitializeOnLoad]static class B4CinematicLook {
 const string Root="Assets/B4Environment";const string Flag="Library/B4AmbientFinal.request",ScenePath="Assets/Scenes/B4_FirstPerson.unity";
 [Serializable] class Evidence {public int pipes,accents,reflectionProbes;public bool postProcessing,saved,practicalsUnchanged;public int practicalLights;public float[] ambientBefore,ambientAfter;public string tones;}
 static B4CinematicLook(){if(File.Exists(Flag))EditorApplication.delayCall+=Auto;}
 static void Auto(){
   if(EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode){EditorApplication.delayCall+=Auto;return;}
   if(!File.Exists(Flag))return;File.Delete(Flag);
   try{Run();}catch(Exception e){File.WriteAllText("Library/B4AmbientFinal.json",e.ToString());Debug.LogException(e);}
 }
 [MenuItem("Tools/B4/Apply Cinematic Lighting")]
 static void Run(){
 var scene=SceneManager.GetSceneByPath(ScenePath);if(!scene.isLoaded)scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
 if(!scene.IsValid())throw new Exception("B4 scene missing");
 SceneManager.SetActiveScene(scene);
 var folder=Root+"/Lighting";if(!AssetDatabase.IsValidFolder(folder))AssetDatabase.CreateFolder(Root,"Lighting");
 var profiles=folder+"/B4_Cinematic_URP.asset";var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(profiles);
 if(!profile){profile=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(profile,profiles);}
 T Part<T>() where T:VolumeComponent {if(!profile.TryGet<T>(out var item)) {item=profile.Add<T>(false);AssetDatabase.AddObjectToAsset(item,profiles);} return item;}
 var colors=Part<ColorAdjustments>();colors.postExposure.Override(0f);colors.contrast.Override(3f);colors.saturation.Override(-8f);colors.colorFilter.Override(new Color(.985f,.993f,1f));
 var tone=Part<Tonemapping>();tone.mode.Override(TonemappingMode.Neutral);
 var split=Part<SplitToning>();split.shadows.Override(new Color(.445f,.493f,.53f));split.highlights.Override(new Color(.522f,.515f,.494f));split.balance.Override(-7f);
 var bloom=Part<Bloom>();bloom.intensity.Override(.075f);bloom.threshold.Override(1.7f);bloom.scatter.Override(.48f);bloom.clamp.Override(4f);
 var vignette=Part<Vignette>();vignette.intensity.Override(.12f);vignette.smoothness.Override(.43f);
 foreach(var v in profile.components)EditorUtility.SetDirty(v);
 EditorUtility.SetDirty(profile);
 var o=scene.GetRootGameObjects().FirstOrDefault(x=>x.name=="B4 Cinematic Look");
 if(!o)o=new GameObject("B4 Cinematic Look");
 var vol=o.GetComponent<Volume>();if(!vol)vol=o.AddComponent<Volume>();vol.isGlobal=true;vol.priority=20;vol.sharedProfile=profile;
 var fps=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<B4FirstPerson>()).Single();
 var cam=fps.view.GetComponent<Camera>();cam.allowHDR=true;var urp=cam.GetUniversalAdditionalCameraData();urp.renderPostProcessing=true;
 var ev=new Evidence{postProcessing=urp.renderPostProcessing,tones="Lower global ambient; all existing fixture intensities unchanged"};
 var practicals=scene.GetRootGameObjects().Where(x=>x!=o).SelectMany(x=>x.GetComponentsInChildren<Light>(true)).ToArray();
 var before=practicals.Select(x=>x.intensity).ToArray();ev.practicalLights=practicals.Length;
 var amb=RenderSettings.ambientLight;ev.ambientBefore=new[]{amb.r,amb.g,amb.b};
 RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.176f,.207f,.220f,1);
 amb=RenderSettings.ambientLight;ev.ambientAfter=new[]{amb.r,amb.g,amb.b};
 foreach(var n in new[]{"MI_Cold_Pipe_Inst_1","Pipe_Inst_2"}){
   var m=AssetDatabase.LoadAssetAtPath<Material>(Root+"/UnrealLook/Materials/"+n+".mat");if(!m)continue;
   m.SetFloat("_Metallic",.88f);m.SetFloat("_Smoothness",.52f);m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");m.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");m.SetFloat("_EnvironmentReflections",1f);EditorUtility.SetDirty(m);ev.pipes++;
 }
 GameObject Child(string n,Vector3 p){var x=o.transform.Find(n);var g=x?x.gameObject:new GameObject(n);g.transform.SetParent(o.transform);g.transform.position=p;return g;}
 foreach(var n in new[]{"Entrance soft visibility","Service hall ceiling bounce","Control desk side bounce","End doors cool bounce"}){var t=o.transform.Find(n);if(t)UnityEngine.Object.DestroyImmediate(t.gameObject);}
 RenderSettings.reflectionIntensity=.52f;
 ev.practicalsUnchanged=practicals.Select(x=>x.intensity).SequenceEqual(before);
 if(!ev.practicalsUnchanged)throw new Exception("Fixture intensities changed unexpectedly.");
 foreach(var v in new[]{("ServiceHall",new Vector3(-3.55f,3.15f,-10.2f),new Vector3(6.3f,3.1f,13.0f)),("Entry",new Vector3(-3.15f,3.03f,9.6f),new Vector3(4.2f,3.1f,11f)),("Control01",new Vector3(-7.35f,3.05f,16.22f),new Vector3(6f,3.1f,5.8f))}){
  var g=Child(v.Item1+" reflection",v.Item2);var probe=g.GetComponent<ReflectionProbe>();if(!probe)probe=g.AddComponent<ReflectionProbe>();
  probe.mode=ReflectionProbeMode.Baked;probe.size=v.Item3;probe.boxProjection=true;probe.blendDistance=.8f;probe.intensity=.9f;probe.resolution=128;probe.hdr=true;
  try{if(Lightmapping.BakeReflectionProbe(probe,folder+"/B4_"+v.Item1+"_Reflection.exr"))ev.reflectionProbes++;}catch(Exception e){Debug.LogWarning(e.Message);}
 }
 if(ev.pipes!=2)throw new Exception("Both metallic pipe materials were not found.");
 EditorSceneManager.MarkSceneDirty(scene);ev.saved=EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
 File.WriteAllText("Library/B4AmbientFinal.json",JsonUtility.ToJson(ev,true));Debug.Log("[B4] Cinematic look applied "+JsonUtility.ToJson(ev));
 }
}}


