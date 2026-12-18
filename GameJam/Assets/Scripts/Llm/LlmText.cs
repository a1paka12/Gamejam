using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

// LLM 입력 만들기와 응답 검사. 전부 순수 함수라 UnityEngine 없이 콘솔에서 테스트한다.
// 응답이 어긋나면 null(또는 Failed)을 돌려 부른 쪽이 고정 문구로 가게 한다. 예외는 밖으로 내보내지 않는다.
public static class LlmText
{
    public enum ReactionStatus
    {
        Failed,   // 응답 없음, 파싱 실패, 검사 실패 → 고정 R 줄
        Unusable, // usable=false → 0-2절(인용 없는 고정 R 줄)
        Ok,
    }

    // ---------- 입력 ----------

    // JSON 문자열 리터럴. 한글은 그대로 두고 < >는 \u003c \u003e로 바꿔 플레이어 글이 <input> 태그를 닫지 못하게 한다.
    public static string JsonString(string s)
    {
        var sb = new StringBuilder((s ?? "").Length + 2);
        sb.Append('"');
        foreach (char ch in s ?? "")
        {
            switch (ch)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '<': sb.Append("\\u003c"); break;
                case '>': sb.Append("\\u003e"); break;
                default:
                    if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                    else sb.Append(ch);
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }

    public static string WrapInput(string json) => LlmTuning.InputTagOpen + "\n" + json + "\n" + LlmTuning.InputTagClose;

    // (가) {"task_id", "question", "answer", "quote_max", "picture"(5번만)}. history는 넘기지 않는다.
    public static string BuildReactionInput(int task, string question, string answer, int quoteMax, string picture)
    {
        var sb = new StringBuilder();
        sb.Append("{\"task_id\": ").Append(task.ToString(CultureInfo.InvariantCulture));
        sb.Append(", \"question\": ").Append(JsonString(question ?? ""));
        sb.Append(", \"answer\": ").Append(JsonString(answer ?? ""));
        sb.Append(", \"quote_max\": ").Append(quoteMax.ToString(CultureInfo.InvariantCulture));
        if (!string.IsNullOrEmpty(picture)) sb.Append(", \"picture\": ").Append(JsonString(picture));
        sb.Append('}');
        return WrapInput(sb.ToString());
    }

    // (다) {"story"}
    public static string BuildSummaryInput(string story) => WrapInput("{\"story\": " + JsonString(story ?? "") + "}");

    // ---------- 응답 검사 ----------

    // (가) 응답 → 화면 줄("'구절'라고 쓰셨습니다."). answer는 LLM에 넘긴 답 원문.
    public static ReactionStatus ParseReaction(string reply, string answer, int quoteMax, out string line)
    {
        line = null;
        try
        {
            if (!TryParseObject(reply, out var obj)) return ReactionStatus.Failed;
            if (!obj.TryGetValue("usable", out object u) || !(u is bool usable)) return ReactionStatus.Failed;
            if (!usable) return ReactionStatus.Unusable;
            if (!obj.TryGetValue("quote", out object qo) || !(qo is string q)) return ReactionStatus.Failed;

            string quote = PickQuote(q, answer, quoteMax, LlmTuning.ReactionQuoteMinChars);
            if (quote == null) return ReactionStatus.Failed;
            if (!OutsideQuoteOk(FixedPartOf(LlmTuning.ReactionLineFormat), false)) return ReactionStatus.Failed;

            line = string.Format(LlmTuning.ReactionLineFormat, quote);
            return ReactionStatus.Ok;
        }
        catch (Exception)
        {
            line = null;
            return ReactionStatus.Failed;
        }
    }

    // (다) 응답 → 요약 항목 [근거, 성향]. "없음"이거나 검사에 걸리면 null.
    public static string[] ParseSummary(string reply, string story)
    {
        try
        {
            if (!TryParseObject(reply, out var obj)) return null;
            if (!obj.TryGetValue("kind", out object ko) || !(ko is string kind)) return null;
            string trait = TraitOf(kind.Trim());
            if (trait == null) return null; // 다섯 값 밖이거나 "없음"
            if (!obj.TryGetValue("quote", out object qo) || !(qo is string q)) return null;

            string quote = PickQuote(q, story, LlmTuning.SummaryQuoteMax, LlmTuning.SummaryQuoteMinChars);
            if (quote == null) return null;
            if (!OutsideQuoteOk(FixedPartOf(LlmTuning.SummaryStoryFormat), true)) return null;
            if (!OutsideQuoteOk(trait, false)) return null;

            return new[] { string.Format(LlmTuning.SummaryStoryFormat, quote), trait };
        }
        catch (Exception)
        {
            return null;
        }
    }

    // 갈래 이름 → 성향 문장. "없음"과 목록 밖 값은 null.
    public static string TraitOf(string kind)
    {
        if (string.IsNullOrEmpty(kind)) return null;
        for (int i = 0; i < LlmTuning.SummaryTraits.GetLength(0); i++)
            if (LlmTuning.SummaryTraits[i, 0] == kind) return LlmTuning.SummaryTraits[i, 1];
        return null;
    }

    // 5번 항목을 고정 대체 항목과 합친다. keepFirst면 대체의 첫 항목(13번 기록 수용)을 맨 앞에 그대로 둔다.
    // 합쳐서 max개까지. storyItem이 없으면 null(부른 쪽이 고정 대체 경로로 간다).
    public static List<string[]> MergeSummary(string[] storyItem, List<string[]> fallback, bool keepFirst, int max = 3)
    {
        if (storyItem == null) return null;
        var rest = new List<string[]>();
        if (fallback != null)
            foreach (var it in fallback)
                if (it != null && it.Length >= 2) rest.Add(it);

        var list = new List<string[]>();
        if (keepFirst && rest.Count > 0)
        {
            list.Add(rest[0]);
            rest.RemoveAt(0);
        }
        list.Add(storyItem);
        list.AddRange(rest);
        if (list.Count > max) list.RemoveRange(max, list.Count - max);
        return list;
    }

    // LLM이 고른 구절을 원문에 맞춰 검사하고 다듬는다. 못 쓰면 null.
    // 1) 앞뒤 공백·따옴표와 끝 문장부호를 뗀다 2) 원문에 어절 단위로 그대로 있어야 한다
    // 3) max자를 넘으면 버리지 않고 어절 경계에서 자른다 4) minChars 미만, 자모뿐, 패드립이면 버린다
    public static string PickQuote(string rawQuote, string source, int max, int minChars)
    {
        string q = CleanQuote(Collapse(rawQuote));
        if (q.Length == 0) return null;
        if (!IsWordAlignedSubstring(Collapse(source), q)) return null;
        if (max > 0 && q.Length > max) q = CleanQuote(CutAtWord(q, max));
        if (VisibleLength(q) < minChars) return null;
        if (!HasNonJamoLetter(q)) return null;
        if (HasExtraBanned(q)) return null;
        return q;
    }

    // 앞뒤 공백, 감싼 따옴표·괄호, 끝 문장부호(. , ! ? … ~ 등)를 뗀다.
    public static string CleanQuote(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        int start = 0, end = s.Length;
        while (start < end && IsTrimLead(s[start])) start++;
        while (end > start && IsTrimTail(s[end - 1])) end--;
        return s.Substring(start, end - start);
    }

    static bool IsTrimLead(char ch) => char.IsWhiteSpace(ch) || "'\"‘’“”「」『』<>()[]".IndexOf(ch) >= 0;

    static bool IsTrimTail(char ch) =>
        char.IsWhiteSpace(ch) || ".,!?…~·;:'\"‘’“”「」『』<>()[]。、".IndexOf(ch) >= 0;

    // max자 안에서 어절 경계로 자른다. 첫 어절부터 max를 넘으면 ""(어절 가운데를 자르지 않는다).
    public static string CutAtWord(string s, int max)
    {
        if (string.IsNullOrEmpty(s) || max <= 0) return "";
        if (s.Length <= max) return s;
        if (s[max] == ' ') return s.Substring(0, max).TrimEnd();
        int cut = s.LastIndexOf(' ', max - 1);
        return cut <= 0 ? "" : s.Substring(0, cut).TrimEnd();
    }

    // quote가 source 안에 글자 그대로 있고, 앞뒤가 어절 경계(처음·끝·공백·문장부호)인가.
    public static bool IsWordAlignedSubstring(string source, string quote)
    {
        if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(quote)) return false;
        int from = 0;
        while (from <= source.Length - quote.Length)
        {
            int at = source.IndexOf(quote, from, StringComparison.Ordinal);
            if (at < 0) return false;
            int after = at + quote.Length;
            bool startOk = at == 0 || !char.IsLetterOrDigit(source[at - 1]);
            bool endOk = after >= source.Length || !char.IsLetterOrDigit(source[after]);
            if (startOk && endOk) return true;
            from = at + 1;
        }
        return false;
    }

    // ---------- 거르기 보강 ----------

    // TextFilter.BannedWords에 없는 패드립("니 엄마", "느금" 등)이 있나.
    public static bool HasExtraBanned(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string compact = LettersOnly(raw);
        foreach (var w in LlmTuning.ExtraBannedAnywhere)
            if (compact.IndexOf(w, StringComparison.Ordinal) >= 0) return true;

        var words = new List<string>();
        foreach (var part in Collapse(raw).Split(' '))
        {
            string w = LettersOnly(part);
            if (w.Length > 0) words.Add(w);
        }
        for (int i = 0; i < words.Count; i++)
        {
            string one = words[i];
            string two = i + 1 < words.Count ? one + words[i + 1] : one;
            foreach (var b in LlmTuning.ExtraBannedWordStart)
            {
                if (one.StartsWith(b, StringComparison.Ordinal)) return true;
                if (two.StartsWith(b, StringComparison.Ordinal)) return true;
            }
        }
        return false;
    }

    // ---------- LLM 출력 BANNED 검사 (10절, 어절 기준) ----------

    static readonly Regex TaskNumber = new Regex("(?<![0-9])(1[0-4]|[1-9])번", RegexOptions.CultureInvariant);

    // 형식 문자열에서 인용 자리('{0}')를 뺀 고정 글자.
    public static string FixedPartOf(string format) => (format ?? "").Replace("'{0}'", " ");

    // 인용 밖 글자가 BANNED·기호·숫자 규칙을 지키나. allowTaskNumbers면 "5번" 같은 과제 번호만 허용한다.
    public static bool OutsideQuoteOk(string text, bool allowTaskNumbers)
    {
        if (string.IsNullOrEmpty(text)) return true;
        if (text.IndexOf('!') >= 0 || text.IndexOf('?') >= 0 || text.IndexOf('…') >= 0 || text.Contains("...")) return false;
        foreach (char ch in text)
            if (char.IsSurrogate(ch) || (ch >= '\u2600' && ch <= '\u27BF')) return false;

        string digits = allowTaskNumbers ? TaskNumber.Replace(text, "") : text;
        foreach (char ch in digits)
            if (ch >= '0' && ch <= '9') return false;

        foreach (var part in Collapse(text).Split(' '))
        {
            string w = TrimMarks(part);
            if (w.Length == 0) continue;
            foreach (var b in LlmTuning.BannedStarts)
                if (w.StartsWith(b, StringComparison.OrdinalIgnoreCase)) return false;
            foreach (var b in LlmTuning.BannedEnds)
                if (w.EndsWith(b, StringComparison.Ordinal)) return false;
            foreach (var b in LlmTuning.BannedExact)
                if (w == b) return false;
            foreach (var b in LlmTuning.BannedInside)
                if (w.IndexOf(b, StringComparison.Ordinal) >= 0) return false;
        }
        return true;
    }

    // ---------- JSON (평평한 응답 하나) ----------

    // 응답 글에서 JSON 객체 하나를 읽는다. 앞뒤 공백과 ``` 울타리만 허용하고 나머지 군더더기가 있으면 실패.
    public static bool TryParseObject(string text, out Dictionary<string, object> obj)
    {
        obj = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string s = StripFence(text.Trim());
        try
        {
            var p = new JsonReader(s);
            p.SkipWs();
            if (!(p.ReadValue() is Dictionary<string, object> d)) return false;
            p.SkipWs();
            if (!p.AtEnd) return false;
            obj = d;
            return true;
        }
        catch (Exception)
        {
            obj = null;
            return false;
        }
    }

    static string StripFence(string s)
    {
        if (!s.StartsWith("```", StringComparison.Ordinal)) return s;
        int nl = s.IndexOf('\n');
        if (nl < 0) return s;
        string body = s.Substring(nl + 1).TrimEnd();
        if (body.EndsWith("```", StringComparison.Ordinal)) body = body.Substring(0, body.Length - 3);
        return body.Trim();
    }

    sealed class JsonReader
    {
        readonly string s;
        int i;
        int depth;

        public JsonReader(string text) { s = text; }

        public bool AtEnd => i >= s.Length;

        public void SkipWs()
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        char Peek() => i < s.Length ? s[i] : throw new FormatException("끝");

        void Expect(char c)
        {
            if (Peek() != c) throw new FormatException("기대 " + c);
            i++;
        }

        public object ReadValue()
        {
            SkipWs();
            char c = Peek();
            if (c == '{') return ReadObject();
            if (c == '[') return ReadArray();
            if (c == '"') return ReadString();
            if (Match("true")) return true;
            if (Match("false")) return false;
            if (Match("null")) return null;
            return ReadNumber();
        }

        bool Match(string word)
        {
            if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) return false;
            i += word.Length;
            return true;
        }

        Dictionary<string, object> ReadObject()
        {
            if (++depth > 16) throw new FormatException("깊음");
            Expect('{');
            var d = new Dictionary<string, object>();
            SkipWs();
            if (Peek() == '}') { i++; depth--; return d; }
            while (true)
            {
                SkipWs();
                string key = ReadString();
                SkipWs();
                Expect(':');
                d[key] = ReadValue();
                SkipWs();
                if (Peek() == ',') { i++; continue; }
                Expect('}');
                depth--;
                return d;
            }
        }

        List<object> ReadArray()
        {
            if (++depth > 16) throw new FormatException("깊음");
            Expect('[');
            var list = new List<object>();
            SkipWs();
            if (Peek() == ']') { i++; depth--; return list; }
            while (true)
            {
                list.Add(ReadValue());
                SkipWs();
                if (Peek() == ',') { i++; continue; }
                Expect(']');
                depth--;
                return list;
            }
        }

        string ReadString()
        {
            Expect('"');
            var sb = new StringBuilder();
            while (true)
            {
                char c = Peek();
                i++;
                if (c == '"') return sb.ToString();
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                char e = Peek();
                i++;
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("\\u");
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: throw new FormatException("이스케이프");
                }
            }
        }

        object ReadNumber()
        {
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (i == start) throw new FormatException("값");
            return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }

    // ---------- 글자 도우미 ----------

    public static string Collapse(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        bool space = false;
        foreach (char ch in s)
        {
            if (char.IsWhiteSpace(ch))
            {
                space = sb.Length > 0;
                continue;
            }
            if (space) sb.Append(' ');
            space = false;
            sb.Append(ch);
        }
        return sb.ToString();
    }

    static int VisibleLength(string s)
    {
        int n = 0;
        foreach (char ch in s ?? "") if (!char.IsWhiteSpace(ch)) n++;
        return n;
    }

    static bool IsJamo(char ch) => (ch >= '\u3131' && ch <= '\u318E') || (ch >= '\u1100' && ch <= '\u11FF');

    static bool HasNonJamoLetter(string s)
    {
        foreach (char ch in s ?? "")
            if (char.IsLetterOrDigit(ch) && !IsJamo(ch)) return true;
        return false;
    }

    static string LettersOnly(string raw)
    {
        var sb = new StringBuilder((raw ?? "").Length);
        foreach (char ch in raw ?? "")
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    static string TrimMarks(string w)
    {
        int a = 0, b = w.Length;
        while (a < b && !char.IsLetterOrDigit(w[a])) a++;
        while (b > a && !char.IsLetterOrDigit(w[b - 1])) b--;
        return w.Substring(a, b - a);
    }
}
