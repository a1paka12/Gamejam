using System;using System.IO;using System.Linq;using UnityEngine;using UnityEngine.SceneManagement;using UnityEditor;
namespace GameJam.B4.Editor {
[InitializeOnLoad] static class B4CeilingRayAudit {
 const string flag="Library/B4CeilingRayAudit.request";
 static B4CeilingRayAudit(){if(File.Exists(flag))EditorApplication.delayCall+=Auto;}
 static void Auto(){if(EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode){EditorApplication.delayCall+=Auto;return;}if(!File.Exists(flag))return;File.Delete(flag);
   var sc=SceneManager.GetSceneByPath("Assets/Scenes/B4_FirstPerson.unity");var go=new GameObject("B4 audit"){hideFlags=HideFlags.HideAndDontSave};var c=go.AddComponent<Camera>();c.enabled=false;c.fieldOfView=66;c.aspect=16f/9;var origin=new Vector3(-3.16f,3.15f,-6.15f);c.transform.SetPositionAndRotation(origin,Quaternion.LookRotation(new Vector3(-3.16f,3.85f,-14.3f)-origin));
   var rows=new System.Collections.Generic.List<string>();int[,] px={{912,50},{930,50},{915,50},{864,50},{870,50},{873,100},{876,100},{831,100},{837,100},{835,150},{800,150},{856,150},{797,200},{808,200},{769,200},{777,200},{813,200},{620,302},{857,302},{831,312},{812,319},{388,327}};
   bool back=Physics.queriesHitBackfaces;Physics.queriesHitBackfaces=true;Physics.SyncTransforms();
   try { for(int i=0;i<px.GetLength(0);i++) {
       var ray=c.ViewportPointToRay(new Vector3((px[i,0]+.5f)/1280f,1-(px[i,1]+.5f)/720f,0));
       foreach(var h in Physics.RaycastAll(ray,20,~0,QueryTriggerInteraction.Ignore).OrderBy(z=>z.distance).Take(3)) {
           var r=h.collider.GetComponent<MeshRenderer>(); var m=h.collider.GetComponent<MeshFilter>()?.sharedMesh; if(!r||!m)continue;
           int t=h.triangleIndex,k=0; if(t>=0)for(;k<m.subMeshCount;k++){var n=(int)m.GetIndexCount(k)/3;if(t<n)break;t-=n;}
           var cur=r.sharedMaterials;var mat=k<cur.Length?cur[k]:null;
           rows.Add($"{px[i,0]},{px[i,1]} | {h.distance:F2} | {r.name} | {m.name} | slot {k} | {mat?.name} | {mat?.GetTexture("_BaseMap")?.name} | UV:{h.textureCoord}");
       }
   }}finally{Physics.queriesHitBackfaces=back;UnityEngine.Object.DestroyImmediate(go);}
   File.WriteAllLines("Library/B4CeilingRayAudit.txt",rows);
 }
}}
