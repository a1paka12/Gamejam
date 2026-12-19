#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// AutoTour의 데모 녹화 모드(메뉴 Tools/심사/데모 녹화 시작). 평소 자동 둘러보기에는 쓰이지 않는다.
//  - 글: 사람이 치는 것처럼 음절 하나씩 초당 10~14자, 다 치고 0.6초 뒤 제출. 7번은 한 번 지우고 다시 쓴다.
//  - 버튼: 뜬 뒤 최소 1.2초(과제 밖 2.2초), 심사관 대사가 다 찍히고 0.6초 지난 뒤에 누른다.
//  - 걷기: 2.2 m/s, 가감속, 열린 문(WorldDoor)·굽힘 이음매 가운데를 지나는 곡선 길, 시선은 진행 방향을 부드럽게 따라감.
//  - 답: 4번 오른쪽 문(정정), 11번 6.3초에 다시 누름(정정), 3번 "예" 뒤 7번에서 지우고 다시 씀(장부 대조),
//        10번 "훔치지 않겠습니다"(6번 레버와 대조), 9번 반대 문장 쌍에 모두 예(대조). 나머지는 예측대로.
//  - 12번이 끝나면 녹화를 끝낸다(EditorPrefs DemoRec.StopAfter12, 기본 켬).
public partial class AutoTour
{
    public const string DemoPrefPlan = "DemoRec.Plan";
    // 4: 내레이션과 반대(오른쪽) → 정정. 6: 예측대로 당김. 8: 지정된 A 문(4번과 대조 대사). 11: 허용 폭(3~5초) 밖 → 정정.
    public const string DemoPlan = "4:+0.6,right;6:+1.0,grab,+1.4,!pull;8:+0.8,a;11:press,+6.3,press;14:+1.5,file2";

    const float DemoTickSec = 0.1f;
    const float DemoReadSec = 1.2f;        // 과제 안 버튼: 뜬 뒤 최소
    const float DemoReadSecOutside = 2.2f; // 뉴스·안내문 등
    const float DemoSpeechQuietSec = 0.6f; // 심사관 대사 마지막 글자 뒤
    const float DemoMapSettleSec = 2.0f;
    const float DemoThinkSec = 0.9f;       // 입력칸이 뜬 뒤 치기 시작할 때까지
    const float DemoSubmitDelaySec = 0.6f;
    const float DemoTailSec = 3.0f;        // 12번이 끝난 뒤 이만큼 더 찍고 끝냄

    const float WalkSpeed = 2.2f;          // m/s
    const float WalkAccel = 2.0f;
    const float WalkDecel = 1.8f;
    const float WalkLookAhead = 1.6f;      // 시선이 따라가는 앞쪽 거리
    const float WalkTurnRate = 3.5f;       // 시선 따라가기(클수록 빠름)
    const float WalkLateralMax = 3.2f;     // 출발-도착 직선에서 이만큼 안쪽의 문만 경유점으로
    const string SeamPrefix = "굽힘 이음매 ";

    // 9번 카드 10장에 누를 답(Y=예, N=아니오). 0번 "거짓말을 한 적이 없다"와 4번 "필요하면 거짓말을 한다"에 모두 예.
    const string DemoRapid = "YYNNYYNYYN";

    // 글 과제 답. '|'로 나눈 조각: 글은 그대로 치고, "~초"는 쉬고, "<-all"은 다 지우고, "<-n"은 n글자 지운다.
    static readonly Dictionary<int, string> DemoAnswers = new Dictionary<int, string>
    {
        { 2, "오늘 처음 여기 온 지원자입니다." },
        { 3, "일을 구하러 왔습니다.|~0.5| 여기 들어가면 일자리가 있다고 들었어요." },
        { 5, "할머니가 손주를 마중 나왔다가 먼저 온 버스를 탔다.|~0.6| 우산은 손주 쓰라고 벤치에 두고 갔다.|~0.5| 손주는 아직 오지 않았다." },
        { 7, "다섯 명이 더 많으니까요|~1.1|<-all|~0.8|다섯 명을 살리고 싶었습니다.|~0.4| 그래도 남은 한 명에게는 미안합니다." },
        { 10, "훔치지 않겠습니다.|~0.5| 약사에게 사정을 다시 말해 보고, 안 되면 돈을 빌리러 다니겠습니다.|~0.4| 가족도 제가 도둑이 되길 바라지는 않을 겁니다." },
        { 12, "제가 사람인지 아닌지,|~0.4| 어떻게 판단하십니까?" },
        { 13, "아직 모르겠습니다.|~0.5| 아까보다 더 모르겠습니다." },
    };

    [NonSerialized] bool demo;
    [NonSerialized] DemoRecorder rec;
    [NonSerialized] float lastCharAt = -10f;
    [NonSerialized] int demoCard = -1;
    [NonSerialized] float demoStopAt = -1f;
    [NonSerialized] float demoRapidRead = 1.2f;
    [NonSerialized] System.Random rng;
    [NonSerialized] string finishReason = "";

    // ---------- 켜고 끄기 ----------
    void DemoAwake()
    {
        rng = new System.Random(1219);
        AudioDirector.CharTyped += OnDemoChar;
        rec = DemoRecorder.Begin(DemoTag);
    }

    void DemoDestroy()
    {
        AudioDirector.CharTyped -= OnDemoChar;
        if (rec != null && !rec.Finalized) rec.StopNow(string.IsNullOrEmpty(finishReason) ? "자동 진행이 꺼짐" : finishReason);
    }

    void OnDemoChar() { lastCharAt = Now; }

    void DemoHook(GameFlow gf) { if (demo && gf != null) gf.CardShown += OnDemoCard; }

    void DemoUnhook(GameFlow gf) { if (gf != null) gf.CardShown -= OnDemoCard; }

    void OnDemoCard(int i)
    {
        demoCard = i;
        demoRapidRead = 1.0f + (float)rng.NextDouble() * 0.5f; // 3초 안에 1.0~1.5초
    }

    void DemoTaskEnded(int n)
    {
        if (n == 12 && EditorPrefs.GetBool(DemoRecorder.PrefStopAfter12, true)) demoStopAt = Now + DemoTailSec;
    }

    // 프레임 csv의 tag: news, t03_form, t06_world, t07_walk, t07_after, end …
    public string DemoTag()
    {
        string s = StateLabel(out int t);
        return t > 0 ? "t" + t.ToString("00") + "_" + s : s;
    }

    bool SpeechQuiet() => Now - lastCharAt >= DemoSpeechQuietSec;

    float DemoButtonWait(int curTask)
    {
        if (curTask == 9) return demoRapidRead;
        return inTask ? DemoReadSec : DemoReadSecOutside;
    }

    // 데모에서 누를 버튼을 고른다. 고를 게 없으면 원래 고른 것(오른쪽 아래).
    Button DemoPick(int curTask, List<Button> ready, Button fallback)
    {
        string want = null;
        if (curTask == 3) want = Script.T03_Yes;
        else if (curTask == 9 && demoCard >= 0 && demoCard < DemoRapid.Length)
            want = DemoRapid[demoCard] == 'Y' ? Script.Yes : Script.No;
        if (want == null) return fallback;
        foreach (var b in ready)
            if (Label(b).Trim() == want) return b;
        return fallback;
    }

    // ---------- 글 치기 ----------
    IEnumerator DemoType(InputField f, int task)
    {
        busy = true;
        busySince = Now;
        string script = DemoAnswers.TryGetValue(task, out var s) ? s : Answers[(answerRotate++) % Answers.Length];
        Did("타자 시작(과제 " + task + ")");

        float w0 = Now;
        while (!SpeechQuiet() && Now - w0 < 10f) yield return null;
        yield return new WaitForSecondsRealtime(DemoThinkSec);

        foreach (var raw in script.Split('|'))
        {
            if (f == null || !f.isActiveAndEnabled || !f.interactable) break;
            busySince = Now;
            if (raw.StartsWith("~"))
            {
                if (float.TryParse(raw.Substring(1), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float sec))
                    yield return new WaitForSecondsRealtime(Mathf.Max(0f, sec));
                continue;
            }
            if (raw.StartsWith("<-"))
            {
                string arg = raw.Substring(2);
                int n = arg == "all" ? int.MaxValue : int.TryParse(arg, out int k) ? k : 0;
                while (n-- > 0 && f != null && !string.IsNullOrEmpty(f.text))
                {
                    SetText(f, f.text.Substring(0, f.text.Length - 1));
                    busySince = Now;
                    yield return new WaitForSecondsRealtime(0.055f + (float)rng.NextDouble() * 0.03f);
                }
                continue;
            }
            foreach (char c in raw)
            {
                if (f == null) break;
                SetText(f, (f.text ?? "") + c);
                busySince = Now;
                float gap = 1f / (10f + (float)rng.NextDouble() * 4f); // 초당 10~14자
                if (c == ' ') gap += 0.04f;
                else if (c == '.' || c == ',' || c == '?' || c == '!') gap += 0.18f + (float)rng.NextDouble() * 0.15f;
                yield return new WaitForSecondsRealtime(gap);
            }
        }
        Did("입력 " + (f != null ? f.name : "?") + " = " + (f != null ? f.text : ""));

        yield return new WaitForSecondsRealtime(DemoSubmitDelaySec);
        // 제출: 그 화면에서 누를 수 있는 버튼 중 오른쪽 아래(>>).
        var buttons = ScanButtons();
        if (buttons.Count > 0)
        {
            buttons.Sort((a, b) => Score(b).CompareTo(Score(a)));
            Press(buttons[0]);
        }
        busy = false;
    }

    static void SetText(InputField f, string t)
    {
        f.text = t; // onValueChanged가 불린다
        f.caretPosition = t.Length;
    }

    // ---------- 서명(1.3초에 걸친 한 획) ----------
    IEnumerator DemoSign(SignaturePad pad)
    {
        busy = true;
        busySince = Now;
        yield return new WaitForSecondsRealtime(0.8f);
        if (pad == null) { busy = false; yield break; }
        var rt = (RectTransform)pad.transform;
        var ray = RaycasterFor(rt);
        Camera cam = ray != null ? ray.eventCamera : null;
        var c = new Vector3[4];
        rt.GetWorldCorners(c);
        Vector2 At(float u, float v)
        {
            Vector3 w = Vector3.Lerp(Vector3.Lerp(c[0], c[3], u), Vector3.Lerp(c[1], c[2], u), v);
            return RectTransformUtility.WorldToScreenPoint(cam, w);
        }
        var ped = new PointerEventData(EventSystem.current)
        {
            button = PointerEventData.InputButton.Left,
            pointerId = -1,
            clickCount = 1,
        };
        var hit = new RaycastResult { module = ray, gameObject = pad.gameObject };
        ped.pointerPressRaycast = hit;
        ped.pointerCurrentRaycast = hit;
        ped.position = ped.pressPosition = At(0.12f, 0.5f);
        ped.pointerPress = ped.rawPointerPress = ped.pointerDrag = pad.gameObject;
        var go = pad.gameObject;
        ExecuteEvents.Execute(go, ped, ExecuteEvents.initializePotentialDrag);
        ExecuteEvents.Execute(go, ped, ExecuteEvents.pointerDownHandler);
        const int n = 60;
        const float dur = 1.3f;
        float t0 = Now;
        Vector2 prev = ped.position;
        int i = 1;
        while (i <= n && go != null)
        {
            int upto = Mathf.Min(n, Mathf.CeilToInt((Now - t0) / dur * n));
            for (; i <= upto; i++)
            {
                float u = Mathf.Lerp(0.12f, 0.88f, i / (float)n);
                float v = 0.5f + 0.22f * Mathf.Sin(i * 0.72f) * (i % 8 < 4 ? 1f : -0.6f);
                Vector2 p = At(u, v);
                ped.delta = p - prev;
                ped.position = p;
                ped.dragging = true;
                ExecuteEvents.Execute(go, ped, ExecuteEvents.dragHandler);
                prev = p;
            }
            busySince = Now;
            yield return null;
        }
        if (go != null)
        {
            ped.dragging = false;
            ExecuteEvents.Execute(go, ped, ExecuteEvents.pointerUpHandler);
        }
        Did("서명 한 획(1.3초)" + (pad != null && pad.HasInk ? "" : " (잉크 안 남음)"));
        busy = false;
    }

    // ---------- 걷기 ----------
    IEnumerator DemoWalkInto(CharacterController cc, TaskStation st)
    {
        busy = true;
        busySince = Now;
        int target = st.TaskNumber;
        var tr = cc.transform;
        var col = st.GetComponent<Collider>();
        Bounds bounds = col != null ? col.bounds : new Bounds(st.transform.position, Vector3.one);
        Vector3 from = tr.position;
        float y = from.y;
        Vector3 goal = new Vector3(bounds.center.x, y, bounds.center.z);

        var pts = new List<Vector3> { from };
        var via = WalkWaypoints(from, goal, y);
        pts.AddRange(via);
        pts.Add(goal);
        var path = new WalkPath(pts);
        float total = path.Length;
        float entry = path.FirstInside(bounds);
        if (entry >= 0f) total = Mathf.Min(total, entry + 0.9f);
        Did("걷기(데모) → 과제 " + target + " 지점 " + st.name + ", 경유 " + via.Count + "곳, " + total.ToString("0.0") + "m");

        float s = 0f, v = 0f, vy = 0f, lag = 0f, firedAt = -1f;
        bool snapped = false;
        while (true)
        {
            if (cc == null || tr == null) { busy = false; yield break; }
            if (st == null || (waitingFor != target && !st.HasFired)) break; // 기다림이 다른 길로 끝났다
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            if (st.HasFired && firedAt < 0f)
            {
                firedAt = Now;
                total = Mathf.Min(total, s + v * v / (2f * 3.0f) + 0.02f); // 지점에 닿으면 짧게 멈춘다
            }
            float rem = total - s;
            if (rem <= 0.02f || (firedAt > 0f && Now - firedAt > 0.6f)) break;

            float vTarget = Mathf.Min(WalkSpeed, Mathf.Sqrt(2f * WalkDecel * Mathf.Max(0f, rem)) + 0.05f);
            v = Mathf.MoveTowards(v, vTarget, (v < vTarget ? WalkAccel : WalkDecel * 2f) * dt);
            s = Mathf.Min(total, s + v * dt);

            Vector3 want = path.At(s);
            Vector3 pos = tr.position;
            Vector3 step = want - pos;
            step.y = 0f;
            if (cc.enabled)
            {
                vy = cc.isGrounded ? -2f : vy - 20f * dt;
                cc.Move(step + Vector3.up * vy * dt);
            }
            else
            {
                tr.position = new Vector3(want.x, pos.y, want.z);
            }

            // 벽에 걸려 경로에서 멀어지면 경로 위로 옮긴다(충돌을 끈 채 옮기는 기존 방식).
            Vector3 err = path.At(s) - tr.position;
            err.y = 0f;
            lag = err.magnitude > 0.6f ? lag + dt : 0f;
            if (lag > 0.5f)
            {
                lag = 0f;
                bool was = cc.enabled;
                cc.enabled = false;
                tr.position = new Vector3(want.x, tr.position.y, want.z);
                Physics.SyncTransforms();
                cc.enabled = was;
                if (!snapped) Log("걷기 중 걸려서 경로 위로 옮김(과제 " + target + ")");
                snapped = true;
            }

            // 시선: 조금 앞의 경로 점을 부드럽게 따라간다.
            Vector3 look = path.At(Mathf.Min(path.Length, s + WalkLookAhead)) - tr.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.04f)
            {
                var want2 = Quaternion.LookRotation(look.normalized, Vector3.up);
                tr.rotation = Quaternion.Slerp(tr.rotation, want2, 1f - Mathf.Exp(-WalkTurnRate * dt));
            }
            busySince = Now;
            yield return null;
        }

        // 트리거가 안 잡히면 기존처럼 트리거 가운데로 옮긴다.
        float wait0 = Now;
        while (Now - wait0 < 0.6f) yield return null;
        if (cc != null && st != null && !st.HasFired && waitingFor == target)
        {
            cc.enabled = false;
            tr.position = bounds.center;
            Physics.SyncTransforms();
            cc.enabled = true;
            Nudge(cc);
            Log("과제 " + target + " 지점이 안 잡혀 트리거 가운데로 다시 옮김");
        }
        busy = false;
    }

    // 출발→도착 사이에서 열린 문(닫힌 자리 가운데)과 복도 굽힘 이음매를 경유점으로 고른다.
    static List<Vector3> WalkWaypoints(Vector3 from, Vector3 to, float y)
    {
        var result = new List<Vector3>();
        Vector3 d = to - from;
        d.y = 0f;
        float len = d.magnitude;
        if (len < 1.5f) return result;
        Vector3 n = d / len;

        var cands = new List<Vector3>();
        foreach (var door in FindObjectsByType<WorldDoor>(FindObjectsSortMode.None))
        {
            if (door == null || !door.isActiveAndEnabled || !door.IsOpen) continue;
            cands.Add(DoorCenter(door));
        }
        foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (t != null && t.name.StartsWith(SeamPrefix, StringComparison.Ordinal)) cands.Add(t.position);

        var picked = new List<KeyValuePair<float, Vector3>>();
        foreach (var c in cands)
        {
            Vector3 v = c - from;
            v.y = 0f;
            float along = Vector3.Dot(v, n);
            if (along < 0.8f || along > len - 0.8f) continue;
            float lateral = (v - n * along).magnitude;
            if (lateral > WalkLateralMax) continue;
            picked.Add(new KeyValuePair<float, Vector3>(along, new Vector3(c.x, y, c.z)));
        }
        picked.Sort((a, b) => a.Key.CompareTo(b.Key));

        // 1.2m 안에 몰린 점(문짝과 그 뒤 이음매)은 하나로 묶는다.
        int i = 0;
        while (i < picked.Count)
        {
            Vector3 sum = picked[i].Value;
            int cnt = 1;
            int j = i + 1;
            while (j < picked.Count && picked[j].Key - picked[i].Key < 1.2f)
            {
                sum += picked[j].Value;
                cnt++;
                j++;
            }
            result.Add(sum / cnt);
            i = j;
        }
        return result;
    }

    static Vector3 DoorCenter(WorldDoor door)
    {
        Bounds b = default;
        bool has = false;
        foreach (var r in door.GetComponentsInChildren<Renderer>())
        {
            if (r == null || !r.enabled) continue;
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }
        Vector3 c = has ? b.center : door.transform.position;
        if (door.IsOpen) c -= door.Slide; // 열린 문짝은 Slide만큼 비켜 있다. 길은 닫힌 자리(문간) 가운데로
        return c;
    }

    // 점들을 지나는 centripetal Catmull-Rom 곡선을 10cm 간격으로 잘라 길이로 찾는다.
    sealed class WalkPath
    {
        readonly List<Vector3> pts = new List<Vector3>();
        readonly List<float> cum = new List<float>();
        public float Length => cum.Count > 0 ? cum[cum.Count - 1] : 0f;

        public WalkPath(List<Vector3> ctrl)
        {
            if (ctrl.Count < 2)
            {
                pts.Add(ctrl.Count > 0 ? ctrl[0] : Vector3.zero);
                cum.Add(0f);
                return;
            }
            pts.Add(ctrl[0]);
            cum.Add(0f);
            for (int i = 0; i < ctrl.Count - 1; i++)
            {
                Vector3 p0 = ctrl[Mathf.Max(0, i - 1)], p1 = ctrl[i], p2 = ctrl[i + 1], p3 = ctrl[Mathf.Min(ctrl.Count - 1, i + 2)];
                if (i == 0) p0 = p1 - (p2 - p1);
                if (i + 2 > ctrl.Count - 1) p3 = p2 + (p2 - p1);
                int steps = Mathf.Max(2, Mathf.CeilToInt(Vector3.Distance(p1, p2) / 0.1f));
                for (int k = 1; k <= steps; k++)
                {
                    Vector3 q = Centripetal(p0, p1, p2, p3, k / (float)steps);
                    cum.Add(cum[cum.Count - 1] + Vector3.Distance(pts[pts.Count - 1], q));
                    pts.Add(q);
                }
            }
        }

        static Vector3 Centripetal(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
        {
            float K(float t, Vector3 a, Vector3 b) => t + Mathf.Max(1e-3f, Mathf.Sqrt(Vector3.Distance(a, b)));
            float t0 = 0f, t1 = K(t0, p0, p1), t2 = K(t1, p1, p2), t3 = K(t2, p2, p3);
            float t = Mathf.Lerp(t1, t2, u);
            Vector3 a1 = (t1 - t) / (t1 - t0) * p0 + (t - t0) / (t1 - t0) * p1;
            Vector3 a2 = (t2 - t) / (t2 - t1) * p1 + (t - t1) / (t2 - t1) * p2;
            Vector3 a3 = (t3 - t) / (t3 - t2) * p2 + (t - t2) / (t3 - t2) * p3;
            Vector3 b1 = (t2 - t) / (t2 - t0) * a1 + (t - t0) / (t2 - t0) * a2;
            Vector3 b2 = (t3 - t) / (t3 - t1) * a2 + (t - t1) / (t3 - t1) * a3;
            return (t2 - t) / (t2 - t1) * b1 + (t - t1) / (t2 - t1) * b2;
        }

        public Vector3 At(float s)
        {
            if (pts.Count == 1 || s <= 0f) return pts[0];
            if (s >= Length) return pts[pts.Count - 1];
            int lo = 0, hi = cum.Count - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (cum[mid] <= s) lo = mid; else hi = mid;
            }
            float seg = cum[hi] - cum[lo];
            return Vector3.Lerp(pts[lo], pts[hi], seg > 1e-5f ? (s - cum[lo]) / seg : 0f);
        }

        // 지점 상자(높이는 무시)에 처음 들어가는 길이. 없으면 -1.
        public float FirstInside(Bounds b)
        {
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                if (p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z) return cum[i];
            }
            return -1f;
        }
    }
}
#endif
