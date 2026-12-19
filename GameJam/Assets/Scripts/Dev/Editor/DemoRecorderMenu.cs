#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// 데모 녹화 메뉴. 시작을 누르면 게임 뷰를 1920x1080 고정 해상도로 바꾸고(DemoRec.On 표시) Play에 들어간다.
// AutoTour가 표시를 보고 데모 모드로 깨어나 DemoRecorder를 만든다. Play가 끝나면 표시를 지우고 게임 뷰 크기를 되돌린다.
// 평소 "자동 둘러보기"(AutoTour.On, PNG 캡처)와는 따로다.
[InitializeOnLoad]
static class DemoRecorderMenu
{
    const string Root = "Tools/심사/";
    const string SessionPrevSize = "DemoRec.PrevSizeIndex";
    const string SessionPending = "DemoRec.Pending"; // 메뉴로 Play에 들어가는 중(도메인 다시 읽기 사이)

    static DemoRecorderMenu()
    {
        EditorApplication.playModeStateChanged -= OnPlayMode;
        EditorApplication.playModeStateChanged += OnPlayMode;
        // 에디터를 새로 열었거나 편집 중 재컴파일인데 표시가 남아 있으면(지난번에 비정상 종료) 지운다.
        if (!EditorApplication.isPlayingOrWillChangePlaymode && !SessionState.GetBool(SessionPending, false))
        {
            if (EditorPrefs.GetBool(DemoRecorder.PrefOn, false)) EditorPrefs.DeleteKey(DemoRecorder.PrefOn);
            EditorApplication.delayCall += RestoreSizeIfNeeded;
        }
    }

    [MenuItem(Root + "데모 녹화 시작", false, 160)]
    static void StartRec()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("[DemoRec] Play 중입니다. Play를 끈 뒤 다시 누르십시오.");
            return;
        }
        EditorPrefs.SetBool(DemoRecorder.PrefOn, true);
        bool ok = GameViewRes.TrySet(DemoRecorder.TargetW, DemoRecorder.TargetH, out int prev, out string note);
        if (ok && prev >= 0) SessionState.SetInt(SessionPrevSize, prev);
        SessionState.SetBool(DemoRecorder.SessionGameViewOk, ok);
        SessionState.SetString(DemoRecorder.SessionGameViewNote, note);
        if (!ok) Debug.LogWarning("[DemoRec] 게임 뷰를 1920x1080으로 고정하지 못했습니다: " + note + ". 지금 크기 그대로 찍고 meta.json에 적습니다.");
        else Debug.Log("[DemoRec] 게임 뷰 1920x1080 고정. " + note);
        SessionState.SetBool(SessionPending, true);
        EditorApplication.isPlaying = true;
    }

    [MenuItem(Root + "데모 녹화 끄기", false, 161)]
    static void StopRec()
    {
        EditorPrefs.DeleteKey(DemoRecorder.PrefOn);
        if (EditorApplication.isPlaying)
        {
            if (DemoRecorder.Current != null) DemoRecorder.Current.StopNow("메뉴에서 끔");
            if (AutoTour.Current != null) AutoTour.End();
            EditorApplication.isPlaying = false;
        }
        else RestoreSizeIfNeeded();
        Debug.Log("[DemoRec] 꺼짐");
    }

    [MenuItem(Root + "데모 녹화 끄기", true)]
    static bool StopRecValid() => EditorPrefs.GetBool(DemoRecorder.PrefOn, false) || DemoRecorder.Current != null;

    [MenuItem(Root + "데모 녹화 마지막 폴더 열기", false, 162)]
    static void OpenLast()
    {
        string f = EditorPrefs.GetString(DemoRecorder.PrefLastFolder, "");
        if (!string.IsNullOrEmpty(f) && Directory.Exists(f)) EditorUtility.RevealInFinder(f);
        else Debug.Log("[DemoRec] 아직 녹화 폴더가 없습니다.");
    }

    const string StopAfter12Path = Root + "데모 녹화 12번 뒤 끝내기";

    [MenuItem(StopAfter12Path, false, 163)]
    static void ToggleStopAfter12()
    {
        bool v = !EditorPrefs.GetBool(DemoRecorder.PrefStopAfter12, true);
        EditorPrefs.SetBool(DemoRecorder.PrefStopAfter12, v);
        Debug.Log("[DemoRec] 12번 과제가 끝나면 녹화 종료: " + (v ? "켬" : "끔(엔딩까지 찍음)"));
    }

    [MenuItem(StopAfter12Path, true)]
    static bool ToggleStopAfter12Valid()
    {
        Menu.SetChecked(StopAfter12Path, EditorPrefs.GetBool(DemoRecorder.PrefStopAfter12, true));
        return true;
    }

    static void OnPlayMode(PlayModeStateChange s)
    {
        if (s == PlayModeStateChange.EnteredPlayMode) SessionState.EraseBool(SessionPending);
        if (s == PlayModeStateChange.ExitingPlayMode)
        {
            // 녹화 중이면 Play가 끝나기 전에 파일을 닫는다.
            if (DemoRecorder.Current != null) DemoRecorder.Current.StopNow("Play 끝");
        }
        if (s == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.EraseBool(SessionPending);
            if (EditorPrefs.GetBool(DemoRecorder.PrefOn, false)) EditorPrefs.DeleteKey(DemoRecorder.PrefOn); // 한 번만
            RestoreSizeIfNeeded();
        }
    }

    static void RestoreSizeIfNeeded()
    {
        int prev = SessionState.GetInt(SessionPrevSize, -1);
        if (prev < 0) return;
        SessionState.EraseInt(SessionPrevSize);
        if (GameViewRes.TrySelect(prev, out string note)) Debug.Log("[DemoRec] 게임 뷰 크기를 원래대로 되돌림(" + note + ")");
        else Debug.LogWarning("[DemoRec] 게임 뷰 크기를 되돌리지 못했습니다: " + note);
    }
}

// 게임 뷰 크기 목록(GameViewSizes)과 선택(GameView.selectedSizeIndex)을 리플렉션으로 다룬다(내부 API).
static class GameViewRes
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static readonly Assembly EditorAsm = typeof(Editor).Assembly;

    public static bool TrySet(int w, int h, out int previous, out string note)
    {
        previous = -1;
        try
        {
            var view = FindGameView();
            if (view == null) { note = "게임 뷰 창이 없음"; return false; }
            var prop = view.GetType().GetProperty("selectedSizeIndex", Any);
            if (prop == null) { note = "GameView.selectedSizeIndex 없음"; return false; }
            previous = (int)prop.GetValue(view);

            object group = CurrentGroup(out string why);
            if (group == null) { note = why; return false; }
            int index = FindSize(group, w, h);
            bool added = false;
            if (index < 0)
            {
                index = AddSize(group, w, h, "데모 녹화 " + w + "x" + h, out why);
                if (index < 0) { note = why; return false; }
                added = true;
            }
            if (!Select(view, prop, index, out why)) { note = why; return false; }
            note = "목록 " + index + "번" + (added ? "(새로 추가)" : "") + ", 이전 " + previous + "번";
            return true;
        }
        catch (Exception e)
        {
            note = e.GetType().Name + ": " + e.Message;
            return false;
        }
    }

    public static bool TrySelect(int index, out string note)
    {
        try
        {
            var view = FindGameView();
            if (view == null) { note = "게임 뷰 창이 없음"; return false; }
            var prop = view.GetType().GetProperty("selectedSizeIndex", Any);
            if (prop == null) { note = "GameView.selectedSizeIndex 없음"; return false; }
            bool ok = Select(view, prop, index, out note);
            if (ok) note = "목록 " + index + "번";
            return ok;
        }
        catch (Exception e)
        {
            note = e.GetType().Name + ": " + e.Message;
            return false;
        }
    }

    static EditorWindow FindGameView()
    {
        var t = EditorAsm.GetType("UnityEditor.GameView");
        if (t == null) return null;
        var all = Resources.FindObjectsOfTypeAll(t);
        if (all != null && all.Length > 0) return all[0] as EditorWindow;
        return EditorWindow.GetWindow(t, false, null, false);
    }

    static object CurrentGroup(out string why)
    {
        why = "";
        var sizesType = EditorAsm.GetType("UnityEditor.GameViewSizes");
        if (sizesType == null) { why = "GameViewSizes 형식 없음"; return null; }
        var single = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
        var inst = single.GetProperty("instance", Any)?.GetValue(null);
        if (inst == null) { why = "GameViewSizes.instance 없음"; return null; }
        var group = sizesType.GetProperty("currentGroup", Any)?.GetValue(inst);
        if (group == null) { why = "currentGroup 없음"; return null; }
        return group;
    }

    static int FindSize(object group, int w, int h)
    {
        var gt = group.GetType();
        int total = (int)gt.GetMethod("GetTotalCount", Any).Invoke(group, null);
        var get = gt.GetMethod("GetGameViewSize", Any);
        for (int i = 0; i < total; i++)
        {
            var size = get.Invoke(group, new object[] { i });
            if (size == null) continue;
            var st = size.GetType();
            int sw = (int)st.GetProperty("width", Any).GetValue(size);
            int sh = (int)st.GetProperty("height", Any).GetValue(size);
            string type = st.GetProperty("sizeType", Any).GetValue(size).ToString();
            if (sw == w && sh == h && type == "FixedResolution") return i;
        }
        return -1;
    }

    static int AddSize(object group, int w, int h, string label, out string why)
    {
        why = "";
        var sizeType = EditorAsm.GetType("UnityEditor.GameViewSize");
        var enumType = EditorAsm.GetType("UnityEditor.GameViewSizeType");
        if (sizeType == null || enumType == null) { why = "GameViewSize 형식 없음"; return -1; }
        var ctor = sizeType.GetConstructor(Any, null, new[] { enumType, typeof(int), typeof(int), typeof(string) }, null);
        if (ctor == null) { why = "GameViewSize 생성자 없음"; return -1; }
        var size = ctor.Invoke(new object[] { Enum.Parse(enumType, "FixedResolution"), w, h, label });
        var gt = group.GetType();
        var add = gt.GetMethod("AddCustomSize", Any);
        if (add == null) { why = "AddCustomSize 없음"; return -1; }
        add.Invoke(group, new[] { size });
        int found = FindSize(group, w, h);
        if (found < 0) why = "추가했는데 목록에서 못 찾음";
        return found;
    }

    static bool Select(EditorWindow view, PropertyInfo prop, int index, out string why)
    {
        why = "";
        if (prop.CanWrite) prop.SetValue(view, index);
        else
        {
            var m = view.GetType().GetMethod("SizeSelectionCallback", Any);
            if (m == null) { why = "selectedSizeIndex를 쓸 수 없음"; return false; }
            m.Invoke(view, new object[] { index, null });
        }
        view.Repaint();
        int now = (int)prop.GetValue(view);
        if (now != index) { why = "선택이 " + now + "번에 머묾"; return false; }
        return true;
    }
}
#endif
