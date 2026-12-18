using System;using System.IO;using System.Linq;using UnityEngine;using UnityEngine.Rendering;using UnityEngine.Rendering.Universal;using UnityEngine.SceneManagement;using UnityEditor;
namespace GameJam.B4.Editor{
[InitializeOnLoad]static class B4FilmicCameraGrade{
 const string Flag="Library/B4FilmicCameraGrade.request";
 static B4FilmicCameraGrade(){if(File.Exists(Flag))EditorApplication.update+=Auto;}
 static void Auto(){
 if(!File.Exists(Flag)||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;
 if(!File.Exists("Library/B4LobbyHero.json")||!File.ReadAllText("Library/B4LobbyHero.json").TrimStart().StartsWith("{"))return;
 File.Delete(Flag);EditorApplication.update-=Auto;
 try{Run();}catch(Exception e){File.WriteAllText("Library/B4FilmicCameraGrade.json",e.ToString());Debug.LogException(e);}
 }
 [Serializable]class Verify { public string tone; public bool hdr,post,visualAB,saved; }
 [MenuItem("Tools/B4/Apply Filmic Camera Grade")]
 static void Run(){
 var scene=SceneManager.GetSceneByPath("Assets/Scenes/B4_FirstPerson.unity");if(!scene.isLoaded)throw new Exception("Lobby scene is not open.");
 var cam=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Camera>()).First(x=>x.CompareTag("MainCamera"));
 var p=AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/B4Environment/Lighting/B4_Cinematic_URP.asset");
 if(!p||!p.TryGet<Tonemapping>(out var tone)||!p.TryGet<ColorAdjustments>(out var col)||!p.TryGet<SplitToning>(out var split))throw new Exception("Filmic grading profile missing.");
 string err=null;try{ Capture(cam,"Library/B4FilmicBefore.png"); }catch(Exception e){err=e.Message;}
 tone.mode.Override(TonemappingMode.ACES);
 col.postExposure.Override(.12f);col.contrast.Override(4f);col.saturation.Override(-6f);
 split.shadows.Override(new Color(.455f,.480f,.531f));split.highlights.Override(new Color(.526f,.517f,.503f));split.balance.Override(-5f);
 EditorUtility.SetDirty(tone);EditorUtility.SetDirty(col);EditorUtility.SetDirty(split);EditorUtility.SetDirty(p);AssetDatabase.SaveAssets();
 try{Capture(cam,"Library/B4FilmicAfter.png");}catch(Exception e){err=e.Message;}
 if(err!=null)Debug.LogWarning("B4 filmic preview: "+err);
 var v=new Verify{tone=tone.mode.value.ToString(),hdr=cam.allowHDR,post=cam.GetUniversalAdditionalCameraData().renderPostProcessing,visualAB=File.Exists("Library/B4FilmicBefore.png")&&File.Exists("Library/B4FilmicAfter.png"),saved=true};
 File.WriteAllText("Library/B4FilmicCameraGrade.json",JsonUtility.ToJson(v,true));
 }
 static void Capture(Camera src,string name) {
 var g=new GameObject("B4 grade QA camera"){hideFlags=HideFlags.HideAndDontSave};var c=g.AddComponent<Camera>();c.CopyFrom(src);c.enabled=false;c.rect=new Rect(0,0,1,1);c.aspect=16f/9;c.fieldOfView=63;
 c.GetUniversalAdditionalCameraData().renderPostProcessing=true;c.GetUniversalAdditionalCameraData().requiresDepthTexture=true;
 var p=new Vector3(-3.92f,3.12f,-5.95f);c.transform.SetPositionAndRotation(p,Quaternion.LookRotation(new Vector3(-4.12f,3.67f,-13.75f)-p,Vector3.up));
 var rt=RenderTexture.GetTemporary(1280,720,24,RenderTextureFormat.ARGB32);var old=RenderTexture.active;Texture2D tex=null;
 try {RenderPipeline.SubmitRenderRequest(c,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;tex=new Texture2D(1280,720,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();File.WriteAllBytes(name,tex.EncodeToPNG());}
 finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);if(tex)UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(g);}
 }
}}
