using System;using System.IO;using System.Linq;using UnityEngine;using UnityEngine.SceneManagement;using UnityEngine.Rendering;using UnityEngine.Rendering.Universal;using UnityEditor;using UnityEditor.SceneManagement;
namespace GameJam.B4.Editor{
[InitializeOnLoad]static class B4CinematicShape {
 const string Flag="Library/B4CinematicShape.request",Root="Assets/B4Environment";
 [Serializable]class Check{public bool sceneSaved,gizmosOff,existingFixtureValuesPreserved;public int added;}
 static B4CinematicShape(){if(File.Exists(Flag))EditorApplication.delayCall+=Auto;}
 static void Auto(){
 if(!File.Exists(Flag))return;
 if(EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode){EditorApplication.delayCall+=Auto;return;}
 File.Delete(Flag);try{Run();}catch(Exception e){File.WriteAllText("Library/B4CinematicShape.json",e.ToString());Debug.LogException(e);}
 }
 [MenuItem("Tools/B4/Apply Final Cinematic Light Shape")]
 static void Run(){
 var scene=SceneManager.GetSceneByPath("Assets/Scenes/B4_FirstPerson.unity");if(!scene.isLoaded)scene=EditorSceneManager.OpenScene("Assets/Scenes/B4_FirstPerson.unity",OpenSceneMode.Additive);
 SceneManager.SetActiveScene(scene);var group=scene.GetRootGameObjects().FirstOrDefault(x=>x.name=="B4 Motivated Light Pools");
 if(!group)group=new GameObject("B4 Motivated Light Pools");
 var existing=scene.GetRootGameObjects().Where(x=>x!=group).SelectMany(x=>x.GetComponentsInChildren<Light>(true)).ToArray();var strengths=existing.Select(x=>x.intensity).ToArray();
 for(int i=group.transform.childCount-1;i>=0;i--)UnityEngine.Object.DestroyImmediate(group.transform.GetChild(i).gameObject);
 var ev=new Check();
 var prefabMat=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/B4_Ceiling_Diffuser.mat");
 var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(Root+"/Lighting/B4_Cinematic_URP.asset");
 if(!profile||!prefabMat)throw new Exception("Look dependencies missing");
 if(profile.TryGet<ColorAdjustments>(out var col)){col.contrast.Override(7f);col.postExposure.Override(.0f);col.saturation.Override(-6f);EditorUtility.SetDirty(col);}
 if(profile.TryGet<SplitToning>(out var split)){split.shadows.Override(new Color(.439f,.474f,.54f));split.highlights.Override(new Color(.523f,.515f,.50f));EditorUtility.SetDirty(split);}
 if(profile.TryGet<Bloom>(out var bloom)){bloom.intensity.Override(.11f);bloom.threshold.Override(1.53f);EditorUtility.SetDirty(bloom);}
 void P(string n,Vector3 p,float strength,float range,Color color){
  var o=new GameObject(n);o.transform.SetParent(group.transform,false);o.transform.position=p;var l=o.AddComponent<Light>();
  l.type=LightType.Point;l.intensity=strength;l.range=range;l.color=color;l.shadows=LightShadows.None;ev.added++;
 }
 void Practical(string n,float z,float strength,Color tint){
  var o=GameObject.CreatePrimitive(PrimitiveType.Cube);o.name=n+" • 1.65 m diffuser";o.transform.SetParent(group.transform,false);
  o.transform.SetPositionAndRotation(new Vector3(-3.15f,4.835f,z),Quaternion.identity);o.transform.localScale=new Vector3(.19f,.075f,1.65f);
  UnityEngine.Object.DestroyImmediate(o.GetComponent<Collider>());o.GetComponent<MeshRenderer>().sharedMaterial=prefabMat;
  for(int i=-1;i<=1;i++)P(n+" spread "+i,new Vector3(-3.15f,4.64f,z+i*.51f),strength*(i==0?1:.66f),4.62f,tint);
 }
 Practical("Entrance key strip",10.35f,1.12f,new Color(.90f,.95f,1f));
 Practical("Door threshold strip",12.60f,.94f,new Color(1f,.973f,.93f));
 P("Door soft side bounce",new Vector3(-4.12f,3.77f,12.85f),.47f,3.34f,new Color(.76f,.87f,1f));
 P("Control counter reflection sheet",new Vector3(-8.5f,4.56f,16.92f),.81f,3.95f,new Color(.96f,.966f,1f));
 P("Control monitor blue edge",new Vector3(-9.68f,3.62f,15.52f),.40f,2.55f,new Color(.77f,.87f,1f));
 P("Lobby distant cool rim",new Vector3(-4.08f,4.37f,-14.55f),.22f,3.1f,new Color(.66f,.81f,1f));
 foreach(SceneView v in SceneView.sceneViews)if(v){v.drawGizmos=false;v.Repaint();}
 ev.gizmosOff=SceneView.sceneViews.Cast<SceneView>().All(v=>!v.drawGizmos);
 ev.existingFixtureValuesPreserved=existing.Select(x=>x.intensity).SequenceEqual(strengths);
 if(!ev.existingFixtureValuesPreserved)throw new Exception("Practical light strengths changed.");
 EditorUtility.SetDirty(profile);EditorSceneManager.MarkSceneDirty(scene);ev.sceneSaved=EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
 File.WriteAllText("Library/B4CinematicShape.json",JsonUtility.ToJson(ev,true));
 }
}}
