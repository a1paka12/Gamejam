using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// 사본 씬(Play.unity)을 다 만든 뒤 마지막에 부른다(PlaySceneBuilder). 지금 열린 씬에 적용하고 저장은 부르는 쪽이 한다.
// 일직선 복도를 문 자리 몇 곳에서 살짝 꺾어 완만한 S자로 만든다.
//
// 이음매를 문 자리에 두는 까닭
//  팀원 맵의 복도 바닥·벽·천장·걸레받이는 문과 문 사이(9.4~14m)가 통짜 메시 하나씩이다. 복도 한가운데를 이음매로 하면
//  이 여섯 장이 한쪽 구간에 통째로 따라가서 다른 쪽 복도가 뻥 뚫린다. 그래서 이음매는 모듈이 끝나는 문틀 바로 뒤(문짝 +z 면 + 5cm)에 둔다.
//  문짝·문틀은 앞 구간에 통째로 남고(자르지 않는다), 이음매 둘레에 두꺼운 격벽 고리를 세워 벌어진 틈과 겹친 끝을 덮는다.
//  창 너머 방(백룸)이 문 앞뒤로 걸쳐 있으면(예: Control 03 백룸 z 50.2~57.4, 뒷문 56.1) 그 방 조각은 방 가운데가 있는 쪽 구간으로 보낸다.
//
// 하는 일
//  1. 복도 가운데 줄의 미닫이 문(WorldDoor, 남은 B4SlidingDoor)마다 이음매 후보를 만들고, 후보 z를 가로지르는 물건 수를 센다.
//     과제 지점(TaskStation)을 자르거나 누르는 물건(Clickable)이 고리 자리에 있으면 뺀다. 시작 구간(z 18 앞)과 맵 끝 6m 안도 뺀다.
//  2. 후보 가운데 MaxSeams개를 고른다: 서로 MinGap 이상 떨어지고, 걸치는 물건이 적고, 구간 길이가 고른 조합.
//  3. "굽힘/구간 2", 그 밑에 "구간 3"… 으로 빈 부모를 사슬로 만들고, 물건을 월드 자세 그대로 그 밑으로 옮긴다.
//     묶음(Transform만 있는 빈 부모)이 여러 구간에 걸치면 자식 단위로 나누고, 구간 안에 같은 이름의 빈 묶음을 만들어 그 밑에 둔다.
//     프리팹 인스턴스(맵 FBX 등) 안의 자식을 옮겨야 하면 그 인스턴스를 사본 씬에서만 풀어 낸다(원본 프리팹·FBX는 그대로).
//  4. 이음매마다 격벽 고리(기둥·위 보·문턱 판, 경고 띠, 바닥 받침 콜라이더)를 세우고, 구간 부모에 Y 회전을 건다(뒤 구간은 사슬로 따라 돈다).
//  5. 좌표를 값(Vector3)으로 저장한 컴포넌트 필드를 같은 변환으로 옮긴다(WorldDoor.Slide, PlayTram 표시 자리 등). 모르는 필드는 로그에 남긴다.
//  6. 구운 오클루전 자료가 있으면 카메라 오클루전 컬링을 끄고, 라이트맵·반사 프로브 상태를 로그에 남긴다.
// 옮기지 않는 것: 시작 구간 전체(로비·개발자 방·스폰·T04), 플레이어, 방향광, 전역 볼륨, 맵 전체를 감싸는 것(하늘 구).
public static class PlayBend
{
    // 문제가 생기면 false로 두면 아무것도 하지 않는다.
    public static bool Enabled = true;
    public static string Report { get; private set; } = "";

    const string RootName = "굽힘";
    public const string MarkerPrefix = "굽힘 이음매 ";
    const int MaxSeams = 4;
    // 이음매 순서대로 건 각(도). 누적: +9, 0, -8, 0 → 전체 진행 방향은 +z 그대로.
    static readonly float[] Angles = { 9f, -9f, -8f, 8f, 7f };
    const float MinFirstZ = 18f;     // 이 앞(스폰 z 7.9, T04 갈림길 z 13.9, 5번 자리 z 17.6)은 돌리지 않는다
    const float MinGap = 13f;        // 이음매 사이 최소 거리
    const float EndMargin = 6f;      // 맵 끝에서 이만큼 안쪽까지만
    const float BandHalf = 3.0f;     // 복도 가운데 줄에서 이 안쪽이면 "복도 쪽" 물건(로비·관찰실 폭 5.8m까지)
    // 이음매를 양쪽으로 이만큼 넘어야 "걸침". 문 뒤 복도 껍데기(바닥·벽·천장·걸레받이)는 문틀 안에서 시작해
    // 이음매(문짝 +z 면 + 5cm, 문짝에 꾸밈 판이 붙으면 그만큼 더 뒤)보다 0.16~0.23m 앞에서 시작한다. 이건 원래 있는 겹침이고
    // 고리가 덮으므로 세지 않는다(예전 0.2m 기준에서는 이것만으로 이음매마다 걸침 7~8이 나왔다).
    const float StraddleTol = 0.35f;
    const float LongStraddle = 2f;   // 이보다 길게 걸치면 이름을 남긴다
    const float HugeSize = 300f;     // 이보다 큰 렌더러는 맵 전체를 감싸는 것으로 본다(하늘 구)
    const float RoomMaxLen = 12f;    // 창 너머 방 하나의 z 길이 상한(이보다 길면 방으로 보지 않는다)
    const float RoomPieceMax = 8f;   // 방 범위를 잡을 때 쓰는 조각 길이 상한(긴 배관·띠는 빼고)

    // 격벽 고리
    const float WallT = 0.15f;       // 벽 두께(안쪽 면에서 바깥 면까지, 맵 0.14)
    const float Protrude = 0.28f;    // 기둥이 복도 안쪽으로 튀어나오는 길이
    const float OuterMargin = 0.12f; // 벽 바깥 면 너머로 더 덮는 길이
    const float MinPost = 0.5f;      // 기둥 두께 최소
    const float MinPassage = 1.8f;   // 고리 안 통로 폭 최소
    const float MinDepth = 1.2f;     // 고리 깊이 최소
    const float ProbeOpen = 3.2f;    // 옆으로 쏜 광선이 이보다 멀면 "트인 쪽"으로 보고 이 값으로 자른다
    const string MatDir = "Assets/Art/Play/";

    class Seam
    {
        public string Door;
        public float Z, Cx, FloorY, CeilY, CeilTop;
        public float InPrevL, InPrevR, InNextL, InNextR;   // 앞·뒤 쪽 벽 안쪽 면까지 거리
        public float PostInL, PostInR, PostOutL, PostOutR; // 고리 기둥 안쪽·바깥쪽 면(가운데 줄에서)
        public bool HasRoom; public float RoomMin, RoomMax; public bool RoomAfter;
        public int Straddles; public readonly List<string> StraddleNames = new List<string>();
        public float Penalty;
        public string Reject;
        public float Angle, Gap, Poke, Lead, Depth;
        public Material WallMat, CeilMat;                   // 이음매 둘레 벽·천장 재질(뒤 채움 판에 쓴다)
    }

    struct Item { public Bounds B; public Transform T; }

    static StringBuilder log;
    static HashSet<Transform> playerRoots;
    static Transform bendRoot;
    static Transform[] frames;
    static Matrix4x4[] initW2L;
    static List<Seam> seams;
    static Dictionary<(Transform, int), Transform> mirrors;
    static int[] movedUnits;
    static int descended;
    static List<string> unpacked, longStraddles, warnings;
    static int shortStraddles, shareChecked;
    static List<Transform> keptLong;

    public static void Apply()
    {
        log = new StringBuilder();
        if (!Enabled)
        {
            Report = "[PlayBend] Enabled=false라 굽히지 않았다.";
            Debug.Log(Report);
            return;
        }
        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid())
        {
            Report = "[PlayBend] 열린 씬이 없다.";
            Debug.LogWarning(Report);
            return;
        }
        foreach (var go in scene.GetRootGameObjects())
            if (go.name == RootName)
            {
                Report = "[PlayBend] 이미 '" + RootName + "'이 있다(두 번 굽히지 않는다). 사본을 다시 만든 뒤 부를 것.";
                Debug.LogWarning(Report);
                return;
            }

        warnings = new List<string>();
        portalChecked = portalLogged = false;
        slotCache.Clear();
        log.AppendLine("[PlayBend] 복도 굽히기: " + scene.path);
        try
        {
            Run(scene);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            warnings.Add("중간에 예외가 났다: " + e.Message + " (그때까지 한 것은 남는다. 이상하면 PlayBend.Enabled=false로 다시 만들 것)");
        }
        if (warnings.Count > 0)
        {
            log.AppendLine("[PlayBend] 확인할 것 " + warnings.Count + "개:");
            foreach (var w in warnings) log.AppendLine("  - " + w);
        }
        Report = log.ToString();
        if (warnings.Count > 0) Debug.LogWarning(Report); else Debug.Log(Report);
        EditorSceneManager.MarkSceneDirty(scene);
    }

    // ---------- 본체 ----------
    static void Run(Scene scene)
    {
        playerRoots = new HashSet<Transform>();
        foreach (var cc in Object.FindObjectsByType<CharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (cc != null) playerRoots.Add(cc.transform);
        Physics.SyncTransforms();

        var roots = scene.GetRootGameObjects().Select(g => g.transform).ToList();
        var all = new List<Item>();
        bool anyPinned = false;
        foreach (var r in roots) Gather(r, all, ref anyPinned);

        // 1. 이음매 후보: 복도 가운데 줄의 옆으로 미는 문
        var doors = FindDoors();
        if (doors.Count == 0)
        {
            warnings.Add("미닫이 문(WorldDoor/B4SlidingDoor)을 하나도 못 찾아 굽히지 않았다.");
            return;
        }
        float cx = Median(doors.Select(d => d.b.center.x));
        doors = doors.Where(d => Mathf.Abs(d.b.center.x - cx) <= 0.6f && d.b.size.x >= 1.4f).ToList();

        float spawnZ = playerRoots.Count > 0 ? playerRoots.First().position.z : 8f;
        float endZ = float.MinValue;
        foreach (var it in all)
            if (it.B.size.sqrMagnitude > 0f && Mathf.Abs(it.B.center.x - cx) <= BandHalf) endZ = Mathf.Max(endZ, it.B.max.z);
        if (endZ == float.MinValue) endZ = doors.Max(d => d.b.max.z) + 5f;

        var stations = Object.FindObjectsByType<TaskStation>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(s => s != null).Select(s => (s, SubtreeBounds(s.transform))).ToList();
        var clicks = Object.FindObjectsByType<Clickable>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(c => c != null).Select(c => (c, SubtreeBounds(c.transform))).ToList();

        var cands = new List<Seam>();
        foreach (var d in doors.OrderBy(d => d.b.center.z))
        {
            var s = new Seam { Door = Path(d.t), Z = d.b.max.z + 0.05f, Cx = cx };
            cands.Add(s);
            if (s.Z < MinFirstZ) { s.Reject = $"시작 구간 안(z<{MinFirstZ})"; continue; }
            if (s.Z > endZ - EndMargin) { s.Reject = $"맵 끝({endZ:F1})에 너무 가까움"; continue; }
            foreach (var (st, b) in stations)
                if (b.min.z < s.Z && b.max.z > s.Z) { s.Reject = "과제 지점 " + st.TaskNumber + "을 자름"; break; }
            if (s.Reject != null) continue;
            foreach (var (c, b) in clicks)
                if (Mathf.Abs(b.center.x - cx) <= BandHalf && b.max.z > s.Z - 1f && b.min.z < s.Z + 1f) { s.Reject = $"누르는 물건 '{c.name}'(과제 {c.TaskNumber})이 고리 자리에 있음"; break; }
            if (s.Reject != null) continue;

            // 창 너머 방(복도 밖 물건)이 이음매에 걸쳐 있으면 그 방 조각들은 방 가운데가 있는 쪽으로 보낸다.
            // 방 범위 = 이음매를 가로지르는 복도 밖 조각(길이 8m 이하)들의 z 범위.
            float rMin = float.MaxValue, rMax = float.MinValue;
            foreach (var it in all)
            {
                if (it.B.size.sqrMagnitude <= 0f || Mathf.Abs(it.B.center.x - cx) <= BandHalf || it.B.size.z > RoomPieceMax) continue;
                if (it.B.min.z < s.Z && it.B.max.z > s.Z) { rMin = Mathf.Min(rMin, it.B.min.z); rMax = Mathf.Max(rMax, it.B.max.z); }
            }
            if (rMax > rMin)
            {
                if (rMax - rMin <= RoomMaxLen) { s.HasRoom = true; s.RoomMin = rMin; s.RoomMax = rMax; s.RoomAfter = (rMin + rMax) / 2f > s.Z; }
                else warnings.Add($"이음매 후보 z {s.Z:F2}: 걸친 복도 밖 물건이 z {rMin:F1}~{rMax:F1}로 길어 방 하나로 보지 않음(방 조각이 둘로 갈릴 수 있음)");
            }

            foreach (var it in all)
            {
                if (it.B.size.sqrMagnitude <= 0f) continue;
                bool band = Mathf.Abs(it.B.center.x - cx) <= BandHalf;
                if (!band && s.HasRoom && it.B.center.z >= s.RoomMin && it.B.center.z <= s.RoomMax) continue;
                if (it.B.min.z < s.Z - StraddleTol && it.B.max.z > s.Z + StraddleTol)
                {
                    s.Straddles++;
                    if (s.StraddleNames.Count < 5) s.StraddleNames.Add(it.T.name);
                }
            }

            Measure(s, d.b.min.y);
            float wPrev = s.InPrevL + s.InPrevR, wNext = s.InNextL + s.InNextR;
            s.Penalty = wNext > wPrev + 0.5f ? 1f : 0f; // 넓은 방 쪽이 돌아가면 벌어짐이 커진다 → 뒷문(방 → 복도) 쪽을 고른다
        }

        log.AppendLine($"  복도 가운데 줄 x {cx:F2}, 시작 z {spawnZ:F2}, 맵 끝 z {endZ:F2}. 이음매 후보 {cands.Count}개:");
        foreach (var s in cands)
        {
            string room = s.HasRoom ? $", 걸친 방 z {s.RoomMin:F1}~{s.RoomMax:F1}→{(s.RoomAfter ? "뒤" : "앞")} 구간" : "";
            log.AppendLine(s.Reject != null
                ? $"    z {s.Z:F2} ({Short(s.Door)}): 뺌 - {s.Reject}"
                : $"    z {s.Z:F2} ({Short(s.Door)}): 걸침 {s.Straddles}{(s.Straddles > 0 ? " [" + string.Join(", ", s.StraddleNames) + "]" : "")}, 폭 앞 {s.InPrevL + s.InPrevR:F2} 뒤 {s.InNextL + s.InNextR:F2}{(s.Penalty > 0 ? " (뒤가 넓음)" : "")}{room}");
        }

        // 2. 고르기
        seams = Choose(cands.Where(c => c.Reject == null).OrderBy(c => c.Z).ToList(), spawnZ, endZ);
        if (seams == null || seams.Count == 0)
        {
            warnings.Add("조건에 맞는 이음매가 없어 굽히지 않았다.");
            return;
        }
        float cum = 0f;
        for (int i = 0; i < seams.Count; i++)
        {
            var s = seams[i];
            s.Angle = Angles[i % Angles.Length];
            cum += s.Angle;
            SizeRing(s, all);
            log.AppendLine($"  이음매 {i + 1}: z {s.Z:F2} ({Short(s.Door)} 바로 뒤), 축 ({s.Cx:F2}, {s.FloorY:F2}, {s.Z:F2}), 각 {s.Angle:+0;-0}° 누적 {cum:+0;-0;0}°, 걸침 {s.Straddles}");
            log.AppendLine($"     틈(벌어지는 쪽) {s.Gap:F2}m, 겹침(파고드는 쪽) {s.Poke:F2}m (뒤 구간 물건이 이음매 앞 {s.Lead:F2}m부터 시작)." +
                           $" 고리 깊이 {s.Depth:F2}, 기둥 왼 {s.PostOutL - s.PostInL:F2} 오른 {s.PostOutR - s.PostInR:F2}m, 통로 폭 {s.PostInL + s.PostInR:F2}m, 높이 {s.FloorY:F2}~{s.CeilTop:F2}");
        }

        // 3. 구간 부모(사슬)와 배정
        bendRoot = new GameObject(RootName).transform;
        frames = new Transform[seams.Count + 1];
        initW2L = new Matrix4x4[seams.Count + 1];
        frames[0] = bendRoot;
        initW2L[0] = Matrix4x4.identity;
        for (int k = 1; k <= seams.Count; k++)
        {
            var s = seams[k - 1];
            var f = new GameObject("구간 " + (k + 1)).transform;
            f.SetParent(frames[k - 1], false);
            f.SetPositionAndRotation(new Vector3(s.Cx, s.FloorY, s.Z), Quaternion.identity);
            frames[k] = f;
            initW2L[k] = f.worldToLocalMatrix;
        }
        mirrors = new Dictionary<(Transform, int), Transform>();
        movedUnits = new int[seams.Count + 1];
        descended = 0;
        shortStraddles = 0;
        shareChecked = 0;
        keptLong = new List<Transform>();
        unpacked = new List<string>();
        longStraddles = new List<string>();
        foreach (var r in roots)
            if (r != null && r != bendRoot) Place(r);

        log.AppendLine($"  구간 1(원래 자리, z {seams[0].Z:F1} 앞): 그대로. " +
                       string.Join(", ", Enumerable.Range(1, seams.Count).Select(k => $"구간 {k + 1}: {movedUnits[k]}묶음")) +
                       $". 나눠 들어간 묶음 {descended}개.");
        if (unpacked.Count > 0) log.AppendLine("  자식을 옮기려고 사본에서 푼 프리팹 인스턴스: " + string.Join(", ", unpacked.Distinct()));
        log.AppendLine($"  복도 쪽 3m 넘는 조각 {shareChecked}개는 배정된 구간 안에 70% 이상 들어 있음(가운데 기준 배정 검산).");
        log.AppendLine($"  이음매에 조금({StraddleTol}~{LongStraddle}m) 걸친 물건 {shortStraddles}개(가운데가 있는 쪽으로 보냄)" +
                       (longStraddles.Count > 0 ? $", 길게 걸친 것 {longStraddles.Count}개:" : ", 길게 걸친 것 없음."));
        foreach (var l in longStraddles.Take(40)) log.AppendLine("    " + l);
        if (longStraddles.Count > 40) log.AppendLine($"    … 외 {longStraddles.Count - 40}개");

        // 4. 고리를 세우고 돌린다
        var trim = Mat("Kit_Trim", new Color(0.34f, 0.35f, 0.37f));
        var dark = Mat("Kit_Dark", new Color(0.06f, 0.065f, 0.07f));
        var warn = Mat("Kit_Warn", new Color(0.92f, 0.72f, 0.12f));
        for (int k = 1; k <= seams.Count; k++)
        {
            BuildRing(seams[k - 1], k, frames[k - 1], trim, dark, warn);
            // 사진 도구(PlayBendSnap)가 읽는 표식: 위치 = 이음매 축(가운데 줄, 바닥), 회전 = 앞 구간 진행 방향, 이름에 각.
            var mark = new GameObject($"{MarkerPrefix}{k} ({seams[k - 1].Angle:+0;-0}°, z {seams[k - 1].Z:F2})").transform;
            mark.SetParent(frames[k - 1], false);
            mark.SetPositionAndRotation(new Vector3(seams[k - 1].Cx, seams[k - 1].FloorY, seams[k - 1].Z), Quaternion.identity);
        }
        for (int k = 1; k <= seams.Count; k++) frames[k].localRotation = Quaternion.Euler(0f, seams[k - 1].Angle, 0f);
        var M = new Matrix4x4[seams.Count + 1];
        M[0] = Matrix4x4.identity;
        for (int k = 1; k <= seams.Count; k++) M[k] = frames[k].localToWorldMatrix * initW2L[k];

        Vector3 endOrig = new Vector3(cx, seams[0].FloorY, endZ);
        Vector3 endNew = M[seams.Count].MultiplyPoint3x4(endOrig);
        log.AppendLine($"  맵 끝 가운데 ({cx:F2}, {endZ:F2}) → ({endNew.x:F2}, {endNew.z:F2}): 옆으로 {endNew.x - cx:+0.00;-0.00}m, 앞뒤 {endNew.z - endZ:+0.00;-0.00}m.");

        // 구간별 가운데 줄 옆 벗어남(구간 안에서는 직선이라 양 끝만 보면 된다)
        float latMin = 0f, latMax = 0f;
        var segLat = new List<string>();
        for (int k = 0; k <= seams.Count; k++)
        {
            float z0 = k == 0 ? spawnZ : seams[k - 1].Z;
            float z1 = k == seams.Count ? endZ : seams[k].Z;
            float a = M[k].MultiplyPoint3x4(new Vector3(cx, seams[0].FloorY, z0)).x - cx;
            float b = M[k].MultiplyPoint3x4(new Vector3(cx, seams[0].FloorY, z1)).x - cx;
            float far = Mathf.Abs(a) >= Mathf.Abs(b) ? a : b;
            latMin = Mathf.Min(latMin, Mathf.Min(a, b));
            latMax = Mathf.Max(latMax, Mathf.Max(a, b));
            segLat.Add($"구간 {k + 1}(z {z0:F1}~{z1:F1}) {a:+0.00;-0.00;0.00}→{b:+0.00;-0.00;0.00}m(최대 {far:+0.00;-0.00;0.00})");
        }
        log.AppendLine("  구간별 가운데 줄 옆 벗어남(+는 오른쪽 +x): " + string.Join(", ", segLat) + $". 전체 최대 {latMax:+0.00;-0.00;0.00}m / {latMin:+0.00;-0.00;0.00}m.");
        WidenKept(latMin, latMax);

        // 5. 좌표를 값으로 저장한 필드
        FixStoredCoordinates(M);

        // 6. 굽기 자료
        CheckBakedData();
    }

    // 그대로 둔 긴 효과 영역(지역 볼륨)의 상자를 굽은 복도가 옆으로 벗어난 만큼 넓힌다(축 정렬 상자만).
    static void WidenKept(float latMin, float latMax)
    {
        foreach (var t in keptLong)
        {
            if (t == null) continue;
            int n = 0;
            foreach (var bc in t.GetComponentsInChildren<BoxCollider>(true))
            {
                var right = bc.transform.right;
                float sx = bc.transform.lossyScale.x;
                if (Mathf.Abs(right.x) < 0.98f || Mathf.Abs(sx) < 1e-4f) continue;
                float sign = Mathf.Sign(right.x * sx);
                var size = bc.size;
                var center = bc.center;
                size.x += (latMax - latMin) / Mathf.Abs(sx);
                center.x += sign * (latMax + latMin) / 2f / Mathf.Abs(sx);
                bc.size = size;
                bc.center = center;
                n++;
            }
            log.AppendLine(n > 0
                ? $"  그대로 둔 효과 영역 '{Path(t)}': 상자 {n}개를 옆으로 {latMax - latMin:F2}m 넓혔다(굽은 복도가 안에 들게)."
                : $"  그대로 둔 효과 영역 '{Path(t)}': 넓힐 축 정렬 상자가 없어 그대로(굽은 구간 일부가 영역 밖일 수 있음).");
        }
    }

    // ---------- 후보 ----------
    static List<(Transform t, Bounds b)> FindDoors()
    {
        var list = new List<(Transform, Bounds)>();
        foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mb == null || !mb.gameObject.activeInHierarchy) continue;
            Vector3 slide;
            if (mb is WorldDoor wd) slide = wd.Slide;
            else if (mb.GetType().Name == "B4SlidingDoor")
            {
                var p = new SerializedObject(mb).FindProperty("slideInWorld");
                slide = p != null ? p.vector3Value : Vector3.zero;
            }
            else continue;
            if (Mathf.Abs(slide.x) <= Mathf.Abs(slide.z)) continue; // 옆으로 미는 문만
            list.Add((mb.transform, SubtreeBounds(mb.transform)));
        }
        return list;
    }

    // 이음매 앞(문 쪽)과 뒤(돌아가는 쪽)의 바닥·천장·벽 안쪽 면을 광선으로 잰다. 못 재면 맵 복도 값.
    static void Measure(Seam s, float floorGuess)
    {
        s.FloorY = floorGuess;
        s.CeilY = floorGuess + 3.29f;
        float ceilTop = s.CeilY + 0.22f;
        var floors = new List<float>();
        var ceils = new List<float>();
        float[] prevZ = { s.Z - 0.5f, s.Z - 0.8f };
        float[] nextZ = { s.Z + 0.5f, s.Z + 0.9f };
        s.InNextL = Side(s, nextZ, -1f, floors, ceils, floorGuess);
        s.InNextR = Side(s, nextZ, 1f, floors, ceils, floorGuess);
        s.InPrevL = Side(s, prevZ, -1f, floors, ceils, floorGuess);
        s.InPrevR = Side(s, prevZ, 1f, floors, ceils, floorGuess);
        if (floors.Count > 0) s.FloorY = Median(floors);
        if (ceils.Count > 0) { s.CeilY = Mathf.Max(ceils.Min(), s.FloorY + 2.6f); ceilTop = Mathf.Max(ceils.Max(), s.CeilY) + 0.22f; }
        s.CeilTop = ceilTop + 0.15f;
    }

    static Material HitMaterial(RaycastHit h)
    {
        var r = h.collider != null ? h.collider.GetComponent<Renderer>() : null;
        var m = r != null ? r.sharedMaterial : null;
        // 천장 조명판처럼 빛나는 재질은 뒤 채움에 쓰지 않는다.
        if (m != null && m.IsKeywordEnabled("_EMISSION")) return null;
        return m;
    }

    static float Side(Seam s, float[] zs, float dir, List<float> floors, List<float> ceils, float floorGuess)
    {
        float best = float.MaxValue;
        bool open = false;
        foreach (float z in zs)
        {
            float floor = floorGuess;
            if (Physics.Raycast(new Vector3(s.Cx, floorGuess + 1.5f, z), Vector3.down, out var hf, 3f, ~0, QueryTriggerInteraction.Ignore))
            {
                floor = hf.point.y;
                floors.Add(floor);
            }
            if (Physics.Raycast(new Vector3(s.Cx, floor + 1.2f, z), Vector3.up, out var hc, 6f, ~0, QueryTriggerInteraction.Ignore))
            {
                ceils.Add(hc.point.y);
                if (s.CeilMat == null) s.CeilMat = HitMaterial(hc);
            }
            if (Physics.Raycast(new Vector3(s.Cx, floor + 1.4f, z), new Vector3(dir, 0f, 0f), out var hw, 8f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hw.distance >= 1.5f)
                {
                    best = Mathf.Min(best, Mathf.Min(hw.distance, ProbeOpen));
                    if (s.WallMat == null && hw.distance <= ProbeOpen) s.WallMat = HitMaterial(hw);
                }
            }
            else open = true;
        }
        if (best < float.MaxValue) return best;
        return open ? ProbeOpen : 2.08f; // 맵 복도 안쪽 반폭(벽 안쪽 면 x -5.23 / -1.07)
    }

    // 이음매 n개 조합 가운데: 서로 MinGap 이상, 비용(걸침 + 3×넓은 쪽 벌점 + 구간 길이 고르지 않음)이 가장 작은 것. 많이 고를 수 있으면 많이.
    static List<Seam> Choose(List<Seam> ok, float startZ, float endZ)
    {
        for (int n = Math.Min(MaxSeams, ok.Count); n >= 1; n--)
        {
            List<Seam> best = null;
            float bestCost = float.MaxValue;
            foreach (var combo in Combos(ok, n))
            {
                bool fine = true;
                for (int i = 1; i < combo.Count; i++) if (combo[i].Z - combo[i - 1].Z < MinGap) { fine = false; break; }
                if (!fine) continue;
                var lens = new List<float> { combo[0].Z - startZ };
                for (int i = 1; i < combo.Count; i++) lens.Add(combo[i].Z - combo[i - 1].Z);
                lens.Add(endZ - combo[combo.Count - 1].Z);
                float mean = lens.Average();
                float even = lens.Sum(l => (l - mean) * (l - mean)) / (mean * mean);
                float cost = combo.Sum(c => c.Straddles + 3f * c.Penalty) + even;
                if (cost < bestCost - 1e-4f) { bestCost = cost; best = combo; }
            }
            if (best != null) return best;
        }
        return null;
    }

    static IEnumerable<List<Seam>> Combos(List<Seam> src, int n, int start = 0)
    {
        if (n == 0) { yield return new List<Seam>(); yield break; }
        for (int i = start; i <= src.Count - n; i++)
            foreach (var rest in Combos(src, n - 1, i + 1))
            {
                rest.Insert(0, src[i]);
                yield return rest;
            }
    }

    // 고리 치수. 돌아가는 쪽(뒤 구간)의 벽 바깥 반폭 × sin(각)만큼 한쪽은 벌어지고 반대쪽은 파고든다.
    static void SizeRing(Seam s, List<Item> all)
    {
        float sin = Mathf.Sin(Mathf.Abs(s.Angle) * Mathf.Deg2Rad);
        float halfOuterNext = Mathf.Max(s.InNextL, s.InNextR) + WallT;
        // 뒤 구간 복도 껍데기가 이음매보다 조금 앞에서 시작하면(문틀 안쪽) 그만큼 더 파고든다.
        float lead = 0f;
        foreach (var it in all)
        {
            if (it.B.size.sqrMagnitude <= 0f || Mathf.Abs(it.B.center.x - s.Cx) > BandHalf) continue;
            if (it.B.center.z > s.Z && it.B.min.z < s.Z && it.B.min.z > s.Z - 1f) lead = Mathf.Max(lead, s.Z - it.B.min.z);
        }
        s.Lead = lead;
        s.Gap = Mathf.Max(0f, halfOuterNext * sin - lead);
        s.Poke = halfOuterNext * sin + lead;
        s.Depth = Mathf.Max(MinDepth, 2f * (Mathf.Max(s.Gap, s.Poke) + 0.15f), s.Gap + 0.3f);

        float inL = Mathf.Min(s.InPrevL, s.InNextL), inR = Mathf.Min(s.InPrevR, s.InNextR);
        float protrude = Protrude;
        if ((inL - protrude) + (inR - protrude) < MinPassage) protrude = Mathf.Max(0f, (inL + inR - MinPassage) / 2f);
        s.PostInL = inL - protrude;
        s.PostInR = inR - protrude;
        s.PostOutL = Mathf.Max(Mathf.Max(s.InPrevL, s.InNextL) + WallT + OuterMargin, s.PostInL + MinPost);
        s.PostOutR = Mathf.Max(Mathf.Max(s.InPrevR, s.InNextR) + WallT + OuterMargin, s.PostInR + MinPost);
    }

    // ---------- 배정 ----------
    static int SegmentOf(Bounds b)
    {
        Vector3 c = b.center;
        int k = 0;
        for (int i = 0; i < seams.Count; i++)
        {
            var s = seams[i];
            bool band = Mathf.Abs(c.x - s.Cx) <= BandHalf;
            bool after = (!band && s.HasRoom && c.z >= s.RoomMin && c.z <= s.RoomMax) ? s.RoomAfter : c.z > s.Z;
            if (!after) break;
            k = i + 1;
        }
        return k;
    }

    static void Place(Transform t)
    {
        if (t == null || t == bendRoot || playerRoots.Contains(t)) return;
        var items = new List<Item>();
        bool pinned = false;
        Gather(t, items, ref pinned);
        if (items.Count == 0 && !pinned) return;
        var segs = new HashSet<int>(items.Select(i => SegmentOf(i.B)));
        Own(t, out _, out bool selfPinned);
        bool container = IsContainer(t) || selfPinned;

        if ((segs.Count > 1 || pinned) && t.childCount > 0 && container)
        {
            descended++;
            var kids = new List<Transform>();
            for (int i = 0; i < t.childCount; i++) kids.Add(t.GetChild(i));
            foreach (var c in kids) Place(c);
            return;
        }
        if (pinned)
        {
            if (segs.Any(s => s > 0)) warnings.Add($"'{Path(t)}'은 옮기면 안 되는 것(플레이어·방향광·전역 볼륨·하늘)을 품고 있고 스크립트가 붙은 묶음이라 그대로 뒀다(구간 {string.Join("/", segs.Select(s => s + 1))}에 걸침).");
            return;
        }
        var u = Union(items);
        int k = SegmentOf(u);
        float over = NoteStraddle(t, u, k);
        // 맵 전체를 덮는 효과 영역(지역 볼륨·빛만 있고 렌더러가 없는 것)이 여러 이음매에 걸치면 어느 한 구간에 넣으면 나머지가 어긋난다.
        // 옮기지 않고 그대로 두고, 굽은 뒤 복도가 상자 밖으로 나가지 않게 나중에 상자를 옆으로 넓힌다.
        if (over > LongStraddle && SeamsCrossed(u) >= 2 && t.GetComponentsInChildren<Renderer>(true).Length == 0)
        {
            keptLong.Add(t);
            longStraddles[longStraddles.Count - 1] += " → 효과 영역이라 옮기지 않고 그대로 둠";
            return;
        }
        CheckShare(t, u, k);
        if (k == 0) return;
        Move(t, k);
    }

    static int SeamsCrossed(Bounds u) => seams.Count(s => u.min.z < s.Z && u.max.z > s.Z);

    // 복도 쪽 긴 조각(바닥·벽·천장 등)이 배정된 구간 안에 길이의 70% 이상 들어 있는지 본다(가운데 기준 배정의 검산).
    static void CheckShare(Transform t, Bounds u, int k)
    {
        if (u.size.z < 3f || Mathf.Abs(u.center.x - seams[0].Cx) > BandHalf) return;
        float z0 = k == 0 ? float.MinValue : seams[k - 1].Z;
        float z1 = k == seams.Count ? float.MaxValue : seams[k].Z;
        float inside = Mathf.Max(0f, Mathf.Min(u.max.z, z1) - Mathf.Max(u.min.z, z0));
        float share = inside / u.size.z;
        if (share < 0.7f) warnings.Add($"복도 조각 '{Path(t)}'(z {u.min.z:F1}~{u.max.z:F1})은 구간 {k + 1}에 {share * 100f:F0}%만 들어 있다(나머지는 옆 구간과 어긋남).");
        else shareChecked++;
    }

    static float NoteStraddle(Transform t, Bounds u, int k)
    {
        float over = 0f;
        bool band = Mathf.Abs(u.center.x - seams[0].Cx) <= BandHalf;
        if (k > 0)
        {
            var s = seams[k - 1];
            if (band || !(s.HasRoom && u.center.z >= s.RoomMin && u.center.z <= s.RoomMax)) over = Mathf.Max(over, s.Z - u.min.z);
        }
        if (k < seams.Count)
        {
            var s = seams[k];
            if (band || !(s.HasRoom && u.center.z >= s.RoomMin && u.center.z <= s.RoomMax)) over = Mathf.Max(over, u.max.z - s.Z);
        }
        if (over > LongStraddle) longStraddles.Add($"{Path(t)}: z {u.min.z:F1}~{u.max.z:F1}, 구간 {k + 1}에 넣음, {over:F1}m 넘어감");
        else if (over > StraddleTol) shortStraddles++;
        return over;
    }

    static void Move(Transform t, int k)
    {
        EnsureReparentable(t);
        var parent = Mirror(t.parent, k);
        t.SetParent(parent, true);
        movedUnits[k]++;
    }

    // 원래 부모와 같은 이름·같은 자세의 빈 묶음을 구간 k 안에 만든다(부모 사슬째).
    static Transform Mirror(Transform p, int k)
    {
        if (p == null) return frames[k];
        if (mirrors.TryGetValue((p, k), out var m) && m != null) return m;
        var parent = Mirror(p.parent, k);
        var go = new GameObject(p.name) { layer = p.gameObject.layer };
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(p.position, p.rotation);
        go.transform.localScale = p.localScale;
        if (!p.gameObject.activeSelf) go.SetActive(false);
        mirrors[(p, k)] = go.transform;
        return go.transform;
    }

    static void EnsureReparentable(Transform t)
    {
        for (int guard = 0; guard < 8; guard++)
        {
            var go = t.gameObject;
            if (!PrefabUtility.IsPartOfPrefabInstance(go) || PrefabUtility.IsOutermostPrefabInstanceRoot(go)) return;
            var root = PrefabUtility.GetOutermostPrefabInstanceRoot(go);
            if (root == null) return;
            unpacked.Add(root.name);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
        }
    }

    // ---------- 내용물 범위 ----------
    static void Gather(Transform t, List<Item> items, ref bool pinned)
    {
        if (t == null || t == bendRoot) return;
        if (playerRoots.Contains(t)) { pinned = true; return; }
        if (Own(t, out var b, out bool p)) items.Add(new Item { B = b, T = t });
        if (p) pinned = true;
        for (int i = 0; i < t.childCount; i++) Gather(t.GetChild(i), items, ref pinned);
    }

    // t 자신에 붙은 렌더러·콜라이더·빛·스크립트의 범위. 빈 끝점(카메라 자리 등)은 위치 한 점.
    // pinned: 옮기면 안 되는 것(방향광, 전역 볼륨, 맵 전체를 감싸는 렌더러).
    static bool Own(Transform t, out Bounds b, out bool pinned)
    {
        pinned = false;
        b = default;
        bool has = false, other = false;
        foreach (var c in t.GetComponents<Component>())
        {
            if (c == null || c is Transform || c is MeshFilter) continue;
            if (c is Animator an && an.runtimeAnimatorController == null) continue;
            if (c is Light l)
            {
                if (l.type == LightType.Directional) { pinned = true; continue; }
                Add(ref b, ref has, new Bounds(t.position, Vector3.zero));
                continue;
            }
            if (c is Volume v)
            {
                if (v.isGlobal) pinned = true; else other = true;
                continue;
            }
            if (c is Renderer r)
            {
                var rb = RendererBounds(r);
                if (rb.size.magnitude > HugeSize) { pinned = true; continue; }
                Add(ref b, ref has, rb);
                continue;
            }
            if (c is Collider col)
            {
                var cb = ColliderBounds(col);
                if (cb.size.magnitude > HugeSize) { pinned = true; continue; }
                Add(ref b, ref has, cb);
                continue;
            }
            other = true;
        }
        if (!has && !pinned && (other || t.childCount == 0)) Add(ref b, ref has, new Bounds(t.position, Vector3.zero));
        return has;
    }

    // 빈 묶음: Transform만 있거나, 모델 루트에 붙는 컨트롤러 없는 Animator뿐(맵 FBX는 Generic이라 루트에 Animator가 붙는다).
    static bool IsContainer(Transform t)
    {
        foreach (var c in t.GetComponents<Component>())
        {
            if (c == null || c is Transform) continue;
            if (c is Animator a && a.runtimeAnimatorController == null) continue;
            return false;
        }
        return true;
    }

    static Bounds RendererBounds(Renderer r)
    {
        if (r is MeshRenderer)
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) return Xform(r.transform.localToWorldMatrix, mf.sharedMesh.bounds);
        }
        if (r.enabled && r.gameObject.activeInHierarchy)
        {
            var rb = r.bounds;
            if (rb.size.sqrMagnitude > 0f) return rb;
        }
        return new Bounds(r.transform.position, Vector3.zero);
    }

    static Bounds ColliderBounds(Collider c)
    {
        var m = c.transform.localToWorldMatrix;
        switch (c)
        {
            case BoxCollider bc: return Xform(m, new Bounds(bc.center, bc.size));
            case SphereCollider sc: return Xform(m, new Bounds(sc.center, Vector3.one * sc.radius * 2f));
            case CapsuleCollider cc: return Xform(m, new Bounds(cc.center, new Vector3(cc.radius * 2f, Mathf.Max(cc.height, cc.radius * 2f), cc.radius * 2f)));
            case MeshCollider mc when mc.sharedMesh != null: return Xform(m, mc.sharedMesh.bounds);
        }
        if (c.enabled && c.gameObject.activeInHierarchy) return c.bounds;
        return new Bounds(c.transform.position, Vector3.zero);
    }

    static Bounds Xform(Matrix4x4 m, Bounds lb)
    {
        Vector3 e = lb.extents, c = lb.center;
        var b = new Bounds(m.MultiplyPoint3x4(c + new Vector3(-e.x, -e.y, -e.z)), Vector3.zero);
        for (int i = 1; i < 8; i++)
            b.Encapsulate(m.MultiplyPoint3x4(c + new Vector3((i & 1) != 0 ? e.x : -e.x, (i & 2) != 0 ? e.y : -e.y, (i & 4) != 0 ? e.z : -e.z)));
        return b;
    }

    static Bounds SubtreeBounds(Transform t)
    {
        var items = new List<Item>();
        bool pinned = false;
        Gather(t, items, ref pinned);
        return items.Count > 0 ? Union(items) : new Bounds(t.position, Vector3.zero);
    }

    static Bounds Union(List<Item> items)
    {
        var u = items[0].B;
        for (int i = 1; i < items.Count; i++) u.Encapsulate(items[i].B);
        return u;
    }

    static void Add(ref Bounds b, ref bool has, Bounds x)
    {
        if (!has) { b = x; has = true; }
        else b.Encapsulate(x);
    }

    // ---------- 고리 ----------
    // 고리: 콜라이더는 늘 단순한 상자. 보이는 것은 Assets/Models/Set의 Portal* 모델(+ 모자란 곳은 벽색 뒤 채움 판),
    // 모델이 없으면 예전처럼 상자에 Kit_Trim/Kit_Dark/Kit_Warn을 입혀 보이게 한다.
    static void BuildRing(Seam s, int index, Transform parent, Material trim, Material dark, Material warn)
    {
        var ring = new GameObject($"이음매 {index} 고리 (z {s.Z:F1}, {s.Angle:+0;-0}°)").transform;
        ring.SetParent(parent, false);
        // 앞 구간 기준으로 각의 절반만 돌려 세운다(두 구간의 가운데 방향).
        ring.SetPositionAndRotation(new Vector3(s.Cx, s.FloorY, s.Z), Quaternion.Euler(0f, s.Angle / 2f, 0f));

        float D = s.Depth;
        float ceil = s.CeilY - s.FloorY, top = s.CeilTop - s.FloorY;
        float width = s.PostOutL + s.PostOutR, midX = (s.PostOutR - s.PostOutL) / 2f;
        bool models = PortalModelsReady();
        float headerH = models ? portalHeader.Size.y : 0.32f;
        float beamBottom = ceil - headerH;
        float sillTop = models ? portalSill.Size.y : 0.015f;

        var lp = Box(ring, "왼쪽 기둥", new Vector3(-(s.PostInL + s.PostOutL) / 2f, top / 2f, 0f), new Vector3(s.PostOutL - s.PostInL, top, D), trim, true);
        var rp = Box(ring, "오른쪽 기둥", new Vector3((s.PostInR + s.PostOutR) / 2f, top / 2f, 0f), new Vector3(s.PostOutR - s.PostInR, top, D), trim, true);
        var beam = Box(ring, "위 보", new Vector3(midX, (beamBottom + top) / 2f, 0f), new Vector3(width, top - beamBottom, D), trim, true);
        // 문턱 판: 바닥보다 조금 높게(겹친 바닥이 깜빡이지 않게), 아래로 30cm(벌어진 쐐기를 옆에서도 가린다).
        var sill = Box(ring, "문턱 판", new Vector3(midX, (sillTop - 0.3f) / 2f, 0f), new Vector3(width, sillTop + 0.3f, D), dark, true);
        // 발이 빠지지 않게 바닥 밑에 넓은 받침(보이지 않음).
        var catcher = Box(ring, "바닥 틈 받침 (콜라이더만)", new Vector3(midX, -0.305f, 0f), new Vector3(width + 0.6f, 0.6f, D + 0.6f), null, true);
        StripRenderer(catcher);

        if (models)
        {
            foreach (var go in new[] { lp, rp, beam, sill })
            {
                StripRenderer(go);
                go.name += " (콜라이더만)";
            }
            BuildRingModels(s, ring, D, ceil, top);
        }
        else if (warn != null)
        {
            Box(ring, "경고 띠 왼쪽", new Vector3(-s.PostInL + 0.011f, 1.0f, 0f), new Vector3(0.02f, 0.16f, D - 0.12f), warn, false);
            Box(ring, "경고 띠 오른쪽", new Vector3(s.PostInR - 0.011f, 1.0f, 0f), new Vector3(0.02f, 0.16f, D - 0.12f), warn, false);
        }
    }

    static void StripRenderer(GameObject go)
    {
        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null) Object.DestroyImmediate(mr);
        var mf = go.GetComponent<MeshFilter>();
        if (mf != null) Object.DestroyImmediate(mf);
    }

    // ---------- 고리 모델 ----------
    // 계약(미터, +Y 위, +Z 깊이 = 복도 진행, X 폭): PortalPillar 0.60×3.30×1.40(바닥 가운데, 통로 쪽 면 −X),
    // PortalPillarWide 1.30×3.30×1.40(같은 규칙), PortalHeader 3.60×0.50×1.40(밑면 가운데, 자식 Lamp), PortalSill 3.60×0.03×1.40(밑면 가운데).
    // 늘림 허용: 높이 Y 0.95~1.12, 넓은 기둥·보·문턱 X 0.9~1.1, 깊이 Z 0.95~1.05. 넘는 만큼은 늘리지 않고 벽색 판으로 메운다.
    const string SetFolder = "Assets/Models/Set/";
    const float ScaleYMin = 0.95f, ScaleYMax = 1.12f, ScaleXMin = 0.9f, ScaleXMax = 1.1f, ScaleZMin = 0.95f, ScaleZMax = 1.05f;
    static readonly Color LampCoolWhite = new Color(0.867f, 0.902f, 0.949f); // #DDE6F2, 9번 이후 구간 대본과 같은 차가운 흰빛
    const float LampIntensity = 0.35f, LampRange = 2.8f;

    sealed class PortalModel
    {
        public string Name;
        public GameObject Prefab;
        public Bounds Local;      // 모델 루트 기준 메시 범위(늘리기 전)
        public Vector3 Size => Local.size;
        public bool ZSymmetric;   // 깊이(Z)로 대칭이면 Y 180° 돌리기 = X 뒤집기
    }

    static PortalModel portalPillar, portalPillarWide, portalHeader, portalSill;
    static bool portalChecked, portalLogged;

    static bool PortalModelsReady()
    {
        if (!portalChecked)
        {
            portalChecked = true;
            portalPillar = LoadPortal("PortalPillar");
            portalPillarWide = LoadPortal("PortalPillarWide");
            portalHeader = LoadPortal("PortalHeader");
            portalSill = LoadPortal("PortalSill");
        }
        bool ok = portalPillar != null && portalHeader != null && portalSill != null;
        if (!portalLogged)
        {
            portalLogged = true;
            if (!ok)
            {
                var missing = new[] { ("PortalPillar", portalPillar), ("PortalHeader", portalHeader), ("PortalSill", portalSill) }
                    .Where(p => p.Item2 == null).Select(p => p.Item1);
                warnings.Add($"고리 모델이 없어({string.Join(", ", missing)}.fbx, {SetFolder}) 예전 상자(Kit_Trim/Kit_Dark)로 세웠다.");
            }
            else
            {
                string Flip(PortalModel m) => m == null ? "-" : m.ZSymmetric ? "Z 대칭 → 180° 돌림" : "Z 비대칭 → X 스케일 −1";
                log.AppendLine($"  고리 모델: PortalPillar {V3(portalPillar.Size)}({Flip(portalPillar)}), " +
                               (portalPillarWide != null ? $"PortalPillarWide {V3(portalPillarWide.Size)}({Flip(portalPillarWide)}), " : "PortalPillarWide 없음(좁은 기둥 + 뒤 채움), ") +
                               $"PortalHeader {V3(portalHeader.Size)}, PortalSill {V3(portalSill.Size)}. 재질은 PlayProps 세트 규칙(Assets/Art/Play/Play_*).");
            }
        }
        return ok;
    }

    static PortalModel LoadPortal(string name)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SetFolder + name + ".fbx");
        if (prefab == null) return null;
        var pts = new List<Vector3>();
        var rootW2L = prefab.transform.worldToLocalMatrix;
        foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            var m = rootW2L * mf.transform.localToWorldMatrix;
            foreach (var v in mf.sharedMesh.vertices) pts.Add(m.MultiplyPoint3x4(v));
        }
        if (pts.Count == 0) return null;
        var b = new Bounds(pts[0], Vector3.zero);
        foreach (var p in pts) b.Encapsulate(p);
        return new PortalModel { Name = name, Prefab = prefab, Local = b, ZSymmetric = IsZSymmetric(pts, b) };
    }

    // 모든 꼭짓점의 (x, y, 2·cz − z) 짝이 5mm 안에 있으면 Z 대칭.
    static bool IsZSymmetric(List<Vector3> pts, Bounds b)
    {
        const float q = 0.005f;
        var set = new HashSet<(int, int, int)>();
        foreach (var p in pts) set.Add((Mathf.RoundToInt(p.x / q), Mathf.RoundToInt(p.y / q), Mathf.RoundToInt(p.z / q)));
        float cz = b.center.z;
        foreach (var p in pts)
        {
            int x = Mathf.RoundToInt(p.x / q), y = Mathf.RoundToInt(p.y / q), z = Mathf.RoundToInt((2f * cz - p.z) / q);
            bool found = false;
            for (int dx = -1; dx <= 1 && !found; dx++)
                for (int dy = -1; dy <= 1 && !found; dy++)
                    for (int dz = -1; dz <= 1 && !found; dz++)
                        if (set.Contains((x + dx, y + dy, z + dz))) found = true;
            if (!found) return false;
        }
        return true;
    }

    static void BuildRingModels(Seam s, Transform ring, float D, float ceil, float top)
    {
        var fill = s.WallMat != null ? s.WallMat : Mat("Kit_Trim", new Color(0.34f, 0.35f, 0.37f));
        var fillTop = s.CeilMat != null ? s.CeilMat : fill;
        float passW = s.PostInL + s.PostInR;
        float passMid = (s.PostInR - s.PostInL) / 2f;

        float zWant = D / portalHeader.Size.z;
        float sz = Mathf.Clamp(zWant, ScaleZMin, ScaleZMax);
        if (zWant > ScaleZMax) warnings.Add($"고리 {s.Z:F1}: 필요한 깊이 {D:F2}m가 모델 깊이의 {ScaleZMax}배를 넘는다(콜라이더 상자는 {D:F2}m 그대로).");

        // 보: 두 기둥 사이, 밑면 = 통로 윗선, 윗면 = 낮은 쪽 천장.
        var hd = portalHeader;
        float hsx = Mathf.Clamp(passW / hd.Size.x, ScaleXMin, ScaleXMax);
        var header = Place(hd, ring, "보 (PortalHeader)", false, new Vector3(hsx, 1f, sz), null, null, passMid, ceil - hd.Size.y, 0f);

        // 문턱: 두 기둥 사이 바닥.
        var sl = portalSill;
        float ssx = Mathf.Clamp(passW / sl.Size.x, ScaleXMin, ScaleXMax);
        Place(sl, ring, "문턱 (PortalSill)", false, new Vector3(ssx, 1f, sz), null, null, passMid, 0f, 0f);

        // 기둥: 통로 쪽 면을 PostIn에 맞추고, 벽 쪽으로 모자라면 벽색 판으로 PostOut까지 채운다.
        float pillarTopMin = float.MaxValue;
        float depth = Mathf.Max(D, portalHeader.Size.z * sz);
        foreach (int side in new[] { -1, 1 })
        {
            float pin = side < 0 ? s.PostInL : s.PostInR;
            float pout = side < 0 ? s.PostOutL : s.PostOutR;
            float want = pout - pin;
            var pm = (want > 0.95f && portalPillarWide != null) ? portalPillarWide : portalPillar;
            float psx = pm == portalPillarWide ? Mathf.Clamp(want / pm.Size.x, ScaleXMin, ScaleXMax) : 1f;
            float psy = Mathf.Clamp(ceil / pm.Size.y, ScaleYMin, ScaleYMax);
            // 모델은 통로 쪽 면이 −X: 오른쪽(+X) 기둥은 그대로, 왼쪽(−X) 기둥은 뒤집는다.
            bool flip = side < 0;
            var go = side > 0
                ? Place(pm, ring, $"오른쪽 기둥 ({pm.Name})", false, new Vector3(psx, psy, sz), pin, null, 0f, 0f, 0f)
                : Place(pm, ring, $"왼쪽 기둥 ({pm.Name})", flip, new Vector3(psx, psy, sz), null, -pin, 0f, 0f, 0f);
            float modelOuter = pin + pm.Size.x * psx;
            float pTop = pm.Size.y * psy;
            pillarTopMin = Mathf.Min(pillarTopMin, pTop);
            if (pout - modelOuter > 0.01f)
            {
                float x0 = modelOuter, x1 = pout;
                Box(ring, (side < 0 ? "왼" : "오른") + "쪽 기둥 뒤 채움", new Vector3(side * (x0 + x1) / 2f, pTop / 2f, 0f), new Vector3(x1 - x0, pTop, depth), fill, false);
            }
        }

        // 보·기둥 윗면에서 천장 위(구간 사이 천장 쐐기 틈)까지 전체 폭을 덮는 판.
        float fillBottom = Mathf.Min(ceil, pillarTopMin) - 0.005f;
        if (top - fillBottom > 0.01f)
            Box(ring, "천장 쪽 뒤 채움", new Vector3((s.PostOutR - s.PostOutL) / 2f, (fillBottom + top) / 2f, 0f),
                new Vector3(s.PostOutL + s.PostOutR, top - fillBottom, depth), fillTop, false);

        // 보의 Lamp 자리에 약한 차가운 흰빛.
        var lampAt = FindDeep(header.transform, "Lamp");
        var lightGo = new GameObject("고리 표시등 빛");
        lightGo.transform.SetParent(lampAt != null ? lampAt : header.transform, false);
        if (lampAt == null) lightGo.transform.position = ring.TransformPoint(new Vector3(passMid, ceil - hd.Size.y - 0.06f, 0f));
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = LampCoolWhite;
        l.intensity = LampIntensity;
        l.range = LampRange;
        l.shadows = LightShadows.None;
    }

    // 모델을 꺼내 ring 아래에 놓는다. 크기·방향을 건 뒤 메시 범위가 xMin(또는 xMax, 아니면 xCenter)·yMin·zCenter에 오게 옮긴다.
    // flip: Z 대칭 모델은 Y 180° 돌리고, 아니면 X 스케일 −1(이 고리는 정적 배칭을 켜지 않으므로 음수 스케일도 안전).
    static GameObject Place(PortalModel pm, Transform ring, string name, bool flip, Vector3 scale, float? xMin, float? xMax, float xCenter, float yMin, float zCenter)
    {
        var go = (GameObject)Object.Instantiate(pm.Prefab);
        go.name = name;
        go.transform.SetParent(ring, false);
        Quaternion rot = Quaternion.identity;
        if (flip)
        {
            if (pm.ZSymmetric) rot = Quaternion.Euler(0f, 180f, 0f);
            else scale.x = -scale.x;
        }
        go.transform.localRotation = rot;
        go.transform.localScale = scale;
        var m = Matrix4x4.TRS(Vector3.zero, rot, scale);
        var ob = Xform(m, pm.Local);
        float x = xMin.HasValue ? xMin.Value - ob.min.x : xMax.HasValue ? xMax.Value - ob.max.x : xCenter - ob.center.x;
        go.transform.localPosition = new Vector3(x, yMin - ob.min.y, zCenter - ob.center.z);
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        GameObjectUtility.SetStaticEditorFlags(go, 0);
        ApplySetSlots(go);
        return go;
    }

    // PlayProps의 세트 모델 규칙과 같은 재질 에셋(Assets/Art/Play/Play_*): 슬롯 이름 앞머리로 고르고 나머지는 Body(SetBody).
    static void ApplySetSlots(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++)
            {
                string n = ms[i] != null ? ms[i].name.ToLowerInvariant() : "";
                ms[i] = n.StartsWith("trim") ? SlotMat("Play_Trim")
                    : n.StartsWith("screen") ? SlotMat("Play_ScreenFace")
                    : n.StartsWith("emissive") ? SlotMat("Play_SetGlow")
                    : n.StartsWith("glass") ? SlotMat("Play_Glass")
                    : n.StartsWith("dark") ? SlotMat("Play_Dark")
                    : n.StartsWith("cable") ? SlotMat("Play_Cable")
                    : n.StartsWith("warn") ? SlotMat("Play_Warn")
                    : n.StartsWith("accent") ? SlotMat("Prop_Accent")
                    : n.StartsWith("paper") ? SlotMat("Prop_Paper")
                    : SlotMat("Play_SetBody");
            }
            r.sharedMaterials = ms;
            r.shadowCastingMode = ShadowCastingMode.On;
        }
    }

    static readonly Dictionary<string, Material> slotCache = new Dictionary<string, Material>();

    static Material SlotMat(string file)
    {
        if (slotCache.TryGetValue(file, out var m) && m != null) return m;
        m = AssetDatabase.LoadAssetAtPath<Material>(MatDir + file + ".mat");
        if (m == null)
        {
            // PlayProps가 아직 만들지 않았으면 비슷한 Kit 재질로.
            string kit = file.Contains("Dark") || file.Contains("Cable") ? "Kit_Dark" : file.Contains("Warn") ? "Kit_Warn" : "Kit_Trim";
            m = Mat(kit, new Color(0.34f, 0.35f, 0.37f));
            warnings.Add($"재질 {MatDir}{file}.mat이 없어 {kit}로 입혔다.");
        }
        slotCache[file] = m;
        return m;
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        if (root.name == name) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var t = FindDeep(root.GetChild(i), name);
            if (t != null) return t;
        }
        return null;
    }

    static string V3(Vector3 v) => $"{v.x:F2}×{v.y:F2}×{v.z:F2}";

    static GameObject Box(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat, bool collider)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = size;
        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null && mat != null) mr.sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(go.GetComponent<BoxCollider>());
        return go;
    }

    static Material Mat(string name, Color c)
    {
        string path = MatDir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        if (sh == null) return null;
        m = new Material(sh) { name = name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (!AssetDatabase.IsValidFolder("Assets/Art")) AssetDatabase.CreateFolder("Assets", "Art");
        if (!AssetDatabase.IsValidFolder("Assets/Art/Play")) AssetDatabase.CreateFolder("Assets/Art", "Play");
        AssetDatabase.CreateAsset(m, path);
        log.AppendLine("  재질 " + path + "이 없어 새로 만들었다.");
        return m;
    }

    // ---------- 좌표 저장 필드 ----------
    // 월드 점: 구간 변환을 그대로. 월드 방향: 회전만. 로컬 값: 그대로.
    static readonly HashSet<string> PointFields = new HashSet<string> { "PlayTram.MainMarker", "PlayTram.SideMarker" };
    static readonly HashSet<string> VectorFields = new HashSet<string>
    {
        "WorldDoor.Slide", "PlayTram.CenterOffset", "PlayPressFlash.PushWorld", "B4SlidingDoor.slideInWorld",
    };
    static readonly HashSet<string> LocalFields = new HashSet<string> { "WorldClickFeedback.Push", "PlaySetSwitch.targetRest" };
    // 실행 중에만 채우는 값과 그 값이 있다는 표시. 표시가 켜져 있으면 꺼서 실행 시작 때 다시 잡게 한다.
    static readonly Dictionary<string, string> RuntimeFlag = new Dictionary<string, string>
    {
        { "PlayTram", "hasStart" }, { "PlayDoorLamp", "hasRest" }, { "PlayPressFlash", "hasRest" }, { "PlaySetSwitch", "hasRest" },
    };
    static readonly HashSet<string> RuntimeFields = new HashSet<string>
    {
        "PlayTram.startPos", "PlayTram.startCenter", "PlayTram.center", "PlayTram.approachGoal", "PlayTram.stopPoint",
        "PlayTram.firstDir", "PlayTram.legFrom", "PlayTram.startRot", "PlayDoorLamp.watchRest", "PlayPressFlash.rest",
    };

    static void FixStoredCoordinates(Matrix4x4[] M)
    {
        var counts = new Dictionary<string, int>();
        var unknown = new List<string>();
        int resetFlags = 0;
        foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            int k = SegmentIndexOf(mb.transform);
            if (k == 0) continue;
            string type = mb.GetType().Name;
            var so = new SerializedObject(mb);
            if (RuntimeFlag.TryGetValue(type, out var flagName))
            {
                var flag = so.FindProperty(flagName);
                if (flag != null && flag.propertyType == SerializedPropertyType.Boolean && flag.boolValue)
                {
                    flag.boolValue = false;
                    resetFlags++;
                }
            }
            var it = so.GetIterator();
            bool enter = true;
            while (it.Next(enter))
            {
                enter = it.propertyType == SerializedPropertyType.Generic;
                if (it.propertyType != SerializedPropertyType.Vector3 && it.propertyType != SerializedPropertyType.Quaternion) continue;
                string field = it.propertyPath.Split('.')[0];
                string key = type + "." + field;
                if (it.propertyType == SerializedPropertyType.Vector3 && PointFields.Contains(key))
                {
                    it.vector3Value = M[k].MultiplyPoint3x4(it.vector3Value);
                    Count(counts, key + "(점)");
                }
                else if (it.propertyType == SerializedPropertyType.Vector3 && VectorFields.Contains(key))
                {
                    it.vector3Value = M[k].MultiplyVector(it.vector3Value);
                    Count(counts, key + "(방향)");
                }
                else if (LocalFields.Contains(key) || RuntimeFields.Contains(key)) { }
                else
                {
                    bool empty;
                    if (it.propertyType == SerializedPropertyType.Vector3) empty = it.vector3Value == Vector3.zero;
                    else
                    {
                        var q = it.quaternionValue;
                        empty = (q.x == 0f && q.y == 0f && q.z == 0f && (q.w == 0f || q.w == 1f));
                    }
                    if (!empty) unknown.Add($"{Path(mb.transform)} {key} (구간 {k + 1})");
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            if (type == "PlayTram")
            {
                var tram = new SerializedObject(mb).FindProperty("Tram");
                if (tram != null && tram.objectReferenceValue is Transform tt && SegmentIndexOf(tt) != k)
                    warnings.Add($"PlayTram '{Path(mb.transform)}'(구간 {k + 1})과 트램 '{tt.name}'(구간 {SegmentIndexOf(tt) + 1})이 다른 구간이다. 표시 자리는 PlayTram 쪽 구간 기준으로 옮겼다.");
            }
        }

        int lines = 0;
        foreach (var lr in Object.FindObjectsByType<LineRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (lr == null || !lr.useWorldSpace) continue;
            int k = SegmentIndexOf(lr.transform);
            if (k == 0) continue;
            var pts = new Vector3[lr.positionCount];
            lr.GetPositions(pts);
            for (int i = 0; i < pts.Length; i++) pts[i] = M[k].MultiplyPoint3x4(pts[i]);
            lr.SetPositions(pts);
            lines++;
        }

        log.AppendLine("  좌표 저장 필드: " + (counts.Count == 0 ? "옮긴 것 없음" : string.Join(", ", counts.Select(kv => $"{kv.Key} {kv.Value}개"))) +
                       (resetFlags > 0 ? $", 실행 상태 표시 {resetFlags}개를 꺼 실행 때 다시 잡게 함" : "") +
                       (lines > 0 ? $", 월드 좌표 선(LineRenderer) {lines}개" : "") + ".");
        if (unknown.Count > 0)
        {
            warnings.Add($"좌표 저장 필드(처리 안 함) {unknown.Count}개. 월드 좌표라면 굽힘과 어긋난다:");
            foreach (var u in unknown.Take(30)) warnings.Add("  " + u);
        }
    }

    static void Count(Dictionary<string, int> d, string key) => d[key] = d.TryGetValue(key, out int n) ? n + 1 : 1;

    static int SegmentIndexOf(Transform t)
    {
        for (var p = t; p != null; p = p.parent)
        {
            for (int k = frames.Length - 1; k >= 1; k--) if (frames[k] == p) return k;
            if (p == bendRoot) return 0;
        }
        return 0;
    }

    // ---------- 굽기 자료 ----------
    static void CheckBakedData()
    {
        if (StaticOcclusionCulling.umbraDataSize > 0)
        {
            int n = 0;
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (cam == null || !cam.useOcclusionCulling) continue;
                cam.useOcclusionCulling = false;
                EditorUtility.SetDirty(cam);
                n++;
            }
            warnings.Add($"구운 오클루전 자료({StaticOcclusionCulling.umbraDataSize}바이트)가 옛 자리 기준이라 카메라 {n}대의 오클루전 컬링을 껐다.");
        }
        else log.AppendLine("  구운 오클루전 자료 없음(카메라 설정 그대로).");

        int maps = LightmapSettings.lightmaps != null ? LightmapSettings.lightmaps.Length : 0;
        bool data = Lightmapping.lightingDataAsset != null;
        if (maps > 0) warnings.Add($"라이트맵 {maps}장이 있다. 정적 물체는 옮겨도 UV는 그대로지만 구운 빛·그림자는 옛 자리 기준이다(다시 굽기 권함).");
        else log.AppendLine($"  라이트맵 없음{(data ? "(조명 자료 파일은 있음)" : "")}.");

        int probes = 0, baked = 0;
        foreach (var rp in Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (rp == null || SegmentIndexOf(rp.transform) == 0) continue;
            probes++;
            if (rp.mode == ReflectionProbeMode.Baked && rp.bakedTexture != null) baked++;
        }
        if (probes > 0) log.AppendLine($"  반사 프로브 {probes}개가 구간과 함께 돌았다(상자는 축 정렬 그대로){(baked > 0 ? $", 그중 구운 것 {baked}개는 다시 구워야 정확" : "")}.");
    }

    // ---------- 도움 ----------
    static float Median(IEnumerable<float> xs)
    {
        var l = xs.OrderBy(x => x).ToList();
        if (l.Count == 0) return 0f;
        return l.Count % 2 == 1 ? l[l.Count / 2] : (l[l.Count / 2 - 1] + l[l.Count / 2]) / 2f;
    }

    static string Path(Transform t)
    {
        var parts = new List<string>();
        for (var p = t; p != null; p = p.parent) parts.Add(p.name);
        parts.Reverse();
        return string.Join("/", parts);
    }

    static string Short(string path)
    {
        int i = path.LastIndexOf('/');
        return i >= 0 ? path.Substring(i + 1) : path;
    }
}
