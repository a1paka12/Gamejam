using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace GameJam.B4.Editor {
[InitializeOnLoad]
static class B4MarkedRepair {
 const string Flag="Library/B4MarkedRepair.request";
 static B4MarkedRepair(){ if(File.Exists(Flag))EditorApplication.delayCall+=Auto; }
 static void Auto(){
    if(EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode){EditorApplication.delayCall+=Auto;return;}
    if(!File.Exists(Flag))return;
    File.Delete(Flag);
    try{Run();}catch(Exception e){File.WriteAllText("Library/B4MarkedRepair.json",e.ToString());Debug.LogException(e);}
 }
 [Serializable]class Result {public int pipeMaterialAssets,wallMaterialAssets,pipeRenderers,wallRenderers;public string[] materialNames;public bool mapsVerified;}
 [MenuItem("Tools/B4/Repair Marked Pipe and Wall Colors")]
 static void Run(){
    const string Look="Assets/B4Environment/UnrealLook";
    Texture2D Tex(string n)=>AssetDatabase.LoadAssetAtPath<Texture2D>(Look+"/"+n+".png");
    var pipe=Tex("Fix_B4_Pipes_Steel");var wall=Tex("Fix_B4_EndWall_Cold");var em=Tex("Fix_B4_EndWall_Emission");
    if(!pipe||!wall)throw new Exception("Corrected base-color maps were not imported");
    var materials=AssetDatabase.FindAssets("t:Material",new[]{Look+"/Materials"}).Select(g=>AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).Where(m=>m).ToArray();
    var used=new Result();var ma=new List<Material>();var wallM=new List<Material>();var pipeM=new List<Material>();
    foreach(var m in materials){
       bool p=m.name.IndexOf("Pipe_Inst",StringComparison.OrdinalIgnoreCase)>=0;
       bool w=m.name.IndexOf("Fond_Wall_01",StringComparison.OrdinalIgnoreCase)>=0;
       if(!p&&!w)continue;
       Undo.RecordObject(m,"Repair flagged color channels");
       m.SetTexture("_BaseMap",p?pipe:wall);m.SetColor("_BaseColor",p?new Color(.89f,.95f,1f):new Color(.93f,.98f,1f));
       if(p){m.SetFloat("_Metallic",.45f);m.SetFloat("_Smoothness",.38f);pipeM.Add(m);}
       else { if(em&&m.IsKeywordEnabled("_EMISSION")){m.SetTexture("_EmissionMap",em);m.SetColor("_EmissionColor",new Color(.14f,.24f,.29f));} wallM.Add(m);}
       EditorUtility.SetDirty(m);ma.Add(m);
    }
    if(pipeM.Count==0||wallM.Count==0)throw new Exception("Marked materials not found.");
    var scene=SceneManager.GetSceneByPath("Assets/Scenes/B4_FirstPerson.unity");
    var renderers=scene.isLoaded?scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<MeshRenderer>(true)).ToArray():Array.Empty<MeshRenderer>();
    used.pipeRenderers=renderers.Count(r=>r.sharedMaterials.Any(m=>pipeM.Contains(m)));used.wallRenderers=renderers.Count(r=>r.sharedMaterials.Any(m=>wallM.Contains(m)));
    used.pipeMaterialAssets=pipeM.Count;used.wallMaterialAssets=wallM.Count;used.materialNames=ma.Select(m=>m.name).ToArray();
    AssetDatabase.SaveAssets();used.mapsVerified=pipeM.All(m=>m.GetTexture("_BaseMap")==pipe)&&wallM.All(m=>m.GetTexture("_BaseMap")==wall);
    File.WriteAllText("Library/B4MarkedRepair.json",JsonUtility.ToJson(used,true));Debug.Log("[B4] Marked pipe and wall materials repaired: "+JsonUtility.ToJson(used));
 }
}}
