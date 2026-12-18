using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace GameJam.B4.Editor {
[InitializeOnLoad] static class B4DetailCapture {
 const string Flag="Library/B4DetailCapture.request";
 static B4DetailCapture(){if(File.Exists(Flag))EditorApplication.update+=Auto;}
 static void Auto(){
 if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)return;
 if((!File.Exists("Library/B4LobbyHero.json") || !File.ReadAllText("Library/B4LobbyHero.json").TrimStart().StartsWith("{"))||!File.Exists(Flag))return;
 EditorApplication.update-=Auto;File.Delete(Flag);
 try{
 var sc=SceneManager.GetSceneByPath("Assets/Scenes/B4_FirstPerson.unity");
 var src=sc.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Camera>()).First(c=>c.CompareTag("MainCamera"));
 Vector3 a=new Vector3(-3.16f,3.15f,-6.15f),b=new Vector3(-3.16f,3.85f,-14.3f);
 Capture(src,a,b,"Library/B4LobbyHeroView.png");
 Capture(src,new Vector3(-4.58f,3.05f,-10.45f),new Vector3(-6.80f,2.83f,-10.45f),"Library/B4LobbyHeroDesk.png");
 Capture(src,new Vector3(-3.15f,3.12f,8.8f),new Vector3(-3.15f,3.0f,14.6f),"Library/B4LobbyHeroCorridor.png"); Capture(src,new Vector3(-7.16f,3.08f,16.22f),new Vector3(-10.62f,3.06f,16.22f),"Library/B4LobbyHeroControl.png"); File.WriteAllText("Library/B4LobbyHeroCapture.txt","4 rendered views at 1280x720");}
 catch(Exception e){File.WriteAllText("Library/B4LobbyHeroCapture.txt",e.ToString());Debug.LogException(e);}
 }
 static void Capture(Camera src,Vector3 from,Vector3 to,string file){
 var g=new GameObject("B4 verification camera"){hideFlags=HideFlags.HideAndDontSave};var c=g.AddComponent<Camera>();c.CopyFrom(src);c.GetUniversalAdditionalCameraData().renderPostProcessing=true;c.GetUniversalAdditionalCameraData().requiresDepthTexture=true;c.enabled=false;c.rect=new Rect(0,0,1,1);c.aspect=16f/9;c.fieldOfView=66;c.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from,Vector3.up));
 var rt=RenderTexture.GetTemporary(1280,720,24,RenderTextureFormat.ARGB32);var prev=RenderTexture.active;
 Texture2D im=null;
 try{
 var req=new UniversalRenderPipeline.SingleCameraRequest{destination=rt};
 RenderPipeline.SubmitRenderRequest(c,req);RenderTexture.active=rt;
 im=new Texture2D(1280,720,TextureFormat.RGB24,false);im.ReadPixels(new Rect(0,0,1280,720),0,0);im.Apply();File.WriteAllBytes(file,im.EncodeToPNG());
 } finally {RenderTexture.active=prev;RenderTexture.ReleaseTemporary(rt);if(im)UnityEngine.Object.DestroyImmediate(im);UnityEngine.Object.DestroyImmediate(g);}
 }
}}








