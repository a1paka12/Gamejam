using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameJam.B4.Editor {
static class B4RestoreLook {
    const string Root="Assets/B4Environment";
    const string Look=Root+"/UnrealLook";
    const string ScenePath="Assets/Scenes/B4_FirstPerson.unity";
    const string Request="Library/B4RestoreLook.request";
    [Serializable] class TextureParam { public string k,n; }
    [Serializable] class VectorParam { public string k; public float[] v; }
    [Serializable] class ScalarParam { public string k;public float v; }
    [Serializable] class Row { public string name;public TextureParam[] p;public VectorParam[] v;public ScalarParam[] s; }
    [Serializable] class Catalog { public Row[] m;public string[] textures; }
    [Serializable] class SrcLight { public string label,type; public float[] position_ue_cm,rotation_ue_deg;public float intensity_ue;public int[] color_srgb; }
    [Serializable] class Handoff { public SrcLight[] lighting_reference_UE_only; }
    [Serializable] class Check { public int meshes,slots,materials,textured,lights,doors,width,height,unmapped;public bool player;public string[] sampleUnmapped; }
    [InitializeOnLoadMethod] static void OnLoad() { if(File.Exists(Request))EditorApplication.delayCall+=Auto; }
    static void Auto() {
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode){EditorApplication.delayCall+=Auto;return;}
        if(!File.Exists(Request))return;
        File.Delete(Request);
        try{Restore();}catch(Exception e){File.WriteAllText("Library/B4RestoreLook.json",e.ToString());Debug.LogException(e);}
    }
    static string N(string s)=>new string((s?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    static bool Is(string s,params string[] p)=>p.Any(x=>N(s).Contains(N(x)));
    [MenuItem("Tools/B4/Restore Unreal Materials and Lights")]
    static void Restore() {
        var scene=SceneManager.GetSceneByPath(ScenePath);
        if(!scene.isLoaded)scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
        if(!scene.IsValid())throw new Exception("Cannot open FPS scene.");
        string read=Look+"/UnrealMaterials.json";
        if(!File.Exists(read))throw new Exception("Unreal material transfer is missing.");
        var defs=JsonUtility.FromJson<Catalog>(File.ReadAllText(read));
        if(defs?.m==null)throw new Exception("No material definitions.");
        var map=defs.m.GroupBy(x=>N(x.name)).ToDictionary(x=>x.Key,x=>x.First());
        var tx=defs.textures.GroupBy(N).ToDictionary(g=>g.Key,g=>g.First());
        var materialCache=new Dictionary<string,Material>();var missed=new HashSet<string>();
        var colorTex=new Dictionary<string,Texture2D>();int numTextured=0;
        string folder=Look+"/Materials";
        if(!AssetDatabase.IsValidFolder(folder))AssetDatabase.CreateFolder(Look,"Materials");
        Texture2D Tex(string key,bool normal) {
            if(string.IsNullOrWhiteSpace(key)||!tx.TryGetValue(N(key),out string t))return null;
            string path=Look+"/"+t+".png";
            if(colorTex.TryGetValue(path,out var match))return match;
            var ti=AssetImporter.GetAtPath(path) as TextureImporter;
            if(!ti)return null;
            var type=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            if(ti.textureType!=type||ti.maxTextureSize!=2048) {
                ti.textureType=type;ti.maxTextureSize=2048;ti.mipmapEnabled=true;ti.anisoLevel=4;
                if(!normal)ti.sRGBTexture=true;
                ti.SaveAndReimport();
            }
            var result=AssetDatabase.LoadAssetAtPath<Texture2D>(path);colorTex[path]=result;return result;
        }
        Texture2D Param(Row row,int mode) {
            foreach(var p in row.p??Array.Empty<TextureParam>()) {
                var k=N(p.k);var t=N(p.n);bool use=mode==1?Is(k,"normal")||t.EndsWith("normals")||p.n.EndsWith("_N",StringComparison.OrdinalIgnoreCase):
                    mode==2?Is(k,"emissive","emission")||p.n.EndsWith("_E",StringComparison.OrdinalIgnoreCase):
                    Is(k,"diffuse","albedo","basecolor","basecolour","colortexture","basemap")||k=="d"||p.n.EndsWith("_D",StringComparison.OrdinalIgnoreCase);
                if(use) {var o=Tex(p.n,mode==1);if(o)return o;}
            }
            return null;
        }
        Texture2D Fallback(Row row,int mode) {
            string p=row.name;
            if(p.StartsWith("MI_Cold_",StringComparison.OrdinalIgnoreCase))p=p.Substring(8);
            foreach(var suffix in new[]{"_Masked_Opacity","_Masked_6","_Masked","_Opacity"})p=p.Replace(suffix,"");
            string f=p+(mode==0 ? "_D":mode==1 ? "_N":"_E");
            return Tex(f,mode==1)??(mode==0?Tex(p,false):null);
        }
        Material Resolve(string name, Material fallback) {
            var key=N(name);
            if(materialCache.TryGetValue(key,out var known))return known;
            if(!map.TryGetValue(key,out var row)) {
                var exact=map.Keys.Where(k=>key.StartsWith(k,StringComparison.Ordinal)&&key.Substring(k.Length).All(char.IsDigit)).OrderByDescending(x=>x.Length).FirstOrDefault();
                if(exact!=null)row=map[exact];else{missed.Add(name);return fallback;}
            }
            if(Is(row.name,"Glass2","Glass_Divider"))return fallback;
            var path=folder+"/"+row.name+".mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat) {mat=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=row.name}; AssetDatabase.CreateAsset(mat,path);}
            var tex=Param(row,0)??Fallback(row,0);var nm=Param(row,1)??Fallback(row,1);var em=Param(row,2)??Fallback(row,2);
            var sto=row.s??Array.Empty<ScalarParam>();var pcolor=(row.v??Array.Empty<VectorParam>()).FirstOrDefault(q=>new[]{"color","basecolor","tint","diffusecolor"}.Contains(N(q.k))&&q.v?.Length>=3);
            Color col=tex?new Color(.92f,.97f,1f):(fallback?fallback.color:new Color(.62f,.66f,.68f));
            if(!tex && pcolor!=null)col=new Color(Mathf.Clamp01(pcolor.v[0]),Mathf.Clamp01(pcolor.v[1]),Mathf.Clamp01(pcolor.v[2]),1);
            if(tex) {mat.SetTexture("_BaseMap",tex);numTextured++;}
            mat.SetColor("_BaseColor",col);
            var metal=sto.FirstOrDefault(x=>N(x.k)=="metallic"||N(x.k)=="metalness");var rough=sto.FirstOrDefault(x=>N(x.k)=="roughness");
            mat.SetFloat("_Metallic",metal!=null?Mathf.Clamp01(metal.v):Is(row.name,"chrome","copper") ? .68f : .16f);
            mat.SetFloat("_Smoothness",rough!=null?Mathf.Clamp01(1-rough.v):Is(row.name,"chrome") ? .51f : .31f);
            if(nm){mat.SetTexture("_BumpMap",nm);mat.SetFloat("_BumpScale",.78f);mat.EnableKeyword("_NORMALMAP");}
            var energy=sto.FirstOrDefault(x=>Is(x.k,"emissiveint","emissionstrength"));
            bool emit=em&&(energy==null||energy.v>.01f)||Is(row.name,"emissivesimple","masteremissivewhite");
            if(emit){if(em)mat.SetTexture("_EmissionMap",em);mat.SetColor("_EmissionColor",new Color(.27f,.39f,.47f));mat.EnableKeyword("_EMISSION");}
            if(Is(row.name,"Plant_01","Poster")&&tex){mat.SetFloat("_AlphaClip",1);mat.SetFloat("_Cutoff",.5f);mat.EnableKeyword("_ALPHATEST_ON");mat.renderQueue=2450;}
            EditorUtility.SetDirty(mat);
            materialCache[key]=mat;
            return mat;
        }
        var roots=scene.GetRootGameObjects();var env=roots.Single(g=>g.name.StartsWith("B4 • Control Rooms"));
        var meshes=env.GetComponentsInChildren<MeshRenderer>(true);int slots=0;
        foreach(var r in meshes) {
            if(Is(r.name,"doorleaf")) continue;
            var old=r.sharedMaterials; var orig=PrefabUtility.GetCorrespondingObjectFromSource(r);
            var src=orig?orig.sharedMaterials:Array.Empty<Material>();
            for(int i=0;i<old.Length&&i<src.Length;i++) {
                if(!src[i])continue;var repl=Resolve(src[i].name,old[i]);if(repl!=old[i]){old[i]=repl;slots++;}
            }
            r.sharedMaterials=old;PrefabUtility.RecordPrefabInstancePropertyModifications(r);
        }
        var h=JsonUtility.FromJson<Handoff>(File.ReadAllText(Root+"/MainMap_Unity_Handoff.json"));
        var prior=roots.FirstOrDefault(g=>g.name.StartsWith("B4 Lighting"));
        var carrier=new GameObject("B4 Lighting • Unreal Placement");SceneManager.MoveGameObjectToScene(carrier,scene);
        int lights=0;
        foreach(var s in h.lighting_reference_UE_only) {
            if(s.position_ue_cm?.Length!=3||s.intensity_ue<=0)continue;
            if(!Is(s.type,"pointlight","spotlight","rectlight","directionallight"))continue;
            var obj=new GameObject(s.label);obj.transform.SetParent(carrier.transform,false);
            obj.transform.localPosition=new Vector3(-s.position_ue_cm[0],s.position_ue_cm[2],s.position_ue_cm[1])*.01f;
            var l=obj.AddComponent<Light>();l.type=Is(s.type,"spot")?LightType.Spot:Is(s.type,"directional")?LightType.Directional:LightType.Point;
            l.color=new Color32((byte)s.color_srgb[0],(byte)s.color_srgb[1],(byte)s.color_srgb[2],255);
            l.intensity=l.type==LightType.Directional ? .22f : Mathf.Clamp(.065f*s.intensity_ue,.095f,1.35f);
            l.range=Is(s.label,"backroom")?4.4f:Is(s.label,"corridor","room")?5.6f:7f;
            l.shadows=LightShadows.None;
            if(l.type==LightType.Spot||l.type==LightType.Directional){
                float p=s.rotation_ue_deg[1]*Mathf.Deg2Rad,y=s.rotation_ue_deg[2]*Mathf.Deg2Rad;
                obj.transform.rotation=Quaternion.LookRotation(new Vector3(-Mathf.Cos(p)*Mathf.Cos(y),Mathf.Sin(p),Mathf.Cos(p)*Mathf.Sin(y)),Vector3.up);
                l.spotAngle=65;
            }
            lights++;
        }
        if(lights<35||slots<30||numTextured<8)throw new Exception($"Import insufficient: {slots} slots, {numTextured} textured, {lights} lights.");
        if(prior) UnityEngine.Object.DestroyImmediate(prior);
        SceneManager.SetActiveScene(scene);
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight=new Color(.27f,.32f,.34f);RenderSettings.reflectionIntensity=.21f;
        var fps=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<B4FirstPerson>()).SingleOrDefault();
        if(!fps||!fps.view||!fps.GetComponent<CharacterController>())throw new Exception("Missing FPS controller or camera");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
        var check=new Check{meshes=meshes.Length,slots=slots,materials=materialCache.Count,textured=numTextured,lights=lights,doors=env.GetComponentsInChildren<B4SlidingDoor>().Length,width=PlayerSettings.defaultScreenWidth,height=PlayerSettings.defaultScreenHeight,player=true,unmapped=missed.Count,sampleUnmapped=missed.Take(30).ToArray()};
        File.WriteAllText("Library/B4RestoreLook.json",JsonUtility.ToJson(check,true));Debug.Log("[B4] Original texture mappings and scene lights applied: "+JsonUtility.ToJson(check));
    }
}}


