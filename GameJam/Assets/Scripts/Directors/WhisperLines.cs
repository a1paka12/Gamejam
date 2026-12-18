using System.Collections.Generic;

// 13번부터 랙과 가장자리 조각에 섞을 플레이어의 말을 장부에서 고른다(대본 11·12절, world 4절).
// 화면에 다시 내는 글은 모두 TextFilter를 거친다(0-2절 1·2단계). UnityEngine에 기대지 않는다.
// 반응 LLM이 쓸 수 없다고 본 답(TextLog.Usable == false)은 그 과제의 답도 지운 글도 쓰지 않는다.
public static class WhisperLines
{
    // 랙에 섞는 플레이어 말 수와 길이(대본 12절: 두 자리, 20자에서 어절 경계).
    public const int RackPlayerCount = 2;
    public const int RackQuoteMax = 20;

    // 가장자리 조각 길이(대본 11절: 앞 6~10자, 어절 경계). 조각은 3자 이상.
    public const int FragmentMin = 6;
    public const int FragmentMax = 10;
    const int FragmentFloor = 3;

    // 지운 글을 볼 과제 번호. 번호가 뒤인 것부터 본다.
    static readonly int[] ErasedOrder = { 13, 12, 10, 7, 5, 3, 2 };

    // 랙에 섞을 줄. 지운 글(번호가 뒤인 과제부터) 먼저, 모자라면 5번 첫 문장, 7번 답 순으로 최대 두 줄.
    // 걸러진 지운 글은 건너뛰고 다음 후보로 넘어간다. ledger가 null이면 빈 목록.
    public static List<string> RackPlayerLines(RunLedger ledger)
    {
        var list = new List<string>();
        if (ledger == null) return list;

        foreach (int task in ErasedOrder)
        {
            if (list.Count >= RackPlayerCount) break;
            var log = ledger.TextOf(task);
            if (log == null || !log.Usable) continue;
            AddDistinct(list, TextFilter.Quote(log.Erased, RackQuoteMax));
        }

        if (list.Count < RackPlayerCount)
        {
            var story = ledger.TextOf(5);
            if (story != null && story.Usable && !story.Blank)
                AddDistinct(list, TextFilter.Quote(TextUtil.FirstSentences(story.Answer, 1), RackQuoteMax));
        }
        if (list.Count < RackPlayerCount)
        {
            var reason = ledger.TextOf(7);
            if (reason != null && reason.Usable && !reason.Blank)
                AddDistinct(list, TextFilter.Quote(reason.Answer, RackQuoteMax));
        }

        if (list.Count > RackPlayerCount) list.RemoveRange(RackPlayerCount, list.Count - RackPlayerCount);
        return list;
    }

    // 가장자리 조각으로 쓸 플레이어 말. 지운 글(번호가 뒤인 과제부터) 먼저, 그다음 5번, 7번, 2번 답.
    // 각각 앞 6~10자를 어절 경계에서 자르고 끝 문장부호를 뗀다. 없으면 빈 목록(부른 쪽이 목록 조각으로 간다).
    public static List<string> EdgePlayerFragments(RunLedger ledger)
    {
        var list = new List<string>();
        if (ledger == null) return list;

        foreach (int task in ErasedOrder)
        {
            var log = ledger.TextOf(task);
            if (log != null && log.Usable) AddDistinct(list, Fragment(log.Erased));
        }
        foreach (int task in new[] { 5, 7, 2 })
        {
            var log = ledger.TextOf(task);
            if (log != null && log.Usable && !log.Blank) AddDistinct(list, Fragment(log.Answer));
        }
        return list;
    }

    // 걸러지지 않은 글이면 앞 6~10자 조각을, 아니면 null을 돌려준다.
    // 10자 안에 6자 이상 되는 어절 경계가 있으면 거기서, 없으면 10자에서 자른다(대본 조각처럼 낱말 중간에서 끊긴다).
    public static string Fragment(string raw)
    {
        string s = TextFilter.Quote(raw, 0);
        if (s == null) return null;

        string cut;
        if (s.Length <= FragmentMax) cut = s;
        else
        {
            int sp = s.LastIndexOf(' ', FragmentMax);
            if (sp >= FragmentMin) cut = s.Substring(0, sp);
            else
            {
                int at = FragmentMax;
                if (char.IsHighSurrogate(s[at - 1])) at--;
                cut = s.Substring(0, at);
            }
        }

        cut = TrimEndMarks(cut);
        return cut.Length >= FragmentFloor ? cut : null;
    }

    // 조각은 문장이 끝나지 않는다. 끝의 마침표·물음표·느낌표·쉼표·말줄임표와 공백을 뗀다.
    static string TrimEndMarks(string s)
    {
        int end = s.Length;
        while (end > 0)
        {
            char ch = s[end - 1];
            if (char.IsWhiteSpace(ch) || ch == '.' || ch == '?' || ch == '!' || ch == ',' || ch == '…' ||
                ch == '。' || ch == '~' || ch == '"' || ch == '\'')
                end--;
            else break;
        }
        return s.Substring(0, end);
    }

    static void AddDistinct(List<string> list, string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return;
        s = s.Trim();
        if (!list.Contains(s)) list.Add(s);
    }
}
