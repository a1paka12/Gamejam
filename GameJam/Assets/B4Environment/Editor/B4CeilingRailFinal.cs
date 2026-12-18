using System;using System.IO;using System.Linq;using UnityEngine;using UnityEditor;using UnityEngine.SceneManagement;using UnityEditor.SceneManagement;
namespace GameJam.B4.Editor {
[InitializeOnLoad]static class B4CeilingRailFinal{
const string Flag="Library/B4CeilingRailFinal.request",Root="Assets/B4Environment";
[Serializable]class Count {public int rails,railSlots,doorMaterials;public bool persisted;}
static B4CeilingRailFinal(){if(File.Exists(Flag))EditorApplication.delayCall+=Auto;}
static void Auto(){
 if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating){EditorApplication.delayCall+=Auto;return;}
 if(!File.Exists(Flag))return;File.Delete(Flag);
 try{Run();}catch(Exception e){File.WriteAllText("Library/B4CeilingRailFinal.json",e.ToString());Debug.LogException(e);}
}
[MenuItem("Tools/B4/Repair Robot Ceiling Rails")]
static void Run(){
 var scene=SceneManager.GetSceneByPath("Assets/Scenes/B4_FirstPerson.unity");if(!scene.isLoaded)scene=EditorSceneManager.OpenScene("Assets/Scenes/B4_FirstPerson.unity",OpenSceneMode.Additive);
 var env=scene.GetRootGameObjects().Single(x=>x.name.StartsWith("B4 • Control Rooms"));
 var ev=new Count();
 var t=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/UnrealLook/Fix_B4_Pipes_Steel.png");if(!t)throw new Exception("Missing steel texture.");
 foreach(var r in env.GetComponentsInChildren<MeshRenderer>(true)){
  var f=r.GetComponent<MeshFilter>();if(!f||!f.sharedMesh||!(f.sharedMesh.name.Contains("Rail_01") || r.name=="PLACEHOLDER_Robot_2" || r.name=="PLACEHOLDER_Robot_3"))continue;
  var a=r.sharedMaterials;
  for(int i=0;i<a.Length;i++){
    var m=a[i];if(!m||(m.name!="Robot_02"&&m.name!="MI_Cold_Robot_03"))continue;
    var path=Root+"/Materials/B4_Rail_"+m.name+".mat";var fixedM=AssetDatabase.LoadAssetAtPath<Material>(path);
    if(!fixedM){fixedM=new Material(m){name="B4_Rail_"+m.name};AssetDatabase.CreateAsset(fixedM,path);}
    fixedM.SetTexture("_BaseMap",t);fixedM.SetColor("_BaseColor",i==0?new Color(.88f,.93f,.96f):new Color(.67f,.71f,.74f));
    fixedM.SetFloat("_Metallic",.54f);fixedM.SetFloat("_Smoothness",.40f);fixedM.DisableKeyword("_EMISSION");fixedM.SetColor("_EmissionColor",Color.black);EditorUtility.SetDirty(fixedM);a[i]=fixedM;ev.railSlots++;
  }
  r.sharedMaterials=a;PrefabUtility.RecordPrefabInstancePropertyModifications(r);ev.rails++;
 }
 foreach(var x in new[]{("MI_Cold_Door_01_Masked","Door_01_D"),("MI_Cold_Door_02_Masked_6","Door_02_D")}){
   var m=AssetDatabase.LoadAssetAtPath<Material>(Root+"/UnrealLook/Materials/"+x.Item1+".mat");var n=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/UnrealLook/B4_Neutral_"+x.Item2+".png");
   if(!m||!n)continue;m.SetTexture("_BaseMap",n);EditorUtility.SetDirty(m);ev.doorMaterials++;
 }
 if(ev.railSlots==0||ev.doorMaterials==0)throw new Exception("Expected rail and panel targets not changed: rails="+ev.rails+" slots="+ev.railSlots+" doors="+ev.doorMaterials+"");
 EditorSceneManager.MarkSceneDirty(scene);ev.persisted=EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();File.WriteAllText("Library/B4CeilingRailFinal.json",JsonUtility.ToJson(ev,true));
}
}}

