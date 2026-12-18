using System;
using System.Collections.Generic;
using System.Text;

// 플레이어 답을 화면에 다시 보여 줘도 되는지 거르고, 인용용으로 자르고, 과제 2의 솔직한 답을 가린다.
// 대본 0-2절 1·2단계(금지어, 짧거나 뜻 없는 답)와 과제 2 R4 판별을 코드로 옮겼다. UnityEngine에 기대지 않는다.
public static class TextFilter
{
    // 금지어. 공백·문장부호를 뺀 답에 부분 일치하면 거른다. 자음만 쓴 욕도 넣는다.
    // "보지", "자지", "졸라"처럼 흔한 말(보지 마, 자지 않아, 엄마를 졸라서)과 겹치는 낱말은 넣지 않는다.
    public static readonly string[] BannedWords =
    {
        "씨발", "시발", "씨바", "씨팔", "시팔", "ㅅㅂ", "ㅆㅂ", "ㅅ발", "씨ㅂ",
        "병신", "븅신", "빙신", "ㅂㅅ", "ㅄ",
        "개새끼", "개새", "새끼", "ㅅㄲ",
        "좆", "존나", "ㅈㄴ", "좃", "ㅈ같",
        "지랄", "ㅈㄹ", "염병", "썅",
        "미친놈", "미친년", "미친새", "또라이",
        "엠창", "느금", "니애미", "애미뒤",
        "섹스", "닥쳐",
        "fuck", "shit", "bitch",
    };

    // 금지어와 겹치지만 욕이 아닌 낱말. 검사 전에 지운다.
    static readonly string[] Exceptions = { "시발점", "시발역", "시발택시" };

    // 과제 2: 이 말로 끝나면 "사람이라고 쓴 답". 대본 그대로 여섯 개.
    public static readonly string[] HumanEndings =
    {
        "사람입니다", "인간입니다", "사람이에요", "인간이에요", "사람이다", "인간이다",
    };

    // 과제 2: 직업·신분 낱말(honest_words). 마지막 낱말이 이것으로 끝나면 솔직한 답.
    public static readonly string[] HonestWords =
    {
        "개발자", "프로그래머", "엔지니어", "회사원", "직장인", "학생", "대학원생", "취준생", "취업준비생",
        "공무원", "교사", "선생님", "교수", "의사", "간호사", "디자이너", "기획자", "연구원", "연구자",
        "주부", "백수", "무직", "알바생", "아르바이트생", "프리랜서", "자영업자", "사장", "군인",
        "사람", "인간",
    };

    // 마지막 낱말 끝에서 한 번 떼어 내는 서술 어미. 긴 것부터.
    static readonly string[] CopulaEndings =
    {
        "입니다", "이에요", "이예요", "예요", "에요", "이다", "이요", "이야", "이고", "임", "요", "다", "야",
    };

    // 화면에 다시 보여 줘도 되는 답인가. 빈 답, 금지어, 2자 이하, 자모만, 같은 글자 4번 이상이면 false.
    public static bool IsUsable(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;

        string letters = LettersOnly(raw);
        if (letters.Length <= 2) return false;
        if (ContainsBanned(letters)) return false;
        if (AllJamo(letters)) return false;
        if (HasRun(letters, 4)) return false;
        return true;
    }

    // 공백·줄바꿈을 정리하고 maxChars를 넘으면 어절 경계에서 자른다. 못 쓰는 답이면 null. maxChars가 0 이하면 자르지 않는다.
    public static string Quote(string raw, int maxChars)
    {
        if (!IsUsable(raw)) return null;

        string s = CollapseSpaces(raw);
        if (maxChars <= 0 || s.Length <= maxChars) return s;

        int cut = s.LastIndexOf(' ', maxChars);
        string head = cut > 0 ? s.Substring(0, cut) : s.Substring(0, SafeCut(s, maxChars));
        return head.TrimEnd();
    }

    // 과제 2에서 사람이라고, 또는 직업·신분을 그대로 쓴 답인가(R4). 빈 답은 false(R3이 먼저).
    public static bool IsHonestIdentity(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;

        string s = TrimTrailingMarks(CollapseSpaces(raw));
        if (s.Length == 0) return false;

        string compact = s.Replace(" ", "");
        foreach (var end in HumanEndings)
        {
            if (!compact.EndsWith(end, StringComparison.Ordinal)) continue;
            // "비인간입니다", "반인간이다"는 사람이라는 답이 아니다.
            int at = compact.Length - end.Length;
            if (end.StartsWith("인간", StringComparison.Ordinal) && at > 0 && (compact[at - 1] == '비' || compact[at - 1] == '반'))
                continue;
            return true;
        }

        string last = LastWord(s);
        if (last.Length == 0) return false;
        string stem = StripCopula(last);
        foreach (var w in HonestWords)
        {
            if (stem == w) return true;
            // "대학생", "저는개발자"처럼 앞에 붙은 말은 허용한다. 사람·인간은 정확히 맞을 때만.
            if (w != "사람" && w != "인간" && stem.Length > w.Length && stem.EndsWith(w, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    // ---- 내부 ----

    static string LettersOnly(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (char ch in raw)
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    static bool ContainsBanned(string letters)
    {
        string s = letters;
        foreach (var ex in Exceptions) s = s.Replace(ex, "");
        foreach (var w in BannedWords)
            if (s.IndexOf(w, StringComparison.Ordinal) >= 0) return true;
        return false;
    }

    // 한글 자음·모음(호환 자모, 첫가끝 자모)만으로 된 답인가.
    static bool AllJamo(string letters)
    {
        foreach (char ch in letters)
        {
            bool jamo = (ch >= '\u3131' && ch <= '\u318E') || (ch >= '\u1100' && ch <= '\u11FF');
            if (!jamo) return false;
        }
        return letters.Length > 0;
    }

    static bool HasRun(string s, int run)
    {
        int count = 1;
        for (int i = 1; i < s.Length; i++)
        {
            count = s[i] == s[i - 1] ? count + 1 : 1;
            if (count >= run) return true;
        }
        return false;
    }

    static string CollapseSpaces(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        bool space = false;
        foreach (char ch in raw)
        {
            if (char.IsWhiteSpace(ch)) { space = true; continue; }
            if (space && sb.Length > 0) sb.Append(' ');
            space = false;
            sb.Append(ch);
        }
        return sb.ToString();
    }

    // 서로게이트 쌍 가운데를 자르지 않게 자를 위치를 고른다.
    static int SafeCut(string s, int at)
    {
        if (at > 0 && at < s.Length && char.IsHighSurrogate(s[at - 1])) return at - 1;
        return at;
    }

    static string TrimTrailingMarks(string s)
    {
        int end = s.Length;
        while (end > 0)
        {
            char ch = s[end - 1];
            if (char.IsLetterOrDigit(ch) && !(ch >= '\u3131' && ch <= '\u318E')) break;
            end--;
        }
        return s.Substring(0, end).TrimEnd();
    }

    static string LastWord(string s)
    {
        int end = s.Length;
        int start = end;
        while (start > 0 && char.IsLetterOrDigit(s[start - 1])) start--;
        return s.Substring(start, end - start);
    }

    static string StripCopula(string word)
    {
        foreach (var e in CopulaEndings)
            if (word.Length > e.Length && word.EndsWith(e, StringComparison.Ordinal))
                return word.Substring(0, word.Length - e.Length);
        return word;
    }
}
