using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// 넣어 둔 글꼴(IBM Plex, Noto Serif, Neo둥근모 Pro)의 임포트 설정을 맞춘다: 동적 글꼴, 글꼴 데이터 포함, 없는 글자는 프로젝트 안의 다른 글꼴로 넘어가게.
// 고정폭(IBM Plex Mono)에는 한글이 없어서, 이 설정이 없으면 한글이 운영체제 글꼴로 나온다.
[InitializeOnLoad]
static class FontSetup
{
    const string Dir = "Assets/Resources/Fonts/";
    const string Sans = "IBMPlexSansKR-Regular.ttf";
    const string SansBold = "IBMPlexSansKR-SemiBold.ttf";
    const string Mono = "IBMPlexMono-Regular.ttf";
    const string Serif = "NotoSerifKR-SemiBold.otf";
    const string Pixel = "NeoDunggeunmoPro-Regular.ttf"; // 본편 HUD 글꼴. 없는 글자는 IBM Plex Sans KR → 시스템 글꼴

    static FontSetup() { EditorApplication.delayCall += Apply; }

    [MenuItem("Tools/심사/글꼴 설정 맞추기")]
    static void Apply()
    {
        var sans = AssetDatabase.LoadAssetAtPath<Font>(Dir + Sans);
        var serif = AssetDatabase.LoadAssetAtPath<Font>(Dir + Serif);
        if (sans == null) return; // 글꼴이 아직 없다

        Set(Sans, serif);
        Set(SansBold, sans, serif);
        Set(Mono, sans, serif);
        Set(Serif, sans);
        Set(Pixel, sans);
    }

    static void Set(string file, params Font[] fallbacks)
    {
        var imp = AssetImporter.GetAtPath(Dir + file) as TrueTypeFontImporter;
        if (imp == null) return;

        var refs = new List<Font>();
        var names = new List<string>();
        foreach (var f in fallbacks)
        {
            if (f == null) continue;
            refs.Add(f);
            if (f.fontNames != null && f.fontNames.Length > 0) names.Add(f.fontNames[0]);
        }
        names.Add("Apple SD Gothic Neo");
        names.Add("Malgun Gothic");

        bool same = imp.fontTextureCase == FontTextureCase.Dynamic && imp.includeFontData
                    && SameNames(imp.fontNames, names) && SameRefs(imp.fontReferences, refs);
        if (same) return;

        imp.fontTextureCase = FontTextureCase.Dynamic;
        imp.includeFontData = true;
        imp.fontNames = names.ToArray();
        imp.fontReferences = refs.ToArray();
        imp.SaveAndReimport();
        Debug.Log("[FontSetup] " + file + " 설정을 맞췄다. 대체: " + string.Join(", ", names));
    }

    static bool SameNames(string[] a, List<string> b)
    {
        if (a == null || a.Length != b.Count) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static bool SameRefs(Font[] a, List<Font> b)
    {
        if (a == null || a.Length != b.Count) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }
}
