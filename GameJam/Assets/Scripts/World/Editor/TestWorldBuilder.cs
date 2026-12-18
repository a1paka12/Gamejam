using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// 메뉴 Tools/심사/시험용 씬 만들기
// 기본 도형으로 만든 시험용 공간에 과제 지점 14개, 클릭 대상, 1인칭 플레이어, GameFlow, WorldBridge를 놓고
// Assets/Scenes/WorldTest.unity로 저장한다(있으면 덮어쓴다). 다른 씬은 건드리지 않는다.
//
// 배치(+Z가 앞쪽, 단위 m)
//  로비 z 0~12 (창구: 1·2·3) → 복도 z 12~24 (4번 지점) → 갈림길 z 24~28 (왼쪽 문·오른쪽 문)
//  → 레버 복도 z 28~44 (그림 5, 레버 6·7, 8번 지점) → 문 A·해치·문 B (z 44)
//  → 복도 안쪽 z 44~58 (단말 9·10, 버튼 11) → 서버실 z 58~76 (랙 12·13, 콘솔 14) → 출구 z 76~79
public static class TestWorldBuilder
{
    const string ScenePath = "Assets/Scenes/WorldTest.unity";

    const float WallH = 3.2f;
    const float DoorH = 2.3f;
    const float Thick = 0.2f;

    static Material floorMat, wallMat, ceilMat, doorMat, choiceDoorMat, deskMat, glassMat, paperMat,
        rackMat, ledGreen, ledBlue, buttonMat, leverMat, metalMat, frameMat, pictureMat, screenMat, exitMat;

    [MenuItem("Tools/심사/시험용 씬 만들기")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        MakeMaterials();
        TaskDef[] defs = Tasks.Build();

        SetupLighting();

        var world = new GameObject("World").transform;
        var stations = new GameObject("Stations").transform;

        BuildLobby(world, stations, defs);
        BuildCorridor(world, stations, defs);
        BuildLeverHall(world, stations, defs);
        BuildInner(world, stations, defs);
        BuildServerRoom(world, stations, defs);

        // 플레이어
        var player = new GameObject("Player");
        player.transform.SetPositionAndRotation(new Vector3(0f, 0.08f, 2.5f), Quaternion.identity);
        var cc = player.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.35f;
        cc.center = new Vector3(0f, 0.9f, 0f);
        cc.stepOffset = 0.3f;

        var view = new GameObject("View");
        view.tag = "MainCamera";
        view.transform.SetParent(player.transform, false);
        view.transform.localPosition = new Vector3(0f, 1.6f, 0f);
        var cam = view.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 120f;
        cam.fieldOfView = 65f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.015f, 0.02f, 0.025f);
        view.AddComponent<AudioListener>();
        var raycaster = view.AddComponent<ClickRaycaster>();
        raycaster.Active = false;
        raycaster.MaxDistance = 12f;

        var walker = player.AddComponent<WorldWalker>();
        walker.View = view.transform;
        var rig = player.AddComponent<FixedCameraRig>();
        rig.CameraTransform = view.transform;
        rig.DisableWhileFixed = new Behaviour[] { walker };

        // 심사 흐름. 씬에 CharacterController가 있으면 GameFlow가 자동으로 생기지 않으므로 직접 둔다.
        var flowGo = new GameObject("GameFlow");
        var flow = flowGo.AddComponent<GameFlow>();

        var bridgeGo = new GameObject("WorldBridge");
        var bridge = bridgeGo.AddComponent<WorldBridge>();
        bridge.Flow = flow;
        bridge.Rig = rig;
        bridge.Raycaster = raycaster;
        bridge.Player = cc;

        var es = new GameObject("EventSystem");
        es.AddComponent<EventSystem>();
        es.AddComponent<InputSystemUIInputModule>(); // 동작이 비어 있으면 WorldBridge가 실행 때 기본 동작을 넣는다

        EditorSceneManager.MarkSceneDirty(scene);
        bool ok = EditorSceneManager.SaveScene(scene, ScenePath);
        if (ok) Debug.Log("[TestWorldBuilder] " + ScenePath + " 저장. 재생하면 뉴스·안내문 뒤 로비 창구로 걸어가면 1번이 시작됩니다.");
        else Debug.LogError("[TestWorldBuilder] 씬 저장 실패: " + ScenePath);
    }

    // ---------- 방 ----------
    static void BuildLobby(Transform world, Transform stations, TaskDef[] defs)
    {
        var r = Group(world, "01 로비");
        Floor(r, -6f, 6f, 0f, 12f);
        WallX(r, 0f, -6f, 6f);
        WallZ(r, -6f, 0f, 12f);
        WallZ(r, 6f, 0f, 12f);
        WallX(r, 12f, -6f, 6f, new Vector2(0f, 1.6f));
        Door(r, "문 로비-복도", 12f, 0f, 1.6f, doorMat).OpenAfterTask = 3;

        // 창구: 책상 + 유리 칸막이 + 서류
        Box(r, "창구 책상", new Vector3(-3.75f, 0.525f, 10.8f), new Vector3(3.5f, 1.05f, 0.8f), deskMat);
        Box(r, "창구 유리", new Vector3(-3.75f, 1.75f, 11.15f), new Vector3(3.3f, 1.2f, 0.02f), glassMat, false);
        Box(r, "창구 틀 위", new Vector3(-3.75f, 2.4f, 11.15f), new Vector3(3.5f, 0.1f, 0.08f), metalMat);
        Box(r, "창구 틀 왼", new Vector3(-5.45f, 1.75f, 11.15f), new Vector3(0.1f, 1.3f, 0.08f), metalMat);
        Box(r, "창구 틀 오른", new Vector3(-2.05f, 1.75f, 11.15f), new Vector3(0.1f, 1.3f, 0.08f), metalMat);
        Box(r, "서류", new Vector3(-3.75f, 1.06f, 10.65f), new Vector3(0.6f, 0.01f, 0.42f), paperMat, false);
        Label(r, "창구", new Vector3(-3.75f, 2.75f, 11.1f), 180f, 1.2f);
        // 기다리는 의자
        for (int i = 0; i < 4; i++)
            Box(r, "의자" + i, new Vector3(2.2f + i * 0.9f, 0.23f, 4f), new Vector3(0.6f, 0.46f, 0.6f), metalMat);

        PointLight(r, new Vector3(0f, 3f, 5f), 12f, 1.5f);
        PointLight(r, new Vector3(-3.75f, 2.9f, 9.8f), 5f, 1.2f);

        var c = new Vector3(-3.75f, 1.2f, 9.4f);
        var size = new Vector3(3.5f, 2.4f, 1.8f);
        var cam = new Vector3(-3.75f, 1.55f, 9.5f);
        var look = new Vector3(-3.75f, 1.0f, 10.75f);
        for (int n = 1; n <= 3; n++) Station(stations, defs, n, c, size, cam, look);
    }

    static void BuildCorridor(Transform world, Transform stations, TaskDef[] defs)
    {
        var r = Group(world, "02 복도·갈림길");
        Floor(r, -1.2f, 1.2f, 12f, 24f);
        WallZ(r, -1.2f, 12f, 24f);
        WallZ(r, 1.2f, 12f, 24f);
        PointLight(r, new Vector3(0f, 3f, 15f), 6f, 1.0f);
        PointLight(r, new Vector3(0f, 3f, 21f), 6f, 1.0f);

        // 갈림길
        Floor(r, -4f, 4f, 24f, 28f);
        WallX(r, 24f, -4f, 4f, new Vector2(0f, 2.4f));
        WallZ(r, -4f, 24f, 28f);
        WallZ(r, 4f, 24f, 28f);
        WallX(r, 28f, -4f, 4f, new Vector2(-2.2f, 1.4f), new Vector2(2.2f, 1.4f));
        var left = Door(r, "문 왼쪽 (4 left)", 28f, -2.2f, 1.4f, choiceDoorMat);
        left.OpenOnTask = 4; left.OpenOnAction = "left";
        AddClick(left.gameObject, 4, "left");
        var right = Door(r, "문 오른쪽 (4 right)", 28f, 2.2f, 1.4f, choiceDoorMat);
        right.OpenOnTask = 4; right.OpenOnAction = "right";
        AddClick(right.gameObject, 4, "right");
        Label(r, Script.LeftDoor, new Vector3(-2.2f, 2.75f, 28f - Thick / 2f - 0.01f), 180f, 1.4f);
        Label(r, Script.RightDoor, new Vector3(2.2f, 2.75f, 28f - Thick / 2f - 0.01f), 180f, 1.4f);
        PointLight(r, new Vector3(0f, 3f, 26f), 6f, 1.1f);

        // 갈림길 5m 앞
        Station(stations, defs, 4, new Vector3(0f, 1.2f, 20.5f), new Vector3(2.4f, 2.4f, 2f),
            new Vector3(0f, 1.6f, 25.2f), new Vector3(0f, 1.3f, 28f));
    }

    static void BuildLeverHall(Transform world, Transform stations, TaskDef[] defs)
    {
        var r = Group(world, "03 레버 복도");
        Floor(r, -4f, 4f, 28f, 44f);
        WallZ(r, -4f, 28f, 44f);
        WallZ(r, 4f, 28f, 44f);

        // 5번 그림
        Box(r, "그림 틀", new Vector3(-3.87f, 1.6f, 32f), new Vector3(0.06f, 1.2f, 1.7f), frameMat);
        Box(r, "그림", new Vector3(-3.83f, 1.6f, 32f), new Vector3(0.02f, 1.0f, 1.5f), pictureMat, false);
        PointLight(r, new Vector3(-2.8f, 2.8f, 32f), 4f, 1.0f);

        // 6번 레버와 선로
        Box(r, "레버 받침", new Vector3(3.2f, 0.45f, 38f), new Vector3(0.5f, 0.9f, 0.5f), metalMat);
        var mount = new GameObject("레버 (6 grab·pull)").transform;
        mount.SetParent(r, false);
        mount.SetPositionAndRotation(new Vector3(3.2f, 0.92f, 38f), Quaternion.Euler(0f, -90f, 0f));
        var pivot = new GameObject("Pivot").transform;
        pivot.SetParent(mount, false);
        var handle = new GameObject("Handle").transform;
        handle.SetParent(pivot, false);
        BoxLocal(handle, "Stick", new Vector3(0f, 0.35f, 0f), new Vector3(0.06f, 0.7f, 0.06f), metalMat);
        var knob = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        knob.name = "Knob";
        knob.transform.SetParent(handle, false);
        knob.transform.localPosition = new Vector3(0f, 0.72f, 0f);
        knob.transform.localScale = Vector3.one * 0.14f;
        knob.GetComponent<MeshRenderer>().sharedMaterial = leverMat;
        var grab = AddClick(handle.gameObject, 6, "grab");
        var lever = pivot.gameObject.AddComponent<WorldLever>();
        lever.TaskNumber = 6;
        lever.Handle = grab;
        pivot.localRotation = Quaternion.Euler(lever.UpAngle, 0f, 0f);
        for (int i = 0; i < 2; i++)
        {
            float x = 2.0f + i * 1.2f;
            Box(r, "선로" + i + "a", new Vector3(x - 0.3f, 0.02f, 33.5f), new Vector3(0.06f, 0.04f, 5f), metalMat, false);
            Box(r, "선로" + i + "b", new Vector3(x + 0.3f, 0.02f, 33.5f), new Vector3(0.06f, 0.04f, 5f), metalMat, false);
        }
        PointLight(r, new Vector3(3f, 2.6f, 38f), 4.5f, 1.3f);
        PointLight(r, new Vector3(0f, 3f, 32f), 7f, 0.8f);

        // 8번: 문 A, 해치, 문 B
        WallX(r, 44f, -4f, 4f, new Vector2(-2.6f, 1.2f), new Vector2(0f, 1.4f), new Vector2(2.6f, 1.2f));
        var a = Door(r, "문 A (8 a)", 44f, -2.6f, 1.2f, choiceDoorMat);
        a.OpenOnTask = 8; a.OpenOnAction = "a";
        AddClick(a.gameObject, 8, "a");
        var b = Door(r, "문 B (8 b)", 44f, 2.6f, 1.2f, choiceDoorMat);
        b.OpenOnTask = 8; b.OpenOnAction = "b";
        AddClick(b.gameObject, 8, "b");
        Label(r, Script.DoorA, new Vector3(-2.6f, 2.75f, 44f - Thick / 2f - 0.01f), 180f, 1.2f);
        Label(r, Script.DoorB, new Vector3(2.6f, 2.75f, 44f - Thick / 2f - 0.01f), 180f, 1.2f);

        // 해치가 붙은 벽판. 해치를 고르면 벽판째 바닥으로 내려가 지나갈 수 있다.
        var panelRoot = new GameObject("해치 벽판 (8 hatch)");
        panelRoot.transform.SetParent(r, false);
        panelRoot.transform.position = new Vector3(0f, 0f, 44f);
        var panelDoor = panelRoot.AddComponent<WorldDoor>();
        panelDoor.OpenOnTask = 8;
        panelDoor.OpenOnAction = "hatch";
        panelDoor.Slide = new Vector3(0f, -DoorH, 0f);
        panelDoor.Seconds = 1.2f;
        BoxLocal(panelRoot.transform, "벽판", new Vector3(0f, DoorH / 2f, 0f), new Vector3(1.4f, DoorH, Thick), wallMat);
        var hatchGo = new GameObject("VentHatch");
        hatchGo.transform.SetParent(panelRoot.transform, false);
        hatchGo.transform.localPosition = new Vector3(0f, 0.45f, -Thick / 2f - 0.005f);
        hatchGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // 앞(+Z)이 플레이어 쪽
        hatchGo.AddComponent<VentHatch>().Build(); // Clickable(8, hatch)도 함께 붙는다
        PointLight(r, new Vector3(0f, 3f, 41f), 6f, 1.0f);

        var c56 = new Vector3(0f, 1.2f, 30.5f);
        Station(stations, defs, 5, c56, new Vector3(8f, 2.4f, 1.6f), new Vector3(-1.4f, 1.6f, 32f), new Vector3(-3.9f, 1.6f, 32f));
        var c67 = new Vector3(0f, 1.2f, 35.5f);
        var cam67 = new Vector3(1.5f, 1.65f, 37.3f);
        var look67 = new Vector3(3.2f, 1.15f, 38f);
        Station(stations, defs, 6, c67, new Vector3(8f, 2.4f, 1.6f), cam67, look67);
        Station(stations, defs, 7, c67, new Vector3(8f, 2.4f, 1.6f), cam67, look67);
        Station(stations, defs, 8, new Vector3(0f, 1.2f, 40.5f), new Vector3(8f, 2.4f, 1.6f),
            new Vector3(0f, 1.6f, 40.8f), new Vector3(0f, 1.0f, 44f));
    }

    static void BuildInner(Transform world, Transform stations, TaskDef[] defs)
    {
        var r = Group(world, "04 복도 안쪽");
        Floor(r, -4f, 4f, 44f, 58f);
        WallZ(r, -4f, 44f, 58f);
        WallZ(r, 4f, 44f, 58f);
        WallX(r, 58f, -6f, 6f, new Vector2(0f, 1.6f));
        Door(r, "문 서버실", 58f, 0f, 1.6f, doorMat).OpenAfterTask = 11;

        // 9·10번 단말
        Box(r, "단말 기둥", new Vector3(-2.6f, 0.55f, 50f), new Vector3(0.3f, 1.1f, 0.3f), metalMat);
        Box(r, "단말 화면", new Vector3(-2.6f, 1.35f, 50f), new Vector3(0.9f, 0.6f, 0.06f), screenMat);

        // 11번 버튼
        Box(r, "버튼 받침", new Vector3(0f, 0.5f, 55f), new Vector3(0.5f, 1.0f, 0.5f), metalMat);
        var cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cap.name = "버튼 (11 press)";
        cap.transform.SetParent(r, false);
        cap.transform.position = new Vector3(0f, 1.03f, 55f);
        cap.transform.localScale = new Vector3(0.22f, 0.03f, 0.22f);
        cap.GetComponent<MeshRenderer>().sharedMaterial = buttonMat;
        AddClick(cap, 11, "press");
        cap.AddComponent<WorldClickFeedback>().Push = new Vector3(0f, -0.02f, 0f);

        PointLight(r, new Vector3(0f, 3f, 48f), 7f, 0.9f);
        PointLight(r, new Vector3(0f, 2.6f, 55f), 4f, 1.2f);

        Station(stations, defs, 9, new Vector3(0f, 1.2f, 46.5f), new Vector3(8f, 2.4f, 1.6f),
            new Vector3(-1.5f, 1.6f, 47.7f), new Vector3(-2.6f, 1.35f, 50f));
        Station(stations, defs, 10, new Vector3(0f, 1.2f, 46.5f), new Vector3(8f, 2.4f, 1.6f),
            new Vector3(-1.5f, 1.6f, 47.7f), new Vector3(-2.6f, 1.35f, 50f));
        Station(stations, defs, 11, new Vector3(0f, 1.2f, 52.5f), new Vector3(8f, 2.4f, 1.6f),
            new Vector3(0f, 1.7f, 53.7f), new Vector3(0f, 1.03f, 55f));
    }

    static void BuildServerRoom(Transform world, Transform stations, TaskDef[] defs)
    {
        var r = Group(world, "05 서버실");
        Floor(r, -6f, 6f, 58f, 76f);
        WallZ(r, -6f, 58f, 76f);
        WallZ(r, 6f, 58f, 76f);
        WallX(r, 76f, -6f, 6f, new Vector2(0f, 1.6f));
        Door(r, "문 출구", 76f, 0f, 1.6f, exitMat).OpenAfterTask = Tasks.Count;

        // 랙: 양쪽 두 줄씩
        var rnd = new System.Random(7);
        foreach (float x in new[] { -4.9f, -2.4f, 2.4f, 4.9f })
        {
            for (int i = 0; i < 6; i++)
            {
                float z = 62.4f + i * 1.25f;
                Box(r, "랙", new Vector3(x, 1.1f, z), new Vector3(0.9f, 2.2f, 1.15f), rackMat);
                // 통로 쪽 면에 불빛
                float face = x < 0f ? x + 0.46f : x - 0.46f;
                for (int k = 0; k < 7; k++)
                {
                    float y = 0.3f + (float)rnd.NextDouble() * 1.7f;
                    float dz = -0.45f + (float)rnd.NextDouble() * 0.9f;
                    Box(r, "불빛", new Vector3(face, y, z + dz), new Vector3(0.01f, 0.02f, 0.05f), rnd.Next(3) == 0 ? ledBlue : ledGreen, false);
                }
            }
        }

        // 14번 콘솔: 화면(파일 열기) 세 개 + 삭제 버튼 세 개
        Box(r, "콘솔 책상", new Vector3(0f, 0.475f, 74.6f), new Vector3(4.2f, 0.95f, 0.9f), deskMat);
        int n = Script.FileNames.Length;
        for (int i = 0; i < n; i++)
        {
            float x = (i - (n - 1) / 2f) * 1.35f;
            var screen = Box(r, "파일 화면 " + (i + 1) + " (14 open" + (i + 1) + ")", new Vector3(x, 1.45f, 75.15f), new Vector3(1.2f, 0.62f, 0.06f), screenMat);
            AddClick(screen, 14, "open" + (i + 1));
            Label(r, Script.FileNames[i], new Vector3(x, 1.45f, 75.11f), 180f, 1.1f, 0.5f, 34);

            var del = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            del.name = "삭제 " + (i + 1) + " (14 file" + (i + 1) + ")";
            del.transform.SetParent(r, false);
            del.transform.position = new Vector3(x, 0.97f, 74.4f);
            del.transform.localScale = new Vector3(0.16f, 0.02f, 0.16f);
            del.GetComponent<MeshRenderer>().sharedMaterial = buttonMat;
            AddClick(del, 14, "file" + (i + 1));
            del.AddComponent<WorldClickFeedback>().Push = new Vector3(0f, -0.012f, 0f);
            Label(r, "삭제", new Vector3(x, 0.8f, 74.13f), 180f, 0.5f, 0.15f, 36);
        }

        PointLight(r, new Vector3(0f, 3f, 62f), 8f, 0.7f);
        PointLight(r, new Vector3(0f, 3f, 68f), 8f, 0.7f);
        PointLight(r, new Vector3(0f, 2.8f, 73.5f), 5f, 1.1f);

        // 출구 뒤 작은 방
        var e = Group(world, "06 출구");
        Floor(e, -1.2f, 1.2f, 76f, 79f);
        WallZ(e, -1.2f, 76f, 79f);
        WallZ(e, 1.2f, 76f, 79f);
        WallX(e, 79f, -1.2f, 1.2f);
        PointLight(e, new Vector3(0f, 2.8f, 77.5f), 4f, 2.0f, new Color(0.9f, 0.92f, 0.95f));

        Station(stations, defs, 12, new Vector3(0f, 1.2f, 60.5f), new Vector3(12f, 2.4f, 1.6f),
            new Vector3(0f, 1.7f, 60.6f), new Vector3(0f, 1.4f, 70f));
        Station(stations, defs, 13, new Vector3(0f, 1.2f, 60.5f), new Vector3(12f, 2.4f, 1.6f),
            new Vector3(0f, 1.7f, 60.6f), new Vector3(0f, 1.4f, 70f));
        Station(stations, defs, 14, new Vector3(0f, 1.2f, 71f), new Vector3(12f, 2.4f, 1.6f),
            new Vector3(0f, 1.75f, 72.6f), new Vector3(0f, 1.15f, 75f));
    }

    // ---------- 부품 ----------
    static TaskStation Station(Transform parent, TaskDef[] defs, int n, Vector3 center, Vector3 size, Vector3 camPos, Vector3 lookAt)
    {
        string title = defs != null && n < defs.Length && defs[n] != null ? defs[n].Title : "";
        var go = new GameObject("Station " + n.ToString("00") + " " + title);
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        var col = go.AddComponent<BoxCollider>();
        col.isTrigger = true;
        col.size = size;
        var st = go.AddComponent<TaskStation>();
        st.TaskNumber = n;
        st.FireOnce = true;

        var cp = new GameObject("CameraPoint").transform;
        cp.SetParent(go.transform, false);
        cp.position = camPos;
        cp.rotation = Quaternion.LookRotation(lookAt - camPos, Vector3.up);
        st.CameraPoint = cp;
        return st;
    }

    static Clickable AddClick(GameObject go, int task, string actionId)
    {
        if (go.GetComponentInChildren<Collider>() == null) go.AddComponent<BoxCollider>();
        var c = go.AddComponent<Clickable>();
        c.TaskNumber = task;
        c.ActionId = actionId;
        return c;
    }

    // z 위치의 벽(가로로 x0~x1). gaps는 (가운데 x, 폭)인 문 구멍.
    static void WallX(Transform parent, float z, float x0, float x1, params Vector2[] gaps)
    {
        foreach (var seg in Segments(x0, x1, gaps))
            Box(parent, "벽", new Vector3((seg.x + seg.y) / 2f, WallH / 2f, z), new Vector3(seg.y - seg.x, WallH, Thick), wallMat);
        foreach (var g in gaps)
            Box(parent, "문 위", new Vector3(g.x, (DoorH + WallH) / 2f, z), new Vector3(g.y, WallH - DoorH, Thick), wallMat);
    }

    // x 위치의 벽(세로로 z0~z1).
    static void WallZ(Transform parent, float x, float z0, float z1, params Vector2[] gaps)
    {
        foreach (var seg in Segments(z0, z1, gaps))
            Box(parent, "벽", new Vector3(x, WallH / 2f, (seg.x + seg.y) / 2f), new Vector3(Thick, WallH, seg.y - seg.x), wallMat);
        foreach (var g in gaps)
            Box(parent, "문 위", new Vector3(x, (DoorH + WallH) / 2f, g.x), new Vector3(Thick, WallH - DoorH, g.y), wallMat);
    }

    static List<Vector2> Segments(float a, float b, Vector2[] gaps)
    {
        var cuts = new List<Vector2>();
        if (gaps != null) foreach (var g in gaps) cuts.Add(new Vector2(g.x - g.y / 2f, g.x + g.y / 2f));
        cuts.Sort((p, q) => p.x.CompareTo(q.x));
        var segs = new List<Vector2>();
        float start = a;
        foreach (var c in cuts)
        {
            if (c.x > start + 0.01f) segs.Add(new Vector2(start, c.x));
            start = Mathf.Max(start, c.y);
        }
        if (b > start + 0.01f) segs.Add(new Vector2(start, b));
        return segs;
    }

    static void Floor(Transform parent, float x0, float x1, float z0, float z1)
    {
        var c = new Vector3((x0 + x1) / 2f, 0f, (z0 + z1) / 2f);
        var s = new Vector3(x1 - x0, 0.2f, z1 - z0);
        Box(parent, "바닥", c + Vector3.down * 0.1f, s, floorMat);
        Box(parent, "천장", c + Vector3.up * (WallH + 0.1f), s, ceilMat);
    }

    // 문 구멍(z 위치 벽, 가운데 x, 폭)에 맞춘 미닫이 문. 위로 올라가며 열린다.
    static WorldDoor Door(Transform parent, string name, float z, float x, float width, Material m)
    {
        var go = Box(parent, name, new Vector3(x, DoorH / 2f, z), new Vector3(width - 0.04f, DoorH - 0.02f, 0.1f), m);
        var d = go.AddComponent<WorldDoor>();
        d.Slide = new Vector3(0f, DoorH - 0.05f, 0f);
        d.Seconds = 0.8f;
        return d;
    }

    static void Label(Transform parent, string text, Vector3 pos, float yaw, float width, float height = 0.3f, int fontSize = 44)
    {
        var go = new GameObject("글자 " + text);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        var l = go.AddComponent<WorldLabel>();
        l.Text = text;
        l.Size = new Vector2(width, height);
        l.FontSize = fontSize;
    }

    static void PointLight(Transform parent, Vector3 pos, float range, float intensity, Color? color = null)
    {
        var go = new GameObject("불");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = range;
        l.intensity = intensity;
        l.color = color ?? new Color(0.62f, 0.74f, 0.9f);
        l.shadows = LightShadows.None;
    }

    static Transform Group(Transform parent, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        return t;
    }

    static GameObject Box(Transform parent, string name, Vector3 worldCenter, Vector3 size, Material m, bool collider = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = worldCenter;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    static GameObject BoxLocal(Transform parent, string name, Vector3 localCenter, Vector3 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localCenter;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        return go;
    }

    // ---------- 조명과 재질 ----------
    static void SetupLighting()
    {
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.045f, 0.052f, 0.065f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = new Color(0.02f, 0.025f, 0.03f);
        RenderSettings.fogDensity = 0.035f;

        var sun = new GameObject("Directional Light");
        sun.transform.rotation = Quaternion.Euler(55f, -30f, 0f);
        var l = sun.AddComponent<Light>();
        l.type = LightType.Directional;
        l.color = new Color(0.55f, 0.65f, 0.85f);
        l.intensity = 0.12f;
        l.shadows = LightShadows.None;
    }

    static void MakeMaterials()
    {
        floorMat = Mat("Floor", new Color(0.11f, 0.12f, 0.14f), 0.55f);
        wallMat = Mat("Wall", new Color(0.19f, 0.21f, 0.24f), 0.2f);
        ceilMat = Mat("Ceiling", new Color(0.07f, 0.08f, 0.09f), 0.1f);
        doorMat = Mat("Door", new Color(0.26f, 0.3f, 0.34f), 0.5f, 0.4f);
        choiceDoorMat = Mat("ChoiceDoor", new Color(0.3f, 0.37f, 0.42f), 0.5f, 0.4f, 0.08f);
        deskMat = Mat("Desk", new Color(0.2f, 0.21f, 0.23f), 0.35f);
        glassMat = Mat("Glass", new Color(0.18f, 0.3f, 0.34f), 0.9f, 0f, 0.15f);
        paperMat = Mat("Paper", new Color(0.78f, 0.79f, 0.76f), 0.1f);
        rackMat = Mat("Rack", new Color(0.06f, 0.07f, 0.08f), 0.6f, 0.6f);
        ledGreen = Mat("LedGreen", new Color(0.2f, 0.9f, 0.6f), 0.5f, 0f, 2.5f);
        ledBlue = Mat("LedBlue", new Color(0.3f, 0.55f, 1f), 0.5f, 0f, 2.5f);
        buttonMat = Mat("Button", new Color(0.62f, 0.13f, 0.11f), 0.5f, 0f, 0.4f);
        leverMat = Mat("Lever", new Color(0.78f, 0.7f, 0.22f), 0.5f, 0.2f, 0.1f);
        metalMat = Mat("Metal", new Color(0.3f, 0.32f, 0.35f), 0.6f, 0.7f);
        frameMat = Mat("Frame", new Color(0.28f, 0.25f, 0.21f), 0.3f);
        pictureMat = Mat("Picture", new Color(0.46f, 0.45f, 0.41f), 0.1f);
        screenMat = Mat("Screen", new Color(0.1f, 0.22f, 0.24f), 0.8f, 0f, 0.6f);
        exitMat = Mat("ExitDoor", new Color(0.55f, 0.58f, 0.6f), 0.4f, 0.3f, 0.15f);
    }

    static Material Mat(string name, Color c, float smoothness, float metallic = 0f, float emission = 0f)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        var m = new Material(sh) { name = "WorldTest " + name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (emission > 0f && m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        return m;
    }
}
