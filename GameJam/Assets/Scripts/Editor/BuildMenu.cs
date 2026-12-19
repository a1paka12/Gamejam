using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// 실행 파일 만들기. 메뉴(Tools > 심사 > 빌드)와 명령줄(-executeMethod BuildMenu.Windows / BuildMenu.Mac) 양쪽에서 쓴다.
// 씬은 Play 하나만 넣는다. 결과는 GameJam/Builds/ 아래에 생기고 저장소에는 올리지 않는다.
public static class BuildMenu
{
    const string Scene = "Assets/Scenes/Play.unity";
    const string ExeName = "IAmNotHuman";

    [MenuItem("Tools/심사/빌드/Windows (64비트)")]
    public static void Windows() => Build(BuildTarget.StandaloneWindows64, "Builds/Windows/" + ExeName + ".exe");

    [MenuItem("Tools/심사/빌드/Mac")]
    public static void Mac() => Build(BuildTarget.StandaloneOSX, "Builds/Mac/" + ExeName + ".app");

    static void Build(BuildTarget target, string path)
    {
        if (!File.Exists(Scene))
        {
            Fail("씬이 없습니다: " + Scene + " (Tools > 심사 > 맵에 심사 붙이기로 먼저 만든다)");
            return;
        }
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
        {
            Fail(target + " 빌드 모듈이 이 에디터에 없습니다. Unity Hub에서 모듈을 추가한다.");
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var opt = new BuildPlayerOptions
        {
            scenes = new[] { Scene },
            locationPathName = path,
            target = target,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None,
        };
        BuildReport report = BuildPipeline.BuildPlayer(opt);
        BuildSummary s = report.summary;
        string line = "[Build] " + target + " " + s.result + ", " + (s.totalSize / (1024 * 1024)) + "MB, "
            + s.totalTime.TotalSeconds.ToString("0") + "초, 오류 " + s.totalErrors + ", 경고 " + s.totalWarnings + " → " + path;
        if (s.result == BuildResult.Succeeded) Debug.Log(line);
        else Fail(line);
    }

    static void Fail(string msg)
    {
        Debug.LogError(msg);
        if (Application.isBatchMode) EditorApplication.Exit(1);
    }
}
