using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// 메뉴 Tools/심사/굽힘 이음매 사진
// 굽힌 사본 씬(Play.unity)의 이음매를 눈으로 확인하는 사진을 GameJam/Logs/BendSnap/<시각>/에 PNG(1600×900)로 남긴다.
// 씬은 바꾸지 않는다: 임시 카메라·빛·표시 막대는 저장되지 않는 물체(HideAndDontSave)로 만들고 끝에 지운다.
// 가리는 물체는 Renderer.forceRenderingOff(직렬화되지 않는 값)로 잠깐만 끄고 되돌린다. 저장하지 않는다.
// 확인용이라 밝게: 임시 카메라는 후처리를 끄고, 그림자 없는 임시 방향광 하나를 켠다.
//
// 찍는 것
//  top.png              맵 전체를 위에서(직교). 바닥 위 2.6m보다 높은 것(천장·조명·고리 위 보)은 끄고 벽 윗면·바닥·고리 기둥만 보이게. 이음매마다 색 막대.
//  seamN_top.png        이음매 N 둘레 9m를 위에서 크게(바닥 쐐기 틈, 벽 끝이 어긋난 것).
//  seamN_a_front/left/right.png  앞 구간 쪽 3.5m, 눈높이 1.6m에서 이음매 정면 / 왼쪽 벽 이음부 / 오른쪽 벽 이음부.
//  seamN_b_front/left/right.png  뒤 구간 쪽 3.5m에서 돌아보며 같은 셋.
//  seamN_out.png        맵 밖 오른쪽(+x, 방이 없는 쪽) 위에서 비스듬히 고리와 양쪽 벽·천장이 만나는 곳.
//  눈높이 사진은 이음매 6m 안의 문짝을 그 장면 동안만 끈다. 하늘(푸른 그러데이션)이 보이면 그 자리가 뚫린 것이다.
// 이음매 위치·각은 PlayBend가 남긴 "굽힘 이음매 N (±각°, z …)" 표식에서 읽고, 없으면 "이음매 N 고리 (…, ±각°)" 고리에서 읽는다.
public static class PlayBendSnap
{
    const string ScenePath = "Assets/Scenes/Play.unity";
    const int W = 1600, H = 900;
    const float Eye = 1.6f, Back = 3.5f;
    static readonly Color[] BarColors =
    {
        new Color(1f, 0.15f, 0.1f), new Color(1f, 0.6f, 0f), new Color(0.3f, 1f, 0.2f), new Color(0.1f, 0.85f, 1f), new Color(1f, 0.2f, 1f),
    };
    static readonly string[] BarNames = { "빨강", "주황", "연두", "하늘", "분홍" };

    struct Seam { public int N; public Vector3 P; public float YawPrev, Angle; public string Source; }

    [MenuItem("Tools/심사/굽힘 이음매 사진")]
    public static void Snap()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[PlayBendSnap] Play 모드를 끈 뒤 다시 실행하세요.");
            return;
        }
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            {
                Debug.LogError("[PlayBendSnap] 씬이 없습니다: " + ScenePath);
                return;
            }
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        string root = Directory.GetParent(Application.dataPath).FullName;
        string dir = System.IO.Path.Combine(root, "Logs", "BendSnap", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        Directory.CreateDirectory(dir);
        var log = new StringBuilder();
        log.AppendLine("[PlayBendSnap] " + scene.path + " → " + dir);

        var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
        var seams = ReadSeams(all);
        log.AppendLine($"  이음매 {seams.Count}개: " + string.Join(", ", seams.Select(s =>
            $"{s.N}({BarNames[(s.N - 1) % BarNames.Length]} 막대) 축 ({s.P.x:F2}, {s.P.y:F2}, {s.P.z:F2}) 앞 방향 {s.YawPrev:F1}° 각 {s.Angle:+0;-0}° [{s.Source}]")));
        if (seams.Count == 0) log.AppendLine("  이음매 표식·고리를 못 찾았다(굽힘 전 씬?). 위에서 본 지도만 찍는다.");

        var temps = new List<Object>();
        var hidden = new List<Renderer>();
        RenderTexture rt = null;
        Texture2D tex = null;
        int shots = 0, blank = 0;
        var index = new StringBuilder();
        try
        {
            rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            rt.Create();
            temps.Add(rt);
            tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            temps.Add(tex);

            var camGo = EditorUtility.CreateGameObjectWithHideFlags("BendSnap Camera", HideFlags.HideAndDontSave, typeof(Camera));
            temps.Add(camGo);
            var cam = camGo.GetComponent<Camera>();
            cam.enabled = false;
            cam.targetTexture = rt;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            cam.useOcclusionCulling = false;
            var urp = camGo.GetComponent<UniversalAdditionalCameraData>();
            if (urp == null) urp = camGo.AddComponent<UniversalAdditionalCameraData>();
            urp.renderPostProcessing = false;
            urp.renderShadows = true;

            var lightGo = EditorUtility.CreateGameObjectWithHideFlags("BendSnap Light", HideFlags.HideAndDontSave, typeof(Light));
            temps.Add(lightGo);
            var light = lightGo.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.color = Color.white;
            light.shadows = LightShadows.None;
            lightGo.transform.rotation = Quaternion.Euler(55f, -35f, 0f);

            // 표시 막대(위에서 본 지도용)
            var barMats = new List<Material>();
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Unlit/Color");
            foreach (var s in seams)
            {
                var m = new Material(unlit) { hideFlags = HideFlags.HideAndDontSave };
                var c = BarColors[(s.N - 1) % BarColors.Length];
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                temps.Add(m);
                var bar = EditorUtility.CreateGameObjectWithHideFlags($"BendSnap Bar {s.N}", HideFlags.HideAndDontSave, typeof(MeshFilter), typeof(MeshRenderer));
                temps.Add(bar);
                bar.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                var mr = bar.GetComponent<MeshRenderer>();
                mr.sharedMaterial = m;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                float mid = s.YawPrev + s.Angle / 2f;
                bar.transform.SetPositionAndRotation(s.P + Vector3.up * 0.08f, Quaternion.Euler(0f, mid, 0f));
                bar.transform.localScale = new Vector3(9f, 0.06f, 0.22f);
                barMats.Add(m);
            }

            var renderers = all.SelectMany(t => t.GetComponents<Renderer>()).Where(r => r != null && !(r.hideFlags.HasFlag(HideFlags.DontSave))).ToList();
            float floorY = seams.Count > 0 ? seams.Average(s => s.P.y) : 1.49f;

            void Read()
            {
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
            }
            void Take(string name, string what)
            {
                Render(cam, rt, false);
                Read();
                // Camera.Render가 빈 그림을 내면(파이프라인에 따라) 렌더 요청으로 한 번 더.
                if (IsBlank(tex) && Render(cam, rt, true)) Read();
                if (IsBlank(tex)) blank++;
                File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                var t = cam.transform;
                index.AppendLine($"{name}.png\t{what}\t카메라 ({t.position.x:F2}, {t.position.y:F2}, {t.position.z:F2}) 방향 ({t.forward.x:F2}, {t.forward.y:F2}, {t.forward.z:F2}){(cam.orthographic ? $" 직교 반높이 {cam.orthographicSize:F1}m" : $" 시야 {cam.fieldOfView:F0}°")}");
                shots++;
            }

            // 1. 위에서 본 지도: 머리 위(바닥 + 2.6m)보다 높은 것과 맵 전체를 감싸는 것(하늘)을 잠깐 끈다.
            var overhead = renderers.Where(r => r.enabled && !r.forceRenderingOff && (Huge(r) || r.bounds.min.y > floorY + 2.6f)).ToList();
            foreach (var r in overhead) { r.forceRenderingOff = true; hidden.Add(r); }
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.12f, 0.12f, 0.14f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60f;
            {
                var b = MapBounds(renderers, floorY);
                float size = Mathf.Max(b.size.x / 2f, b.size.z / 2f / ((float)W / H)) * 1.03f;
                cam.orthographicSize = size;
                // 화면 오른쪽 = +z(진행 방향), 화면 위 = -x(왼쪽 방들).
                cam.transform.SetPositionAndRotation(new Vector3(b.center.x, floorY + 30f, b.center.z), Quaternion.LookRotation(Vector3.down, Vector3.left));
                Take("top", $"맵 전체 위에서(z {b.min.z:F1}~{b.max.z:F1}, x {b.min.x:F1}~{b.max.x:F1}). 바닥+2.6m 위는 끔. 막대 색은 로그 참고");
            }
            foreach (var s in seams)
            {
                float mid = s.YawPrev + s.Angle / 2f;
                var right = Quaternion.Euler(0f, mid, 0f) * Vector3.right;
                cam.orthographicSize = 4.5f;
                cam.transform.SetPositionAndRotation(s.P + Vector3.up * 30f, Quaternion.LookRotation(Vector3.down, -right));
                Take($"seam{s.N}_top", $"이음매 {s.N} 둘레를 위에서(화면 오른쪽 = 진행 방향). 바닥 쐐기 틈·벽 끝 어긋남");
            }
            Restore(hidden);
            // 막대는 눈높이 사진에서는 끈다.
            foreach (var go in temps.OfType<GameObject>().Where(g => g.name.StartsWith("BendSnap Bar"))) go.GetComponent<MeshRenderer>().forceRenderingOff = true;

            // 2. 이음매마다 눈높이 여섯 장 + 바깥 한 장
            cam.orthographic = false;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 140f;
            var doors = all.SelectMany(t => t.GetComponents<MonoBehaviour>())
                .Where(mb => mb != null && (mb is WorldDoor || mb.GetType().Name == "B4SlidingDoor")).ToList();
            foreach (var s in seams)
            {
                var fwdPrev = Quaternion.Euler(0f, s.YawPrev, 0f) * Vector3.forward;
                var fwdNext = Quaternion.Euler(0f, s.YawPrev + s.Angle, 0f) * Vector3.forward;
                var rightMid = Quaternion.Euler(0f, s.YawPrev + s.Angle / 2f, 0f) * Vector3.right;
                var up = Vector3.up;
                Vector3 a = s.P - fwdPrev * Back + up * Eye;
                Vector3 b = s.P + fwdNext * Back + up * Eye;
                Vector3 center = s.P + up * Eye;
                Vector3 jl = s.P - rightMid * 2.1f + up * 1.5f;
                Vector3 jr = s.P + rightMid * 2.1f + up * 1.5f;

                foreach (var d in doors)
                {
                    if (Vector3.Distance(d.transform.position, s.P + up * 1.2f) > 6f) continue;
                    foreach (var r in d.GetComponentsInChildren<Renderer>(true))
                        if (!r.forceRenderingOff) { r.forceRenderingOff = true; hidden.Add(r); }
                }
                cam.fieldOfView = 75f;
                Look(cam, a, center); Take($"seam{s.N}_a_front", $"이음매 {s.N}: 앞 구간 {Back}m에서 정면");
                Look(cam, a, jl); Take($"seam{s.N}_a_left", $"이음매 {s.N}: 앞 구간에서 왼쪽 벽 이음부");
                Look(cam, a, jr); Take($"seam{s.N}_a_right", $"이음매 {s.N}: 앞 구간에서 오른쪽 벽 이음부");
                Look(cam, b, center); Take($"seam{s.N}_b_front", $"이음매 {s.N}: 뒤 구간 {Back}m에서 돌아보며 정면");
                Look(cam, b, jl); Take($"seam{s.N}_b_left", $"이음매 {s.N}: 뒤 구간에서 왼쪽 벽 이음부");
                Look(cam, b, jr); Take($"seam{s.N}_b_right", $"이음매 {s.N}: 뒤 구간에서 오른쪽 벽 이음부");
                Restore(hidden);

                // 맵 밖 오른쪽 위에서 비스듬히(오른쪽은 방이 없는 쪽).
                cam.fieldOfView = 60f;
                Look(cam, s.P + rightMid * 7f + up * 7f - fwdPrev * 1.5f, s.P + up * 3.0f);
                Take($"seam{s.N}_out", $"이음매 {s.N}: 맵 밖 오른쪽 위에서 고리·벽·천장이 만나는 곳");
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            log.AppendLine("  예외: " + e.Message);
        }
        finally
        {
            Restore(hidden);
            foreach (var o in temps)
            {
                if (o == null) continue;
                if (o is RenderTexture r) r.Release();
                Object.DestroyImmediate(o);
            }
        }

        File.WriteAllText(System.IO.Path.Combine(dir, "shots.txt"), index.ToString(), new UTF8Encoding(false));
        log.AppendLine($"  {shots}장 저장(목록 shots.txt){(blank > 0 ? $", 그중 {blank}장은 거의 새까맣다(렌더 실패 의심)" : "")}. 씬은 바꾸지 않았다.");
        log.AppendLine("[PlayBendSnap] DONE " + dir);
        Debug.Log(log.ToString());
    }

    static List<Seam> ReadSeams(List<Transform> all)
    {
        var list = new List<Seam>();
        var angleRx = new Regex(@"([+-]?\d+(?:\.\d+)?)°");
        var numRx = new Regex(@"^\D*?(\d+)");
        foreach (var t in all.Where(t => t.name.StartsWith(PlayBend.MarkerPrefix)))
        {
            var am = angleRx.Match(t.name);
            var nm = numRx.Match(t.name.Substring(PlayBend.MarkerPrefix.Length));
            if (!am.Success || !nm.Success) continue;
            list.Add(new Seam { N = int.Parse(nm.Groups[1].Value), P = t.position, YawPrev = t.eulerAngles.y, Angle = float.Parse(am.Groups[1].Value), Source = "표식" });
        }
        if (list.Count > 0) return list.OrderBy(s => s.N).ToList();
        // 표식이 없던 예전 씬: 고리(앞 구간 방향 + 각/2로 서 있다)에서 읽는다.
        foreach (var t in all.Where(t => t.name.StartsWith("이음매 ") && t.name.Contains("고리")))
        {
            var am = angleRx.Match(t.name);
            var nm = numRx.Match(t.name);
            if (!am.Success || !nm.Success) continue;
            float ang = float.Parse(am.Groups[1].Value);
            list.Add(new Seam { N = int.Parse(nm.Groups[1].Value), P = t.position, YawPrev = t.eulerAngles.y - ang / 2f, Angle = ang, Source = "고리" });
        }
        return list.OrderBy(s => s.N).ToList();
    }

    static bool Render(Camera cam, RenderTexture rt, bool viaRequest)
    {
        cam.targetTexture = rt;
        if (!viaRequest)
        {
            cam.Render();
            return true;
        }
        var req = new RenderPipeline.StandardRequest { destination = rt };
        if (!RenderPipeline.SupportsRenderRequest(cam, req)) return false;
        RenderPipeline.SubmitRenderRequest(cam, req);
        return true;
    }

    static void Look(Camera cam, Vector3 from, Vector3 to)
    {
        var dir = to - from;
        cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward, Vector3.up));
    }

    static bool Huge(Renderer r) => r.bounds.size.magnitude > 300f;

    // 복도·방이 있는 범위(로비 앞쪽 z<-1과 맵 전체를 감싸는 것은 빼고).
    static Bounds MapBounds(List<Renderer> rs, float floorY)
    {
        bool has = false;
        var b = new Bounds();
        foreach (var r in rs)
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || Huge(r)) continue;
            var rb = r.bounds;
            if (rb.center.z < -1f || rb.center.y > floorY + 6f || rb.center.y < floorY - 3f) continue;
            if (!has) { b = rb; has = true; } else b.Encapsulate(rb);
        }
        if (!has) b = new Bounds(new Vector3(-3.15f, floorY, 50f), new Vector3(30f, 4f, 102f));
        b.Expand(new Vector3(2f, 0f, 2f));
        return b;
    }

    static bool IsBlank(Texture2D t)
    {
        float sum = 0f;
        int n = 0;
        for (int y = 10; y < H; y += 97)
            for (int x = 10; x < W; x += 131) { var c = t.GetPixel(x, y); sum += c.r + c.g + c.b; n++; }
        return sum / Mathf.Max(1, n) < 0.02f;
    }

    static void Restore(List<Renderer> hidden)
    {
        foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
        hidden.Clear();
    }
}
