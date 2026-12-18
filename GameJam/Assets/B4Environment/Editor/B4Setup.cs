using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
namespace GameJam.B4.Editor
{
static class B4Setup
{
    const string Base="Assets/B4Environment";
    const string Fbx=Base+"/MainMap_Unity.fbx";
    const string ScenePath="Assets/Scenes/B4_FirstPerson.unity";
    static readonly string Request="Library/B4Setup.request";
    static readonly string Report="Library/B4Setup.json";
    [InitializeOnLoadMethod] static void Schedule() {
        if(File.Exists(Request)) EditorApplication.delayCall+=TryBuild;
    }
    [MenuItem("Tools/B4/Open First Person Scene")]
    static void Open() {
        if(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)==null){TryBuild();return;}
        if(EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())EditorSceneManager.OpenScene(ScenePath);
    }
    static void TryBuild() {
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.delayCall+=TryBuild; return; }
        if(!File.Exists(Request)) return;
        File.Delete(Request);
        var activeBefore=SceneManager.GetActiveScene();
        try { Build(); } catch(Exception ex) { var draft=SceneManager.GetActiveScene(); if(draft!=activeBefore && draft.IsValid() && string.IsNullOrEmpty(draft.path)) EditorSceneManager.CloseScene(draft,true); File.WriteAllText(Report,ex.ToString()); Debug.LogException(ex); }
    }
    static string Norm(string x)=>new string(x.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    static bool Has(string x, string sub)=>Norm(x).Contains(Norm(sub));
    static Material Surface(string key,Color c,float metal,float gloss,bool glass=false) {
        var path=Base+"/Materials/"+key+".mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!m) {
            m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=key};
            AssetDatabase.CreateAsset(m,path);
        }
        m.SetColor("_BaseColor",c);m.SetFloat("_Metallic",metal);m.SetFloat("_Smoothness",gloss);
        if(glass) {
            m.SetFloat("_Surface",1);m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);m.SetFloat("_ZWrite",0);
            m.SetOverrideTag("RenderType","Transparent");m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.renderQueue=(int)RenderQueue.Transparent;m.SetShaderPassEnabled("ShadowCaster",false);
        }
        return m;
    }
    static void Build() {
        var importer=(ModelImporter)AssetImporter.GetAtPath(Fbx);
        if(importer==null)throw new Exception("Missing FBX");
        importer.isReadable=true;importer.importCameras=false;importer.importLights=false;importer.importAnimation=false;
        importer.SaveAndReimport();
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        if(!model || AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath))throw new Exception("Missing FBX or target scene already exists");
        if(!AssetDatabase.IsValidFolder(Base+"/Materials"))AssetDatabase.CreateFolder(Base,"Materials");
        var previouslyOpen=Enumerable.Range(0,SceneManager.sceneCount).Select(i=>SceneManager.GetSceneAt(i)).ToArray();
        foreach(var existing in previouslyOpen) {
            if(!existing.IsValid() || !existing.isLoaded || !string.IsNullOrEmpty(existing.path))continue;
            var retain="Assets/Scenes/Untitled_Before_B4_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+".unity";
            if(!EditorSceneManager.SaveScene(existing,retain))throw new Exception("Unable to preserve Untitled scene first.");
        }
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        var env=(GameObject)PrefabUtility.InstantiatePrefab(model,scene);env.name="B4 • Control Rooms and Corridors";
        var renderers=env.GetComponentsInChildren<MeshRenderer>();
        if(renderers.Length<300)throw new Exception("Unexpected map renderer count: "+renderers.Length);
        MeshRenderer Find(string label)=>renderers.FirstOrDefault(x=>Norm(x.name)==Norm(label))??renderers.FirstOrDefault(x=>Has(x.name,label));
        var entry=Find("01 Entry Corridor floor");var next=Find("Control 01 continuous floor");var c1=Find("02 Observation Room floor");
        if(!entry||!next||!c1)throw new Exception("Couldn't resolve spatial anchor nodes");
        var eb=entry.bounds;var room=c1.bounds;Vector3 forward=room.center-eb.center;forward.y=0;forward.Normalize();
        if(eb.size.y>1f||forward.sqrMagnitude<.5f||Vector3.Distance(eb.center,room.center)<2)throw new Exception("Unexpected import axes or units: "+eb+" "+room);
        var lateral=Vector3.Cross(Vector3.up,forward);
        var wall=Surface("B4_WhiteCoatedMetal",new Color(.62f,.68f,.70f),.1f,.34f);
        var metal=Surface("B4_DarkSlateMetal",new Color(.15f,.19f,.22f),.53f,.44f);
        var floor=Surface("B4_Floor",new Color(.30f,.35f,.37f),.15f,.31f);
        var back=Surface("B4_BackroomWhite",new Color(.76f,.79f,.77f),.0f,.26f);
        var glass=Surface("B4_ObservationGlass",new Color(.52f,.73f,.76f,.19f),.05f,.48f,true);
        var lum=Surface("B4_LightPanel",new Color(.78f,.88f,.90f),0,.24f);
        lum.EnableKeyword("_EMISSION");lum.SetColor("_EmissionColor",new Color(.39f,.51f,.56f));
        var doorMat=Surface("B4_SlidingDoor",new Color(.23f,.29f,.32f),.42f,.45f);
        var screen=Surface("B4_MonitorGlass",new Color(.09f,.16f,.19f),.2f,.57f);screen.EnableKeyword("_EMISSION");screen.SetColor("_EmissionColor",new Color(.018f,.052f,.073f));
        int colliders=0;var doors=new List<B4SlidingDoor>();
        foreach(var m in renderers) {
            var mf=m.GetComponent<MeshFilter>();if(!mf||!mf.sharedMesh)continue;
            var mesh=mf.sharedMesh; var b=m.bounds;var n=Norm(m.name);
            bool moving=n.Contains("doorleaf");
            var materials=m.sharedMaterials;
            for(int i=0;i<materials.Length;i++) {
                string mn=materials[i]?Norm(materials[i].name):"";
                var chosen = moving?doorMat:
                    n.Contains("pane")||mn.Contains("glass2")||mn.Contains("glassopacity")?glass:
                    n.Contains("monitor")&&(mn.Contains("screen")||mn.Contains("emiss"))?screen:
                    n.Contains("lightpanel")||mn.Contains("emissivewhite")?lum:
                    n.Contains("backroom")?back:
                    n.Contains("floor")||n.Contains("skirting")||mn.Contains("floor")?floor:
                    n.Contains("doorframe")||mn.Contains("chrome")||mn.Contains("plasticdark")||mn.Contains("rubber")?metal:wall;
                materials[i]=chosen;
            }
            m.sharedMaterials=materials;
            if(moving) {
                var d=m.gameObject.AddComponent<B4SlidingDoor>();bool lateralX=Mathf.Abs(lateral.x)>.7f;
                float w=lateralX?b.size.x:b.size.z;
                d.slideInWorld=lateral*(w+.14f);
                var box=m.gameObject.AddComponent<BoxCollider>();box.center=mesh.bounds.center;box.size=Vector3.Max(mesh.bounds.size,Vector3.one*.03f);
                doors.Add(d);colliders++;
            } else if(!n.Contains("decal")&&!n.Contains("lightpanel")&&b.size.sqrMagnitude>.003f) {
                var col=m.gameObject.AddComponent<MeshCollider>();col.sharedMesh=mesh;colliders++;
                m.gameObject.isStatic=true;
            }
        }
        if(doors.Count!=11)throw new Exception("Expected 11 unique moving leaves, found "+doors.Count);
        var player=new GameObject("FPS Player");
        var cc=player.AddComponent<CharacterController>();cc.height=1.8f;cc.radius=.32f;cc.center=Vector3.up*.90f;cc.stepOffset=.30f;cc.slopeLimit=53;cc.skinWidth=.035f;
        Vector3 spawn=eb.center-forward*1.75f;spawn.y=eb.max.y+.04f;
        player.transform.SetPositionAndRotation(spawn,Quaternion.LookRotation(forward,Vector3.up));
        var head=new GameObject("First Person Camera");head.tag="MainCamera";head.transform.SetParent(player.transform,false);head.transform.localPosition=new Vector3(0,1.63f,0);
        var cam=head.AddComponent<Camera>();cam.fieldOfView=67;cam.aspect=16f/9;cam.nearClipPlane=.045f;cam.farClipPlane=140;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.045f,.065f,.075f);
        head.AddComponent<AudioListener>();player.AddComponent<B4FirstPerson>().view=head.transform;
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.32f,.38f,.40f);RenderSettings.reflectionIntensity=.27f;
        var lights=new GameObject("B4 Lighting • Unity preview");
        void Point(string label,Vector3 pos,float intensity,float range,Color tint) {
            var o=new GameObject(label);o.transform.SetParent(lights.transform);o.transform.position=pos;
            var l=o.AddComponent<Light>();l.type=LightType.Point;l.intensity=intensity;l.range=range;l.color=tint;l.shadows=LightShadows.None;
        }
        var cold=new Color(.70f,.84f,1f);var soft=new Color(.88f,.94f,.94f);
        foreach(var f in renderers.Where(x=>Has(x.name,"corridor floor")||Has(x.name,"lobby floor")||Has(x.name,"observation room floor")||Has(x.name,"continuous floor"))) {
            var b=f.bounds;int count=Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(b.size.x,b.size.z)/4f));
            var axis=b.size.x>b.size.z?Vector3.right:Vector3.forward;float len=Mathf.Max(b.size.x,b.size.z);
            for(int i=0;i<count;i++) {var p=b.center+axis*((i+.5f)/count-.5f)*len; p.y=b.max.y+2.60f;Point("Corridor practical",p,1.62f,5.8f,(i%3==0)?cold:soft);}
        }
        foreach(var fixture in renderers.Where(x=>Has(x.name,"Backroom light panel"))) Point("Backroom practical",fixture.bounds.center-Vector3.up*.28f,.90f,4.6f,soft);
        var key=new GameObject("Soft cool ambience");key.transform.SetParent(lights.transform);
        key.transform.rotation=Quaternion.Euler(57,-22,0);var dl=key.AddComponent<Light>();dl.type=LightType.Directional;dl.intensity=.31f;dl.color=soft;dl.shadows=LightShadows.None;
        Physics.SyncTransforms();
        bool ground=Physics.Raycast(spawn+Vector3.up*.32f,Vector3.down,out var groundHit,1.25f,~0,QueryTriggerInteraction.Ignore)&&groundHit.collider.gameObject!=player;
        if(!ground) {
            var groundCol=entry.gameObject.GetComponent<MeshCollider>();
            if(!groundCol)throw new Exception("No collider under spawn");
            ground=groundCol.Raycast(new Ray(spawn+Vector3.up*.3f,Vector3.down),out groundHit,1.3f);
        }
        if(!ground)throw new Exception("Spawn ground check failed");
        EditorSceneManager.SaveScene(scene,ScenePath);
        var scenes=EditorBuildSettings.scenes.Where(z=>z.path!=ScenePath).ToList();scenes.Insert(0,new EditorBuildSettingsScene(ScenePath,true));EditorBuildSettings.scenes=scenes.ToArray();
        PlayerSettings.defaultScreenWidth=1920;PlayerSettings.defaultScreenHeight=1080;PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
        AssetDatabase.SaveAssets();
        EditorSceneManager.playModeStartScene=AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
        var original=Enumerable.Range(0,SceneManager.sceneCount).Select(i=>SceneManager.GetSceneAt(i)).Where(s=>s!=scene).ToArray();
        foreach(var other in original) if(!other.isDirty) EditorSceneManager.CloseScene(other,true);
        Selection.activeGameObject=player;
        var view=SceneView.lastActiveSceneView;if(view) {view.AlignViewToObject(head.transform);view.Repaint();}
        File.WriteAllText(Report,JsonUtility.ToJson(new Evidence{renderers=renderers.Length,colliders=colliders,doors=doors.Count,grounded=ground,scene=ScenePath,spawn=spawn,forward=forward,defaultWidth=PlayerSettings.defaultScreenWidth,defaultHeight=PlayerSettings.defaultScreenHeight},true));
        Debug.Log("[B4] Setup complete: "+renderers.Length+" meshes; "+doors.Count+" doors; floor check passed; 1920x1080.");
    }
    [Serializable] class Evidence { public int renderers,colliders,doors,defaultWidth,defaultHeight; public bool grounded; public string scene; public Vector3 spawn,forward; }
}
}


