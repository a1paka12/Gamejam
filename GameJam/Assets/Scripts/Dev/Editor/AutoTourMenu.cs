#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

// 자동 둘러보기 메뉴. 표시(EditorPrefs)를 켜고 지금 열린 씬으로 플레이한다. 끄기 전까지 플레이할 때마다 돈다.
static class AutoTourMenu
{
    const string Root = "Tools/심사/";

    [MenuItem(Root + "자동 둘러보기 시작", false, 100)]
    static void StartTour()
    {
        EditorPrefs.SetBool(AutoTour.PrefOn, true);
        if (EditorApplication.isPlaying) AutoTour.Begin();
        else EditorApplication.isPlaying = true;
    }

    [MenuItem(Root + "자동 둘러보기 끄기", false, 101)]
    static void StopTour()
    {
        EditorPrefs.DeleteKey(AutoTour.PrefOn);
        if (EditorApplication.isPlaying) AutoTour.End();
        Debug.Log("[AutoTour] 꺼짐");
    }

    [MenuItem(Root + "자동 둘러보기 끄기", true)]
    static bool StopTourValid() => EditorPrefs.GetBool(AutoTour.PrefOn, false) || AutoTour.Current != null;

    [MenuItem(Root + "자동 둘러보기 마지막 폴더 열기", false, 102)]
    static void OpenLast()
    {
        string f = EditorPrefs.GetString(AutoTour.PrefLastFolder, "");
        if (!string.IsNullOrEmpty(f) && Directory.Exists(f)) EditorUtility.RevealInFinder(f);
        else Debug.Log("[AutoTour] 아직 캡처 폴더가 없습니다.");
    }

    [MenuItem(Root + "자동 둘러보기 배속/1배", false, 120)] static void Speed1() => SetSpeed(1f);
    [MenuItem(Root + "자동 둘러보기 배속/2배", false, 121)] static void Speed2() => SetSpeed(2f);
    [MenuItem(Root + "자동 둘러보기 배속/4배", false, 122)] static void Speed4() => SetSpeed(4f);

    [MenuItem(Root + "자동 둘러보기 배속/1배", true)] static bool Speed1Valid() => Check(Root + "자동 둘러보기 배속/1배", 1f);
    [MenuItem(Root + "자동 둘러보기 배속/2배", true)] static bool Speed2Valid() => Check(Root + "자동 둘러보기 배속/2배", 2f);
    [MenuItem(Root + "자동 둘러보기 배속/4배", true)] static bool Speed4Valid() => Check(Root + "자동 둘러보기 배속/4배", 4f);

    [MenuItem(Root + "자동 둘러보기 계획표 기본값으로", false, 140)]
    static void ResetPlan()
    {
        EditorPrefs.DeleteKey(AutoTour.PrefPlan);
        Debug.Log("[AutoTour] 맵 과제 계획표: " + AutoTour.DefaultPlan +
                  "  (바꾸려면 EditorPrefs \"" + AutoTour.PrefPlan + "\"에 같은 형식으로 넣는다)");
    }

    static void SetSpeed(float s)
    {
        EditorPrefs.SetFloat(AutoTour.PrefSpeed, s);
        if (AutoTour.Current != null) Time.timeScale = s;
    }

    static bool Check(string path, float s)
    {
        Menu.SetChecked(path, Mathf.Approximately(EditorPrefs.GetFloat(AutoTour.PrefSpeed, 1f), s));
        return true;
    }
}
#endif
