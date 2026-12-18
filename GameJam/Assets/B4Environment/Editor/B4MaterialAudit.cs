using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameJam.B4.Editor {
[InitializeOnLoad]
static class B4MaterialAudit {
 const string Flag="Library/B4MaterialAudit.request";
 const string ScenePath="Assets/Scenes/B4_FirstPerson.unity";
 static B4MaterialAudit(){if(File.Exists(Flag))EditorApplication.delayCall+=Auto;}
 static void Auto(){
    if(EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode){EditorApplication.delayCall+=Auto;return;}
    if(!File.Exists(Flag))return;
    File.Delete(Flag);
    try { Run(); } catch(Exception e){File.WriteAllText("Library/B4MaterialAudit.json",e.ToString());Debug.LogException(e);}
 }
 [Serializable]class Result {public int slots,renderers,invalidRepaired,remainingInvalid,skyReplaced,glassFixed;public string[] changed;}
 static bool Bad(Material m)=>!m||!m.shader||!m.shader.isSupported||m.shader.name=="Hidden/InternalErrorShader";
 [MenuItem("Tools/B4/Repair Broken Materials")]
 static void Run(){
   var scene=SceneManager.GetSceneByPath(ScenePath);
   if(!scene.isLoaded)scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
   var env=scene.GetRootGameObjects().Single(x=>x.name.StartsWith("B4 • Control Rooms"));
   var renders=env.GetComponentsInChildren<MeshRenderer>(true);
   var folder="Assets/B4Environment/Materials/";
   var wall=AssetDatabase.LoadAssetAtPath<Material>(folder+"B4_WhiteCoatedMetal.mat");
   var glass=AssetDatabase.LoadAssetAtPath<Material>(folder+"B4_ObservationGlass.mat");
   if(Bad(wall)||Bad(glass))throw new Exception("Recovery materials missing.");
   var summary=new Result{renderers=renders.Length};var labels=new List<string>();
   foreach(var r in renders) {
      var orig=PrefabUtility.GetCorrespondingObjectFromSource(r);
      var names=orig?orig.sharedMaterials.Select(m=>m?m.name:"").ToArray():Array.Empty<string>();
      if(names.Any(n=>n.IndexOf("Sky_Panning_Clouds",StringComparison.OrdinalIgnoreCase)>=0)||r.name.Equals("SkySphereMesh",StringComparison.OrdinalIgnoreCase)) {
         r.enabled=false;foreach(var c in r.GetComponents<Collider>())c.enabled=false;
         summary.skyReplaced++;labels.Add("Unreal sky mesh: "+r.name);
         continue;
      }
      var mat=r.sharedMaterials;var dirty=false;
      for(int i=0;i<mat.Length;i++) {
         summary.slots++;
         bool isGlass=(i<names.Length&&(names[i].Equals("Glass",StringComparison.OrdinalIgnoreCase)||names[i].Equals("Glass2",StringComparison.OrdinalIgnoreCase)||names[i].Equals("Glass3",StringComparison.OrdinalIgnoreCase)))||r.name.IndexOf("transparent inspection pane",StringComparison.OrdinalIgnoreCase)>=0;
         if(isGlass && mat[i]!=glass){mat[i]=glass;dirty=true;summary.glassFixed++;labels.Add("Glass: "+r.name+"["+i+"]");}
         if(Bad(mat[i])){mat[i]=isGlass?glass:wall;dirty=true;summary.invalidRepaired++;labels.Add("Bad shader: "+r.name+"["+i+"]");}
         if(Bad(mat[i]))summary.remainingInvalid++;
      }
      if(dirty) { r.sharedMaterials=mat;PrefabUtility.RecordPrefabInstancePropertyModifications(r); }
   }
   if(summary.skyReplaced>0) {
      SceneManager.SetActiveScene(scene);
      var sk=AssetDatabase.LoadAssetAtPath<Material>(folder+"B4_CoolSky.mat");
      if(!sk){var shader=Shader.Find("Skybox/Procedural");if(shader){sk=new Material(shader){name="B4 Cool Sky"};AssetDatabase.CreateAsset(sk,folder+"B4_CoolSky.mat");}}
      if(sk){sk.SetFloat("_SunSize",0);sk.SetFloat("_Exposure",.35f);sk.SetColor("_SkyTint",new Color(.31f,.39f,.46f));sk.SetColor("_GroundColor",new Color(.12f,.15f,.16f));RenderSettings.skybox=sk;EditorUtility.SetDirty(sk);
         foreach(var g in scene.GetRootGameObjects()) foreach(var cam in g.GetComponentsInChildren<Camera>()) if(cam.CompareTag("MainCamera"))cam.clearFlags=CameraClearFlags.Skybox;
      }
   }
   summary.changed=labels.ToArray();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
   File.WriteAllText("Library/B4MaterialAudit.json",JsonUtility.ToJson(summary,true));
   Debug.Log("[B4] Material audit completed: "+JsonUtility.ToJson(summary));
 }
}}
