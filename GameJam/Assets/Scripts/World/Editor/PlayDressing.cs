using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Play 씬의 평평한 벽·바닥·천장과 민짜 문을 꾸민다. PlaySceneBuilder가 조명을 놓은 뒤 부른다.
//
// 순서: 팀원 벽 모듈(로비 복도의 Tile_02·Tile_01_Rescaled·Tile_03)을 찾아 벽 쪽 깊이 1.2m까지만 잘라 메시 사본을 만들고,
// 복도·창 너머 방의 평평한 벽에 반복 간격대로 세운다. 모듈이 안 들어가는 자투리 칸에만 우리 얇은 키트 판(Assets/Models/Kit)을 붙인다.
// 그 위에 색 대본(구역별 빛 색, 벽 허리 유도선, 바닥 유도선, 문 앞 경고 줄무늬)과 팀원 소품 복제(포스터·배전함·벤치·휴지통·배관·서버)를 얹는다.
//
// 벽 재는 법: 좌표를 박지 않는다. 1번 지점의 x를 통로 중심선으로 삼아 +z로 1.2m마다 표본을 잡고,
// 아래·위로 레이를 쏴 바닥·천장 높이를, 좌우로 세 높이(0.3, 1.3, 2.6m) 레이를 쏴 벽까지 거리와 법선을 잰다.
// 가운데 레이가 우리 소품(단말 등)에 먼저 맞으면 소품을 뚫고 뒤 벽을 다시 잰다(그 칸은 걸레받이만 두고 비운다).
// 편집 모드에서 물리 레이가 맵 MeshCollider에 안 맞으면 렌더러 바운드(축 정렬 상자)로 같은 레이를 흉내 낸다.
//
// 키트 부품 규칙: 미터, +Y 위, 로컬 +Z가 면에서 나오는 쪽. 원점은 닿는 면. 모델이 없으면 그 부품만 건너뛴다.
public static class PlayDressing
{
    // ---------- 리듬 ----------
    const float Cell = 1.2f;              // 표본·벽판 간격
    const int PilasterEvery = 4;          // 벽판 4장마다 기둥
    static readonly int BlankPerBay = 1;  // 기둥 사이 4칸 중 맨벽으로 둘 칸 수(0이면 안 비움)
    const float BaseboardH = 0.14f;
    const float PanelH = 2.4f;
    const float UpperH = 0.6f;
    const float ConduitY = 2.6f;          // 오른쪽 벽 배관 높이
    const int JunctionEvery = 9;          // 배관 9칸(10.8m)마다 접속함
    const int VentLightEvery = 6;         // 6칸(7.2m)마다 벽등·환기구를 번갈아, 좌우 엇갈림
    const float VentY = 0.4f;
    const float LightY = 2.2f;
    const int FloorStripEvery = 2;        // 2.4m마다 바닥 띠
    const float FloorStripInset = 0.18f;  // 벽에서 띠까지
    const float TrayInset = 0.55f;        // 벽에서 천장 트레이까지
    const float DoorBand = 1.3f;          // 문 앞뒤로 벽 꾸밈을 비우는 거리
    const int Seed = 4117;                // 맨벽 칸 고르는 고정 씨앗
    const float MinWall = 0.8f, MaxWall = 3.6f;
    const float LineY = 1.05f, LineH = 0.08f;   // 벽 허리 유도선
    const float FloorLineOffset = 0.75f;        // 바닥 유도선: 통로 가운데에서 -x 쪽으로
    const float FloorLineW = 0.06f;
    const float ModuleMaxDepth = 1.2f;          // 팀원 모듈을 벽에서 이 깊이까지만 남긴다(천장 가운데 조명과 겹치지 않게)
    const float MinPass = 1.6f;                 // 지켜야 할 통로 폭
    const float SafetyOffset = 1.3f;            // 선로 가운데에서 안전선까지
    // 팀원 소품 복제(포스터·배전함·벤치·휴지통·배관·서버 더미)를 할지. 끄면 모듈·키트·색만 남는다.
    public static bool CloneTeamProps = false; // 12/19 사용자: 팀원 소품은 복제하지 않는다(필요하면 새로 만든다)

    const string KitDir = "Assets/Models/Kit/";
    const string MatDir = "Assets/Art/Play/";
    const string ModuleDir = "Assets/Art/Play/Modules/";
    const string RootName = "심사 (자동 생성)";

    // ---------- 색 대본 ----------
    public static readonly Color CoolWhite = new Color(0xDD / 255f, 0xE6 / 255f, 0xF2 / 255f);
    public static readonly Color Amber = new Color(1f, 0xB3 / 255f, 0x5A / 255f);
    public static readonly Color AlarmRed = new Color(0xE0 / 255f, 0x45 / 255f, 0x2F / 255f);
    public static readonly Color ServerBlue = new Color(0x4F / 255f, 0x7D / 255f, 1f);
    static readonly Color LineOrange = new Color(0xD9 / 255f, 0x82 / 255f, 0x2B / 255f);

    // ---------- PlaySceneBuilder가 넣는 입력 ----------
    // 창 너머 방: 이름, 방 안 한 점, 벽등 색("white"/"blue"/"warm"), 서버 더미를 세울지.
    public static readonly List<(string label, Vector3 seed, string tone, bool servers)> RoomSeeds = new List<(string, Vector3, string, bool)>();
    public static bool HasTrack;
    public static Vector3 TrackPoint, TrackDir;   // 6번 앞 선로 위 한 점과 선로 방향(수평)
    public static void ResetInputs() { RoomSeeds.Clear(); HasTrack = false; }

    // 부품 치수(w, h, d)와 원점 종류. Bottom = 닿는 면 아래 가운데, Center = 닿는 면 가운데.
    enum Origin { Bottom, Center }
    static readonly Dictionary<string, (Vector3 size, Origin origin)> Dims = new Dictionary<string, (Vector3, Origin)>
    {
        { "WallPanel", (new Vector3(1.2f, 2.4f, 0.03f), Origin.Bottom) },
        { "WallPanelUpper", (new Vector3(1.2f, 0.6f, 0.03f), Origin.Bottom) },
        { "Pilaster", (new Vector3(0.16f, 3.0f, 0.10f), Origin.Bottom) },
        { "Baseboard", (new Vector3(1.2f, 0.14f, 0.035f), Origin.Bottom) },
        { "ConduitRun", (new Vector3(2.4f, 0.1f, 0.08f), Origin.Center) },
        { "VentGrille", (new Vector3(0.6f, 0.3f, 0.03f), Origin.Center) },
        { "SignPlate", (new Vector3(0.6f, 0.2f, 0.02f), Origin.Center) },
        { "JunctionBox", (new Vector3(0.24f, 0.32f, 0.09f), Origin.Center) },
        { "WallLight", (new Vector3(0.9f, 0.08f, 0.07f), Origin.Center) },
        { "CeilingTray", (new Vector3(2.4f, 0.3f, 0.1f), Origin.Center) },
        { "FloorStrip", (new Vector3(1.2f, 0.06f, 0.012f), Origin.Center) },
        { "DoorHeader", (new Vector3(2.4f, 0.22f, 0.12f), Origin.Center) },
        { "DoorSkin", (new Vector3(1.0f, 2.2f, 0.02f), Origin.Center) },
        { "DoorWindow", (new Vector3(0.24f, 0.36f, 0.03f), Origin.Center) },
        { "DoorHandle", (new Vector3(0.5f, 0.06f, 0.05f), Origin.Center) },
        { "DoorKick", (new Vector3(1.0f, 0.22f, 0.012f), Origin.Center) },
        { "DoorJamb", (new Vector3(0.12f, 2.4f, 0.08f), Origin.Bottom) },
        { "DoorPanelBox", (new Vector3(0.14f, 0.22f, 0.05f), Origin.Center) },
        { "ThresholdStrip", (new Vector3(1.0f, 0.16f, 0.012f), Origin.Center) },
    };
    static readonly string[] Slots = { "Body", "Trim", "Dark", "Emissive", "Cable", "Glass" };

    // 이 실행의 결과 보고(PlaySceneBuilder가 로그에 붙인다).
    public static string Report { get; private set; } = "";

    static StringBuilder log, assetLog;
    static Dictionary<string, GameObject> kit;
    static Dictionary<string, Material> mats;
    static Dictionary<string, int> placed, skipped, lightStats, cloneStats;
    static Transform rootT, dressRoot;
    static readonly Dictionary<string, Transform> groups = new Dictionary<string, Transform>();
    static bool usePhysics;
    static List<Renderer> mapRenderers;
    // 우리 소품 렌더러. 겹침은 바운드 상자가 아니라 메시(정점·로컬 바운드)로 본다: 대각선으로 놓인 긴 선로의 축 정렬 상자가
    // 방 벽 전체를 덮어 모듈이 하나도 못 섰다(12/19 2판, 선로 방 모듈 0개).
    static List<Renderer> propRends;
    static readonly Dictionary<Mesh, Vector3[]> vertCache = new Dictionary<Mesh, Vector3[]>();
    static bool hasDevRoom;
    static Bounds devRoomBox;       // 개발자 방(팀원 작은 사무실)과 그 창구: 우리 꾸밈을 넣지 않는다
    static Renderer devRoomR, devFacadeR;
    static List<(Vector3 a, Vector3 b)> sightLines;
    static List<float> doorZs;
    static (float min, float max) t04Zone;
    static float blueZoneZ = float.MaxValue;
    static int signCount, lineSegs, lineBreaks, floorLineSegs, floorLineSkips, warnStripes, doorLines, singleRuns, kioskBlank;
    static List<string> entryNotes;
    static float minPass = float.MaxValue;

    // 구간별 집계: 팀원 모듈, 키트 판, 뺀 칸과 이유
    class Sec { public int modules, kit, cells; public readonly Dictionary<string, int> skip = new Dictionary<string, int>(); }
    static Dictionary<string, Sec> secs;
    static Sec S(string name) { if (!secs.TryGetValue(name, out var s)) secs[name] = s = new Sec(); return s; }
    static void SecSkip(string sec, string why) { var s = S(sec); s.skip[why] = s.skip.TryGetValue(why, out int n) ? n + 1 : 1; }

    // 벽 한 칸(복도·방 공통)
    class WallCell
    {
        public Vector3 wp;       // 벽면, 바닥 높이, 칸 가운데
        public Vector3 n, t;     // 벽에서 나오는 쪽, 벽을 따라가는 쪽
        public float floorY, ceilY;
        public int k;            // 칸 번호(맨벽 고르기·리듬)
        public int side;         // 복도: -1/+1, 방: 벽 번호 + 10
        public bool behind;      // 우리 소품 뒤 칸
        public bool module;      // 팀원 모듈이 덮음
        public float depth;      // 벽에서 앞으로 튀어나온 깊이(모듈 아래쪽 기준, 없으면 키트 판 두께)
        public bool blank;       // 키트 판을 비운 칸
        public string section;
        public string tone;      // 벽등 색
    }

    // 팀원 벽 모듈(잘라 낸 메시 사본)
    class Module
    {
        public string name, matNames;
        public Mesh mesh;
        public Material[] mats;
        public Vector3 backL, upL;   // 메시 로컬 공간의 "벽 쪽"과 "위"
        public Vector3 scale;        // 원본의 lossyScale
        public int upAxis;           // 위 방향에 해당하는 로컬 축(0,1,2)
        public float L, H, depthLow, depthAll;
        public int trisKept, trisAll;
    }
    static List<Module> modules;
    static readonly string[] ModuleNames = { "Tile_02", "Tile_01_Rescaled", "Tile_03" };
    static readonly int[] ModulePattern = { 0, 1, 0, 2 };

    // 팀원 소품 원본
    static Renderer srcPoster, srcFusebox, srcBench, srcBin, srcPipe, srcServer, srcExtinguisher;

    static List<(string label, Bounds box, string tone, bool servers, List<WallCell> cells)> rooms;

    // 놓은 부품 수를 돌려준다. 모델이 하나도 없으면 0(로그 한 줄).
    public static int Apply(Transform root)
    {
        log = new StringBuilder();
        assetLog = new StringBuilder();
        placed = new Dictionary<string, int>();
        skipped = new Dictionary<string, int>();
        lightStats = new Dictionary<string, int>();
        cloneStats = new Dictionary<string, int>();
        secs = new Dictionary<string, Sec>();
        entryNotes = new List<string>();
        rooms = new List<(string, Bounds, string, bool, List<WallCell>)>();
        groups.Clear();
        rootT = root;
        moduleBounds.Clear();
        coveRuns.Clear();
        corrLeft = corrRight = null;
        signCount = lineSegs = lineBreaks = floorLineSegs = floorLineSkips = warnStripes = doorLines = singleRuns = kioskBlank = doorLineCuts = 0;
        minPass = float.MaxValue;

        kit = new Dictionary<string, GameObject>();
        foreach (var name in Dims.Keys)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(KitDir + name + ".fbx");
            if (go != null) kit[name] = go;
        }
        var missing = Dims.Keys.Where(k => !kit.ContainsKey(k)).ToList();
        log.AppendLine($"꾸밈: 키트 부품 {kit.Count}종을 읽었다" + (missing.Count > 0 ? ", 없는 것: " + string.Join(", ", missing) : "."));

        try
        {
            Prepare();
            MakeMaterials();
            var old = root.Find("꾸밈");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            dressRoot = new GameObject("꾸밈").transform;
            dressRoot.SetParent(root, false);

            FindModules();
            FindTeamSources();
            // 벽 질감 시험(Kit_WallTest)은 늘어난 갈색 얼룩으로 보여 뺐다(12/19 2판). 그 벽은 맵 원래 재질 그대로.
            DressWalls();
            DressBays();
            DressDoors();
            DressRooms();
            DressCorners();
            DressT04Passage();
            if (CloneTeamProps) DressTeamProps();
            BuildDevRoom();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            log.AppendLine("  꾸밈 중 예외: " + e.Message + " (그때까지 놓은 것은 둔다)");
        }

        foreach (var kv in secs.OrderBy(k => k.Key))
            log.AppendLine($"  구간 '{kv.Key}': 팀원 모듈 {kv.Value.modules}개, 키트 판 {kv.Value.kit}개, 벽 칸 {kv.Value.cells}개, 뺀 칸 {kv.Value.skip.Values.Sum()}개" +
                           (kv.Value.skip.Count > 0 ? " (" + string.Join(", ", kv.Value.skip.OrderByDescending(p => p.Value).Select(p => p.Key + " " + p.Value)) + ")" : ""));
        if (entryNotes.Count > 0) log.AppendLine("  입구 복도 칸별: " + string.Join(" / ", entryNotes));
        log.AppendLine($"  글자: 문 번호판 글자 {signCount}개를 PlaySign(깊이 검사하는 월드 캔버스)으로 만들었다(TextMesh 0개).");
        log.AppendLine($"  유도선: 벽 허리 {lineSegs}칸(끊은 자리 {lineBreaks}곳), 바닥 {floorLineSegs}칸(문 앞뒤 {DoorLineGap}m에서 자른 칸 {doorLineCuts}, 소품·시선에 걸려 뺀 칸 {floorLineSkips}, 푸른 회색 시작 z {blueZoneZ:F1}), 문 앞 경고 줄무늬 {warnStripes}줄, 문 머리 색 띠 {doorLines}개.");
        log.AppendLine($"  한 칸짜리 벽 {singleRuns}곳도 꾸몄다. 단말 뒤 칸 {kioskBlank}개(모듈이 못 서면 키트 판).");
        log.AppendLine($"  좁아진 통로 폭 최솟값: " + (minPass < 100f ? minPass.ToString("F2") + "m" : "(모듈 없음)"));
        log.AppendLine("  꾸밈 빛: " + (lightStats.Count == 0 ? "(없음)" : string.Join(", ", lightStats.OrderBy(p => p.Key).Select(p => p.Key + " " + p.Value))));
        log.AppendLine("  팀원 소품 복제: " + (cloneStats.Count == 0 ? "(없음)" : string.Join(", ", cloneStats.OrderBy(p => p.Key).Select(p => p.Key + " " + p.Value))));
        int total = placed.Values.Sum();
        log.AppendLine($"  키트 부품별: " + (placed.Count == 0 ? "(없음)" : string.Join(", ", placed.OrderBy(p => p.Key).Select(p => p.Key + " " + p.Value))));
        log.AppendLine($"  키트 비운 이유: " + (skipped.Count == 0 ? "(없음)" : string.Join(", ", skipped.OrderBy(p => p.Key).Select(p => p.Key + " " + p.Value))));
        WriteAssetLog();
        log.Insert(0, $"꾸밈 합계 키트 {total}개, 팀원 모듈 {secs.Values.Sum(s => s.modules)}개. ");
        Report = log.ToString().TrimEnd();
        return total + secs.Values.Sum(s => s.modules);
    }

    // ---------- 준비: 레이 방식, 지켜야 할 곳 ----------
    static void Prepare()
    {
        mapRenderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Where(r => r != null && !IsOurs(r.transform)).ToList();

        Physics.SyncTransforms();
        var st1 = Stations().FirstOrDefault(s => s.TaskNumber == 1);
        Vector3 probe = st1 != null ? st1.transform.position : new Vector3(-3.15f, 2.69f, 8.5f);
        usePhysics = Physics.Raycast(probe, Vector3.down, out _, 4f, ~0, QueryTriggerInteraction.Ignore);
        log.AppendLine("  벽 재기: " + (usePhysics ? "물리 레이(맵 MeshCollider)" : "물리 레이가 안 맞아 렌더러 바운드 상자로 대신"));

        // 우리 소품(단말·액자·레버·버튼·문·표시등·세트 등)
        propRends = new List<Renderer>();
        vertCache.Clear();
        var props = rootT.Find("소품");
        if (props != null) propRends.AddRange(props.GetComponentsInChildren<Renderer>(false));

        // 개발자 방: 'Office_Room' 덩어리 메시(관찰실 창 너머 사본 'Observation …'은 뺀다)와 그 창구 파사드 'Office_01…'
        devRoomR = mapRenderers.FirstOrDefault(r => r.name.StartsWith("Office_Room") && !r.name.Contains("Observation"));
        hasDevRoom = devRoomR != null;
        if (hasDevRoom)
        {
            devRoomBox = devRoomR.bounds;
            devFacadeR = mapRenderers.Where(r => r.name.StartsWith("Office_01") && !r.name.Contains("Observation"))
                .OrderBy(r => Vector3.Distance(r.bounds.center, devRoomBox.center)).FirstOrDefault();
            if (devFacadeR != null) devRoomBox.Encapsulate(devFacadeR.bounds);
            devRoomBox.Expand(new Vector3(0.4f, 0f, 0.2f));
            log.AppendLine($"  개발자 방 범위 {V(devRoomBox.min)}~{V(devRoomBox.max)}: 우리 꾸밈을 넣지 않는다.");
        }

        // 과제 시점이 보는 선
        sightLines = new List<(Vector3, Vector3)>();
        foreach (var st in Stations())
        {
            if (st.CameraPoint != null) sightLines.Add((st.CameraPoint.position, ForwardHit(st.CameraPoint)));
            if (st.AfterPoint != null) sightLines.Add((st.AfterPoint.position, ForwardHit(st.AfterPoint)));
            if (st.Screen != null && st.Screen.ViewPoint != null) sightLines.Add((st.Screen.ViewPoint.position, st.Screen.transform.position));
        }

        doorZs = Object.FindObjectsByType<WorldDoor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Select(d => d.transform.position.z).ToList();

        // 4번 유리문 앞 1m에서 5번 액자까지(유리문·액자 벽·두 길 칸막이)는 꾸미지 않는다.
        // 예전에는 유리문 1.3m 앞부터 막아 입구 오른쪽 벽 마지막 칸(z 12.0~13.2)이 빠졌다.
        var st4 = Stations().FirstOrDefault(s => s.TaskNumber == 4);
        var st5 = Stations().FirstOrDefault(s => s.TaskNumber == 5);
        t04Zone = (float.MaxValue, float.MinValue);
        if (st4 != null && st4.CameraPoint != null)
        {
            float doorZ = ForwardHit(st4.CameraPoint).z;
            float endZ = st5 != null ? st5.transform.position.z + 1.0f : doorZ + 4.7f;
            t04Zone = (doorZ - 1.0f, endZ);
            log.AppendLine($"  4번 유리문~5번 구간 z {t04Zone.min:F2}~{t04Zone.max:F2}는 벽을 꾸미지 않는다.");
        }
        var st9 = Stations().FirstOrDefault(s => s.TaskNumber == 9);
        blueZoneZ = st9 != null ? st9.transform.position.z - 3f : float.MaxValue;
        log.AppendLine($"  구역: 입구(호박빛) z < {t04Zone.min:F1}, 5~8번(흰빛) z < {blueZoneZ:F1}, 그 뒤 푸른빛.");
        // 8번 A/B 문 구역: 좌우가 완전히 대칭이어야 한다. 시점 1m 앞에서 두 문 평면 1m 뒤까지.
        var st8 = Stations().FirstOrDefault(s => s.TaskNumber == 8);
        zone8 = (float.MaxValue, float.MinValue);
        if (st8 != null && st8.CameraPoint != null)
        {
            zone8 = (st8.CameraPoint.position.z - 1f, ForwardHit(st8.CameraPoint).z + 1f);
            log.AppendLine($"  8번 대칭 구역 z {zone8.min:F2}~{zone8.max:F2}: 모듈·모서리 마감을 넣지 않고 키트 판만 좌우 같은 규칙으로.");
        }
    }

    static (float min, float max) zone8 = (float.MaxValue, float.MinValue);
    static bool InZone8(float z) => z >= zone8.min && z <= zone8.max;

    static IEnumerable<TaskStation> Stations() => rootT.GetComponentsInChildren<TaskStation>(true);

    static Vector3 ForwardHit(Transform t)
    {
        var h = Cast(t.position, t.forward, 15f);
        return h.ok ? h.point : t.position + t.forward * 4f;
    }

    static bool IsOurs(Transform t) => t != null && t.root.name == RootName;

    enum Zone { Entry, Mid, Blue }
    static Zone ZoneAt(float z) => z < t04Zone.min ? Zone.Entry : z < blueZoneZ ? Zone.Mid : Zone.Blue;
    static string SectionAt(float z) { var zn = ZoneAt(z); return zn == Zone.Entry ? "입구 복도" : zn == Zone.Mid ? "5~8번 복도" : "9번 이후 복도"; }
    static string ToneAt(float z) { var zn = ZoneAt(z); return zn == Zone.Entry ? "warm" : zn == Zone.Mid ? "white" : "blue"; }

    // ---------- 레이(물리 또는 바운드 대신) ----------
    struct Hit { public bool ok; public Vector3 point, normal; public float distance; public Transform t; public string name, mat; public bool ours; }

    // throughOurs: 우리 것(소품·모듈 콜라이더)을 뚫고 그 뒤 첫 팀원 면을 찾는다.
    static Hit Cast(Vector3 origin, Vector3 dir, float max, bool throughOurs = false)
    {
        var h = new Hit();
        dir.Normalize();
        if (usePhysics)
        {
            RaycastHit best = default;
            bool any = false;
            if (!throughOurs) any = Physics.Raycast(origin, dir, out best, max, ~0, QueryTriggerInteraction.Ignore);
            else
                foreach (var x in Physics.RaycastAll(origin, dir, max, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (IsOurs(x.collider.transform)) continue;
                    if (!any || x.distance < best.distance) { best = x; any = true; }
                }
            if (!any) return h;
            h.ok = true; h.point = best.point; h.normal = best.normal; h.distance = best.distance; h.t = best.collider.transform;
            var r = best.collider.GetComponent<Renderer>();
            h.mat = r != null && r.sharedMaterial != null ? r.sharedMaterial.name : "";
        }
        else
        {
            var ray = new Ray(origin, dir);
            float bestD = max;
            Renderer bestR = null;
            foreach (var r in mapRenderers)
            {
                var b = r.bounds;
                if (b.Contains(origin)) continue;
                if (b.IntersectRay(ray, out float d) && d > 0.01f && d < bestD) { bestD = d; bestR = r; }
            }
            if (bestR == null) return h;
            h.ok = true; h.distance = bestD; h.point = origin + dir * bestD; h.t = bestR.transform;
            var a = new Vector3(Mathf.Abs(dir.x), Mathf.Abs(dir.y), Mathf.Abs(dir.z));
            h.normal = a.x >= a.y && a.x >= a.z ? new Vector3(-Mathf.Sign(dir.x), 0, 0)
                     : a.y >= a.z ? new Vector3(0, -Mathf.Sign(dir.y), 0) : new Vector3(0, 0, -Mathf.Sign(dir.z));
            h.mat = bestR.sharedMaterial != null ? bestR.sharedMaterial.name : "";
        }
        h.name = h.t.name;
        h.ours = IsOurs(h.t);
        return h;
    }

    static bool NotWall(Hit h)
    {
        string n = (h.name + " " + h.mat).ToLowerInvariant();
        foreach (var w in new[] { "glass", "pane", "window", "door", "leaf", "facade", "hatch", "monitor", "frontage" })
            if (n.Contains(w)) return true;
        return false;
    }

    // ================= 팀원 벽 모듈 =================
    // 로비 복도(z < 0)의 벽 모듈을 찾아, 벽에서 ModuleMaxDepth 안의 삼각형만 남긴 메시 사본을 Assets/Art/Play/Modules/에 저장한다.
    // 모듈은 한 메시 안에 벽 한쪽과 천장 갈빗대가 들어 있다(정점 분포로 확인: 아래쪽 정점은 한쪽 x 끝에 몰려 있다).
    static void FindModules()
    {
        modules = new List<Module>();
        assetLog.AppendLine("## 팀원 벽 모듈(로비 복도)");
        assetLog.AppendLine("이름\t길이L\t높이H\t아래깊이\t전체깊이(자른 뒤)\t삼각형(남김/전체)\t재질\t원본 위치");
        foreach (var baseName in ModuleNames)
        {
            var r = mapRenderers.FirstOrDefault(x => x is MeshRenderer && (x.name == baseName || x.name.StartsWith(baseName + "_") || x.name.StartsWith(baseName + " "))
                                                     && !x.name.Contains("Cap") && x.GetComponent<MeshFilter>() != null && x.GetComponent<MeshFilter>().sharedMesh != null);
            if (r == null) { assetLog.AppendLine(baseName + "\t(씬에 없음)"); continue; }
            try
            {
                var m = BuildModule(baseName, r);
                if (m == null) { assetLog.AppendLine(baseName + "\t(정점 분포로 벽 쪽을 못 정함)"); continue; }
                modules.Add(m);
                assetLog.AppendLine($"{m.name}\t{m.L:F2}\t{m.H:F2}\t{m.depthLow:F2}\t{m.depthAll:F2}\t{m.trisKept}/{m.trisAll}\t{m.matNames}\t{r.name} {V(r.bounds.center)}");
            }
            catch (Exception e) { assetLog.AppendLine(baseName + "\t예외 " + e.Message); }
        }
        log.AppendLine($"  팀원 벽 모듈 {modules.Count}종: " + (modules.Count == 0 ? "(없음, 키트 판만 쓴다)" :
            string.Join(", ", modules.Select(m => $"{m.name}(길이 {m.L:F2}, 높이 {m.H:F2}, 아래 깊이 {m.depthLow:F2})"))));
    }

    static Module BuildModule(string baseName, Renderer r)
    {
        var mf = r.GetComponent<MeshFilter>();
        var src = mf.sharedMesh;
        var tr = r.transform;
        var lw = tr.localToWorldMatrix;
        var verts = src.vertices;
        var w = new Vector3[verts.Length];
        for (int i = 0; i < verts.Length; i++) w[i] = lw.MultiplyPoint3x4(verts[i]);
        float yMin = w.Min(v => v.y), yMax = w.Max(v => v.y);
        var lower = w.Where(v => v.y < yMin + 2.2f).ToList();
        if (lower.Count < 8) return null;
        var b = r.bounds;
        float mx = lower.Average(v => v.x), mz = lower.Average(v => v.z);
        float offX = Mathf.Abs(mx - b.center.x) / Mathf.Max(0.01f, b.extents.x);
        float offZ = Mathf.Abs(mz - b.center.z) / Mathf.Max(0.01f, b.extents.z);
        Vector3 back = offX >= offZ ? new Vector3(Mathf.Sign(mx - b.center.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(mz - b.center.z));
        if (Mathf.Max(offX, offZ) < 0.15f) return null; // 아래쪽이 한쪽에 몰려 있지 않다
        Vector3 along = Vector3.Cross(Vector3.up, back);
        float pB = w.Max(v => Vector3.Dot(v, back));

        var mesh = Object.Instantiate(src);
        mesh.name = baseName + "_wall";
        int kept = 0, all = 0;
        for (int s = 0; s < src.subMeshCount; s++)
        {
            var tris = src.GetTriangles(s);
            var keep = new List<int>(tris.Length);
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                all++;
                bool ok = true;
                for (int j = 0; j < 3; j++) if (pB - Vector3.Dot(w[tris[i + j]], back) > ModuleMaxDepth) { ok = false; break; }
                if (!ok) continue;
                keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]);
                kept++;
            }
            mesh.SetTriangles(keep, s);
        }
        mesh.RecalculateBounds();
        var used = new HashSet<int>();
        for (int s = 0; s < mesh.subMeshCount; s++) foreach (int i in mesh.GetTriangles(s)) used.Add(i);
        var usedW = used.Select(i => w[i]).ToList();
        if (usedW.Count == 0) return null;

        if (!AssetDatabase.IsValidFolder("Assets/Art/Play/Modules")) AssetDatabase.CreateFolder("Assets/Art/Play", "Modules");
        string path = ModuleDir + mesh.name + ".asset";
        if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);

        var m = new Module
        {
            name = baseName,
            mesh = mesh,
            mats = r.sharedMaterials,
            matNames = string.Join(",", r.sharedMaterials.Select(x => x != null ? x.name : "-")),
            backL = tr.InverseTransformDirection(back).normalized,
            upL = tr.InverseTransformDirection(Vector3.up).normalized,
            scale = tr.lossyScale,
            H = yMax - yMin,
            L = usedW.Max(v => Vector3.Dot(v, along)) - usedW.Min(v => Vector3.Dot(v, along)),
            depthAll = usedW.Max(v => pB - Vector3.Dot(v, back)),
            depthLow = usedW.Where(v => v.y < yMin + 2.2f).Select(v => pB - Vector3.Dot(v, back)).DefaultIfEmpty(0.3f).Max(),
            trisKept = kept,
            trisAll = all,
        };
        var u = m.upL;
        m.upAxis = Mathf.Abs(u.x) >= Mathf.Abs(u.y) && Mathf.Abs(u.x) >= Mathf.Abs(u.z) ? 0 : Mathf.Abs(u.y) >= Mathf.Abs(u.z) ? 1 : 2;
        return m;
    }

    // 벽 한 줄(이어진 칸들)에 모듈을 길이대로 세운다. 모듈이 덮은 칸은 module = true.
    static void LayModules(List<WallCell> run, float passWidth)
    {
        if (modules == null || modules.Count == 0 || run.Count == 0) return;
        var c0 = run[0];
        Vector3 t = c0.t, n = c0.n;
        Vector3 start = c0.wp - t * (Cell / 2f);
        float length = run.Count * Cell;
        float pos = 0f;
        int pi = 0, placedHere = 0;
        while (pos < length - 0.5f)
        {
            Module chosen = null;
            GameObject made = null;
            string lastWhy = null;
            for (int tryI = 0; tryI < modules.Count && made == null; tryI++)
            {
                var m = modules[ModulePattern[(pi + tryI) % ModulePattern.Length] % modules.Count];
                if (pos + m.L > length + 0.05f) { lastWhy = "자리 모자람"; continue; }
                // 통로 폭: 복도는 양쪽에 모듈이 설 수 있으니 폭 - 2 x 깊이가 1.6m 이상
                if (passWidth > 0f && passWidth - 2f * m.depthLow < MinPass) { lastWhy = "통로 폭 1.6m 미만"; continue; }
                float centerAlong = pos + m.L / 2f;
                // 가운데 칸의 바닥·천장
                int ci = Mathf.Clamp(Mathf.FloorToInt(centerAlong / Cell), 0, run.Count - 1);
                var cc = run[ci];
                Vector3 p = new Vector3(start.x, cc.floorY, start.z) + t * centerAlong;
                p += n * (Vector3.Dot(cc.wp - p, n)); // 벽면으로
                made = PlaceModule(m, p, n, t, cc.floorY, cc.ceilY, c0.section, out lastWhy);
                if (made != null)
                {
                    chosen = m;
                    pi += tryI + 1;
                }
            }
            if (made == null)
            {
                SecSkip(c0.section, "모듈 못 세움(" + (lastWhy ?? "?") + ")");
                pos += Cell;
                continue;
            }
            float a = pos, bEnd = pos + chosen.L;
            foreach (var c in run)
            {
                float cs = Vector3.Dot(c.wp - start, t) - Cell / 2f, ce = cs + Cell;
                if (ce > a + 0.05f && cs < bEnd - 0.05f) { c.module = true; c.depth = chosen.depthLow; }
            }
            if (passWidth > 0f) minPass = Mathf.Min(minPass, passWidth - 2f * chosen.depthLow);
            placedHere++;
            // 빛나는 모듈 칸 두 개에 하나씩 실제 빛(약한 점광원)을 둔다.
            if (placedHere % 2 == 1)
            {
                var mid = start + t * (a + chosen.L / 2f);
                var lp = new Vector3(mid.x, run[0].floorY + 2.3f, mid.z) + n * (Vector3.Dot(run[0].wp - mid, n) + chosen.depthLow + 0.25f);
                ZoneLight("모듈 빛", lp, c0.tone, 0.6f, 2.8f, c0.section);
            }
            pos = bEnd;
        }
    }

    static GameObject PlaceModule(Module m, Vector3 wallPoint, Vector3 n, Vector3 t, float floorY, float ceilY, string section, out string why)
    {
        why = null;
        float h = ceilY - floorY - 0.02f;
        float sy = 1f;
        if (h < m.H) { sy = h / m.H; if (sy < 0.85f) { why = "천장이 낮음"; return null; } }
        var go = new GameObject(m.name + " 모듈");
        go.transform.SetParent(Group("팀원 모듈/" + section), false);
        go.AddComponent<MeshFilter>().sharedMesh = m.mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = m.mats;
        mr.shadowCastingMode = ShadowCastingMode.On;
        // 메시 로컬의 "벽 쪽"이 -n(벽), "위"가 위를 보게
        var R = Quaternion.LookRotation(-n, Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(m.backL, m.upL));
        var sc = m.scale;
        if (m.upAxis == 0) sc.x *= sy; else if (m.upAxis == 1) sc.y *= sy; else sc.z *= sy;
        go.transform.SetPositionAndRotation(wallPoint, R);
        go.transform.localScale = sc;
        var b = mr.bounds;
        float backNow = Vector3.Dot(b.center, -n) + Ext(b, n);
        float wallPlane = Vector3.Dot(wallPoint, -n);
        Vector3 shift = -n * (wallPlane - backNow) + Vector3.up * (floorY - b.min.y) + t * Vector3.Dot(wallPoint - b.center, t);
        go.transform.position += shift;
        b = mr.bounds;

        // 모듈의 실제 부피: 아래(바닥~2.2m)는 아래쪽 돌출 깊이, 위(2.2m~천장)는 자른 뒤 전체 깊이. 우리 소품 메시와 겹치는지 본다.
        // 소품이 벽에서 그 깊이보다 떨어져 있으면 그 뒤에 선다.
        var low = new Bounds(wallPoint + t * (m.L / 2f), Vector3.zero);
        low.Encapsulate(wallPoint - t * (m.L / 2f) + n * m.depthLow + Vector3.up * 2.2f);
        var high = new Bounds(wallPoint + t * (m.L / 2f) + Vector3.up * 2.2f, Vector3.zero);
        high.Encapsulate(wallPoint - t * (m.L / 2f) + n * m.depthAll + Vector3.up * (m.H * sy));
        string blocked = Blocked(low, 0.05f) ?? Blocked(high, 0.05f);
        if (blocked == null)
        {
            var full = b; full.Expand(-0.05f);
            foreach (var (a, e) in sightLines)
            {
                var d = e - a; float len = d.magnitude;
                if (len > 0.01f && full.IntersectRay(new Ray(a, d / len), out float tt) && tt < len) { blocked = "과제 시선"; break; }
            }
        }
        if (blocked == null && wallPoint.x > -6f && Mathf.Abs(t.z) > 0.5f && doorZs.Any(dz => Mathf.Abs(dz - wallPoint.z) < m.L / 2f + 0.6f)) blocked = "문 둘레";
        if (blocked == null && wallPoint.x > -6f && Mathf.Abs(t.z) > 0.5f && wallPoint.z + m.L / 2f > zone8.min && wallPoint.z - m.L / 2f < zone8.max) blocked = "8번 대칭 구역";
        if (blocked != null) { Object.DestroyImmediate(go); why = blocked; return null; }

        go.isStatic = true;
        // 콜라이더: 벽과 같은 면에 얇은 상자 하나(돌출부 깊이까지). 플레이어가 갈빗대에 걸리지 않게.
        var col = new GameObject(m.name + " 콜라이더");
        col.transform.SetParent(go.transform.parent, false);
        float colH = Mathf.Min(h, m.H * sy);
        col.transform.SetPositionAndRotation(wallPoint + n * (m.depthLow / 2f) + Vector3.up * (colH / 2f), Quaternion.LookRotation(n, Vector3.up));
        var bc = col.AddComponent<BoxCollider>();
        bc.size = new Vector3(m.L, colH, m.depthLow);
        col.isStatic = true;
        S(section).modules++;
        moduleBounds.Add(b);
        return go;
    }

    static float Ext(Bounds b, Vector3 n) => Mathf.Abs(n.x) * b.extents.x + Mathf.Abs(n.y) * b.extents.y + Mathf.Abs(n.z) * b.extents.z;

    // ================= 복도 벽 =================
    struct Sample { public bool ok; public float d; public float floorY, ceilY; public int k; public bool behind; }

    static void DressWalls()
    {
        var st1 = Stations().FirstOrDefault(s => s.TaskNumber == 1);
        if (st1 == null) { log.AppendLine("  1번 지점이 없어 벽 꾸밈을 건너뛴다."); return; }
        float x0 = st1.transform.position.x;
        float floorGuess = st1.transform.position.y - 1.2f;
        int kStart = Mathf.CeilToInt((st1.transform.position.z - 3.0f) / Cell);

        var left = new List<Sample>();
        var right = new List<Sample>();
        var floorCells = new List<(int k, float floorY)>();
        int misses = 0;
        for (int k = kStart; k < kStart + 400 && misses < 3; k++)
        {
            float z = (k + 0.5f) * Cell;
            var down = Cast(new Vector3(x0, floorGuess + 1.6f, z), Vector3.down, 3.5f, true);
            if (!down.ok || down.normal.y < 0.9f) { misses++; continue; }
            misses = 0;
            float floorY = down.point.y;
            floorGuess = floorY;
            var up = Cast(new Vector3(x0, floorY + 1.5f, z), Vector3.up, 4f, true);
            float ceilY = up.ok ? up.point.y : floorY + 3.3f;

            bool inT04 = z >= t04Zone.min && z <= t04Zone.max;
            bool nearDoor = doorZs.Any(dz => Mathf.Abs(dz - z) < DoorBand);
            if (!inT04) floorCells.Add((k, floorY));
            foreach (int s in new[] { -1, 1 })
            {
                var smp = new Sample { k = k, floorY = floorY, ceilY = ceilY };
                if (inT04) Skip("T04~5번 구간");
                else if (nearDoor) CellSkip(SectionAt(z), "문 앞 1.3m", s, z);
                else smp = Measure(x0, z, s, floorY, ceilY, k);
                (s < 0 ? left : right).Add(smp);
            }
        }

        // 칸마다 복도 폭(양쪽 다 쟀을 때)
        var width = new Dictionary<int, float>();
        for (int i = 0; i < Mathf.Min(left.Count, right.Count); i++)
            if (left[i].ok && right[i].ok) width[left[i].k] = left[i].d + right[i].d;

        int runs = 0;
        float length = 0f;
        var allCells = new List<WallCell>();
        foreach (int s in new[] { -1, 1 })
        {
            var list = s < 0 ? left : right;
            int i = 0, sideRuns = 0;
            while (i < list.Count)
            {
                if (!list[i].ok) { i++; continue; }
                int j = i;
                while (j + 1 < list.Count && list[j + 1].ok && list[j + 1].k == list[j].k + 1 && Mathf.Abs(list[j + 1].d - list[j].d) < 0.06f) j++;
                runs++; sideRuns++;
                if (j == i) singleRuns++;
                length += (j - i + 1) * Cell;
                var run = new List<WallCell>();
                for (int c = i; c <= j; c++)
                {
                    var smp = list[c];
                    float z = (smp.k + 0.5f) * Cell;
                    run.Add(new WallCell
                    {
                        wp = new Vector3(x0 + s * smp.d, smp.floorY, z), n = new Vector3(-s, 0, 0), t = Vector3.forward,
                        floorY = smp.floorY, ceilY = smp.ceilY, k = smp.k, side = s, behind = smp.behind,
                        section = SectionAt(z), tone = ToneAt(z), depth = 0.03f,
                    });
                }
                // 단말 뒤 칸도 끊지 않는다: 모듈이 단말과 실제로 겹치는지는 PlaceModule이 부피로 본다. 못 서면 그 칸은 키트 판.
                {
                    float pw = run.Select(c => width.TryGetValue(c.k, out float wv) ? wv : 4.3f).Min();
                    LayModules(run, pw);
                }
                for (int c = 0; c < run.Count; c++) DressCell(run[c], c + 1 < run.Count);
                allCells.AddRange(run);
                coveRuns.Add(run);
                i = j + 1;
            }
            lineBreaks += Mathf.Max(0, sideRuns - 1);
        }
        log.AppendLine($"  벽 구간 {runs}개, 합계 {length:F1}m (통로 중심 x {x0:F2}, 표본 {left.Count}칸).");
        corridorCells = allCells;
        corrX0 = x0; corrLeft = left; corrRight = right;
        FloorLines(x0, floorCells);
    }

    static List<WallCell> corridorCells = new List<WallCell>();

    static IEnumerable<List<WallCell>> SplitAt(List<WallCell> run, Func<WallCell, bool> cut)
    {
        var cur = new List<WallCell>();
        foreach (var c in run)
        {
            if (cut(c)) { if (cur.Count > 0) yield return cur; cur = new List<WallCell>(); continue; }
            cur.Add(c);
        }
        if (cur.Count > 0) yield return cur;
    }

    static Sample Measure(float x0, float z, int s, float floorY, float ceilY, int k)
    {
        var smp = new Sample { k = k, floorY = floorY, ceilY = ceilY };
        var dir = new Vector3(s, 0, 0);
        var o = new Vector3(x0, floorY + 1.3f, z);
        var mid = Cast(o, dir, MaxWall + 0.5f);
        if (mid.ok && mid.ours)
        {
            smp.behind = true;
            CellNote(s, z, "가운데 레이가 우리 소품(" + mid.name + ")에 먼저 맞음→뒤 벽 다시 잼");
            mid = Cast(o, dir, MaxWall + 0.5f, true);
        }
        string sec = SectionAt(z);
        string why = null;
        if (!mid.ok) why = "벽 없음(3.6m 안에서 안 맞음)";
        else if (NotWall(mid)) why = "문·창·유리";
        else if (mid.normal.x * s > -0.95f) why = "법선 튐";
        else if (mid.distance < MinWall || mid.distance > MaxWall) why = $"벽 거리 범위 밖";
        else
        {
            var low = Cast(new Vector3(x0, floorY + 0.3f, z), dir, MaxWall + 0.5f, smp.behind);
            var high = Cast(new Vector3(x0, floorY + Mathf.Min(2.6f, ceilY - floorY - 0.3f), z), dir, MaxWall + 0.5f, smp.behind);
            if (!low.ok || !high.ok || Mathf.Abs(low.distance - mid.distance) > 0.05f || Mathf.Abs(high.distance - mid.distance) > 0.05f)
                why = "세 높이가 다른 면(구멍·창구)";
        }
        if (why != null) { CellSkip(sec, why, s, z); smp.behind = false; return smp; }
        smp.ok = true;
        smp.d = mid.distance;
        S(sec).cells++;
        return smp;
    }

    static void CellSkip(string sec, string why, int s, float z)
    {
        SecSkip(sec, why);
        if (sec == "입구 복도") CellNote(s, z, why);
    }

    static void CellNote(int s, float z, string what)
    {
        if (z < (t04Zone.min < float.MaxValue ? t04Zone.min + 1f : 20f))
            entryNotes.Add($"{(s < 0 ? "-x" : "+x")} z{z:F1} {what}");
    }

    // 복도 칸 하나: 모듈이 덮었으면 건너뛰고, 아니면 키트 판(두 톤)·허리 유도선·벽등·환기구·트레이.
    static void DressCell(WallCell c, bool hasNext)
    {
        var n = c.n;
        var rot = Quaternion.LookRotation(n, Vector3.up);
        var wp = c.wp;
        float z = wp.z;
        float wallH = c.ceilY - c.floorY;
        int s = c.side;
        var sec = S(c.section);

        if (c.module) return; // 팀원 모듈이 있는 칸: 키트 판·유도선·벽등 모두 뺀다(겹치면 지저분하다)

        Put("Baseboard", "걸레받이", wp, rot, Vector3.one, true);
        if (c.behind) { kioskBlank++; NoteEntry(wp, "단말 뒤 칸(키트 판)"); }
        bool sym = InZone8(z);   // 8번 대칭 구역: 맨벽 칸·배관·트레이·벽등·환기구 없이 좌우 같은 판만
        c.blank = !c.behind && !sym && IsBlank(c.k, s);
        bool panel = false;
        if (!c.blank)
        {
            panel = Put("WallPanel", "벽판", wp + Vector3.up * BaseboardH, rot, Vector3.one, true) != null;
            if (panel) sec.kit++;
            if (wallH >= BaseboardH + PanelH + UpperH + 0.07f)
                Recolor(Put("WallPanelUpper", "벽판", wp + Vector3.up * (BaseboardH + PanelH + 0.02f), rot, Vector3.one, true), "Body", mats["Upper"]);
        }
        if (Mod(c.k, PilasterEvery) == 0)
            Put("Pilaster", "기둥", wp - c.t * (Cell / 2f), rot, new Vector3(1f, Mathf.Max(0.5f, wallH / 3.0f), 1f), true);

        // 벽 허리 유도선(구역 색). 벽판 면 위에, 맨벽 칸이면 벽면 위에.
        var lineGo = Put("FloorStrip", "유도선/벽", wp + n * (panel ? 0.033f : 0.004f) + Vector3.up * LineY, rot, new Vector3(1f, LineH / 0.06f, 1f), true);
        if (lineGo != null) { RecolorAll(lineGo, LineMat(z)); lineSegs++; }
        else lineBreaks++;

        if (s > 0 && !sym)
        {
            if (Mod(c.k, 2) == 0 && hasNext)
                Put("ConduitRun", "배관", wp + Vector3.up * ConduitY + c.t * (Cell / 2f), rot, Vector3.one, true);
            if (Mod(c.k, JunctionEvery) == JunctionEvery / 2)
                Put("JunctionBox", "배관", wp + Vector3.up * (ConduitY - 0.3f), rot, Vector3.one, true);
        }

        // 벽등·환기구: 왼쪽은 0칸에 벽등·3칸에 환기구, 오른쪽은 반대(좌우 엇갈림)
        int phase = Mod(c.k, VentLightEvery);
        bool light = !sym && (s < 0 ? phase == 0 : phase == VentLightEvery / 2);
        bool vent = !sym && (s < 0 ? phase == VentLightEvery / 2 : phase == 0);
        if (light)
        {
            var wl = Put("WallLight", "벽등", wp + Vector3.up * LightY, rot, Vector3.one, true);
            if (wl != null)
            {
                Recolor(wl, "Emissive", EmissiveFor(c.tone));
                // 발광은 0.5로 낮추고 밝기는 실제 빛으로 낸다: 입구 호박빛, 5~8번 흰빛, 9번 이후 푸른빛.
                ZoneLight("벽등 빛", wp + n * 0.3f + Vector3.up * (LightY - 0.1f), c.tone, c.tone == "white" ? 0.7f : c.tone == "warm" ? 0.8f : 0.9f, 2.8f, c.section);
            }
        }
        if (vent) Put("VentGrille", "환기구", wp + Vector3.up * VentY, rot, Vector3.one, true);

        if (Mod(c.k, FloorStripEvery) == 0)
            Put("FloorStrip", "바닥 띠", new Vector3(wp.x + n.x * FloorStripInset, c.floorY + 0.001f, z),
                Quaternion.LookRotation(Vector3.up, Vector3.right), Vector3.one, true);

        if (s > 0 && !sym && Mod(c.k, 2) == 0 && hasNext) CeilingTray(wp, n, c.t, c.floorY, c.ceilY);
    }

    static void CeilingTray(Vector3 wp, Vector3 n, Vector3 t, float floorY, float ceilY)
    {
        var p = new Vector3(wp.x, ceilY, wp.z) + n * TrayInset + t * (Cell / 2f);
        // 천장 조명기구와 겹치면 비운다: 위로 쏜 레이가 천장보다 먼저 맞거나 조명 이름의 렌더러와 겹치면.
        var up = Cast(new Vector3(p.x, floorY + 1.5f, p.z), Vector3.up, 4f, true);
        var area = new Bounds(p + Vector3.down * 0.05f, Vector3.zero);
        area.Encapsulate(p + t * 1.25f + n * 0.25f + Vector3.down * 0.3f);
        area.Encapsulate(p - t * 1.25f - n * 0.25f);
        if (up.ok && up.point.y < ceilY - 0.05f) Skip("천장 조명기구");
        else if (NearFixture(area)) Skip("천장 조명기구");
        else Put("CeilingTray", "천장 트레이", p, Quaternion.LookRotation(Vector3.down, Vector3.Cross(Vector3.down, t)), Vector3.one, true);
    }

    // 바닥 유도선: 통로 가운데에서 -x로 0.75m, 폭 6cm. 문 평면 앞뒤 0.6m에서 끊는다(문 밑으로 지나가지 않게).
    // 칸(1.2m) 안에서 문 둘레를 잘라 내고 남은 가장 긴 토막만 깐다. 9번 앞 3m부터는 푸른 회색.
    const float DoorLineGap = 0.6f;
    static void FloorLines(float x0, List<(int k, float floorY)> cells)
    {
        foreach (var (k, floorY) in cells)
        {
            float z = (k + 0.5f) * Cell;
            float a = z - Cell / 2f, b = z + Cell / 2f;
            foreach (float dz in doorZs)
            {
                float fa = dz - DoorLineGap, fb = dz + DoorLineGap;
                if (fb <= a || fa >= b) continue;
                // 잘라 낸 뒤 긴 쪽만 남긴다
                if (fa - a >= b - fb) b = Mathf.Min(b, fa); else a = Mathf.Max(a, fb);
            }
            if (b - a < 0.2f) { if (b - a < Cell) doorLineCuts++; continue; }
            if (b - a < Cell - 0.01f) doorLineCuts++;
            float zc = (a + b) / 2f;
            var go = Put("FloorStrip", "유도선/바닥", new Vector3(x0 - FloorLineOffset, floorY + 0.002f, zc),
                Quaternion.LookRotation(Vector3.up, Vector3.right), new Vector3((b - a) / Cell, FloorLineW / 0.06f, 1f), true);
            if (go == null) { floorLineSkips++; continue; }
            RecolorAll(go, LineMat(zc));
            floorLineSegs++;
        }
    }
    static int doorLineCuts;

    static Material LineMat(float z) => ZoneAt(z) == Zone.Blue ? mats["LineBlue"] : mats["Line"];
    static Material EmissiveFor(string tone) => tone == "warm" ? mats["EmissiveWarm"] : tone == "blue" ? mats["EmissiveBlue"] : mats["Emissive"];
    static Color ToneColor(string tone) => tone == "warm" ? Amber : tone == "blue" ? ServerBlue : CoolWhite;

    static void ZoneLight(string what, Vector3 pos, string tone, float intensity, float range, string section)
    {
        var go = new GameObject(what);
        go.transform.SetParent(Group("빛/" + section), false);
        go.transform.position = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = ToneColor(tone);
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        string key = $"{section} {(tone == "warm" ? "호박" : tone == "blue" ? "푸른" : "흰")} {what} {intensity}";
        lightStats[key] = lightStats.TryGetValue(key, out int c) ? c + 1 : 1;
    }

    static bool NearFixture(Bounds area)
    {
        foreach (var r in mapRenderers)
        {
            string n = r.name.ToLowerInvariant();
            if (!(n.Contains("light") || n.Contains("fixture") || n.Contains("practical") || n.Contains("luminaire") || n.Contains("diffuser") || n.Contains("strip"))) continue;
            if (area.Intersects(r.bounds)) return true;
        }
        return false;
    }

    // 기둥 사이 4칸 중 한 칸을 맨벽으로(씨앗 고정).
    static bool IsBlank(int k, int s)
    {
        if (BlankPerBay <= 0) return false;
        int bay = Mathf.FloorToInt((float)k / PilasterEvery);
        int h = (bay * 73856093) ^ (s * 19349663) ^ Seed;
        int pick = Mod(h, PilasterEvery);
        return Mod(k, PilasterEvery) == pick;
    }

    static int Mod(int a, int m) => ((a % m) + m) % m;

    // 창구 베이(관찰실 쪽 움푹한 공간)의 좌우 벽. 베이 바닥 메시("… continuous floor")를 찾아 그 가운데 줄에서 ±z로 레이를 쏜다.
    // 파사드(창) 쪽 0.6m와 베이 입구 쪽 0.3m는 비운다. 4번~5번 구간(막힌 Control 01 베이)은 뺀다.
    // 레이는 우리 소품(창구 선반·인터폰)을 뚫고 벽을 잰다(예전에는 소품에 맞아 "베이 벽 아님"으로 빠졌다). 겹침은 놓을 때 메시로 본다.
    // 이어진 칸에는 팀원 모듈을, 나머지는 키트 판을 세운다.
    static void DressBays()
    {
        int bays = 0, cells = 0;
        const string sec = "창구 베이";
        foreach (var r in mapRenderers)
        {
            if (r == null || !r.name.EndsWith("continuous floor", StringComparison.OrdinalIgnoreCase)) continue;
            var b = r.bounds;
            if (b.center.z >= t04Zone.min && b.center.z <= t04Zone.max) continue;
            if (hasDevRoom && devRoomBox.Intersects(b)) continue;
            float floorY = b.max.y;
            float zc = b.center.z;
            bays++;
            var fx = Cast(new Vector3(b.max.x - 0.5f, floorY + 1.3f, zc), Vector3.left, b.size.x + 1f, true);
            float xFacade = fx.ok ? fx.point.x : b.min.x;
            float x0 = xFacade + 0.6f, x1 = b.max.x - 0.3f;
            var up = Cast(new Vector3((x0 + x1) / 2f, floorY + 1.5f, zc), Vector3.up, 4f, true);
            float ceilY = up.ok ? up.point.y : floorY + 3.3f;
            foreach (int s in new[] { -1, 1 })
            {
                var dir = new Vector3(0, 0, s);
                var list = new List<WallCell>();
                int k = 0;
                for (float x = x0 + Cell / 2f; x <= x1 - Cell / 2f + 0.01f; x += Cell, k++)
                {
                    var mid = Cast(new Vector3(x, floorY + 1.3f, zc), dir, b.size.z, true);
                    var low = Cast(new Vector3(x, floorY + 0.3f, zc), dir, b.size.z, true);
                    string why = null;
                    if (!mid.ok || !low.ok) why = "베이 벽 없음";
                    else if (NotWall(mid)) why = "문·창·유리";
                    else if (Vector3.Dot(mid.normal, dir) > -0.95f) why = "법선 튐";
                    else if (Mathf.Abs(low.distance - mid.distance) > 0.05f) why = "두 높이가 다른 면";
                    if (why != null) { SecSkip(sec, why); list.Add(null); continue; }
                    S(sec).cells++;
                    cells++;
                    list.Add(new WallCell
                    {
                        wp = new Vector3(x, floorY, mid.point.z), n = -dir, t = Vector3.right, floorY = floorY, ceilY = ceilY,
                        k = k + Mathf.RoundToInt(zc), side = 20 + s, section = sec, tone = ToneAt(zc), depth = 0.03f,
                    });
                }
                var run = new List<WallCell>();
                for (int i = 0; i <= list.Count; i++)
                {
                    if (i < list.Count && list[i] != null) { run.Add(list[i]); continue; }
                    if (run.Count == 0) continue;
                    LayModules(run, b.size.z);
                    for (int c = 0; c < run.Count; c++) DressRoomCell(run[c], c + 1 < run.Count);
                    coveRuns.Add(run);
                    run = new List<WallCell>();
                }
            }
        }
        log.AppendLine($"  창구 베이 {bays}곳, 벽 칸 {cells}개.");
    }

    // ================= 창 너머 방 =================
    static void DressRooms()
    {
        foreach (var (label, seed, tone, servers) in RoomSeeds)
        {
            if (!FindRoom(seed, out Bounds box, out string how)) { log.AppendLine($"  방 '{label}': 방을 못 찾았다(씨앗 {V(seed)})."); continue; }
            if (rooms.Any(r => Vector3.Distance(r.box.center, box.center) < 1f)) { log.AppendLine($"  방 '{label}': 이미 꾸민 방."); continue; }
            float floorY = box.min.y, ceilY = box.max.y;
            var cells = new List<WallCell>();
            // 네 벽: 안쪽(-x 끝), 창 쪽(+x 끝), -z, +z
            var walls = new (string name, Vector3 origin, Vector3 n, Vector3 t, float len)[]
            {
                ("안쪽 벽", new Vector3(box.min.x, floorY, box.min.z), Vector3.right, Vector3.forward, box.size.z),
                ("창 쪽 벽", new Vector3(box.max.x, floorY, box.max.z), Vector3.left, Vector3.back, box.size.z),
                ("-z 벽", new Vector3(box.max.x, floorY, box.min.z), Vector3.forward, Vector3.left, box.size.x),
                ("+z 벽", new Vector3(box.min.x, floorY, box.max.z), Vector3.back, Vector3.right, box.size.x),
            };
            int before = placed.Values.Sum();
            for (int wi = 0; wi < walls.Length; wi++)
            {
                var (_, origin, n, t, len) = walls[wi];
                int count = Mathf.FloorToInt((len - 0.3f) / Cell);
                float startA = (len - count * Cell) / 2f;
                var list = new List<WallCell>();
                for (int c = 0; c < count; c++)
                {
                    var P = origin + t * (startA + (c + 0.5f) * Cell);
                    string why = null;
                    var mid = Cast(P + n * 0.9f + Vector3.up * 1.3f, -n, 1.4f, true);
                    if (!mid.ok) why = "열린 곳(창·입구)";
                    else if (NotWall(mid)) why = "문·창·유리";
                    else if (mid.distance < 0.75f) why = "벽 앞 팀원 물건(" + mid.name + ")";
                    else if (mid.distance > 1.05f) why = "벽이 예상보다 멂";
                    else if (Vector3.Dot(mid.normal, n) < 0.95f) why = "법선 튐";
                    else
                    {
                        var low = Cast(P + n * 0.9f + Vector3.up * 0.3f, -n, 1.4f, true);
                        var high = Cast(P + n * 0.9f + Vector3.up * Mathf.Min(2.6f, ceilY - floorY - 0.3f), -n, 1.4f, true);
                        if (!low.ok || !high.ok || Mathf.Abs(low.distance - mid.distance) > 0.05f || Mathf.Abs(high.distance - mid.distance) > 0.05f) why = "세 높이가 다른 면";
                    }
                    if (why != null) { SecSkip(label, why); list.Add(null); continue; }
                    S(label).cells++;
                    list.Add(new WallCell
                    {
                        wp = P + n * (0.9f - mid.distance), n = n, t = t, floorY = floorY, ceilY = ceilY, k = c, side = 10 + wi,
                        section = label, tone = tone, depth = 0.03f,
                    });
                }
                // 이어진 칸끼리 모듈, 나머지는 키트
                var run = new List<WallCell>();
                for (int i = 0; i <= list.Count; i++)
                {
                    if (i < list.Count && list[i] != null) { run.Add(list[i]); continue; }
                    if (run.Count > 0)
                    {
                        LayModules(run, 0f);
                        for (int c = 0; c < run.Count; c++) DressRoomCell(run[c], c + 1 < run.Count);
                        cells.AddRange(run);
                        run = new List<WallCell>();
                    }
                }
            }
            if (HasTrack && box.Contains(new Vector3(TrackPoint.x, box.center.y, TrackPoint.z))) TrackLines(box);
            rooms.Add((label, box, tone, servers, cells));
            log.AppendLine($"  방 '{label}' ({how}) x {box.min.x:F2}~{box.max.x:F2}, z {box.min.z:F2}~{box.max.z:F2}, 높이 {box.size.y:F2}: 키트 부품 {placed.Values.Sum() - before}개, 모듈 {S(label).modules}개.");
        }
    }

    static void DressRoomCell(WallCell c, bool hasNext)
    {
        if (c.module) return;
        var rot = Quaternion.LookRotation(c.n, Vector3.up);
        var wp = c.wp;
        float wallH = c.ceilY - c.floorY;
        Put("Baseboard", "방 걸레받이", wp, rot, Vector3.one, true);
        c.blank = IsBlank(c.k, c.side);
        if (!c.blank)
        {
            if (Put("WallPanel", "방 벽판", wp + Vector3.up * BaseboardH, rot, Vector3.one, true) != null) S(c.section).kit++;
            else
            {
                // 소품이 벽 앞을 막으면 높이 2m 위에라도 윗판을 붙여 주인공 뒤 배경이 민짜로 남지 않게 한다.
                if (Put("WallPanelUpper", "방 윗판(소품 위)", wp + Vector3.up * 2.0f, rot, Vector3.one, true) is GameObject u0) { Recolor(u0, "Body", mats["Upper"]); S(c.section).kit++; }
            }
            if (wallH >= BaseboardH + PanelH + UpperH + 0.07f)
                Recolor(Put("WallPanelUpper", "방 벽판", wp + Vector3.up * (BaseboardH + PanelH + 0.02f), rot, Vector3.one, true), "Body", mats["Upper"]);
        }
        if (Mod(c.k, PilasterEvery) == 0)
            Put("Pilaster", "방 기둥", wp - c.t * (Cell / 2f), rot, new Vector3(1f, Mathf.Max(0.5f, wallH / 3.0f), 1f), true);
        if (Mod(c.k, PilasterEvery) == 2)
            Recolor(Put("WallLight", "방 벽등", wp + Vector3.up * LightY, rot, Vector3.one, true), "Emissive", EmissiveFor(c.tone));
        if (Mod(c.k, 2) == 0 && hasNext) CeilingTray(wp, c.n, c.t, c.floorY, c.ceilY);
    }

    // 방 찾기: 씨앗이 들어 있는 "… Backroom floor" 타일의 접두어로 그 방의 바닥·천장·안쪽 벽·둘레 벽·입구 날개를 모은다.
    // 이름이 안 맞으면 씨앗에서 여섯 방향 레이로 잰다.
    static bool FindRoom(Vector3 seed, out Bounds box, out string how)
    {
        box = default;
        how = "";
        var floorR = mapRenderers.FirstOrDefault(r => r.name.Contains("Backroom floor") &&
            r.bounds.min.x <= seed.x && seed.x <= r.bounds.max.x && r.bounds.min.z <= seed.z && seed.z <= r.bounds.max.z);
        if (floorR != null)
        {
            string prefix = floorR.name.Substring(0, floorR.name.IndexOf(" Backroom", StringComparison.Ordinal));
            var rs = mapRenderers.Where(r => r.name.StartsWith(prefix + " Backroom")).ToList();
            var far = rs.Where(r => r.name.Contains("far wall")).ToList();
            var wings = rs.Where(r => r.name.Contains("entry wing")).ToList();
            var pNeg = rs.Where(r => r.name.Contains("perimeter -1")).ToList();
            var pPos = rs.Where(r => r.name.Contains("perimeter 1")).ToList();
            var floors = rs.Where(r => r.name.Contains("Backroom floor")).ToList();
            var ceils = rs.Where(r => r.name.Contains("Backroom ceiling")).ToList();
            if (far.Count > 0 && wings.Count > 0 && pNeg.Count > 0 && pPos.Count > 0 && floors.Count > 0 && ceils.Count > 0)
            {
                var min = new Vector3(far.Max(r => r.bounds.max.x), floors.Max(r => r.bounds.max.y), pNeg.Max(r => r.bounds.max.z));
                var max = new Vector3(wings.Min(r => r.bounds.min.x), ceils.Min(r => r.bounds.min.y), pPos.Min(r => r.bounds.min.z));
                box = new Bounds((min + max) / 2f, max - min);
                how = "맵 이름 " + prefix;
                return box.size.x > 2f && box.size.z > 2f;
            }
        }
        var dn = Cast(seed, Vector3.down, 4f, true);
        if (!dn.ok) return false;
        float fy = dn.point.y;
        var o = new Vector3(seed.x, fy + 1.3f, seed.z);
        var upH = Cast(o, Vector3.up, 5f, true);
        var xm = Cast(o, Vector3.left, 30f, true); var xp = Cast(o, Vector3.right, 30f, true);
        var zm = Cast(o, Vector3.back, 30f, true); var zp = Cast(o, Vector3.forward, 30f, true);
        if (!upH.ok || !xm.ok || !xp.ok || !zm.ok || !zp.ok) return false;
        var mn = new Vector3(xm.point.x, fy, zm.point.z);
        var mx = new Vector3(xp.point.x, upH.point.y, zp.point.z);
        box = new Bounds((mn + mx) / 2f, mx - mn);
        how = "레이로 잼";
        return box.size.x > 2f && box.size.z > 2f;
    }

    // 6번 선로 방: 앞 선로 가운데에서 양쪽 1.3m에 바닥 안전선을 1.2m 띠로 빈틈없이 잇는다. 바닥이 아닌 곳(선로·소품 위)과 방 끝 0.3m는 뺀다.
    static void TrackLines(Bounds room)
    {
        var d = new Vector3(TrackDir.x, 0f, TrackDir.z).normalized;
        var across = Vector3.Cross(Vector3.up, d);
        var rot = Quaternion.LookRotation(Vector3.up, Vector3.Cross(Vector3.up, d));
        var inner = room; inner.Expand(new Vector3(-0.6f, 0f, -0.6f));
        int laid = 0, off = 0;
        foreach (int side in new[] { -1, 1 })
        {
            var o = new Vector3(TrackPoint.x, room.min.y, TrackPoint.z) + across * (SafetyOffset * side);
            for (int i = -30; i <= 30; i++)
            {
                var p = o + d * (i * Cell);
                var a = p - d * (Cell / 2f); var b = p + d * (Cell / 2f);
                if (!InXZ(inner, a) || !InXZ(inner, b)) continue;
                var dn = Cast(p + Vector3.up * 1.0f, Vector3.down, 1.5f);
                if (!dn.ok || dn.point.y > room.min.y + 0.03f) { off++; continue; }
                var go = Put("FloorStrip", "선로 방 안전선", new Vector3(p.x, room.min.y + 0.002f, p.z), rot, new Vector3(1f, 0.1f / 0.06f, 1f), true);
                if (go != null) { RecolorAll(go, mats["Warn"]); laid++; } else off++;
            }
        }
        log.AppendLine($"  선로 방 안전선: 선로 가운데 ±{SafetyOffset}m에 1.2m 띠 {laid}개(이어 깔기), 선로·소품 위라 뺀 칸 {off}.");
    }

    static bool InXZ(Bounds b, Vector3 p) => p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z;

    // ================= 문 =================
    static void DressDoors()
    {
        var doors = Object.FindObjectsByType<WorldDoor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Where(d => !IsOurs(d.transform)).OrderBy(d => d.transform.position.z).ToList();
        var extra = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Where(mb => mb != null && mb.GetType().Name == "B4SlidingDoor" && !IsOurs(mb.transform)).Select(mb => mb.transform).ToList();

        var targets = doors.Select(d => (t: d.transform, slide: d.Slide, gated: d.OpenAfterTask > 0)).ToList();
        foreach (var t in extra) targets.Add((t, Vector3.right, false));

        int signNo = 0;
        foreach (var (t, slide, gated) in targets)
        {
            int before = placed.Values.Sum();
            var reasons = new List<string>();
            string label = gated ? $"B4-{++signNo:00}" : null;
            try { DressDoor(t, slide, label, gated, reasons); }
            catch (Exception e) { reasons.Add("예외 " + e.Message); }
            int added = placed.Values.Sum() - before;
            log.AppendLine($"  문 '{t.name}' z {t.position.z:F2}: 부품 {added}개" + (label != null ? $", 표지 {label}" : "") +
                           (reasons.Count > 0 ? ", 건너뜀: " + string.Join(", ", reasons.Distinct()) : ""));
        }
    }

    static void DressDoor(Transform leaf, Vector3 slide, string signText, bool gated, List<string> reasons)
    {
        var rends = leaf.GetComponentsInChildren<Renderer>(false).Where(r => !r.transform.name.StartsWith("꾸밈")).ToArray();
        if (rends.Length == 0) { reasons.Add("문짝 렌더러 없음"); return; }
        var b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);

        bool glass = rends.Any(r => (r.name + " " + (r.sharedMaterial != null ? r.sharedMaterial.name : "")).ToLowerInvariant().Contains("glass"))
                     || leaf.name.ToLowerInvariant().Contains("glass");
        bool normalZ = b.size.z <= b.size.x;
        var nAxis = normalZ ? Vector3.forward : Vector3.right;
        var lat = normalZ ? Vector3.right : Vector3.forward;
        float W = normalZ ? b.size.x : b.size.z;
        float H = b.size.y;
        float halfT = (normalZ ? b.size.z : b.size.x) / 2f;
        float floorY = b.min.y;
        float slideLat = Vector3.Dot(slide, lat);
        float closeSign = Mathf.Abs(slideLat) > 0.05f ? -Mathf.Sign(slideLat) : 1f;
        bool blueZone = ZoneAt(b.center.z) == Zone.Blue;
        var doorMat = blueZone ? mats["DoorCool"] : mats["DoorWarm"];

        var fixedGroup = Group("문/" + leaf.name);

        // 문짝 면(앞뒤): 문짝과 같이 움직이도록 문짝의 자식으로. 덧판 색은 구역 띠 색에 맞춘 짙은 톤.
        if (glass) reasons.Add("유리문이라 덧판·창·손잡이 생략");
        else if (W < 0.5f || H < 1.5f) reasons.Add("문짝이 작음");
        else
        {
            foreach (int f in new[] { -1, 1 })
            {
                var n = nAxis * f;
                var center = b.center + n * halfT;
                var holder = new GameObject("꾸밈 " + (f < 0 ? "앞" : "뒤")).transform;
                holder.SetPositionAndRotation(center, Quaternion.LookRotation(n, Vector3.up));
                holder.localScale = Vector3.one;
                holder.SetParent(leaf, true);
                var right = holder.right;
                float xClose = Vector3.Dot(right, lat * closeSign) >= 0 ? 1f : -1f;

                Recolor(PutLocal("DoorSkin", holder, Vector3.zero, new Vector3((W - 0.06f) / 1.0f, (H - 0.06f) / 2.2f, 1f)), "Body", doorMat);
                float wy = -H / 2f + 0.68f * H;
                if (W >= 1.6f)
                {
                    PutLocal("DoorWindow", holder, new Vector3(-W * 0.22f, wy, 0.02f), Vector3.one);
                    PutLocal("DoorWindow", holder, new Vector3(W * 0.22f, wy, 0.02f), Vector3.one);
                }
                else PutLocal("DoorWindow", holder, new Vector3(0f, wy, 0.02f), Vector3.one);
                PutLocal("DoorHandle", holder, new Vector3(xClose * (W / 2f - 0.33f), -H / 2f + 1.05f, 0.02f), Vector3.one);
                PutLocal("DoorKick", holder, new Vector3(0f, -H / 2f + 0.03f + 0.11f, 0.02f), new Vector3((W - 0.06f) / 1.0f, 1f, 1f));
            }
        }

        // 고정 부품: 문설주·머리보(앞뒤), 조작 패널·표지(다가오는 쪽), 문턱
        float minL = Vector3.Dot(b.min, lat), maxL = Vector3.Dot(b.max, lat);
        float planeN = Vector3.Dot(b.center, nAxis);
        foreach (int f in new[] { -1, 1 })
        {
            var n = nAxis * f;
            var rot = Quaternion.LookRotation(n, Vector3.up);
            bool approach = f < 0; // 맵은 +z로 나아간다: -z 쪽 면이 다가오는 쪽
            foreach (int e in new[] { -1, 1 })
            {
                float edge = e < 0 ? minL - 0.06f : maxL + 0.06f;
                var face = WallFace(lat * edge + nAxis * planeN, n, floorY + 1.2f, leaf);
                if (!face.HasValue) { reasons.Add("문설주 자리 벽 없음"); continue; }
                PutFixed("DoorJamb", fixedGroup, new Vector3(face.Value.x, floorY, face.Value.z), rot, new Vector3(1f, (H + 0.05f) / 2.4f, 1f), reasons, leaf);
            }
            var top = WallFace(lat * ((minL + maxL) / 2f) + nAxis * planeN, n, floorY + H + 0.3f, leaf);
            if (top.HasValue)
            {
                var hp = new Vector3(top.Value.x, floorY + H + 0.13f, top.Value.z);
                var header = PutFixed("DoorHeader", fixedGroup, hp, rot, new Vector3((W + 0.24f) / 2.4f, 1f, 1f), reasons, leaf);
                // 문틀 테두리에 구역 색 한 줄(주황 구역은 주황, 푸른 구역은 푸른 회색)
                if (header != null && approach && !glass)
                {
                    var line = PutFixed("FloorStrip", fixedGroup, hp + n * 0.122f + Vector3.down * 0.07f, rot, new Vector3((W + 0.24f) / 1.2f, 1f, 1f), reasons, leaf);
                    if (line != null) { RecolorAll(line, LineMat(b.center.z)); doorLines++; }
                    // 머리보 발광은 0.5로 낮췄으니 옆에 약한 실제 빛(문 표시등보다 어둡게)
                    ZoneLight("문 머리 빛", hp + n * 0.35f + Vector3.down * 0.15f, ToneAt(b.center.z), 0.5f, 2.2f, SectionAt(b.center.z));
                }
            }
            else reasons.Add("머리보 자리 벽 없음");

            if (approach)
            {
                float sideSign = -closeSign;
                float edge = sideSign > 0 ? maxL : minL;
                var pf = WallFace(lat * (edge + sideSign * 0.35f) + nAxis * planeN, n, floorY + 1.25f, leaf);
                if (pf.HasValue) PutFixed("DoorPanelBox", fixedGroup, new Vector3(pf.Value.x, floorY + 1.25f, pf.Value.z), rot, Vector3.one, reasons, leaf);
                if (signText != null)
                {
                    var sf = WallFace(lat * (edge + sideSign * 0.5f) + nAxis * planeN, n, floorY + 1.75f, leaf);
                    if (sf.HasValue)
                    {
                        var plate = PutFixed("SignPlate", fixedGroup, new Vector3(sf.Value.x, floorY + 1.75f, sf.Value.z), rot, Vector3.one, reasons, leaf);
                        if (plate != null) AddSignText(plate, signText);
                    }
                }
                // 문 앞 경고 줄무늬: 검은 판 위에 노란 줄(문 폭만큼, 문에서 0.15~0.6m)
                if (gated && !glass) WarnStripes(fixedGroup, b.center + n * (halfT + 0.38f), lat, n, W, floorY, reasons, leaf);
            }
        }
        var thRot = Quaternion.LookRotation(Vector3.up, Vector3.Cross(Vector3.up, lat));
        PutFixed("ThresholdStrip", fixedGroup, new Vector3(b.center.x, floorY + 0.001f, b.center.z), thRot, new Vector3(W / 1.0f, 1f, 1f), reasons, leaf);
    }

    static void WarnStripes(Transform group, Vector3 center, Vector3 lat, Vector3 n, float W, float floorY, List<string> reasons, Transform leaf)
    {
        var c = new Vector3(center.x, floorY + 0.002f, center.z);
        var plateRot = Quaternion.LookRotation(Vector3.up, Vector3.Cross(Vector3.up, lat)); // 로컬 X = 문 폭, Y = 문 법선
        var plate = PutFixed("ThresholdStrip", group, c, plateRot, new Vector3(W, 0.45f / 0.16f, 1f), reasons, leaf);
        if (plate == null) return;
        RecolorAll(plate, mats["WarnBlack"]);
        // 노란 줄: 문 법선 방향으로 길게(0.42m), 폭 0.12m, 0.3m 간격
        var stripeRot = Quaternion.LookRotation(Vector3.up, Vector3.Cross(Vector3.up, n));
        int count = Mathf.Max(1, Mathf.FloorToInt((W - 0.1f) / 0.3f));
        float start = -(count - 1) * 0.3f / 2f;
        for (int i = 0; i < count; i++)
        {
            var p = c + lat * (start + i * 0.3f) + Vector3.up * 0.001f;
            if (!kit.TryGetValue("FloorStrip", out var model)) break;
            var g = Spawn("FloorStrip", model, group, p, stripeRot, new Vector3(0.42f / 1.2f, 0.12f / 0.06f, 1f), true);
            RecolorAll(g, mats["Warn"]);
            warnStripes++;
        }
    }

    // 문 평면(along 좌표는 문 기준 점의 수평 위치)에서 n 쪽으로 1m 떨어진 곳에서 문 평면 쪽으로 쏴 벽면을 찾는다. 문짝에 맞으면 null.
    static Vector3? WallFace(Vector3 planePointXZ, Vector3 n, float y, Transform leaf)
    {
        var origin = new Vector3(planePointXZ.x, y, planePointXZ.z) + n * 1.0f;
        var h = Cast(origin, -n, 1.5f);
        if (!h.ok || h.ours) return null;
        if (h.t == leaf || h.t.IsChildOf(leaf)) return null;
        if (Vector3.Dot(h.normal, n) < 0.9f) return null;
        return h.point;
    }

    // 번호판 글자: TextMesh는 깊이 검사를 안 해 벽 너머로 비쳤다. 소품 조각의 PlaySign(월드 공간 캔버스 Text)을 쓴다.
    // PlaySign은 오브젝트의 +Z(번호판 앞)에서 읽힌다.
    static void AddSignText(GameObject plate, string text)
    {
        var anchor = FindDeep(plate.transform, "TextAnchor");
        var go = new GameObject("글자 " + text);
        go.transform.SetParent(anchor != null ? anchor : plate.transform, false);
        go.transform.localPosition = anchor != null ? new Vector3(0f, 0f, 0.004f) : new Vector3(0f, 0f, 0.024f);
        go.transform.localRotation = Quaternion.identity;
        var s = go.AddComponent<PlaySign>();
        s.Text = text;
        s.Typeface = PlaySign.Face.Mono;
        s.Size = new Vector2(0.5f, 0.15f);
        s.MaxFontSize = 110;
        s.MinFontSize = 40;
        s.Color = new Color(0.86f, 0.9f, 0.94f);
        signCount++;
    }

    static Transform FindDeep(Transform t, string name)
    {
        foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c;
        return null;
    }

    // ================= 모서리 마감 =================
    // 민짜 벽의 날것 모서리를 마감한다(새 모델 Assets/Models/Set/: CornerGuardOut, CornerFillIn, CeilingCove. 없으면 건너뜀).
    //  볼록 세로 모서리: 복도 벽 표본 중 벽이 이어지다 다음 칸에서 레이가 벽보다 0.4m 넘게 멀어지거나 안 맞는 곳(창구 베이 입구·벽 끝).
    //    두 칸 사이를 레이로 반씩 줄여(8번) 벽 끝 z를 2cm 안으로 찾는다.
    //  오목 세로 모서리: 벽 구간 끝 칸에서 구간 밖 쪽(±z)으로 쏜 레이가 1.3m 안에서 가로 벽(법선 ±z)에 맞는 곳.
    //  벽-천장 선: 복도·창구 베이의 키트 판 칸이 이어진 구간을 따라 CeilingCove를 2m 단위로(0.8~1.2배 늘려 맞춤).
    // 빼는 곳: 문 앞뒤 1.3m(굽힘 고리 포함), 4번 유리문~5번, 8번 대칭 구역, 개발자 방, 팀원 모듈 앞, 우리 소품·과제 시선, 팀원 문틀·소품.
    const string SetDir = "Assets/Models/Set/";
    static Dictionary<string, GameObject> setModels;
    static Dictionary<string, int> cornerStats, cornerSkips;
    static readonly List<Bounds> moduleBounds = new List<Bounds>();
    static readonly List<List<WallCell>> coveRuns = new List<List<WallCell>>();
    static float corrX0;
    static List<Sample> corrLeft, corrRight;

    static void CStat(string k) => cornerStats[k] = cornerStats.TryGetValue(k, out int n) ? n + 1 : 1;
    static void CSkip(string k) => cornerSkips[k] = cornerSkips.TryGetValue(k, out int n) ? n + 1 : 1;

    static void DressCorners()
    {
        cornerStats = new Dictionary<string, int>();
        cornerSkips = new Dictionary<string, int>();
        setModels = new Dictionary<string, GameObject>();
        foreach (var nm in new[] { "CornerGuardOut", "CornerFillIn", "CeilingCove" })
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(SetDir + nm + ".fbx");
            if (go != null) setModels[nm] = go;
        }
        if (setModels.Count < 3)
            log.AppendLine("  모서리 마감: 모델 없음 " + string.Join(", ", new[] { "CornerGuardOut", "CornerFillIn", "CeilingCove" }.Where(n => !setModels.ContainsKey(n))) + "(그 종류는 건너뛴다).");

        if (corrLeft != null) foreach (int s in new[] { -1, 1 }) CorridorCorners(s, s < 0 ? corrLeft : corrRight);
        foreach (var run in coveRuns) CoveRun(run);

        log.AppendLine("  모서리 마감: " + (cornerStats.Count == 0 ? "(놓은 것 없음)" : string.Join(", ", cornerStats.OrderBy(p => p.Key).Select(p => p.Key + " " + p.Value))) +
                       "; 뺀 자리: " + (cornerSkips.Count == 0 ? "(없음)" : string.Join(", ", cornerSkips.OrderByDescending(p => p.Value).Select(p => p.Key + " " + p.Value))));
    }

    // 복도 가운데에서 s 쪽 벽까지 거리. 벽이 통로를 향해 맞으면 거리, 안 맞으면 -1, 엉뚱한 면이면 -2.
    static float Probe(float floorY, float z, int s)
    {
        var h = Cast(new Vector3(corrX0, floorY + 1.3f, z), new Vector3(s, 0, 0), MaxWall + 0.5f, true);
        if (!h.ok) return -1f;
        if (h.normal.x * s > -0.9f) return -2f;
        return h.distance;
    }

    static string CornerZoneWhy(float z)
    {
        if (z >= t04Zone.min && z <= t04Zone.max) return "4번 유리문~5번";
        if (InZone8(z)) return "8번 대칭 구역";
        if (doorZs.Any(dz => Mathf.Abs(dz - z) < DoorBand)) return "문 앞뒤 1.3m(굽힘 고리)";
        return null;
    }

    static void CorridorCorners(int s, List<Sample> list)
    {
        for (int i = 0; i + 1 < list.Count; i++)
        {
            var a = list[i]; var b = list[i + 1];
            if (b.k != a.k + 1) continue;
            Sample w, o;
            if (a.ok && !b.ok) { w = a; o = b; }
            else if (!a.ok && b.ok) { w = b; o = a; }
            else if (a.ok && b.ok && Mathf.Abs(a.d - b.d) >= 0.4f) { w = a.d < b.d ? a : b; o = w.k == a.k ? b : a; }
            else continue;
            float zw = (w.k + 0.5f) * Cell, zo = (o.k + 0.5f) * Cell;
            int dirO = zo > zw ? 1 : -1;           // 벽에서 열린 쪽
            float po = Probe(w.floorY, zo, s);
            bool open = po == -1f || po > w.d + 0.4f;
            if (!open)
            {
                // 열린 곳이 아니면: 가로 벽에 막힌 오목 모서리인지 본다(벽 구간 끝 → 구간 밖 쪽으로).
                ConcaveAt(s, w, dirO);
                continue;
            }
            // 벽 끝 z를 반씩 줄여 찾는다
            float lo = zw, hi = zo;
            for (int it = 0; it < 8; it++)
            {
                float mid = (lo + hi) / 2f;
                float pm = Probe(w.floorY, mid, s);
                if (pm > 0f && Mathf.Abs(pm - w.d) < 0.05f) lo = mid; else hi = mid;
            }
            float ze = (lo + hi) / 2f;
            string why = CornerZoneWhy(ze);
            if (why != null) { CSkip("볼록: " + why); continue; }
            if (corridorCells.Any(c => c.side == s && c.module && Mathf.Abs(c.wp.z - ze) < Cell)) { CSkip("볼록: 팀원 모듈 끝"); continue; }
            var P = new Vector3(corrX0 + s * w.d, w.floorY, ze);
            // 벽 덩어리는 벽 뒤(+s x)와 벽이 있는 쪽(-dirO z)에 있다. 날개는 그 두 면 위에.
            var rot = QuadRot(new Vector3(s, 0, 0), new Vector3(0, 0, -dirO));
            float sy = Mathf.Clamp((w.ceilY - w.floorY) / 3.30f, 0.95f, 1.12f);
            var sc = new Vector3(1f, sy, 1f);
            var bb = LocalBox(new Vector3(-0.03f, 0f, -0.03f), new Vector3(0.14f, 3.30f, 0.14f), P, rot, sc);
            PutSet("CornerGuardOut", "모서리/볼록", P, rot, sc, bb, "볼록");
        }
    }

    static void ConcaveAt(int s, Sample w, int dirO)
    {
        float zw = (w.k + 0.5f) * Cell;
        var h = Cast(new Vector3(corrX0 + s * (w.d - 0.15f), w.floorY + 1.3f, zw), new Vector3(0, 0, dirO), 1.3f, true);
        if (!h.ok || h.normal.z * dirO > -0.95f || NotWall(h)) return;
        float zc = h.point.z;
        string why = CornerZoneWhy(zc - dirO * 0.1f);
        if (why != null) { CSkip("오목: " + why); return; }
        float pw = Probe(w.floorY, zc - dirO * 0.05f, s);
        if (pw < 0f || Mathf.Abs(pw - w.d) > 0.08f) { CSkip("오목: 벽이 가로 벽까지 안 이어짐"); return; }
        var P = new Vector3(corrX0 + s * w.d, w.floorY, zc);
        // 몸통은 방 안쪽(통로 쪽 -s x, 가로 벽에서 멀어지는 -dirO z)
        var rot = QuadRot(new Vector3(-s, 0, 0), new Vector3(0, 0, -dirO));
        float sy = Mathf.Clamp((w.ceilY - w.floorY) / 3.30f, 0.95f, 1.12f);
        var sc = new Vector3(1f, sy, 1f);
        var bb = LocalBox(Vector3.zero, new Vector3(0.16f, 3.30f, 0.16f), P, rot, sc);
        PutSet("CornerFillIn", "모서리/오목", P, rot, sc, bb, "오목");
    }

    // 로컬 +X·+Z가 a·b 두 방향(서로 수직, 수평)으로 가는 회전. 위는 +Y 그대로(손 방향이 맞는 쪽을 고른다).
    static Quaternion QuadRot(Vector3 a, Vector3 b)
    {
        return Vector3.Dot(Vector3.Cross(Vector3.up, b), a) > 0.5f ? Quaternion.LookRotation(b, Vector3.up) : Quaternion.LookRotation(a, Vector3.up);
    }

    static Bounds LocalBox(Vector3 min, Vector3 max, Vector3 pos, Quaternion rot, Vector3 scale)
    {
        var m = Matrix4x4.TRS(pos, rot, scale);
        var b = new Bounds(m.MultiplyPoint3x4(min), Vector3.zero);
        for (int i = 1; i < 8; i++)
            b.Encapsulate(m.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z)));
        return b;
    }

    // 팀원 소품·문틀과 겹치는가(벽·바닥·천장 같은 구조물은 빼되, 문틀·문설주는 본다). 우리 문 둘레 키트 부품도 본다.
    static string TeamOrDoorOverlap(Bounds b)
    {
        var sb = b; sb.Expand(-0.01f);
        foreach (var r in mapRenderers)
        {
            string ln = r.name.ToLowerInvariant();
            bool doorish = ln.Contains("door") || ln.Contains("jamb") || ln.Contains("lintel");
            if (!doorish && IsStructural(r.name)) continue;
            var rs = r.bounds.size;
            if (Mathf.Max(rs.x, Mathf.Max(rs.y, rs.z)) > 12f) continue;
            if (r.bounds.Intersects(sb)) return (doorish ? "문틀(" : "팀원 물건(") + r.name + ")";
        }
        var doors = dressRoot.Find("문");
        if (doors != null)
            foreach (var r in doors.GetComponentsInChildren<Renderer>())
                if (r.bounds.Intersects(sb)) return "우리 문 둘레 부품";
        foreach (var mb in moduleBounds) if (mb.Intersects(sb)) return "팀원 모듈";
        return null;
    }

    static GameObject PutSet(string name, string group, Vector3 pos, Quaternion rot, Vector3 scale, Bounds b, string kind)
    {
        if (!setModels.TryGetValue(name, out var model)) { CSkip(kind + ": 모델 없음"); return null; }
        string why = Blocked(b, 0.02f) ?? TeamOrDoorOverlap(b);
        if (why != null)
        {
            if (why.StartsWith("팀원 물건(") || why.StartsWith("문틀(")) why = why.Substring(0, why.IndexOf('('));
            CSkip(kind + ": " + why);
            return null;
        }
        var go = Spawn(name, model, Group(group), pos, rot, scale, true);
        CStat(kind);
        return go;
    }

    // 벽-천장 선: 이어진 키트 판 칸(모듈·8번 구역·문 앞 빼고)마다 2m 몰딩을 0.8~1.2배 늘려 맞춘다.
    static void CoveRun(List<WallCell> run)
    {
        var sub = new List<WallCell>();
        for (int i = 0; i <= run.Count; i++)
        {
            bool okCell = i < run.Count && !run[i].module && CornerZoneWhy(run[i].wp.z) == null && !(hasDevRoom && devRoomBox.Contains(run[i].wp));
            if (okCell && (sub.Count == 0 || Vector3.Distance(run[i].wp, sub[sub.Count - 1].wp) < Cell + 0.1f)) { sub.Add(run[i]); continue; }
            if (i < run.Count && !okCell) CSkip("몰딩: " + (run[i].module ? "팀원 모듈 칸" : CornerZoneWhy(run[i].wp.z) ?? "개발자 방"));
            if (sub.Count > 0) CoveSpan(sub);
            sub = new List<WallCell>();
            if (okCell) sub.Add(run[i]);
        }
    }

    static void CoveSpan(List<WallCell> sub)
    {
        var first = sub[0]; var last = sub[sub.Count - 1];
        Vector3 t = first.t, n = first.n;
        Vector3 a = first.wp - t * (Cell / 2f), b = last.wp + t * (Cell / 2f);
        float L = Vector3.Dot(b - a, t);
        int cnt = Mathf.Max(1, Mathf.RoundToInt(L / 2f));
        float f = L / (cnt * 2f);
        if (f > 1.2f) { cnt++; f = L / (cnt * 2f); }
        if (f < 0.8f && cnt > 1) { cnt--; f = L / (cnt * 2f); }
        if (f < 0.8f || f > 1.2f) { CSkip("몰딩: 길이 맞지 않음"); return; }
        Vector3 dirA = t, start = a;
        if (Vector3.Dot(Vector3.Cross(Vector3.up, t), n) < 0f) { dirA = -t; start = b; }
        var rot = Quaternion.LookRotation(dirA, Vector3.up);
        var sc = new Vector3(1f, 1f, f);
        for (int i = 0; i < cnt; i++)
        {
            var p = start + dirA * (i * 2f * f);
            p.y = first.ceilY;
            var bb = LocalBox(new Vector3(0f, -0.2f, 0f), new Vector3(0.22f, 0f, 2f), p, rot, sc);
            if (NearFixture(bb)) { CSkip("몰딩: 천장 조명기구"); continue; }
            var go = PutSet("CeilingCove", "모서리/천장 몰딩", p, rot, sc, bb, "몰딩");
            if (go == null) continue;
            // Glow: 입구는 끄고(테두리 재질), 5~8번은 흰빛 0.3, 9번 이후는 푸른빛 0.4
            var gm = first.tone == "warm" ? mats["Trim"] : first.tone == "blue" ? mats["CoveBlue"] : mats["CoveWhite"];
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (r.name.IndexOf("Glow", StringComparison.OrdinalIgnoreCase) >= 0) RecolorAll(r.gameObject, gm);
            CStat(first.tone == "warm" ? "몰딩 빛 끔" : first.tone == "blue" ? "몰딩 푸른 띠" : "몰딩 흰 띠");
        }
    }

    // ================= 4번 통로(두 길과 출구) =================
    // 4번 유리문(왼쪽·오른쪽) 뒤 두 길과 두 길이 만나 설비 복도로 나가는 출구. 예전에는 t04Zone 전체를 건너뛰어 맨 상자였다.
    // 두 길은 4번의 선택지라 같은 규칙으로(좌우 거울) 꾸민다: 길마다 "안쪽 벽(칸막이 쪽)"과 "바깥 벽"을 레이로 재고,
    // 벽 판·걸레받이·허리 유도선·천장 몰딩은 양쪽 다, 전선관·접속함·벽등은 바깥 벽, 글자 없는 작은 표지는 안쪽 벽 첫 칸.
    // 길마다 천장 등기구(SpotFixture) 하나와 약한 흰빛 하나(같은 세기·같은 자리 규칙). 바닥 유도선은 길 가운데.
    // 출구: 격벽 문틀(PortalPillar·PortalHeader·PortalSill). 출구 위가 하얗게 타던 것은 팀원 길 조명(2.7, 쿠키)과 우리 호박빛(2.2)이
    // 출구 위 벽을 2~3m 앞에서 바로 비춘 탓으로 보고, 팀원 길 조명을 끄고(우리 등기구로 바꿈) 호박빛을 낮춘다. 출구 위 상자 안의 발광 렌더러는 끈다.
    // 5번 액자 벽과 그 앞 1.5m는 비운다.
    const string T04Sec = "4번 통로";
    const float T04LightIntensity = 0.8f, T04LightRange = 3.5f;
    static Bounds t04FrameZone;
    static bool t04HasFrameZone;
    static Dictionary<string, int> t04Stats;

    static void T04Stat(string k) => t04Stats[k] = t04Stats.TryGetValue(k, out int n) ? n + 1 : 1;

    static void DressT04Passage()
    {
        t04Stats = new Dictionary<string, int>();
        if (!(t04Zone.min < float.MaxValue)) { log.AppendLine("  4번 통로: 4번 지점이 없어 건너뛴다."); return; }
        float zDoor = t04Zone.min + 1.0f;
        var tdoors = Object.FindObjectsByType<WorldDoor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Where(d => Mathf.Abs(d.transform.position.z - zDoor) < 0.6f).OrderBy(d => d.transform.position.x).ToList();
        if (tdoors.Count < 2) { log.AppendLine($"  4번 통로: z {zDoor:F2} 근처 문이 {tdoors.Count}개라 건너뛴다."); return; }
        float xL = tdoors[0].transform.position.x, xR = tdoors[tdoors.Count - 1].transform.position.x;
        float z0 = tdoors.Max(d => d.transform.position.z) + 0.15f;   // 문 바로 뒤
        float xc = (xL + xR) / 2f;
        var dn = Cast(new Vector3(xL, tdoors[0].transform.position.y + 1.6f, z0 + 1.0f), Vector3.down, 3f, true);
        float floorY = dn.ok ? dn.point.y : tdoors[0].transform.position.y;
        var upC = Cast(new Vector3(xL, floorY + 1.5f, z0 + 1.0f), Vector3.up, 4f, true);
        float ceilY = upC.ok ? upC.point.y : floorY + 3.28f;
        // 출구 벽: 두 문 가운데 줄에서 +z로
        float exitZ = float.MaxValue;
        foreach (float x in new[] { xL, xR })
        {
            var h = Cast(new Vector3(x, floorY + 1.3f, z0 + 0.3f), Vector3.forward, 8f, true);
            if (h.ok) exitZ = Mathf.Min(exitZ, h.point.z);
        }
        if (exitZ == float.MaxValue) exitZ = t04Zone.max - 0.2f;

        // 5번 액자 앞 비움 구역
        t04HasFrameZone = false;
        var props = rootT.Find("소품");
        var frame = props != null ? props.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("05")) : null;
        var st5 = Stations().FirstOrDefault(s => s.TaskNumber == 5);
        if (frame != null)
        {
            var rs = frame.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                var fb = rs[0].bounds; foreach (var r in rs) fb.Encapsulate(r.bounds);
                var nrm = st5 != null && st5.CameraPoint != null ? Flat(st5.CameraPoint.position - fb.center) : Vector3.right;
                var sh = fb; sh.center += nrm * 1.5f;
                fb.Encapsulate(sh);
                // 벽을 따라서만 0.3m 여유(앞쪽으로는 1.5m까지만: 맞은편 칸막이 벽은 비우지 않는다)
                fb.Expand(Mathf.Abs(nrm.x) > Mathf.Abs(nrm.z) ? new Vector3(0f, 0f, 0.6f) : new Vector3(0.6f, 0f, 0f));
                fb.Encapsulate(new Vector3(fb.center.x, floorY, fb.center.z));
                fb.Encapsulate(new Vector3(fb.center.x, ceilY, fb.center.z));
                t04FrameZone = fb; t04HasFrameZone = true;
            }
        }
        log.AppendLine($"  4번 통로: 문 x {xL:F2}/{xR:F2}, 문 뒤 z {z0:F2} ~ 출구 벽 z {exitZ:F2}, 바닥 {floorY:F2}, 천장 {ceilY:F2}" +
                       (t04HasFrameZone ? $", 5번 액자 앞 비움 {V(t04FrameZone.min)}~{V(t04FrameZone.max)}" : ", 5번 액자 못 찾음"));

        // 1) 빛 정리(새 빛을 놓기 전에)
        T04Lights(xc, z0, exitZ, floorY, ceilY);

        // 2) 두 길: 같은 규칙(안쪽 벽·바깥 벽)
        var widths = new List<string>();
        foreach (var (px, label) in new[] { (xL, "왼쪽 길"), (xR, "오른쪽 길") })
        {
            float other = px == xL ? xR : xL;
            int inner = other > px ? 1 : -1;
            float wIn = -1f, wOut = -1f, innerMid = (z0 + exitZ) / 2f;
            foreach (int role in new[] { inner, -inner })
            {
                bool isInner = role == inner;
                var ranges = WallRanges(px, role, z0 + 0.15f, exitZ - 0.15f, floorY, ceilY);
                foreach (var (za, zb, d) in ranges)
                {
                    if (isInner) { wIn = Mathf.Max(wIn, d); innerMid = (za + zb) / 2f; } else wOut = Mathf.Max(wOut, d);
                    float L = zb - za;
                    int n = Mathf.FloorToInt(L / Cell);
                    if (n == 0) { T04Stat("짧은 벽(1.2m 미만)"); continue; }
                    float start = za + (L - n * Cell) / 2f;
                    var cells = new List<WallCell>();
                    for (int k = 0; k < n; k++)
                    {
                        float z = start + (k + 0.5f) * Cell;
                        var c = new WallCell
                        {
                            wp = new Vector3(px + role * d, floorY, z), n = new Vector3(-role, 0, 0), t = Vector3.forward,
                            floorY = floorY, ceilY = ceilY, k = k, side = 30 + role, section = T04Sec, tone = "white", depth = 0.03f,
                        };
                        var panelBox = new Bounds(c.wp + Vector3.up * 1.6f + c.n * 0.15f, new Vector3(0.3f, 3.2f, Cell));
                        if (t04HasFrameZone && t04FrameZone.Intersects(panelBox)) { T04Stat("5번 액자 벽·앞 칸 비움"); continue; }
                        cells.Add(c);
                    }
                    for (int i = 0; i < cells.Count; i++) DressT04Cell(cells[i], isInner, i, cells.Count, i + 1 < cells.Count && cells[i + 1].k == cells[i].k + 1);
                    // 천장 몰딩: 이어진 칸끼리
                    var sub = new List<WallCell>();
                    for (int i = 0; i <= cells.Count; i++)
                    {
                        if (i < cells.Count && (sub.Count == 0 || cells[i].k == sub[sub.Count - 1].k + 1)) { sub.Add(cells[i]); continue; }
                        if (sub.Count > 0) { int before = cornerStats.TryGetValue("몰딩", out int b0) ? b0 : 0; CoveSpan(sub); T04Count("CeilingCove", (cornerStats.TryGetValue("몰딩", out int b1) ? b1 : 0) - before); }
                        sub = new List<WallCell>();
                        if (i < cells.Count) sub.Add(cells[i]);
                    }
                }
            }
            widths.Add($"{label} 폭 {(wIn > 0 && wOut > 0 ? (wIn + wOut).ToString("F2") + "m" : "?")}");

            // 천장 등기구와 약한 흰빛(같은 규칙: 길 가운데 x, 안쪽 벽 구간 가운데 z)
            float lx = (wIn > 0 && wOut > 0) ? px + inner * (wIn - wOut) / 2f : px;
            var fixPos = new Vector3(lx, ceilY, innerMid);
            var fx = PlaceSetModel("SpotFixture", "4번 통로/등기구", fixPos, Quaternion.identity, Vector3.one);
            if (fx != null) T04Count("SpotFixture", 1);
            var lg = new GameObject(label + " 등 빛");
            lg.transform.SetParent(Group("4번 통로/등기구"), false);
            lg.transform.position = new Vector3(lx, ceilY - 0.5f, innerMid);
            var li = lg.AddComponent<Light>();
            li.type = LightType.Point; li.color = CoolWhite; li.intensity = T04LightIntensity; li.range = T04LightRange; li.shadows = LightShadows.None;
            T04Count("길 등 빛", 1);

            // 바닥 유도선: 길 가운데, 문 뒤 0.4m에서 출구 앞 0.6m까지 1.2m 띠
            float fa = z0 + 0.4f, fbz = exitZ - 0.6f;
            int nl = Mathf.Max(1, Mathf.RoundToInt((fbz - fa) / Cell));
            float seg = (fbz - fa) / nl;
            for (int i = 0; i < nl; i++)
            {
                var g = Put("FloorStrip", "4번 통로/바닥 유도선", new Vector3(lx, floorY + 0.002f, fa + (i + 0.5f) * seg),
                    Quaternion.LookRotation(Vector3.up, Vector3.right), new Vector3(seg / Cell, FloorLineW / 0.06f, 1f), true);
                if (g != null) { RecolorAll(g, mats["Line"]); T04Count("바닥 유도선", 1); }
            }
        }

        // 3) 출구 격벽 문틀
        T04ExitPortal(xc, exitZ, floorY, ceilY);

        log.AppendLine($"  4번 통로 놓은 것: {string.Join(", ", widths)}; " + string.Join(", ", t04Stats.OrderBy(p => p.Key).Select(p => p.Key + " " + p.Value)));
        log.AppendLine("  4번 문 바로 뒤(들어서는 쪽)는 팀원 프리팹의 문틀(Tevy frame·기둥·가로대·문턱)이 이미 있어 그대로 둔다.");
    }

    static void T04Count(string k, int n) { if (n > 0) t04Stats[k] = (t04Stats.TryGetValue(k, out int v) ? v : 0) + n; }

    // 길 가운데 줄 px에서 role(±x) 쪽 벽을 z 0.1m 간격으로 재서, 같은 면이 이어지는 구간(시작, 끝, 거리)을 돌려준다.
    static List<(float za, float zb, float d)> WallRanges(float px, int role, float zFrom, float zTo, float floorY, float ceilY)
    {
        var res = new List<(float, float, float)>();
        var dir = new Vector3(role, 0, 0);
        float runA = 0f, runD = -1f, last = 0f;
        for (float z = zFrom; z <= zTo + 0.001f; z += 0.1f)
        {
            float d = -1f;
            var mid = Cast(new Vector3(px, floorY + 1.3f, z), dir, 2.5f, true);
            if (mid.ok && mid.normal.x * role < -0.9f && !NotWall(mid))
            {
                var low = Cast(new Vector3(px, floorY + 0.3f, z), dir, 2.5f, true);
                var high = Cast(new Vector3(px, floorY + Mathf.Min(2.6f, ceilY - floorY - 0.3f), z), dir, 2.5f, true);
                if (low.ok && high.ok && Mathf.Abs(low.distance - mid.distance) < 0.05f && Mathf.Abs(high.distance - mid.distance) < 0.05f) d = mid.distance;
            }
            bool cont = d > 0f && runD > 0f && Mathf.Abs(d - runD) < 0.03f;
            if (!cont)
            {
                if (runD > 0f) res.Add((runA - 0.05f, last + 0.05f, runD));
                runD = d; runA = z;
            }
            if (d > 0f) last = z;
        }
        if (runD > 0f) res.Add((runA - 0.05f, last + 0.05f, runD));
        return res;
    }

    static void DressT04Cell(WallCell c, bool inner, int i, int count, bool hasNext)
    {
        var rot = Quaternion.LookRotation(c.n, Vector3.up);
        var wp = c.wp;
        float wallH = c.ceilY - c.floorY;
        if (Put("Baseboard", "4번 통로/걸레받이", wp, rot, Vector3.one, true) != null) T04Count("Baseboard", 1);
        bool panel = Put("WallPanel", "4번 통로/벽판", wp + Vector3.up * BaseboardH, rot, Vector3.one, true) != null;
        if (panel) { T04Count("WallPanel", 1); S(T04Sec).kit++; }
        if (wallH >= BaseboardH + PanelH + UpperH + 0.07f)
        {
            var u = Put("WallPanelUpper", "4번 통로/벽판", wp + Vector3.up * (BaseboardH + PanelH + 0.02f), rot, Vector3.one, true);
            if (u != null) { Recolor(u, "Body", mats["Upper"]); T04Count("WallPanelUpper", 1); }
        }
        // 판 이음: 구간 양 끝에 기둥(같은 규칙)
        if (i == 0) { if (Put("Pilaster", "4번 통로/기둥", wp - c.t * (Cell / 2f), rot, new Vector3(1f, Mathf.Max(0.5f, wallH / 3.0f), 1f), true) != null) T04Count("Pilaster", 1); }
        if (i == count - 1) { if (Put("Pilaster", "4번 통로/기둥", wp + c.t * (Cell / 2f), rot, new Vector3(1f, Mathf.Max(0.5f, wallH / 3.0f), 1f), true) != null) T04Count("Pilaster", 1); }
        var line = Put("FloorStrip", "4번 통로/허리 유도선", wp + c.n * (panel ? 0.033f : 0.004f) + Vector3.up * LineY, rot, new Vector3(1f, LineH / 0.06f, 1f), true);
        if (line != null) { RecolorAll(line, mats["Line"]); T04Count("허리 유도선", 1); }
        if (!inner)
        {
            if (i % 2 == 0 && hasNext && Put("ConduitRun", "4번 통로/전선관", wp + Vector3.up * ConduitY + c.t * (Cell / 2f), rot, Vector3.one, true) != null) T04Count("ConduitRun", 1);
            if (i == Mathf.Min(1, count - 1) && Put("JunctionBox", "4번 통로/전선관", wp + Vector3.up * (ConduitY - 0.3f), rot, Vector3.one, true) != null) T04Count("JunctionBox", 1);
            if (i == count - 1)
            {
                var wl = Put("WallLight", "4번 통로/벽등", wp + Vector3.up * LightY, rot, Vector3.one, true);
                if (wl != null) { Recolor(wl, "Emissive", mats["Emissive"]); T04Count("WallLight", 1); }
            }
        }
        else if (i == 0)
        {
            if (Put("SignPlate", "4번 통로/표지", wp + c.n * 0.035f + Vector3.up * 1.75f, rot, Vector3.one, true) != null) T04Count("SignPlate(글자 없음)", 1);
        }
    }

    // 세트 모델(Assets/Models/Set/<name>.fbx)을 놓고 슬롯 재질을 Play_* 세트 규칙으로 입힌다. 없으면 null.
    static GameObject PlaceSetModel(string name, string group, Vector3 pos, Quaternion rot, Vector3 scale)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SetDir + name + ".fbx");
        if (prefab == null) { T04Stat(name + " 모델 없음"); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, Group(group));
        go.name = name;
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.localScale = scale;
        foreach (var col in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++)
            {
                string n = ms[i] != null ? ms[i].name.ToLowerInvariant() : "";
                string file = n.StartsWith("trim") ? "Play_Trim" : n.StartsWith("emissive") ? "Play_SetGlow" : n.StartsWith("glass") ? "Play_Glass"
                    : n.StartsWith("dark") ? "Play_Dark" : n.StartsWith("cable") ? "Play_Cable" : n.StartsWith("warn") ? "Play_Warn" : "Play_SetBody";
                var m = AssetDatabase.LoadAssetAtPath<Material>(MatDir + file + ".mat");
                if (m == null) m = file == "Play_SetGlow" ? mats["Emissive"] : file == "Play_Dark" || file == "Play_Cable" ? mats["Dark"] : file == "Play_Warn" ? mats["Warn"] : mats["Trim"];
                ms[i] = m;
            }
            r.sharedMaterials = ms;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }
        return go;
    }

    // 출구 위 빛 판 정리: 출구 위 상자 안의 팀원 발광 렌더러는 끄고, 두 길의 팀원 조명(2.7)은 끄고(우리 등기구로 바꿈),
    // 4번 유리문 너머 호박빛(우리 빛, 2.2)은 0.8로 낮추고 문 바로 뒤로 당긴다.
    static void T04Lights(float xc, float z0, float exitZ, float floorY, float ceilY)
    {
        var top = new Bounds(new Vector3(xc, (floorY + 2.3f + ceilY + 0.2f) / 2f, exitZ - 0.4f), new Vector3(5.0f, (ceilY + 0.2f) - (floorY + 2.3f), 1.8f));
        var seen = new List<string>();
        int glowOff = 0;
        foreach (var r in mapRenderers)
        {
            if (r == null || !r.bounds.Intersects(top)) continue;
            var rs = r.bounds.size;
            if (Mathf.Max(rs.x, Mathf.Max(rs.y, rs.z)) > 12f) continue;
            bool emissive = r.sharedMaterials.Any(m => m != null && m.IsKeywordEnabled("_EMISSION"));
            string ln = r.name.ToLowerInvariant();
            bool glowName = ln.Contains("practical") || ln.Contains("diffuser") || ln.Contains("luminaire") || ln.Contains("light panel");
            seen.Add(r.name + (emissive ? "(발광)" : ""));
            if (emissive || glowName) { r.enabled = false; glowOff++; }
        }
        var lightNotes = new List<string>();
        var passage = new Bounds(new Vector3(xc, (floorY + ceilY) / 2f, (z0 + exitZ) / 2f), new Vector3(5.2f, ceilY - floorY + 1f, exitZ - z0 + 1.4f));
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (l == null || l.type == LightType.Directional || !passage.Contains(l.transform.position)) continue;
            if (IsOurs(l.transform))
            {
                if (l.name.Contains("유리문 너머"))
                {
                    lightNotes.Add($"우리 '{l.name}' {l.intensity}/{l.range}m → 0.8/2.8m, 문 뒤 1.0m로");
                    l.intensity = 0.8f; l.range = 2.8f;
                    var p = l.transform.position; l.transform.position = new Vector3(p.x, p.y, z0 + 1.0f);
                }
                continue;
            }
            lightNotes.Add($"팀원 '{l.name}' {l.intensity}/{l.range}m 끔");
            l.enabled = false;
        }
        // 두 길의 팀원 천장 발광 띠(Path L/R overhead practical)도 끈다(우리 등기구가 대신한다)
        foreach (var r in mapRenderers.Where(r => r != null && r.name.Contains("overhead practical") && r.bounds.Intersects(passage)))
        { r.enabled = false; glowOff++; seen.Add(r.name + "(길 천장 띠)"); }
        log.AppendLine($"  4번 출구 위 빛 판: 출구 위 상자에 걸린 팀원 렌더러 {string.Join(", ", seen.Distinct())}; 발광 {glowOff}개 끔. 빛: {(lightNotes.Count == 0 ? "(없음)" : string.Join(", ", lightNotes))}.");
    }

    // 출구 개구부에 격벽 문틀. 개구부 양옆을 레이로 재고(문틀 벽 두께 안에서), 기둥 안쪽 면을 개구부 가장자리에, 보 밑면을 개구부 윗선에.
    static void T04ExitPortal(float xc, float exitZ, float floorY, float ceilY)
    {
        var o = new Vector3(xc, floorY + 1.3f, exitZ + 0.1f);
        var hl = Cast(o, Vector3.left, 3f, true);
        var hr = Cast(o, Vector3.right, 3f, true);
        var ht = Cast(o, Vector3.up, 4f, true);
        if (!hl.ok || !hr.ok) { log.AppendLine("  4번 출구 문틀: 개구부 양옆을 못 재서 건너뛴다."); return; }
        float eL = hl.point.x, eR = hr.point.x, openTop = ht.ok ? ht.point.y : floorY + 2.43f;
        float wallMid = exitZ + 0.11f;   // 맵의 출구 문설주(Transition 02 jamb) 두께 0.22m의 가운데
        var pillar = AssetDatabase.LoadAssetAtPath<GameObject>(SetDir + "PortalPillar.fbx");
        var header = AssetDatabase.LoadAssetAtPath<GameObject>(SetDir + "PortalHeader.fbx");
        var sill = AssetDatabase.LoadAssetAtPath<GameObject>(SetDir + "PortalSill.fbx");
        if (pillar == null || header == null || sill == null) { log.AppendLine("  4번 출구 문틀: Portal 모델이 없어 건너뛴다."); return; }
        float sy = Mathf.Clamp((ceilY - floorY) / 3.30f, 0.95f, 1.12f);
        int made = 0;
        foreach (int side in new[] { -1, 1 })
        {
            // 모델의 통로 쪽 면이 -X: 오른쪽(+x)은 그대로, 왼쪽은 X를 뒤집는다(PlayBend와 같은 방식)
            var go = PlaceSetModel("PortalPillar", "4번 통로/출구 문틀", new Vector3(side > 0 ? eR : eL, floorY, wallMid), Quaternion.identity, new Vector3(side > 0 ? 1f : -1f, sy, 1f));
            if (go == null) continue;
            var b = BoundsOf(go);
            float dx = side > 0 ? eR - b.min.x : eL - b.max.x;
            go.transform.position += new Vector3(dx, floorY - b.min.y, wallMid - b.center.z);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false; // 음수 스케일: 정적 배칭 끔
            b = BoundsOf(go);
            string why = Blocked(b, 0.0f);
            if (why != null) { Object.DestroyImmediate(go); log.AppendLine($"  4번 출구 문틀 {(side > 0 ? "오른" : "왼")}쪽 기둥: {why}로 뺐다."); continue; }
            made++;
        }
        float span = eR - eL;
        var hd = PlaceSetModel("PortalHeader", "4번 통로/출구 문틀", new Vector3(xc, openTop, wallMid), Quaternion.identity, Vector3.one);
        if (hd != null)
        {
            var b = BoundsOf(hd);
            float sx = Mathf.Clamp((span + 1.2f) / Mathf.Max(0.01f, b.size.x), 0.9f, 1.1f);
            hd.transform.localScale = new Vector3(sx, 1f, 1f);
            b = BoundsOf(hd);
            hd.transform.position += new Vector3(xc - b.center.x, openTop - b.min.y, wallMid - b.center.z);
            made++;
            var lampAt = FindDeep(hd.transform, "Lamp");
            var lg = new GameObject("출구 문틀 표시등 빛");
            lg.transform.SetParent(lampAt != null ? lampAt : hd.transform, false);
            if (lampAt == null) lg.transform.position = new Vector3(xc, openTop - 0.06f, wallMid);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point; l.color = CoolWhite; l.intensity = 0.35f; l.range = 2.8f; l.shadows = LightShadows.None;
        }
        var sl = PlaceSetModel("PortalSill", "4번 통로/출구 문틀", new Vector3(xc, floorY, wallMid), Quaternion.identity, Vector3.one);
        if (sl != null)
        {
            var b = BoundsOf(sl);
            float sx = Mathf.Clamp((span + 1.2f) / Mathf.Max(0.01f, b.size.x), 0.9f, 1.1f);
            sl.transform.localScale = new Vector3(sx, 1f, 1f);
            b = BoundsOf(sl);
            sl.transform.position += new Vector3(xc - b.center.x, floorY + 0.001f - b.min.y, wallMid - b.center.z);
            made++;
        }
        T04Count("출구 문틀 부품", made);
        log.AppendLine($"  4번 출구 문틀: 개구부 x {eL:F2}~{eR:F2}(폭 {span:F2}m), 윗선 {openTop:F2}, 벽 가운데 z {wallMid:F2}, 부품 {made}개(기둥 높이 x{sy:F2}).");
    }

    // ================= 개발자 방 =================
    // 팀원이 만든 작은 사무실(Office_Room 덩어리 메시, 로비 쪽 창구 파사드 Office_01)을 뉴스 보는 방으로 차린다.
    // 앉는 자리: 키보드가 있는 책상의 모니터(창구 쪽 두 대가 아닌 것). 시점은 의자에 앉은 눈높이에서 모니터를 비스듬히 보고,
    // 화면 한쪽으로 방 안(선반, 서류, 멀리 창구와 뿌연 유리)이 깊이 있게 걸리게 창구 쪽으로 조금 돌린다.
    // 밤의 방: 방 안 팀원 조명·발광은 사본에서 0.15배, 책상 호박빛 스탠드와 모니터 빛. 창구 창은 뿌연 유리와 블라인드 살.
    const float DevEye = 1.18f, DevYaw = 12f, DevTurn = 8f, DevDimRoom = 0.15f, DevDimLobby = 0.4f;

    static void BuildDevRoom()
    {
        var old = rootT.Find("개발자 방");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        if (!hasDevRoom) { log.AppendLine("  개발자 방: 'Office_Room' 메시를 못 찾아 만들지 않았다(뉴스는 전체 화면)."); return; }
        var rb = devRoomR.bounds;
        bool In(Renderer r) => r != null && rb.Contains(r.bounds.center);
        var inRoom = mapRenderers.Where(In).ToList();
        var keyboard = inRoom.FirstOrDefault(r => r.name.StartsWith("Prop_Keyboard"));
        var monitors = inRoom.Where(r => r.name.StartsWith("Monitor")).ToList();
        if (monitors.Count == 0) { log.AppendLine("  개발자 방: 방 안에 모니터가 없어 만들지 않았다."); return; }
        Vector3 winC = devFacadeR != null ? devFacadeR.bounds.center : rb.max;
        var desk = keyboard != null ? monitors.OrderBy(m => Vector3.Distance(m.bounds.center, keyboard.bounds.center)).First()
                                    : monitors.OrderByDescending(m => Vector3.Distance(m.bounds.center, winC)).First();
        var counterMons = monitors.Where(m => m != desk).ToList();
        var chair = inRoom.Where(r => r.name.StartsWith("Chair")).OrderBy(r => Vector3.Distance(r.bounds.center, desk.bounds.center)).FirstOrDefault();
        var winDir = Flat(winC - desk.bounds.center);
        log.AppendLine($"  개발자 방: 방 '{devRoomR.name}' {V(rb.min)}~{V(rb.max)}, 창구 파사드 '{(devFacadeR != null ? devFacadeR.name : "-")}', " +
                       $"책상 모니터 '{desk.name}' 크기 {V(desk.bounds.size)}, 키보드 '{(keyboard != null ? keyboard.name : "-")}', 의자 '{(chair != null ? chair.name : "-")}', 창구 모니터 {string.Join(", ", counterMons.Select(m => m.name))}");

        var root = new GameObject("개발자 방").transform;
        root.SetParent(rootT, false);
        Vector3 viewerSide = chair != null ? chair.bounds.center : desk.bounds.center - winDir * 0.8f;
        viewerSide.y = desk.bounds.center.y;
        var screen = PlayProps.ScreenOn(root, desk.transform, viewerSide);
        if (screen == null) { Object.DestroyImmediate(root.gameObject); log.AppendLine("  개발자 방: 책상 모니터에 화면을 못 붙여 만들지 않았다."); return; }
        var S = screen.transform.position;
        var N = Flat(-screen.transform.forward);
        log.AppendLine($"  개발자 방 화면: 가로 {screen.Width:F2}m 세로 {screen.Height:F2}m" + (screen.Width < 0.5f ? " (0.5m보다 좁다)" : "") + $", 가운데 {V(S)}, 법선 {V(N)}");

        // 바닥
        float floorY = rb.min.y + 0.04f;
        var fh = Cast(new Vector3(S.x, S.y, S.z) + N * 1.0f, Vector3.down, 3f, true);
        if (fh.ok && fh.normal.y > 0.9f && fh.point.y < S.y - 0.5f) floorY = fh.point.y;

        // 시점: 모니터 법선을 ±12도 돌린 두 후보 중 창구 쪽을 더 보는 쪽(막히면 다른 쪽)
        float d = Mathf.Clamp(screen.Width / 0.74f, 0.75f, 0.9f); // 세로 55도·16:9에서 가로 약 40%
        Vector3 V0 = Vector3.zero; float best = float.MinValue; bool found = false;
        foreach (float yaw in new[] { DevYaw, -DevYaw })
        {
            var dir = Quaternion.AngleAxis(yaw, Vector3.up) * N;
            var v = S + dir * d; v.y = floorY + DevEye;
            var from = S + N * 0.06f;
            var seg = v - from;
            var h = Cast(from, seg, seg.magnitude, true);
            bool blocked = h.ok && !(chair != null && (h.t == chair.transform || h.t.IsChildOf(chair.transform)));
            float score = Vector3.Dot(Flat(S - v), winDir) - (blocked ? 10f : 0f);
            if (score > best) { best = score; V0 = v; found = true; }
        }
        if (!found) V0 = S + N * d;
        var look = (S + Vector3.down * 0.05f) - V0;
        var fA = Quaternion.AngleAxis(DevTurn, Vector3.up) * look;
        var fB = Quaternion.AngleAxis(-DevTurn, Vector3.up) * look;
        var fwd = Vector3.Dot(Flat(fA), winDir) >= Vector3.Dot(Flat(fB), winDir) ? fA : fB; // 모니터는 화면 한쪽, 반대쪽으로 방 안 깊이
        var vp = new GameObject("ViewPoint").transform;
        vp.SetParent(root, false);
        vp.SetPositionAndRotation(V0, Quaternion.LookRotation(fwd, Vector3.up));
        float frac = screen.Width / (2f * Mathf.Tan(27.5f * Mathf.Deg2Rad) * (16f / 9f) * Vector3.Distance(V0, S));
        log.AppendLine($"  개발자 방 시점 {V(V0)} (바닥 위 {DevEye}m, 모니터에서 {Vector3.Distance(V0, S):F2}m, 법선에서 {DevYaw}도, 창구 쪽으로 {DevTurn}도 더 돌림), FOV 55, 모니터 가로 약 {frac * 100f:F0}%");

        // 의자를 앉은 자리 밑으로(사본 씬의 팀원 의자를 옮긴다). 카메라가 등받이 안에 들어가지 않게 시점보다 0.15m 뒤.
        if (chair != null)
        {
            var back = Flat(V0 - S);
            var want = new Vector3(V0.x, 0f, V0.z) + back * 0.15f;
            var cb = chair.bounds.center;
            chair.transform.position += new Vector3(want.x - cb.x, 0f, want.z - cb.z);
            log.AppendLine($"  의자 '{chair.name}'를 시점 밑으로 옮겼다({V(cb)} → {V(chair.bounds.center)}).");
        }

        // 빛: 모니터 빛, 책상 호박빛 스탠드(모니터에서 키보드 쪽 책상 끝, 책상 위 0.45m)
        var lights = new List<Light>();
        lights.Add(DevLight(root, "모니터 빛", S + N * 0.25f, CoolWhite, 1.2f, 2.5f));
        float deskTop = keyboard != null ? keyboard.bounds.max.y : desk.bounds.min.y;
        var along = Vector3.Cross(Vector3.up, N).normalized;
        if (keyboard != null && Vector3.Dot(keyboard.bounds.center - S, along) < 0f) along = -along;
        var lampPos = new Vector3(S.x, deskTop + 0.45f, S.z) + along * 0.9f - N * 0.1f;
        lights.Add(DevLight(root, "책상 스탠드", lampPos, Amber, 1.6f, 2.2f));

        var dev = root.gameObject.AddComponent<DevRoom>();
        dev.ViewPoint = vp;
        dev.ViewFov = 55f;
        dev.Screen = screen;
        dev.ScreenLights = lights.ToArray();

        // 밤의 방: 방 안 팀원 조명 0.15배, 로비 쪽 창 가까이 조명 0.4배
        int dimRoom = 0, dimLobby = 0;
        var roomBox = rb; roomBox.Expand(new Vector3(0.2f, 1.4f, 0.2f));
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (l == null || IsOurs(l.transform) || l.type == LightType.Directional) continue;
            var p = l.transform.position;
            if (roomBox.Contains(p)) { l.intensity *= DevDimRoom; dimRoom++; }
            else if (devFacadeR != null && p.x > devFacadeR.bounds.max.x && Vector3.Distance(new Vector3(p.x, winC.y, p.z), winC) < 5f) { l.intensity *= DevDimLobby; dimLobby++; }
        }
        // 방 안 발광 재질(천장등·간접 조명 띠)도 0.15배 사본으로
        int dimMats = 0;
        var dimCache = new Dictionary<Material, Material>();
        foreach (var r in inRoom)
        {
            if (counterMons.Contains(r) || r == desk) continue;
            var arr = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < arr.Length; i++)
            {
                var m = arr[i];
                if (m == null || !m.IsKeywordEnabled("_EMISSION") || !m.HasProperty("_EmissionColor")) continue;
                if (!dimCache.TryGetValue(m, out var dm))
                {
                    dm = MatAsset("Room_Dim_" + m.name, x =>
                    {
                        x.shader = m.shader;
                        x.CopyPropertiesFromMaterial(m);
                        x.EnableKeyword("_EMISSION");
                        x.SetColor("_EmissionColor", m.GetColor("_EmissionColor") * DevDimRoom);
                    });
                    dimCache[m] = dm;
                }
                arr[i] = dm; changed = true; dimMats++;
            }
            if (changed) r.sharedMaterials = arr;
        }
        // 창구 모니터 두 대는 꺼진 화면
        var off = MatAsset("Room_ScreenOff", m => Plain(m, new Color(0.012f, 0.014f, 0.018f), 0.85f, 0f));
        foreach (var r in counterMons)
        {
            var arr = r.sharedMaterials;
            for (int i = 0; i < arr.Length; i++)
                if (arr[i] != null && (arr[i].name.Contains("Monitor") || arr[i].IsKeywordEnabled("_EMISSION"))) arr[i] = off;
            r.sharedMaterials = arr;
        }
        log.AppendLine($"  개발자 방 빛: 모니터 빛 흰 1.2/2.5m, 스탠드 호박 1.6/2.2m {V(lampPos)}. 방 안 팀원 조명 {dimRoom}개 x{DevDimRoom}, 발광 재질 {dimMats}칸 x{DevDimRoom}, 창 밖 로비 조명 {dimLobby}개 x{DevDimLobby}, 창구 모니터 {counterMons.Count}대 끔.");

        FrostDevWindow(root, inRoom, floorY);
        log.AppendLine("  개발자 방은 본 동선(입구 복도 z > 2.4) 밖 로비 쪽이라 문은 그대로 둔다. 창 구멍은 뿌연 유리 판의 콜라이더로 막는다.");
    }

    static Light DevLight(Transform root, string name, Vector3 pos, Color c, float intensity, float range)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        go.transform.position = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = c;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        return l;
    }

    // 창구 창: 맵에는 유리 오브젝트가 없고 구멍이다. 로비 쪽에서 파사드로 촘촘히 레이를 쏴 파사드에 안 맞는 곳을 창 구멍으로 잡고,
    // 그 자리에 뿌연 유리 판(Room_Frosted, 짙은 남회색 알파 0.9, 거칠게)과 그 바깥에 기울인 블라인드 살을 댄다.
    // 방 안의 다른 유리(이름·재질에 glass/pane)는 같은 뿌연 유리로 바꾼다.
    static void FrostDevWindow(Transform root, List<Renderer> inRoom, float floorY)
    {
        var frosted = MatAsset("Room_Frosted", m =>
        {
            Plain(m, new Color(0.08f, 0.09f, 0.115f), 0.18f, 0f);
            var c = new Color(0.08f, 0.09f, 0.115f, 0.9f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("ShadowCaster", false);
        });
        var glassNames = new List<string>();
        foreach (var r in inRoom)
        {
            var arr = r.sharedMaterials;
            bool g = false;
            for (int i = 0; i < arr.Length; i++)
                if (arr[i] != null && (arr[i].name.ToLowerInvariant().Contains("glass") || r.name.ToLowerInvariant().Contains("pane"))) { arr[i] = frosted; g = true; }
            if (g) { r.sharedMaterials = arr; glassNames.Add(r.name); }
        }

        if (devFacadeR == null) { log.AppendLine("  개발자 방 유리: 창구 파사드를 못 찾아 창 판을 대지 않았다. 바꾼 유리 " + glassNames.Count); return; }
        var fb = devFacadeR.bounds;
        // 파사드의 얇은 축 = 창 법선. 방 중심 반대쪽이 로비.
        bool alongX = fb.size.x < fb.size.z;
        var nOut = alongX ? new Vector3(Mathf.Sign(fb.center.x - devRoomR.bounds.center.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(fb.center.z - devRoomR.bounds.center.z));
        var lat = alongX ? Vector3.forward : Vector3.right;
        float thick = alongX ? fb.size.x : fb.size.z;
        float lMin = Vector3.Dot(fb.min, lat), lMax = Vector3.Dot(fb.max, lat);
        float outer = Vector3.Dot(fb.center, nOut) + thick / 2f;
        float minL = float.MaxValue, maxL = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        int open = 0;
        for (float l = lMin + 0.05f; l <= lMax - 0.05f; l += 0.1f)
            for (float y = floorY + 1.0f; y <= floorY + 2.9f; y += 0.1f)
            {
                // 로비 쪽 0.3m 밖에서 방 쪽으로(nOut 성분은 부호를 곱해 실제 좌표로)
                var o = alongX ? new Vector3((outer + 0.3f) * nOut.x, y, l) : new Vector3(l, y, (outer + 0.3f) * nOut.z);
                var h = Cast(o, -nOut, thick + 0.4f, true);
                bool facade = h.ok && (h.t == devFacadeR.transform || h.t.IsChildOf(devFacadeR.transform));
                if (facade) continue;
                open++;
                minL = Mathf.Min(minL, l); maxL = Mathf.Max(maxL, l); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
        if (open < 20 || maxL - minL < 0.4f || maxY - minY < 0.3f)
        {
            log.AppendLine($"  개발자 방 유리: 창 구멍을 레이로 못 잡았다(열린 표본 {open}). 바꾼 유리 {glassNames.Count}: {string.Join(", ", glassNames)}");
            return;
        }
        float w = maxL - minL + 0.12f, hgt = maxY - minY + 0.12f;
        float lc = (minL + maxL) / 2f, yc = (minY + maxY) / 2f;
        float inner = outer - thick;
        float paneN = inner + 0.09f;                         // 관찰실 창과 같은 깊이(파사드 안쪽 면에서 0.09m)
        Vector3 At(float nn, float ll, float yy) => alongX ? new Vector3(nn * nOut.x, yy, ll) : new Vector3(ll, yy, nn * nOut.z);
        var rotP = Quaternion.LookRotation(nOut, Vector3.up);

        var pane = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pane.name = "뿌연 창 유리";
        pane.transform.SetParent(root, false);
        pane.transform.SetPositionAndRotation(At(paneN, lc, yc), rotP);
        pane.transform.localScale = new Vector3(w, hgt, 0.012f);
        pane.GetComponent<Renderer>().sharedMaterial = frosted;
        pane.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        pane.isStatic = true;

        // 블라인드 살: 유리 바깥 0.04m, 7cm 간격, 25도 기울임
        int slats = 0;
        var slatMat = mats.TryGetValue("Dark", out var dk) ? dk : frosted;
        for (float yy = minY + 0.03f; yy <= maxY; yy += 0.07f)
        {
            var sl = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sl.name = "블라인드 살";
            Object.DestroyImmediate(sl.GetComponent<Collider>());
            sl.transform.SetParent(pane.transform.parent, false);
            sl.transform.SetPositionAndRotation(At(paneN + 0.04f, lc, yy), rotP * Quaternion.Euler(25f, 0f, 0f));
            sl.transform.localScale = new Vector3(w, 0.05f, 0.006f);
            var sr = sl.GetComponent<Renderer>();
            sr.sharedMaterial = slatMat;
            sr.shadowCastingMode = ShadowCastingMode.Off;
            sl.isStatic = true;
            slats++;
        }
        log.AppendLine($"  개발자 방 유리: 창 구멍 {w:F2}x{hgt:F2}m (바닥 위 {minY - floorY:F2}~{maxY - floorY:F2}m)에 Room_Frosted 판(짙은 남회색 알파 0.9, 매끈함 0.18) + 블라인드 살 {slats}줄. 방 안 유리 바꿈 {glassNames.Count}: {string.Join(", ", glassNames)}");
    }

    // ================= 팀원 소품 복제 =================
    static void FindTeamSources()
    {
        Renderer Find(Func<Renderer, bool> match) =>
            mapRenderers.FirstOrDefault(r => r is MeshRenderer && r.GetComponent<MeshFilter>() != null && r.GetComponent<MeshFilter>().sharedMesh != null && match(r));
        bool Base(Renderer r, string b) => Regex.IsMatch(r.name, "^" + Regex.Escape(b) + @"([ _]?\d+)?$");
        srcPoster = Find(r => Base(r, "Poster"));
        srcFusebox = Find(r => Base(r, "Fusebox"));
        srcBench = Find(r => Base(r, "Bench_01_Low") || Base(r, "Bench"));
        srcBin = Find(r => Base(r, "Bin"));
        srcServer = Find(r => Base(r, "Server"));
        srcExtinguisher = Find(r => Base(r, "Prop_FireExtinguisher"));
        srcPipe = Find(r => Base(r, "Pipe") && r.bounds.size.y < 0.25f && Mathf.Max(r.bounds.size.x, r.bounds.size.z) > 1.3f && Mathf.Min(r.bounds.size.x, r.bounds.size.z) < 0.25f);

        assetLog.AppendLine();
        assetLog.AppendLine("## 복제에 쓰는 팀원 소품");
        assetLog.AppendLine("역할\t이름\t크기(x,y,z)\t재질");
        foreach (var (role, r) in new[] { ("포스터", srcPoster), ("배전함", srcFusebox), ("벤치", srcBench), ("휴지통", srcBin), ("배관", srcPipe), ("서버", srcServer), ("소화기", srcExtinguisher) })
            assetLog.AppendLine(r == null ? role + "\t(씬에 없음)" : $"{role}\t{r.name}\t{V(r.bounds.size)}\t{string.Join(",", r.sharedMaterials.Select(m => m != null ? m.name : "-"))}");

        // 씬 전체 목록(이름 뿌리별 개수, 예시 크기, 재질)
        assetLog.AppendLine();
        assetLog.AppendLine("## 씬의 팀원 메시(이름 뿌리별)");
        assetLog.AppendLine("개수\t이름\t예시 크기\t재질\t텍스처 있음");
        foreach (var g in mapRenderers.Where(r => r is MeshRenderer).GroupBy(r => Regex.Replace(r.name, @"([ _]?\d+)$", "")).OrderByDescending(g => g.Count()).Take(160))
        {
            var r = g.First();
            bool tex = r.sharedMaterials.Any(m => m != null && m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null);
            assetLog.AppendLine($"{g.Count()}\t{g.Key}\t{V(r.bounds.size)}\t{string.Join(",", r.sharedMaterials.Select(m => m != null ? m.name : "-"))}\t{(tex ? "예" : "아니오")}");
        }
    }

    static GameObject Clone(Renderer src, string group, Vector3 srcFacing, Vector3 wantFacing, float scaleMul, bool keepCollider)
    {
        var go = Object.Instantiate(src.gameObject);
        go.name = src.name + " 복제";
        go.SetActive(true);
        go.transform.SetParent(Group("팀원 소품/" + group), false);
        float yaw = Vector3.SignedAngle(Flat(srcFacing), Flat(wantFacing), Vector3.up);
        go.transform.SetPositionAndRotation(src.transform.position, Quaternion.AngleAxis(yaw, Vector3.up) * src.transform.rotation);
        go.transform.localScale = src.transform.lossyScale * scaleMul;
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
        if (!keepCollider)
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
        cloneStats[group] = cloneStats.TryGetValue(group, out int c) ? c + 1 : 1;
        return go;
    }

    static Bounds BoundsOf(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized; }

    // 벽에 붙는 원본의 "등" 쪽: 얇은 수평 축의 양쪽으로 쏴서 더 가까이 맞는 쪽.
    static Vector3 BackOf(Renderer r)
    {
        var b = r.bounds;
        var thin = b.size.x < b.size.z ? Vector3.right : Vector3.forward;
        float dp = FreeDist(b.center, thin, r.transform), dm = FreeDist(b.center, -thin, r.transform);
        return dp <= dm ? thin : -thin;
    }

    // 바닥에 놓는 원본의 "앞" 쪽: 네 방향 중 가장 멀리 비어 있는 쪽.
    static Vector3 OpenSideOf(Renderer r)
    {
        var c = r.bounds.center;
        Vector3 best = Vector3.forward; float bd = -1f;
        foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
        {
            float f = FreeDist(c, d, r.transform);
            if (f > bd) { bd = f; best = d; }
        }
        return best;
    }

    static float FreeDist(Vector3 from, Vector3 dir, Transform self)
    {
        if (!usePhysics) return 99f;
        float best = 99f;
        foreach (var h in Physics.RaycastAll(from, dir, 6f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform == self || h.collider.transform.IsChildOf(self)) continue;
            best = Mathf.Min(best, h.distance);
        }
        return best;
    }

    // 벽 칸 앞면(wallFront, 높이 y)에 등을 대고 붙인다. 겹치면 지우고 null.
    static GameObject OnWall(Renderer src, string group, Vector3 wallFront, Vector3 n, Vector3 t, float y, float scaleMul)
    {
        if (src == null) return null;
        var go = Clone(src, group, -BackOf(src), n, scaleMul, false);
        var b = BoundsOf(go);
        var target = new Vector3(wallFront.x, y, wallFront.z) + n * (Ext(b, n) + 0.006f);
        go.transform.position += target - b.center;
        return Keep(go, group, 0.05f);
    }

    // 바닥에 놓는다. along이 있으면 긴 축을 그 방향으로.
    static GameObject OnFloor(Renderer src, string group, Vector3 floorPoint, Vector3 facing, bool keepCollider, Vector3? along = null)
    {
        if (src == null) return null;
        Vector3 srcFace = OpenSideOf(src);
        if (along.HasValue)
        {
            var sb = src.bounds;
            srcFace = sb.size.x >= sb.size.z ? Vector3.right : Vector3.forward; // 긴 축
            facing = along.Value;
        }
        var go = Clone(src, group, srcFace, facing, 1f, keepCollider);
        var b = BoundsOf(go);
        go.transform.position += new Vector3(floorPoint.x - b.center.x, floorPoint.y + 0.002f - b.min.y, floorPoint.z - b.center.z);
        return Keep(go, group, 0.1f);
    }

    static GameObject Keep(GameObject go, string group, float margin)
    {
        var b = BoundsOf(go);
        string why = Blocked(b, margin);
        if (why == null && doorZs.Any(dz => Mathf.Abs(dz - b.center.z) < DoorBand && b.center.x > -6f)) why = "문 앞";
        if (why != null)
        {
            Object.DestroyImmediate(go);
            cloneStats[group] = cloneStats[group] - 1;
            Skip("팀원 소품 " + why);
            return null;
        }
        return go;
    }

    static void DressTeamProps()
    {
        // 복도: 맨벽 칸마다 포스터·배전함을 번갈아, 20m쯤마다 벤치와 휴지통, -x 벽 키트 칸의 천장 가까이 배관 두 줄.
        int alt = 0;
        foreach (var c in corridorCells.Where(c => !c.module && !c.behind && c.blank))
        {
            var front = c.wp + c.n * 0.004f;
            if (alt++ % 2 == 0) OnWall(srcPoster, "복도 포스터", front, c.n, c.t, c.floorY + 1.55f, 1.8f);
            else OnWall(srcFusebox, "복도 배전함", front, c.n, c.t, c.floorY + 1.45f, 1f);
        }
        float lastBench = float.MinValue;
        var stationPts = Stations().Select(s => s.transform.position).ToList();
        foreach (var c in corridorCells.Where(c => c.side < 0).OrderBy(c => c.wp.z))
        {
            if (c.wp.z - lastBench < 20f) continue;
            if (stationPts.Any(p => Vector3.Distance(new Vector3(p.x, c.wp.y, p.z), c.wp) < 3.2f)) continue;
            var fp = c.wp + c.n * (c.depth + 0.32f);
            var bench = OnFloor(srcBench, "복도 벤치", fp, c.n, true, c.t);
            if (bench == null) continue;
            lastBench = c.wp.z;
            OnFloor(srcBin, "복도 휴지통", fp + c.t * 1.2f, c.n, false);
        }
        if (srcPipe != null)
        {
            var pb = srcPipe.bounds;
            Vector3 pipeLong = pb.size.x >= pb.size.z ? Vector3.right : Vector3.forward;
            foreach (var c in corridorCells.Where(c => c.side < 0 && !c.module))
                foreach (float dy in new[] { 0.2f, 0.36f })
                {
                    var p = new Vector3(c.wp.x, c.ceilY - dy, c.wp.z) + c.n * 0.14f;
                    if (NearFixture(new Bounds(p, new Vector3(0.3f, 0.2f, 1.6f)))) { Skip("배관: 천장 조명기구"); continue; }
                    var go = Clone(srcPipe, "복도 배관", pipeLong, c.t, 1f, false);
                    var b = BoundsOf(go);
                    go.transform.position += p - b.center;
                    Keep(go, "복도 배관", 0.02f);
                }
        }

        // 방: 서버실은 안쪽 벽 앞과 양 옆 벽 안쪽 4m에 팀원 서버(MI_Cold_Server_01)를 7단으로 쌓은 더미, 선로 방은 벽 키트 칸에 배전함.
        foreach (var room in rooms)
        {
            if (room.servers && srcServer != null)
            {
                int stacks = 0;
                Vector3 srcFace = OpenSideOf(srcServer);
                foreach (var c in room.cells.Where(c => c.side == 10 || ((c.side == 12 || c.side == 13) && c.wp.x < room.box.min.x + 4.5f)))
                {
                    if (stacks >= 16) break;
                    foreach (float off in new[] { -0.3f, 0.3f })
                    {
                        var basePt = c.wp + c.n * (c.depth + 0.32f) + c.t * off;
                        if (ServerStack(srcServer, srcFace, basePt, c.n, room.label)) stacks++;
                    }
                }
                log.AppendLine($"  방 '{room.label}': 팀원 서버 더미 {stacks}개(7단).");
            }
            if (!room.servers)
            {
                int k = 0;
                foreach (var c in room.cells.Where(c => !c.module))
                    if (k++ % 3 == 1) OnWall(srcFusebox, "방 배전함", c.wp + c.n * 0.034f, c.n, c.t, c.floorY + 1.45f, 1f);
            }
        }
    }

    static bool ServerStack(Renderer src, Vector3 srcFace, Vector3 basePt, Vector3 facing, string room)
    {
        var sb = src.bounds;
        float unitH = sb.size.y + 0.015f;
        var test = new Bounds(basePt + Vector3.up * (unitH * 3.5f), new Vector3(0.5f, unitH * 7f, 0.5f));
        string why = Blocked(test, 0.1f);
        if (why != null) { Skip("서버 더미 " + why); return false; }
        for (int i = 0; i < 7; i++)
        {
            var go = Clone(src, "서버 더미", srcFace, facing, 1f, false);
            var b = BoundsOf(go);
            go.transform.position += new Vector3(basePt.x - b.center.x, basePt.y + i * unitH + 0.002f - b.min.y, basePt.z - b.center.z);
        }
        return true;
    }

    // ================= 맨벽 질감 시험 =================
    // 복도 벽 재질은 MI_RoomFlow_SoftWall(텍스처 없는 단색)이다. 벽 메시 UV가 면마다 0~1이라 타일 재질을 그대로 입히면 늘어난다.
    // 시험: 입구 복도 '01 Entry Corridor left wall'(+x 쪽, 단말 쪽 벽) 하나에만, MI_Cold_Fond_Wall_01_Masked 사본의
    // 오른쪽 콘크리트 띠(u 0.67~1.0)만 쓰도록 타일링 0.3·오프셋 0.69를 준 재질 Kit_WallTest를 입힌다.
    static void TestWallTexture()
    {
        var walls = mapRenderers.Where(r => r.name.ToLowerInvariant().Contains("wall") && r.name.ToLowerInvariant().Contains("corridor")).ToList();
        var byMat = walls.GroupBy(r => r.sharedMaterial != null ? r.sharedMaterial.name : "-")
            .Select(g => $"{g.Key} {g.Count()}개(텍스처 {(g.First().sharedMaterial != null && g.First().sharedMaterial.HasProperty("_BaseMap") && g.First().sharedMaterial.GetTexture("_BaseMap") != null ? "있음" : "없음")})");
        log.AppendLine("  복도 벽 재질: " + string.Join(", ", byMat));
        var target = walls.FirstOrDefault(r => r.name == "01 Entry Corridor left wall");
        var src = FindTeamMaterial("MI_Cold_Fond_Wall_01_Masked");
        if (target == null || src == null) { log.AppendLine("  벽 질감 시험: 대상 벽이나 원본 재질이 없어 건너뜀."); return; }
        var m = MatAsset("Kit_WallTest", mm =>
        {
            mm.shader = src.shader;
            mm.CopyPropertiesFromMaterial(src);
            var wall = target.sharedMaterial != null && target.sharedMaterial.HasProperty("_BaseColor") ? target.sharedMaterial.GetColor("_BaseColor") : new Color(0.3f, 0.315f, 0.34f);
            if (mm.HasProperty("_BaseColor")) mm.SetColor("_BaseColor", new Color(Mathf.Min(1f, wall.r * 1.9f), Mathf.Min(1f, wall.g * 1.9f), Mathf.Min(1f, wall.b * 1.9f), 1f));
            mm.SetTextureScale("_BaseMap", new Vector2(0.3f, 1f));
            mm.SetTextureOffset("_BaseMap", new Vector2(0.69f, 0f));
            if (mm.HasProperty("_MainTex")) { mm.SetTextureScale("_MainTex", new Vector2(0.3f, 1f)); mm.SetTextureOffset("_MainTex", new Vector2(0.69f, 0f)); }
            mm.DisableKeyword("_EMISSION");
            if (mm.HasProperty("_EmissionColor")) mm.SetColor("_EmissionColor", Color.black);
        });
        var arr = target.sharedMaterials;
        for (int i = 0; i < arr.Length; i++) arr[i] = m;
        target.sharedMaterials = arr;
        log.AppendLine($"  벽 질감 시험: '{target.name}'에만 Kit_WallTest(MI_Cold_Fond_Wall_01_Masked 사본, 콘크리트 띠 u 0.69~0.99, 색 = 벽색 x1.9)를 입혔다. 벽 UV는 면마다 0~1이라 8.5m에 한 장이 늘어난다.");
    }

    // ---------- 놓기 ----------
    static Transform Group(string path)
    {
        if (groups.TryGetValue(path, out var g) && g != null) return g;
        var parent = dressRoot;
        foreach (var part in path.Split('/'))
        {
            var child = parent.Find(part);
            if (child == null)
            {
                child = new GameObject(part).transform;
                child.SetParent(parent, false);
            }
            parent = child;
        }
        groups[path] = parent;
        return parent;
    }

    static Bounds PartBounds(string kitName, Vector3 pos, Quaternion rot, Vector3 scale)
    {
        var (size, origin) = Dims[kitName];
        var c = origin == Origin.Bottom ? new Vector3(0f, size.y / 2f, size.z / 2f) : new Vector3(0f, 0f, size.z / 2f);
        var m = Matrix4x4.TRS(pos, rot, scale);
        var b = new Bounds(m.MultiplyPoint3x4(c), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            var corner = c + Vector3.Scale(size / 2f, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            b.Encapsulate(m.MultiplyPoint3x4(corner));
        }
        return b;
    }

    // 지켜야 할 곳과 겹치면 이유를 돌려준다.
    static string Blocked(Bounds b, float margin)
    {
        if (hasDevRoom && devRoomBox.Intersects(b)) return "개발자 방";
        var eb = b;
        eb.Expand(margin * 2f);
        foreach (var r in propRends)
        {
            if (r == null || !r.bounds.Intersects(eb)) continue;
            if (TouchesMesh(r, eb)) return "우리 소품과 겹침";
        }
        foreach (var (a, e) in sightLines)
        {
            var d = e - a;
            float len = d.magnitude;
            if (len < 0.01f) continue;
            if (b.IntersectRay(new Ray(a, d / len), out float t) && t < len) return "과제 시선";
        }
        return null;
    }

    // 월드 상자 wb가 렌더러의 메시와 닿는가: 상자를 메시 로컬로 옮겨 로컬 바운드와 겹치는지(상자 모양 메시는 이것으로 끝),
    // 정점이 많은 메시는 상자 안에 정점이 하나라도 있는지.
    static bool TouchesMesh(Renderer r, Bounds wb)
    {
        var mf = r.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return true;
        var mesh = mf.sharedMesh;
        var w2l = r.transform.worldToLocalMatrix;
        var c = wb.center; var ex = wb.extents;
        var lb = new Bounds(w2l.MultiplyPoint3x4(c), Vector3.zero);
        for (int i = 0; i < 8; i++)
            lb.Encapsulate(w2l.MultiplyPoint3x4(c + Vector3.Scale(ex, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
        if (!lb.Intersects(mesh.bounds)) return false;
        if (mesh.vertexCount <= 64) return true;
        if (!vertCache.TryGetValue(mesh, out var vs)) { vs = mesh.vertices; vertCache[mesh] = vs; }
        var l2w = r.transform.localToWorldMatrix;
        foreach (var v in vs) if (wb.Contains(l2w.MultiplyPoint3x4(v))) return true;
        return false;
    }

    static void NoteEntry(Vector3 pos, string what)
    {
        if (ZoneAt(pos.z) == Zone.Entry) entryNotes.Add($"{(pos.x > -3.15f ? "+x" : "-x")} z{pos.z:F1} {what}");
    }

    // 벽·바닥·천장 부품(고정, Static)
    static GameObject Put(string kitName, string group, Vector3 pos, Quaternion rot, Vector3 scale, bool isStatic)
    {
        if (!kit.TryGetValue(kitName, out var model)) return null;
        string why = Blocked(PartBounds(kitName, pos, rot, scale), 0.3f);
        if (why != null)
        {
            Skip(why);
            if (kitName == "WallPanel" || kitName == "Baseboard") NoteEntry(pos, kitName + ": " + why + "(0.3m 여유)");
            return null;
        }
        return Spawn(kitName, model, Group(group), pos, rot, scale, isStatic);
    }

    // 문 둘레 고정 부품. 우리 소품(표시등 등)과 팀원의 벽 아닌 소품과 겹치면 건너뛴다.
    static GameObject PutFixed(string kitName, Transform group, Vector3 pos, Quaternion rot, Vector3 scale, List<string> reasons, Transform leaf)
    {
        if (!kit.TryGetValue(kitName, out var model)) { reasons.Add(kitName + " 모델 없음"); return null; }
        var b = PartBounds(kitName, pos, rot, scale);
        b.Expand(-0.01f);
        string why = Blocked(b, 0.03f);
        if (why == null)
            foreach (var r in mapRenderers)
            {
                if (r.transform == leaf || r.transform.IsChildOf(leaf)) continue;
                if (IsStructural(r.name)) continue;
                // 하늘 구처럼 맵 전체를 감싸는 큰 것은 소품이 아니다(12/19: BP_Sky_Sphere 때문에 문 둘레 부품이 전부 빠졌다).
                var rs = r.bounds.size;
                if (Mathf.Max(rs.x, Mathf.Max(rs.y, rs.z)) > 12f) continue;
                if (r.bounds.Intersects(b)) { why = "팀원 소품과 겹침(" + r.name + ")"; break; }
            }
        if (why != null) { reasons.Add(kitName + ": " + why); Skip(why); return null; }
        return Spawn(kitName, model, group, pos, rot, scale, true);
    }

    // 문짝 자식(움직이므로 Static 아님)
    static GameObject PutLocal(string kitName, Transform holder, Vector3 localPos, Vector3 localScale)
    {
        if (!kit.TryGetValue(kitName, out var model)) return null;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model, holder);
        go.name = kitName;
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = localScale;
        Finish(go, false);
        Count(kitName);
        return go;
    }

    static GameObject Spawn(string kitName, GameObject model, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, bool isStatic)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
        go.name = kitName;
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.localScale = scale;
        Finish(go, isStatic);
        Count(kitName);
        return go;
    }

    static void Finish(GameObject go, bool isStatic)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
        {
            if (isStatic) t.gameObject.isStatic = true;
            foreach (var col in t.GetComponents<Collider>()) col.enabled = false;
        }
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            bool glow = r.transform.name.IndexOf("Glow", StringComparison.OrdinalIgnoreCase) >= 0;
            var arr = r.sharedMaterials;
            for (int i = 0; i < arr.Length; i++)
            {
                string slot = glow ? "Emissive" : SlotOf(arr[i] != null ? arr[i].name : "");
                if (mats.TryGetValue(slot, out var m)) arr[i] = m;
            }
            r.sharedMaterials = arr;
        }
    }

    // 놓은 부품에서 한 슬롯(Kit_<slot>)만 다른 재질로
    static void Recolor(GameObject go, string slot, Material m)
    {
        if (go == null || m == null || !mats.TryGetValue(slot, out var from)) return;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var arr = r.sharedMaterials;
            for (int i = 0; i < arr.Length; i++) if (arr[i] == from) arr[i] = m;
            r.sharedMaterials = arr;
        }
    }

    static void RecolorAll(GameObject go, Material m)
    {
        if (go == null || m == null) return;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var arr = r.sharedMaterials;
            for (int i = 0; i < arr.Length; i++) arr[i] = m;
            r.sharedMaterials = arr;
        }
    }

    static string SlotOf(string matName)
    {
        foreach (var s in Slots) if (matName.StartsWith(s, StringComparison.OrdinalIgnoreCase)) return s;
        return "Body";
    }

    static void Count(string kitName) => placed[kitName] = placed.TryGetValue(kitName, out int n) ? n + 1 : 1;
    static void Skip(string why) => skipped[why] = skipped.TryGetValue(why, out int n) ? n + 1 : 1;

    static bool IsStructural(string name)
    {
        string n = name.ToLowerInvariant();
        foreach (var w in new[] { "floor", "wall", "ceiling", "skirting", "trim", "jamb", "lintel", "facade", "threshold", "closure", "transit", "frame" })
            if (n.Contains(w)) return true;
        return false;
    }

    static string V(Vector3 v) => $"({v.x:F2}, {v.y:F2}, {v.z:F2})";

    // ---------- 재질 ----------
    // Kit_*는 우리 재질 에셋이다. 몸통·테두리·짙은 부분은 팀원 재질(B4_DarkSlateMetal, B4_WhiteCoatedMetal, MI_Cold_Simple_PVC_1)의
    // 값을 복사해 맞춘다(팀원 에셋은 읽기만). 이미 있으면 값을 다시 쓴다.
    static Shader litShader;

    static void MakeMaterials()
    {
        mats = new Dictionary<string, Material>();
        Color wall = WallColor();
        litShader = Shader.Find("Universal Render Pipeline/Lit");
        if (litShader == null) litShader = Shader.Find("Standard");
        var used = new List<string>();
        foreach (var slot in Slots)
            mats[slot] = MatAsset("Kit_" + slot, m => Setup(m, slot, wall, used));
        // 윗판: 팀원 작은 방(개발자 방)의 푸른 윗벽 톤. 짙은 슬레이트 재질에 푸른 색.
        mats["Upper"] = MatAsset("Kit_Upper", m =>
        {
            if (FromTeam(m, "B4_DarkSlateMetal", used)) { if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.27f, 0.34f, 0.47f)); }
            else Plain(m, new Color(0.27f, 0.34f, 0.47f), 0.4f, 0.4f);
        });
        mats["Line"] = MatAsset("Kit_Line", m => Plain(m, Color.Lerp(LineOrange, new Color(0.45f, 0.42f, 0.38f), 0.2f), 0.15f, 0f));
        mats["LineBlue"] = MatAsset("Kit_LineBlue", m => Plain(m, new Color(0.36f, 0.45f, 0.58f), 0.15f, 0f));
        mats["Warn"] = MatAsset("Kit_Warn", m => Plain(m, new Color(0.92f, 0.72f, 0.12f), 0.2f, 0f));
        mats["WarnBlack"] = MatAsset("Kit_WarnBlack", m => Plain(m, new Color(0.03f, 0.03f, 0.035f), 0.2f, 0f));
        mats["DoorWarm"] = MatAsset("Kit_DoorWarm", m => Plain(m, new Color(0.17f, 0.13f, 0.1f), 0.35f, 0.4f));
        mats["DoorCool"] = MatAsset("Kit_DoorCool", m => Plain(m, new Color(0.1f, 0.13f, 0.18f), 0.35f, 0.4f));
        mats["EmissiveWarm"] = MatAsset("Kit_EmissiveWarm", m => Glow(m, Amber));
        mats["EmissiveBlue"] = MatAsset("Kit_EmissiveBlue", m => Glow(m, ServerBlue));
        mats["CoveWhite"] = MatAsset("Kit_CoveWhite", m => Glow(m, CoolWhite, 0.3f));
        mats["CoveBlue"] = MatAsset("Kit_CoveBlue", m => Glow(m, ServerBlue, 0.4f));
        AssetDatabase.SaveAssets();
        log.AppendLine($"  재질: Kit_* 값을 팀원 재질에서 복사({string.Join(", ", used)}). 벽판 아래 Kit_Body(밝은 도장 금속, 입구 왼쪽 모듈 밝기), 윗판 Kit_Upper(푸른 슬레이트, 두 톤). 발광 Kit_Emissive* = 짙은 바탕 + 발광 {GlowLevel}(흰·호박·푸른).");
    }

    static Material MatAsset(string name, Action<Material> setup)
    {
        string path = MatDir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool created = m == null;
        if (created) m = new Material(litShader) { name = name };
        setup(m);
        if (created)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Art")) AssetDatabase.CreateFolder("Assets", "Art");
            if (!AssetDatabase.IsValidFolder("Assets/Art/Play")) AssetDatabase.CreateFolder("Assets/Art", "Play");
            AssetDatabase.CreateAsset(m, path);
        }
        else EditorUtility.SetDirty(m);
        return m;
    }

    static Material FindTeamMaterial(string name)
    {
        foreach (var guid in AssetDatabase.FindAssets(name + " t:Material", new[] { "Assets/B4Environment" }))
        {
            var p = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(p) == name) return AssetDatabase.LoadAssetAtPath<Material>(p);
        }
        return null;
    }

    static bool FromTeam(Material m, string teamName, List<string> used)
    {
        var src = FindTeamMaterial(teamName);
        if (src == null) return false;
        m.shader = src.shader;
        m.CopyPropertiesFromMaterial(src);
        m.enableInstancing = true;
        used.Add(m.name + "←" + teamName);
        return true;
    }

    static void Plain(Material m, Color c, float smooth, float metal)
    {
        if (m.shader != litShader && litShader != null) m.shader = litShader;
        c.a = 1f;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        m.DisableKeyword("_EMISSION");
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
        m.enableInstancing = true;
    }

    // 발광: 바탕은 짙게(빛을 받아도 하얗게 날지 않게). 팀원 Bloom과 복도 노출 +0.86 때문에 1.2도 하얗게 타서
    // 0.5로 낮추고, 밝기는 옆에 둔 실제 빛으로 낸다. 멀리 문 표시등(붉은 점)이 가장 밝은 점이어야 한다.
    const float GlowLevel = 0.5f;
    static void Glow(Material m, Color c) => Glow(m, c, GlowLevel);
    static void Glow(Material m, Color c, float level)
    {
        Plain(m, new Color(0.1f, 0.105f, 0.115f), 0.5f, 0f);
        if (m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            float k = level / Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            m.SetColor("_EmissionColor", new Color(c.r * k, c.g * k, c.b * k, 1f));
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
    }

    static Color WallColor()
    {
        foreach (var r in mapRenderers)
        {
            string n = r.name.ToLowerInvariant();
            if (!(n.Contains("corridor") && n.Contains("wall"))) continue;
            var m = r.sharedMaterial;
            if (m == null) continue;
            if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
            if (m.HasProperty("_Color")) return m.color;
        }
        return new Color(0.2f, 0.23f, 0.26f);
    }

    static void Setup(Material m, string slot, Color wall, List<string> used)
    {
        switch (slot)
        {
            // 입구 왼쪽 팀원 모듈(MI_Cold_Tile_01, 밝은 흰 도장 금속)과 격을 맞춘다: 밝은 회백 도장 금속.
            case "Body":
                if (FromTeam(m, "B4_WhiteCoatedMetal", used))
                {
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.56f, 0.6f, 0.63f));
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.38f);
                    return;
                }
                Plain(m, new Color(0.56f, 0.6f, 0.63f), 0.38f, 0.1f); return;
            case "Trim":
                if (FromTeam(m, "B4_DarkSlateMetal", used)) return; // 테두리는 짙게(밝은 판과 대비)
                Plain(m, Color.Lerp(wall, Color.white, 0.12f), 0.45f, 0.5f); return;
            case "Dark": if (FromTeam(m, "MI_Cold_Simple_PVC_1", used)) return; Plain(m, wall * 0.4f, 0.25f, 0.3f); return;
            case "Cable": Plain(m, new Color(0.07f, 0.075f, 0.08f), 0.3f, 0.1f); return;
            case "Emissive": Glow(m, CoolWhite); return;
            case "Glass":
                Plain(m, new Color(0.12f, 0.17f, 0.2f), 0.85f, 0.05f);
                var g = new Color(0.12f, 0.17f, 0.2f, 0.35f);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", g);
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
                m.SetShaderPassEnabled("ShadowCaster", false);
                return;
        }
    }

    // ---------- 자산 목록 ----------
    static void WriteAssetLog()
    {
        try
        {
            var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs"));
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            sb.AppendLine("# 맵 자산 목록 (PlayDressing, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ")");
            sb.AppendLine();
            sb.Append(assetLog);
            sb.AppendLine();
            sb.AppendLine("## 구간별 채운 수");
            foreach (var kv in secs.OrderBy(k => k.Key))
                sb.AppendLine($"{kv.Key}\t모듈 {kv.Value.modules}\t키트 판 {kv.Value.kit}\t벽 칸 {kv.Value.cells}\t뺀 칸 " +
                              string.Join(", ", kv.Value.skip.Select(p => p.Key + " " + p.Value)));
            File.WriteAllText(Path.Combine(dir, "MapAssets.txt"), sb.ToString());
            log.AppendLine("  자산 목록: Logs/MapAssets.txt");
        }
        catch (Exception e) { log.AppendLine("  자산 목록 쓰기 실패: " + e.Message); }
    }
}
