using System;using System.IO;using System.Linq;using UnityEngine;using UnityEngine.Rendering;using UnityEngine.Rendering.Universal;using UnityEngine.SceneManagement;using UnityEditor;using UnityEditor.SceneManagement;
namespace GameJam.B4.Editor{
[InitializeOnLoad]static class B4LobbyHero {
const string Flag="Library/B4LobbyHero.request",Root="Assets/B4Environment";
[Serializable]class QA{public bool saved,gizmosVisible,existingLightsUnchanged;public int originalLightCount,downwardLights;public float[] ambientOld,ambientNew,fixtureCenter,fixtureSize;}
static B4LobbyHero(){if(File.Exists(Flag))EditorApplication.delayCall+=Auto;}
static void Auto(){
 if(!File.Exists(Flag))return;if(EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode){EditorApplication.delayCall+=Auto;return;}
 File.Delete(Flag);try{Run();}catch(Exception e){File.WriteAllText("Library/B4LobbyHero.json",e.ToString());Debug.LogException(e);}
}
[MenuItem("Tools/B4/Apply Marked Lobby Fixture Lighting")]
static void Run(){
 var scene=SceneManager.GetSceneByPath("Assets/Scenes/B4_FirstPerson.unity");if(!scene.isLoaded)scene=EditorSceneManager.OpenScene("Assets/Scenes/B4_FirstPerson.unity",OpenSceneMode.Additive);
 SceneManager.SetActiveScene(scene);var roots=scene.GetRootGameObjects();var env=roots.Single(x=>x.name.StartsWith("B4 • Control Rooms"));
 var r=env.GetComponentsInChildren<MeshRenderer>().Single(x=>x.name=="PLACEHOLDER_Robot_2");var b=r.bounds;
 if(b.size.z<1.0f||b.center.z>0||b.min.y<4.3f)throw new Exception("Unexpected marked fixture bounds: "+b);
 var group=roots.FirstOrDefault(g=>g.name=="B4 Lobby Marked Ceiling Practical");
 var old=roots.Where(x=>x!=group).SelectMany(x=>x.GetComponentsInChildren<Light>(true)).ToArray();var before=old.Select(x=>x.intensity).ToArray();
 if(!group)group=new GameObject("B4 Lobby Marked Ceiling Practical");else for(int k=group.transform.childCount-1;k>=0;k--)UnityEngine.Object.DestroyImmediate(group.transform.GetChild(k).gameObject);
 var ambient=RenderSettings.ambientLight;var status=new QA{originalLightCount=old.Length,ambientOld=new[]{ambient.r,ambient.g,ambient.b},fixtureCenter=new[]{b.center.x,b.center.y,b.center.z},fixtureSize=new[]{b.size.x,b.size.y,b.size.z}};
 RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.068f,.0815f,.090f);
 ambient=RenderSettings.ambientLight;status.ambientNew=new[]{ambient.r,ambient.g,ambient.b};
 var cookPath=Root+"/Lighting/B4_DownwardSoftRect.asset";var cookie=AssetDatabase.LoadAssetAtPath<Cubemap>(cookPath);
 if(!cookie){
   const int dim=64;cookie=new Cubemap(dim,TextureFormat.RGBA32,false){name="B4 Soft Downward Rectangular Light",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
   for(int face=0;face<6;face++){
    var cols=new Color[dim*dim];
    for(int y=0;y<dim;y++)for(int x=0;x<dim;x++){
      float u=Mathf.Abs(2*(x+.5f)/dim-1),v=Mathf.Abs(2*(y+.5f)/dim-1);
      float w=face==(int)CubemapFace.NegativeY?(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.30f,.94f,u)))*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.61f,.99f,v))):0;
      cols[y*dim+x]=new Color(w,w,w,w);
    }
    cookie.SetPixels(cols,(CubemapFace)face);
   }
   cookie.Apply();AssetDatabase.CreateAsset(cookie,cookPath);
 }
 var mpath=Root+"/Materials/B4_Lobby_MainPracticalDiffuser.mat";var m=AssetDatabase.LoadAssetAtPath<Material>(mpath);
 if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name="B4 Lobby Main Practical Diffuser"};AssetDatabase.CreateAsset(m,mpath);}
 m.SetColor("_BaseColor",new Color(.78f,.821f,.833f));m.SetFloat("_Smoothness",.29f);m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",new Color(.82f,1.02f,1.13f));EditorUtility.SetDirty(m);
 float len=b.size.z*.88f;float xcenter=b.center.x+.012f;
 var pl=GameObject.CreatePrimitive(PrimitiveType.Cube);pl.name="Lit center of original ceiling rail";pl.transform.SetParent(group.transform,false);pl.transform.position=new Vector3(xcenter,b.min.y-.012f,b.center.z);pl.transform.localScale=new Vector3(.115f,.028f,len);UnityEngine.Object.DestroyImmediate(pl.GetComponent<Collider>());pl.GetComponent<MeshRenderer>().sharedMaterial=m;
 for(int i=0;i<5;i++){
   var g=new GameObject("Downward rectangular emitter "+(i+1));g.transform.SetParent(group.transform,false);g.transform.position=new Vector3(xcenter,b.min.y-.083f,b.center.z+len*(i-2)/5f);
   var l=g.AddComponent<Light>();l.type=LightType.Point;l.color=i==0?new Color(1f,.973f,.923f):new Color(.91f,.96f,1f);l.intensity=(i==0||i==4)?1.12f:1.34f;l.range=5.25f;l.cookie=cookie;l.shadows=LightShadows.None;status.downwardLights++;
 }
 foreach(SceneView v in SceneView.sceneViews)if(v){v.drawGizmos=true;v.Repaint();}
 status.gizmosVisible=SceneView.sceneViews.Cast<SceneView>().All(v=>v.drawGizmos);
 status.existingLightsUnchanged=old.Select(x=>x.intensity).SequenceEqual(before);
 if(!status.existingLightsUnchanged)throw new Exception("Original light strengths changed");
 EditorSceneManager.MarkSceneDirty(scene);status.saved=EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
 File.WriteAllText("Library/B4LobbyHero.json",JsonUtility.ToJson(status,true));Debug.Log("[B4] Marked lobby fixture enabled with downward cookie; ambient halved.");
}
}}
