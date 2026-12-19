using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

// Play 씬 화면 전체의 분위기: 후처리 볼륨, 안개, 주변광. PlaySceneBuilder가 꾸밈 뒤에 부른다.
//
// 팀원 볼륨(B4 Cinematic Look 등)과 프로필 에셋은 읽기만 한다. 우리 것은 우선순위가 더 높은 전역 볼륨 하나
// (심사 (자동 생성)/분위기, 프로필 Assets/Art/Play/PlayLook.asset)로 얹는다. 팀원 전역 볼륨에 이미 있는 효과
// (Bloom·Tonemapping·SplitToning)는 넣지 않는다. 색 보정은 대비 +10, 채도 +8만 덮어쓴다(색온도·틴트·노출은 그대로).
// 화면이 남회색 한 가지라 그림자에 남색을 더하지 않는다. 색은 구역 빛으로 만든다.
public static class PlayLook
{
    const string ProfilePath = "Assets/Art/Play/PlayLook.asset";
    const string RootName = "심사 (자동 생성)";
    const float Priority = 50f;          // 팀원 볼륨 최고 31보다 위

    // 값(추정치는 그림을 보고 고친다)
    const float VignetteIntensity = 0.26f, VignetteSmooth = 0.45f;
    const float GrainIntensity = 0.17f;
    const float Contrast = 10f, Saturation = 8f;
    const float FogDensity = 0.02f;
    static readonly Color FogColor = new Color(0.055f, 0.06f, 0.07f);           // 벽(0.30)보다 훨씬 어두운 남회색
    static readonly Color AmbSky = new Color(0x3A / 255f, 0x46 / 255f, 0x60 / 255f);
    static readonly Color AmbEquator = new Color(0x2A / 255f, 0x2F / 255f, 0x3A / 255f);
    static readonly Color AmbGround = new Color(0x1C / 255f, 0x1A / 255f, 0x18 / 255f);

    public static string Report { get; private set; } = "";

    public static void Apply(Transform root)
    {
        var log = new StringBuilder("분위기:\n");

        // 1) 팀원이 이미 가진 것 읽기
        var teamGlobal = new HashSet<Type>();
        foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (v == null || v.transform.root.name == RootName) continue;
            var prof = v.sharedProfile;
            log.AppendLine($"  팀원 볼륨 '{v.name}' 전역 {v.isGlobal} 우선순위 {v.priority} 가중치 {v.weight} 켜짐 {v.enabled && v.gameObject.activeInHierarchy} 프로필 {(prof != null ? prof.name : "-")}");
            if (prof == null) continue;
            foreach (var c in prof.components)
            {
                if (c == null || !c.active) continue;
                var set = c.parameters.Select((p, i) => (p, i)).Where(x => x.p.overrideState).Select(x => ParamName(c, x.i) + "=" + ValueOf(x.p)).ToList();
                log.AppendLine($"    {c.GetType().Name}: {(set.Count == 0 ? "(덮어쓴 값 없음)" : string.Join(", ", set))}");
                if (v.isGlobal && set.Count > 0) teamGlobal.Add(c.GetType());
            }
        }
        foreach (var name in new[] { "B4 Cinematic Look", "B4 Strip Light and Local Haze", "B4 Corridor and Control Exposure" })
        {
            var go = GameObject.Find(name);
            log.AppendLine($"  팀원 오브젝트 '{name}': " + (go == null ? "없음" : "있음(" + string.Join(", ", go.GetComponents<Component>().Select(c => c != null ? c.GetType().Name : "?")) + ")"));
        }

        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp == null) urp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        bool hdr = urp != null && urp.supportsHDR;
        log.AppendLine($"  URP 에셋: {(urp != null ? urp.name : "없음")}, HDR {(hdr ? "켜짐" : "꺼짐")}");

        // 2) 우리 볼륨
        var old = root.Find("분위기");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
        if (existing != null) AssetDatabase.DeleteAsset(ProfilePath);
        if (!AssetDatabase.IsValidFolder("Assets/Art")) AssetDatabase.CreateFolder("Assets", "Art");
        if (!AssetDatabase.IsValidFolder("Assets/Art/Play")) AssetDatabase.CreateFolder("Assets/Art", "Play");
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, ProfilePath);
        var setLog = new List<string>();

        var vig = Add<Vignette>(profile);
        vig.intensity.overrideState = true; vig.intensity.value = VignetteIntensity;
        vig.smoothness.overrideState = true; vig.smoothness.value = VignetteSmooth;
        setLog.Add($"Vignette {VignetteIntensity}/부드러움 {VignetteSmooth}" + (teamGlobal.Contains(typeof(Vignette)) ? "(팀원 값 위에 덮음)" : ""));

        var grain = Add<FilmGrain>(profile);
        grain.type.overrideState = true; grain.type.value = FilmGrainLookup.Thin1;
        grain.intensity.overrideState = true; grain.intensity.value = GrainIntensity;
        grain.response.overrideState = true; grain.response.value = 0.8f;
        setLog.Add($"FilmGrain Thin1 {GrainIntensity}");

        var ca = Add<ColorAdjustments>(profile);
        ca.contrast.overrideState = true; ca.contrast.value = Contrast;
        ca.saturation.overrideState = true; ca.saturation.value = Saturation;
        setLog.Add($"ColorAdjustments 대비 +{Contrast}, 채도 +{Saturation}(노출·색 필터는 팀원 값 그대로)");

        if (!teamGlobal.Contains(typeof(Bloom)))
        {
            var bloom = Add<Bloom>(profile);
            bloom.threshold.overrideState = true; bloom.threshold.value = 1.0f;
            bloom.intensity.overrideState = true; bloom.intensity.value = 0.3f;
            bloom.scatter.overrideState = true; bloom.scatter.value = 0.6f;
            setLog.Add("Bloom 1.0/0.3/0.6");
        }
        else setLog.Add("Bloom 뺌(팀원 전역 볼륨에 있음)");
        if (!teamGlobal.Contains(typeof(Tonemapping)) && hdr)
        {
            var tm = Add<Tonemapping>(profile);
            tm.mode.overrideState = true; tm.mode.value = TonemappingMode.Neutral;
            setLog.Add("Tonemapping Neutral");
        }
        else setLog.Add(hdr ? "Tonemapping 뺌(팀원 것 유지)" : "Tonemapping 뺌(HDR 꺼짐)");

        foreach (var c in profile.components) EditorUtility.SetDirty(c);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        var vgo = new GameObject("분위기");
        vgo.transform.SetParent(root, false);
        var teamCinematic = GameObject.Find("B4 Cinematic Look");
        if (teamCinematic != null) vgo.layer = teamCinematic.layer;
        var vol = vgo.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.priority = Priority;
        vol.weight = 1f;
        vol.sharedProfile = profile;
        log.AppendLine($"  우리 전역 볼륨 '{RootName}/분위기' 우선순위 {Priority}, 레이어 {LayerMask.LayerToName(vgo.layer)}: " + string.Join(", ", setLog));

        // 3) 플레이어 카메라 후처리(렌더 텍스처로 그리는 감시 카메라는 건드리지 않는다)
        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (cam == null) continue;
            bool cctv = cam.targetTexture != null || cam.GetComponentInParent<PlayCctv>() != null;
            var data = cam.GetComponent<UniversalAdditionalCameraData>();
            string before = data != null ? data.renderPostProcessing.ToString() : "데이터 없음";
            if (!cctv && data != null && !data.renderPostProcessing)
            {
                data.renderPostProcessing = true;
                EditorUtility.SetDirty(data);
            }
            bool inMask = data == null || (data.volumeLayerMask.value & (1 << vgo.layer)) != 0;
            log.AppendLine($"  카메라 '{cam.name}': 후처리 {before} → {(data != null ? data.renderPostProcessing.ToString() : "-")}{(cctv ? " (감시 카메라라 그대로)" : "")}, 우리 볼륨 레이어 포함 {inMask}");
        }

        // 4) 안개: 팀원이 RenderSettings 안개를 켰으면 그대로, 아니면 아주 옅은 지수 제곱 안개
        log.AppendLine($"  안개 전: 켜짐 {RenderSettings.fog}, 방식 {RenderSettings.fogMode}, 색 {RenderSettings.fogColor}, 밀도 {RenderSettings.fogDensity}");
        if (!RenderSettings.fog)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = FogColor;
            RenderSettings.fogDensity = FogDensity;
            log.AppendLine($"  안개 후: 지수 제곱, 색 {FogColor}, 밀도 {FogDensity}");
        }
        else log.AppendLine("  안개: 팀원이 켜 두어 그대로 둔다.");

        // 5) 주변광: 세 색(하늘 #3A4660, 수평 #2A2F3A, 바닥 #1C1A18). 전 값을 남긴다.
        log.AppendLine($"  주변광 전: {RenderSettings.ambientMode}, 하늘 {RenderSettings.ambientSkyColor}, 수평 {RenderSettings.ambientEquatorColor}, 바닥 {RenderSettings.ambientGroundColor}, 세기 {RenderSettings.ambientIntensity}");
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = AmbSky;
        RenderSettings.ambientEquatorColor = AmbEquator;
        RenderSettings.ambientGroundColor = AmbGround;
        DynamicGI.UpdateEnvironment();
        log.AppendLine($"  주변광 후: Trilight, 하늘 {AmbSky}, 수평 {AmbEquator}, 바닥 {AmbGround}");

        Report = log.ToString().TrimEnd();
    }

    static T Add<T>(VolumeProfile profile) where T : VolumeComponent
    {
        var c = profile.Add<T>();
        c.name = typeof(T).Name;
        AssetDatabase.AddObjectToAsset(c, profile);
        return c;
    }

    static string ParamName(VolumeComponent c, int index)
    {
        var fields = c.GetType().GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Where(f => typeof(VolumeParameter).IsAssignableFrom(f.FieldType)).ToList();
        foreach (var f in fields)
            if (ReferenceEquals(f.GetValue(c), c.parameters[index])) return f.Name;
        return "#" + index;
    }

    static string ValueOf(VolumeParameter p)
    {
        try
        {
            var prop = p.GetType().GetProperty("value");
            var v = prop != null ? prop.GetValue(p) : null;
            return v == null ? "-" : v is float f ? f.ToString("0.###") : v.ToString();
        }
        catch { return "?"; }
    }
}
