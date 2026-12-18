using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace GameJam.B4.Editor {
[InitializeOnLoad] static class B4CeilingDetail {
 const string Flag="Library/B4CeilingDetail.request", Root="Assets/B4Environment";
 static B4CeilingDetail(){if(File.Exists(Flag))EditorApplication.delayCall+=Auto;}
 static void Auto(){
 if(EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode){EditorApplication.delayCall+=Auto;return;}
 if(!File.Exists(Flag))return;File.Delete(Flag);
 try{Run();}catch(Exception x){File.WriteAllText("Library/B4CeilingDetail.json",x.ToString());Debug.LogException(x);}
 }
 static Material Neutral(string n,Color c,float metal,float smooth,Color? emit=null) {
    string f=Root+"/Materials/"+n+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(f);
    if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=n};AssetDatabase.CreateAsset(m,f);}
    m.SetColor("_BaseColor",c);m.SetFloat("_Metallic",metal);m.SetFloat("_Smoothness",smooth);
    if(emit!=null){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",emit.Value);}
    EditorUtility.SetDirty(m);return m;
 }
 [Serializable] class Evidence{public int fixtures,lensSlots,cableSlots,textureMaterials;public string[] fixtureNames;}
 [MenuItem("Tools/B4/Repair Ceiling Fixture Colors")]
 static void Run(){
 var sc=SceneManager.GetSceneByPath("Assets/Scenes/B4_FirstPerson.unity");
 if(!sc.isLoaded)sc=EditorSceneManager.OpenScene("Assets/Scenes/B4_FirstPerson.unity",OpenSceneMode.Additive);
 var root=sc.GetRootGameObjects().Single(x=>x.name.StartsWith("B4 • Control Rooms"));
 var lens=Neutral("B4_Ceiling_Diffuser",new Color(.68f,.74f,.77f),.01f,.25f,new Color(.28f,.36f,.40f));
 var fixture=Neutral("B4_Ceiling_Steel_Frame",new Color(.21f,.255f,.28f),.51f,.36f);
 var trim=Neutral("B4_Ceiling_Frost_Trim",new Color(.58f,.62f,.64f),.05f,.31f);
 var cable=Neutral("B4_Ceiling_Cable_Jacket",new Color(.29f,.33f,.35f),.05f,.50f);
 var ev=new Evidence();var names=new System.Collections.Generic.List<string>();
 foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true)) {
   var n=r.name.ToLowerInvariant().Replace("_"," ");bool lamp=n.Contains("ceiling light")||n.Contains("ceiling fixture")||n.Contains("interior luminaire");
   bool wires=n.StartsWith("cables ");if(!lamp&&!wires)continue;
   var r0=PrefabUtility.GetCorrespondingObjectFromSource(r);var original=r0?r0.sharedMaterials:r.sharedMaterials;
   var s=r.sharedMaterials;
   if(lamp && s.Length<2)continue;
   int lensIndex=-1;
   if(lamp) {lensIndex=Array.FindIndex(original,m=>m&&m.name.IndexOf("emissive",StringComparison.OrdinalIgnoreCase)>=0);if(lensIndex<0)lensIndex=1;}
   for(int i=0;i<s.Length;i++){
     if(lamp){
       s[i]=i==lensIndex?lens:i==0?fixture:trim;
       if(i==lensIndex)ev.lensSlots++;
     }else{
       if(i<original.Length&&original[i]&&original[i].name.IndexOf("chrome",StringComparison.OrdinalIgnoreCase)>=0)continue;
       s[i]=cable;ev.cableSlots++;
     }
   }
   r.sharedMaterials=s;PrefabUtility.RecordPrefabInstancePropertyModifications(r);
   if(lamp){ev.fixtures++;names.Add(r.name);}
 }
 var pairs=new[]{("MI_Cold_Tile_01_Masked","Tile_01_d","Tile_01_E"),("MI_Cold_Tile_02_Masked_6","Tile_02_D","Tile_02_E"),("MI_Cold_Tile_03_B_Masked","Tile_03_B_D","Tile_03_E"),("MI_Cold_Bench_01_Masked","Bench_01_D","")};
 var look=Root+"/UnrealLook";
 foreach(var pair in pairs) {
    var m=AssetDatabase.LoadAssetAtPath<Material>(look+"/Materials/"+pair.Item1+".mat");
    var t=AssetDatabase.LoadAssetAtPath<Texture2D>(look+"/B4_Detail_"+pair.Item2+".png");
    if(!m||!t)continue;
    m.SetTexture("_BaseMap",t);
    if(!string.IsNullOrEmpty(pair.Item3)){
      var e=AssetDatabase.LoadAssetAtPath<Texture2D>(look+"/B4_Detail_"+pair.Item3+".png");
      if(e&&m.IsKeywordEnabled("_EMISSION")){m.SetTexture("_EmissionMap",e);m.SetColor("_EmissionColor",new Color(.14f,.20f,.24f));}
    }
    EditorUtility.SetDirty(m);ev.textureMaterials++;
 }
 if(ev.fixtures==0||ev.textureMaterials==0)throw new Exception("Fixture or panel targets not present");
 ev.fixtureNames=names.ToArray();EditorSceneManager.MarkSceneDirty(sc);EditorSceneManager.SaveScene(sc);AssetDatabase.SaveAssets();
 File.WriteAllText("Library/B4CeilingDetail.json",JsonUtility.ToJson(ev,true));Debug.Log("[B4] Ceiling and trim detail repaired: "+JsonUtility.ToJson(ev));
 }
}}
