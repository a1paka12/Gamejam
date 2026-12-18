using System;using System.IO;using System.Linq;using UnityEngine;using UnityEngine.SceneManagement;using UnityEditor;using UnityEditor.SceneManagement;
namespace GameJam.B4.Editor {
[InitializeOnLoad] static class B4DirectionalPracticals {
 const string Flag="Library/B4DirectionalPracticals.request";
 static B4DirectionalPracticals(){if(File.Exists(Flag))EditorApplication.update+=Auto;}
 static void Auto(){
  if(!File.Exists(Flag)||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;
  if(!File.Exists("Library/B4AmbientFinal.json")||!File.ReadAllText("Library/B4AmbientFinal.json").TrimStart().StartsWith("{"))return;
  File.Delete(Flag);EditorApplication.update-=Auto;
  try{Run();}catch(Exception e){File.WriteAllText("Library/B4DirectionalPracticals.json",e.ToString());Debug.LogException(e);}
 }
 [Serializable]class Evidence {public int fixtures,additionalCorridorFixtures,oldPracticalLights;public bool oldIntensitiesUnchanged,saved;public string[] names;}
 [MenuItem("Tools/B4/Apply Downward Corridor Lights")]
 static void Run(){
  var scene=SceneManager.GetSceneByPath("Assets/Scenes/B4_FirstPerson.unity");if(!scene.isLoaded)scene=EditorSceneManager.OpenScene("Assets/Scenes/B4_FirstPerson.unity",OpenSceneMode.Additive);SceneManager.SetActiveScene(scene);
  var roots=scene.GetRootGameObjects();
  var env=roots.Single(x=>x.name.StartsWith("B4 • Control Rooms"));
  const string label="B4 Directional Practical Spill";
  var prev=roots.FirstOrDefault(x=>x.name==label);
  var old=roots.Where(x=>x!=prev).SelectMany(x=>x.GetComponentsInChildren<Light>(true)).ToArray();float[] values=old.Select(x=>x.intensity).ToArray();
  var group=prev?prev:new GameObject(label);
  if(prev)for(int i=group.transform.childCount-1;i>=0;i--)UnityEngine.Object.DestroyImmediate(group.transform.GetChild(i).gameObject);
  var ev=new Evidence{oldPracticalLights=old.Length};
  var names=new System.Collections.Generic.List<string>();
  void AddSpot(string name,Vector3 p,float intensity,float range,Color color,bool visibleBar=false) {
    var x=new GameObject(name);x.transform.SetParent(group.transform);x.transform.SetPositionAndRotation(p,Quaternion.LookRotation(Vector3.down,Vector3.forward));
    var l=x.AddComponent<Light>();l.type=LightType.Spot;l.intensity=intensity;l.range=range;l.spotAngle=103;l.innerSpotAngle=61;l.shadows=LightShadows.None;l.color=color;
    names.Add(name);
    if(visibleBar){
      var bar=GameObject.CreatePrimitive(PrimitiveType.Cube);bar.name="Diffuser";bar.transform.SetParent(x.transform);bar.transform.SetPositionAndRotation(p+Vector3.up*.085f,Quaternion.identity);
      bar.transform.localScale=new Vector3(.22f,.045f,1.08f);
      UnityEngine.Object.DestroyImmediate(bar.GetComponent<Collider>());
      bar.GetComponent<MeshRenderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/B4Environment/Materials/B4_Ceiling_Diffuser.mat");
    }
  }
  foreach(var r in env.GetComponentsInChildren<MeshRenderer>()){
    var n=r.name.ToLowerInvariant().Replace("_"," ");
    bool fixture=n.Contains("ceiling fixture")||n.Contains("interior luminaire");
    bool furnishedOriginal=n.StartsWith("ceiling light")&&r.bounds.center.x<-7.4f;
    if(!fixture&&!furnishedOriginal)continue;
    var b=r.bounds;var p=b.center;p.y=Mathf.Clamp(b.min.y-.055f,4.23f,4.72f);
    bool room=n.Contains("room")||furnishedOriginal;
    AddSpot("Downward • "+r.name,p,room?1.82f:2.14f,room?5.1f:6.1f,room?new Color(.89f,.96f,1f):new Color(.94f,.965f,1f));
    ev.fixtures++;
  }
  foreach(var l in old.Where(x=>x.name.StartsWith("Corridor to Control")&&x.name.Contains("soft white"))){
    var pos=l.transform.position;pos.y=4.74f;
    AddSpot("Downward • "+l.name,pos,1.85f,6.1f,new Color(.93f,.962f,1f),true);ev.additionalCorridorFixtures++;
  }
  ev.names=names.ToArray();ev.oldIntensitiesUnchanged=old.Select(x=>x.intensity).SequenceEqual(values);
  if(!ev.oldIntensitiesUnchanged||ev.fixtures<12)throw new Exception("Downlight scope could not be verified.");
  EditorSceneManager.MarkSceneDirty(scene);ev.saved=EditorSceneManager.SaveScene(scene);
  File.WriteAllText("Library/B4DirectionalPracticals.json",JsonUtility.ToJson(ev,true));Debug.Log("[B4] Downward light pools added; original fixture intensity unchanged.");
 }
}}
