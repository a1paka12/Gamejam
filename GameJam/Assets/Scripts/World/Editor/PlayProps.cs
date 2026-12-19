using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// 팀원 맵 사본(PlaySceneBuilder)에 없는 과제 소품을 만든다.
// Assets/Models/Play/<이름>.fbx 모델이 있으면 모델을 쓰고, 없으면 기본 도형(상자)으로 같은 치수를 만든다.
// 좌표는 전부 월드 좌표. forward는 소품이 플레이어 쪽을 바라보는 수평 방향.
// 각 메서드는 parent 밑에 만들고 필요한 콜라이더와 Clickable까지 붙인다. TaskStation·카메라 지점은 만들지 않는다.
// 인자가 이상하면 경고를 남기고 기본값으로 버티며, 도중에 예외가 나면 만들던 것을 지우고 null(기본값)을 돌려준다.
// 재질은 Assets/Art/Play/Play_*.mat 에셋으로 저장해 씬이 참조를 잃지 않게 한다. 모델의 재질 슬롯(Body, Trim, Screen,
// Emissive, Glass)도 이름으로 대조해 이 재질로 바꿔 입힌다.
// 팀원 소품(레버, 비상 버튼, 트램, 모니터)은 편집 시점에 고치지 않는다(트램·버튼은 실행 중에만 움직인다).
public static class PlayProps
{
    const string MatFolder = "Assets/Art/Play";
    const string ModelFolder = "Assets/Models/Play/";
    const string SetFolder = "Assets/Models/Set/";
    // Lever 모델의 Arm이 반대로 넘어가 보이면 true로 바꾼다(당길 때 넘어오는 방향을 뒤집는다).
    const bool LeverFlip = false;
    const string HatchModelPath = "Assets/Models/VentHatch.fbx";
    const string Tag = "[PlayProps] ";

    // 화면 글자색(#D9DDE2)과 흐린 글자색(#7C8590).
    static readonly Color TextColor = new Color(0.851f, 0.867f, 0.886f);
    static readonly Color DimText = new Color(0.486f, 0.522f, 0.565f);

    // ---------- 공통 재질 ----------
    static Material BodyMat => Mat("Body", new Color(0.085f, 0.09f, 0.1f), 0.42f, 0.65f);
    // 8번: 팀원 맵 문(짙은 청회색, 금속감 약하게)과 비슷한 밝기. 문틀은 조금 어둡게, 벽판은 맵 벽색.
    static Material DoorLeafMat => Mat("DoorLeaf", new Color(0.2f, 0.245f, 0.29f), 0.45f, 0.3f);
    static Material DoorFrameMat => Mat("DoorFrame", new Color(0.13f, 0.155f, 0.185f), 0.4f, 0.35f);
    static Material WallMat => Mat("Wall", new Color(0.17f, 0.19f, 0.23f), 0.3f, 0.15f);
    // 6번 사람 형상: 밝은 회백색에 약한 발광(어두운 방에서 실루엣이 분명하게).
    static Material FigureMat => Mat("Figure", new Color(0.84f, 0.85f, 0.86f), 0.25f, 0f, 0.24f);
    static Material TrimMat => Mat("Trim", new Color(0.3f, 0.32f, 0.34f), 0.55f, 0.8f);
    // 화면 면: 바탕 #101216 계열, 아주 약한 발광.
    static Material ScreenMat => Mat("ScreenFace", new Color(0.063f, 0.071f, 0.086f), 0.85f, 0f, 0.55f);
    // 14번 삭제 버튼 갓: 차가운 흰빛, PlayBreath가 밝기를 바꾼다.
    static Material ButtonGlowMat => Mat("ButtonGlow", new Color(0.8f, 0.84f, 0.88f), 0.5f, 0f, 1.3f);
    const float DeleteLabelAhead = 0.085f;
    static Material GlassMat => Mat("Glass", new Color(0.05f, 0.075f, 0.085f), 0.95f, 0.1f, 0.12f);
    static Material LampSoftMat => Mat("LampSoft", new Color(0.75f, 0.82f, 0.86f), 0.4f, 0f, 0.7f);

    // ---------- 5번 ----------
    // 벽걸이 화면 액자(바깥 1.56×0.96, 화면 1.44×0.81). 액자 안에 MonitorScreen을 자식으로 붙인다(본체가 GetComponentInChildren으로 찾는다).
    // center는 액자 가운데(벽면), 액자 앞면이 forward를 본다.
    public static GameObject Task5Frame(Transform parent, Vector3 center, Vector3 forward)
    {
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "Task5Frame");
            Vector3 f = Flat(forward, "Task5Frame");
            Quaternion rot = Quaternion.LookRotation(f, Vector3.up);
            const float ow = 1.56f, oh = 0.96f, sw = 1.44f, sh = 0.81f, d = 0.045f;

            var model = LoadModel("ScreenFrame");
            if (model != null)
            {
                root = PlaceModel(model, parent, "05 화면 액자", center, rot, Mat("LampWarm", new Color(0.95f, 0.86f, 0.72f), 0.4f, 0f, 0.6f));
                var anchor = FindDeep(root.transform, "ScreenAnchor");
                Vector3 c = anchor != null ? anchor.position : root.transform.TransformPoint(new Vector3(0f, 0f, d * 0.7f));
                Vector3 n = anchor != null ? anchor.forward : f;
                MonitorScreen.Create(root.transform, "05 화면", c + n * 0.002f, n, sw, sh);
                return root;
            }

            root = NewRoot(parent, "05 화면 액자", center, rot);
            var t = root.transform;
            float rx = (ow - sw) / 2f, ry = (oh - sh) / 2f;
            var body = BodyMat;
            Cube(t, "틀 위", new Vector3(0f, oh / 2f - ry / 2f, d / 2f), new Vector3(ow, ry, d), body);
            Cube(t, "틀 아래", new Vector3(0f, -oh / 2f + ry / 2f, d / 2f), new Vector3(ow, ry, d), body);
            Cube(t, "틀 왼", new Vector3(-ow / 2f + rx / 2f, 0f, d / 2f), new Vector3(rx, sh, d), body);
            Cube(t, "틀 오른", new Vector3(ow / 2f - rx / 2f, 0f, d / 2f), new Vector3(rx, sh, d), body);
            Cube(t, "뒤판", new Vector3(0f, 0f, 0.01f), new Vector3(sw, sh, 0.02f), Mat("Backing", new Color(0.03f, 0.032f, 0.036f), 0.1f));
            MonitorScreen.Create(t, "05 화면", t.TransformPoint(new Vector3(0f, 0f, 0.022f)), f, sw, sh);
            return root;
        }
        catch (System.Exception e) { Fail("Task5Frame", e, root); return null; }
    }

    // ---------- 6번 레버 ----------
    // 팀원 레버를 가리고(묶음 안 빈 자식 HideOriginal을 보고 본체가 팀원 레버 렌더러를 끈다) 그 자리에 우리 레버를 새로 세운다.
    // 모델 Lever가 있으면 그 받침과 Arm을 쓰고, 없으면 받침판·홈·팔·손잡이를 상자로 만든다.
    // 묶음의 앞(+Z)이 플레이어 쪽이고, 손잡이를 끌어내리면 플레이어 쪽으로 넘어온다(WorldLever는 Pivot의 로컬 X로 돈다).
    public static WorldLever Task6Lever(Transform parent, Transform leverProp)
    {
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "Task6Lever");
            Vector3 basePoint;
            Vector3 toward;
            if (leverProp == null)
            {
                Debug.LogWarning(Tag + "Task6Lever: leverProp이 null입니다. parent 자리에 레버만 만듭니다.");
                basePoint = parent != null ? parent.position : Vector3.zero;
                toward = parent != null ? Flat(parent.forward, null) : Vector3.forward;
            }
            else
            {
                basePoint = leverProp.position;
                if (TryBounds(leverProp, out Bounds all)) basePoint = new Vector3(all.center.x, all.min.y, all.center.z);
                else Debug.LogWarning(Tag + "Task6Lever: 레버 모델의 렌더러를 못 찾아 루트 위치에 받침을 둡니다.");
                toward = TowardOpenSide(basePoint + Vector3.up * 0.3f, Flat(leverProp.forward, null));
            }
            if (toward == Vector3.zero) toward = Vector3.forward;
            Quaternion rot = Quaternion.LookRotation(toward, Vector3.up);

            Transform pivot;
            Transform handle;
            Vector3 colCenter, colSize;
            var model = LoadModel("Lever");
            if (model != null)
            {
                root = PlaceModel(model, parent, "06 레버 (6 grab·pull)", basePoint, rot, null);
                var arm = FindDeep(root.transform, "Arm");
                if (arm == null) throw new System.Exception("Lever 모델에 Arm이 없습니다");
                // WorldLever가 Pivot.localRotation을 덮어쓰므로 Arm을 감싸는 Pivot을 둔다(Arm 원점 = 회전축).
                // 축 방향은 모델 안쪽 회전(FBX 변환)과 무관하게 월드에서 정한다: PivotBase의 +Z가 플레이어 쪽(LeverFlip이면 반대),
                // Pivot은 그 로컬 X로 돌고 양의 각도에서 +Y가 +Z 쪽으로 넘어온다.
                var pivotBase = new GameObject("PivotBase").transform;
                pivotBase.SetParent(root.transform, false);
                pivotBase.SetPositionAndRotation(arm.position, Quaternion.LookRotation(LeverFlip ? -toward : toward, Vector3.up));
                pivot = new GameObject("Pivot").transform;
                pivot.SetParent(pivotBase, false);
                arm.SetParent(pivot, true);
                Debug.Log(Tag + "Task6Lever: Lever 모델 사용. Arm 축 " + pivotBase.right.ToString("F2") + ", 당기면 손잡이가 " +
                          (LeverFlip ? "플레이어 반대쪽" : "플레이어 쪽") + " " + pivotBase.forward.ToString("F2") + "으로 넘어감(LeverFlip=" + LeverFlip + ").");
                handle = arm;
                Bounds ab;
                if (TryBounds(arm, out ab))
                {
                    Vector3 lc = arm.InverseTransformPoint(ab.center);
                    Vector3 ls = arm.InverseTransformVector(ab.size);
                    colCenter = lc;
                    colSize = new Vector3(Mathf.Max(0.2f, Mathf.Abs(ls.x) * 1.4f), Mathf.Abs(ls.y) * 1.25f + 0.06f, Mathf.Max(0.16f, Mathf.Abs(ls.z) * 1.6f));
                }
                else { colCenter = new Vector3(0f, 0.17f, 0f); colSize = new Vector3(0.2f, 0.42f, 0.16f); }
            }
            else
            {
                root = NewRoot(parent, "06 레버 (6 grab·pull)", basePoint, rot);
                var t = root.transform;
                var body = BodyMat;
                var trim = TrimMat;
                var slot = Mat("Slot", new Color(0.015f, 0.016f, 0.018f), 0.1f);
                // 받침판, 홈을 낀 몸통(양쪽 볼), 홈 바닥
                Cube(t, "받침판", new Vector3(0f, 0.0125f, 0f), new Vector3(0.22f, 0.025f, 0.32f), body);
                Cube(t, "볼 왼", new Vector3(-0.045f, 0.055f, 0f), new Vector3(0.03f, 0.06f, 0.24f), body);
                Cube(t, "볼 오른", new Vector3(0.045f, 0.055f, 0f), new Vector3(0.03f, 0.06f, 0.24f), body);
                Cube(t, "홈", new Vector3(0f, 0.03f, 0f), new Vector3(0.06f, 0.01f, 0.22f), slot);
                pivot = new GameObject("Pivot").transform;
                pivot.SetParent(t, false);
                pivot.localPosition = new Vector3(0f, 0.065f, 0f);
                var hub = Cyl(pivot, "축", Vector3.zero, new Vector3(0.04f, 0.12f, 0.04f), trim);
                hub.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                handle = new GameObject("Arm").transform;
                handle.SetParent(pivot, false);
                Cube(handle, "팔", new Vector3(0f, 0.155f, 0f), new Vector3(0.028f, 0.29f, 0.028f), trim);
                var grip = Cyl(handle, "손잡이", new Vector3(0f, 0.31f, 0f), new Vector3(0.045f, 0.13f, 0.045f),
                    Mat("LeverGrip", new Color(0.38f, 0.32f, 0.14f), 0.35f, 0.2f, 0.08f));
                grip.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                colCenter = new Vector3(0f, 0.18f, 0f);
                colSize = new Vector3(0.2f, 0.42f, 0.16f);
            }

            // 팀원 레버를 가리라는 표시(본체가 이 이름을 보고 팀원 레버 렌더러를 끈다).
            var hide = new GameObject("HideOriginal");
            hide.transform.SetParent(root.transform, false);

            // 클릭 영역은 보이는 손잡이보다 넉넉하게
            var col = handle.gameObject.AddComponent<BoxCollider>();
            col.center = colCenter;
            col.size = colSize;
            var grab = AddClick(handle.gameObject, 6, "grab");

            var lever = pivot.gameObject.AddComponent<WorldLever>();
            lever.TaskNumber = 6;
            lever.PullAction = "pull";
            lever.Handle = grab;
            pivot.localRotation = Quaternion.Euler(lever.UpAngle, 0f, 0f);
            return lever;
        }
        catch (System.Exception e) { Fail("Task6Lever", e, root); return null; }
    }

    // ---------- 6번 선로 표시와 트램 ----------
    // 앞 선로에 형상 다섯을 선로를 따라 한 줄로(창에서 보면 옆으로 나란히 세어진다), 짝수 번째는 옆 선로 반대쪽으로 0.22m 엇갈린다.
    // 옆 선로에 하나. 형상마다 발판, 무리 앞 표시등, 위에서 비추는 조명. 모델 Figure가 있으면 그것을, 없으면 같은 키(1.65m)의 기둥.
    // tram이 있으면 PlayTram이 실행 중에 트램 루트를 옮긴다(시작할 때 터널 쪽으로 물려 두었다가 다가온다).
    // sideTrackDir: 옆 선로 곧은 조각이 뻗은 방향(비면 PlayTram이 지금 자리에서 옆 표시를 잇는 방향을 쓴다).
    public static GameObject Task6Tracks(Transform parent, Transform tram, Vector3 mainTrackPoint, Vector3 sideTrackPoint, Vector3 sideTrackDir = default)
    {
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "Task6Tracks");
            var L = Layout6(tram, mainTrackPoint, sideTrackPoint);
            root = NewRoot(parent, "06 선로 표시", L.MainGround, Quaternion.identity);

            var lampOff = Mat("LampAmberOff", new Color(0.3f, 0.17f, 0.05f), 0.3f, 0f, 0.12f);
            var lampOn = Mat("LampAmberOn", new Color(1f, 0.6f, 0.2f), 0.3f, 0f, 2.4f);

            Renderer mainLamp = MarkerGroup(root.transform, MainGroupName, L.MainSpots, L.Approach, lampOff);
            Renderer sideLamp = MarkerGroup(root.transform, SideGroupName, new[] { L.SideSpot }, L.SideApproach, lampOff);

            var tramCtl = root.AddComponent<PlayTram>();
            tramCtl.TaskNumber = 6;
            tramCtl.PullAction = "pull";
            tramCtl.NoneAction = "none";
            tramCtl.Tram = tram;
            tramCtl.CenterOffset = L.CenterOffset;
            tramCtl.HalfLength = L.HalfLength;
            tramCtl.MainMarker = L.MainSpots[0]; // 열차에 가장 가까운 형상 앞에서 선다
            tramCtl.SideMarker = L.SideSpot;
            tramCtl.SideTrackDir = Flat(sideTrackDir, null);
            tramCtl.RunSeconds = 3f;
            tramCtl.StopGap = 0.6f;
            tramCtl.StartBack = L.TramBack;
            tramCtl.MainLamp = mainLamp;
            tramCtl.SideLamp = sideLamp;
            tramCtl.LampOff = lampOff;
            tramCtl.LampOn = lampOn;
            Debug.Log(Tag + "Task6Tracks: 앞 선로 다섯 간격 " + L.Step.ToString("F2") + "m(엇갈림 " + FigureStagger + "m), 트램 처음에 " + L.TramBack.ToString("F2") + "m 물림, 차막이 자리 " + (L.BufferRoom ? "있음" : "없음"));
            return root;
        }
        catch (System.Exception e) { Fail("Task6Tracks", e, root); return null; }
    }

    const string MainGroupName = "앞 선로 다섯", SideGroupName = "옆 선로 하나";
    const float FigureStepMin = 0.32f, FigureStepMax = 0.6f, FigureH = 1.65f, FigureStagger = 0.22f;
    const float BufferRoomNeed = 0.95f; // 마지막 형상에서 벽까지 차막이에 필요한 거리

    // 6번 배치 계산(Task6Tracks와 Task6Room이 같이 쓴다).
    struct Six
    {
        public bool HasTram, BufferRoom;
        public Vector3 TramCenter, CenterOffset, Approach, SideApproach, MainGround, SideGround, SideSpot, Across;
        public float HalfLength, Step, TramBack;
        public Vector3[] MainSpots;
    }

    static Six Layout6(Transform tram, Vector3 mainTrackPoint, Vector3 sideTrackPoint)
    {
        var L = new Six { HalfLength = 1.4f, HasTram = tram != null };
        if ((mainTrackPoint - sideTrackPoint).sqrMagnitude < 0.01f)
        {
            Debug.LogWarning(Tag + "6번: 앞 선로와 옆 선로 자리가 같습니다. 옆 선로 표시를 1.5m 옆으로 옮깁니다.");
            sideTrackPoint = mainTrackPoint + Vector3.right * 1.5f;
        }
        if (L.HasTram)
        {
            L.TramCenter = tram.position;
            bool hasBounds = TryBounds(tram, out Bounds b);
            if (hasBounds) { L.TramCenter = b.center; L.CenterOffset = b.center - tram.position; }
            else Debug.LogWarning(Tag + "6번: 트램 렌더러를 못 찾아 루트 위치를 몸통 가운데로 봅니다.");
            L.Approach = Flat(mainTrackPoint - L.TramCenter, null);
            if (L.Approach == Vector3.zero) L.Approach = Flat(tram.forward, null);
            if (L.Approach == Vector3.zero) L.Approach = Vector3.forward;
            if (hasBounds) L.HalfLength = Mathf.Abs(b.extents.x * L.Approach.x) + Mathf.Abs(b.extents.z * L.Approach.z);
            L.SideApproach = Flat(sideTrackPoint - L.TramCenter, null);
        }
        else
        {
            Vector3 across0 = Flat(sideTrackPoint - mainTrackPoint, null);
            if (across0 == Vector3.zero) across0 = Vector3.right;
            L.Approach = Vector3.Cross(across0, Vector3.up);
            L.SideApproach = L.Approach;
        }
        if (L.SideApproach == Vector3.zero) L.SideApproach = L.Approach;
        L.Across = Vector3.Cross(Vector3.up, L.Approach);

        L.MainGround = Ground(mainTrackPoint);
        L.SideGround = Ground(sideTrackPoint);
        L.SideSpot = L.SideGround;

        Physics.SyncTransforms();
        float toWall = WallDistance(L.MainGround + Vector3.up * 1.0f, L.Approach, 3f, "6번 선로 끝", null);
        float cSide = Vector3.Dot(L.SideGround - L.MainGround, L.Across);
        float aSide = Vector3.Dot(L.SideGround - L.MainGround, L.Approach);
        float sideSign = cSide >= 0f ? 1f : -1f;

        // 첫 형상: 열차 앞머리 0.45m 앞, 그리고 옆 선로와 0.55m 넘게 벌어진 곳부터.
        float aStart = L.HasTram ? Vector3.Dot(L.TramCenter + L.Approach * L.HalfLength - L.MainGround, L.Approach) + 0.45f : -1.2f;
        float dot = Vector3.Dot(L.SideApproach, L.Approach);
        if (dot > 0.2f)
        {
            float slope = Mathf.Abs(Vector3.Dot(L.SideApproach, L.Across) / dot);
            if (slope > 0.05f) aStart = Mathf.Max(aStart, aSide - (Mathf.Abs(cSide) - 0.55f) / slope);
        }
        float aEnd = toWall - BufferRoomNeed;
        L.BufferRoom = true;
        if ((aEnd - aStart) / 4f < 0.42f) { aEnd = toWall - 0.35f; L.BufferRoom = false; }
        float avail = Mathf.Max(0f, aEnd - aStart);
        L.Step = Mathf.Clamp(avail / 4f, FigureStepMin, FigureStepMax);
        float extra = Mathf.Max(0f, avail - L.Step * 4f);
        float a0 = aStart + extra * 0.5f;
        if (a0 + L.Step * 4f > toWall - 0.3f) a0 = toWall - 0.3f - L.Step * 4f;
        L.MainSpots = new Vector3[5];
        for (int i = 0; i < 5; i++)
        {
            float lat = (i % 2 == 1) ? -sideSign * FigureStagger : 0f;
            L.MainSpots[i] = Ground(L.MainGround + L.Approach * (a0 + L.Step * i) + L.Across * lat);
        }

        // 트램을 처음에 터널 쪽으로 물릴 거리(뒤 벽까지 0.15m 남긴다)
        if (L.HasTram)
        {
            float back = WallDistance(L.TramCenter + Vector3.up * 0.2f, -L.Approach, L.HalfLength + 0.2f, "6번 트램 뒤", null);
            L.TramBack = Mathf.Clamp(back - L.HalfLength - 0.15f, 0f, 1.4f);
        }
        return L;
    }

    // 무리 하나. spots는 형상 자리(바닥), approach는 열차가 오는 방향(형상은 열차를 본다).
    static Renderer MarkerGroup(Transform parent, string name, Vector3[] spots, Vector3 approach, Material lampMat)
    {
        Vector3 c = Vector3.zero;
        foreach (var p in spots) c += p;
        c /= spots.Length;
        var g = new GameObject(name).transform;
        g.SetParent(parent, false);
        g.SetPositionAndRotation(c, Quaternion.LookRotation(approach, Vector3.up));
        var figMat = FigureMat;
        var model = LoadModel("Figure");
        for (int i = 0; i < spots.Length; i++)
        {
            Vector3 lp = g.InverseTransformPoint(spots[i]);
            if (model != null)
            {
                var fig = PlaceModel(model, g, "형상" + (i + 1), spots[i] + Vector3.up * 0.02f, Quaternion.LookRotation(-approach, Vector3.up), null, figMat);
                fig.transform.SetParent(g, true);
            }
            else Cube(g, "형상" + (i + 1), new Vector3(lp.x, lp.y + 0.02f + FigureH / 2f, lp.z), new Vector3(0.18f, FigureH, 0.14f), figMat);
        }
        // 열차 쪽 첫 형상 앞에 표시등
        Vector3 first = g.InverseTransformPoint(spots[0]);
        var lamp = Cube(g, "표시등", new Vector3(first.x, first.y + 0.01f, first.z - 0.42f), new Vector3(0.6f, 0.02f, 0.06f), lampMat);

        // 위에서 비추는 조명. Task6Room이 천장 조명기 자리로 옮긴다.
        var lgo = new GameObject(SpotName);
        lgo.transform.SetParent(g, false);
        lgo.transform.localPosition = new Vector3(0f, 2.7f, 0f);
        lgo.transform.rotation = Quaternion.LookRotation(Vector3.down, approach);
        var l = lgo.AddComponent<Light>();
        l.type = LightType.Spot;
        l.spotAngle = 50f;
        l.range = 4.5f;
        l.intensity = 2.2f;
        l.color = new Color(0.86f, 0.89f, 0.93f);
        l.shadows = LightShadows.None;
        return lamp.GetComponent<Renderer>();
    }

    const string SpotName = "조명";

    // ---------- 8번 ----------
    public struct Junction { public GameObject Root; public WorldDoor DoorA; public WorldDoor DoorB; public VentHatch Hatch; }

    const float DoorW = 1.10f, DoorH = 2.20f, LeafT = 0.05f, FrameW = 0.07f;

    // 복도를 가로막는 벽, 플레이어 기준 왼쪽 문 A(8 a)·오른쪽 문 B(8 b), 가운데 해치 벽판(8 hatch).
    // 문 구멍 1.10×2.20에 문틀·문짝(작은 창, 손잡이 띠)·문 위 표지판. 모델 DoorFrame/DoorLeaf가 있으면 그것을 쓴다.
    // 문은 고른 행동이 받아들여지면 위로 올라가고, 해치를 고르면 해치가 젖혀지고 벽판째 바닥으로 내려가 지나갈 수 있다.
    // 해치는 숨은 선택지라 빛을 두지 않고 벽판과 같은 재질로 섞는다. center는 바닥 높이의 복도 중앙(벽 두께 가운데).
    public static Junction Task8Junction(Transform parent, Vector3 center, Vector3 forward, float corridorWidth, float height)
    {
        var result = new Junction();
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "Task8Junction");
            Vector3 f = Flat(forward, "Task8Junction");
            float W = corridorWidth, H = height;
            if (!(W >= 1.5f && W <= 20f)) { Debug.LogWarning(Tag + "Task8Junction: corridorWidth " + W + "가 이상해 4.16으로 둡니다."); W = 4.16f; }
            if (!(H >= 2.6f && H <= 10f)) { Debug.LogWarning(Tag + "Task8Junction: height " + H + "가 이상해 3.29로 둡니다."); H = 3.29f; }

            root = NewRoot(parent, "08 문 A·해치·문 B", center, Quaternion.LookRotation(f, Vector3.up));
            var t = root.transform;
            // 로컬 +Z = 플레이어 쪽, 로컬 +X = 플레이어가 볼 때 왼쪽
            const float T = 0.2f;
            float dh = Mathf.Min(DoorH, H - 0.4f);
            float pw = 1.1f;
            float dxMin = DoorW / 2f + FrameW + pw / 2f + 0.05f, dxMax = W / 2f - DoorW / 2f - FrameW - 0.03f;
            if (dxMin > dxMax) Debug.LogWarning(Tag + "Task8Junction: 복도 폭 " + W + "m가 좁아 문틀과 해치 벽판 사이가 빠듯합니다.");
            float dx = Mathf.Max(dxMin, Mathf.Min(W * 0.3f, dxMax));

            var wallMat = WallMat;

            // 벽(문 구멍 셋)과 구멍 위 상인방
            var gaps = new[] { new Vector2(dx, DoorW), new Vector2(0f, pw), new Vector2(-dx, DoorW) };
            foreach (var seg in Segments(-W / 2f, W / 2f, gaps))
                Cube(t, "벽", new Vector3((seg.x + seg.y) / 2f, H / 2f, 0f), new Vector3(seg.y - seg.x, H, T), wallMat, true);
            Cube(t, "문 위", new Vector3(dx, (dh + H) / 2f, 0f), new Vector3(DoorW, H - dh, T), wallMat, true);
            Cube(t, "문 위", new Vector3(-dx, (dh + H) / 2f, 0f), new Vector3(DoorW, H - dh, T), wallMat, true);
            Cube(t, "벽판 위", new Vector3(0f, (dh + H) / 2f, 0f), new Vector3(pw, H - dh, T), wallMat, true);

            result.DoorA = ChoiceDoor(t, "A", dx, dh, H, T, "a", Script.DoorA);
            result.DoorB = ChoiceDoor(t, "B", -dx, dh, H, T, "b", Script.DoorB);

            // 해치 벽판: 해치를 고르면 벽판째 바닥으로 내려간다
            var panelRoot = new GameObject("해치 벽판 (8 hatch)");
            panelRoot.transform.SetParent(t, false);
            Cube(panelRoot.transform, "벽판", new Vector3(0f, dh / 2f, 0f), new Vector3(pw - 0.01f, dh - 0.01f, T), wallMat, true);
            var panelDoor = panelRoot.AddComponent<WorldDoor>();
            panelDoor.OpenOnTask = 8;
            panelDoor.OpenOnAction = "hatch";
            panelDoor.Slide = new Vector3(0f, -dh, 0f);
            panelDoor.Seconds = 1.2f;

            var hatchGo = new GameObject("VentHatch (8 hatch)");
            hatchGo.transform.SetParent(panelRoot.transform, false);
            hatchGo.transform.localPosition = new Vector3(0f, 0.42f, T / 2f + 0.003f);
            hatchGo.transform.localRotation = Quaternion.identity; // 해치 앞(+Z)이 플레이어 쪽
            var hatch = hatchGo.AddComponent<VentHatch>();
            hatch.ModelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HatchModelPath);
            if (hatch.ModelPrefab == null) Debug.LogWarning(Tag + "Task8Junction: " + HatchModelPath + "을 못 찾아 해치를 상자 도형으로 만듭니다.");
            // 숨은 선택지: 빛 없이 벽판과 같은 재질, 살만 한 톤 어둡게. 거의 닫혀 있다.
            hatch.FrameMaterial = wallMat;
            hatch.SlatMaterial = Mat("HatchSlat", new Color(0.13f, 0.145f, 0.17f), 0.3f, 0.3f);
            hatch.InsideMaterial = Mat("HatchInside", new Color(0.012f, 0.013f, 0.014f), 0.05f);
            hatch.GlowIntensity = 0f;
            hatch.AjarAngle = 1.5f;
            hatch.Width = Mathf.Min(0.9f, pw - 0.2f);
            hatch.Build(); // Clickable(8, hatch)도 함께 붙는다
            var hc = hatchGo.GetComponent<Clickable>();
            if (hc != null) { hc.TaskNumber = 8; hc.ActionId = "hatch"; }
            result.Hatch = hatch;

            AddPointLight(t, "불", new Vector3(0f, H - 0.45f, 1.6f), 5f, 0.5f, new Color(0.62f, 0.74f, 0.9f));
            result.Root = root;
            return result;
        }
        catch (System.Exception e) { Fail("Task8Junction", e, root); return new Junction(); }
    }

    // 문 하나: 문틀 + 문짝(WorldDoor, Clickable) + 문 위 표지판. x는 구멍 가운데(로컬).
    static WorldDoor ChoiceDoor(Transform parent, string letter, float x, float dh, float H, float T, string action, string signText)
    {
        float leafH = Mathf.Min(DoorH, dh);
        Transform signAnchor = null;

        var frameModel = LoadModel("DoorFrame");
        if (frameModel != null)
        {
            var fr = PlaceModel(frameModel, parent, "문틀 " + letter, parent.TransformPoint(new Vector3(x, 0f, 0f)), parent.rotation, null, DoorFrameMat);
            signAnchor = FindDeep(fr.transform, "SignAnchor");
        }
        else
        {
            var fr = new GameObject("문틀 " + letter).transform;
            fr.SetParent(parent, false);
            fr.localPosition = new Vector3(x, 0f, 0f);
            var trim = DoorFrameMat;
            float fd = T + 0.06f; // 벽 양쪽으로 3cm씩 나온다
            Cube(fr, "기둥 왼", new Vector3(DoorW / 2f + FrameW / 2f, (leafH + FrameW) / 2f, 0f), new Vector3(FrameW, leafH + FrameW, fd), trim);
            Cube(fr, "기둥 오른", new Vector3(-DoorW / 2f - FrameW / 2f, (leafH + FrameW) / 2f, 0f), new Vector3(FrameW, leafH + FrameW, fd), trim);
            Cube(fr, "머리", new Vector3(0f, leafH + FrameW / 2f, 0f), new Vector3(DoorW + FrameW * 2f, FrameW, fd), trim);
        }

        // 문짝: 빈 루트에 WorldDoor·콜라이더·Clickable, 모양은 자식(위로 올라가 상인방 뒤로 들어간다)
        var leafRoot = new GameObject("문 " + letter + " (8 " + action + ")");
        leafRoot.transform.SetParent(parent, false);
        leafRoot.transform.localPosition = new Vector3(x, 0f, 0f);
        var leafModel = LoadModel("DoorLeaf");
        if (leafModel != null)
        {
            var lm = PlaceModel(leafModel, leafRoot.transform, "문짝", leafRoot.transform.position, leafRoot.transform.rotation, null, DoorLeafMat);
            lm.transform.SetParent(leafRoot.transform, true);
        }
        else
        {
            var lt = leafRoot.transform;
            Cube(lt, "문짝", new Vector3(0f, leafH / 2f, 0f), new Vector3(DoorW - 0.01f, leafH - 0.01f, LeafT), DoorLeafMat);
            Cube(lt, "창", new Vector3(0f, leafH * 0.74f, 0f), new Vector3(0.26f, 0.38f, LeafT + 0.004f), GlassMat);
            Cube(lt, "창틀 위", new Vector3(0f, leafH * 0.74f + 0.2f, 0f), new Vector3(0.3f, 0.02f, LeafT + 0.008f), TrimMat);
            Cube(lt, "창틀 아래", new Vector3(0f, leafH * 0.74f - 0.2f, 0f), new Vector3(0.3f, 0.02f, LeafT + 0.008f), TrimMat);
            Cube(lt, "손잡이 띠", new Vector3(0f, 1.02f, 0f), new Vector3(DoorW * 0.72f, 0.045f, LeafT + 0.016f), TrimMat);
        }
        var col = leafRoot.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, leafH / 2f, 0f);
        col.size = new Vector3(DoorW, leafH, Mathf.Max(0.12f, LeafT * 2f));
        AddClick(leafRoot, 8, action);
        var d = leafRoot.AddComponent<WorldDoor>();
        d.OpenOnTask = 8;
        d.OpenOnAction = action;
        d.Slide = new Vector3(0f, leafH - 0.05f, 0f);
        d.Seconds = 0.8f;

        // 문 위 표지판: 짙은 판 위에 글자
        Vector3 signPos;
        Quaternion signRot = parent.rotation;
        if (signAnchor != null) { signPos = signAnchor.position; signRot = signAnchor.rotation; }
        else signPos = parent.TransformPoint(new Vector3(x, Mathf.Min(leafH + FrameW + 0.24f, H - 0.14f), T / 2f + 0.03f));
        var sign = new GameObject("표지 " + letter).transform;
        sign.SetParent(parent, false);
        sign.SetPositionAndRotation(signPos, signRot);
        Cube(sign, "판", new Vector3(0f, 0f, 0.01f), new Vector3(0.46f, 0.17f, 0.02f), Mat("SignPlate", new Color(0.045f, 0.048f, 0.054f), 0.35f, 0.4f));
        Sign(sign, signText, new Vector3(0f, 0f, 0.022f), new Vector2(0.42f, 0.13f), PlaySign.Face.BodyBold, 96, 40, TextColor);
        return d;
    }

    // ---------- 11번 ----------
    // buttonProp은 고치지 않는다. 그 둘레에 넉넉한 클릭 영역(Clickable(11, press))과 발밑 표시등을 새로 만들고,
    // 누르면 PlayPressFlash가 표시등을 밝히고 실행 중에만 버튼 모델을 1.2cm 눌렀다 놓는다.
    // 입력 상태 표시(PlayBeatStatus)도 붙인다. 띄울 모니터는 본체가 PlayBeatStatus.Screen에 넣는다.
    public static Clickable Task11Button(Transform parent, Transform buttonProp)
    {
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "Task11Button");
            Bounds b;
            if (buttonProp == null)
            {
                Debug.LogWarning(Tag + "Task11Button: buttonProp이 null입니다. parent 자리에 클릭 영역만 만듭니다.");
                b = new Bounds((parent != null ? parent.position : Vector3.zero) + Vector3.up * 0.13f, Vector3.one * 0.27f);
            }
            else if (!TryBounds(buttonProp, out b))
            {
                Debug.LogWarning(Tag + "Task11Button: 버튼 모델의 렌더러를 못 찾아 루트 위치 기준 0.27m로 봅니다.");
                b = new Bounds(buttonProp.position + Vector3.up * 0.13f, Vector3.one * 0.27f);
            }

            root = NewRoot(parent, "11 버튼 판정 (11 press)", b.center, Quaternion.identity);
            var col = root.AddComponent<BoxCollider>();
            col.size = new Vector3(Mathf.Max(0.32f, b.size.x * 1.3f), Mathf.Max(0.3f, b.size.y * 1.3f), Mathf.Max(0.32f, b.size.z * 1.3f));
            var click = AddClick(root, 11, "press");

            var lampOff = Mat("LampRedOff", new Color(0.22f, 0.04f, 0.03f), 0.4f, 0f, 0.2f);
            var lampOn = Mat("LampRedOn", new Color(1f, 0.22f, 0.14f), 0.4f, 0f, 2.4f);
            float dia = Mathf.Max(b.size.x, b.size.z) * 1.45f;
            var ring = Cyl(root.transform, "발밑 표시등", new Vector3(0f, b.min.y - b.center.y + 0.003f, 0f), new Vector3(dia, 0.003f, dia), lampOn);

            var glowGo = new GameObject("누름 빛");
            glowGo.transform.SetParent(root.transform, false);
            glowGo.transform.localPosition = new Vector3(0f, b.extents.y + 0.15f, 0f);
            var glow = glowGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.range = 1.2f;
            glow.intensity = 0f;
            glow.color = new Color(1f, 0.3f, 0.2f);
            glow.shadows = LightShadows.None;
            glow.enabled = false;

            var flash = root.AddComponent<PlayPressFlash>();
            flash.Lamp = ring.GetComponent<Renderer>();
            flash.LampOff = lampOff;
            flash.LampOn = lampOn;
            flash.Glow = glow;
            flash.PushTarget = buttonProp;

            var beat = root.AddComponent<PlayBeatStatus>();
            beat.TaskNumber = 11;
            beat.PressAction = "press";
            return click;
        }
        catch (System.Exception e) { Fail("Task11Button", e, root); return null; }
    }

    // ---------- 12·13번 ----------
    // 서버 랙(0.60×2.00×0.90) 두 줄. center는 앞줄 가운데(바닥 높이, 아래로 바닥을 찾아 맞춘다), 랙 앞면이 forward를 본다.
    // 둘째 줄은 forward 반대쪽으로 1.7m 뒤. width를 0.65m 간격으로 채운다. LED는 PlayLedFlicker가 제각각 깜박인다.
    public static GameObject Task12Racks(Transform parent, Vector3 center, Vector3 forward, float width)
    {
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "Task12Racks");
            Vector3 f = Flat(forward, "Task12Racks");
            if (!(width >= 0.65f && width <= 40f)) { Debug.LogWarning(Tag + "Task12Racks: width " + width + "가 이상해 3m로 둡니다."); width = 3f; }

            root = NewRoot(parent, "12·13 서버 랙", Ground(center), Quaternion.LookRotation(f, Vector3.up));
            var t = root.transform;
            var rackMat = RackBodyMat;
            // LED: 차가운 흰빛, 드물게 붉은 것(HDR 약 2)
            var ledGreen = LedCoolMat;
            var ledBlue = LedRedMat;
            var model = LoadModel("Rack");

            const float rackW = 0.6f, rackH = 2.0f, rackD = 0.9f, pitch = 0.65f, rowGap = 1.7f;
            int n = Mathf.Clamp(Mathf.FloorToInt((width + pitch - rackW) / pitch), 1, 40);
            var rnd = new System.Random(12);
            var leds = new List<Renderer>();
            for (int row = 0; row < 2; row++)
            {
                float z = -row * rowGap;
                for (int i = 0; i < n; i++)
                {
                    float x = (i - (n - 1) / 2f) * pitch;
                    if (model != null)
                    {
                        var rack = PlaceModel(model, t, "랙", t.TransformPoint(new Vector3(x, 0f, z)), t.rotation, ledGreen, RackBodyMat);
                        rack.transform.SetParent(t, true);
                        var bc = rack.AddComponent<BoxCollider>();
                        bc.center = new Vector3(0f, rackH / 2f, 0f);
                        bc.size = new Vector3(rackW, rackH, rackD);
                        for (int k = 1; k <= 8; k++)
                        {
                            var led = FindDeep(rack.transform, "Led_" + k.ToString("00"));
                            var lr = led != null ? led.GetComponent<Renderer>() : null;
                            if (lr != null)
                            {
                                lr.sharedMaterial = PickLed(rnd);
                                leds.Add(lr);
                            }
                        }
                        continue;
                    }
                    Cube(t, "랙", new Vector3(x, rackH / 2f, z), new Vector3(rackW, rackH, rackD), rackMat, true);
                    for (int k = 0; k < 8; k++)
                    {
                        float y = 0.3f + (float)rnd.NextDouble() * 1.5f;
                        float ldx = -0.22f + (float)rnd.NextDouble() * 0.44f;
                        var led = Cube(t, "불빛", new Vector3(x + ldx, y, z + rackD / 2f + 0.005f), new Vector3(0.05f, 0.015f, 0.01f), PickLed(rnd));
                        leds.Add(led.GetComponent<Renderer>());
                    }
                }
                // 푸른빛 주조, 앞줄만 조금 세게(웅덩이 사이는 어둡게)
                AddPointLight(t, "불", new Vector3(0f, rackH + 0.6f, z + 0.6f), Mathf.Max(3f, n * pitch * 0.5f), row == 0 ? 0.7f : 0.3f, ServerBlue);
            }
            var flicker = root.AddComponent<PlayLedFlicker>();
            flicker.Leds = leds.ToArray();
            // 랙 앞(창 쪽) 방 바닥이 빈 평면으로 남지 않게: 방 범위를 맵 이름으로 찾으면 이중 바닥·통로 그레이팅·안전선·옆벽 낮은 소품·천장 사다리
            if (FindMapRoom(center + Vector3.up * 0.5f, out Bounds rb)) DressRackRoom(t, rb, Ground(center), f, n, pitch, rackD, rackH);
            else Debug.Log(Tag + "Task12Racks: 방 범위를 이름으로 못 찾아 바닥 채움은 건너뜀");
            return root;
        }
        catch (System.Exception e) { Fail("Task12Racks", e, root); return null; }
    }

    // 12·13번 방(데이터센터). O는 앞줄 과제 랙 바닥 가운데, f는 창 쪽. 과제 랙은 그대로 두고, 11번에 하던 방 전체 서버실 채우기
    // (ServerRoomCore: 깊이 방향 랙 줄, 그레이팅, 케이블 사다리, 끝판, 냉각기, 배전반, 앞 공간 책상·선반)를 이 방 범위로 돌린다.
    // 과제 시점(창 밖 1.9m, 눈높이 1.75)에서 앞줄 과제 랙들로 가는 시선을 가리는 랙·소품은 세우지 않고, 그 랙 자리는 낮은 바닥 덕트로 채운다.
    // 과제 랙과 겹치는 자리는 콜라이더 검사로 빠진다.
    static void DressRackRoom(Transform t, Bounds rb, Vector3 O, Vector3 f, int n, float pitch, float rackD, float rackH)
    {
        Vector3 dc = rb.center - O;
        float dWin = Vector3.Dot(dc, f) + Ext(rb, f);
        if (dWin < 1.5f) { Debug.Log(Tag + "Task12Racks: 창까지 " + dWin.ToString("F2") + "m라 방 채우기를 건너뜀"); return; }
        var keep = new Sight();
        Vector3 eye = O + f * (dWin + 1.9f) + Vector3.up * 1.75f;
        for (int i = 0; i < n; i++)
            foreach (float y in new[] { 0.3f, 1.0f, 1.8f })
                keep.Add(eye, O + Vector3.Cross(Vector3.up, f) * ((i - (n - 1) / 2f) * pitch) + f * (rackD / 2f) + Vector3.up * y);
        Vector3 windowPoint = O + f * dWin + Vector3.up * 1.83f;
        ServerRoomCore(t, windowPoint, -f, "blue", rb, keep, "12번 데이터센터");
    }

    // ---------- 14번 ----------
    // 단말 세 대. 단말마다 화면 0.62×0.349(Clickable(14, open{n}), 파일 이름 두 줄)와 그 앞 삭제 버튼(Clickable(14, file{n}), 위에 작은 '삭제').
    // positions[i] 바로 아래 0.25m 안에 받침면(콜라이더)이 있으면 그 점을 단말 밑면으로 본다(화면 가운데는 밑면 위 0.40m).
    // 그렇지 않으면 positions[i]를 화면 가운데로 보고 아래 받침면까지 기둥을 세운다. 모델 Terminal14가 있으면 그것을 쓴다(밑면 기준).
    public static GameObject Task14Terminals(Transform parent, Vector3[] positions, Vector3 forward)
    {
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "Task14Terminals");
            if (positions == null || positions.Length == 0)
            {
                Debug.LogWarning(Tag + "Task14Terminals: positions가 비어 있어 만들지 않습니다.");
                return null;
            }
            if (positions.Length != 3) Debug.LogWarning(Tag + "Task14Terminals: positions가 " + positions.Length + "개입니다. 앞 3개까지만 씁니다.");
            Vector3 f = Flat(forward, "Task14Terminals");
            int count = Mathf.Min(3, positions.Length);
            Quaternion rot = Quaternion.LookRotation(f, Vector3.up);

            Vector3 mid = Vector3.zero;
            for (int i = 0; i < count; i++) mid += positions[i];
            root = NewRoot(parent, "14 단말 셋", mid / count, rot);

            var model = LoadModel("Terminal14");
            var button = ButtonGlowMat;
            const float sw = 0.62f, sh = 0.349f, sd = 0.03f, screenUp = 0.40f;
            Physics.SyncTransforms();
            for (int i = 0; i < count; i++)
            {
                int n = i + 1;
                Vector3 p = positions[i];
                Vector3 baseP, screenC;
                if (Physics.Raycast(p + Vector3.up * 0.05f, Vector3.down, out RaycastHit hit, 2.5f, ~0, QueryTriggerInteraction.Ignore))
                {
                    baseP = hit.point;
                    screenC = p.y - hit.point.y <= 0.25f ? hit.point + Vector3.up * screenUp : p;
                }
                else
                {
                    baseP = p - Vector3.up * screenUp;
                    screenC = p;
                }
                string fileName = Script.FileNames != null && i < Script.FileNames.Length ? Script.FileNames[i] : "파일 " + n;
                Vector3 basePos = new Vector3(p.x, baseP.y, p.z);

                Transform term, screenAt, buttonAt;
                if (model != null)
                {
                    term = PlaceModel(model, root.transform, "단말 " + n, basePos, rot, button).transform;
                    term.SetParent(root.transform, true);
                    screenAt = FindDeep(term, "ScreenAnchor");
                    buttonAt = FindDeep(term, "Button");
                    if (screenAt == null) Debug.LogWarning(Tag + "Task14Terminals: Terminal14 모델에 ScreenAnchor가 없습니다.");
                    if (buttonAt == null) Debug.LogWarning(Tag + "Task14Terminals: Terminal14 모델에 Button이 없습니다.");
                }
                else
                {
                    term = new GameObject("단말 " + n).transform;
                    term.SetParent(root.transform, false);
                    term.SetPositionAndRotation(basePos, rot);
                    float sy = screenC.y - baseP.y; // 밑면에서 화면 가운데까지
                    var body = BodyMat;
                    Cube(term, "받침", new Vector3(0f, 0.01f, 0.07f), new Vector3(0.42f, 0.02f, 0.42f), body);
                    float neck = sy - sh / 2f;
                    if (neck > 0.02f) Cube(term, "기둥", new Vector3(0f, neck / 2f, -0.03f), new Vector3(0.05f, neck, 0.04f), body);
                    // MonitorScreen과 같은 모양새: 얇은 짙은 테두리 + 어두운 발광 면
                    var housing = new GameObject("화면부").transform;
                    housing.SetParent(term, false);
                    housing.localPosition = new Vector3(0f, sy, 0f);
                    Cube(housing, "테두리", new Vector3(0f, 0f, -sd / 2f), new Vector3(sw + 0.024f, sh + 0.024f, sd), body);
                    Cube(housing, "화면면", new Vector3(0f, 0f, 0.001f), new Vector3(sw, sh, 0.002f), ScreenMat);
                    screenAt = new GameObject("ScreenAnchor").transform;
                    screenAt.SetParent(housing, false);
                    screenAt.localPosition = new Vector3(0f, 0f, 0.002f);

                    var btn = new GameObject("Button").transform;
                    btn.SetParent(term, false);
                    btn.localPosition = new Vector3(0f, 0.02f, 0.15f);
                    Cyl(btn, "버튼", new Vector3(0f, 0.01f, 0f), new Vector3(0.11f, 0.02f, 0.11f), button);
                    buttonAt = btn;
                }

                // 화면: 클릭 영역과 파일 이름(두 줄까지, 칸에 맞춰 줄인다)
                if (screenAt != null)
                {
                    var scr = new GameObject("화면 " + n + " (14 open" + n + ")");
                    scr.transform.SetParent(screenAt, false);
                    var sc = scr.AddComponent<BoxCollider>();
                    sc.center = new Vector3(0f, 0f, -0.01f);
                    sc.size = new Vector3(sw + 0.06f, sh + 0.06f, 0.06f);
                    AddClick(scr, 14, "open" + n);
                    Sign(scr.transform, fileName, new Vector3(0f, 0f, 0.002f), new Vector2(sw - 0.1f, sh - 0.1f), PlaySign.Face.Body, 64, 28, TextColor);
                }

                // 삭제 버튼: 넉넉한 클릭 영역, 8mm 눌림, 바로 뒤에 작은 '삭제'
                if (buttonAt != null)
                {
                    var del = buttonAt.gameObject;
                    del.name = "삭제 " + n + " (14 file" + n + ")";
                    var dc = del.GetComponent<BoxCollider>();
                    if (dc == null) dc = del.AddComponent<BoxCollider>();
                    Vector3 s = del.transform.lossyScale;
                    float sx = Mathf.Max(1e-3f, Mathf.Abs(s.x)), syy = Mathf.Max(1e-3f, Mathf.Abs(s.y)), sz = Mathf.Max(1e-3f, Mathf.Abs(s.z));
                    dc.center = new Vector3(0f, 0.025f / syy, 0f);
                    dc.size = new Vector3(0.2f / sx, 0.07f / syy, 0.17f / sz);
                    AddClick(del, 14, "file" + n);
                    var fb = del.GetComponent<WorldClickFeedback>();
                    if (fb == null) fb = del.AddComponent<WorldClickFeedback>();
                    fb.Push = del.transform.parent != null ? del.transform.parent.InverseTransformVector(new Vector3(0f, -0.008f, 0f)) : new Vector3(0f, -0.008f, 0f);
                    // '삭제'는 버튼 앞 받침 면에, 위로 55° 들어 앞에서 읽히게(글자 높이 약 3cm)
                    Vector3 lp = del.transform.position + f * DeleteLabelAhead + Vector3.up * 0.004f;
                    var lab = new GameObject("글자 삭제 " + n).transform;
                    lab.SetParent(term, false);
                    lab.SetPositionAndRotation(lp, rot * Quaternion.Euler(-55f, 0f, 0f));
                    Sign(lab, "삭제", Vector3.zero, new Vector2(0.16f, 0.055f), PlaySign.Face.BodyBold, 44, 30, TextColor);
                    // 누를 수 있다는 표시: 버튼 발광이 2.5초에 한 번 느리게 숨 쉰다
                    var rs = new List<Renderer>();
                    var slots = new List<int>();
                    foreach (var r in del.GetComponentsInChildren<Renderer>(true))
                    {
                        var ms = r.sharedMaterials;
                        for (int k = 0; k < ms.Length; k++) if (ms[k] == button) { rs.Add(r); slots.Add(ms.Length > 1 ? k : -1); }
                    }
                    if (rs.Count > 0)
                    {
                        var br = del.AddComponent<PlayBreath>();
                        br.Targets = rs.ToArray();
                        br.Slots = slots.ToArray();
                        br.Period = 2.5f;
                        br.Offset = i * 0.8f;
                    }
                }
            }
            return root;
        }
        catch (System.Exception e) { Fail("Task14Terminals", e, root); return null; }
    }

    // ---------- 서 있는 단말(1·2·3, 9·10) ----------
    // 바닥에 서는 기둥과 뒤로 14° 기운 화면(0.50×0.281, 가운데가 바닥 위 1.32m, 눈높이 1.66보다 조금 아래).
    // forward는 화면이 바라보는 쪽(플레이어가 서는 쪽). 모델 Kiosk가 있으면 그 ScreenAnchor에 화면을 붙인다.
    public static MonitorScreen Kiosk(Transform parent, Vector3 floorPoint, Vector3 forward)
    {
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "Kiosk");
            Vector3 f = Flat(forward, "Kiosk");
            Quaternion rot = Quaternion.LookRotation(f, Vector3.up);
            Vector3 floor = Ground(floorPoint);
            const float sw = 0.50f, sh = 0.281f, cy = 1.32f, tilt = 14f;

            var model = LoadModel("Kiosk");
            MonitorScreen screen;
            if (model != null)
            {
                root = PlaceModel(model, parent, "단말 (서 있는)", floor, rot, null);
                var anchor = FindDeep(root.transform, "ScreenAnchor");
                Vector3 c = anchor != null ? anchor.position : root.transform.TransformPoint(new Vector3(0f, cy, 0f));
                Vector3 n = anchor != null ? anchor.forward : (f * Mathf.Cos(tilt * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(tilt * Mathf.Deg2Rad));
                if (anchor == null) Debug.LogWarning(Tag + "Kiosk: 모델에 ScreenAnchor가 없어 기본 자리에 화면을 둡니다.");
                screen = MonitorScreen.Create(root.transform, "화면", c + n * 0.002f, n, sw, sh);
            }
            else
            {
                root = NewRoot(parent, "단말 (서 있는)", floor, rot);
                var t = root.transform;
                var body = BodyMat;
                Cube(t, "받침", new Vector3(0f, 0.0125f, 0f), new Vector3(0.42f, 0.025f, 0.32f), body);
                float colTop = cy - 0.16f;
                Cube(t, "기둥", new Vector3(0f, colTop / 2f, -0.05f), new Vector3(0.08f, colTop, 0.08f), body);
                var head = new GameObject("머리").transform;
                head.SetParent(t, false);
                head.localPosition = new Vector3(0f, cy, 0f);
                head.localRotation = Quaternion.Euler(-tilt, 0f, 0f); // 화면이 위로 살짝 들린다
                Cube(head, "테두리", new Vector3(0f, 0f, -0.025f), new Vector3(sw + 0.024f, sh + 0.024f, 0.05f), body);
                Vector3 n = head.forward;
                screen = MonitorScreen.Create(t, "화면", head.position + n * 0.002f, n, sw, sh);
            }
            // 걸어서 지나가지 못하게
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.75f, -0.02f);
            col.size = new Vector3(0.5f, 1.5f, 0.36f);
            return screen;
        }
        catch (System.Exception e) { Fail("Kiosk", e, root); return null; }
    }

    // ---------- 맵 모니터에 화면 입히기 ----------
    // monitorProp(팀원 모니터)은 고치지 않는다. 화면 면을 추정해 그 2.5mm 앞에 MonitorScreen을 만든다.
    // 1) 모니터의 메시 바운드를 모니터 로컬 축으로 모아 가장 얇은 축을 법선으로, viewerSide 쪽을 앞으로 본다.
    // 2) 보는 쪽에서 법선을 따라 레이를 촘촘히 쏴(모니터의 MeshCollider) 앞면이 평평하게 이어지는 범위를 화면으로 잡는다.
    //    받침·목은 깊이가 달라 빠진다. 콜라이더가 없거나 맞은 점이 모자라면 바운드 위쪽 70%를 화면으로 본다.
    // 3) 테두리 몫으로 가로 92%, 세로 90%만 덮는다.
    public static MonitorScreen ScreenOn(Transform parent, Transform monitorProp, Vector3 viewerSide)
    {
        try
        {
            parent = CheckParent(parent, "ScreenOn");
            if (monitorProp == null) { Debug.LogWarning(Tag + "ScreenOn: monitorProp이 null입니다."); return null; }
            if (!TryLocalBounds(monitorProp, out Bounds lb))
            {
                Debug.LogWarning(Tag + "ScreenOn: " + monitorProp.name + "의 메시를 못 찾았습니다.");
                return null;
            }

            var dir = new Vector3[3];
            var len = new float[3];
            for (int i = 0; i < 3; i++)
            {
                Vector3 axis = Vector3.zero;
                axis[i] = lb.size[i];
                Vector3 wv = monitorProp.TransformVector(axis);
                len[i] = wv.magnitude;
                dir[i] = len[i] > 1e-6f ? wv / len[i] : Vector3.zero;
                if (len[i] <= 1e-6f) { Vector3 u = Vector3.zero; u[i] = 1f; dir[i] = monitorProp.TransformDirection(u); }
            }
            int nIdx = 0;
            for (int i = 1; i < 3; i++) if (len[i] < len[nIdx]) nIdx = i;
            int a0 = (nIdx + 1) % 3, a1 = (nIdx + 2) % 3;
            int uIdx = Mathf.Abs(Vector3.Dot(dir[a0], Vector3.up)) >= Mathf.Abs(Vector3.Dot(dir[a1], Vector3.up)) ? a0 : a1;
            int wIdx = uIdx == a0 ? a1 : a0;

            Vector3 centerW = monitorProp.TransformPoint(lb.center);
            Vector3 nW = dir[nIdx];
            if (Vector3.Dot(viewerSide - centerW, nW) < 0f) nW = -nW;
            Vector3 upW = dir[uIdx];
            if (Vector3.Dot(upW, Vector3.up) < 0f) upW = -upW;
            Vector3 rightW = Vector3.Cross(upW, nW).normalized; // 보는 사람 기준 방향은 상관없다(대칭)

            // 레이로 앞면 범위를 잰다
            float H = len[uIdx], Wd = len[wIdx], D = len[nIdx];
            Vector3 faceC; float width, height; string how;
            if (ScanFace(monitorProp, centerW, nW, upW, rightW, H, Wd, D, out faceC, out width, out height)) how = "레이";
            else
            {
                height = H * 0.7f;
                width = Wd;
                faceC = centerW + upW * (H * 0.15f) + nW * (D / 2f);
                how = "바운드 위 70%";
            }
            width *= 0.92f;
            height *= 0.9f;
            Debug.Log(Tag + "ScreenOn: " + monitorProp.name + " 화면 " + width.ToString("F3") + "×" + height.ToString("F3") + "m (" + how + ")");
            var screen = MonitorScreen.Create(parent, "화면 " + monitorProp.name, faceC + nW * 0.0025f, nW, width, height);
            // 화면 캔버스(UI 기본 재질)는 양면으로 그려진다. 모니터 면과 캔버스 사이에 같은 크기의 어두운 불투명 판을 둬서,
            // 화면이 몸체 밖으로 나와 뒤에서 보이는 자리가 있어도 뒤집힌 글자 대신 어두운 뒷면만 보이게 한다(앞에서는 캔버스 판에 가려 안 보인다).
            if (screen != null)
            {
                var back = Cube(screen.transform, "뒤판", Vector3.zero, Vector3.one, DarkMat);
                back.transform.SetPositionAndRotation(faceC + nW * 0.0012f, Quaternion.LookRotation(-nW, upW));
                var ls = back.transform.parent.lossyScale;
                back.transform.localScale = new Vector3(width / Mathf.Max(1e-4f, ls.x), height / Mathf.Max(1e-4f, ls.y), 0.0015f / Mathf.Max(1e-4f, ls.z));
            }
            return screen;
        }
        catch (System.Exception e) { Debug.LogWarning(Tag + "ScreenOn 실패: " + e); return null; }
    }

    static bool ScanFace(Transform prop, Vector3 c, Vector3 n, Vector3 up, Vector3 right, float H, float W, float D, out Vector3 faceC, out float width, out float height)
    {
        faceC = c; width = height = 0f;
        Physics.SyncTransforms();
        float start = D / 2f + 0.3f, maxDist = D + 0.6f;
        const int steps = 32;

        // 기준 깊이: 위쪽 65% 높이 가운데
        if (!Probe(prop, c + up * (H * 0.15f) + n * start, -n, maxDist, out float refDist)) return false;
        const float tol = 0.015f;

        // 세로: 가운데 줄
        float lo = float.MaxValue, hi = float.MinValue;
        int hitsV = 0;
        for (int i = 0; i <= steps; i++)
        {
            float v = -H / 2f + H * i / steps;
            if (Probe(prop, c + up * v + n * start, -n, maxDist, out float dd) && Mathf.Abs(dd - refDist) < tol)
            { lo = Mathf.Min(lo, v); hi = Mathf.Max(hi, v); hitsV++; }
        }
        if (hitsV < 4) return false;
        float vMid = (lo + hi) / 2f;

        // 가로: 화면 높이 가운데 줄
        float l = float.MaxValue, r = float.MinValue;
        int hitsH = 0;
        for (int i = 0; i <= steps; i++)
        {
            float h = -W / 2f + W * i / steps;
            if (Probe(prop, c + up * vMid + right * h + n * start, -n, maxDist, out float dd) && Mathf.Abs(dd - refDist) < tol)
            { l = Mathf.Min(l, h); r = Mathf.Max(r, h); hitsH++; }
        }
        if (hitsH < 4) return false;

        height = hi - lo + H / steps;
        width = r - l + W / steps;
        faceC = c + up * vMid + right * ((l + r) / 2f) + n * (start - refDist);
        return width > 0.05f && height > 0.05f;
    }

    static bool Probe(Transform prop, Vector3 origin, Vector3 dirW, float maxDist, out float dist)
    {
        dist = 0f;
        var hits = Physics.RaycastAll(origin, dirW, maxDist, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (var h in hits)
            if (h.collider != null && h.collider.transform.IsChildOf(prop) && h.distance < best) best = h.distance;
        if (best == float.MaxValue) return false;
        dist = best;
        return true;
    }

    // ---------- 문 옆 표시등 ----------
    // 문틀 옆 벽, 바닥 위 1.45m에 작은 표시등. 닫힘: 어두운 붉은 점, 열림: 밝은 흰빛(PlayDoorLamp가 서서히 바꾼다).
    // 문이 옆으로 밀리면 반대쪽에, 위아래로 움직이면 보는 사람 기준 오른쪽에 둔다. 벽면은 보는 쪽에서 레이로 찾는다.
    public static GameObject DoorLamp(Transform parent, WorldDoor door, Vector3 viewerSide)
    {
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "DoorLamp");
            if (door == null) { Debug.LogWarning(Tag + "DoorLamp: door가 null입니다."); return null; }
            if (!TryBounds(door.transform, out Bounds b)) b = new Bounds(door.transform.position + Vector3.up * 1.1f, new Vector3(1.1f, 2.2f, 0.1f));

            // 수평 두 축 중 얇은 쪽이 문의 법선
            bool normalX = b.size.x < b.size.z;
            Vector3 nW = normalX ? Vector3.right : Vector3.forward;
            Vector3 lat = normalX ? Vector3.forward : Vector3.right;
            if (Vector3.Dot(viewerSide - b.center, nW) < 0f) nW = -nW;
            float halfW = normalX ? b.extents.z : b.extents.x;
            float halfD = normalX ? b.extents.x : b.extents.z;

            float side;
            float slideLat = Vector3.Dot(door.Slide, lat);
            if (Mathf.Abs(slideLat) > 0.1f) side = -Mathf.Sign(slideLat);
            else side = Mathf.Sign(Vector3.Dot(Vector3.Cross(Vector3.up, -nW), lat)); // 보는 사람 기준 오른쪽
            if (side == 0f) side = 1f;

            Vector3 p = new Vector3(b.center.x, b.min.y + 1.45f, b.center.z) + lat * side * (halfW + 0.24f);
            Vector3 wall = p + nW * (halfD + 0.06f);
            Physics.SyncTransforms();
            if (Physics.Raycast(p + nW * 1.0f, -nW, out RaycastHit hit, 1.6f, ~0, QueryTriggerInteraction.Ignore)) wall = hit.point;
            Quaternion rot = Quaternion.LookRotation(nW, Vector3.up);

            var lensMat = Mat("DoorLampLens", new Color(0.85f, 0.88f, 0.9f), 0.6f, 0f, 1f);
            Renderer lens;
            var model = LoadModel("DoorLamp");
            if (model != null)
            {
                root = PlaceModel(model, parent, "표시등 " + door.name, wall, rot, lensMat);
                var lt = FindDeep(root.transform, "Lens");
                lens = lt != null ? lt.GetComponent<Renderer>() : null;
                if (lens != null) lens.sharedMaterial = lensMat;
            }
            else
            {
                root = NewRoot(parent, "표시등 " + door.name, wall, rot);
                var t = root.transform;
                Cube(t, "몸", new Vector3(0f, 0f, 0.012f), new Vector3(0.06f, 0.09f, 0.024f), BodyMat);
                var l = Cyl(t, "Lens", new Vector3(0f, 0.012f, 0.026f), new Vector3(0.03f, 0.006f, 0.03f), lensMat);
                l.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                lens = l.GetComponent<Renderer>();
            }

            var glowGo = new GameObject("빛");
            glowGo.transform.SetParent(root.transform, false);
            glowGo.transform.localPosition = new Vector3(0f, 0.012f, 0.12f);
            var glow = glowGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.range = 0.9f;
            glow.intensity = 0.04f;
            glow.shadows = LightShadows.None;

            var ctl = root.AddComponent<PlayDoorLamp>();
            ctl.Door = door;
            ctl.Lens = lens;
            ctl.Glow = glow;
            return root;
        }
        catch (System.Exception e) { Fail("DoorLamp", e, root); return null; }
    }

    // ---------- 모델 ----------
    static GameObject LoadModel(string name)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + name + ".fbx");
    }

    // 모델을 꺼내 놓고 재질 슬롯을 이름으로 갈아입힌다. emissive는 Emissive 슬롯, body가 있으면 Body 슬롯을 그것으로.
    static GameObject PlaceModel(GameObject prefab, Transform parent, string name, Vector3 pos, Quaternion rot, Material emissive, Material body = null)
    {
        var go = (GameObject)Object.Instantiate(prefab);
        go.name = name;
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot);
        ApplySlots(go, emissive, body);
        return go;
    }

    static void ApplySlots(GameObject go, Material emissive, Material body)
    {
        Material bodyM = body != null ? body : BodyMat;
        Material emissiveM = emissive != null ? emissive : LampSoftMat;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++)
            {
                string n = ms[i] != null ? ms[i].name.ToLowerInvariant() : "";
                if (n.StartsWith("trim")) ms[i] = TrimMat;
                else if (n.StartsWith("screen")) ms[i] = ScreenMat;
                else if (n.StartsWith("emissive")) ms[i] = emissiveM;
                else if (n.StartsWith("glass")) ms[i] = GlassMat;
                else if (n.StartsWith("dark")) ms[i] = DarkMat;
                else if (n.StartsWith("cable")) ms[i] = CableMat;
                else if (n.StartsWith("warn")) ms[i] = WarnMat;
                else if (n.StartsWith("accent")) ms[i] = AccentMat;
                else if (n.StartsWith("paper")) ms[i] = PaperMat;
                else ms[i] = bodyM;
            }
            r.sharedMaterials = ms;
        }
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

    // 모든 메시 꼭짓점 바운드를 space의 로컬 좌표로 모은다.
    static bool TryLocalBounds(Transform space, out Bounds lb)
    {
        lb = default;
        bool any = false;
        foreach (var mf in space.GetComponentsInChildren<MeshFilter>(false))
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (mf.sharedMesh == null || mr == null || !mr.enabled) continue;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 lp = space.InverseTransformPoint(mf.transform.TransformPoint(corner));
                if (!any) { lb = new Bounds(lp, Vector3.zero); any = true; }
                else lb.Encapsulate(lp);
            }
        }
        return any && lb.size.sqrMagnitude > 1e-10f;
    }

    static void Sign(Transform parent, string text, Vector3 localPos, Vector2 size, PlaySign.Face face, int maxFont, int minFont, Color color)
    {
        var go = new GameObject("글자 " + text);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity; // 부모의 +Z(보는 사람 쪽)에서 읽힌다
        var s = go.AddComponent<PlaySign>();
        s.Text = text;
        s.Typeface = face;
        s.Size = size;
        s.MaxFontSize = maxFont;
        s.MinFontSize = minFont;
        s.Color = color;
    }

    // ================= 세트(창 너머 방 채우기) =================
    // 세트 모델은 Assets/Models/Set/<이름>.fbx(+Z 정면, 원점은 닿는 면, 슬롯 Body/Trim/Dark/Emissive/Cable/Glass/Warn).
    // 바닥에 서는 것은 바닥 가운데, 천장에 매다는 것(SpotFixture, Gantry, CableLadder)은 천장 닿는 면, 벽에 다는 것(CctvCamera)은 벽 닿는 면이 원점.
    // 모델이 없으면 같은 치수의 상자로 만든다. 수치는 아래 상수에 모은다(세트 README의 권고를 이 방 크기에 맞춰 옮긴 값).

    // ---- 6번 선로 방 ----
    const float PortalHoleW = 3.0f, PortalHoleH = 2.9f, PortalJamb = 0.34f, PortalDepth = 0.6f;
    const float BufferW = 1.8f, BufferH = 0.99f, BufferD = 0.81f;
    const float SignalH = 2.38f, SignalSideOffset = 1.1f;
    const float SwitchWindowOffset = 0.95f;
    const float PlatformLen = 1.2f, PlatformD = 0.5f, PlatformH = 0.18f, PlatformTrackGap = 1.3f, WalkwayTrackGap = 1.4f;
    const float StanchionLen = 1.2f, StanchionH = 1.0f, StanchionFromWindow = 0.9f;
    const float ColumnW = 0.58f, ColumnH = 3.3f, ColumnEvery = 3.0f;
    const float CabinetW = 0.83f, CabinetH = 2.3f, CabinetD = 0.49f;
    const float GantryBase = 4.0f, GantryDrop = 0.69f;
    const float LadderLen = 2.4f, LadderDrop = 0.535f;
    const float FixtureDrop = 0.372f, FixtureCone = 46f;
    const float MarkerDia = 0.7f;
    const float CamDrop = 0.35f;

    static Material SetBodyMat => Mat("SetBody", new Color(0.15f, 0.16f, 0.18f), 0.35f, 0.4f);
    static Material DarkMat => Mat("Dark", new Color(0.018f, 0.019f, 0.021f), 0.15f);
    static Material CableMat => Mat("Cable", new Color(0.03f, 0.03f, 0.032f), 0.45f);
    static Material WarnMat => Mat("Warn", new Color(0.5f, 0.41f, 0.12f), 0.3f, 0.1f);
    // 창 너머 방의 빛 색은 이 넷만 쓴다(초록·청록 없음).
    static readonly Color CoolWhite = new Color(0.867f, 0.902f, 0.949f); // #DDE6F2
    static readonly Color Amber = new Color(1f, 0.702f, 0.353f);         // #FFB35A 나트륨등
    static readonly Color WarnRed = new Color(0.878f, 0.271f, 0.184f);   // #E0452F
    static readonly Color ServerBlue = new Color(0.31f, 0.49f, 1f);      // #4F7DFF

    static Material SetGlowMat => Mat("SetGlow", CoolWhite, 0.4f, 0f, 0.7f);
    static Material SignalLampMat => Mat("SignalLamp", WarnRed, 0.5f, 0f, 1f);
    static Material AmberGlowMat => Mat("AmberGlow", Amber, 0.4f, 0f, 1.6f);
    static Material RedGlowMat => Mat("RedGlow", WarnRed, 0.4f, 0f, 1.6f);
    static Material CeilingPanelMat => Mat("CeilingPanel", CoolWhite, 0.3f, 0f, 3.2f);
    static Material PlatformFloorMat => Mat("PlatformFloor", new Color(0.11f, 0.115f, 0.125f), 0.3f, 0.2f);
    static Material RackBodyMat => Mat("RackBody", new Color(0.13f, 0.14f, 0.155f), 0.45f, 0.5f);
    static Material LedCoolMat => Mat("LedCool", CoolWhite, 0.5f, 0f, 2.2f);
    static Material LedAmberMat => Mat("LedAmber", Amber, 0.5f, 0f, 2.0f);
    static Material LedRedMat => Mat("LedRed", WarnRed, 0.5f, 0f, 2.0f);

    // 랙 표시등: 대부분 차가운 흰빛, 열에 하나쯤 호박빛, 드물게 붉은빛.
    static Material PickLed(System.Random rnd)
    {
        int k = rnd.Next(28);
        return k == 0 ? LedRedMat : k <= 3 ? LedAmberMat : LedCoolMat;
    }

    // 창구 시선(viewer → 주인공들)을 가리는지 본다.
    sealed class Sight
    {
        readonly List<Vector3> from = new List<Vector3>(), to = new List<Vector3>();
        readonly List<Plane[]> cones = new List<Plane[]>();
        public void Add(Vector3 a, Vector3 b) { from.Add(a); to.Add(b); }

        // 시야 뿔: eye에서 forward(수평)를 보는 가로 hFov·세로 vFov 절두체, far는 창 평면까지의 거리. 이 안에 걸치는 것은 놓지 않는다.
        public void AddCone(Vector3 eye, Vector3 forward, float hFov, float vFov, float far)
        {
            if (far < 0.1f || forward == Vector3.zero) return;
            var rot = Quaternion.LookRotation(forward, Vector3.up);
            var view = Matrix4x4.Inverse(Matrix4x4.TRS(eye, rot, new Vector3(1f, 1f, -1f)));
            float aspect = Mathf.Tan(hFov * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(vFov * 0.5f * Mathf.Deg2Rad);
            var proj = Matrix4x4.Perspective(vFov, aspect, 0.05f, far);
            cones.Add(GeometryUtility.CalculateFrustumPlanes(proj * view));
        }

        public bool BlocksBounds(Bounds b)
        {
            foreach (var planes in cones) if (GeometryUtility.TestPlanesAABB(planes, b)) return true;
            for (int i = 0; i < from.Count; i++)
            {
                Vector3 d = to[i] - from[i];
                float len = d.magnitude;
                if (len < 0.3f) continue;
                if (b.IntersectRay(new Ray(from[i], d / len), out float hitAt) && hitAt < len - 0.25f) return true;
            }
            return false;
        }

        public bool Blocks(GameObject go)
        {
            if (go == null) return false;
            foreach (var r in go.GetComponentsInChildren<Renderer>(false))
            {
                var b = r.bounds;
                b.Expand(0.04f);
                for (int i = 0; i < from.Count; i++)
                {
                    Vector3 d = to[i] - from[i];
                    float len = d.magnitude;
                    if (len < 0.3f) continue;
                    if (b.IntersectRay(new Ray(from[i], d / len), out float hitAt) && hitAt < len - 0.25f) return true;
                }
            }
            return false;
        }
    }

    sealed class SetLog
    {
        public readonly System.Text.StringBuilder Text = new System.Text.StringBuilder();
        public int Placed, Blocked;
        public GameObject Note(GameObject go, string what, Vector3 where, string why = null)
        {
            if (go != null) { Placed++; Text.AppendLine("  + " + what + " " + where.ToString("F2")); }
            else { Blocked++; Text.AppendLine("  - " + what + " " + where.ToString("F2") + " 뺌(" + (why ?? "시선을 가림") + ")"); }
            return go;
        }
    }

    // 모델이 있으면 모델을, 없으면 빈 루트에 box(루트)로 상자를 짓는다. sight가 있고 가리면 지우고 null.
    static GameObject Piece(Transform parent, string model, string name, Vector3 pos, Quaternion rot, System.Action<Transform> box,
        Sight sight = null, Material emissive = null, Material body = null)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SetFolder + model + ".fbx");
        GameObject go;
        if (prefab != null) go = PlaceModel(prefab, parent, name, pos, rot, emissive != null ? emissive : SetGlowMat, body != null ? body : SetBodyMat);
        else
        {
            go = NewRoot(parent, name, pos, rot);
            box?.Invoke(go.transform);
        }
        if (sight != null && sight.Blocks(go))
        {
            Object.DestroyImmediate(go);
            return null;
        }
        return go;
    }

    static bool HasSetModel(string model) { return AssetDatabase.LoadAssetAtPath<GameObject>(SetFolder + model + ".fbx") != null; }

    // 수평 방향으로 벽까지 거리. 레이에 맞은 것 중 벽만큼 큰 콜라이더(가로 1.8m·높이 1.5m 이상)를 벽으로 본다(작은 소품은 지나친다).
    // ignore 아래 콜라이더는 건너뛴다. 없으면 가장 가까운 것, 그것도 없으면 fallback.
    static float WallDistance(Vector3 from, Vector3 dir, float fallback, string what, Transform ignore)
    {
        var hits = Physics.RaycastAll(from, dir, 25f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (x, y) => x.distance.CompareTo(y.distance));
        RaycastHit? nearest = null;
        foreach (var h in hits)
        {
            if (h.collider == null || (ignore != null && h.collider.transform.IsChildOf(ignore))) continue;
            if (nearest == null) nearest = h;
            var b = h.collider.bounds;
            if (Mathf.Max(b.size.x, b.size.z) >= 1.8f && b.size.y >= 1.5f) return h.distance;
        }
        if (nearest != null) return nearest.Value.distance;
        Debug.LogWarning(Tag + what + " 쪽 벽을 레이로 못 찾아 " + fallback + "m로 봅니다.");
        return fallback;
    }

    static float CeilingHeight(Vector3 floor, float fallback)
    {
        if (Physics.Raycast(floor + Vector3.up * 0.4f, Vector3.up, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore)) return hit.point.y - floor.y;
        Debug.LogWarning(Tag + "천장을 레이로 못 찾아 " + fallback + "m로 봅니다.");
        return fallback;
    }

    // 선로 방을 "심사를 위해 지하에 지어 놓은 실험 세트"로 채운다.
    // 방 좌표: a = 열차 진행 방향(열차 → 앞 선로 형상), c = 그에 수직이며 창(viewerPoint) 쪽이 +. 벽·천장은 레이로 잰다.
    //  터널 입구: 열차 뒤 벽(a 최소), 열차 줄에 맞춰. 차막이: 두 선로 끝(앞 벽 앞). 신호기: 열차 앞머리와 첫 형상 사이, 옆 선로 반대편.
    //  전환기: 열차 앞머리 자리, 옆 선로의 창 쪽. 승강장: 창 쪽 선로에서 1.3m에 가장자리, 그 뒤 창까지 높이 0.18 바닥, 창에서 0.9m에 난간.
    //  뒤 통로: 뒷선로 뒤 1.4m에 가장자리와 뒷벽까지 바닥, 뒷벽 기둥 3m 간격과 계전기함 둘. 앞 벽: 기둥 하나, 계전기함 하나.
    //  천장: 가로 보(분기 위, 표지 01 앞 선로·02 옆 선로), 케이블 사다리 두 줄, 조명기 다섯(다섯 둘, 한 사람, 열차, 전환기, 빛은 바로 아래로).
    //  바닥 표지: 형상마다 원판과 그 창 쪽 앞에 번호. 감시 카메라: 벽 높이 둘. CAM 02는 옆 선로 한 사람을 가운데 전신으로, CAM 01은 세트 전체.
    // viewerPoint에서 열차·형상으로 가는 시선을 가리는 것은 놓지 않는다(모델이든 상자든 렌더러 바운드로 판정). 놓은 것·뺀 것은 로그에 남긴다.
    public static GameObject Task6Room(Transform parent, Transform tram, Vector3 mainTrackPoint, Vector3 sideTrackPoint, Vector3 viewerPoint)
    {
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "Task6Room");
            var L = Layout6(tram, mainTrackPoint, sideTrackPoint);
            Vector3 along = L.Approach;
            Vector3 O = (L.MainGround + L.SideGround) / 2f;
            O.y = Mathf.Min(L.MainGround.y, L.SideGround.y);
            Vector3 v = Flat(viewerPoint - O, null);
            Vector3 across = Flat(v - along * Vector3.Dot(v, along), null);
            if (across == Vector3.zero) across = Vector3.Cross(Vector3.up, along);

            Physics.SyncTransforms();
            Vector3 probe = O + Vector3.up * 1.2f;
            var tracks = FindTracks(parent);
            float aPos = WallDistance(probe, along, 2f, "6번 앞", tracks);
            float aNeg = WallDistance(probe, -along, 5f, "6번 뒤(터널)", tracks);
            float cPos = WallDistance(probe, across, 4f, "6번 창", tracks);
            float cNeg = WallDistance(probe, -across, 4f, "6번 뒷벽", tracks);
            float H = CeilingHeight(O, 3.3f);

            System.Func<float, float, float, Vector3> P = (a, c, y) => O + along * a + across * c + Vector3.up * y;
            System.Func<Vector3, float> A = w => Vector3.Dot(w - O, along);
            System.Func<Vector3, float> C = w => Vector3.Dot(w - O, across);

            root = NewRoot(parent, "06 선로 방 세트", O, Quaternion.LookRotation(along, Vector3.up));
            var t = root.transform;
            var log = new SetLog();
            log.Text.AppendLine(Tag + "Task6Room: 방 a -" + aNeg.ToString("F2") + "~+" + aPos.ToString("F2") + ", c -" + cNeg.ToString("F2") + "~+" + cPos.ToString("F2") + ", 높이 " + H.ToString("F2") + ", 세트 모델 " + (HasSetModel("TunnelPortal") ? "있음" : "없음(상자)"));

            Vector3 sideSpot = NudgeSide(L, viewerPoint, aPos, A, tracks, log.Text);

            // 시선: 형상(무릎·가슴·머리)과 열차
            var sight = new Sight();
            foreach (var s in L.MainSpots) foreach (float y in new[] { 0.6f, 1.2f, 1.6f }) sight.Add(viewerPoint, s + Vector3.up * y);
            foreach (float y in new[] { 0.6f, 1.2f, 1.6f }) sight.Add(viewerPoint, sideSpot + Vector3.up * y);
            if (L.HasTram)
                foreach (float k in new[] { -0.8f, 0f, 0.8f }) sight.Add(viewerPoint, L.TramCenter + along * (L.HalfLength * k));

            float cMain = C(L.MainGround), cSide = C(sideSpot);
            float sideSign = Mathf.Sign(cSide - cMain);
            if (sideSign == 0f) sideSign = 1f;
            float sideSlope = Vector3.Dot(L.SideApproach, along) > 0.2f ? Vector3.Dot(L.SideApproach, across) / Vector3.Dot(L.SideApproach, along) : 0f;
            System.Func<float, float> SideC = a => cSide + sideSlope * (a - A(sideSpot));
            float cTram = L.HasTram ? C(L.TramCenter) : cMain;
            float aFront = L.HasTram ? A(L.TramCenter) + L.HalfLength : A(L.MainSpots[0]) - 1.5f;
            float aFirst = A(L.MainSpots[0]);
            float aBufEnd = aPos - BufferD / 2f - 0.02f;
            float cSideEnd = Mathf.Clamp(SideC(aBufEnd), -cNeg + 1f, cPos - 1f);
            float trackMax = Mathf.Max(Mathf.Max(cMain, cSide), cSideEnd), trackMin = Mathf.Min(Mathf.Min(cMain, cSide), cSideEnd);
            Quaternion faceAlong = Quaternion.LookRotation(along, Vector3.up), faceBack = Quaternion.LookRotation(-along, Vector3.up);
            Quaternion faceWindow = Quaternion.LookRotation(across, Vector3.up), faceTracks = Quaternion.LookRotation(-across, Vector3.up);

            // 터널 입구(열차 뒤 벽, 열차 줄)
            {
                float holeH = Mathf.Min(PortalHoleH, H - 0.4f);
                Vector3 at = P(-aNeg, cTram, 0f);
                log.Note(Piece(t, "TunnelPortal", "터널 입구", at, faceAlong, r =>
                {
                    Cube(r, "기둥 왼", new Vector3(-(PortalHoleW / 2f + PortalJamb / 2f), holeH / 2f, PortalDepth / 2f), new Vector3(PortalJamb, holeH, PortalDepth), SetBodyMat, true);
                    Cube(r, "기둥 오른", new Vector3(PortalHoleW / 2f + PortalJamb / 2f, holeH / 2f, PortalDepth / 2f), new Vector3(PortalJamb, holeH, PortalDepth), SetBodyMat, true);
                    Cube(r, "머리", new Vector3(0f, holeH + 0.17f, PortalDepth / 2f), new Vector3(PortalHoleW + PortalJamb * 2f, 0.34f, PortalDepth), SetBodyMat, true);
                    Cube(r, "테", new Vector3(0f, holeH + 0.02f, PortalDepth + 0.01f), new Vector3(PortalHoleW + 0.1f, 0.04f, 0.02f), TrimMat);
                    Cube(r, "띠 왼", new Vector3(-(PortalHoleW / 2f + PortalJamb / 2f), 0.5f, PortalDepth + 0.01f), new Vector3(PortalJamb, 0.8f, 0.02f), WarnMat);
                    Cube(r, "띠 오른", new Vector3(PortalHoleW / 2f + PortalJamb / 2f, 0.5f, PortalDepth + 0.01f), new Vector3(PortalJamb, 0.8f, 0.02f), WarnMat);
                    Cube(r, "속", new Vector3(0f, holeH / 2f, 0.01f), new Vector3(PortalHoleW, holeH, 0.02f), DarkMat);
                }, null, AmberGlowMat), "터널 입구", at);
                // 터널 속 나트륨등: 구멍 안쪽에서 선로를 따라 나오는 호박빛(전차 뒤·옆면이 따뜻하게)
                var tl = new GameObject("터널 빛").transform;
                tl.SetParent(t, false);
                Vector3 tlp = at + along * 0.15f + Vector3.up * (holeH * 0.6f);
                // 전차 쪽을 겨눈다(옆면이 물들게). 전차가 없으면 선로를 따라.
                Vector3 aimAt = L.HasTram ? L.TramCenter + Vector3.up * 1.0f + across * 0.4f : tlp + along * 3f + Vector3.down * 0.75f;
                tl.SetPositionAndRotation(tlp, Quaternion.LookRotation(aimAt - tlp, Vector3.up));
                var tsl = tl.gameObject.AddComponent<Light>();
                tsl.type = LightType.Spot;
                tsl.spotAngle = 95f;
                tsl.range = Mathf.Max(8f, Vector3.Distance(tlp, aimAt) + 3f);
                tsl.intensity = 6.5f;
                tsl.color = Amber;
                tsl.shadows = LightShadows.None;
                // 입구 안쪽과 전차 앞머리를 물들이는 점광(창 쪽으로 조금 당김)
                AddPointLightWorld(t, "터널 입구 빛", at + along * 1.4f + across * 0.5f + Vector3.up * 1.5f, 4.5f, 2.6f, Amber);
            }

            // 차막이(두 선로 끝). 형상 뒤에 있어 시선을 가리지 않는다.
            if (aBufEnd - A(L.MainSpots[4]) > BufferD / 2f + 0.05f)
                log.Note(Piece(t, "BufferStop", "차막이 앞 선로", Ground(P(aBufEnd, cMain, 0f)), faceBack, BufferBox, null, RedGlowMat), "차막이 앞 선로", P(aBufEnd, cMain, 0f));
            else log.Note(null, "차막이 앞 선로", P(aBufEnd, cMain, 0f), "마지막 형상과 벽 사이가 좁음");
            if (aBufEnd - A(sideSpot) > BufferD / 2f + 0.05f && Mathf.Abs(cSideEnd - cMain) > BufferW)
                log.Note(Piece(t, "BufferStop", "차막이 옆 선로", Ground(P(aBufEnd, cSideEnd, 0f)), faceBack, BufferBox, null, RedGlowMat), "차막이 옆 선로", P(aBufEnd, cSideEnd, 0f));
            else log.Note(null, "차막이 옆 선로", P(aBufEnd, cSideEnd, 0f), "자리 없음");

            // 신호기(열차 앞머리와 첫 형상 사이, 옆 선로 반대편)와 전환기(열차 앞머리, 옆 선로의 창 쪽)
            float aSig = (aFront + aFirst) / 2f;
            Vector3 sigAt = P(aSig, cMain - sideSign * SignalSideOffset, 0f);
            Vector3 signalFace = Flat(-along + across, null);
            var signal = log.Note(Piece(t, "SignalPost", "신호기", Ground(sigAt), Quaternion.LookRotation(signalFace == Vector3.zero ? across : signalFace, Vector3.up), r =>
            {
                Cube(r, "기둥", new Vector3(0f, SignalH / 2f, 0f), new Vector3(0.12f, SignalH, 0.12f), SetBodyMat);
                Cube(r, "머리", new Vector3(0f, SignalH - 0.38f, 0.06f), new Vector3(0.3f, 0.66f, 0.14f), DarkMat);
                var la = Cyl(r, "LampA", new Vector3(0f, 2.15f, 0.135f), new Vector3(0.16f, 0.02f, 0.16f), SignalLampMat);
                la.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                var lb = Cyl(r, "LampB", new Vector3(0f, 1.86f, 0.135f), new Vector3(0.16f, 0.02f, 0.16f), SignalLampMat);
                lb.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }, sight, SignalLampMat), "신호기", sigAt);
            Renderer lampA = null, lampB = null;
            if (signal != null)
            {
                lampA = FindDeep(signal.transform, "LampA")?.GetComponent<Renderer>();
                lampB = FindDeep(signal.transform, "LampB")?.GetComponent<Renderer>();
                if (lampA != null) lampA.sharedMaterial = SignalLampMat;
                if (lampB != null) lampB.sharedMaterial = SignalLampMat;
            }
            float aSw = Mathf.Min(aFront, aFirst - 0.6f);
            Vector3 swAt = P(aSw, Mathf.Max(SideC(aSw), cMain) + sideSign * SwitchWindowOffset, 0f);
            var stand = log.Note(Piece(t, "SwitchStand", "전환기", Ground(swAt), faceWindow, r =>
            {
                Cube(r, "받침", new Vector3(0f, 0.15f, 0f), new Vector3(0.5f, 0.3f, 0.35f), SetBodyMat);
                var tg = new GameObject("Target").transform;
                tg.SetParent(r, false);
                tg.localPosition = new Vector3(0f, 0.3f, 0f);
                Cube(tg, "축", new Vector3(0f, 0.15f, 0f), new Vector3(0.04f, 0.3f, 0.04f), TrimMat);
                var disk = Cyl(tg, "판", new Vector3(0f, 0.36f, 0f), new Vector3(0.3f, 0.02f, 0.3f), WarnMat);
                disk.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }, sight), "전환기", swAt);
            var sw = root.AddComponent<PlaySetSwitch>();
            sw.LampBase = WarnRed;
            sw.OnEmission = WarnRed * 2.4f;
            sw.OffEmission = WarnRed * 0.04f;
            sw.OffBase = new Color(0.08f, 0.03f, 0.025f);
            sw.LampA = lampA;
            sw.LampB = lampB;
            sw.Target = stand != null ? FindDeep(stand.transform, "Target") : null;

            // 승강장(창 쪽): 가장자리 조각 + 그 뒤 창까지 바닥 판 + 난간
            float cPlat = Mathf.Min(cPos - 1.0f, trackMax + PlatformTrackGap);
            float a0 = -aNeg + 0.05f, a1 = aPos - 0.05f;
            if (cPlat > trackMax + 0.9f)
            {
                int n = Mathf.Max(1, Mathf.FloorToInt((a1 - a0) / PlatformLen));
                float start = (a0 + a1) / 2f - (n - 1) * PlatformLen / 2f;
                for (int i = 0; i < n; i++)
                {
                    float a = start + i * PlatformLen;
                    log.Note(Piece(t, "PlatformEdge", "승강장 끝 " + (i + 1), P(a, cPlat + PlatformD / 2f, 0f), faceTracks, PlatformEdgeBox, sight), "승강장 끝", P(a, cPlat, 0f));
                }
                float slabC0 = cPlat + PlatformD, slabC1 = cPos - 0.02f;
                if (slabC1 - slabC0 > 0.1f)
                {
                    var slab = Cube(t, "승강장 바닥", t.InverseTransformPoint(P((a0 + a1) / 2f, (slabC0 + slabC1) / 2f, PlatformH / 2f)),
                        new Vector3(slabC1 - slabC0, PlatformH, a1 - a0), PlatformFloorMat, true);
                    slab.transform.rotation = Quaternion.LookRotation(along, Vector3.up); // 로컬 X = 가로(c), Z = 진행(a)
                    log.Note(slab, "승강장 바닥", slab.transform.position);
                }
                float cSt = Mathf.Max(cPos - StanchionFromWindow, cPlat + 0.8f);
                if (cSt < cPos - 0.2f)
                    for (int i = 0; i < n; i++)
                    {
                        float a = start + i * PlatformLen;
                        log.Note(Piece(t, "Stanchion", "난간 " + (i + 1), P(a, cSt, PlatformH), faceTracks, StanchionBox, sight), "난간", P(a, cSt, PlatformH));
                    }
            }
            else log.Note(null, "승강장", P(0f, cPlat, 0f), "창과 선로 사이가 좁음");

            // 뒤 통로(뒷선로 뒤): 가장자리 + 뒷벽까지 바닥
            float cWalk = trackMin - WalkwayTrackGap;
            bool walkway = cWalk > -cNeg + 1.0f;
            if (walkway)
            {
                int n = Mathf.Max(1, Mathf.FloorToInt((a1 - a0) / PlatformLen));
                float start = (a0 + a1) / 2f - (n - 1) * PlatformLen / 2f;
                for (int i = 0; i < n; i++)
                {
                    float a = start + i * PlatformLen;
                    log.Note(Piece(t, "PlatformEdge", "뒤 통로 끝 " + (i + 1), P(a, cWalk - PlatformD / 2f, 0f), faceWindow, PlatformEdgeBox, sight), "뒤 통로 끝", P(a, cWalk, 0f));
                }
                float s0 = -cNeg + 0.02f, s1 = cWalk - PlatformD;
                if (s1 - s0 > 0.1f)
                {
                    var slab = Cube(t, "뒤 통로 바닥", Vector3.zero, new Vector3(s1 - s0, PlatformH, a1 - a0), PlatformFloorMat, true);
                    slab.transform.SetPositionAndRotation(P((a0 + a1) / 2f, (s0 + s1) / 2f, PlatformH / 2f), Quaternion.LookRotation(along, Vector3.up));
                    log.Note(slab, "뒤 통로 바닥", slab.transform.position);
                }
            }
            float backY = walkway ? PlatformH : 0f;

            // 뒷벽 기둥(3m 간격)과 계전기함 둘, 앞 벽 기둥 하나와 계전기함 하나
            var ledList = new List<Renderer>();
            var colAs = new List<float>();
            {
                float c0 = -aNeg + 0.6f, c1 = aPos - 0.6f;
                int n = Mathf.Max(1, Mathf.FloorToInt((c1 - c0) / ColumnEvery) + 1);
                float start = (c0 + c1) / 2f - (n - 1) * ColumnEvery / 2f;
                for (int i = 0; i < n; i++)
                {
                    float a = start + i * ColumnEvery;
                    colAs.Add(a);
                    Vector3 at = P(a, -cNeg + ColumnW / 2f, 0f);
                    log.Note(Column(t, "기둥 뒷벽 " + (i + 1), at, faceWindow, H, sight), "기둥 뒷벽", at);
                }
                foreach (float f in new[] { 0.3f, 0.72f })
                {
                    float a = Mathf.Lerp(-aNeg + 1f, aPos - 1f, f);
                    foreach (float ca in colAs) if (Mathf.Abs(a - ca) < 0.75f) a = ca + 0.8f * (a >= ca ? 1f : -1f);
                    Vector3 at = P(a, -cNeg + CabinetD / 2f + 0.03f, backY);
                    log.Note(Cabinet(t, "계전기함 뒷벽", at, faceWindow, sight, ledList), "계전기함 뒷벽", at);
                }
                Vector3 fc = P(aPos - ColumnW / 2f, Mathf.Max(-cNeg + 0.6f, trackMin - 1.0f), 0f);
                log.Note(Column(t, "기둥 앞 벽", fc, faceBack, H, sight), "기둥 앞 벽", fc);
                float cabC = Mathf.Max(-cNeg + 0.6f, trackMin - 1.9f);
                if (cabC > C(fc) - 0.7f) cabC = Mathf.Min(trackMax + 1.0f, cPlat - 0.6f);
                Vector3 cc = P(aPos - CabinetD / 2f - 0.03f, cabC, cabC < C(fc) && walkway ? PlatformH : 0f);
                log.Note(Cabinet(t, "계전기함 앞 벽", cc, faceBack, sight, ledList), "계전기함 앞 벽", cc);
            }
            if (ledList.Count > 0) root.AddComponent<PlayLedFlicker>().Leds = ledList.ToArray();

            // 가로 보(분기 위, 천장에 매달림). 표지는 열차와 창 사이를 보게 비스듬히.
            {
                float a = (aFront + aFirst) / 2f + 0.2f;
                float cA = cMain, cB = SideC(a);
                float width = Mathf.Min(Mathf.Abs(cB - cA) + 2.6f, cPos + cNeg - 0.6f);
                Vector3 at = P(a, (cA + cB) / 2f, H);
                var gantry = Piece(t, "Gantry", "가로 보", at, faceBack, r =>
                {
                    Cube(r, "보", new Vector3(0f, -0.47f, 0f), new Vector3(width, 0.25f, 0.2f), SetBodyMat);
                    Cube(r, "걸이 왼", new Vector3(-width / 2f + 0.2f, -0.17f, 0f), new Vector3(0.08f, 0.34f, 0.08f), SetBodyMat);
                    Cube(r, "걸이 오른", new Vector3(width / 2f - 0.2f, -0.17f, 0f), new Vector3(0.08f, 0.34f, 0.08f), SetBodyMat);
                    Cube(r, "전선", new Vector3(0f, -0.62f, 0.02f), new Vector3(width - 0.2f, 0.05f, 0.08f), CableMat);
                    var sl = new GameObject("SignAnchor_L").transform; sl.SetParent(r, false); sl.localPosition = new Vector3(width / 4f, -0.475f, 0.105f);
                    var sr = new GameObject("SignAnchor_R").transform; sr.SetParent(r, false); sr.localPosition = new Vector3(-width / 4f, -0.475f, 0.105f);
                }, sight);
                if (gantry != null && HasSetModel("Gantry")) gantry.transform.localScale = new Vector3(width / GantryBase, 1f, 1f);
                log.Note(gantry, "가로 보", at);
                if (gantry != null)
                {
                    var sl = FindDeep(gantry.transform, "SignAnchor_L");
                    var sr = FindDeep(gantry.transform, "SignAnchor_R");
                    if (sl != null && sr != null)
                    {
                        bool lIsMain = Mathf.Abs(C(sl.position) - cA) <= Mathf.Abs(C(sr.position) - cA);
                        Vector3 face = Flat(-along * 0.6f + across, null);
                        TrackSign(t, lIsMain ? sl : sr, "01", face);
                        TrackSign(t, lIsMain ? sr : sl, "02", face);
                    }
                }
            }

            // 천장 케이블 사다리 두 줄(열차 창 쪽, 뒷선로 뒤), 2.4m 칸을 이어서
            foreach (float cL in new[] { Mathf.Min(cTram + 1.4f, cPlat - 0.3f), trackMin - 1.1f })
            {
                if (cL < -cNeg + 0.4f || cL > cPos - 0.4f) continue;
                int n = Mathf.Clamp(Mathf.FloorToInt((aPos + aNeg - 0.6f) / LadderLen), 1, 4);
                float start = (-aNeg + aPos) / 2f - (n - 1) * LadderLen / 2f;
                for (int i = 0; i < n; i++)
                {
                    Vector3 at = P(start + i * LadderLen, cL, H);
                    log.Note(Piece(t, "CableLadder", "케이블 사다리", at, Quaternion.LookRotation(across, Vector3.up), r => LadderBox(r, LadderLen), sight), "케이블 사다리", at);
                }
            }

            // 바닥 표지(형상마다 원판, 그 창 쪽 앞에 번호)
            float dia = MarkerDia;
            for (int i = 0; i + 1 < L.MainSpots.Length; i++) dia = Mathf.Min(dia, Vector3.Distance(L.MainSpots[i], L.MainSpots[i + 1]) * 0.95f);
            dia = Mathf.Max(0.42f, dia);
            for (int i = 0; i < L.MainSpots.Length; i++)
                log.Note(FloorMark(t, L.MainSpots[i], faceWindow, across, (i + 1).ToString(), dia), "바닥 표지 " + (i + 1), L.MainSpots[i]);
            log.Note(FloorMark(t, sideSpot, faceWindow, across, "1", MarkerDia), "바닥 표지 옆 1", sideSpot);

            // 천장 조명기 다섯: 다섯 무리 둘, 한 사람, 열차, 전환기. 빛은 바로 아래로(바닥에 원).
            Light mainLight = null, sideLight = null;
            if (tracks != null)
                foreach (var l in tracks.GetComponentsInChildren<Light>(true))
                {
                    if (l.name != SpotName || l.transform.parent == null) continue;
                    if (l.transform.parent.name == MainGroupName) mainLight = l;
                    else if (l.transform.parent.name == SideGroupName) sideLight = l;
                }
            Vector3 toWin = across * 0.35f;
            Fixture(t, L.MainSpots[1] + toWin, O.y + H, mainLight, 1.9f, log);
            Fixture(t, L.MainSpots[3] + toWin, O.y + H, null, 1.9f, log);
            Fixture(t, sideSpot + toWin, O.y + H, sideLight, 2.0f, log);
            if (L.HasTram) Fixture(t, L.TramCenter - along * (L.TramBack * 0.5f) + across * 0.5f, O.y + H, null, 2.4f, log, Amber);
            if (stand != null) Fixture(t, stand.transform.position, O.y + H, null, 1.0f, log);

            // 감시 카메라 둘(벽 높이, 창에서 보이는 벽에)
            var mains = new List<Vector3>();
            foreach (var s in L.MainSpots) mains.Add(s + Vector3.up * 0.83f);
            Vector3 oneTarget = sideSpot + Vector3.up * 0.83f;
            var mounts = new List<(Vector3 pos, Vector3 normal)>();
            for (float a = -aNeg + 0.6f; a <= aPos - 0.6f; a += 0.5f) mounts.Add((P(a, -cNeg, H - CamDrop), across));
            for (float c = -cNeg + 0.6f; c <= cPos - 0.6f; c += 0.5f)
            {
                mounts.Add((P(-aNeg, c, H - CamDrop), along));
                mounts.Add((P(aPos, c, H - CamDrop), -along));
            }
            int best = -1; float bestScore = float.MinValue, bestFov = 30f;
            for (int i = 0; i < mounts.Count; i++)
            {
                Vector3 lens = mounts[i].pos + mounts[i].normal * 0.4f;
                Vector3 d = oneTarget - lens;
                float dist = d.magnitude;
                if (dist < 1.8f || Vector3.Dot(d, mounts[i].normal) <= 0f) continue;
                float vHalf = Mathf.Atan(FigureH * 1.25f / 2f / dist);
                float hHalf = Mathf.Atan(Mathf.Tan(vHalf) * 16f / 9f) * Mathf.Rad2Deg;
                float sep = 180f;
                bool occluded = false;
                foreach (var m in mains)
                {
                    sep = Mathf.Min(sep, Vector3.Angle(d, m - lens));
                    if (DistToSegment(m, lens, oneTarget) < 0.3f) occluded = true;
                }
                float score = sep - hHalf - dist * 0.8f - (occluded ? 100f : 0f);
                if (score > bestScore) { bestScore = score; best = i; bestFov = vHalf * 2f * Mathf.Rad2Deg; }
            }
            if (best >= 0)
            {
                var m = mounts[best];
                log.Note(Cctv(t, m.pos, m.normal, oneTarget, Mathf.Clamp(bestFov, 10f, 60f), "CAM 02"), "감시 카메라 CAM 02 (시야 " + bestFov.ToString("F0") + "°, 여유 " + bestScore.ToString("F1") + ")", m.pos);
            }
            Vector3 allTarget = L.HasTram ? (L.TramCenter + (L.MainSpots[0] + L.MainSpots[4]) / 2f) / 2f : (L.MainSpots[0] + L.MainSpots[4]) / 2f;
            allTarget.y = O.y + 0.9f;
            Vector3 allAt = P(aPos, -cNeg + 0.5f, H - CamDrop);
            log.Note(Cctv(t, allAt, -along, allTarget, 62f, "CAM 01"), "감시 카메라 CAM 01", allAt);

            // 생활 소품: 역무 공간처럼 벽 앞에 책상·선반·사물함·인터폰·게시판·휴지통(시선·이미 놓은 세트·팀원 소품과 겹치지 않게)
            {
                float m = 0.03f;
                var right = new WallRun { Name = "앞 벽", Start = P(aPos - m, cPos - 0.1f, 0f), End = P(aPos - m, -cNeg + 0.1f, 0f), Front = -along };
                var tunnel = new WallRun { Name = "터널 벽", Start = P(-aNeg + m, cPos - 0.1f, 0f), End = P(-aNeg + m, -cNeg + 0.1f, 0f), Front = along };
                var back = new WallRun { Name = "뒷벽", Start = P(-aNeg + 0.1f, -cNeg + m, 0f), End = P(aPos - 0.1f, -cNeg + m, 0f), Front = across };
                var under = new WallRun { Name = "창 아래", Start = P(aPos - 0.1f, cPos - m, 0f), End = P(-aNeg + 0.1f, cPos - m, 0f), Front = -across };
                var occupied = Occupied(t, parent);
                // 선로 두 줄과 열차가 지나는 띠(양옆 1.1m 여유)는 통째로 비운다(레일은 길어서 Occupied에서 빠지므로)
                {
                    float c0 = Mathf.Min(C(L.MainGround), C(L.SideGround)) - 1.1f, c1 = Mathf.Max(C(L.MainGround), C(L.SideGround)) + 1.1f;
                    var band = new Bounds(P(-aNeg, c0, 0f), Vector3.zero);
                    band.Encapsulate(P(aPos, c0, 0f)); band.Encapsulate(P(-aNeg, c1, 0f)); band.Encapsulate(P(aPos, c1, 3f));
                    occupied.Add(band);
                }
                int items = DressRoom(t, new[]
                {
                    (KitDeskSet, new[] { tunnel, right, back }),
                    (KitShelfLow, new[] { right, under, back }),
                    (KitShelfTall, new[] { back, right, tunnel }),
                    (KitLocker, new[] { back, tunnel }),
                    (KitCart, new[] { back, right }),
                    (KitIntercom, new[] { tunnel, right, back }),
                    (KitNotice, new[] { back, right, tunnel }),
                    (KitShelfLow, new[] { under, tunnel }),
                    (KitBinOnly, new[] { back, right }),
                }, new[] { back, right, tunnel, under }, occupied, sight, false, 6061, log, "6번 방");
                log.Text.AppendLine("  생활 소품 " + items + "개");
                // 창(승강장) 쪽 낮은 선반·휴지통이 어둠에 묻히지 않게 그 위에 약한 흰 조명기 하나
                Vector3 sum = Vector3.zero; int cnt = 0; Vector3 first = Vector3.zero;
                for (int i = 0; i < t.childCount; i++)
                {
                    var ch = t.GetChild(i);
                    if (!(ch.name.StartsWith("6번 방 낮은 선반") || ch.name.StartsWith("6번 방 휴지통"))) continue;
                    if (C(ch.position) < cPos * 0.4f) continue;
                    if (cnt > 0 && Vector3.Distance(ch.position, first) > 2.5f) continue;
                    if (cnt == 0) first = ch.position;
                    sum += ch.position; cnt++;
                }
                if (cnt > 0)
                {
                    Vector3 spot = sum / cnt - across * 0.25f;
                    Fixture(t, spot, O.y + H, null, 0.9f, log);
                    log.Text.AppendLine("  승강장 쪽 소품 위 조명기 (" + cnt + "개 위)");
                }
            }
            // 바닥 채움: 선로 바깥 자갈 띠와 배선 덮개(얇은 긴 상자), 뒤 통로 바닥의 작은 설비함. 주인공 시선은 비운다.
            {
                float ga0 = -aNeg + 0.25f, ga1 = aPos - 0.25f;
                int fills = 0;
                var bands = new List<(float c0, float c1)>();
                if (cPlat - 0.03f - (trackMax + 0.75f) > 0.15f) bands.Add((trackMax + 0.75f, cPlat - 0.03f));
                float backEnd = walkway ? cWalk + 0.03f : Mathf.Max(-cNeg + 0.3f, trackMin - 1.8f);
                if (trackMin - 0.75f - backEnd > 0.15f) bands.Add((backEnd, trackMin - 0.75f));
                foreach (var (c0, c1) in bands)
                {
                    float cm = (c0 + c1) / 2f, w = c1 - c0;
                    if (FloorBox(t, P(ga0, cm, 0f), P(ga1, cm, 0f), w, 0.035f, GravelMat, "자갈 띠") != null) fills++;
                    if (w >= 0.45f)
                    {
                        float cd = c0 < trackMin ? c0 + 0.17f : c1 - 0.17f; // 벽(승강장·통로) 쪽 가장자리를 따라
                        if (FloorBox(t, P(ga0, cd, 0f), P(ga1, cd, 0f), 0.24f, 0.08f, CableMat, "배선 덮개") != null) fills++;
                        for (float a = ga0 + 1.2f; a < ga1 - 0.3f; a += 2.4f)
                            FloorBox(t, P(a, cd, 0f), P(a + 0.06f, cd, 0f), 0.26f, 0.085f, TrimMat, "덮개 이음");
                    }
                }
                if (walkway)
                {
                    var occ = Occupied(t, parent);
                    Quaternion fq = Quaternion.LookRotation(across, Vector3.up);
                    for (float a = ga0 + 0.6f; a < ga1 - 0.4f; a += 2.6f)
                    {
                        Vector3 at = Ground(P(a, -cNeg + 0.04f, 0.3f));
                        var fb = new Bounds(at + across * 0.16f + Vector3.up * 0.28f, new Vector3(0.5f, 0.56f, 0.5f));
                        bool hit = false;
                        foreach (var o in occ) if (o.Intersects(Shrink(fb, 0.03f))) { hit = true; break; }
                        if (hit || sight.BlocksBounds(fb)) continue;
                        var box = NewRoot(t, "설비함", at, fq);
                        Cube(box.transform, "몸", new Vector3(0f, 0.28f, 0.16f), new Vector3(0.45f, 0.55f, 0.3f), SetBodyMat);
                        Cube(box.transform, "문선", new Vector3(0f, 0.28f, 0.312f), new Vector3(0.4f, 0.006f, 0.004f), DarkMat);
                        Cube(box.transform, "Led", new Vector3(0.16f, 0.48f, 0.312f), new Vector3(0.02f, 0.02f, 0.006f), LedCoolMat);
                        fills++;
                    }
                }
                log.Text.AppendLine("  바닥 채움 " + fills + "개(자갈 띠·배선 덮개·설비함)");
            }
            EmptyFloorCheck(t, O, along, across, -aNeg, aPos, -cNeg, cPos, log.Text);
            log.Text.Append("  놓음 " + log.Placed + ", 뺌 " + log.Blocked);
            Debug.Log(log.Text.ToString());
            return root;
        }
        catch (System.Exception e) { Fail("Task6Room", e, root); return null; }
    }

    static float DistToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
        return Vector3.Distance(p, a + ab * t);
    }

    static GameObject Column(Transform t, string name, Vector3 at, Quaternion rot, float H, Sight sight)
    {
        var col = Piece(t, "Column", name, at, rot, r =>
        {
            Cube(r, "기둥", new Vector3(0f, H / 2f, 0f), new Vector3(0.45f, H, 0.45f), SetBodyMat, true);
            Cube(r, "받침", new Vector3(0f, 0.08f, 0f), new Vector3(ColumnW, 0.16f, ColumnW), SetBodyMat);
            Cube(r, "갓", new Vector3(0f, H - 0.08f, 0f), new Vector3(ColumnW, 0.16f, ColumnW), SetBodyMat);
            Cube(r, "띠", new Vector3(0f, 1.1f, 0.226f), new Vector3(0.45f, 0.3f, 0.006f), WarnMat);
        }, sight);
        if (col != null && HasSetModel("Column")) col.transform.localScale = new Vector3(1f, H / ColumnH, 1f);
        return col;
    }

    static GameObject Cabinet(Transform t, string name, Vector3 at, Quaternion rot, Sight sight, List<Renderer> leds)
    {
        var cab = Piece(t, "RelayCabinet", name, at, rot, r =>
        {
            Cube(r, "몸", new Vector3(0f, 0.85f, 0f), new Vector3(0.8f, 1.7f, 0.45f), SetBodyMat, true);
            Cube(r, "문선", new Vector3(0f, 0.85f, 0.228f), new Vector3(0.01f, 1.6f, 0.006f), DarkMat);
            Cube(r, "배관 1", new Vector3(-0.2f, 2.0f, -0.1f), new Vector3(0.06f, 0.6f, 0.06f), CableMat);
            Cube(r, "배관 2", new Vector3(0.2f, 1.93f, -0.1f), new Vector3(0.05f, 0.45f, 0.05f), CableMat);
            for (int k = 1; k <= 3; k++)
                Cube(r, "Led_0" + k, new Vector3(0.365f - 0.075f * k, 1.57f, 0.231f), new Vector3(0.02f, 0.02f, 0.008f), k == 3 ? LedRedMat : LedCoolMat);
        }, sight);
        if (cab == null) return null;
        for (int k = 1; k <= 3; k++)
        {
            var led = FindDeep(cab.transform, "Led_0" + k)?.GetComponent<Renderer>();
            if (led == null) continue;
            led.sharedMaterial = k == 3 ? LedRedMat : LedCoolMat;
            leds.Add(led);
        }
        return cab;
    }

    static void BufferBox(Transform r)
    {
        Cube(r, "몸", new Vector3(0f, BufferH * 0.42f, -0.05f), new Vector3(BufferW - 0.2f, BufferH * 0.84f, BufferD - 0.1f), SetBodyMat, true);
        Cube(r, "띠", new Vector3(0f, BufferH * 0.75f, BufferD / 2f - 0.03f), new Vector3(BufferW, BufferH * 0.25f, 0.06f), WarnMat);
        Cube(r, "완충 왼", new Vector3(-0.55f, BufferH * 0.75f, BufferD / 2f + 0.03f), new Vector3(0.16f, 0.16f, 0.1f), DarkMat);
        Cube(r, "완충 오른", new Vector3(0.55f, BufferH * 0.75f, BufferD / 2f + 0.03f), new Vector3(0.16f, 0.16f, 0.1f), DarkMat);
    }

    static void StanchionBox(Transform r)
    {
        Cube(r, "기둥 왼", new Vector3(-0.3f, StanchionH / 2f, 0f), new Vector3(0.05f, StanchionH, 0.05f), SetBodyMat);
        Cube(r, "기둥 오른", new Vector3(0.3f, StanchionH / 2f, 0f), new Vector3(0.05f, StanchionH, 0.05f), SetBodyMat);
        Cube(r, "위 난간", new Vector3(0f, 0.96f, 0f), new Vector3(StanchionLen, 0.04f, 0.04f), TrimMat);
        Cube(r, "가운데 난간", new Vector3(0f, 0.5f, 0f), new Vector3(StanchionLen, 0.03f, 0.03f), TrimMat);
    }

    // 승강장 끝 조각(원점 바닥 가운데, +Z가 선로 쪽, 1.2 × 0.18 × 0.5)
    static void PlatformEdgeBox(Transform r)
    {
        Cube(r, "몸", new Vector3(0f, PlatformH / 2f, 0f), new Vector3(PlatformLen - 0.005f, PlatformH, PlatformD), PlatformFloorMat, true);
        Cube(r, "코", new Vector3(0f, PlatformH - 0.01f, PlatformD / 2f - 0.02f), new Vector3(PlatformLen - 0.005f, 0.02f, 0.04f), TrimMat);
        Cube(r, "Glow", new Vector3(0f, PlatformH + 0.001f, PlatformD / 2f - 0.055f), new Vector3(PlatformLen - 0.005f, 0.004f, 0.016f), SetGlowMat);
    }

    // 케이블 사다리 한 칸(원점 천장 닿는 면, 길이 방향 X, 아래로 0.535)
    static void LadderBox(Transform r, float len)
    {
        Cube(r, "걸이 1", new Vector3(-len / 2f + 0.2f, -0.2f, 0f), new Vector3(0.02f, 0.4f, 0.02f), SetBodyMat);
        Cube(r, "걸이 2", new Vector3(len / 2f - 0.2f, -0.2f, 0f), new Vector3(0.02f, 0.4f, 0.02f), SetBodyMat);
        Cube(r, "옆 1", new Vector3(0f, -0.45f, -0.2f), new Vector3(len, 0.06f, 0.025f), SetBodyMat);
        Cube(r, "옆 2", new Vector3(0f, -0.45f, 0.2f), new Vector3(len, 0.06f, 0.025f), SetBodyMat);
        for (int k = 0; k < 8; k++) Cube(r, "가로대", new Vector3(-len / 2f + 0.15f + k * 0.3f, -0.475f, 0f), new Vector3(0.025f, 0.015f, 0.4f), TrimMat);
        Cube(r, "전선", new Vector3(0f, -0.43f, 0f), new Vector3(len, 0.05f, 0.3f), CableMat);
    }

    // 6번 선로 표시 묶음(PlayTram이 붙은 것)을 parent 아래에서 찾는다.
    static Transform FindTracks(Transform parent)
    {
        if (parent == null) return null;
        var tram = parent.GetComponentInChildren<PlayTram>(true);
        return tram != null ? tram.transform : null;
    }

    // 창에서 볼 때 옆 선로 한 사람이 다섯 중 누구와도 1.2° 안으로 겹치지 않게 자기 선로를 따라 옮긴다(가장 덜 겹치는 자리).
    static Vector3 NudgeSide(Six L, Vector3 viewer, float aPos, System.Func<Vector3, float> A, Transform tracks, System.Text.StringBuilder log)
    {
        float Sep(Vector3 p)
        {
            Vector3 dp = Flat(p - viewer, null);
            float m = 999f;
            foreach (var s in L.MainSpots) m = Mathf.Min(m, Vector3.Angle(dp, Flat(s - viewer, null)));
            return m;
        }
        Vector3 best = L.SideSpot;
        float bestSep = Sep(best);
        if (bestSep < 1.2f)
            foreach (float off in new[] { 0.3f, -0.3f, 0.6f, -0.6f, 0.9f })
            {
                Vector3 p = Ground(L.SideSpot + L.SideApproach * off);
                if (A(p) > aPos - BufferD - 0.1f) continue;
                float s = Sep(p);
                if (s > bestSep + 0.05f) { bestSep = s; best = p; }
                if (bestSep >= 1.2f) break;
            }
        Vector3 delta = best - L.SideSpot;
        if (delta.sqrMagnitude > 1e-6f && tracks != null)
        {
            var g = tracks.Find(SideGroupName);
            if (g != null) g.position += delta;
            var pt = tracks.GetComponent<PlayTram>();
            if (pt != null) pt.SideMarker = best;
            log.AppendLine("  옆 선로 한 사람을 " + delta.magnitude.ToString("F2") + "m 옮김(창에서 다섯과 " + bestSep.ToString("F1") + "° 떨어짐).");
        }
        return best;
    }

    static void TrackSign(Transform parent, Transform anchor, string text, Vector3 face)
    {
        var s = new GameObject("표지 " + text).transform;
        s.SetParent(parent, false);
        s.SetPositionAndRotation(anchor.position, Quaternion.LookRotation(face == Vector3.zero ? anchor.forward : face, Vector3.up));
        Cube(s, "판", new Vector3(0f, 0f, 0.01f), new Vector3(0.42f, 0.26f, 0.02f), Mat("SignPlate", new Color(0.045f, 0.048f, 0.054f), 0.35f, 0.4f));
        Sign(s, text, new Vector3(0f, 0f, 0.022f), new Vector2(0.38f, 0.22f), PlaySign.Face.Mono, 180, 60, TextColor);
    }

    // 바닥 표지: 원판(가장자리가 약하게 빛남, 지름 dia)과 그 창 쪽 앞 바닥에 번호(형상에 가리지 않게). 번호는 창 쪽에서 읽히게 눕힌다.
    static GameObject FloorMark(Transform parent, Vector3 spot, Quaternion rot, Vector3 across, string number, float dia)
    {
        var go = Piece(parent, "FloorMarker", "바닥 표지 " + number, spot + Vector3.up * 0.004f, rot, r =>
        {
            Cyl(r, "판", new Vector3(0f, 0.008f, 0f), new Vector3(MarkerDia, 0.016f, MarkerDia), SetBodyMat);
            Cyl(r, "Glow", new Vector3(0f, 0.017f, 0f), new Vector3(0.65f, 0.004f, 0.65f), SetGlowMat);
            Cyl(r, "속", new Vector3(0f, 0.018f, 0f), new Vector3(0.57f, 0.006f, 0.57f), DarkMat);
            var ta = new GameObject("TextAnchor").transform; ta.SetParent(r, false); ta.localPosition = new Vector3(0f, 0.018f, 0f);
        });
        if (go == null) return null;
        float k = dia / MarkerDia;
        go.transform.localScale = new Vector3(k, 1f, k);
        var s = new GameObject("번호").transform;
        s.SetParent(parent, false);
        s.SetPositionAndRotation(spot + across * (dia / 2f + 0.14f) + Vector3.up * 0.006f, rot * Quaternion.Euler(-90f, 0f, 0f)); // 글자 면이 위, 글자 위쪽이 창 반대편
        var sign = s.gameObject.AddComponent<PlaySign>();
        sign.Text = number;
        sign.Typeface = PlaySign.Face.Mono;
        sign.Size = new Vector2(0.22f, 0.22f);
        sign.MaxFontSize = 190;
        sign.MinFontSize = 80;
        sign.Color = TextColor;
        return go;
    }

    // 천장 조명기 하나와 바로 아래로 비추는 빛. light가 있으면(Task6Tracks가 둔 빛) 이 자리로 옮기고, 없으면 새로 둔다.
    static void Fixture(Transform parent, Vector3 target, float ceilingY, Light light, float intensity, SetLog log) { Fixture(parent, target, ceilingY, light, intensity, log, CoolWhite); }

    static void Fixture(Transform parent, Vector3 target, float ceilingY, Light light, float intensity, SetLog log, Color color)
    {
        Vector3 pos = new Vector3(target.x, ceilingY, target.z);
        var fx = Piece(parent, "SpotFixture", "천장 조명기", pos, Quaternion.identity, r =>
        {
            Cube(r, "걸이", new Vector3(0f, -0.06f, 0f), new Vector3(0.04f, 0.12f, 0.04f), SetBodyMat);
            var body = Cyl(r, "등갓", new Vector3(0f, -0.25f, 0f), new Vector3(0.24f, 0.24f, 0.24f), SetBodyMat);
            Cyl(r, "Glow", new Vector3(0f, -FixtureDrop, 0f), new Vector3(0.18f, 0.006f, 0.18f), color == Amber ? AmberGlowMat : SetGlowMat);
        }, null, color == Amber ? AmberGlowMat : SetGlowMat);
        log.Note(fx, "천장 조명기", pos);
        var glow = fx != null ? FindDeep(fx.transform, "Glow") : null;
        Vector3 lp = glow != null ? glow.position + Vector3.down * 0.02f : pos + Vector3.down * (FixtureDrop + 0.02f);
        if (light == null)
        {
            var lgo = new GameObject(SpotName);
            lgo.transform.SetParent(fx != null ? fx.transform : parent, false);
            light = lgo.AddComponent<Light>();
            light.type = LightType.Spot;
            light.shadows = LightShadows.None;
        }
        light.color = color;
        light.intensity = intensity;
        light.spotAngle = FixtureCone; // 바닥에 원을 그리게 바로 아래로, 벽은 어둑하게
        light.range = (lp.y - target.y) + 1.5f;
        light.transform.SetPositionAndRotation(lp, Quaternion.LookRotation(Vector3.down, Vector3.forward));
    }

    // 벽 감시 카메라(원점 벽 닿는 면, +Z가 방 쪽). Head를 돌려 Lens(+Z = 보는 쪽)가 target을 보게 하고,
    // Lens 자리에 RenderTexture로만 그리는 Camera와 PlayCctv를 둔다.
    static GameObject Cctv(Transform parent, Vector3 wallPoint, Vector3 normal, Vector3 target, float fov, string label)
    {
        var go = Piece(parent, "CctvCamera", "감시 카메라 " + label, wallPoint, Quaternion.LookRotation(normal, Vector3.up), r =>
        {
            Cube(r, "받침판", new Vector3(0f, 0f, 0.005f), new Vector3(0.12f, 0.16f, 0.01f), SetBodyMat);
            Cube(r, "팔", new Vector3(0f, 0f, 0.13f), new Vector3(0.04f, 0.04f, 0.24f), SetBodyMat);
            var head = new GameObject("Head").transform;
            head.SetParent(r, false);
            head.localPosition = new Vector3(0f, -0.085f, 0.23f);
            Cube(head, "몸", new Vector3(0f, -0.06f, 0.07f), new Vector3(0.11f, 0.1f, 0.26f), SetBodyMat);
            Cube(head, "차양", new Vector3(0f, 0f, 0.09f), new Vector3(0.13f, 0.012f, 0.3f), DarkMat);
            var lens = Cyl(head, "렌즈", new Vector3(0f, -0.06f, 0.205f), new Vector3(0.06f, 0.012f, 0.06f), GlassMat);
            lens.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var la = new GameObject("Lens").transform; la.SetParent(head, false); la.localPosition = new Vector3(0f, -0.06f, 0.215f);
            Cube(head, "Led", new Vector3(0.038f, -0.035f, 0.201f), new Vector3(0.01f, 0.01f, 0.004f), Mat("LampRedOn", new Color(1f, 0.22f, 0.14f), 0.4f, 0f, 2.4f));
        });
        if (go == null) return null;
        var headT = FindDeep(go.transform, "Head");
        var lensT = FindDeep(go.transform, "Lens");
        if (headT != null && lensT != null)
        {
            Quaternion rel = Quaternion.Inverse(headT.rotation) * lensT.rotation;
            headT.rotation = Quaternion.LookRotation(target - lensT.position, Vector3.up) * Quaternion.Inverse(rel);
        }
        Transform at = lensT != null ? lensT : go.transform;
        var camGo = new GameObject("CCTV " + label);
        camGo.transform.SetParent(at, false);
        camGo.transform.SetPositionAndRotation(at.position, Quaternion.LookRotation(target - at.position, Vector3.up));
        var cam = camGo.AddComponent<Camera>();
        cam.enabled = false;
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 30f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.02f, 0.022f, 0.025f);
        var cctv = camGo.AddComponent<PlayCctv>();
        cctv.Label = label;
        return go;
    }

    // ---- 창 너머 서버실 ----
    const float SrvRackW = 0.6f, SrvRackH = 2.0f, SrvRackD = 0.9f, SrvPitch = 0.6f;
    const float SrvColdAisle = 1.3f, SrvFrontZone = 1.6f, SrvBackGap = 1.2f, SrvWallGap = 0.1f;
    const float SrvRowPitch = 1.8f, SrvRowPitchMax = 2.2f; // 줄 간격(랙 깊이 0.9 + 통로 0.9 이상)
    const int SrvLedLimit = 60;

    // 창 너머 방을 서버실로 채운다(방 전체 기준). 창에서 1.6m 뒤부터 뒷벽 1.2m 앞까지 깊이 방향 랙 줄을 폭 방향 1.8m(통로 0.9m 이상)마다
    // 벽 0.1m 앞까지 반복하고, 창 정면은 폭 1.3m 통로로 비운다. 랙 0.6m 간격, 60대를 넘으면 먼 쪽 절반 LED는 깜박이지 않는다.
    // 바닥은 이중 바닥 무늬 + 통로마다 그레이팅(끝까지) + 줄 밑 받침 판 + 노란 안전선, 천장은 줄마다 케이블 사다리와 통로 위 조명기 줄(2.4m 간격).
    // 줄 양 끝 끝판, 뒷벽 냉각기 2~4대와 구석의 사물함·손수레, 앞 공간 옆벽 배전반 둘씩, 창 옆 한쪽 책상 한 벌·반대쪽 낮은 선반.
    // 끝에 빈 곳 검사(EmptyFloorCheck)를 로그에 남긴다. 이미 있는 콜라이더와 겹치는 자리는 건너뛴다.
    public static GameObject ServerRoom(Transform parent, Vector3 windowPoint, Vector3 intoRoom) { return ServerRoom(parent, windowPoint, intoRoom, "blue"); }

    // mood: "blue"(11·12번 방: 푸른빛 주조, 낮은 세기) | "bright"(14번 뒤 방: 맵에서 가장 밝은 차가운 흰빛. 천장 면광으로 창이 빛나는 면이 되고
    // 랙은 실루엣으로 선다). 그 밖의 값은 "blue".
    public static GameObject ServerRoom(Transform parent, Vector3 windowPoint, Vector3 intoRoom, string mood)
    {
        return ServerRoomCore(parent, windowPoint, intoRoom, mood, null);
    }

    // 방 범위(바닥~천장, 벽 안쪽 면)를 알면 재지 않고 그 값을 쓴다(폭·깊이·높이·옆벽 위치). 창 쪽 벽 면은 범위의 창 쪽 면.
    public static GameObject ServerRoom(Transform parent, Vector3 windowPoint, Vector3 intoRoom, string mood, Bounds room)
    {
        return ServerRoomCore(parent, windowPoint, intoRoom, mood, room);
    }

    // 맵의 "… Backroom floor" 바닥 타일 중 seed를 품은 것의 접두어로 그 방 범위를 모은다(바닥 윗면~천장 아랫면, 먼 벽·입구 날개·양 둘레 벽의 안쪽 면).
    // 이름이 안 맞으면 false.
    public static bool FindMapRoom(Vector3 seed, out Bounds room)
    {
        room = default;
        var all = new List<Renderer>();
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (var go in scene.GetRootGameObjects()) all.AddRange(go.GetComponentsInChildren<Renderer>(true));
        Renderer floor = null;
        foreach (var r in all)
            if (r != null && r.name.Contains("Backroom floor") && r.bounds.min.x <= seed.x && seed.x <= r.bounds.max.x && r.bounds.min.z <= seed.z && seed.z <= r.bounds.max.z) { floor = r; break; }
        if (floor == null) return false;
        string prefix = floor.name.Substring(0, floor.name.IndexOf(" Backroom", System.StringComparison.Ordinal)) + " Backroom";
        float farX = float.MinValue, wingX = float.MaxValue, negZ = float.MinValue, posZ = float.MaxValue, floorY = float.MinValue, ceilY = float.MaxValue;
        int got = 0;
        foreach (var r in all)
        {
            if (r == null || !r.name.StartsWith(prefix)) continue;
            var b = r.bounds;
            if (r.name.Contains("far wall")) { farX = Mathf.Max(farX, b.max.x); got |= 1; }
            else if (r.name.Contains("entry wing")) { wingX = Mathf.Min(wingX, b.min.x); got |= 2; }
            else if (r.name.Contains("perimeter -1")) { negZ = Mathf.Max(negZ, b.max.z); got |= 4; }
            else if (r.name.Contains("perimeter 1")) { posZ = Mathf.Min(posZ, b.min.z); got |= 8; }
            else if (r.name.Contains("Backroom floor")) { floorY = Mathf.Max(floorY, b.max.y); got |= 16; }
            else if (r.name.Contains("Backroom ceiling")) { ceilY = Mathf.Min(ceilY, b.min.y); got |= 32; }
        }
        if (got != 63) return false;
        var min = new Vector3(farX, floorY, negZ);
        var max = new Vector3(wingX, ceilY, posZ);
        if (max.x - min.x < 2f || max.z - min.z < 2f || max.y - min.y < 2f) return false;
        room = new Bounds((min + max) / 2f, max - min);
        return true;
    }

    static float Ext(Bounds b, Vector3 n) { return Mathf.Abs(n.x) * b.extents.x + Mathf.Abs(n.y) * b.extents.y + Mathf.Abs(n.z) * b.extents.z; }

    static GameObject ServerRoomCore(Transform parent, Vector3 windowPoint, Vector3 intoRoom, string mood, Bounds? room, Sight keep = null, string label = null)
    {
        bool bright = string.Equals(mood, "bright", System.StringComparison.OrdinalIgnoreCase);
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "ServerRoom");
            Vector3 into = Flat(intoRoom, "ServerRoom");
            Vector3 lat = Vector3.Cross(Vector3.up, into);
            Physics.SyncTransforms();
            Vector3 inside = windowPoint + into * 0.6f;
            Vector3 O = Ground(new Vector3(inside.x, windowPoint.y, inside.z));
            float far, left, right, H, nearD = 0f;
            string how;
            if (room.HasValue)
            {
                var rb = room.Value;
                if (Mathf.Abs(O.y - rb.min.y) > 0.3f) O.y = rb.min.y;
                Vector3 dc = rb.center - O;
                far = Vector3.Dot(dc, into) + Ext(rb, into);
                nearD = Mathf.Max(0f, Vector3.Dot(dc, into) - Ext(rb, into));
                left = Vector3.Dot(dc, lat) + Ext(rb, lat);
                right = -Vector3.Dot(dc, lat) + Ext(rb, lat);
                H = rb.max.y - O.y;
                how = "받은 방 범위";
            }
            else
            {
                Vector3 probe = O + Vector3.up * 1.2f;
                far = WallDistance(probe, into, 6f, "서버실 안쪽", null);
                // 옆벽은 창에서 2.5m 넘게 들어간 자리에서 잰다(창 가까이서는 창구 부스 옆벽·창틀 기둥에 맞는다)
                Vector3 sideProbe = probe + into * Mathf.Min(2.8f, Mathf.Max(0f, far - 0.8f));
                left = WallDistance(sideProbe, lat, 3f, "서버실 옆(+)", null);
                right = WallDistance(sideProbe, -lat, 3f, "서버실 옆(-)", null);
                H = CeilingHeight(O + into * Mathf.Min(2.8f, Mathf.Max(0f, far - 0.8f)), 3.3f);
                how = "잼";
            }
            if (H < SrvRackH + 0.3f) { Debug.LogWarning(Tag + "ServerRoom: 천장이 낮아(" + H.ToString("F2") + "m) 만들지 않습니다."); return null; }

            System.Func<float, float, float, Vector3> P = (d, x, y) => O + into * d + lat * x + Vector3.up * y;
            root = NewRoot(parent, "서버실 세트", O, Quaternion.LookRotation(-into, Vector3.up));
            var t = root.transform;
            var rackModel = LoadModel("Rack");
            var rnd = new System.Random(31);
            var leds = new List<Renderer>();
            var log = new SetLog();
            int skippedRacks = 0;

            // ---- 랙이 방을 채운다 ----
            // 창 쪽 벽 면(창 평면) d, 첫 랙은 그 면에서 1.6m 뒤, 마지막 랙은 뒷벽 1.2m 앞. 줄은 깊이 방향으로 뻗고 폭 방향으로 1.8m(통로 0.9m)마다 반복.
            // 창 정면은 폭 1.3m 통로로 비워 소실점이 보이게 한다. 벽에 닿는 줄은 벽에서 0.1m 띄우고 안쪽을 본다.
            float dWin = -0.6f;
            if (room.HasValue)
            {
                float nr = Vector3.Dot(room.Value.center - O, into) - Ext(room.Value, into);
                if (nr > -1.5f && nr < 0.5f) dWin = nr;
            }
            float d0 = dWin + SrvFrontZone + SrvRackW / 2f;
            float dEnd = far - SrvBackGap - SrvRackW / 2f;
            int perRow = dEnd >= d0 ? Mathf.Min(24, Mathf.FloorToInt((dEnd - d0) / SrvPitch + 0.001f) + 1) : 0;
            float dLast = d0 + Mathf.Max(0, perRow - 1) * SrvPitch;
            float x0 = SrvColdAisle / 2f + SrvRackD / 2f;
            var rows = new List<(float x, float faceSign)>();
            foreach (float sgn in new[] { 1f, -1f })
            {
                float half = sgn > 0f ? left : right;
                float xMax = half - SrvWallGap - SrvRackD / 2f;
                if (xMax < x0) continue;
                int n = Mathf.FloorToInt((xMax - x0) / SrvRowPitch + 0.001f) + 1;
                float pitch = n > 1 ? Mathf.Min(SrvRowPitchMax, (xMax - x0) / (n - 1)) : SrvRowPitch;
                for (int k = 0; k < n; k++)
                {
                    float x = x0 + k * pitch;
                    bool last = k == n - 1;
                    // 가운데 통로 쪽부터 앞면이 번갈아(찬 통로·더운 통로). 벽에 붙은 마지막 줄은 늘 안쪽을 본다.
                    float face = (k % 2 == 0 || (last && half - (x + SrvRackD / 2f) < 0.9f)) ? -sgn : sgn;
                    rows.Add((sgn * x, face));
                }
            }
            if (rows.Count == 0 || perRow == 0)
            {
                Debug.LogWarning(Tag + "ServerRoom: 방이 좁아 랙 줄을 세우지 못했습니다(폭 " + (left + right).ToString("F2") + ", 깊이 " + far.ToString("F2") + ", " + how + ").");
                return root;
            }
            int planned = rows.Count * perRow;
            float ledCut = planned > SrvLedLimit ? (d0 + dLast) / 2f : float.MaxValue; // 60대를 넘으면 먼 쪽 절반은 깜박임 없이 발광 재질만
            int racks = 0, steadyLeds = 0, sightSkipped = 0, ductBits = 0;
            Vector3 rackAabb = new Vector3(Mathf.Abs(lat.x) * SrvRackD + Mathf.Abs(into.x) * SrvRackW, SrvRackH, Mathf.Abs(lat.z) * SrvRackD + Mathf.Abs(into.z) * SrvRackW);
            foreach (var row in rows)
            {
                Quaternion face = Quaternion.LookRotation(lat * row.faceSign, Vector3.up);
                float rowMin = float.MaxValue, rowMax = float.MinValue;
                var lowRun = new List<float>(); // 시선 때문에 랙을 못 세운 자리(낮은 바닥 덕트로 대신)
                for (int i = 0; i < perRow; i++)
                {
                    float d = d0 + i * SrvPitch;
                    Vector3 c = P(d, row.x, 0f);
                    if (keep != null && keep.BlocksBounds(new Bounds(c + Vector3.up * (SrvRackH / 2f), rackAabb)))
                    { sightSkipped++; lowRun.Add(d); continue; }
                    if (Physics.CheckBox(c + Vector3.up * (SrvRackH / 2f + 0.05f), new Vector3(SrvRackD / 2f - 0.02f, SrvRackH / 2f - 0.06f, SrvRackW / 2f - 0.02f), Quaternion.LookRotation(into, Vector3.up), ~0, QueryTriggerInteraction.Ignore))
                    { skippedRacks++; continue; }
                    bool flicker = d < ledCut;
                    GameObject rack;
                    if (rackModel != null)
                    {
                        rack = PlaceModel(rackModel, t, "랙", c, face, LedCoolMat, RackBodyMat);
                        rack.transform.SetParent(t, true);
                        for (int k = 1; k <= 8; k++)
                        {
                            var lr = FindDeep(rack.transform, "Led_" + k.ToString("00"))?.GetComponent<Renderer>();
                            if (lr == null) continue;
                            lr.sharedMaterial = PickLed(rnd);
                            if (flicker) leds.Add(lr); else steadyLeds++;
                        }
                    }
                    else
                    {
                        rack = NewRoot(t, "랙", c, face);
                        Cube(rack.transform, "몸", new Vector3(0f, SrvRackH / 2f, 0f), new Vector3(SrvRackW, SrvRackH, SrvRackD), RackBodyMat);
                        for (int k = 0; k < 8; k++)
                        {
                            var led = Cube(rack.transform, "Led_0" + (k + 1), new Vector3(-0.22f + (float)rnd.NextDouble() * 0.44f, 0.3f + (float)rnd.NextDouble() * 1.5f, SrvRackD / 2f + 0.005f),
                                new Vector3(0.05f, 0.015f, 0.01f), PickLed(rnd));
                            if (flicker) leds.Add(led.GetComponent<Renderer>()); else steadyLeds++;
                        }
                    }
                    var bc = rack.AddComponent<BoxCollider>();
                    bc.center = new Vector3(0f, SrvRackH / 2f, 0f);
                    bc.size = new Vector3(SrvRackW, SrvRackH, SrvRackD);
                    racks++;
                    rowMin = Mathf.Min(rowMin, d); rowMax = Mathf.Max(rowMax, d);
                }
                // 시선 자리: 높이 0.18m 바닥 덕트 토막(1.8m 이하, 0.1m 틈)으로 바닥이 비지 않게
                for (int i = 0; i < lowRun.Count; i++)
                {
                    float a = lowRun[i] - SrvRackW / 2f + 0.05f, b = lowRun[i] + SrvRackW / 2f - 0.05f;
                    if (FloorBox(t, P(a, row.x, 0f), P(b, row.x, 0f), 0.45f, 0.18f, CableMat, "바닥 덕트") != null) ductBits++;
                }
                if (rowMax < rowMin) continue; // 이 줄에 선 랙이 없다
                // 줄 밑 어두운 받침 판
                FloorBox(t, P(rowMin - SrvRackW / 2f - 0.05f, row.x, 0f), P(rowMax + SrvRackW / 2f + 0.05f, row.x, 0f), SrvRackD + 0.1f, 0.03f, DarkMat, "받침 판");
                // 줄 양 끝 끝판(원점 랙 닿는 면, +Z 바깥)
                Piece(t, "RackEndPanel", "끝판 창 쪽", P(rowMin - SrvRackW / 2f, row.x, 0f), Quaternion.LookRotation(-into, Vector3.up), EndPanelBox, keep);
                Piece(t, "RackEndPanel", "끝판 먼 쪽", P(rowMax + SrvRackW / 2f, row.x, 0f), Quaternion.LookRotation(into, Vector3.up), EndPanelBox, keep);
                // 줄 위 케이블 사다리(2.4m 칸, 끝까지)
                float rowLen = rowMax - rowMin + SrvRackW;
                int nl = Mathf.Max(1, Mathf.CeilToInt(rowLen / LadderLen - 0.15f));
                float l0 = (rowMin + rowMax) / 2f - (nl - 1) * LadderLen / 2f;
                for (int k = 0; k < nl; k++)
                    Piece(t, "CableLadder", "케이블 사다리", P(l0 + k * LadderLen, row.x, H), Quaternion.LookRotation(lat, Vector3.up), r => LadderBox(r, LadderLen));
            }
            if (keep != null) log.Text.AppendLine("  과제 시선 때문에 뺀 랙 자리 " + sightSkipped + "(바닥 덕트 " + ductBits + "개로 대신)");
            log.Text.AppendLine("  랙 " + racks + "대(" + rows.Count + "줄 × " + perRow + "), 첫 랙 d " + d0.ToString("F2") + " ~ 마지막 " + dLast.ToString("F2") + ", 깜박이지 않는 LED " + steadyLeds);

            // ---- 바닥: 이중 바닥 판 무늬 + 통로 그레이팅(끝까지) + 노란 안전선 ----
            RaisedFloor(t, O, into, lat, dWin, far, -right, left);
            var aisles = new List<(float x, float w)> { (0f, SrvColdAisle) };
            var xs = new List<float>();
            foreach (var row in rows) xs.Add(row.x);
            xs.Sort();
            for (int i = 0; i + 1 < xs.Count; i++)
            {
                float gap = xs[i + 1] - xs[i] - SrvRackD;
                if (gap >= 0.6f && !(xs[i] < 0f && xs[i + 1] > 0f)) aisles.Add(((xs[i] + xs[i + 1]) / 2f, gap));
            }
            int tiles = 0;
            Quaternion gq = Quaternion.LookRotation(-into, Vector3.up);
            foreach (var (ax, aw) in aisles)
            {
                var cols = aw >= 1.2f ? new[] { ax - 0.3f, ax + 0.3f } : new[] { ax };
                float start = ax == 0f ? dWin + 0.35f : d0;      // 창 정면 통로는 창부터
                float stop = ax == 0f ? far - 0.95f : dLast;     // 냉각기 앞까지
                foreach (float x in cols)
                    for (float d = start; d <= stop + 0.01f; d += 0.6f)
                        if (Grate(t, P(d, x, 0f), gq) != null) tiles++;
            }
            // 뒤 가로 통로(마지막 랙과 냉각기 사이)
            for (float x = -right + 0.5f; x <= left - 0.5f; x += 0.6f)
                if (Mathf.Abs(x) > 0.6f && Grate(t, P(dLast + SrvRackW / 2f + 0.35f, x, 0f), gq) != null) tiles++;
            FloorBox(t, P(d0 - SrvRackW / 2f - 0.35f, -right + 0.1f, 0f), P(d0 - SrvRackW / 2f - 0.35f, -SrvColdAisle / 2f, 0f), 0.06f, 0.004f, WarnMat, "안전선");
            FloorBox(t, P(d0 - SrvRackW / 2f - 0.35f, SrvColdAisle / 2f, 0f), P(d0 - SrvRackW / 2f - 0.35f, left - 0.1f, 0f), 0.06f, 0.004f, WarnMat, "안전선");
            FloorBox(t, P(far - 0.95f, -right + 0.1f, 0f), P(far - 0.95f, left - 0.1f, 0f), 0.06f, 0.004f, WarnMat, "안전선");
            FloorBox(t, P(dWin + 0.15f, left - 0.12f, 0f), P(d0 - SrvRackW / 2f - 0.35f, left - 0.12f, 0f), 0.06f, 0.004f, WarnMat, "안전선");
            FloorBox(t, P(dWin + 0.15f, -right + 0.12f, 0f), P(d0 - SrvRackW / 2f - 0.35f, -right + 0.12f, 0f), 0.06f, 0.004f, WarnMat, "안전선");

            // ---- 뒷벽: 가운데 냉각기 3~4대, 구석에 사물함과 손수레 ----
            {
                float width = left + right;
                float xa = -right + 1.6f, xb = left - 1.6f; // 양 구석 1.1m는 사물함·손수레 자리
                int nc = Mathf.Clamp(Mathf.FloorToInt((xb - xa) / 1.25f) + 1, 2, 4);
                Quaternion q = Quaternion.LookRotation(-into, Vector3.up);
                for (int k = 0; k < nc; k++)
                {
                    float x = nc == 1 ? (xa + xb) / 2f : Mathf.Lerp(xa, xb, k / (float)(nc - 1));
                    Vector3 c = P(far - 0.43f, x, 0f);
                    if (Physics.CheckBox(c + Vector3.up * 1.05f, new Vector3(0.48f, 0.95f, 0.35f), q, ~0, QueryTriggerInteraction.Ignore)) { log.Note(null, "냉각기", c, "겹침"); continue; }
                    log.Note(Piece(t, "CoolingUnit", "냉각기", c, q, r =>
                    {
                        Cube(r, "몸", new Vector3(0f, 1.0f, 0f), new Vector3(1.0f, 2.0f, 0.8f), SetBodyMat, true);
                        for (int kk = 0; kk < 6; kk++) Cube(r, "격자", new Vector3(0f, 0.6f + kk * 0.16f, 0.402f), new Vector3(0.8f, 0.05f, 0.006f), DarkMat);
                        Cube(r, "Glow", new Vector3(-0.27f, 1.85f, 0.402f), new Vector3(0.27f, 0.08f, 0.006f), AmberGlowMat);
                    }, keep, AmberGlowMat), "냉각기", c);
                }
                var crnd = new System.Random(bright ? 1415 : 1112);
                var (lk, _) = KitLocker.Build(t, P(far - 0.02f, left - 0.55f, 0f), q, crnd);
                if (lk != null) lk.name = "사물함(구석)";
                var (ct, _) = KitCart.Build(t, P(far - 0.02f, -right + 0.55f, 0f), q, crnd);
                if (ct != null) ct.name = "손수레(구석)";
            }

            // ---- 옆벽 앞 배전반: 창 가까운 앞 공간에 양쪽 둘씩(랙 줄이 시작하기 전) ----
            var relayLeds = new List<Renderer>();
            foreach (float sgn in new[] { 1f, -1f })
            {
                float half = sgn > 0f ? left : right;
                foreach (float d in new[] { dWin + 0.43f, dWin + 1.2f })
                {
                    Vector3 at = P(d, sgn * (half - 0.02f), 0f);
                    Quaternion q = Quaternion.LookRotation(-lat * sgn, Vector3.up);
                    if (d + 0.4f > d0 - SrvRackW / 2f + 0.01f) continue;
                    if (Physics.CheckBox(at - lat * sgn * 0.25f + Vector3.up * 0.9f, new Vector3(0.36f, 0.8f, 0.2f), q, ~0, QueryTriggerInteraction.Ignore)) { log.Note(null, "배전반", at, "겹침"); continue; }
                    log.Note(Cabinet(t, "배전반", at, q, keep, relayLeds), "배전반", at);
                }
            }
            leds.AddRange(relayLeds);

            int lightCount = 0;
            // ---- 천장: 통로 위 긴 조명기 줄(발광 판, 2.4m 간격) ----
            {
                var panelMat = bright ? CeilingPanelMat : Mat("AislePanelBlue", ServerBlue * 0.6f, 0.3f, 0f, 1.3f, ServerBlue);
                int panels = 0;
                foreach (var (ax, aw) in aisles)
                    for (float d = d0 + 0.3f; d <= dLast + 0.01f; d += LadderLen)
                    {
                        var panel = Cube(t, "통로 조명기", Vector3.zero, new Vector3(0.22f, 0.04f, 1.2f), panelMat);
                        panel.transform.SetPositionAndRotation(P(d + 0.6f, ax, H - 0.05f), Quaternion.LookRotation(into, Vector3.up));
                        var rim = Cube(panel.transform, "테", new Vector3(0f, 0.6f, 0f), new Vector3(1.3f, 0.6f, 1.04f), SetBodyMat);
                        panels++;
                    }
                log.Text.AppendLine("  통로 조명기 " + panels + "개");
            }
            if (bright)
            {
                // 천장 면광: 가운데 통로 긴 발광 판 + 방 곳곳의 센 흰빛. 랙은 뒤에서 받는 빛에 실루엣으로 선다.
                float dl0 = d0 - 0.6f, dl1 = Mathf.Max(dl0 + 1f, far - 0.4f);
                var panel = Cube(t, "천장 면광", Vector3.zero, new Vector3(0.9f, 0.03f, dl1 - dl0), CeilingPanelMat);
                panel.transform.SetPositionAndRotation(P((dl0 + dl1) / 2f, 0f, H - 0.03f), Quaternion.LookRotation(into, Vector3.up));
                foreach (float f in new[] { 0.3f, 0.6f, 0.9f })
                    foreach (float x in new[] { -Mathf.Min(right - 0.6f, 2.2f), 0f, Mathf.Min(left - 0.6f, 2.2f) })
                    {
                        AddPointLightWorld(t, "센 흰빛", P(Mathf.Lerp(d0, far, f), x, H - 0.35f), 6f, f > 0.8f ? 3.0f : 1.8f, CoolWhite);
                        lightCount++;
                    }
            }
            else
            {
                // 통로 천장의 약한 푸른빛: 통로를 따라 내려와 랙 앞면을 비스듬히 스친다(앞쪽만 조금 세게)
                foreach (var (ax, aw) in aisles)
                    foreach (float d in new[] { d0 + 0.4f, d0 + 3.0f, d0 + 5.6f })
                    {
                        if (d > dLast) continue;
                        var lgo = new GameObject("통로 빛");
                        lgo.transform.SetParent(t, false);
                        Vector3 lp = P(d, ax, H - 0.25f);
                        Vector3 aim = P(d + 1.2f, ax, 0.6f);
                        lgo.transform.SetPositionAndRotation(lp, Quaternion.LookRotation(aim - lp, Vector3.up));
                        var l = lgo.AddComponent<Light>();
                        l.type = LightType.Spot;
                        l.spotAngle = 95f;
                        l.range = 4.5f;
                        l.intensity = d < d0 + 1f ? 0.9f : 0.5f;
                        l.color = ServerBlue;
                        l.shadows = LightShadows.None;
                        lightCount++;
                    }
            }
            if (leds.Count > 0) root.AddComponent<PlayLedFlicker>().Leds = leds.ToArray();

            // ---- 창 가까운 앞 공간(창에서 1.6m 안): 한쪽 작업 책상 한 벌, 반대쪽 낮은 선반. 창 정면 통로는 비운다 ----
            {
                float m = 0.03f;
                var winL = new WallRun { Name = "창 옆(+)", Start = P(dWin + m, left - 0.1f, 0f), End = P(dWin + m, SrvColdAisle / 2f + 0.25f, 0f), Front = into };
                var winR = new WallRun { Name = "창 옆(-)", Start = P(dWin + m, -right + 0.1f, 0f), End = P(dWin + m, -(SrvColdAisle / 2f + 0.25f), 0f), Front = into };
                var occupied = Occupied(t, parent);
                var aisleSight = keep ?? new Sight();
                Vector3 eye = windowPoint - into * 1.2f;
                foreach (float f in new[] { 0.3f, 0.6f, 0.9f }) aisleSight.Add(eye, P(Mathf.Lerp(d0, far, f), 0f, 1.0f));
                bool deskLeft = !bright;
                int items = DressRoom(t, new[]
                {
                    (KitDeskSet, deskLeft ? new[] { winL } : new[] { winR }),
                    (KitShelfLow, deskLeft ? new[] { winR } : new[] { winL }),
                    (KitBinOnly, new[] { winL, winR }),
                }, null, occupied, aisleSight, true, bright ? 1414 : 1111 + Mathf.RoundToInt(Mathf.Abs(O.z) * 10f), log, label ?? (bright ? "14번 뒤 방" : "서버실"));
                log.Text.AppendLine("  생활 소품 " + items + "개");
            }
            EmptyFloorCheck(t, O, into, lat, dWin, far, -right, left, log.Text);
            log.Text.Insert(0, Tag + (label ?? "ServerRoom") + "(" + how + "): 깊이 " + far.ToString("F2") + ", 폭 " + (left + right).ToString("F2") + ", 높이 " + H.ToString("F2") + ", 랙 줄 " + rows.Count + " × " + perRow + "(랙 " + racks + "대, 겹쳐 뺀 랙 " + skippedRacks + "), LED " + leds.Count + ", 그레이팅 " + tiles + ", 분위기 " + (bright ? "bright(차가운 흰빛, 빛 " : "blue(푸른빛, 빛 ") + lightCount + "개)\n");
            Debug.Log(log.Text.ToString());
            return root;
        }
        catch (System.Exception e) { Fail("ServerRoom", e, root); return null; }
    }

    // 랙 끝판(원점 랙 닿는 면의 바닥 가운데, +Z 바깥, 0.9 × 2.0 × 0.085)
    static void EndPanelBox(Transform r)
    {
        Cube(r, "판", new Vector3(0f, 1.0f, 0.04f), new Vector3(0.9f, 2.0f, 0.08f), RackBodyMat);
        Cube(r, "손잡이", new Vector3(0.3f, 1.1f, 0.09f), new Vector3(0.03f, 0.5f, 0.02f), TrimMat);
        Cube(r, "번호판", new Vector3(0f, 1.74f, 0.085f), new Vector3(0.3f, 0.12f, 0.01f), DarkMat);
    }

    // ================= 생활 소품(새 사무 소품 모델) =================
    // Assets/Models/Office/<이름>.fbx 를 쓰고, 없으면 같은 치수의 상자로 만든다. 팀원 맵 소품은 복제하지 않는다.
    // 모델 규칙: 미터, +Y 위, 로컬 +Z 앞. 원점: 바닥에 놓는 것은 바닥의 뒤쪽 가운데(뒷면이 벽에 닿는 자리), Chair·Bin·Cart는 바닥 가운데,
    // 벽에 붙는 것은 벽면 가운데, 선반 위에 놓는 것은 밑면 가운데. 슬롯 Body/Trim/Dark/Emissive/Glass/Screen/Warn + Accent(남색)·Paper(종이).
    // 묶음(선반 한 벌, 책상 한 벌)은 코드에서 씨앗 고정 난수로 조립한다(씬을 다시 만들어도 같은 배치).

    const string OfficeFolder = "Assets/Models/Office/";
    static Material AccentMat => MatFile("Prop_Accent", new Color(0.169f, 0.227f, 0.361f), 0.25f, 0f);  // #2B3A5C 무광
    static Material PaperMat => MatFile("Prop_Paper", new Color(0.851f, 0.839f, 0.8f), 0.1f, 0f);       // #D9D6CC 무광
    static Material OfficeBodyMat => Mat("OfficeBody", new Color(0.27f, 0.28f, 0.3f), 0.4f, 0.25f);
    static Material BinderGrayMat => Mat("BinderGray", new Color(0.36f, 0.37f, 0.39f), 0.25f, 0f);

    static bool HasOffice(string model) { return AssetDatabase.LoadAssetAtPath<GameObject>(OfficeFolder + model + ".fbx") != null; }

    // 사무 소품 하나: 모델이 있으면 모델, 없으면 box로 상자. 원점·방향은 모델 규칙과 같다.
    static GameObject Office(Transform parent, string model, Vector3 pos, Quaternion rot, System.Action<Transform> box)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(OfficeFolder + model + ".fbx");
        GameObject go;
        if (prefab != null) go = PlaceModel(prefab, parent, model, pos, rot, SetGlowMat, OfficeBodyMat);
        else
        {
            go = NewRoot(parent, model, pos, rot);
            box?.Invoke(go.transform);
        }
        go.transform.SetParent(parent, true);
        return go;
    }

    // ---- 상자 대용(모델과 같은 치수) ----
    static void ShelfLowBox(Transform r)
    {
        const float w = 1.8f, h = 0.92f, d = 0.42f, t = 0.03f;
        var m = OfficeBodyMat;
        Cube(r, "옆 1", new Vector3(-w / 2f + t / 2f, h / 2f, d / 2f), new Vector3(t, h, d), m);
        Cube(r, "옆 2", new Vector3(w / 2f - t / 2f, h / 2f, d / 2f), new Vector3(t, h, d), m);
        Cube(r, "위", new Vector3(0f, h - t / 2f, d / 2f), new Vector3(w, t, d), m);
        Cube(r, "아래", new Vector3(0f, 0.025f, d / 2f), new Vector3(w, 0.05f, d), m);
        Cube(r, "가운데 판", new Vector3(0f, 0.465f, d / 2f), new Vector3(w - t * 2f, t, d - 0.02f), m);
        Cube(r, "뒤판", new Vector3(0f, h / 2f, 0.008f), new Vector3(w, h, 0.015f), m);
        Cube(r, "칸막이 1", new Vector3(-0.3f, h / 2f, d / 2f), new Vector3(0.025f, h - t, d - 0.02f), m);
        Cube(r, "칸막이 2", new Vector3(0.3f, h / 2f, d / 2f), new Vector3(0.025f, h - t, d - 0.02f), m);
        int k = 1;
        foreach (float y in new[] { 0.05f, 0.48f })
            foreach (float x in new[] { -0.6f, 0f, 0.6f })
                Anchor(r, "Slot_0" + k++, new Vector3(x, y, d / 2f));
        Anchor(r, "Top", new Vector3(0f, h, d / 2f));
    }

    static void ShelfTallBox(Transform r)
    {
        const float w = 0.92f, h = 2.05f, d = 0.42f, t = 0.03f;
        var m = OfficeBodyMat;
        Cube(r, "옆 1", new Vector3(-w / 2f + t / 2f, h / 2f, d / 2f), new Vector3(t, h, d), m);
        Cube(r, "옆 2", new Vector3(w / 2f - t / 2f, h / 2f, d / 2f), new Vector3(t, h, d), m);
        Cube(r, "뒤판", new Vector3(0f, h / 2f, 0.008f), new Vector3(w, h, 0.015f), m);
        Cube(r, "위", new Vector3(0f, h - t / 2f, d / 2f), new Vector3(w, t, d), m);
        int k = 1;
        foreach (float y in new[] { 0.05f, 0.45f, 0.85f, 1.25f, 1.65f })
        {
            Cube(r, "판", new Vector3(0f, y - t / 2f, d / 2f), new Vector3(w - t * 2f, t, d - 0.02f), m);
            Anchor(r, "Slot_0" + k++, new Vector3(0f, y, d / 2f));
        }
    }

    static void Anchor(Transform parent, string name, Vector3 local)
    {
        var a = new GameObject(name).transform;
        a.SetParent(parent, false);
        a.localPosition = local;
    }

    static void BinderRowBox(Transform r, System.Random rnd)
    {
        for (int i = 0; i < 6; i++)
        {
            bool tilt = i >= 4;
            var b = Cube(r, "바인더", new Vector3(-0.2f + i * 0.072f + (tilt ? 0.03f : 0f), 0.165f, 0f), new Vector3(0.06f, 0.33f, 0.28f), rnd.Next(3) == 0 ? BinderGrayMat : AccentMat);
            if (tilt) { b.transform.localRotation = Quaternion.Euler(0f, 0f, -14f - (i - 4) * 6f); b.transform.localPosition += new Vector3(0.02f, -0.01f, 0f); }
        }
    }

    static void FileBoxBox(Transform r)
    {
        Cube(r, "상자", new Vector3(0f, 0.13f, 0f), new Vector3(0.11f, 0.26f, 0.27f), OfficeBodyMat);
        Cube(r, "종이", new Vector3(0f, 0.2f, 0.02f), new Vector3(0.08f, 0.24f, 0.22f), PaperMat);
    }

    static void PaperPileBox(Transform r, System.Random rnd)
    {
        float y = 0f;
        for (int i = 0; i < 3; i++)
        {
            float hh = 0.025f + (float)rnd.NextDouble() * 0.01f;
            var p = Cube(r, "종이", new Vector3((float)(rnd.NextDouble() - 0.5) * 0.02f, y + hh / 2f, (float)(rnd.NextDouble() - 0.5) * 0.02f), new Vector3(0.3f, hh, 0.21f), PaperMat);
            p.transform.localRotation = Quaternion.Euler(0f, (float)(rnd.NextDouble() - 0.5) * 8f, 0f);
            y += hh;
        }
    }

    // 선반 칸 하나를 채운다(비우기·바인더 줄·파일 상자 두세 개·종이 더미). 칸 안쪽 폭 width.
    static int FillSlot(Transform slot, float width, System.Random rnd)
    {
        int roll = rnd.Next(10);
        float jx = (float)(rnd.NextDouble() - 0.5) * 0.08f;
        Quaternion jr = Quaternion.Euler(0f, (float)(rnd.NextDouble() - 0.5) * 10f, 0f);
        Quaternion baseRot = slot.rotation;
        if (roll <= 1) return 0; // 비운 칸
        if (roll <= 4)
        {
            int n = width > 0.7f ? 1 + rnd.Next(2) : 1;
            int c = 0;
            for (int i = 0; i < n; i++)
            {
                float x = n == 1 ? jx : (i == 0 ? -0.2f : 0.25f) + jx * 0.5f;
                var g = Office(slot, "BinderRow", slot.TransformPoint(new Vector3(x, 0f, 0f)), baseRot * jr, r => BinderRowBox(r, rnd));
                c++;
            }
            return c;
        }
        if (roll <= 7)
        {
            int n = 2 + rnd.Next(2);
            float start = -0.07f * (n - 1) + jx;
            for (int i = 0; i < n; i++)
                Office(slot, "FileBox", slot.TransformPoint(new Vector3(start + i * 0.14f, 0f, 0f)), baseRot * Quaternion.Euler(0f, (float)(rnd.NextDouble() - 0.5) * 8f, 0f), FileBoxBox);
            return n;
        }
        int piles = 1 + rnd.Next(2);
        for (int i = 0; i < piles; i++)
            Office(slot, "PaperPile", slot.TransformPoint(new Vector3(jx, i * 0.09f, 0f)), baseRot * Quaternion.Euler(0f, (float)(rnd.NextDouble() - 0.5) * 14f, 0f), r => PaperPileBox(r, rnd));
        return piles;
    }

    // ---- 묶음 ----
    sealed class OfficeKit
    {
        public string Name;
        public float W, D, H;       // 벽 앞 바닥에서 차지하는 범위(가로, 깊이, 높이)
        public float MountY;        // 벽걸이면 벽면 가운데 높이(0이면 바닥에 선다)
        public System.Func<Transform, Vector3, Quaternion, System.Random, (GameObject go, int items)> Build;
    }

    static (GameObject, int) BuildShelf(Transform parent, Vector3 p, Quaternion q, System.Random rnd, bool tall)
    {
        string model = tall ? "ShelfTall" : "ShelfLow";
        var go = Office(parent, model, p, q, tall ? (System.Action<Transform>)ShelfTallBox : ShelfLowBox);
        go.name = tall ? "선반 한 벌(높은)" : "선반 한 벌(낮은)";
        int items = 0;
        float width = tall ? 0.86f : 0.54f;
        for (int i = 1; i <= (tall ? 5 : 6); i++)
        {
            var slot = FindDeep(go.transform, "Slot_0" + i);
            if (slot != null) items += FillSlot(slot, width, rnd);
        }
        var top = FindDeep(go.transform, "Top");
        if (top != null && rnd.Next(2) == 0)
        {
            Office(top, "PaperPile", top.position, top.rotation * Quaternion.Euler(0f, (float)(rnd.NextDouble() - 0.5) * 20f, 0f), r => PaperPileBox(r, rnd));
            items++;
        }
        return (go, items);
    }

    static (GameObject, int) BuildDeskSet(Transform parent, Vector3 p, Quaternion q, System.Random rnd)
    {
        var root = NewRoot(parent, "책상 한 벌", p, q);
        var t = root.transform;
        var desk = Office(t, "Desk", p, q, r =>
        {
            Cube(r, "상판", new Vector3(0f, 0.725f, 0.35f), new Vector3(1.4f, 0.03f, 0.7f), Mat("DeskTop", new Color(0.12f, 0.16f, 0.28f), 0.4f, 0.2f));
            Cube(r, "다리 1", new Vector3(-0.685f, 0.355f, 0.35f), new Vector3(0.03f, 0.71f, 0.66f), OfficeBodyMat);
            Cube(r, "다리 2", new Vector3(0.685f, 0.355f, 0.35f), new Vector3(0.03f, 0.71f, 0.66f), OfficeBodyMat);
            Cube(r, "가림판", new Vector3(0f, 0.42f, 0.04f), new Vector3(1.34f, 0.44f, 0.02f), OfficeBodyMat);
            Anchor(r, "Top", new Vector3(0f, 0.74f, 0.35f));
        });
        var top = FindDeep(desk.transform, "Top");
        Vector3 tp = top != null ? top.position : p + q * new Vector3(0f, 0.74f, 0.35f);
        float side = rnd.Next(2) == 0 ? -1f : 1f;
        Office(t, "MonitorOff", tp + q * new Vector3(side * 0.25f, 0f, -0.12f), q * Quaternion.Euler(0f, -side * 8f, 0f), r =>
        {
            Cube(r, "받침", new Vector3(0f, 0.01f, 0f), new Vector3(0.22f, 0.02f, 0.16f), OfficeBodyMat);
            Cube(r, "목", new Vector3(0f, 0.1f, -0.02f), new Vector3(0.04f, 0.18f, 0.03f), OfficeBodyMat);
            Cube(r, "화면", new Vector3(0f, 0.27f, 0f), new Vector3(0.56f, 0.3f, 0.03f), DarkMat);
        });
        Office(t, "Keyboard", tp + q * new Vector3(side * 0.22f, 0f, 0.12f), q * Quaternion.Euler(0f, (float)(rnd.NextDouble() - 0.5) * 10f, 0f), r =>
            Cube(r, "판", new Vector3(0f, 0.015f, 0f), new Vector3(0.44f, 0.03f, 0.14f), DarkMat));
        Office(t, "PaperPile", tp + q * new Vector3(-side * 0.4f, 0f, 0.02f), q * Quaternion.Euler(0f, (float)(rnd.NextDouble() - 0.5) * 30f, 0f), r => PaperPileBox(r, rnd));
        float yaw = (15f + (float)rnd.NextDouble() * 25f) * (rnd.Next(2) == 0 ? -1f : 1f);
        Office(t, "Chair", p + q * new Vector3(side * 0.2f, 0f, 0.95f), q * Quaternion.Euler(0f, 180f + yaw, 0f), r =>
        {
            Cube(r, "다리", new Vector3(0f, 0.22f, 0f), new Vector3(0.06f, 0.44f, 0.06f), DarkMat);
            Cube(r, "발", new Vector3(0f, 0.03f, 0f), new Vector3(0.6f, 0.04f, 0.6f), DarkMat);
            Cube(r, "좌판", new Vector3(0f, 0.47f, 0f), new Vector3(0.5f, 0.07f, 0.48f), DarkMat);
            Cube(r, "등판", new Vector3(0f, 0.74f, -0.22f), new Vector3(0.46f, 0.46f, 0.05f), DarkMat);
        });
        Office(t, "Bin", p + q * new Vector3(-side * 0.88f, 0f, 0.22f), q, BinBox);
        return (root, 6);
    }

    static void BinBox(Transform r)
    {
        Cyl(r, "통", new Vector3(0f, 0.19f, 0f), new Vector3(0.3f, 0.38f, 0.3f), DarkMat);
    }

    static readonly OfficeKit KitShelfLow = new OfficeKit { Name = "낮은 선반", W = 1.8f, D = 0.42f, H = 1.0f, Build = (p, at, q, rnd) => BuildShelf(p, at, q, rnd, false) };
    static readonly OfficeKit KitShelfTall = new OfficeKit { Name = "높은 선반", W = 0.92f, D = 0.42f, H = 2.05f, Build = (p, at, q, rnd) => BuildShelf(p, at, q, rnd, true) };
    static readonly OfficeKit KitDeskSet = new OfficeKit { Name = "책상 한 벌", W = 1.9f, D = 1.3f, H = 1.2f, Build = BuildDeskSet };
    static readonly OfficeKit KitLocker = new OfficeKit
    {
        Name = "사물함", W = 0.9f, D = 0.48f, H = 1.9f,
        Build = (p, at, q, rnd) => (Office(p, "Locker", at, q, r =>
        {
            Cube(r, "몸", new Vector3(0f, 0.95f, 0.24f), new Vector3(0.9f, 1.9f, 0.48f), OfficeBodyMat);
            Cube(r, "문선", new Vector3(0f, 0.95f, 0.483f), new Vector3(0.01f, 1.8f, 0.006f), DarkMat);
            for (int k = 0; k < 4; k++)
            {
                Cube(r, "슬릿", new Vector3(-0.22f, 1.6f + k * 0.04f, 0.483f), new Vector3(0.25f, 0.012f, 0.006f), DarkMat);
                Cube(r, "슬릿", new Vector3(0.22f, 1.6f + k * 0.04f, 0.483f), new Vector3(0.25f, 0.012f, 0.006f), DarkMat);
            }
            Cube(r, "손잡이 1", new Vector3(-0.05f, 1.0f, 0.49f), new Vector3(0.015f, 0.12f, 0.015f), TrimMat);
            Cube(r, "손잡이 2", new Vector3(0.05f, 1.0f, 0.49f), new Vector3(0.015f, 0.12f, 0.015f), TrimMat);
        }), 1)
    };
    static readonly OfficeKit KitCart = new OfficeKit
    {
        Name = "손수레", W = 0.8f, D = 0.5f, H = 0.9f,
        Build = (p, at, q, rnd) => (Office(p, "Cart", at + q * new Vector3(0f, 0f, 0.27f), q * Quaternion.Euler(0f, (float)(rnd.NextDouble() - 0.5) * 16f, 0f), r =>
        {
            Cube(r, "아래 판", new Vector3(0f, 0.15f, 0f), new Vector3(0.8f, 0.03f, 0.5f), OfficeBodyMat);
            Cube(r, "위 판", new Vector3(0f, 0.8f, 0f), new Vector3(0.8f, 0.03f, 0.5f), OfficeBodyMat);
            foreach (float x in new[] { -0.38f, 0.38f }) foreach (float z in new[] { -0.23f, 0.23f })
                Cube(r, "기둥", new Vector3(x, 0.45f, z), new Vector3(0.025f, 0.8f, 0.025f), TrimMat);
            Cube(r, "상자", new Vector3(0.05f, 0.32f, 0f), new Vector3(0.45f, 0.3f, 0.36f), Mat("Cardboard", new Color(0.42f, 0.34f, 0.24f), 0.1f));
        }), 2)
    };
    static readonly OfficeKit KitBinOnly = new OfficeKit { Name = "휴지통", W = 0.34f, D = 0.34f, H = 0.4f, Build = (p, at, q, rnd) => (Office(p, "Bin", at + q * new Vector3(0f, 0f, 0.17f), q, BinBox), 1) };
    static readonly OfficeKit KitIntercom = new OfficeKit
    {
        Name = "인터폰", W = 0.24f, D = 0.07f, H = 0.36f, MountY = 1.45f,
        Build = (p, at, q, rnd) => (Office(p, "Intercom", at, q, r =>
        {
            Cube(r, "몸", new Vector3(0f, 0f, 0.035f), new Vector3(0.24f, 0.36f, 0.07f), OfficeBodyMat);
            Cube(r, "화면", new Vector3(0f, 0.07f, 0.071f), new Vector3(0.16f, 0.1f, 0.004f), ScreenMat);
            Cube(r, "표시등", new Vector3(0.08f, -0.12f, 0.071f), new Vector3(0.015f, 0.015f, 0.004f), SetGlowMat);
            for (int k = 0; k < 3; k++) Cube(r, "버튼", new Vector3(-0.06f + k * 0.05f, -0.06f, 0.072f), new Vector3(0.03f, 0.03f, 0.006f), TrimMat);
        }), 1)
    };
    static readonly OfficeKit KitNotice = new OfficeKit
    {
        Name = "게시판", W = 1.2f, D = 0.04f, H = 0.8f, MountY = 1.55f,
        Build = (p, at, q, rnd) =>
        {
            var go = Office(p, "NoticeBoard", at, q, r =>
            {
                Cube(r, "판", new Vector3(0f, 0f, 0.015f), new Vector3(1.2f, 0.8f, 0.03f), BinderGrayMat);
                Cube(r, "테", new Vector3(0f, 0.39f, 0.03f), new Vector3(1.2f, 0.02f, 0.02f), TrimMat);
                for (int k = 0; k < 6; k++)
                {
                    var s = Cube(r, "종이", new Vector3(-0.42f + (k % 3) * 0.42f + (float)(rnd.NextDouble() - 0.5) * 0.08f, k < 3 ? 0.17f : -0.17f, 0.032f), new Vector3(0.21f, 0.28f, 0.003f), PaperMat);
                    s.transform.localRotation = Quaternion.Euler(0f, 0f, (float)(rnd.NextDouble() - 0.5) * 8f);
                }
            });
            return (go, 6);
        }
    };

    struct WallRun { public Vector3 Start, End, Front; public string Name; }

    // 묶음 하나를 벽들 중 빈 자리에 놓는다(앞 벽부터, 각 벽은 Start 쪽부터 0.25m씩).
    // 이미 차지한 자리(occupied), 시선(sight), (checkColliders면) 콜라이더와 겹치면 다음 자리. 놓으면 occupied에 더한다.
    static int PlaceOffice(Transform parent, OfficeKit kit, WallRun[] walls, List<Bounds> occupied, Sight sight, bool checkColliders, System.Random rnd, SetLog log, string room)
    {
        string label = room + " " + kit.Name;
        foreach (var wall in walls)
        {
            Vector3 run = wall.End - wall.Start;
            run.y = 0f;
            float len = run.magnitude;
            if (len < kit.W + 0.1f) continue;
            Vector3 dir = run / len;
            Quaternion q = Quaternion.LookRotation(wall.Front, Vector3.up);
            for (float s = kit.W / 2f + 0.05f; s <= len - kit.W / 2f - 0.05f; s += 0.25f)
            {
                Vector3 p = wall.Start + dir * s;
                p = Ground(p + wall.Front * 0.25f + Vector3.up * 0.3f) - wall.Front * 0.25f;
                float y0 = kit.MountY > 0f ? kit.MountY - kit.H / 2f : 0f;
                Vector3 c = p + wall.Front * (kit.D / 2f) + Vector3.up * (y0 + kit.H / 2f);
                Vector3 size = new Vector3(Mathf.Abs(dir.x) * kit.W + Mathf.Abs(wall.Front.x) * kit.D, kit.H, Mathf.Abs(dir.z) * kit.W + Mathf.Abs(wall.Front.z) * kit.D);
                var fb = new Bounds(c, size);
                bool bad = false;
                var test = Shrink(fb, 0.03f);
                foreach (var o in occupied) if (o.Intersects(test)) { bad = true; break; }
                if (!bad && sight != null && sight.BlocksBounds(fb)) bad = true;
                if (!bad && checkColliders && Physics.CheckBox(c + wall.Front * 0.05f, Vector3.Max(size / 2f - Vector3.one * 0.07f, Vector3.one * 0.02f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) bad = true;
                if (bad) continue;
                Vector3 at = kit.MountY > 0f ? p + Vector3.up * kit.MountY : p;
                var (go, items) = kit.Build(parent, at, q, rnd);
                if (go != null) go.name = label;
                occupied.Add(fb);
                log.Note(go, label + " (" + wall.Name + ", 소품 " + items + ")", p);
                return go != null ? items : 0;
            }
        }
        log.Note(null, label, walls.Length > 0 ? walls[0].Start : Vector3.zero, "빈 벽 자리 없음");
        return -1;
    }

    static Bounds Shrink(Bounds b, float m)
    {
        var e = Vector3.Max(b.extents - Vector3.one * m, Vector3.one * 0.01f);
        return new Bounds(b.center, e * 2f);
    }

    // 우리 세트(root 아래)와 팀원 렌더러 중 작은 것(벽·바닥처럼 2.5m 넘는 것, 하늘처럼 12m 넘는 것은 뺀다)의 바운드.
    static List<Bounds> Occupied(Transform ours, Transform excludeTeam)
    {
        var list = new List<Bounds>();
        if (ours != null)
            foreach (var r in ours.GetComponentsInChildren<Renderer>(false))
            {
                var b = r.bounds;
                if (Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) > 6f) continue; // 승강장 바닥처럼 긴 판
                list.Add(b);
            }
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (var go in scene.GetRootGameObjects())
            foreach (var r in go.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled || (excludeTeam != null && r.transform.IsChildOf(excludeTeam))) continue;
                var b = r.bounds;
                float m = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (m > 2.5f || m < 0.01f) continue;
                list.Add(b);
            }
        return list;
    }

    // 방 하나를 채운다: 먼저 정해진 묶음을 각자 선호 벽에, 이어서 각 벽에 남은 빈자리가 2m를 넘지 않게 채움 묶음을 번갈아 더 놓는다.
    static int DressRoom(Transform parent, (OfficeKit kit, WallRun[] walls)[] plan, WallRun[] fillWalls, List<Bounds> occupied, Sight sight, bool checkColliders, int seed, SetLog log, string room)
    {
        var rnd = new System.Random(seed);
        int items = 0;
        foreach (var (kit, walls) in plan)
        {
            int n = PlaceOffice(parent, kit, walls, occupied, sight, checkColliders, rnd, log, room);
            if (n > 0) items += n;
        }
        var fillers = new[] { KitShelfLow, KitLocker, KitShelfTall, KitCart, KitShelfLow, KitBinOnly };
        if (fillWalls != null)
            foreach (var wall in fillWalls)
                for (int i = 0, fails = 0; i < 8 && fails < fillers.Length; i++)
                {
                    int n = PlaceOffice(parent, fillers[(i + fails) % fillers.Length], new[] { wall }, occupied, sight, checkColliders, rnd, new SetLog(), room);
                    if (n < 0) { fails++; i--; continue; }
                    items += n;
                    log.Note(parent.gameObject, room + " 채움(" + wall.Name + ")", wall.Start);
                }
        return items;
    }

    // 창구 안쪽(과제 시점 화면 가장자리에 걸리는 양옆 벽)을 선반·사물함·인터폰·게시판·휴지통으로 채운다.
    // viewerPoint는 과제 시점 눈, windowPoint는 창 가운데. 양옆 벽은 레이로 찾고, 팀원 소품이 이미 있는 자리는 뺀다.
    const float CounterHFov = 100f;

    public static GameObject DressCounter(Transform parent, Vector3 viewerPoint, Vector3 windowPoint)
    {
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "DressCounter");
            Vector3 view = Flat(windowPoint - viewerPoint, "DressCounter");
            Vector3 lat = Vector3.Cross(Vector3.up, view);
            Physics.SyncTransforms();
            Vector3 floor = Ground(viewerPoint);
            Vector3 probe = floor + Vector3.up * 1.2f;
            float toWin = Mathf.Max(0.6f, Vector3.Dot(windowPoint - floor, view));
            float wl = WallDistance(probe, lat, 1.8f, "창구 옆(+)", parent);
            float wr = WallDistance(probe, -lat, 1.8f, "창구 옆(-)", parent);
            float wb = WallDistance(probe, -view, 2f, "창구 뒤", parent);
            root = NewRoot(parent, "창구 안쪽 소품", floor, Quaternion.LookRotation(view, Vector3.up));
            var log = new SetLog();
            log.Text.AppendLine(Tag + "DressCounter: 옆 +" + wl.ToString("F2") + " / -" + wr.ToString("F2") + ", 뒤 " + wb.ToString("F2") + ", 창까지 " + toWin.ToString("F2"));
            float a0 = -wb + 0.15f, a1 = toWin - 0.3f;
            var left = new WallRun { Name = "창구 왼벽", Start = floor + lat * (wl - 0.02f) + view * a1, End = floor + lat * (wl - 0.02f) + view * a0, Front = -lat };
            var right = new WallRun { Name = "창구 오른벽", Start = floor - lat * (wr - 0.02f) + view * a1, End = floor - lat * (wr - 0.02f) + view * a0, Front = lat };
            var occupied = Occupied(root.transform, parent);
            // 과제 시점 시야 뿔(가로 100도, 세로 70도 + 창을 올려다보는 각의 두 배) 안, 창 평면보다 가까운 곳에는 놓지 않는다.
            // 시점이 창구로 다가선 자리일 수 있으니 1.2m 다가간 점에서도 같은 뿔을 건다. 그래서 플레이어 양옆 뒤쪽 벽에만 놓인다.
            var cone = new Sight();
            float eyeToWin = Vector3.Dot(windowPoint - viewerPoint, view);
            float pitch = Mathf.Atan2(Mathf.Abs(windowPoint.y - viewerPoint.y), Mathf.Max(0.3f, eyeToWin)) * Mathf.Rad2Deg;
            float vFov = Mathf.Min(120f, 70f + pitch * 2f);
            cone.AddCone(viewerPoint, view, CounterHFov, vFov, eyeToWin);
            float step = Mathf.Min(1.2f, eyeToWin - 0.3f);
            if (step > 0.05f) cone.AddCone(viewerPoint + view * step, view, CounterHFov, vFov, eyeToWin - step);
            int seed = 1000 + Mathf.RoundToInt(floor.z * 10f);
            int items = DressRoom(root.transform, new[]
            {
                (KitShelfTall, new[] { left, right }),
                (KitShelfLow, new[] { right, left }),
                (KitIntercom, new[] { left, right }),
                (KitNotice, new[] { right, left }),
                (KitBinOnly, new[] { right, left }),
            }, null, occupied, cone, false, seed, log, "창구");
            if (items <= 0) log.Text.AppendLine("  이 창구는 건너뜀: 시야 뿔 밖에 빈 벽 자리가 없음");
            log.Text.Append("  생활 소품 " + items + "개, 놓음 " + log.Placed + ", 뺌 " + log.Blocked);
            Debug.Log(log.Text.ToString());
            return root;
        }
        catch (System.Exception e) { Fail("DressCounter", e, root); return null; }
    }

    // ================= 창 너머 방: 기계실(11번), 기록 보관소(14번) =================
    // 둘 다 방 범위(Bounds)를 받는다. 좌표: O = 창에서 방 안쪽 0.6m 바닥, d = 방 안쪽(into), x = 옆(lat = up × into), dWin = 창 쪽 벽 면.

    sealed class RoomFrame
    {
        public Vector3 O, Into, Lat;
        public float DWin, Far, Left, Right, H;
        public Vector3 P(float d, float x, float y) { return O + Into * d + Lat * x + Vector3.up * y; }
    }

    static RoomFrame Frame(Vector3 windowPoint, Vector3 intoRoom, Bounds rb, string who)
    {
        var F = new RoomFrame();
        F.Into = Flat(intoRoom, who);
        F.Lat = Vector3.Cross(Vector3.up, F.Into);
        Physics.SyncTransforms();
        Vector3 inside = windowPoint + F.Into * 0.6f;
        F.O = Ground(new Vector3(inside.x, windowPoint.y, inside.z));
        if (Mathf.Abs(F.O.y - rb.min.y) > 0.3f) F.O.y = rb.min.y;
        Vector3 dc = rb.center - F.O;
        F.Far = Vector3.Dot(dc, F.Into) + Ext(rb, F.Into);
        float nr = Vector3.Dot(dc, F.Into) - Ext(rb, F.Into);
        F.DWin = nr > -1.5f && nr < 0.5f ? nr : -0.6f;
        F.Left = Vector3.Dot(dc, F.Lat) + Ext(rb, F.Lat);
        F.Right = -Vector3.Dot(dc, F.Lat) + Ext(rb, F.Lat);
        F.H = rb.max.y - F.O.y;
        return F;
    }

    const string MechFolder = "Assets/Models/Mech/";
    static Material MechBodyMat => Mat("MechBody", new Color(0.34f, 0.35f, 0.36f), 0.45f, 0.45f);
    static Material TankMat => Mat("Tank", new Color(0.4f, 0.415f, 0.41f), 0.5f, 0.55f);
    static Material PipeMat => Mat("Pipe", new Color(0.44f, 0.45f, 0.44f), 0.5f, 0.6f);
    static Material MechPanelMat => Mat("MechAislePanel", CoolWhite, 0.3f, 0f, 1.6f);

    // 기계실 모델 하나(Assets/Models/Mech/<model>.fbx). 없으면 box로 같은 치수의 상자.
    static GameObject Mech(Transform parent, string model, string name, Vector3 pos, Quaternion rot, System.Action<Transform> box, Material body = null)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MechFolder + model + ".fbx");
        GameObject go;
        if (prefab != null)
        {
            go = PlaceModel(prefab, parent, name, pos, rot, AmberGlowMat, body ?? MechBodyMat);
            go.transform.SetParent(parent, true);
        }
        else
        {
            go = NewRoot(parent, name, pos, rot);
            box?.Invoke(go.transform);
        }
        return go;
    }

    // 곧은 배관을 start에서 dir로 len만큼(2m 조각, 마지막 조각은 길이 방향으로 줄인다)
    static int PipeRun(Transform t, Vector3 start, Vector3 dir, float len)
    {
        int n = 0;
        if (len < 0.08f) return 0;
        dir.Normalize();
        Quaternion q = Quaternion.LookRotation(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.forward : Vector3.up);
        for (float s = 0f; s < len - 0.04f; s += 2f)
        {
            float seg = Mathf.Min(2f, len - s);
            var go = Mech(t, "PipeStraight", "배관", start + dir * s, q, r =>
            {
                Cube(r, "관", new Vector3(0f, 0f, 1f), new Vector3(0.22f, 0.22f, 2f), PipeMat);
                Cube(r, "플랜지 1", new Vector3(0f, 0f, 0.02f), new Vector3(0.3f, 0.3f, 0.04f), MechBodyMat);
                Cube(r, "플랜지 2", new Vector3(0f, 0f, 1.98f), new Vector3(0.3f, 0.3f, 0.04f), MechBodyMat);
            }, PipeMat);
            if (seg < 1.999f) { var s3 = go.transform.localScale; s3.z *= seg / 2f; go.transform.localScale = s3; }
            n++;
        }
        return n;
    }

    // 꺾이는 관: at은 들어오는 단면 가운데, inDir로 들어와 outDir로 나간다(반지름 0.3). 나가는 단면 가운데를 돌려준다.
    static Vector3 Elbow(Transform t, Vector3 at, Vector3 inDir, Vector3 outDir)
    {
        Quaternion q = Quaternion.LookRotation(inDir, Vector3.Cross(inDir, outDir));
        Mech(t, "PipeElbow", "꺾인 관", at, q, r =>
        {
            Cube(r, "들어옴", new Vector3(0f, 0f, 0.155f), new Vector3(0.22f, 0.22f, 0.41f), PipeMat);
            Cube(r, "나감", new Vector3(0.155f, 0f, 0.3f), new Vector3(0.41f, 0.22f, 0.22f), PipeMat);
        }, PipeMat);
        return at + inDir.normalized * 0.3f + outDir.normalized * 0.3f;
    }

    static void Valve(Transform t, Vector3 onAxis, Vector3 pipeDir)
    {
        Mech(t, "ValveWheel", "밸브", onAxis, Quaternion.LookRotation(pipeDir, Vector3.up), r =>
        {
            Cube(r, "몸", new Vector3(0f, 0f, 0f), new Vector3(0.26f, 0.26f, 0.3f), MechBodyMat);
            Cube(r, "대", new Vector3(0f, 0.2f, 0f), new Vector3(0.04f, 0.16f, 0.04f), MechBodyMat);
            Cube(r, "손바퀴", new Vector3(0f, 0.3f, 0f), new Vector3(0.4f, 0.03f, 0.4f), WarnMat);
        });
    }

    // 11번 창 너머: 기계실(냉각·펌프 설비). 창 정면 통로(폭 1.4m), 양옆 탱크 줄(3~4개씩), 벽 따라 배관 머리관과 탱크 가지관·밸브,
    // 통로 끝 펌프 둘(머리관이 꺾여 내려와 닿는다), 한쪽 앞 공간에 계단 달린 발판과 그 위 제어반, 벽 따라 가스통 거치대·드럼 무리,
    // 천장 덕트 두 줄, 바닥 배수구와 노란 안전선. 빛은 호박빛 주조 + 통로 차가운 흰빛 한 줄 + 붉은 경광등 하나.
    public static GameObject MechRoom(Transform parent, Vector3 windowPoint, Vector3 intoRoom, Bounds room)
    {
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "MechRoom");
            var F = Frame(windowPoint, intoRoom, room, "MechRoom");
            System.Func<float, float, float, Vector3> P = F.P;
            Vector3 into = F.Into, lat = F.Lat;
            float dWin = F.DWin, far = F.Far, H = F.H;
            if (H < 2.4f || far - dWin < 5f) { Debug.LogWarning(Tag + "MechRoom: 방이 작아(깊이 " + (far - dWin).ToString("F2") + ", 높이 " + H.ToString("F2") + ") 만들지 않습니다."); return null; }
            root = NewRoot(parent, "기계실 세트", F.O, Quaternion.LookRotation(-into, Vector3.up));
            var t = root.transform;
            var log = new SetLog();
            Quaternion qIn = Quaternion.LookRotation(into, Vector3.up), qOut = Quaternion.LookRotation(-into, Vector3.up);
            const float aisleHalf = 0.7f;
            int tanks = 0, pipes = 0, valves = 0, wallItems = 0;
            float pipeY = Mathf.Clamp(H - 1.0f, 1.9f, 2.3f);
            var tankD = new Dictionary<float, List<float>>();

            foreach (float sgn in new[] { 1f, -1f })
            {
                float half = sgn > 0f ? F.Left : F.Right;
                bool platformSide = sgn > 0f;
                // 탱크 줄
                float tankX = Mathf.Min(aisleHalf + 0.3f + 0.75f, half - 0.95f);
                var ds = new List<float>();
                tankD[sgn] = ds;
                if (tankX >= aisleHalf + 0.8f)
                    for (float d = dWin + (platformSide ? 3.5f : 2.4f); d <= far - 2.6f && ds.Count < 4; d += 2.4f)
                    {
                        Vector3 c = P(d, sgn * tankX, 0f);
                        Mech(t, "Tank", "탱크", c, Quaternion.LookRotation(-lat * sgn, Vector3.up), r =>
                        {
                            Cyl(r, "몸", new Vector3(0f, 1.45f, 0f), new Vector3(1.5f, 2.1f, 1.5f), TankMat);
                            Cyl(r, "돔", new Vector3(0f, 2.55f, 0f), new Vector3(1.2f, 0.1f, 1.2f), TankMat);
                            foreach (float lx in new[] { -0.5f, 0.5f }) foreach (float lz in new[] { -0.5f, 0.5f })
                                Cube(r, "다리", new Vector3(lx, 0.2f, lz), new Vector3(0.08f, 0.4f, 0.08f), MechBodyMat);
                            Cube(r, "게이지", new Vector3(0.45f, 1.4f, 0.6f), new Vector3(0.06f, 1.2f, 0.06f), GlassMat);
                            Cube(r, "띠", new Vector3(0f, 1.0f, 0f), new Vector3(1.53f, 0.08f, 1.53f), WarnMat);
                        }, TankMat);
                        ds.Add(d);
                        tanks++;
                    }

                // 벽 따라 머리관: 창 쪽 끝은 꺾여 바닥으로, 먼 쪽 끝은 가운데로 꺾여 펌프 위로 내려간다
                float xh = sgn * (half - 0.3f);
                float dS = dWin + 0.7f, dE = far - 1.1f;
                pipes += PipeRun(t, P(dS, xh, pipeY), into, dE - dS);
                Vector3 down = Elbow(t, P(dS, xh, pipeY), -into, Vector3.down);
                pipes += PipeRun(t, down, Vector3.down, down.y - F.O.y);
                Vector3 toC = Elbow(t, P(dE, xh, pipeY), into, -lat * sgn);
                float xEnd = 1.1f;
                float lateralLen = Mathf.Abs(Vector3.Dot(toC - F.O, lat)) - xEnd;
                if (lateralLen > 0.2f)
                {
                    pipes += PipeRun(t, toC, -lat * sgn, lateralLen);
                    Vector3 drop = Elbow(t, toC - lat * sgn * lateralLen, -lat * sgn, Vector3.down);
                    pipes += PipeRun(t, drop, Vector3.down, Mathf.Max(0f, drop.y - (F.O.y + 1.0f)));
                }
                // 탱크 → 머리관 가지관(하나 건너 밸브), 머리관 위 밸브
                for (int i = 0; i < ds.Count; i++)
                {
                    float x0 = tankX + 0.72f, x1 = half - 0.3f - 0.11f;
                    if (x1 - x0 > 0.1f)
                    {
                        pipes += PipeRun(t, P(ds[i], sgn * x0, pipeY), lat * sgn, x1 - x0);
                        if (i % 2 == 0) { Valve(t, P(ds[i], sgn * (x0 + x1) / 2f, pipeY), lat * sgn); valves++; }
                    }
                    if (ds[i] + 1.2f < dE) { Valve(t, P(ds[i] + 1.2f, xh, pipeY), into); valves++; }
                }

                // 벽 따라 가스통 거치대와 드럼 무리(머리관 아래)
                int k = 0;
                for (float d = dWin + 0.9f; d <= far - 1.6f; d += 1.35f, k++)
                {
                    if (platformSide && d < dWin + 2.75f) continue;     // 발판 자리
                    if (!platformSide && d < dWin + 1.4f) continue;     // 사물함 자리
                    Quaternion q = Quaternion.LookRotation(-lat * sgn, Vector3.up);
                    if (k % 2 == 0)
                    {
                        Vector3 at = P(d, sgn * (half - 0.02f), 0f);
                        if (half - 0.5f < tankX + 0.78f) continue;
                        Mech(t, "GasRack", "가스통 거치대", at, q, r =>
                        {
                            Cube(r, "틀", new Vector3(0f, 0.8f, 0.05f), new Vector3(1.0f, 1.6f, 0.06f), MechBodyMat);
                            for (int g = 0; g < 4; g++) Cyl(r, "가스통", new Vector3(-0.36f + g * 0.24f, 0.7f, 0.24f), new Vector3(0.22f, 1.4f, 0.22f), g % 2 == 0 ? WarnMat : MechBodyMat);
                            Cube(r, "사슬", new Vector3(0f, 1.1f, 0.36f), new Vector3(0.96f, 0.03f, 0.02f), DarkMat);
                        });
                    }
                    else
                    {
                        for (int g = 0; g < 3; g++)
                        {
                            Vector3 at = P(d + (g - 1) * 0.36f, sgn * (half - 0.36f - (g == 1 ? 0.22f : 0f)), 0f);
                            if (Vector3.Dot(at - F.O, lat) * sgn - 0.3f < tankX + 0.78f) continue;
                            Mech(t, "Drum", "드럼", at, Quaternion.Euler(0f, g * 37f, 0f), r =>
                                Cyl(r, "통", new Vector3(0f, 0.44f, 0f), new Vector3(0.58f, 0.88f, 0.58f), g == 2 ? WarnMat : MechBodyMat));
                        }
                    }
                    wallItems++;
                }
                // 바닥 안전선(통로 가장자리)
                FloorBox(t, P(dWin + 0.3f, sgn * aisleHalf, 0f), P(far - 1.45f, sgn * aisleHalf, 0f), 0.07f, 0.004f, WarnMat, "안전선");
            }

            // 통로 끝 펌프 둘
            foreach (float sgn in new[] { 1f, -1f })
                Mech(t, "PumpSkid", "펌프", P(far - 0.9f, sgn * 0.8f, 0f), qOut, r =>
                {
                    Cube(r, "받침", new Vector3(0f, 0.08f, 0f), new Vector3(1.4f, 0.16f, 0.8f), DarkMat);
                    Cyl(r, "모터", new Vector3(-0.3f, 0.5f, 0f), new Vector3(0.5f, 0.6f, 0.5f), MechBodyMat);
                    Cube(r, "펌프", new Vector3(0.35f, 0.55f, 0f), new Vector3(0.5f, 0.6f, 0.55f), TankMat);
                    Cube(r, "압력계", new Vector3(0.35f, 0.92f, 0.28f), new Vector3(0.14f, 0.14f, 0.03f), GlassMat);
                });
            // 한쪽 앞 공간: 계단 달린 발판과 그 위 제어반
            {
                float half = F.Left;
                Vector3 pc = P(dWin + 1.55f, half - 0.62f, 0f);
                Quaternion q = Quaternion.LookRotation(-lat, Vector3.up);
                Mech(t, "Platform", "발판", pc, q, r =>
                {
                    Cube(r, "격자", new Vector3(0f, 0.88f, 0f), new Vector3(2.0f, 0.04f, 1.2f), GrateMat);
                    foreach (float lx in new[] { -0.95f, 0.95f }) foreach (float lz in new[] { -0.55f, 0.55f })
                        Cube(r, "기둥", new Vector3(lx, 0.43f, lz), new Vector3(0.06f, 0.86f, 0.06f), MechBodyMat);
                    Cube(r, "난간", new Vector3(0f, 1.9f, 0.58f), new Vector3(2.0f, 0.04f, 0.04f), WarnMat);
                    for (int s = 0; s < 3; s++) Cube(r, "계단", new Vector3(-1.15f, 0.15f + s * 0.25f, 0.3f - s * 0.25f), new Vector3(0.5f, 0.04f, 0.3f), GrateMat);
                });
                Mech(t, "ControlPanel", "제어반", P(dWin + 1.55f, half - 0.02f, 0.9f), q, r =>
                {
                    Cube(r, "몸", new Vector3(0f, 0.9f, 0.175f), new Vector3(0.8f, 1.8f, 0.35f), MechBodyMat);
                    for (int g = 0; g < 3; g++) Cube(r, "계기", new Vector3(-0.22f + g * 0.22f, 1.45f, 0.353f), new Vector3(0.16f, 0.16f, 0.006f), GlassMat);
                    for (int g = 0; g < 5; g++) Cube(r, "표시등", new Vector3(-0.28f + g * 0.14f, 1.2f, 0.353f), new Vector3(0.04f, 0.04f, 0.006f), g == 4 ? RedGlowMat : AmberGlowMat);
                });
            }
            // 천장 덕트 두 줄(깊이 방향)
            int ducts = 0;
            foreach (float x in new[] { -1.4f, 1.4f })
                for (float d = dWin + 0.5f; d + 2.4f <= far - 0.3f; d += 2.4f)
                {
                    Mech(t, "DuctRun", "덕트", P(d + 1.2f, x, H), qIn, r =>
                    {
                        Cube(r, "관", new Vector3(0f, -0.2f, 0f), new Vector3(0.6f, 0.4f, 2.4f), MechBodyMat);
                        Cube(r, "이음", new Vector3(0f, -0.2f, 1.18f), new Vector3(0.64f, 0.44f, 0.04f), DarkMat);
                    });
                    ducts++;
                }
            // 바닥 배수구(통로 가운데)
            for (float d = dWin + 1.4f; d < far - 2.2f; d += 3.0f)
                Mech(t, "FloorDrain", "배수구", P(d, 0f, 0f), qIn, r =>
                {
                    Cube(r, "틀", new Vector3(0f, 0.008f, 0f), new Vector3(0.6f, 0.016f, 1.2f), DarkMat);
                    Cube(r, "격자", new Vector3(0f, 0.018f, 0f), new Vector3(0.5f, 0.006f, 1.1f), GrateMat);
                });

            // 빛: 탱크 줄 위 호박빛 스팟, 벽 쪽 낮은 호박빛, 통로 차가운 흰빛 한 줄(발광 판 + 스팟 둘), 붉은 경광등 하나
            int lights = 0;
            foreach (float sgn in new[] { 1f, -1f })
            {
                var ds = tankD[sgn];
                for (int i = 0; i < ds.Count; i += 2)
                {
                    var l = new GameObject("호박빛").AddComponent<Light>();
                    l.transform.SetParent(t, false);
                    l.transform.SetPositionAndRotation(P(ds[i] + (i + 1 < ds.Count ? 1.2f : 0f), sgn * 1.75f, H - 0.3f), Quaternion.LookRotation(Vector3.down, into));
                    l.type = LightType.Spot; l.spotAngle = 80f; l.range = H + 1.5f; l.intensity = 2.4f; l.color = Amber; l.shadows = LightShadows.None;
                    lights++;
                }
                AddPointLightWorld(t, "벽 호박빛", P((dWin + far) / 2f, sgn * ((sgn > 0 ? F.Left : F.Right) - 0.8f), 1.2f), 4.5f, 1.0f, Amber);
                lights++;
            }
            for (float d = dWin + 1.0f; d < far - 1.5f; d += 2.4f)
            {
                var panel = Cube(t, "통로 조명기", Vector3.zero, new Vector3(0.2f, 0.04f, 1.2f), MechPanelMat);
                panel.transform.SetPositionAndRotation(P(d + 0.6f, 0f, H - 0.05f), qIn);
            }
            foreach (float f in new[] { 0.3f, 0.7f })
            {
                var l = new GameObject("통로 흰빛").AddComponent<Light>();
                l.transform.SetParent(t, false);
                l.transform.SetPositionAndRotation(P(Mathf.Lerp(dWin, far, f), 0f, H - 0.15f), Quaternion.LookRotation(Vector3.down, into));
                l.type = LightType.Spot; l.spotAngle = 70f; l.range = H + 1f; l.intensity = 1.3f; l.color = CoolWhite; l.shadows = LightShadows.None;
                lights++;
            }
            {
                Vector3 bp = P(far - 0.02f, 0f, Mathf.Min(H - 0.4f, 2.5f));
                var beacon = NewRoot(t, "경광등", bp, qOut);
                Cube(beacon.transform, "받침", new Vector3(0f, 0f, 0.04f), new Vector3(0.16f, 0.16f, 0.08f), MechBodyMat);
                Cyl(beacon.transform, "등", new Vector3(0f, 0.1f, 0.1f), new Vector3(0.12f, 0.08f, 0.12f), RedGlowMat);
                AddPointLightWorld(t, "경광등 빛", bp + into * -0.3f, 2.5f, 0.7f, WarnRed);
                lights++;
            }

            // 생활 소품: 창 옆 한쪽(발판 반대쪽)에 작업 책상 한 벌, 옆벽에 사물함, 뒷벽 구석에 손수레
            int items;
            {
                float m = 0.03f;
                var winR = new WallRun { Name = "창 옆(-)", Start = P(dWin + m, -F.Right + 0.1f, 0f), End = P(dWin + m, -(aisleHalf + 0.25f), 0f), Front = into };
                var sideR = new WallRun { Name = "옆벽(-) 앞", Start = P(dWin + 0.1f, -F.Right + m, 0f), End = P(dWin + 2.0f, -F.Right + m, 0f), Front = lat };
                var backL = new WallRun { Name = "뒷벽(+)", Start = P(far - m, F.Left - 0.1f, 0f), End = P(far - m, 1.55f, 0f), Front = -into };
                var backR = new WallRun { Name = "뒷벽(-)", Start = P(far - m, -F.Right + 0.1f, 0f), End = P(far - m, -1.55f, 0f), Front = -into };
                var occupied = Occupied(t, parent);
                var aisleSight = new Sight();
                Vector3 eye = windowPoint - into * 1.2f;
                foreach (float f in new[] { 0.3f, 0.6f, 0.9f }) aisleSight.Add(eye, P(Mathf.Lerp(dWin, far, f), 0f, 1.0f));
                items = DressRoom(t, new[]
                {
                    (KitDeskSet, new[] { winR }),
                    (KitLocker, new[] { sideR, winR }),
                    (KitCart, new[] { backR, backL }),
                    (KitBinOnly, new[] { winR, backL }),
                }, null, occupied, aisleSight, false, 1101, log, "기계실");
            }
            log.Text.Insert(0, Tag + "MechRoom: 깊이 " + (far - dWin).ToString("F2") + ", 폭 " + (F.Left + F.Right).ToString("F2") + ", 높이 " + H.ToString("F2") +
                ", 탱크 " + tanks + ", 배관 조각 " + pipes + ", 밸브 " + valves + ", 벽 앞 설비 " + wallItems + ", 덕트 " + ducts + ", 빛 " + lights + ", 생활 소품 " + items + "\n");
            EmptyFloorCheck(t, F.O, into, lat, dWin, far, -F.Right, F.Left, log.Text);
            Debug.Log(log.Text.ToString());
            return root;
        }
        catch (System.Exception e) { Fail("MechRoom", e, root); return null; }
    }

    // 기록 보관소 모델 대용 상자
    static void ArchiveBoxBox(Transform r)
    {
        Cube(r, "상자", new Vector3(0f, 0.13f, 0f), new Vector3(0.4f, 0.26f, 0.32f), Mat("Cardboard", new Color(0.42f, 0.34f, 0.24f), 0.1f));
        Cube(r, "뚜껑", new Vector3(0f, 0.27f, 0f), new Vector3(0.41f, 0.02f, 0.33f), Mat("Cardboard", new Color(0.42f, 0.34f, 0.24f), 0.1f));
        Cube(r, "라벨", new Vector3(0f, 0.15f, 0.161f), new Vector3(0.16f, 0.08f, 0.002f), PaperMat);
    }

    static int BoxStack(Transform t, Vector3 at, Quaternion q, System.Random rnd, int n)
    {
        for (int i = 0; i < n; i++)
            Office(t, "ArchiveBox", at + Vector3.up * (i * 0.28f) + q * new Vector3((float)(rnd.NextDouble() - 0.5) * 0.04f, 0f, 0f),
                q * Quaternion.Euler(0f, (float)(rnd.NextDouble() - 0.5) * 12f, 0f), ArchiveBoxBox);
        return n;
    }

    static (GameObject, int) BuildReadingDesk(Transform parent, Vector3 p, Quaternion q, System.Random rnd)
    {
        var root = NewRoot(parent, "열람 책상", p, q);
        var t = root.transform;
        var desk = Office(t, "Desk", p, q, r =>
        {
            Cube(r, "상판", new Vector3(0f, 0.725f, 0.35f), new Vector3(1.4f, 0.03f, 0.7f), Mat("DeskTop", new Color(0.12f, 0.16f, 0.28f), 0.4f, 0.2f));
            Cube(r, "다리 1", new Vector3(-0.685f, 0.355f, 0.35f), new Vector3(0.03f, 0.71f, 0.66f), OfficeBodyMat);
            Cube(r, "다리 2", new Vector3(0.685f, 0.355f, 0.35f), new Vector3(0.03f, 0.71f, 0.66f), OfficeBodyMat);
            Anchor(r, "Top", new Vector3(0f, 0.74f, 0.35f));
        });
        var top = FindDeep(desk.transform, "Top");
        Vector3 tp = top != null ? top.position : p + q * new Vector3(0f, 0.74f, 0.35f);
        int items = 1;
        for (int i = 0; i < 2; i++, items++)
            Office(t, "PaperPile", tp + q * new Vector3(-0.35f + i * 0.4f, 0f, 0.05f + i * 0.06f), q * Quaternion.Euler(0f, (float)(rnd.NextDouble() - 0.5) * 30f, 0f), r => PaperPileBox(r, rnd));
        for (int i = 0; i < 2; i++, items++)
            Office(t, "FileBox", tp + q * new Vector3(0.45f + i * 0.13f, 0f, -0.18f), q, FileBoxBox);
        float yaw = (15f + (float)rnd.NextDouble() * 25f) * (rnd.Next(2) == 0 ? -1f : 1f);
        Office(t, "Chair", p + q * new Vector3(-0.1f, 0f, 0.95f), q * Quaternion.Euler(0f, 180f + yaw, 0f), r =>
        {
            Cube(r, "좌판", new Vector3(0f, 0.47f, 0f), new Vector3(0.5f, 0.07f, 0.48f), DarkMat);
            Cube(r, "등판", new Vector3(0f, 0.74f, -0.22f), new Vector3(0.46f, 0.46f, 0.05f), DarkMat);
            Cube(r, "다리", new Vector3(0f, 0.22f, 0f), new Vector3(0.06f, 0.44f, 0.06f), DarkMat);
        });
        return (root, items + 1);
    }

    static readonly OfficeKit KitReadingDesk = new OfficeKit { Name = "열람 책상", W = 1.6f, D = 1.3f, H = 1.2f, Build = BuildReadingDesk };

    // 14번 창 너머: 기록 보관소(맵에서 가장 밝은 차가운 흰빛, 역광 실루엣). 랙 대신 서류 선반 줄:
    // ShelfTall을 등을 맞대고 깊이 방향으로 이어 세운 겹줄을 창 정면 통로(1.3m) 양옆에 1.8m(통로 0.9m 이상)마다, 벽 쪽은 벽에 등을 댄 홑줄.
    // 칸마다 바인더·파일 상자·종이 더미(씨앗 고정, 한두 칸은 비움), 선반 위 상자, 뒷벽 쪽 이동식 서가 한 줄, 통로 끝·바닥 상자 더미,
    // 발판 사다리 하나, 창 가까이 열람 책상 한 벌과 낮은 선반. 표시등·깜박임 없음.
    public static GameObject ArchiveRoom(Transform parent, Vector3 windowPoint, Vector3 intoRoom, Bounds room)
    {
        GameObject root = null;
        try
        {
            parent = CheckParent(parent, "ArchiveRoom");
            var F = Frame(windowPoint, intoRoom, room, "ArchiveRoom");
            System.Func<float, float, float, Vector3> P = F.P;
            Vector3 into = F.Into, lat = F.Lat;
            float dWin = F.DWin, far = F.Far, H = F.H;
            if (H < 2.4f || far - dWin < 5f) { Debug.LogWarning(Tag + "ArchiveRoom: 방이 작아 만들지 않습니다."); return null; }
            root = NewRoot(parent, "기록 보관소 세트", F.O, Quaternion.LookRotation(-into, Vector3.up));
            var t = root.transform;
            var log = new SetLog();
            var rnd = new System.Random(1414);
            Quaternion qIn = Quaternion.LookRotation(into, Vector3.up);
            const float shelfW = 0.92f, shelfD = 0.42f, coldHalf = 0.65f;
            int shelves = 0, items = 0;

            // 뒷벽 쪽 이동식 서가 한 줄(폭 방향으로 나란히, 바닥 레일 둘)
            float mobD = far - 0.92f;
            int mobiles = 0;
            for (float x = -F.Right + 0.3f; x <= F.Left - 0.3f + 0.001f; x += 0.52f)
            {
                Office(t, "MobileShelf", P(mobD, x, 0f), Quaternion.LookRotation(-into, Vector3.up), r =>
                {
                    Cube(r, "몸", new Vector3(0f, 1.05f, 0f), new Vector3(0.5f, 2.1f, 1.8f), OfficeBodyMat);
                    for (int g = 0; g < 4; g++) Cube(r, "칸 그늘", new Vector3(0f, 0.3f + g * 0.48f, 0.901f), new Vector3(0.42f, 0.36f, 0.006f), DarkMat);
                    Cyl(r, "손바퀴", new Vector3(0f, 1.1f, 0.92f), new Vector3(0.3f, 0.03f, 0.3f), TrimMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                });
                mobiles++;
            }
            foreach (float dd in new[] { far - 1.62f, far - 0.22f })
                FloorBox(t, P(dd, -F.Right + 0.1f, 0f), P(dd, F.Left - 0.1f, 0f), 0.05f, 0.012f, TrimMat, "서가 레일");

            // 서류 선반 줄
            float d0 = dWin + 1.6f, dEnd = far - 1.84f - 0.9f;
            int perLine = Mathf.Max(0, Mathf.FloorToInt((dEnd - d0) / shelfW + 0.001f));
            var aisleXs = new List<float> { 0f };
            int rowsCount = 0;
            System.Action<float, float> Line = (xBack, faceSign) =>
            {
                Quaternion q = Quaternion.LookRotation(lat * faceSign, Vector3.up);
                for (int i = 0; i < perLine; i++)
                {
                    Vector3 at = P(d0 + shelfW / 2f + i * shelfW, xBack, 0f);
                    var (go, n) = BuildShelf(t, at, q, rnd, true);
                    shelves++; items += n;
                    if (rnd.Next(10) < 3) items += BoxStack(t, at + Vector3.up * 2.05f + lat * faceSign * 0.21f, q, rnd, 1 + rnd.Next(2));
                }
            };
            foreach (float sgn in new[] { 1f, -1f })
            {
                float half = sgn > 0f ? F.Left : F.Right;
                float x = coldHalf + shelfD + 0.01f, prevEdge = coldHalf;
                bool outerAisle = false; // 마지막 겹줄 바깥 통로를 aisleXs에 넣었는지(벽 홑줄이 오면 그 통로 가운데로 고친다)
                while (perLine > 0)
                {
                    if (x + shelfD + 0.01f + 0.9f + shelfD <= half - 0.03f)
                    {
                        Line(sgn * (x - 0.01f), -sgn);   // 안쪽 면(가운데 통로 쪽)
                        Line(sgn * (x + 0.01f), sgn);    // 바깥 면
                        // 겹줄 끝판(창 쪽)과 이름표
                        var cap = Cube(t, "끝판", Vector3.zero, new Vector3(shelfD * 2f + 0.04f, 2.05f, 0.03f), OfficeBodyMat);
                        cap.transform.SetPositionAndRotation(P(d0 - 0.015f, sgn * x, 1.025f), Quaternion.LookRotation(-into, Vector3.up));
                        var card = Cube(t, "이름표", Vector3.zero, new Vector3(0.22f, 0.14f, 0.004f), PaperMat);
                        card.transform.SetPositionAndRotation(P(d0 - 0.033f, sgn * x, 1.55f), Quaternion.LookRotation(-into, Vector3.up));
                        rowsCount++;
                        float outer = x + shelfD + 0.01f;
                        prevEdge = outer;
                        float nextX = outer + 0.9f + shelfD + 0.01f;
                        aisleXs.Add(sgn * (outer + 0.45f));
                        outerAisle = true;
                        x = Mathf.Max(nextX, x + 1.8f);
                        continue;
                    }
                    if (half - 0.03f - shelfD - prevEdge >= 0.9f)
                    {
                        Line(sgn * (half - 0.03f), -sgn);   // 벽에 등을 댄 홑줄
                        rowsCount++;
                        float mid = (prevEdge + half - 0.03f - shelfD) / 2f;
                        if (outerAisle) aisleXs[aisleXs.Count - 1] = sgn * mid; else aisleXs.Add(sgn * mid);
                    }
                    break;
                }
            }

            // 통로 끝(서가 앞)·통로 바닥 상자 더미, 발판 사다리 하나
            int boxes = 0;
            foreach (float ax in aisleXs)
            {
                if (Mathf.Abs(ax) < 0.1f) continue;
                Quaternion q = Quaternion.LookRotation(-into, Vector3.up);
                boxes += BoxStack(t, P(dEnd + 0.35f, ax, 0f), q, rnd, 2 + rnd.Next(2));
                if (rnd.Next(2) == 0) boxes += BoxStack(t, P(Mathf.Lerp(d0, dEnd, 0.35f + (float)rnd.NextDouble() * 0.3f), ax + (rnd.Next(2) == 0 ? -0.18f : 0.18f), 0f), q, rnd, 1 + rnd.Next(2));
            }
            items += boxes;
            {
                float ax = aisleXs.Count > 1 ? aisleXs[1] : 0f;
                Office(t, "StepLadder", P(Mathf.Lerp(d0, dEnd, 0.55f), ax, 0f), qIn * Quaternion.Euler(0f, 20f, 0f), r =>
                {
                    Cube(r, "다리 앞", new Vector3(0f, 0.78f, 0.2f), new Vector3(0.5f, 1.56f, 0.04f), TrimMat).transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
                    Cube(r, "다리 뒤", new Vector3(0f, 0.78f, -0.2f), new Vector3(0.46f, 1.5f, 0.04f), TrimMat).transform.localRotation = Quaternion.Euler(12f, 0f, 0f);
                    for (int s = 0; s < 4; s++) Cube(r, "발판", new Vector3(0f, 0.35f + s * 0.33f, 0.12f - s * 0.04f), new Vector3(0.46f, 0.03f, 0.16f), OfficeBodyMat);
                });
                items++;
            }

            // 빛: 통로마다 천장 발광 판(2.4m 간격) + 센 흰빛 아홉(역광 실루엣)
            int lightCount = 0;
            foreach (float ax in aisleXs)
                for (float d = d0; d <= dEnd; d += 2.4f)
                {
                    var panel = Cube(t, "천장 면광", Vector3.zero, new Vector3(ax == 0f ? 0.6f : 0.3f, 0.03f, 1.6f), CeilingPanelMat);
                    panel.transform.SetPositionAndRotation(P(d + 0.8f, ax, H - 0.03f), qIn);
                }
            foreach (float f in new[] { 0.3f, 0.6f, 0.9f })
                foreach (float x in new[] { -Mathf.Min(F.Right - 0.6f, 2.2f), 0f, Mathf.Min(F.Left - 0.6f, 2.2f) })
                {
                    AddPointLightWorld(t, "센 흰빛", P(Mathf.Lerp(d0, far, f), x, H - 0.35f), 6f, f > 0.8f ? 3.0f : 1.8f, CoolWhite);
                    lightCount++;
                }

            // 창 가까운 앞 공간: 한쪽 열람 책상 한 벌, 반대쪽 낮은 선반과 상자 더미. 창 정면 통로는 비운다
            {
                float m = 0.03f;
                var winL = new WallRun { Name = "창 옆(+)", Start = P(dWin + m, F.Left - 0.1f, 0f), End = P(dWin + m, coldHalf + 0.25f, 0f), Front = into };
                var winR = new WallRun { Name = "창 옆(-)", Start = P(dWin + m, -F.Right + 0.1f, 0f), End = P(dWin + m, -(coldHalf + 0.25f), 0f), Front = into };
                var occupied = Occupied(t, parent);
                var aisleSight = new Sight();
                Vector3 eye = windowPoint - into * 1.2f;
                foreach (float f in new[] { 0.3f, 0.6f, 0.9f }) aisleSight.Add(eye, P(Mathf.Lerp(d0, far, f), 0f, 1.0f));
                items += Mathf.Max(0, DressRoom(t, new[]
                {
                    (KitReadingDesk, new[] { winL, winR }),
                    (KitShelfLow, new[] { winR, winL }),
                    (KitBinOnly, new[] { winR, winL }),
                }, null, occupied, aisleSight, false, 1414, log, "기록 보관소"));
            }
            log.Text.Insert(0, Tag + "ArchiveRoom: 깊이 " + (far - dWin).ToString("F2") + ", 폭 " + (F.Left + F.Right).ToString("F2") + ", 높이 " + H.ToString("F2") +
                ", 선반 줄 " + rowsCount + "(줄마다 " + perLine + "칸, 선반 " + shelves + "), 이동식 서가 " + mobiles + ", 상자 " + boxes + ", 소품 " + items + ", 빛 " + lightCount + "\n");
            EmptyFloorCheck(t, F.O, into, lat, dWin, far, -F.Right, F.Left, log.Text);
            Debug.Log(log.Text.ToString());
            return root;
        }
        catch (System.Exception e) { Fail("ArchiveRoom", e, root); return null; }
    }

    // ---------- 바닥 채움 도우미 ----------
    static Material RaisedFloorMat => Mat("RaisedFloor", new Color(0.19f, 0.205f, 0.225f), 0.35f, 0.25f);
    static Material GravelMat => Mat("Gravel", new Color(0.21f, 0.2f, 0.185f), 0.08f, 0f);
    static Material GrateMat => Mat("Grate", new Color(0.09f, 0.095f, 0.1f), 0.4f, 0.6f);

    // 바닥 위 얇은 긴 상자 하나(from→to, 바닥 점 둘). 안전선·자갈 띠·배선 덮개·받침 판에 쓴다.
    static GameObject FloorBox(Transform t, Vector3 from, Vector3 to, float width, float height, Material m, string name)
    {
        Vector3 run = to - from;
        run.y = 0f;
        float len = run.magnitude;
        if (len < 0.05f) return null;
        var go = Cube(t, name, Vector3.zero, new Vector3(width, height, len), m);
        go.transform.SetPositionAndRotation((from + to) / 2f + Vector3.up * (height / 2f + 0.001f), Quaternion.LookRotation(run / len, Vector3.up));
        return go;
    }

    // 이중 바닥: 방 바닥 전체에 판 하나 + 0.6m 간격 이음매(두 방향). O 기준 da·db 축의 [a0,a1]×[b0,b1].
    static void RaisedFloor(Transform t, Vector3 O, Vector3 da, Vector3 db, float a0, float a1, float b0, float b1)
    {
        System.Func<float, float, Vector3> Q = (a, b) => O + da * a + db * b;
        var root = new GameObject("이중 바닥").transform;
        root.SetParent(t, true);
        float bm = (b0 + b1) / 2f;
        FloorBox(root, Q(a0, bm), Q(a1, bm), b1 - b0, 0.008f, RaisedFloorMat, "판");
        for (float b = b0 + 0.6f; b < b1 - 0.1f; b += 0.6f)
            FloorBox(root, Q(a0, b), Q(a1, b), 0.012f, 0.011f, DarkMat, "이음매");
        for (float a = a0 + 0.6f; a < a1 - 0.1f; a += 0.6f)
            FloorBox(root, Q(a, b0), Q(a, b1), 0.012f, 0.011f, DarkMat, "이음매");
    }

    static GameObject Grate(Transform t, Vector3 at, Quaternion q)
    {
        return Piece(t, "FloorGrate", "그레이팅", at, q, r =>
        {
            Cube(r, "판", new Vector3(0f, 0.012f, 0f), new Vector3(0.58f, 0.024f, 0.58f), GrateMat);
            Cube(r, "테", new Vector3(0f, 0.025f, 0f), new Vector3(0.6f, 0.006f, 0.04f), TrimMat);
        });
    }

    // 빈 곳 검사: 방 바닥을 0.5m 격자로 나눠, 칸 가운데에서 가장 가까운 물체(우리가 놓은 것 + 팀원 렌더러)의 바닥 투영 범위까지 거리가
    // 1.0m를 넘는 칸의 비율을 찍는다. 물체로 치는 것: 바닥 위 5cm 넘게 솟고 바닥 위 1.5m 아래에서 시작하는 렌더러.
    // 바닥 판처럼 낮고 넓은 것(높이 0.25m 미만, 가로 2m 넘음), 벽처럼 높고 넓은 것(높이 2.2m 넘고 가로 2m 넘음), 12m 넘는 것은 뺀다.
    // 15%를 넘으면 빈 칸이 이어진 덩어리(4방향) 중 큰 것 다섯의 가운데 좌표와 칸 수를 함께 찍는다.
    static float EmptyFloorCheck(Transform ours, Vector3 O, Vector3 da, Vector3 db, float a0, float a1, float b0, float b1, System.Text.StringBuilder log)
    {
        float fy = O.y;
        System.Func<float, float, Vector3> Q = (a, b) => O + da * a + db * b;
        var area = new Bounds(Q(a0, b0), Vector3.zero);
        area.Encapsulate(Q(a1, b0)); area.Encapsulate(Q(a0, b1)); area.Encapsulate(Q(a1, b1));
        area.Expand(new Vector3(2.4f, 100f, 2.4f));
        var boxes = new List<Bounds>();
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (var go in scene.GetRootGameObjects())
            foreach (var r in go.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled) continue;
                var b = r.bounds;
                float horiz = Mathf.Max(b.size.x, b.size.z);
                if (b.max.y < fy + 0.05f || b.min.y > fy + 1.5f) continue;
                if (b.size.y < 0.25f && horiz > 2f) continue;
                if (b.size.y > 2.2f && horiz > 2f) continue;
                if (horiz > 12f || !area.Intersects(b)) continue;
                boxes.Add(b);
            }
        int na = Mathf.Max(1, Mathf.FloorToInt((a1 - a0) / 0.5f)), nb = Mathf.Max(1, Mathf.FloorToInt((b1 - b0) / 0.5f));
        var empty = new bool[na, nb];
        int count = 0;
        for (int i = 0; i < na; i++)
            for (int j = 0; j < nb; j++)
            {
                Vector3 p = Q(a0 + 0.25f + i * 0.5f, b0 + 0.25f + j * 0.5f);
                float best = float.MaxValue;
                foreach (var b in boxes)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(b.min.x - p.x, p.x - b.max.x));
                    float dz = Mathf.Max(0f, Mathf.Max(b.min.z - p.z, p.z - b.max.z));
                    float d = dx * dx + dz * dz;
                    if (d < best) { best = d; if (best <= 1f) break; }
                }
                if (best > 1f) { empty[i, j] = true; count++; }
            }
        float pct = 100f * count / (na * nb);
        log.AppendLine("  빈 바닥 " + pct.ToString("F0") + "% (" + count + "/" + (na * nb) + "칸, 0.5m 격자, 물체 " + boxes.Count + "개 기준)");
        if (pct > 15f)
        {
            var seen = new bool[na, nb];
            var blobs = new List<(int n, Vector3 c)>();
            var stack = new Stack<(int, int)>();
            for (int i = 0; i < na; i++)
                for (int j = 0; j < nb; j++)
                {
                    if (!empty[i, j] || seen[i, j]) continue;
                    int n = 0; Vector3 sum = Vector3.zero;
                    stack.Push((i, j)); seen[i, j] = true;
                    while (stack.Count > 0)
                    {
                        var (x, y) = stack.Pop();
                        n++; sum += Q(a0 + 0.25f + x * 0.5f, b0 + 0.25f + y * 0.5f);
                        foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                            if (nx >= 0 && ny >= 0 && nx < na && ny < nb && empty[nx, ny] && !seen[nx, ny]) { seen[nx, ny] = true; stack.Push((nx, ny)); }
                    }
                    blobs.Add((n, sum / n));
                }
            blobs.Sort((p, q) => q.n.CompareTo(p.n));
            for (int k = 0; k < Mathf.Min(5, blobs.Count); k++)
                log.AppendLine("    빈 자리 x " + blobs[k].c.x.ToString("F1") + ", z " + blobs[k].c.z.ToString("F1") + " : " + blobs[k].n + "칸(" + (blobs[k].n * 0.25f).ToString("F1") + "㎡)");
        }
        return pct;
    }

    // ---------- 도우미 ----------
    static Transform CheckParent(Transform parent, string who)
    {
        if (parent == null) Debug.LogWarning(Tag + who + ": parent가 null입니다. 씬 맨 위에 만듭니다.");
        return parent;
    }

    static Vector3 Flat(Vector3 v, string who)
    {
        v.y = 0f;
        if (v.sqrMagnitude < 1e-6f || float.IsNaN(v.x) || float.IsNaN(v.z))
        {
            if (who != null) Debug.LogWarning(Tag + who + ": forward가 수평 성분이 없어 +Z로 둡니다.");
            return who != null ? Vector3.forward : Vector3.zero;
        }
        return v.normalized;
    }

    // 손잡이가 넘어올 쪽: 앞쪽 1.5m 안에 벽이 있고 뒤쪽은 비었으면 뒤집는다.
    static Vector3 TowardOpenSide(Vector3 from, Vector3 dir)
    {
        if (dir == Vector3.zero) return dir;
        Physics.SyncTransforms();
        bool front = Physics.Raycast(from, dir, 1.5f, ~0, QueryTriggerInteraction.Ignore);
        bool back = Physics.Raycast(from, -dir, 1.5f, ~0, QueryTriggerInteraction.Ignore);
        return front && !back ? -dir : dir;
    }

    // 바로 아래 바닥(콜라이더)을 찾아 높이를 맞춘다. 없으면 그대로.
    static Vector3 Ground(Vector3 p)
    {
        Physics.SyncTransforms();
        if (Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore))
            return new Vector3(p.x, hit.point.y, p.z);
        return p;
    }

    static bool IsMeshRenderer(Renderer r) { return r is MeshRenderer || r is SkinnedMeshRenderer; }

    static bool TryBounds(Transform t, out Bounds b)
    {
        b = default;
        bool any = false;
        if (t == null) return false;
        foreach (var r in t.GetComponentsInChildren<Renderer>(false))
        {
            if (r == null || !r.enabled || !IsMeshRenderer(r)) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return any && b.size.sqrMagnitude > 1e-8f;
    }

    static GameObject NewRoot(Transform parent, string name, Vector3 pos, Quaternion rot)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot);
        return go;
    }

    static Clickable AddClick(GameObject go, int task, string actionId)
    {
        if (go.GetComponentInChildren<Collider>() == null) go.AddComponent<BoxCollider>();
        var c = go.GetComponent<Clickable>();
        if (c == null) c = go.AddComponent<Clickable>();
        c.TaskNumber = task;
        c.ActionId = actionId;
        return c;
    }

    static GameObject Cube(Transform parent, string name, Vector3 localCenter, Vector3 size, Material m, bool collider = false)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        if (!collider) NoCollider(go);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localCenter;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = size;
        if (m != null) go.GetComponent<MeshRenderer>().sharedMaterial = m;
        return go;
    }

    // 원기둥. size는 (지름, 높이, 지름). 콜라이더 없음.
    static GameObject Cyl(Transform parent, string name, Vector3 localCenter, Vector3 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        NoCollider(go);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localCenter;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = new Vector3(size.x, size.y / 2f, size.z); // 기본 원기둥 높이가 2
        if (m != null) go.GetComponent<MeshRenderer>().sharedMaterial = m;
        return go;
    }

    static void NoCollider(GameObject go)
    {
        var c = go.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);
    }

    static void Label(Transform parent, string text, Vector3 localPos, Vector2 size, int fontSize)
    {
        var go = new GameObject("글자 " + text);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity; // 부모의 +Z(플레이어 쪽)에서 읽힌다
        var l = go.AddComponent<WorldLabel>();
        l.Text = text;
        l.Size = size;
        l.FontSize = fontSize;
    }

    static Light AddPointLightWorld(Transform parent, string name, Vector3 worldPos, float range, float intensity, Color color)
    {
        var l = AddPointLight(parent, name, Vector3.zero, range, intensity, color);
        l.transform.position = worldPos;
        return l;
    }

    static Light AddPointLight(Transform parent, string name, Vector3 localPos, float range, float intensity, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = range;
        l.intensity = intensity;
        l.color = color;
        l.shadows = LightShadows.None;
        return l;
    }

    // z 위치 벽처럼 a~b를 gaps(가운데, 폭) 구멍으로 자른 조각들.
    static List<Vector2> Segments(float a, float b, Vector2[] gaps)
    {
        var cuts = new List<Vector2>();
        if (gaps != null) foreach (var g in gaps) cuts.Add(new Vector2(g.x - g.y / 2f, g.x + g.y / 2f));
        cuts.Sort((p, q) => p.x.CompareTo(q.x));
        var segs = new List<Vector2>();
        float start = a;
        foreach (var c in cuts)
        {
            if (c.x > start + 0.01f) segs.Add(new Vector2(start, Mathf.Min(c.x, b)));
            start = Mathf.Max(start, c.y);
        }
        if (b > start + 0.01f) segs.Add(new Vector2(start, b));
        return segs;
    }

    static void Fail(string who, System.Exception e, GameObject partial)
    {
        Debug.LogWarning(Tag + who + " 실패, 만들던 것을 지웁니다: " + e);
        if (partial != null) Object.DestroyImmediate(partial);
    }

    // ---------- 재질(에셋으로 저장) ----------
    static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

    static Material Mat(string name, Color c, float smoothness, float metallic = 0f, float emission = 0f, Color? emissionColor = null)
    {
        return MatFile("Play_" + name, c, smoothness, metallic, emission, emissionColor);
    }

    // file은 Assets/Art/Play/ 아래 확장자 뺀 파일 이름(예: Play_Wall, Prop_Accent).
    static Material MatFile(string file, Color c, float smoothness, float metallic = 0f, float emission = 0f, Color? emissionColor = null)
    {
        string name = file;
        if (mats.TryGetValue(name, out var cached) && cached != null) return cached;
        EnsureFolder();
        string path = MatFolder + "/" + file + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool created = false;
        if (m == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            if (sh == null)
            {
                Debug.LogWarning(Tag + "셰이더를 못 찾아 재질 " + name + "을 비웁니다.");
                return null;
            }
            m = new Material(sh);
            created = true;
        }
        m.name = file;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_EmissionColor"))
        {
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", (emissionColor ?? c) * emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
            }
        }
        if (created) AssetDatabase.CreateAsset(m, path);
        else
        {
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssetIfDirty(m);
        }
        mats[name] = m;
        return m;
    }

    static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Art")) AssetDatabase.CreateFolder("Assets", "Art");
        if (!AssetDatabase.IsValidFolder(MatFolder)) AssetDatabase.CreateFolder("Assets/Art", "Play");
    }
}
