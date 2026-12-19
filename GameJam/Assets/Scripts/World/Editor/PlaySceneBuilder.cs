using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// 메뉴 Tools/심사/맵에 심사 붙이기 (Play 씬 만들기)
// 팀원 맵 Assets/GameJam.unity를 Assets/Scenes/Play.unity로 복사해 열고(있으면 덮어쓴다) 심사 진행을 붙인다.
// 팀원 씬과 Assets/B4Environment는 건드리지 않는다. 맵이 바뀌면 이 메뉴를 다시 돌리면 된다(사본에서 손으로 고친 것은 사라진다).
//
// 하는 일
//  1. 플레이어(CharacterController가 붙은 오브젝트)와 카메라를 찾아 ClickRaycaster, FixedCameraRig를 붙인다.
//     카메라는 이동 스크립트에 view 필드가 있으면 그것, 없으면 자식 Camera.
//  2. GameFlow, WorldBridge, EventSystem을 둔다.
//  3. 팀원 미닫이 문(B4SlidingDoor)을 전부 WorldDoor로 바꾼다(미는 방향은 slideInWorld 그대로). E 키로는 더 이상 안 열린다.
//     T04 갈림길의 B4Task04Junction은 떼고 그 시점을 과제 4 카메라 지점으로 쓴다.
//  4. 과제 지점 14개와 새 소품(PlayProps)을 루트 "심사 (자동 생성)" 밑에 만든다.
//     글 과제 지점에는 모니터(TaskStation.Screen)를 잇는다: 1·2·3, 9·10은 서 있는 단말, 5는 액자 안 화면,
//     7, 12·13은 창구 위 팀원 모니터(못 찾으면 단말). 11은 버튼 옆 모니터에 입력 상태 화면.
//     과제 뒤에 열리는 문에 표시등을 달고, 4번 유리문 위 A/B 표지는 끈다.
//     과제마다 주인공을 비추는 약한 조명과 지점 바닥 빛 웅덩이를 "조명" 밑에 두고, 자리·시선을 가리는 작은 팀원 소품은 끈다.
//  5. 저장하고, 무엇을 찾았고 못 찾았는지 Debug.Log 한 덩어리로 남긴다.
// 팀원 스크립트 타입(B4SlidingDoor 등)은 이름으로만 다룬다. 팀원이 그 파일을 지우거나 바꿔도 이 파일은 컴파일된다.
public static class PlaySceneBuilder
{
    const string SourcePath = "Assets/GameJam.unity";
    const string ScenePath = "Assets/Scenes/Play.unity";
    const string RootName = "심사 (자동 생성)";

    // 지점 상자 높이와 눈높이(바닥 기준).
    const float StationH = 2.4f;
    const float Eye = 1.66f;

    // 맵 문(CTRL_xx_Left/Right_DoorLeaf) → 그 과제가 끝나면 연다. 0이면 처음부터 열어 둔다. -1이면 손대지 않는다(꺼진 문).
    static readonly Dictionary<string, int> DoorAfterTask = new Dictionary<string, int>
    {
        { "CTRL_01_Left", -1 },  // T04가 대체해서 꺼져 있다
        { "CTRL_01_Right", 0 },
        { "CTRL_02_Left", 5 },   // 이송 복도 → 최종 관찰실
        { "CTRL_02_Right", 7 },  // 최종 관찰실 → Control 03 가는 복도
        { "CTRL_03_Left", 8 },   // 복도 → Control 03 에어록
        { "CTRL_03_Right", 11 },
        { "CTRL_04_Left", 11 },
        { "CTRL_04_Right", 13 },
        { "CTRL_05_Left", 13 },
        { "CTRL_05_Right", 14 },
        { "CTRL_06_Left", 14 },
    };
    // 이름이 바뀌었을 때 쓰는 z 위치(분석 당시 맵 기준) → 과제.
    static readonly (float z, int task)[] DoorZFallback =
    {
        (18.52f, 0), (32.72f, 5), (42.10f, 7), (51.50f, 8), (56.10f, 11),
        (65.50f, 11), (70.10f, 13), (79.50f, 13), (84.10f, 14), (93.50f, 14),
    };

    static StringBuilder log;
    static List<string> warnings;
    static List<Renderer> renderers;
    static TaskDef[] defs;
    static Dictionary<int, TaskStation> stations;
    // 조명·시선 정리에 쓰는 자리(과제 블록에서 채운다)와 지점별 시선 끝점, 건드리면 안 되는 팀원 소품.
    static Dictionary<string, Vector3> spots;
    static Dictionary<int, Vector3> lookTargets;
    static List<Transform> keepProps;
    static float floorLevel;

    [MenuItem("Tools/심사/맵에 심사 붙이기 (Play 씬 만들기)")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[PlaySceneBuilder] Play 모드를 끈 뒤 다시 실행하세요.");
            return;
        }
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SourcePath) == null)
        {
            Debug.LogError("[PlaySceneBuilder] 기준 씬이 없습니다: " + SourcePath);
            return;
        }
        // 팀원 씬이 열려 있고 저장 안 된 변경이 있으면 묻는다(디스크 파일을 복사하므로).
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        log = new StringBuilder();
        warnings = new List<string>();
        defs = Tasks.Build();

        // 사본이 열려 있을 수 있으니 빈 씬으로 옮긴 뒤 지우고 다시 복사한다.
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null) AssetDatabase.DeleteAsset(ScenePath);
        if (!AssetDatabase.CopyAsset(SourcePath, ScenePath))
        {
            Debug.LogError("[PlaySceneBuilder] 복사 실패: " + SourcePath + " → " + ScenePath);
            return;
        }
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        log.AppendLine("[PlaySceneBuilder] " + SourcePath + " → " + ScenePath);

        try
        {
            Run(scene);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            warnings.Add("중간에 예외가 났다: " + e.Message + " (그때까지 만든 것은 저장한다)");
        }

        PlayBend.Apply(); log.AppendLine(PlayBend.Report); // 복도를 살짝 굽힌다(마지막 단계). 끄려면 PlayBend.Enabled = false
        EditorSceneManager.MarkSceneDirty(scene);
        bool ok = EditorSceneManager.SaveScene(scene, ScenePath);
        log.AppendLine(ok ? "저장: " + ScenePath : "저장 실패: " + ScenePath);

        var start = EditorSceneManager.playModeStartScene;
        if (start != null && AssetDatabase.GetAssetPath(start) != ScenePath)
        {
            log.AppendLine("playModeStartScene이 " + AssetDatabase.GetAssetPath(start) + "을 가리키고 있어 비웠다(이제 열린 씬에서 Play가 시작된다).");
            EditorSceneManager.playModeStartScene = null;
        }

        if (warnings.Count > 0)
        {
            log.AppendLine("못 찾았거나 건너뛴 것 " + warnings.Count + "개:");
            foreach (var w in warnings) log.AppendLine("  - " + w);
            Debug.LogWarning(log.ToString());
        }
        else Debug.Log(log.ToString());
    }

    // ---------- 본체 ----------
    static void Run(Scene scene)
    {
        renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).ToList();
        stations = new Dictionary<int, TaskStation>();
        filledRooms = new List<Vector3>();
        PlayDressing.ResetInputs();
        spots = new Dictionary<string, Vector3>();
        lookTargets = new Dictionary<int, Vector3>();
        keepProps = new List<Transform>();

        var root = new GameObject(RootName).transform;
        var stationRoot = new GameObject("지점").transform;
        stationRoot.SetParent(root, false);
        var propRoot = new GameObject("소품").transform;
        propRoot.SetParent(root, false);

        // 1. 플레이어
        var player = FindPlayer(out Camera cam, out Behaviour[] movers);
        FixedCameraRig rig = null;
        ClickRaycaster raycaster = null;
        if (player != null && cam != null)
        {
            raycaster = cam.GetComponent<ClickRaycaster>();
            if (raycaster == null) raycaster = cam.gameObject.AddComponent<ClickRaycaster>();
            raycaster.Active = false;
            raycaster.MaxDistance = 12f;
            rig = player.GetComponent<FixedCameraRig>();
            if (rig == null) rig = player.gameObject.AddComponent<FixedCameraRig>();
            rig.CameraTransform = cam.transform;
            rig.DisableWhileFixed = movers;
            log.AppendLine($"플레이어: {Path(player.transform)} {V(player.transform.position)}, 카메라: {Path(cam.transform)}, 고정 중 끌 스크립트: " +
                           (movers.Length == 0 ? "(없음)" : string.Join(", ", movers.Select(m => m.GetType().Name))));
        }
        else warnings.Add("플레이어(CharacterController)나 그 카메라를 찾지 못해 시점 고정·클릭을 붙이지 못했다.");

        // 2. 심사 흐름
        var flow = Object.FindAnyObjectByType<GameFlow>();
        if (flow == null) flow = new GameObject("GameFlow").AddComponent<GameFlow>();
        var bridge = Object.FindAnyObjectByType<WorldBridge>();
        if (bridge == null) bridge = new GameObject("WorldBridge").AddComponent<WorldBridge>();
        bridge.Flow = flow;
        bridge.Rig = rig;
        bridge.Raycaster = raycaster;
        bridge.Player = player;
        if (Object.FindAnyObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>(); // 동작이 비면 WorldBridge가 실행 때 기본 동작을 넣는다
        }

        // 기준값
        float floorY = BoundsOr("01 Entry Corridor floor", new Bounds(new Vector3(-3.15f, 1.375f, 9.67f), new Vector3(4.36f, 0.23f, 8.52f))).max.y;
        Vector3 spawn = player != null ? player.transform.position : new Vector3(-3.15f, 1.53f, 7.92f);
        floorLevel = floorY;

        // 3. T04 갈림길(과제 4)과 맵 문
        var t04 = BuildT04(floorY, out Pose? t04View, out Vector3 t04DoorsCenter);
        var gatedDoors = new List<WorldDoor>();
        int converted = ConvertMapDoors(gatedDoors);
        log.AppendLine($"맵 문 {converted}개를 WorldDoor로 바꿈.");

        // 4. 과제 지점과 소품
        float corridorX = t04DoorsCenter.x;

        // 1·2·3 입구 복도 스폰 자리. 스폰을 덮어서 걷기 시작하자마자 닿는다.
        // 단말은 스폰 정면 2.2m 앞, 복도 중심에서 오른쪽(+x)으로 0.8m 비켜 플레이어를 똑바로 마주 본다.
        // 4번 유리문으로 가는 길은 단말 왼쪽으로 2.5m 남짓 남는다.
        {
            var kioskFloor = new Vector3(spawn.x + 0.8f, floorY, spawn.z + 2.2f);
            var c = new Vector3(spawn.x, floorY + StationH / 2f, spawn.z + 0.6f);
            // Screen이 없을 때의 대비: 단말 화면(가운데 높이 1.18m)을 1m 앞에서 본다.
            var camPos = new Vector3(kioskFloor.x, floorY + 1.3f, kioskFloor.z - 1.0f);
            var look = new Vector3(kioskFloor.x, floorY + 1.18f, kioskFloor.z);
            for (int n = 1; n <= 3; n++) Station(stationRoot, n, c, new Vector3(4.0f, StationH, 2.4f), camPos, look);

            spots["kiosk123"] = kioskFloor;
            ClearSpot(new Bounds(kioskFloor + Vector3.up * 0.9f, new Vector3(1.0f, 1.8f, 1.0f)), "1·2·3 단말 자리");
            var screen = KioskFor(propRoot, "1·2·3", kioskFloor, Vector3.back);
            if (screen != null) for (int n = 1; n <= 3; n++) stations[n].Screen = screen;
        }

        // 4 T04 유리문
        {
            Vector3 trig = t04 != null ? t04.Value : new Vector3(corridorX, floorY + StationH / 2f, t04DoorsCenter.z - 2.55f);
            var c = new Vector3(corridorX, floorY + StationH / 2f, trig.z);
            if (t04View.HasValue) Station(stationRoot, 4, c, new Vector3(4.0f, StationH, 1.0f), t04View.Value.position, t04View.Value.rotation);
            else Station(stationRoot, 4, c, new Vector3(4.0f, StationH, 1.0f),
                new Vector3(corridorX, floorY + 1.64f, t04DoorsCenter.z - 3.35f), new Vector3(corridorX, floorY + 1.53f, t04DoorsCenter.z));
            HideT04Signs();
            spots["t04"] = new Vector3(corridorX, floorY, t04DoorsCenter.z);
        }

        // 5 두 길이 합쳐지는 곳. 옛 부스 앞면 벽에 액자(안에 화면).
        {
            var anchor = FindByNamePrefix("T05 handoff");
            Vector3 a = anchor != null ? anchor.position : new Vector3(corridorX, floorY + 0.7f, 17.53f);
            if (anchor == null) warnings.Add("과제 5: 'T05 handoff' 앵커가 없어 z 17.53을 썼다.");
            var c = new Vector3(corridorX, floorY + StationH / 2f, a.z + 0.1f);
            float wallX = BoundsOr("Closed former booth frontage", new Bounds(new Vector3(-5.18f, 3.15f, 16.22f), new Vector3(0.14f, 3.3f, 4.61f))).max.x;
            var frame = new Vector3(wallX + 0.02f, floorY + 1.6f, a.z - 1.2f);
            spots["frame"] = frame;
            ClearSpot(new Bounds(frame + Vector3.right * 0.1f, new Vector3(0.3f, 1.2f, 1.7f)), "5 액자 자리");
            // 액자를 정면에서 본다(Screen이 없을 때의 대비). 두 길 칸막이(x≈-3.15) 왼쪽, 액자에서 1.6m.
            var camPos = new Vector3(frame.x + 1.6f, frame.y + 0.03f, frame.z);
            var st5 = Station(stationRoot, 5, c, new Vector3(3.8f, StationH, 1.0f), camPos, frame);
            GameObject frameGo = null;
            Prop("과제 5 그림", () => frameGo = PlayProps.Task5Frame(propRoot, frame, Vector3.right));
            var screen = frameGo != null ? frameGo.GetComponentInChildren<MonitorScreen>(true) : null;
            if (screen != null) { st5.Screen = screen; log.AppendLine($"  5 화면: 액자 안 {V(screen.transform.position)}"); }
            else warnings.Add("과제 5: 액자 안에 MonitorScreen이 없어 CameraPoint로만 본다.");
        }

        // 6·7 최종 관찰실 왼쪽 베이. 레버는 창 아래 선반, 유리 너머 트램.
        {
            var fac = BoundsOr("04 Final Observation Room B4 SECURITY facade", new Bounds(new Vector3(-10.195f, 3.095f, 37.305f), new Vector3(0.51f, 3.25f, 3.51f)), 6);
            var room = BoundsOr("04 Final Observation Room floor", new Bounds(new Vector3(-3.15f, 1.375f, 37.4f), new Vector3(5.76f, 0.23f, 9.44f)), 6);
            // 방을 가로지르게 둬서 최종 관찰실을 지나가면 반드시 닿는다.
            float x0 = room.min.x - 0.2f, x1 = room.max.x - 0.75f;
            var c = new Vector3((x0 + x1) / 2f, floorY + StationH / 2f, fac.center.z);
            var size = new Vector3(x1 - x0, StationH, 3.6f);
            // 창 앞 0.95m, 바닥 위 2.26m에서 20°쯤 내려다본다. 창의 가로 창살(y≈3.06) 위쪽 칸과 세로 창살(z≈38.0, 추정) 왼쪽 칸으로
            // 사람 표시 여섯·트램·선로를 보고, 레버는 창 앞 화면 아래 3분의 1에 온다.
            var camPos = new Vector3(fac.max.x + 0.95f, floorY + 2.26f, fac.center.z - 0.5f);
            var look = new Vector3(fac.min.x - 3.05f, floorY + 0.56f, fac.center.z + 0.7f);
            var st6 = Station(stationRoot, 6, c, size, camPos, look);
            var st7 = Station(stationRoot, 7, c, size, camPos, look);

            var lever = NearestPrefabInstance("Stone Floor Lever", new Vector3(fac.max.x, fac.min.y + 1f, fac.center.z), 3f, "Lever");
            spots["fac6"] = new Vector3(fac.max.x, floorY, fac.center.z);
            if (lever != null)
            {
                keepProps.Add(lever);
                spots["lever"] = lever.position;
                // 창구 레버 말고 다른 레버(백룸 선로 옆 'Stone Floor Lever (1)' 등)는 6번 시점에 걸리므로 끈다.
                foreach (var other in AllPrefabInstances("Stone Floor Lever"))
                {
                    if (other == lever || Vector3.Distance(other.position, fac.center) > 15f) continue;
                    other.gameObject.SetActive(false);
                    log.AppendLine($"  6: 쓰지 않는 팀원 레버 '{other.name}' {V(other.position)}을 껐다.");
                }
            }
            if (lever != null)
            {
                WorldLever wl = null;
                Prop("과제 6 레버", () => (wl = PlayProps.Task6Lever(propRoot, lever))?.gameObject);
                if (wl != null && HasHideOriginal(wl.transform, propRoot))
                {
                    int off = 0;
                    foreach (var r in lever.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; off++; }
                    log.AppendLine($"  6 레버: HideOriginal 표시가 있어 팀원 레버 렌더러 {off}개를 껐다.");
                }
            }
            else warnings.Add("과제 6: 창 앞 레버(Stone Floor Lever)를 못 찾았다. 레버 없이 화면 버튼만 쓴다.");

            var tram = NearestPrefabInstance("Old_Tram", fac.center, 15f, null) ?? NearestPrefabInstance("mp259", fac.center, 15f, "Old Tram");
            if (tram == null) warnings.Add("과제 6: 트램을 못 찾았다(null로 넘김).");
            var rail = NearestPrefabInstance("TrolleyRailway", fac.center, 15f, "Railway");
            Vector3 main = new Vector3(-17.96f, 1.79f, 40.67f), side = new Vector3(-16.29f, 1.79f, 40.61f);
            // 옆 선로 곧은 조각이 뻗은 방향(조각의 +Z). 트램이 옆 선로로 갈 때 이 방향으로 들어가 선다. 비면 PlayTram이 대신 정한다.
            Vector3 sideDir = Vector3.zero;
            if (rail != null)
            {
                var mt = FindChild(rail, "Main track B");
                var stt = FindChild(rail, "Side track straight");
                // 두 표시를 선로 끝 쪽으로 밀어 창에서 봤을 때 서로 겹치지 않게 한다(앞 선로 조각 8/10, 옆 선로 조각 9/10 지점).
                if (mt != null) main = mt.TransformPoint(new Vector3(0f, 0.636f, 8f));
                if (stt != null) { side = stt.TransformPoint(new Vector3(0f, 0.636f, 9f)); sideDir = stt.forward; }
                if (mt == null || stt == null) warnings.Add("과제 6: 선로 조각 이름(Main track B / Side track straight)이 달라 기본 좌표를 썼다.");
            }
            else warnings.Add("과제 6: 선로(TrolleyRailway)를 못 찾아 기본 좌표를 썼다.");
            log.AppendLine($"  6 선로 점: 앞 {V(main)}, 옆 {V(side)}, 옆 선로 방향 {V(sideDir)}");
            Prop("과제 6 선로·트램", () => PlayProps.Task6Tracks(propRoot, tram, main, side, sideDir));

            // 선택 뒤 장면: 창에 바짝 붙어 두 갈래 선로, 사람 표시, 다가오는 트램을 한 화면에.
            Vector3 tramPos = tram != null ? tram.position : new Vector3(-17.85f, 1.85f, 36.6f);
            if (tram != null) keepProps.Add(tram);
            if (rail != null) keepProps.Add(rail);
            spots["main"] = main; spots["side"] = side; spots["tram"] = tramPos;
            // 창 바로 안쪽(백룸 쪽) 천장 가까이, 창의 -z 끝에서 비스듬히 내려다본다: 두 갈래가 벌어져 보이고 양쪽 표시가 겹치지 않는다.
            // 바라보는 곳을 트램 쪽으로 조금 당겨(0.7/0.3 → 0.55/0.45) 다가온 트램의 뒤끝부터 옆 선로 표시까지가 화면 안에 들게 한다.
            var afterLook = (main + side) / 2f * 0.55f + tramPos * 0.45f;
            afterLook.y = floorY + 0.6f;
            var afterPos = new Vector3(fac.min.x - 1.0f, floorY + 2.8f, fac.min.z + 0.5f);
            var after = new GameObject("AfterPoint").transform;
            after.SetParent(st6.transform, false);
            after.SetPositionAndRotation(afterPos, Quaternion.LookRotation(afterLook - afterPos, Vector3.up));
            st6.AfterPoint = after;
            // 트램이 갈라져 서기까지 3초(PlayTram.RunSeconds). 암전 컷으로 들어온 뒤 멈춘 모습까지 조금 더 보여 준다.
            st6.AfterSeconds = 3.2f;
            log.AppendLine($"  6 뒤 장면 시점 {V(afterPos)} → {V(afterLook)}, {st6.AfterSeconds}초");
            spots["after6"] = afterPos; spots["after6look"] = afterLook;

            // 7은 글 과제: 창구 위 팀원 모니터에 화면을 입힌다.
            var viewer = new Vector3(fac.max.x + 1.1f, floorY + 1.6f, fac.center.z);
            st7.Screen = MonitorFor(propRoot, 7, new Vector3(fac.max.x, floorY + 1.2f, fac.center.z), 2.2f, viewer,
                new Vector3(fac.max.x + 0.9f, floorY, fac.center.z - 1.3f), Vector3.right);

            // 선로 방을 실험 세트로 채운다(소품 조각). 안의 감시 카메라 하나를 6·7 창구 모니터(7번 Screen)에 잇는다.
            GameObject room6 = null;
            Prop("과제 6 선로 방 채우기", () => room6 = PlayProps.Task6Room(propRoot, tram, main, side, camPos));
            if (room6 != null)
            {
                var cctv = room6.GetComponentsInChildren<PlayCctv>(true).FirstOrDefault();
                if (cctv != null && st7.Screen != null)
                {
                    cctv.Screen = st7.Screen;
                    log.AppendLine($"  6 선로 방 감시 카메라 '{cctv.name}'를 7번 모니터에 이었다.");
                }
                else warnings.Add("과제 6: 선로 방에 PlayCctv가 없거나 7번 모니터가 없어 카메라 화면을 잇지 못했다.");
            }
            filledRooms.Add(RoomEnd(fac, floorY));
            // 선로 방 네 벽 꾸밈과 선로 따라 안전선(PlayDressing). 선로 방향은 소품 조각의 세트 뿌리(+Z = 열차 진행)를 먼저 믿는다.
            PlayDressing.RoomSeeds.Add(("6 선로 방", RoomSeed(fac, floorY), "white", false));
            DressCounterFor(propRoot, 6, fac, floorY);
            Vector3 trackDir = room6 != null ? room6.transform.forward : main - tramPos;
            trackDir.y = 0f;
            if (trackDir.sqrMagnitude > 1e-4f) { PlayDressing.HasTrack = true; PlayDressing.TrackPoint = main; PlayDressing.TrackDir = trackDir.normalized; }
        }

        // 8 Control 03 가는 복도: 두 문과 해치를 새로 놓는다.
        {
            var floor = BoundsOr("Corridor to Control 03 floor", new Bounds(new Vector3(-3.15f, 1.375f, 46.8f), new Vector3(4.36f, 0.23f, 9.42f)), 8);
            float ceil = BoundsOr("Corridor to Control 03 ceiling", new Bounds(new Vector3(-3.15f, 4.89f, 46.8f), new Vector3(4.36f, 0.22f, 9.42f))).min.y;
            float width = floor.size.x - 0.2f;
            float height = ceil - floorY;
            float doorZ = floor.min.z + 3.9f;
            var center = new Vector3(floor.center.x, floorY, doorZ);
            spots["junction"] = center;
            // 문 높이 2.3m가 화면 높이의 절반쯤(세로 시야 67°에서 3.5m 거리), 두 문(바깥 폭 약 3.5m)과 해치가 다 들어온다.
            Station(stationRoot, 8, new Vector3(floor.center.x, floorY + StationH / 2f, floor.min.z + 1.8f), new Vector3(width, StationH, 1.0f),
                new Vector3(floor.center.x, floorY + 1.55f, doorZ - 3.5f), new Vector3(floor.center.x, floorY + 1.15f, doorZ));
            log.AppendLine($"  8 갈림길 중심 {V(center)}, 폭 {width:F2}, 높이 {height:F2}");
            PlayProps.Junction j = default;
            Prop("과제 8 갈림길", () => (j = PlayProps.Task8Junction(propRoot, center, Vector3.back, width, height)).Root);
            if (j.DoorA != null) { gatedDoors.Add(j.DoorA); spots["doorA"] = DoorBase(j.DoorA, floorY); }
            if (j.DoorB != null) { gatedDoors.Add(j.DoorB); spots["doorB"] = DoorBase(j.DoorB, floorY); }
        }

        // 9·10 Control 03 에어록 단말, 11 Control 03 베이 버튼
        {
            var lobby = BoundsOr("Control 03 lobby floor", new Bounds(new Vector3(-3.15f, 1.375f, 53.8f), new Vector3(5.76f, 0.23f, 4.62f)), 9);
            var fac = BoundsOr("Control 03 / 02 Observation Room B4 SECURITY facade", new Bounds(new Vector3(-10.195f, 3.095f, 53.795f), new Vector3(0.51f, 3.25f, 3.51f)), 9);
            var c = new Vector3(corridorX, floorY + StationH / 2f, lobby.min.z + 1.1f);
            var camPos = new Vector3(corridorX + 1.15f, floorY + Eye, lobby.min.z + 1.7f);
            var look = new Vector3(fac.center.x, floorY + 1.4f, fac.center.z);
            Station(stationRoot, 9, c, new Vector3(4.0f, StationH, 1.2f), camPos, look);
            Station(stationRoot, 10, c, new Vector3(4.0f, StationH, 1.2f), camPos, look);
            // 에어록 오른쪽(+x) 벽 가까이. 두 문 사이 통로(x -4.2~-2.1)는 비운다.
            var kioskFloor = new Vector3(lobby.max.x - 0.6f, floorY, lobby.center.z);
            spots["kiosk9"] = kioskFloor;
            ClearSpot(new Bounds(kioskFloor + Vector3.up * 0.9f, new Vector3(1.0f, 1.8f, 1.0f)), "9·10 단말 자리");
            var screen = KioskFor(propRoot, "9·10", kioskFloor, new Vector3(c.x, floorY, c.z) - kioskFloor);
            if (screen != null) { stations[9].Screen = screen; stations[10].Screen = screen; }

            var button = NearestPrefabInstance("EmergencyStopButton", new Vector3(fac.max.x, floorY + 1f, fac.center.z), 3f, "Stop Button");
            Vector3 target = button != null ? button.position + Vector3.up * 0.13f : new Vector3(fac.max.x - 0.2f, floorY + 1.05f, fac.center.z - 0.45f);
            spots["button"] = target;
            if (button != null) keepProps.Add(button);
            var mon = FindMonitorNear(new Vector3(fac.max.x, floorY + 1.2f, fac.center.z), 2.2f, floorY);
            // 버튼은 화면 왼쪽 3분의 1, 옆 모니터(입력 상태 화면) 전체가 오른쪽에 들어오게: 둘의 가운데를 1.45m 거리에서 본다.
            // 시야 가로 반폭이 약 1.7m라 버튼(모니터에서 -z로 약 1.3m)이 31%, 모니터 화면이 58~78%쯤 온다.
            float monZ = target.z + 1.3f;
            if (mon != null)
            {
                var mr = mon.GetComponent<Renderer>();
                monZ = mr != null ? mr.bounds.center.z : mon.position.z;
            }
            float midZ = (target.z + monZ) / 2f;
            Station(stationRoot, 11, new Vector3(fac.max.x + 3.15f, floorY + StationH / 2f, fac.center.z), new Vector3(1.6f, StationH, 3.5f),
                new Vector3(target.x + 1.45f, target.y + 0.62f, midZ), new Vector3(target.x, target.y + 0.05f, midZ));
            Clickable btn = null;
            if (button != null) Prop("과제 11 버튼", () => (btn = PlayProps.Task11Button(propRoot, button))?.gameObject);
            else warnings.Add("과제 11: 비상 정지 버튼(EmergencyStopButton)을 못 찾았다. 화면 버튼으로만 한다.");

            var viewer = new Vector3(fac.max.x + 1.1f, floorY + 1.6f, fac.center.z);
            MonitorScreen beat = null;
            if (mon != null) beat = ScreenOnSafe(propRoot, 11, mon, viewer);
            else warnings.Add("과제 11: 버튼 옆 팀원 모니터를 못 찾아 입력 상태 화면을 두지 않았다.");
            if (beat != null && btn != null)
            {
                if (FillScreenField(btn.transform, propRoot, beat, out string owner)) log.AppendLine($"  11 입력 상태 화면을 {owner}.Screen에 넣었다.");
                else warnings.Add("과제 11: 버튼 소품에 공개 필드 Screen(MonitorScreen)이 없어 화면을 잇지 못했다.");
            }
            // 창 너머 빈 방을 서버실로
            FillServerRoom(propRoot, fac, floorY, 11);
        }

        // 12·13 Control 04 베이(창구 위 팀원 모니터, 유리 너머 백룸에 랙)
        {
            var lobby = BoundsOr("Control 04 lobby floor", new Bounds(new Vector3(-3.15f, 1.375f, 67.8f), new Vector3(5.76f, 0.23f, 4.62f)), 12);
            var fac = BoundsOr("Control 04 / 02 Observation Room B4 SECURITY facade", new Bounds(new Vector3(-10.195f, 3.095f, 67.7f), new Vector3(0.51f, 3.25f, 3.5f)), 12);
            // 에어록을 가로지르게 둬서 지나가면 반드시 닿는다.
            var c = new Vector3(lobby.center.x, floorY + StationH / 2f, lobby.center.z);
            var size = new Vector3(lobby.size.x - 0.4f, StationH, 2.0f);
            // 모니터가 없을 때의 대비 시점: 창구와 모니터, 창 너머 랙이 함께 보이게 조금 다가갔다.
            var camPos = new Vector3(fac.max.x + 1.9f, floorY + 1.75f, fac.center.z + 0.3f);
            var look = new Vector3(fac.min.x - 3.0f, floorY + 1.05f, fac.center.z + 0.3f);
            Station(stationRoot, 12, c, size, camPos, look);
            Station(stationRoot, 13, c, size, camPos, look);
            var rackCenter = new Vector3(fac.min.x - 7.5f, floorY, fac.center.z);
            spots["rack"] = rackCenter;
            spots["fac12"] = new Vector3(fac.max.x, floorY, fac.center.z);
            Prop("과제 12 랙", () => PlayProps.Task12Racks(propRoot, rackCenter, Vector3.right, 6.5f));
            DimFarLights(fac, 12);
            filledRooms.Add(RoomEnd(fac, floorY));
            PlayDressing.RoomSeeds.Add(("12 랙 방", RoomSeed(fac, floorY), "blue", false));
            DressCounterFor(propRoot, 12, fac, floorY);

            var viewer = new Vector3(fac.max.x + 1.1f, floorY + 1.6f, fac.center.z);
            var screen = MonitorFor(propRoot, 12, new Vector3(fac.max.x, floorY + 1.2f, fac.center.z), 2.2f, viewer,
                new Vector3(fac.max.x + 0.9f, floorY, fac.center.z - 1.3f), Vector3.right);
            stations[12].Screen = screen;
            stations[13].Screen = screen;
        }

        // 14 Control 05 베이 창 아래 선반의 단말 세 개
        {
            var lobby = BoundsOr("Control 05 lobby floor", new Bounds(new Vector3(-3.15f, 1.375f, 81.8f), new Vector3(5.76f, 0.23f, 4.62f)), 14);
            var fac = BoundsOr("Control 05 / 02 Observation Room B4 SECURITY facade", new Bounds(new Vector3(-10.195f, 3.095f, 81.735f), new Vector3(0.51f, 3.25f, 3.51f)), 14);
            var c = new Vector3(lobby.center.x, floorY + StationH / 2f, lobby.center.z);
            float shelfY = floorY + 0.95f; // 창 아래 선반 윗면(추정 y≈2.44)
            float z = fac.center.z;
            spots["term"] = new Vector3(fac.max.x, shelfY, z);
            var positions = new[]
            {
                new Vector3(fac.max.x - 0.05f, shelfY, z - 1.1f),
                new Vector3(fac.max.x - 0.05f, shelfY, z),
                new Vector3(fac.max.x - 0.05f, shelfY, z + 1.1f),
            };
            // 단말 화면(0.62m) 셋의 전체 폭이 약 2.8m. 화면 가운데 높이(받침면 위 0.40m, 바닥 위 약 1.37m)에서 수평으로,
            // 1.8m 거리(가로 반폭 약 2.1m)에서 본다. 오른쪽 4분의 1은 말 조각 칼럼이라 시선을 +z로 0.48m 밀어
            // 단말 셋이 화면 가로 5~72%, 높이 가운데에 오게 한다. 창구 아래 캐비닛은 화면 아래 30% 안쪽.
            float screenY = floorY + 1.37f;
            Station(stationRoot, 14, c, new Vector3(lobby.size.x - 0.4f, StationH, 2.0f),
                new Vector3(fac.max.x + 1.8f, screenY + 0.04f, z + 0.48f), new Vector3(fac.max.x - 0.06f, screenY, z + 0.48f));
            HideClutterNear(new Bounds(new Vector3(fac.max.x + 0.2f, shelfY + 0.4f, z), new Vector3(1.4f, 1.4f, 3.4f)), 14);
            Prop("과제 14 단말", () => PlayProps.Task14Terminals(propRoot, positions, Vector3.right));
            FillServerRoom(propRoot, fac, floorY, 14);
        }

        // 6번 선로 방의 먼 쪽 조명도 낮춘다(트램·표시 쪽은 그대로).
        DimFarLights(BoundsOr("04 Final Observation Room B4 SECURITY facade", new Bounds(new Vector3(-10.195f, 3.095f, 37.305f), new Vector3(0.51f, 3.25f, 3.51f))), 6);

        // 문 표시등: 과제 뒤에 열리는 맵 문과 8번 두 문. 플레이어는 -z 쪽에서 다가온다.
        {
            int lamps = 0;
            foreach (var d in gatedDoors)
            {
                if (d == null) continue;
                var viewer = d.transform.position + Vector3.back * 1.5f;
                viewer.y = floorY + 1.2f;
                GameObject lamp = null;
                try { lamp = PlayProps.DoorLamp(propRoot, d, viewer); }
                catch (Exception e) { warnings.Add($"문 표시등 '{d.name}': 예외 - {e.Message}"); }
                if (lamp != null) lamps++;
                else warnings.Add($"문 표시등 '{d.name}'을 만들지 못했다.");
            }
            log.AppendLine($"문 표시등 {lamps}개(대상 문 {gatedDoors.Count}개).");
        }

        // 시점을 가리는 작은 팀원 소품을 끄고, 과제 지점 조명과 바닥 빛 웅덩이를 단다.
        ClearSightLines();
        AddLights(root);

        // 평평한 벽·바닥·천장과 민짜 문을 벽 부품으로 꾸민다(부품 모델이 없으면 건너뛴다).
        try
        {
            int dressed = PlayDressing.Apply(root);
            log.AppendLine(PlayDressing.Report);
            if (dressed == 0) log.AppendLine("꾸밈 부품을 하나도 놓지 않았다.");
        }
        catch (Exception e) { warnings.Add("꾸밈: 예외 - " + e.Message); }

        // 화면 분위기(후처리 볼륨·안개·주변광). 팀원 볼륨은 읽기만 한다.
        try
        {
            PlayLook.Apply(root);
            log.AppendLine(PlayLook.Report);
        }
        catch (Exception e) { warnings.Add("분위기: 예외 - " + e.Message); }

        // 오프닝: 개발자 방 창구 안에 심사 드론을 세우고, 창구 앞에 그 드론을 마주 보는 시점(TitlePoint)을 둔다.
        try { PlaceOpeningDrone(root, cam); }
        catch (Exception e) { warnings.Add("오프닝 드론: 예외 - " + e.Message); }
    }

    // ---------- 오프닝 드론과 TitlePoint ----------
    // 팀원 드론(Drone_LODs 인스턴스 하나)은 원본 씬에서 이미 Main_LOD_0과 Top 1~4가 지워져 있고(m_RemovedGameObjects,
    // LODGroup의 LOD0 칸은 빈 참조), 남은 Main_LOD_1만 개발자 방 부스 안(루트 기준 (-5.15, 1.46, -11.23), 91.7도, 0.735배)으로
    // 옮겨져 있다. LOD2·3·4는 루트 자리(입구 쪽 (-3.81, 1.31, 0.73))에 남아, LODGroup이 거리에 따라 두 곳을 번갈아 켰다.
    // 고치기: LODGroup을 끄고, 렌더러가 남아 있는 가장 정밀한 LOD(지금은 LOD1) 하나만 켠다. 그 자식의 위치·회전·크기를
    // 프리팹 기본(0, 단위 회전, 1)으로 되돌리고 루트를 부스 창 안쪽으로 옮겨 렌즈(+Z)가 창밖(로비)을 보게 한다.
    //
    // 창: PlayDressing이 창 구멍에 뿌연 유리 판('뿌연 창 유리', 알파 0.9, 콜라이더 있음)과 블라인드 살을 댄다. 그 판이 창 크기·자리다.
    // 오프닝 동안만 판과 살을 숨기고(PlayDroneIdle.HideInOpening) 방 안 팀원 조명을 원래 밝기로 되돌린다(RoomLights).
    // 뉴스 때(방 안 의자 시점)는 그대로 가려져 창밖이 안 보인다.
    //
    // 구도: TitlePoint는 창 폭이 화면 가로를 살짝 넘는 거리(창틀이 화면 가장자리에 걸림), 눈높이 1.45m. 드론은 창 안쪽 DroneIn,
    // 창 가운데 높이, 크기는 그 거리에서 화면 높이의 DroneScreen만큼(드론이 화면 가운데보다 살짝 위).
    const float DroneScreen = 0.38f;   // 화면 높이에서 드론이 차지할 몫
    const float DroneIn = 0.8f;        // 창 판 안쪽으로 드론 가운데까지(앞이 막히면 줄인다)
    const float TitleEye = 1.45f;      // TitlePoint 눈높이(바닥 기준)
    const float RoomRestore = 1f / 0.15f; // PlayDressing이 방 안 팀원 조명에 곱한 0.15를 되돌리는 배수
    static readonly Color DroneLight = new Color32(0xDD, 0xE6, 0xF2, 0xFF);

    static void PlaceOpeningDrone(Transform root, Camera cam)
    {
        var drone = NearestPrefabInstance("Drone_LODs", Vector3.zero, 1000f, "Drone");
        var all = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        var roomR = all.FirstOrDefault(r => r.name.StartsWith("Office_Room") && !r.name.Contains("Observation"));
        Renderer facR = null;
        if (roomR != null)
            facR = all.Where(r => r.name.StartsWith("Office_01") && !r.name.Contains("Observation"))
                .OrderBy(r => Vector3.Distance(r.bounds.center, roomR.bounds.center)).FirstOrDefault();
        if (drone == null || roomR == null || facR == null)
        {
            if (drone != null) drone.gameObject.SetActive(false);
            warnings.Add("오프닝: 드론(Drone_LODs)이나 개발자 방(Office_Room)·창구 파사드(Office_01)를 못 찾아 TitlePoint를 두지 않았다(오프닝은 검은 바탕)." +
                         (drone != null ? " 드론은 껐다." : ""));
            return;
        }

        // 1) LOD 정리: 렌더러가 남은 가장 정밀한 LOD 하나만.
        var rends = drone.GetComponentsInChildren<Renderer>(true);
        var keep = new List<Renderer>();
        int keptLod = -1;
        var lg = drone.GetComponent<LODGroup>();
        if (lg != null)
        {
            var lods = lg.GetLODs();
            for (int i = 0; i < lods.Length && keep.Count == 0; i++)
            {
                foreach (var r in lods[i].renderers) if (r != null) keep.Add(r);
                if (keep.Count > 0) keptLod = i;
            }
            lg.enabled = false;
        }
        if (keep.Count == 0)
        {
            // LODGroup이 없거나 비었으면 이름으로(Main_LOD_n 중 n이 가장 작은 것), 그것도 없으면 정점이 가장 많은 것.
            var byName = rends.Where(r => r.name.StartsWith("Main_LOD_")).OrderBy(r => r.name).FirstOrDefault();
            var pick = byName ?? rends.OrderByDescending(r => { var mf = r.GetComponent<MeshFilter>(); return mf != null && mf.sharedMesh != null ? mf.sharedMesh.vertexCount : 0; }).FirstOrDefault();
            if (pick != null) keep.Add(pick);
        }
        if (keep.Count == 0) { drone.gameObject.SetActive(false); warnings.Add("오프닝: 드론에 렌더러가 없어 껐다."); return; }
        int off = 0;
        foreach (var r in rends)
        {
            if (keep.Contains(r) || r.transform == drone) continue;
            if (r.gameObject.activeSelf) { r.gameObject.SetActive(false); off++; }
        }
        foreach (var r in keep)
        {
            if (r.transform == drone) continue;
            r.gameObject.SetActive(true);
            r.enabled = true;
            if (r.transform.parent == drone)
            {
                // 팀원이 옮겨 둔 자리·회전·크기를 지운다(방향은 루트 회전 하나로 정한다).
                r.transform.localPosition = Vector3.zero;
                r.transform.localRotation = Quaternion.identity;
                r.transform.localScale = Vector3.one;
            }
        }
        string keptNames = string.Join(", ", keep.Select(r => r.name));

        // 2) 부스 기하: 방 가운데 → 파사드 쪽이 로비(바깥).
        Physics.SyncTransforms();
        var rb = roomR.bounds;
        var fb = facR.bounds;
        Vector3 dd = fb.center - rb.center;
        Vector3 outDir = Mathf.Abs(dd.x) >= Mathf.Abs(dd.z) ? new Vector3(Mathf.Sign(dd.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(dd.z));
        Vector3 along = Vector3.Cross(Vector3.up, outDir);
        float Ext(Bounds b, Vector3 axis) => Mathf.Abs(b.extents.x * axis.x) + Mathf.Abs(b.extents.z * axis.z);
        float sC = Vector3.Dot(fb.center, outDir);
        float outerS = sC + Ext(fb, outDir), innerS = sC - Ext(fb, outDir);
        float aC = Vector3.Dot(fb.center, along), halfLen = Ext(fb, along);
        Vector3 At(float s, float a, float y) => outDir * s + along * a + Vector3.up * y;

        float floorY = rb.min.y;
        if (Physics.Raycast(At(outerS + 0.8f, aC, rb.min.y + 1.5f), Vector3.down, out RaycastHit fh, 3f, ~0, QueryTriggerInteraction.Ignore)
            && fh.point.y > rb.min.y - 0.6f && fh.point.y < rb.min.y + 0.6f) floorY = fh.point.y;

        // 창: PlayDressing의 뿌연 유리 판이 있으면 그 자리·크기가 창 구멍이다. 없으면 레이로 재되, 우리가 만든 것(판·살)과
        // 유리는 지나간다. 그래도 못 재면 파사드 가운데, 바닥 위 1.0~2.9m(PlayDressing이 재는 범위)로 본다.
        var devRoot = root.Find("개발자 방");
        Transform pane = devRoot != null ? devRoot.Find("뿌연 창 유리") : null;
        var hide = new List<Renderer>();
        float winY, winA, winW, winH, paneS;
        string how;
        if (pane != null)
        {
            winA = Vector3.Dot(pane.position, along);
            winY = pane.position.y;
            winW = pane.lossyScale.x;
            winH = pane.lossyScale.y;
            paneS = Vector3.Dot(pane.position, outDir);
            how = "뿌연 유리 판";
            var pr = pane.GetComponent<Renderer>();
            if (pr != null) hide.Add(pr);
            foreach (Transform c in devRoot)
                if (c.name == "블라인드 살" && c.GetComponent<Renderer>() != null) hide.Add(c.GetComponent<Renderer>());
        }
        else
        {
            bool Open(float a, float y)
            {
                Vector3 from = At(outerS + 0.6f, a, y);
                float len = (outerS - innerS) + 0.9f;
                foreach (var h in Physics.RaycastAll(from, -outDir, len, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                {
                    if (h.collider == null || h.collider.transform.IsChildOf(drone) || h.collider.transform.IsChildOf(root)) continue;
                    string n = h.collider.name.ToLowerInvariant();
                    if (n.Contains("glass") || n.Contains("window") || n.Contains("pane")) continue;
                    return false;
                }
                return true;
            }
            float lo = float.MaxValue, hi = float.MinValue, aLo = float.MaxValue, aHi = float.MinValue;
            int open = 0;
            for (float a = aC - halfLen + 0.05f; a <= aC + halfLen - 0.05f; a += 0.1f)
                for (float y = floorY + 1.0f; y <= floorY + 2.9f; y += 0.1f)
                    if (Open(a, y)) { open++; lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); aLo = Mathf.Min(aLo, a); aHi = Mathf.Max(aHi, a); }
            if (open >= 20 && hi - lo >= 0.3f && aHi - aLo >= 0.4f && hi - lo < 1.85f)
            {
                winY = (lo + hi) / 2f; winA = (aLo + aHi) / 2f; winW = aHi - aLo + 0.1f; winH = hi - lo + 0.1f;
                how = "레이";
            }
            else
            {
                winY = floorY + 1.95f; winA = aC; winW = Mathf.Min(halfLen * 2f * 0.85f, 3.2f); winH = 1.9f;
                how = "파사드 메시 크기로 추정";
            }
            paneS = innerS + 0.09f;
        }
        log.AppendLine($"  오프닝: 개발자 방 창구 '{facR.name}' 바깥 {V(outDir)}, 창({how}) 가운데 {V(At(paneS, winA, winY))}, {winW:F2}x{winH:F2}m, 바닥 위 {winY - floorY:F2}m");

        // 3) TitlePoint 거리: 창 폭이 화면 가로의 약 95%(창틀이 양 끝에 걸림). 0.6~1.8m, 로비 쪽이 막히면 줄인다.
        float vfov = cam != null ? cam.fieldOfView : 60f;
        float tanV = Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad);
        float tanH = tanV * (16f / 9f);
        float toPane = Mathf.Clamp(winW * 1.05f / (2f * tanH), 0.6f, 1.8f + (outerS - paneS));
        float dCam = Mathf.Max(0.6f, toPane - (outerS - paneS)); // 파사드 바깥면에서
        if (Physics.Raycast(At(outerS + 0.05f, winA, floorY + TitleEye), outDir, out RaycastHit oh, 3f, ~0, QueryTriggerInteraction.Ignore))
            dCam = Mathf.Max(0.4f, Mathf.Min(dCam, oh.distance - 0.3f));
        Vector3 camPos = At(outerS + dCam, winA, floorY + TitleEye);

        // 4) 드론: 창 판 안쪽 DroneIn(앞이 막히면 줄인다), 창 가운데 높이. 크기는 그 거리에서 화면 높이의 DroneScreen.
        float free = 2.5f;
        if (Physics.Raycast(At(paneS - 0.05f, winA, winY), -outDir, out RaycastHit ih, 2.5f, ~0, QueryTriggerInteraction.Ignore)
            && !ih.collider.transform.IsChildOf(drone)) free = ih.distance;
        float dIn = Mathf.Clamp(Mathf.Min(DroneIn, free - 0.75f), 0.5f, DroneIn);
        float dist = (outerS + dCam) - (paneS - dIn);
        float size = Mathf.Clamp(DroneScreen * 2f * dist * tanV, 0.6f, Mathf.Min(1.6f, winH * 0.8f));
        Vector3 droneC = At(paneS - dIn, winA, winY + 0.02f);
        drone.SetParent(null, true);
        drone.rotation = Quaternion.LookRotation(outDir, Vector3.up);
        drone.localScale = Vector3.one;
        Bounds db = KeptBounds(keep);
        float maxDim = Mathf.Max(db.size.x, Mathf.Max(db.size.y, db.size.z));
        float scale = maxDim > 0.01f ? size / maxDim : 0.5f;
        drone.localScale = Vector3.one * scale;
        db = KeptBounds(keep);
        drone.position += droneC - db.center;
        db = KeptBounds(keep);

        var idle = drone.GetComponent<PlayDroneIdle>();
        if (idle == null) idle = drone.gameObject.AddComponent<PlayDroneIdle>();

        // 5) 오프닝 빛(오프닝 동안만): 부스 천장 가까이 창 바로 안쪽에서 드론 위 흰빛, 렌즈 앞 은은한 빛,
        //    카메라 쪽 위에서 렌즈와 몸통 금속을 읽히게 하는 좁은 앞빛. 방 안 팀원 조명은 원래 밝기로.
        var lightRoot = new GameObject("오프닝 드론 빛").transform;
        lightRoot.SetParent(root, false);
        Light MakeLight(string name, LightType type, Vector3 pos, Vector3? aimAt, float intensity, float range, float angle)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(lightRoot, false);
            l.transform.position = pos;
            if (aimAt.HasValue) l.transform.rotation = Quaternion.LookRotation(aimAt.Value - pos, Vector3.up);
            l.type = type;
            l.color = DroneLight;
            l.intensity = intensity;
            l.range = range;
            if (type == LightType.Spot) l.spotAngle = angle;
            l.shadows = LightShadows.None;
            return l;
        }
        var key = MakeLight("드론 위 흰빛", LightType.Spot, At(paneS - 0.2f, winA + 0.45f, Mathf.Min(floorY + 2.7f, rb.max.y - 0.25f)), db.center, 1.6f, 4f, 55f);
        var front = MakeLight("드론 앞빛", LightType.Spot, At(outerS + dCam * 0.5f, winA - 0.35f, floorY + 2.3f), db.center, 1.1f, 5f, 30f);
        var lens = MakeLight("드론 렌즈 빛", LightType.Point, db.center + outDir * (Ext(db, outDir) + 0.1f), null, 0.4f, 0.4f + size * 0.4f, 0f);
        idle.Lights = new[] { key, front, lens };
        idle.HideInOpening = hide.ToArray();

        var roomBox = rb; roomBox.Expand(new Vector3(0.4f, 2.8f, 0.4f));
        var roomLights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Where(l => l != null && l.type != LightType.Directional && !l.transform.IsChildOf(root) && roomBox.Contains(l.transform.position)).ToArray();
        idle.RoomLights = roomLights;
        idle.RoomBoost = RoomRestore;

        // 6) TitlePoint: 드론 가운데보다 조금 아래를 겨눠 드론이 화면 가운데보다 살짝 위에 온다.
        Vector3 aim = db.center - Vector3.up * (0.08f * dist);
        var tp = new GameObject(WorldBridge.TitlePointName).transform;
        tp.SetParent(root, false);
        tp.SetPositionAndRotation(camPos, Quaternion.LookRotation(aim - camPos, Vector3.up));
        log.AppendLine($"  오프닝 드론: LODGroup 끔, LOD{keptLod} '{keptNames}'만 켬(나머지 렌더러 {off}개 끔), 가운데 {V(db.center)}, 창 판 안쪽 {dIn:F2}m, " +
                       $"가장 긴 변 {size:F2}m({scale:F2}배, 카메라에서 {dist:F2}m, 화면 높이의 {DroneScreen * 100f:F0}%), 렌즈 방향 {V(outDir)}");
        log.AppendLine($"  TitlePoint {V(camPos)} → {V(aim)}, 창구 바깥면에서 {dCam:F2}m, 바닥 위 {TitleEye}m, 시야각 {vfov:F0}. " +
                       $"오프닝 동안 숨김 {hide.Count}개(창 판·블라인드), 방 안 팀원 조명 {roomLights.Length}개 x{RoomRestore:F1}");
    }

    static Bounds KeptBounds(IEnumerable<Renderer> keep)
    {
        bool has = false;
        var b = new Bounds();
        foreach (var r in keep)
        {
            if (r == null) continue;
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    // ---------- 플레이어 ----------
    static CharacterController FindPlayer(out Camera cam, out Behaviour[] movers)
    {
        cam = null;
        movers = new Behaviour[0];
        var all = Object.FindObjectsByType<CharacterController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        if (all.Length == 0) return null;
        // 시점 필드(view)를 가진 이동 스크립트가 있는 쪽, 그다음 자식 카메라가 있는 쪽.
        CharacterController best = all.FirstOrDefault(c => ViewOf(c) != null)
                                   ?? all.FirstOrDefault(c => c.GetComponentInChildren<Camera>(true) != null)
                                   ?? all[0];
        if (all.Length > 1) warnings.Add($"CharacterController가 {all.Length}개다. {best.name}을 플레이어로 썼다.");

        var view = ViewOf(best);
        if (view != null) cam = view.GetComponentInChildren<Camera>(true); // 자기 자신부터 찾는다
        if (cam == null) cam = best.GetComponentInChildren<Camera>(true);
        if (cam == null) cam = Camera.main;

        var list = new List<Behaviour>();
        foreach (var mb in best.GetComponents<MonoBehaviour>()) if (IsMover(mb)) list.Add(mb);
        if (cam != null && cam.transform != best.transform)
            foreach (var mb in cam.GetComponents<MonoBehaviour>()) if (IsMover(mb)) list.Add(mb);
        movers = list.ToArray();
        return best;
    }

    // 이동 스크립트의 Transform 필드 view/View를 읽는다(팀원 B4FirstPerson.view, 우리 WorldWalker.View).
    static Transform ViewOf(CharacterController cc)
    {
        foreach (var mb in cc.GetComponents<MonoBehaviour>())
        {
            if (mb == null) continue;
            var so = new SerializedObject(mb);
            var p = so.FindProperty("view") ?? so.FindProperty("View");
            if (p != null && p.propertyType == SerializedPropertyType.ObjectReference && p.objectReferenceValue is Transform t) return t;
        }
        return null;
    }

    // 우리 부품이나 Unity 패키지 것이 아닌 MonoBehaviour = 이동·시점 스크립트로 본다.
    static bool IsMover(MonoBehaviour mb)
    {
        if (mb == null) return false;
        var t = mb.GetType();
        string ns = t.Namespace ?? "";
        if (ns.StartsWith("UnityEngine") || ns.StartsWith("Unity.") || ns.StartsWith("TMPro")) return false;
        return !(mb is FixedCameraRig || mb is ClickRaycaster || mb is TaskStation || mb is Clickable
                 || mb is WorldBridge || mb is WorldDoor || mb is WorldLever || mb is WorldClickFeedback || mb is WorldLabel);
    }

    // ---------- 문 ----------
    // B4SlidingDoor(이름으로 찾음)를 WorldDoor로 바꾼다. 미는 방향·시간은 그대로.
    static WorldDoor ReplaceSlidingDoor(MonoBehaviour b4)
    {
        var so = new SerializedObject(b4);
        var slideP = so.FindProperty("slideInWorld");
        var durP = so.FindProperty("duration");
        Vector3 slide = slideP != null ? slideP.vector3Value : new Vector3(1.4f, 0f, 0f);
        float seconds = durP != null ? durP.floatValue : 0.5f;
        var go = b4.gameObject;
        RemoveComponent(b4);
        var d = go.GetComponent<WorldDoor>();
        if (d == null) d = go.AddComponent<WorldDoor>();
        d.Slide = slide;
        d.Seconds = seconds;
        return d;
    }

    static List<MonoBehaviour> FindByTypeName(string typeName)
    {
        return Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(m => m != null && m.GetType().Name == typeName && m.gameObject.scene.IsValid()).ToList();
    }

    // T04: 결정 트리거를 떼고, 두 문을 WorldDoor + Clickable(4, left/right)로 바꾼다. 결정 트리거 위치를 돌려준다.
    static Vector3? BuildT04(float floorY, out Pose? viewPose, out Vector3 doorsCenter)
    {
        Transform view = null;
        doorsCenter = new Vector3(-3.15f, floorY, 13.92f);
        Vector3? trigger = null;
        Transform t04Root = null;

        var junction = FindByTypeName("B4Task04Junction").FirstOrDefault();
        var t04Doors = new List<MonoBehaviour>();
        if (junction != null)
        {
            var so = new SerializedObject(junction);
            view = so.FindProperty("decisionView")?.objectReferenceValue as Transform;
            if (so.FindProperty("leftDoor")?.objectReferenceValue is MonoBehaviour l) t04Doors.Add(l);
            if (so.FindProperty("rightDoor")?.objectReferenceValue is MonoBehaviour r) t04Doors.Add(r);
            trigger = junction.transform.position;
            t04Root = junction.transform.root;
        }
        else warnings.Add("과제 4: B4Task04Junction이 없다. T04 문은 'T04'로 시작하는 루트 밑에서 찾는다.");

        if (t04Root == null) t04Root = FindByNamePrefix("T04 ")?.root;
        if (t04Doors.Count < 2 && t04Root != null)
            t04Doors = FindByTypeName("B4SlidingDoor").Where(d => d.transform.IsChildOf(t04Root)).ToList();

        // 시점은 위치·방향만 가져가 우리 CameraPoint로 복사한다. 팀원 오브젝트는 그대로 둔다.
        viewPose = view != null ? new Pose(view.position, view.rotation) : (Pose?)null;

        // 프리팹 원본 컴포넌트라면 RemoveComponent가 T04 인스턴스를 풀고 뗀다.
        if (junction != null)
        {
            RemoveComponent(junction);
            log.AppendLine("T04: B4Task04Junction을 뗐다.");
        }

        if (t04Doors.Count >= 2)
        {
            var a = t04Doors[0];
            var b = t04Doors[1];
            doorsCenter = (a.transform.position + b.transform.position) / 2f;
            // 결정 시점의 오른쪽 방향 기준으로 왼쪽 문을 가린다(없으면 -x가 왼쪽).
            Vector3 right = viewPose.HasValue ? viewPose.Value.rotation * Vector3.right : Vector3.right;
            bool aIsLeft = Vector3.Dot(a.transform.position - doorsCenter, right) < 0f;
            var left = aIsLeft ? a : b;
            var rightDoor = aIsLeft ? b : a;
            foreach (var (door, action) in new[] { (left, "left"), (rightDoor, "right") })
            {
                var go = door.gameObject;
                var wd = ReplaceSlidingDoor(door);
                wd.OpenOnTask = 4;
                wd.OpenOnAction = action;
                if (go.GetComponentInChildren<Collider>() == null) go.AddComponent<BoxCollider>();
                var c = go.GetComponent<Clickable>();
                if (c == null) c = go.AddComponent<Clickable>();
                c.TaskNumber = 4;
                c.ActionId = action;
                log.AppendLine($"  4 {action}: {Path(go.transform)} {V(go.transform.position)} slide {V(wd.Slide)}");
            }
        }
        else warnings.Add("과제 4: T04 유리문 두 짝을 찾지 못했다. 과제 4는 화면 버튼으로만 한다.");
        if (!viewPose.HasValue) warnings.Add("과제 4: 결정 시점(decisionView)이 없어 문 3.35m 앞에서 보게 했다.");
        return trigger;
    }

    // 맵(T04 밖)의 B4SlidingDoor를 전부 WorldDoor로 바꾸고 이름(없으면 z)으로 여는 과제를 채운다.
    static int ConvertMapDoors(List<WorldDoor> gated)
    {
        int count = 0;
        foreach (var b4 in FindByTypeName("B4SlidingDoor"))
        {
            if (b4 == null) continue;
            var go = b4.gameObject;
            string name = go.name;
            Vector3 pos = go.transform.position;
            int after = int.MinValue;
            foreach (var kv in DoorAfterTask)
                if (name.StartsWith(kv.Key, StringComparison.OrdinalIgnoreCase)) { after = kv.Value; break; }
            if (after == int.MinValue)
            {
                var near = DoorZFallback.OrderBy(p => Mathf.Abs(p.z - pos.z)).First();
                if (Mathf.Abs(near.z - pos.z) < 1.5f && Mathf.Abs(pos.x + 3.15f) < 3f)
                {
                    after = near.task;
                    warnings.Add($"문 '{name}'은 이름이 표에 없어 z {pos.z:F2}로 과제 {after} 뒤에 열리게 했다.");
                }
                else
                {
                    after = 0;
                    warnings.Add($"문 '{name}' {V(pos)}은 어디 문인지 몰라 처음부터 열어 둔다.");
                }
            }

            var wd = ReplaceSlidingDoor(b4);
            if (after > 0) { wd.OpenAfterTask = after; gated.Add(wd); }
            else if (after == 0) wd.OpenAtStart = true;
            count++;
            log.AppendLine($"  문 {name} z {pos.z:F2}: " + (after > 0 ? "과제 " + after + " 뒤 열림" : after == 0 ? "처음부터 열림" : "꺼진 문(그대로)") + $", slide {V(wd.Slide)}");
        }
        return count;
    }

    // 프리팹 원본에서 온 컴포넌트는 인스턴스를 풀어야 지울 수 있다. 씬에서 덧붙인 컴포넌트는 그냥 지운다.
    static void RemoveComponent(Component c)
    {
        if (c == null) return;
        if (PrefabUtility.IsPartOfPrefabInstance(c) && !PrefabUtility.IsAddedComponentOverride(c))
        {
            var outer = PrefabUtility.GetOutermostPrefabInstanceRoot(c);
            if (outer != null)
            {
                PrefabUtility.UnpackPrefabInstance(outer, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                log.AppendLine("  프리팹 인스턴스를 풀었다: " + outer.name);
            }
        }
        Object.DestroyImmediate(c);
    }

    // ---------- 지점 ----------
    static TaskStation Station(Transform parent, int n, Vector3 center, Vector3 size, Vector3 camPos, Vector3 lookAt)
    {
        var dir = lookAt - camPos;
        var rot = dir.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(dir, Vector3.up) : Quaternion.identity;
        var st = Station(parent, n, center, size, camPos, rot);
        lookTargets[n] = lookAt;
        return st;
    }

    static TaskStation Station(Transform parent, int n, Vector3 center, Vector3 size, Vector3 camPos, Quaternion camRot)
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
        stations[n] = st;
        lookTargets[n] = camPos + camRot * Vector3.forward * 3f;
        spots["st" + n] = center;

        var cp = new GameObject("CameraPoint").transform;
        cp.SetParent(go.transform, false);
        cp.SetPositionAndRotation(camPos, camRot);
        st.CameraPoint = cp;
        log.AppendLine($"  과제 {n,2} 지점 {V(center)} 크기 {V(size)} 시점 {V(camPos)} 방향 {V(camRot * Vector3.forward)}");
        return st;
    }

    // 새 소품 만들기. 실패해도 그 소품만 건너뛴다.
    static void Prop(string label, Func<GameObject> make)
    {
        try
        {
            var go = make();
            if (go == null) warnings.Add(label + ": PlayProps가 아무것도 만들지 않았다.");
            else log.AppendLine($"  {label}: {Path(go.transform)} {V(go.transform.position)}");
        }
        catch (Exception e)
        {
            warnings.Add(label + ": 만들다 예외 - " + e.Message);
            Debug.LogException(e);
        }
    }

    // ---------- 조명 ----------
    // 색 대본: 차가운 흰빛 #DDE6F2가 기본, 입구만 호박빛 웅덩이, 8번은 바닥 가까이 대칭 붉은 비상등, 9번부터 푸른빛.
    // 창 너머 방(선로 방·서버실) 안의 빛은 소품 조각이 색을 넣었으니 여기서는 그 방 안에 빛을 두지 않는다.
    static Color CoolWhite => PlayDressing.CoolWhite;
    static Transform lightRoot;
    static int lightCount;
    static Dictionary<string, List<string>> zoneLights;

    // 과제마다 주인공을 비추는 스포트라이트 하나, 지점 바닥에 옅은 빛 웅덩이, 구역 색 빛. 그림자는 끈다.
    static void AddLights(Transform root)
    {
        lightRoot = new GameObject("조명").transform;
        lightRoot.SetParent(root, false);
        lightCount = 0;
        zoneLights = new Dictionary<string, List<string>>();
        Vector3 up = Vector3.up, toPlayerX = Vector3.right; // 베이 쪽 소품은 +x 쪽에서 플레이어가 본다
        float blueZ = spots.TryGetValue("st9", out var s9) ? s9.z - 3f : float.MaxValue;
        Color amber = PlayDressing.Amber, red = PlayDressing.AlarmRed, blue = PlayDressing.ServerBlue;

        // 입구·1~3번: 흰 스포트 + 단말 옆 호박빛 웅덩이(한 화면에 따뜻한 빛과 차가운 빛)
        if (spots.TryGetValue("kiosk123", out var k1))
        {
            Spot("1·2·3 단말", k1 + up * 3.0f + Vector3.left * 0.6f + Vector3.back * 0.4f, k1 + up * 1.1f, 4f, 1.8f, 55f, CoolWhite, "입구");
            Point("1·2·3 단말 옆 호박빛", k1 + up * 1.0f + Vector3.right * 0.55f + Vector3.forward * 0.3f, amber, 1.2f, 2.6f, "입구");
        }
        // 4번 유리문~5번: 흰빛 유지, 유리문 너머 안쪽에서 호박빛이 새어 나오게
        if (spots.TryGetValue("t04", out var t4))
        {
            Spot("4 유리문", t4 + up * 3.2f + Vector3.back * 2.0f, t4 + up * 1.2f, 5f, 1.6f, 75f, CoolWhite, "4~5번");
            Point("4 유리문 너머 호박빛", t4 + up * 2.3f + Vector3.forward * 2.2f, amber, 2.2f, 5f, "4~5번");
        }
        if (spots.TryGetValue("frame", out var fr)) Spot("5 액자", fr + toPlayerX * 1.4f + up * 1.4f, fr, 3.5f, 1.4f, 50f, CoolWhite, "4~5번");
        // 6번 창구 쪽은 흰빛(레버만). 창 너머 선로 방의 빛은 소품 조각이 맡는다(예전 '6 창 너머' 스포트 둘은 뺐다).
        if (spots.TryGetValue("lever", out var lv)) Spot("6 레버", lv + toPlayerX * 0.7f + up * 1.1f, lv + up * 0.2f, 2.5f, 1.4f, 40f, CoolWhite, "6~8번");

        // 7~8번 두 문: 중립, 완전 대칭. 앞 채움을 넓히고(80→100도), 양옆 벽에 약한 채움을 대칭으로, 바닥 가까이 붉은 비상등 둘.
        if (spots.TryGetValue("junction", out var jc))
        {
            Spot("8 두 문 앞 채움", jc + up * 3.0f + Vector3.back * 2.4f, jc + up * 1.3f, 6.5f, 3.2f, 100f, CoolWhite, "6~8번");
            float half = 2.08f;
            Physics.SyncTransforms();
            var probe = jc + up * 1.2f + Vector3.back * 1.2f;
            if (Physics.Raycast(probe, Vector3.left, out RaycastHit hl, 4f, ~0, QueryTriggerInteraction.Ignore) &&
                Physics.Raycast(probe, Vector3.right, out RaycastHit hr, 4f, ~0, QueryTriggerInteraction.Ignore))
                half = Mathf.Min(hl.distance, hr.distance);
            foreach (int sgn in new[] { -1, 1 })
            {
                var side = Vector3.right * sgn;
                Spot("8 " + (sgn < 0 ? "-x" : "+x") + " 벽 채움", jc + up * 3.0f + Vector3.back * 2.8f + side * 0.6f,
                    jc + up * 1.5f + Vector3.back * 1.3f + side * half, 5f, 1.1f, 95f, CoolWhite, "6~8번");
                Point("8 " + (sgn < 0 ? "-x" : "+x") + " 바닥 비상등", jc + up * 0.3f + Vector3.back * 1.8f + side * (half - 0.3f), red, 0.7f, 2.2f, "6~8번");
            }
        }
        // 문마다 벽 바로 앞 천장에서 내리비춰 문짝과 문틀에 스치는 빛과 음영(해치는 따로 비추지 않는다). 두 문 같은 값.
        foreach (var key in new[] { "doorA", "doorB" })
            if (spots.TryGetValue(key, out var dp))
                Spot("8 " + (key == "doorA" ? "문 A" : "문 B") + " 내리비춤", dp + up * 3.15f + Vector3.back * 0.45f, dp + up * 0.4f + Vector3.back * 0.12f, 4.5f, 3.5f, 55f, CoolWhite, "6~8번");

        // 9~10번: 흰빛이 줄고 푸른빛이 섞인다. 호박빛은 여기서부터 없다.
        if (spots.TryGetValue("kiosk9", out var k9))
        {
            Spot("9·10 단말", k9 + up * 3.0f + Vector3.left * 0.6f, k9 + up * 1.1f, 4f, 1.5f, 50f, CoolWhite, "9~10번");
            float cx = spots.TryGetValue("st9", out var c9) ? c9.x : k9.x;
            Point("9·10 복도 푸른빛", new Vector3(cx, floorLevel + 2.7f, k9.z - 1.5f), blue, 1.0f, 5f, "9~10번");
        }
        // 11~13번 서버 구역: 푸른빛이 주조, 흰빛은 버튼 위에만 좁게.
        if (spots.TryGetValue("button", out var bt)) Spot("11 버튼", bt + toPlayerX * 0.6f + up * 1.0f, bt, 2.5f, 1.4f, 35f, CoolWhite, "11~13번");
        float corridorX = spots.TryGetValue("st9", out var cc9) ? cc9.x : -3.15f;
        foreach (int n in new[] { 11, 12 })
            if (spots.TryGetValue("st" + n, out var cs))
                Point($"{n} 복도 푸른빛", new Vector3(corridorX, floorLevel + 2.8f, cs.z), blue, 1.4f, 6f, "11~13번");
        if (spots.TryGetValue("st11", out var a11) && spots.TryGetValue("st12", out var a12))
            Point("11~12 사이 푸른빛", new Vector3(corridorX, floorLevel + 2.8f, (a11.z + a12.z) / 2f), blue, 1.1f, 6f, "11~13번");
        // 14번: 창 너머 방이 가장 밝은 흰빛(소품 조각 "bright"), 창구 쪽은 어둡게. 단말에만 좁은 흰빛.
        if (spots.TryGetValue("term", out var tm)) Spot("14 단말 셋", tm + toPlayerX * 1.0f + up * 1.2f, tm + up * 0.45f, 4f, 1.2f, 60f, CoolWhite, "14번");

        // 바닥 빛 웅덩이: 걸어가야 하는 지점에만. 9번 이후는 푸른빛, 14번은 아주 옅게(창이 빛나는 면이 되게).
        foreach (int n in new[] { 5, 6, 8, 9, 11, 12, 14 })
        {
            if (!spots.TryGetValue("st" + n, out var c)) continue;
            var floor = new Vector3(c.x, floorLevel, c.z);
            bool inBlue = c.z >= blueZ && n != 14;
            string zone = n <= 5 ? "4~5번" : n <= 8 ? "6~8번" : n <= 10 ? "9~10번" : n <= 13 ? "11~13번" : "14번";
            Spot($"지점 {n} 바닥", floor + up * 3.0f, floor, 3.6f, n == 14 ? 0.2f : 0.5f, 60f, inBlue ? blue : CoolWhite, zone);
        }
        // 걷는 동안 "저기로 가면 된다": 문(맵 문·T04·8번 문) 너머 1.6m 천장 밑에 늘 켜 둔 약한 빛. 9번 이후는 푸른빛.
        int beyond = 0;
        foreach (var d in Object.FindObjectsByType<WorldDoor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            var p = d.transform.position;
            bool inBlue = p.z + 1.6f >= blueZ;
            Point("문 너머 " + d.name, new Vector3(p.x, floorLevel + 2.95f, p.z + 1.6f), inBlue ? blue : CoolWhite, 0.9f, 4f, "문 너머");
            beyond++;
        }
        log.AppendLine($"  문 너머 약한 빛 {beyond}개(점광원 밝기 0.9, 거리 4, 9번 앞은 흰빛·뒤는 푸른빛).");
        foreach (var kv in zoneLights) log.AppendLine($"  구역 빛 '{kv.Key}' {kv.Value.Count}개: {string.Join(", ", kv.Value)}");
        log.AppendLine($"조명 {lightCount}개를 더했다({RootName}/조명).");
    }

    static string ColorName(Color c) =>
        c == PlayDressing.Amber ? "호박" : c == PlayDressing.AlarmRed ? "붉은" : c == PlayDressing.ServerBlue ? "푸른" : "흰";

    static Light Point(string name, Vector3 pos, Color color, float intensity, float range, string zone)
    {
        var go = new GameObject(name);
        go.transform.SetParent(lightRoot, false);
        go.transform.position = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = range;
        l.intensity = intensity;
        l.color = color;
        l.shadows = LightShadows.None;
        lightCount++;
        if (!zoneLights.TryGetValue(zone, out var list)) zoneLights[zone] = list = new List<string>();
        list.Add($"{ColorName(color)} 점 {intensity}");
        return l;
    }

    static Light Spot(string name, Vector3 pos, Vector3 target, float range, float intensity, float angle, Color color, string zone)
    {
        var l = Spot(name, pos, target, range, intensity, angle);
        l.color = color;
        if (!zoneLights.TryGetValue(zone, out var list)) zoneLights[zone] = list = new List<string>();
        list.Add($"{ColorName(color)} 스포트 {intensity}");
        return l;
    }

    static Light Spot(string name, Vector3 pos, Vector3 target, float range, float intensity, float angle)
    {
        var go = new GameObject(name);
        go.transform.SetParent(lightRoot, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos, Vector3.up));
        var l = go.AddComponent<Light>();
        l.type = LightType.Spot;
        l.range = range;
        l.intensity = intensity;
        l.spotAngle = angle;
        l.innerSpotAngle = angle * 0.45f; // 가장자리를 넓게 흐리게
        l.color = CoolWhite;
        l.shadows = LightShadows.None;
        lightCount++;
        log.AppendLine($"  조명 '{name}' 스포트 {V(pos)} → {V(target)} 밝기 {intensity} 거리 {range} 각 {angle}");
        return l;
    }

    static Vector3 DoorBase(WorldDoor d, float floorY)
    {
        var rs = d.GetComponentsInChildren<Renderer>();
        Vector3 c = d.transform.position;
        if (rs.Length > 0) { var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); c = b.center; }
        return new Vector3(c.x, floorY, c.z);
    }

    // 이미 채운 창 너머 방(창에서 안쪽으로 쏜 레이의 끝점). 같은 방을 두 번 채우지 않는다.
    static List<Vector3> filledRooms = new List<Vector3>();

    static Vector3 WindowCenter(Bounds fac, float floorY)
    {
        // 창은 파사드 안쪽 y 2.74~3.90(바닥 위 약 1.25~2.41) 높이. 파사드 가운데 z.
        return new Vector3(fac.center.x, floorY + 1.83f, fac.center.z);
    }

    // 창구 카운터 안쪽 양옆 벽에 생활 소품(소품 조각 PlayProps.DressCounter). 시점 위치와 창 가운데를 넘긴다. 겹침은 그쪽 검사.
    static void DressCounterFor(Transform propRoot, int task, Bounds fac, float floorY)
    {
        if (!stations.TryGetValue(task, out var st) || st == null || st.CameraPoint == null) return;
        var viewer = st.CameraPoint.position;
        var win = WindowCenter(fac, floorY);
        Prop($"과제 {task} 창구 안 소품", () => PlayProps.DressCounter(propRoot, viewer, win));
    }

    // 창 너머 방 안쪽 한 점(파사드에서 -x로 2.5m 더 들어간 곳). PlayDressing이 이 점으로 방을 찾는다.
    static Vector3 RoomSeed(Bounds fac, float floorY) => WindowCenter(fac, floorY) + Vector3.left * (fac.size.x / 2f + 2.5f);

    static Vector3 RoomEnd(Bounds fac, float floorY)
    {
        Physics.SyncTransforms();
        var from = WindowCenter(fac, floorY) + Vector3.left * (fac.size.x / 2f + 0.3f);
        if (Physics.Raycast(from, Vector3.left, out RaycastHit h, 30f, ~0, QueryTriggerInteraction.Ignore)) return h.point;
        return from + Vector3.left * 12f;
    }

    // 창 너머 빈 방을 서버실로 채운다(소품 조각의 PlayProps.ServerRoom). 같은 방이면 한 번만.
    static void FillServerRoom(Transform propRoot, Bounds fac, float floorY, int task)
    {
        // 14번 뒤 방은 맵에서 가장 밝은 흰빛 방(소품 조각의 "bright"), 11번 쪽은 푸른 서버실.
        string mood = task == 14 ? "bright" : "blue";
        PlayDressing.RoomSeeds.Add(($"{task} 서버실", RoomSeed(fac, floorY), task == 14 ? "white" : "blue", true));
        var end = RoomEnd(fac, floorY);
        if (filledRooms.Any(e => Vector3.Distance(e, end) < 2f))
        {
            log.AppendLine($"  과제 {task}: 창 너머 방은 이미 채웠다(건너뜀).");
        }
        else
        {
            var win = WindowCenter(fac, floorY);
            bool hasRoom = PlayProps.FindMapRoom(RoomSeed(fac, floorY), out Bounds room);
            if (!hasRoom) warnings.Add($"과제 {task}: 창 너머 방 범위를 맵 이름으로 못 찾아 기존 서버실({mood})로 대신했다.");
            string kind = !hasRoom ? $"서버실({mood})" : task == 11 ? "기계실" : task == 14 ? "기록 보관소" : $"서버실({mood})";
            Prop($"과제 {task} 창 너머 {kind}", () => !hasRoom ? PlayProps.ServerRoom(propRoot, win, Vector3.left, mood)
                : task == 11 ? PlayProps.MechRoom(propRoot, win, Vector3.left, room)
                : task == 14 ? PlayProps.ArchiveRoom(propRoot, win, Vector3.left, room)
                : PlayProps.ServerRoom(propRoot, win, Vector3.left, mood, room));
            filledRooms.Add(end);
        }
        if (task != 14) DimFarLights(fac, task); // 14번 방은 밝게 날아가야 하므로 낮추지 않는다
        DressCounterFor(propRoot, task, fac, floorY);
    }

    // 창 너머 방의 먼 쪽(창에서 9m 넘게) 팀원 조명을 30%로 낮춰 빈 벽을 어둠에 묻는다.
    static void DimFarLights(Bounds fac, int task)
    {
        int n = 0;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (l == null || l.transform.root.name == RootName || l.type == LightType.Directional) continue;
            var p = l.transform.position;
            if (p.x > fac.min.x - 9.0f || Mathf.Abs(p.z - fac.center.z) > 4.6f) continue;
            l.intensity *= 0.3f;
            n++;
        }
        log.AppendLine($"  과제 {task} 창 너머 먼 쪽 팀원 조명 {n}개를 30%로 낮췄다.");
    }

    // ---------- 자리 비키기 ----------
    // 벽·바닥 같은 구조물이 아닌 작은 팀원 소품만 끈다.
    static bool IsStructural(string name)
    {
        string n = name.ToLowerInvariant();
        foreach (var w in new[] { "floor", "wall", "ceiling", "skirting", "trim", "jamb", "lintel", "facade", "pane", "threshold", "divider", "closure", "frontage", "bulkhead", "doorframe", "doorleaf", "door" })
            if (n.Contains(w)) return true;
        return false;
    }

    static bool IsKept(Transform t)
    {
        if (t.root.name == RootName) return true;
        if (t.name.IndexOf("monitor", StringComparison.OrdinalIgnoreCase) >= 0) return true; // 화면을 입히는 모니터
        foreach (var k in keepProps) if (k != null && t.IsChildOf(k)) return true;
        return false;
    }

    static bool Movable(Renderer r, float maxSize)
    {
        if (r == null || !r.gameObject.activeInHierarchy) return false;
        var b = r.bounds;
        if (Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) > maxSize) return false;
        return !IsStructural(r.name) && !IsKept(r.transform);
    }

    // 우리 소품이 들어갈 자리와 겹치는 팀원 소품을 끈다.
    static void ClearSpot(Bounds area, string label)
    {
        foreach (var r in renderers)
        {
            if (!Movable(r, 1.6f) || !area.Intersects(r.bounds)) continue;
            r.gameObject.SetActive(false);
            log.AppendLine($"  {label}: 겹치는 팀원 소품 '{Path(r.transform)}' {V(r.bounds.center)}을 껐다.");
        }
    }

    // 과제 시점에서 보는 곳 사이를 가리는 작은 팀원 소품을 끈다.
    static void ClearSightLines()
    {
        var lines = new List<(string label, Vector3 from, Vector3 to)>();
        foreach (var kv in lookTargets)
            if (stations.TryGetValue(kv.Key, out var st) && st != null && st.CameraPoint != null)
                lines.Add(("과제 " + kv.Key + " 시선", st.CameraPoint.position, kv.Value));
        if (spots.TryGetValue("after6", out var a6) && spots.TryGetValue("after6look", out var a6l)) lines.Add(("과제 6 뒤 장면 시선", a6, a6l));

        foreach (var (label, from, to) in lines)
        {
            var dir = to - from;
            float dist = dir.magnitude;
            if (dist < 0.5f) continue;
            var ray = new Ray(from, dir / dist);
            foreach (var r in renderers)
            {
                if (!Movable(r, 1.2f)) continue;
                if (!r.bounds.IntersectRay(ray, out float d) || d < 0.05f || d > dist - 0.35f) continue;
                r.gameObject.SetActive(false);
                log.AppendLine($"  {label}: 가리는 팀원 소품 '{Path(r.transform)}' {V(r.bounds.center)}을 껐다.");
            }
        }
    }

    static List<Transform> AllPrefabInstances(string pathPart)
    {
        return Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Where(t => PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)
                && (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) ?? "").IndexOf(pathPart, StringComparison.OrdinalIgnoreCase) >= 0)
            .ToList();
    }

    // ---------- 모니터·단말 ----------
    // 서 있는 단말. 실패하면 null(경고).
    static MonitorScreen KioskFor(Transform propRoot, string label, Vector3 floorPoint, Vector3 forward)
    {
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-4f) forward = Vector3.back;
        try
        {
            var m = PlayProps.Kiosk(propRoot, floorPoint, forward.normalized);
            if (m != null) { log.AppendLine($"  {label} 화면: 단말 {V(floorPoint)} 방향 {V(forward.normalized)}"); return m; }
            warnings.Add($"과제 {label}: Kiosk가 아무것도 만들지 않았다.");
        }
        catch (Exception e) { warnings.Add($"과제 {label}: Kiosk 예외 - {e.Message}"); }
        return null;
    }

    // 지점 근처 팀원 모니터에 화면을 입힌다. 못 찾으면 그 자리에 단말을 둔다.
    static MonitorScreen MonitorFor(Transform propRoot, int task, Vector3 near, float radius, Vector3 viewer, Vector3 kioskFloor, Vector3 kioskForward)
    {
        var mon = FindMonitorNear(near, radius, viewer.y - 1.6f);
        if (mon != null)
        {
            var s = ScreenOnSafe(propRoot, task, mon, viewer);
            if (s != null) return s;
        }
        else warnings.Add($"과제 {task}: 창구 위 팀원 모니터를 못 찾아 단말을 대신 놓았다.");
        return KioskFor(propRoot, task.ToString(), kioskFloor, kioskForward);
    }

    static MonitorScreen ScreenOnSafe(Transform propRoot, int task, Transform monitor, Vector3 viewer)
    {
        try
        {
            var s = PlayProps.ScreenOn(propRoot, monitor, viewer);
            if (s != null) { log.AppendLine($"  {task} 화면: 팀원 모니터 '{monitor.name}' {V(monitor.position)}에 입힘"); return s; }
            warnings.Add($"과제 {task}: ScreenOn이 아무것도 만들지 않았다('{monitor.name}').");
        }
        catch (Exception e) { warnings.Add($"과제 {task}: ScreenOn 예외 - {e.Message}"); }
        return null;
    }

    // 팀원 모니터 찾기. 먼저 이름에 monitor가 든 렌더러, 없으면 "받침 달린 얇은 판" 모양(높이 0.25~0.8, 가로 0.4~0.9, 한 축이 얇음).
    // 바닥 위 0.6~2.2m, near에서 수평 radius 안. 우리 소품(자동 생성 루트 밑)은 뺀다.
    static Transform FindMonitorNear(Vector3 near, float radius, float floorY)
    {
        Renderer best = null;
        float bestD = float.MaxValue;
        bool bestNamed = false;
        foreach (var r in renderers)
        {
            if (r == null || !r.gameObject.activeInHierarchy) continue;
            if (r.transform.root.name == RootName) continue;
            var b = r.bounds;
            if (b.center.y < floorY + 0.6f || b.center.y > floorY + 2.2f) continue;
            float d = Vector2.Distance(new Vector2(b.center.x, b.center.z), new Vector2(near.x, near.z));
            if (d > radius) continue;
            bool named = r.name.IndexOf("monitor", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!named)
            {
                float h = b.size.y, wide = Mathf.Max(b.size.x, b.size.z), thin = Mathf.Min(b.size.x, b.size.z);
                if (!(h >= 0.25f && h <= 0.8f && wide >= 0.4f && wide <= 0.9f && thin <= 0.15f)) continue;
            }
            if ((named && !bestNamed) || (named == bestNamed && d < bestD)) { best = r; bestD = d; bestNamed = named; }
        }
        return best != null ? best.transform : null;
    }

    // 소품(또는 그 위·아래) MonoBehaviour 중 공개 필드 Screen(MonitorScreen을 받을 수 있는 형)을 채운다.
    static bool FillScreenField(Transform from, Transform propRoot, MonitorScreen screen, out string owner)
    {
        owner = null;
        var top = from;
        while (top.parent != null && top.parent != propRoot) top = top.parent;
        foreach (var mb in top.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null) continue;
            var f = mb.GetType().GetField("Screen", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
            if (f == null || !f.FieldType.IsAssignableFrom(typeof(MonitorScreen))) continue;
            f.SetValue(mb, screen);
            EditorUtility.SetDirty(mb);
            owner = mb.GetType().Name;
            return true;
        }
        return false;
    }

    // Task6Lever가 우리 레버로 대신 보이게 만들었으면 WorldLever 위쪽 어딘가에 빈 자식 "HideOriginal"을 둔다.
    static bool HasHideOriginal(Transform lever, Transform propRoot)
    {
        for (var p = lever; p != null && p != propRoot; p = p.parent)
            if (p.Find("HideOriginal") != null) return true;
        return false;
    }

    // 4번 유리문 위 팀원 표지(A/B 글자와 그 판). 4번 대사는 왼쪽/오른쪽이라 어긋나서 사본에서 끈다.
    static void HideT04Signs()
    {
        var t04 = FindByNamePrefix("T04 ");
        if (t04 == null) { warnings.Add("과제 4: T04 루트를 못 찾아 표지를 끄지 못했다."); return; }
        var root = t04.root;
        int off = 0;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t == root) continue;
            bool text = t.GetComponent<TextMesh>() != null || t.GetComponent<UnityEngine.UI.Text>() != null;
            bool plate = t.name.EndsWith("sign plate", StringComparison.OrdinalIgnoreCase);
            if (!(text || plate) || !t.gameObject.activeSelf) continue;
            t.gameObject.SetActive(false);
            off++;
        }
        log.AppendLine($"  4 유리문 표지 {off}개를 껐다({root.name} 밑 글자·표지판).");
        if (off == 0) warnings.Add("과제 4: T04 밑에서 끌 표지(글자)를 찾지 못했다.");
    }

    // 단말을 놓을 자리에 있는 맵 모니터·서버를 끈다.
    static void HideClutterNear(Bounds area, int task)
    {
        foreach (var r in renderers)
        {
            if (r == null || !r.gameObject.activeInHierarchy) continue;
            string n = r.name.ToLowerInvariant();
            if (!(n.Contains("monitor") || n.Contains("server"))) continue;
            if (!area.Intersects(r.bounds)) continue;
            r.gameObject.SetActive(false);
            log.AppendLine($"  과제 {task}: 자리를 비우려고 '{r.name}'을 껐다.");
        }
    }

    // ---------- 찾기 ----------
    static string Norm(string s) => new string((s ?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    // 맵 메시 이름으로 월드 바운딩을 찾는다. 이름이 "부모 / 자식"처럼 들어 있어도 맞춘다. 없으면 fallback(분석 당시 값).
    static Bounds BoundsOr(string name, Bounds fallback, int task = 0)
    {
        string want = Norm(name);
        foreach (var r in renderers)
        {
            if (r == null) continue;
            var t = r.transform;
            if (Norm(t.name) == want || (t.parent != null && Norm(t.parent.name + t.name) == want)) return r.bounds;
        }
        warnings.Add((task > 0 ? "과제 " + task + ": " : "") + $"맵 메시 '{name}'이 없어 분석 당시 좌표를 썼다.");
        return fallback;
    }

    static Transform FindByNamePrefix(string prefix)
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (t.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && t.gameObject.scene.IsValid()) return t;
        return null;
    }

    static Transform FindChild(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    // 프리팹 원본 경로에 pathPart가 들어간 인스턴스 루트 중 near에 가장 가까운 것(maxDist 안).
    // 경로로 못 찾으면 이름에 nameFallback이 들어간 오브젝트로 찾는다.
    static Transform NearestPrefabInstance(string pathPart, Vector3 near, float maxDist, string nameFallback)
    {
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        var byPath = Nearest(all.Where(t => PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)
            && (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) ?? "").IndexOf(pathPart, StringComparison.OrdinalIgnoreCase) >= 0), near, maxDist);
        if (byPath != null || string.IsNullOrEmpty(nameFallback)) return byPath;
        var byName = Nearest(all.Where(t => t.parent == null && t.name.IndexOf(nameFallback, StringComparison.OrdinalIgnoreCase) >= 0), near, maxDist);
        if (byName != null) warnings.Add($"'{pathPart}' 프리팹이 없어 이름에 '{nameFallback}'이 든 '{byName.name}'을 썼다.");
        return byName;
    }

    static Transform Nearest(IEnumerable<Transform> candidates, Vector3 near, float maxDist)
    {
        Transform best = null;
        float bestD = maxDist;
        foreach (var t in candidates)
        {
            float d = Vector3.Distance(t.position, near);
            if (d < bestD) { bestD = d; best = t; }
        }
        return best;
    }

    static string Path(Transform t)
    {
        var parts = new List<string>();
        for (var x = t; x != null; x = x.parent) parts.Add(x.name);
        parts.Reverse();
        return string.Join("/", parts);
    }

    static string V(Vector3 v) => $"({v.x:F2}, {v.y:F2}, {v.z:F2})";
}
