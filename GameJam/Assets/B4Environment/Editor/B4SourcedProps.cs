using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace GameJam.B4.Editor
{
    /// <summary>
    /// 외부에서 가져온 소품을 지금 열려 있는 씬의 Hierarchy에 넣는다.
    /// 메뉴: Tools/B4/Place Sci-Fi Drone, Place Emergency Stop Button, Place Trolley Railway
    /// </summary>
    public static class B4SourcedProps
    {
        const string DronePrefab = "Assets/Free Sci-Fi Drone/Drone/Prefab/Drone_LODs.prefab";

        const string ButtonDir = "Assets/B4Environment/Sourced/EmergencyStopButton/";
        const string ButtonPrefab = ButtonDir + "EmergencyStopButton.prefab";
        // 원본 OBJ는 폭 200 단위. 0.0005배로 가져와 폭 10cm로 맞춘다.
        const float ButtonImportScale = 0.0005f;

        const string RailDir = "Assets/B4Environment/Sourced/RailTrack/";
        const string RailPrefab = RailDir + "TrolleyRailway.prefab";
        // 옆 선로 곡선(RailTrack_BranchCurve.obj, 반지름 20m, 길이 10m)이 끝나는 지점과 방향. art-source/rail-track/build.mjs의 출력값.
        static readonly Vector3 CurveEnd = new Vector3(2.4483f, 0f, 9.5885f);
        const float CurveEndYaw = 28.648f;
        // 분기점에서 두 선로가 같은 높이로 겹치면 깜빡이므로 옆 선로를 3mm 낮춘다.
        const float SideTrackDrop = 0.003f;

        // Library는 git에 올라가지 않으므로, 요청 파일을 만든 PC에서만 한 번 자동 실행된다.
        // 파일 내용은 "drone", "button", "railway" 중 하나.
        const string RequestFile = "Library/B4SourcedProps.request";
        const string ResultFile = "Library/B4SourcedProps.result.txt";
        const string CaptureFile = "Library/B4SourcedProps.png";

        [MenuItem("Tools/B4/Place Sci-Fi Drone")]
        public static void PlaceDrone()
        {
            Place(LoadPrefab(DronePrefab), "Sci-Fi Drone");
        }

        [MenuItem("Tools/B4/Place Emergency Stop Button")]
        public static void PlaceButton()
        {
            Place(EnsureButtonPrefab(), "Emergency Stop Button");
        }

        [MenuItem("Tools/B4/Place Trolley Railway")]
        public static void PlaceRailway()
        {
            Place(EnsureRailwayPrefab(), "Trolley Railway");
        }

        [InitializeOnLoadMethod]
        static void WatchForRequest()
        {
            if (File.Exists(RequestFile)) EditorApplication.update += RunRequestWhenIdle;
        }

        static void RunRequestWhenIdle()
        {
            if (!File.Exists(RequestFile))
            {
                EditorApplication.update -= RunRequestWhenIdle;
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;

            EditorApplication.update -= RunRequestWhenIdle;
            string what = File.ReadAllText(RequestFile).Trim();
            File.Delete(RequestFile);
            try
            {
                string prefabPath = what == "drone" ? DronePrefab : what == "button" ? ButtonPrefab : what == "railway" ? RailPrefab : null;
                if (prefabPath == null) throw new Exception("unknown request '" + what + "'");

                var scene = SceneManager.GetActiveScene();
                // 이미 씬에 있으면 새로 넣지 않고 상태만 다시 보고한다.
                var go = FindInstance(scene, prefabPath);
                bool alreadyThere = go;
                if (!go)
                    go = what == "drone" ? Place(LoadPrefab(DronePrefab), "Sci-Fi Drone")
                        : what == "button" ? Place(EnsureButtonPrefab(), "Emergency Stop Button")
                        : Place(EnsureRailwayPrefab(), "Trolley Railway");
                var renderers = go.GetComponentsInChildren<Renderer>(true);
                Report((alreadyThere ? "already there: '" : "placed '") + go.name + "' in " + scene.path + " at " + go.transform.position.ToString("F3")
                    + "; size " + BoundsOf(go).size.ToString("F3") + "; " + renderers.Length + " renderer(s); materials: "
                    + string.Join(", ", renderers.SelectMany(r => r.sharedMaterials).Select(m => m ? m.name : "(none)").Distinct()) + MaterialNote(go));
                Capture(go);
            }
            catch (Exception e)
            {
                Report("failed: " + e.Message);
                Debug.LogException(e);
            }
        }

        static GameObject Place(GameObject prefab, string instanceName)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Play 모드를 끈 뒤 다시 실행하세요.");

            var scene = SceneManager.GetActiveScene();
            var view = SceneView.lastActiveSceneView;
            var position = PickPosition(view);

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            Undo.RegisterCreatedObjectUndo(go, "Place " + instanceName);
            go.name = instanceName;
            go.transform.position = position;

            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
            if (view) view.FrameSelected();
            return go;
        }

        // Scene 뷰가 보고 있는 중심점. 그 자리에 다른 소품이 있으면 옆으로 비켜 놓고, 바로 아래에 바닥이나 책상이 있으면 그 위에 올린다.
        static Vector3 PickPosition(SceneView view)
        {
            if (!view)
            {
                var cam = Camera.main;
                return cam ? cam.transform.position + cam.transform.forward * 3f : Vector3.zero;
            }

            var p = view.pivot;
            var right = view.camera ? view.camera.transform.right : Vector3.right;
            right.y = 0f;
            right = right.sqrMagnitude > 0.0001f ? right.normalized : Vector3.right;

            var props = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                .Select(r => r.bounds)
                .Where(b => Mathf.Max(b.size.x, b.size.y, b.size.z) < 4f)
                .ToArray();
            for (int i = 0; i < 40 && props.Any(b => b.Contains(p)); i++) p += right * 0.25f;

            if (Physics.Raycast(p + Vector3.up * 0.05f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
            return p;
        }

        static GameObject LoadPrefab(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) throw new Exception("프리팹을 찾지 못했습니다: " + path);
            return prefab;
        }

        // 버튼은 OBJ와 텍스처만 있으므로, 처음 한 번 임포트 설정을 맞추고 URP 머티리얼과 프리팹을 만든다.
        static GameObject EnsureButtonPrefab()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ButtonPrefab);
            if (prefab) return prefab;

            string modelPath = ButtonDir + "EmergencyStopButton.obj";
            var model = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (!model) throw new Exception("버튼 모델을 찾지 못했습니다: " + modelPath);
            model.globalScale = ButtonImportScale;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.SaveAndReimport();

            var material = EnsureLitMaterial(ButtonDir + "EmergencyStopButton");

            var temp = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(modelPath));
            try
            {
                foreach (var r in temp.GetComponentsInChildren<Renderer>(true))
                    r.sharedMaterials = Enumerable.Repeat(material, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                prefab = PrefabUtility.SaveAsPrefabAsset(temp, ButtonPrefab);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(temp);
            }
            if (!prefab) throw new Exception("버튼 프리팹을 저장하지 못했습니다.");
            return prefab;
        }

        // 트롤리 딜레마용 선로: 접근 구간 10m, 분기점(프리팹 원점)에서 앞 선로 20m와 오른쪽으로 갈라지는 옆 선로 20m.
        static GameObject EnsureRailwayPrefab()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RailPrefab);
            if (prefab) return prefab;

            // OBJ 안의 머티리얼 이름 -> URP 머티리얼
            var materials = new Dictionary<string, Material>
            {
                { "track", EnsureLitMaterial(RailDir + "RailTrack_Sleepers") },
                { "rail_steel", EnsureLitMaterial(RailDir + "RailTrack_Rail") },
                { "ballast", EnsureLitMaterial(RailDir + "RailTrack_Ballast") },
            };
            var straight = ImportRailModel(RailDir + "RailTrack_Straight.obj", materials);
            var curve = ImportRailModel(RailDir + "RailTrack_BranchCurve.obj", materials);

            var root = new GameObject("TrolleyRailway");
            try
            {
                var drop = Vector3.down * SideTrackDrop;
                AddPiece(root, straight, "Approach", new Vector3(0f, 0f, -10f), 0f);
                AddPiece(root, straight, "Main track A", Vector3.zero, 0f);
                AddPiece(root, straight, "Main track B", new Vector3(0f, 0f, 10f), 0f);
                AddPiece(root, curve, "Side track curve", drop, 0f);
                AddPiece(root, straight, "Side track straight", CurveEnd + drop, CurveEndYaw);
                prefab = PrefabUtility.SaveAsPrefabAsset(root, RailPrefab);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
            if (!prefab) throw new Exception("선로 프리팹을 저장하지 못했습니다.");
            return prefab;
        }

        static GameObject ImportRailModel(string path, Dictionary<string, Material> materials)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (!importer) throw new Exception("선로 모델을 찾지 못했습니다: " + path);
            importer.globalScale = 1f;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var pair in materials)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
            importer.SaveAndReimport();
            return LoadPrefab(path);
        }

        static void AddPiece(GameObject root, GameObject model, string name, Vector3 localPosition, float yaw)
        {
            var piece = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            piece.name = name;
            piece.transform.localPosition = localPosition;
            piece.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        // basePath + "_Color.png", "_Normal.png", "_MetallicSmoothness.png"로 basePath + "_URP.mat"를 만든다.
        static Material EnsureLitMaterial(string basePath)
        {
            string path = basePath + "_URP.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;

            var color = ImportTexture(basePath + "_Color.png", t => { });
            var normal = ImportTexture(basePath + "_Normal.png", t => t.textureType = TextureImporterType.NormalMap);
            var metallicSmoothness = ImportTexture(basePath + "_MetallicSmoothness.png", t => t.sRGBTexture = false);

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) throw new Exception("URP Lit 셰이더를 찾지 못했습니다.");
            material = new Material(shader);
            material.SetTexture("_BaseMap", color);
            material.SetTexture("_BumpMap", normal);
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap", metallicSmoothness);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.SetFloat("_Smoothness", 1f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Texture2D ImportTexture(string path, Action<TextureImporter> configure)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new Exception("텍스처를 찾지 못했습니다: " + path);
            importer.maxTextureSize = 2048;
            configure(importer);
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static GameObject FindInstance(Scene scene, string prefabPath)
        {
            return scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                .Select(t => t.gameObject)
                .FirstOrDefault(g => PrefabUtility.IsAnyPrefabInstanceRoot(g)
                    && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(g) == prefabPath);
        }

        static Bounds BoundsOf(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            return bounds;
        }

        static string MaterialNote(GameObject go)
        {
            int broken = go.GetComponentsInChildren<Renderer>(true)
                .SelectMany(r => r.sharedMaterials)
                .Count(m => !m || !m.shader || m.shader.name == "Hidden/InternalErrorShader");
            return broken == 0 ? "; materials ok" : "; " + broken + " material slot(s) missing or using an unsupported shader";
        }

        static void Report(string message)
        {
            File.WriteAllText(ResultFile, message);
            Debug.Log("[B4SourcedProps] " + message);
        }

        // 자동 실행 결과를 눈으로 확인하기 위한 사진. 씬의 벽과 안개에 가리지 않도록 복사본을 먼 곳에 두고 찍은 뒤 지운다.
        static void Capture(GameObject placed)
        {
            var copy = UnityEngine.Object.Instantiate(placed, new Vector3(0f, 2000f, 0f), placed.transform.rotation);
            var rig = new GameObject("B4SourcedProps capture");
            copy.hideFlags = rig.hideFlags = HideFlags.HideAndDontSave;
            var target = RenderTexture.GetTemporary(1600, 900, 24, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            bool fog = RenderSettings.fog;
            Texture2D image = null;
            try
            {
                var bounds = BoundsOf(copy);
                var cam = rig.AddComponent<Camera>();
                cam.enabled = false;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.25f, 0.27f, 0.3f);
                cam.aspect = 16f / 9f;
                cam.fieldOfView = 40f;
                cam.nearClipPlane = 0.02f;
                cam.farClipPlane = 1000f;
                var sun = rig.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 1.5f;
                rig.transform.position = bounds.center + new Vector3(0.55f, 0.6f, -0.6f).normalized * Mathf.Max(bounds.extents.magnitude * 2.4f, 0.3f);
                rig.transform.LookAt(bounds.center);

                RenderSettings.fog = false;
                RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                File.WriteAllBytes(CaptureFile, image.EncodeToPNG());
            }
            catch (Exception e)
            {
                File.AppendAllText(ResultFile, "\ncapture failed: " + e.Message);
            }
            finally
            {
                RenderSettings.fog = fog;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                if (image) UnityEngine.Object.DestroyImmediate(image);
                UnityEngine.Object.DestroyImmediate(rig);
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }
    }
}
