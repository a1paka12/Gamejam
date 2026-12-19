using UnityEngine;

// 화면 글꼴. 역할별로 꺼내 쓴다.
// 글꼴 파일은 Assets/Resources/Fonts/ 에 있다(출처·라이선스는 Fonts/licenses/README.txt).
// 파일을 못 읽으면 운영체제 글꼴로 대신하고, 경고는 글꼴마다 한 번만 찍는다.
// 에디터 메뉴로 씬을 만들 때(플레이 모드가 아닐 때)도 불린다. Resources.Load 는 그때도 된다.
// [약속] 아래 공개 항목의 이름과 모양은 다른 코드가 쓰고 있으니 바꾸지 않는다. 속은 자유롭게 채운다.
public static class UiFonts
{
    // 글꼴 이름(이름 표의 family). Font.fontNames 대체 목록에 쓴다.
    const string SansKrFamily = "IBM Plex Sans KR";
    const string SerifKrFamily = "Noto Serif KR";

    // 운영체제 한글 글꼴. 프로젝트 글꼴로 대체가 안 될 때 마지막으로 기댄다.
    static readonly string[] OsKorean = { "Apple SD Gothic Neo", "Malgun Gothic", "Noto Sans CJK KR" };

    // 글꼴 하나를 한 번만 읽어 두는 칸.
    sealed class Slot
    {
        readonly string path;
        readonly string[] fallbackNames;
        Font font;
        bool missing;

        public Slot(string path, params string[] fallbackNames)
        {
            this.path = path;
            this.fallbackNames = fallbackNames;
        }

        public Font Get()
        {
            // 에디터에서 에셋이 내려가면(fake null) 다시 읽는다.
            if (font != null) return font;
            if (!missing)
            {
                font = Resources.Load<Font>(path);
                if (font != null)
                {
                    ApplyFallbacks(font, fallbackNames);
                    return font;
                }
                missing = true;
                Debug.LogWarning($"[UiFonts] Resources/{path} 글꼴을 찾지 못해 운영체제 글꼴로 대신합니다.");
            }
            return OsFallback;
        }
    }

    // 이 글꼴에 없는 글자를 찾을 때 Unity 가 차례로 뒤질 이름들.
    // 같은 목록이면 다시 넣지 않는다(에디터에서 불필요하게 글꼴을 건드리지 않게).
    static void ApplyFallbacks(Font font, string[] names)
    {
        if (names == null || names.Length == 0) return;
        var current = font.fontNames;
        if (current != null && current.Length == names.Length)
        {
            bool same = true;
            for (int i = 0; i < names.Length && same; i++) same = current[i] == names[i];
            if (same) return;
        }
        font.fontNames = names;
    }

    static string[] With(params string[] first)
    {
        var all = new string[first.Length + OsKorean.Length];
        first.CopyTo(all, 0);
        OsKorean.CopyTo(all, first.Length);
        return all;
    }

    // 본문: 한자·π·≈ 같은 빠진 글자는 명조(한자 있음) → 운영체제 글꼴 순.
    static readonly Slot body = new Slot("Fonts/IBMPlexSansKR-Regular",
        With(SerifKrFamily, "NotoSerifKR-SemiBold"));
    static readonly Slot bodyBold = new Slot("Fonts/IBMPlexSansKR-SemiBold",
        With(SansKrFamily, SerifKrFamily, "NotoSerifKR-SemiBold"));
    // 고정폭: 한글이 없으니 한글은 본문 글꼴로.
    static readonly Slot mono = new Slot("Fonts/IBMPlexMono-Regular",
        With(SansKrFamily, "IBMPlexSansKR-Regular"));
    // 명조: 없는 글자는 본문 글꼴로.
    static readonly Slot serif = new Slot("Fonts/NotoSerifKR-SemiBold",
        With(SansKrFamily, "IBMPlexSansKR-Regular"));

    static Font osFallback;

    static Font OsFallback
    {
        get
        {
            if (osFallback == null)
                osFallback = Font.CreateDynamicFontFromOSFont(
                    new[] { "Apple SD Gothic Neo", "Malgun Gothic", "Noto Sans CJK KR", "Arial" }, 32);
            return osFallback;
        }
    }

    // 본문(질문, 자막, 버튼).
    public static Font Body => body.Get();
    // 본문 굵게(질문 제목 등).
    public static Font BodyBold => bodyBold.Get();
    // 고정폭(양식 번호, 진행 표시, 기록 줄, 타이머, 작은 꼬리표).
    public static Font Mono => mono.Get();
    // 명조(양식 제목, 판정 제목).
    public static Font Serif => serif.Get();
}
