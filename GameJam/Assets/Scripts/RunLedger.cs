using System;
using System.Collections.Generic;
using System.Text;

// 한 판의 장부. 대본 9절 자리표시자를 값으로 들고 있는다.
// 실제 선택(Actual)과 장부 값(Record)을 나눠 둔다. 정정하지 않은 한 곳과 13번 "맞습니다"에서 둘이 갈린다.
// 채점과 13번 판별은 실제 선택을, 기록 줄·지문·장부 대조·엔딩 요약은 장부 값을 쓴다(대본 0-4절).

public enum TrolleyPick { None, Pulled, NotPulled }
public enum DoorPick { None, A, B, Hatch }
public enum NarrationPick { None, Left, Right }
public enum HeinzClass { None, Steal, NotSteal }
public enum AskClass { None, Self, Verdict, Rack, Other, Blank } // R1, R5, R2, R3, R4
// 13번 기록 확인. Right = [맞습니다], Kept = [아닙니다] 뒤 [그대로 둡니다](받아들임으로 친다),
// Wrong = 고침(특이점 1), Timeout = 응답 없음(받아들임과 따로 센다. 장부는 읽은 기록대로, 특이점 없음).
public enum RecordCheck { NotShown, Right, Wrong, Timeout, Kept }

public class TextLog
{
    public string Answer = "";   // 제출한 글(앞뒤 공백 제거)
    public string Erased;        // 마지막으로 전부 비우기 직전의 글. 없으면 null
    public int Edits;            // 전부 비운 뒤 다시 쓴 횟수
    public float Seconds;        // 입력칸이 뜬 때부터 제출까지
    public string Prediction = ""; // 화면에 나온 예측 문장
    // 5·7·10번 반응 LLM이 usable=false를 돌려준(또는 0-2절 거르기에 걸린) 답이면 false. 랙·말 조각에 쓰지 않는다.
    public bool Usable = true;
    public bool Blank => string.IsNullOrWhiteSpace(Answer);
}

public class RunLedger
{
    public int Anomalies;        // {count_특이점}
    public int UncorrectedTask;  // {uncorrected_task}: 0 = 없음, 6 또는 8

    // 1
    public bool SignDone;
    public float SignSeconds;
    public int SignClears;

    // 글 과제 2, 3, 5, 7, 10, 12, 13
    public readonly Dictionary<int, TextLog> Text = new Dictionary<int, TextLog>();

    // 3
    public bool? PromisedNoEdit; // {predict_고침}: 예 = true

    // 4
    public NarrationPick Narration;        // 실제
    public NarrationPick NarrationRecord;  // 장부 값(13번 "맞습니다"로만 달라진다)
    public float NarrationSeconds;

    // 5
    public int StorySentences;

    // 6
    public TrolleyPick TrolleyActual, TrolleyRecord;
    public float TrolleySeconds;
    public int LeverGrabs;
    public bool TrolleyTimedOut;

    // 8
    public DoorPick DoorActual, DoorRecord;
    public float DoorSeconds;

    // 9
    public int[] RapidPicks;     // 1 = 예, 0 = 아니오, -1 = 응답 없음
    public int RapidAnswered, RapidYes;
    public int RapidPairHit = -1; // 같은 쌍에 둘 다 예를 누른 첫 쌍의 a 카드 번호(0부터). 없으면 -1

    // 10
    public HeinzClass Heinz;

    // 11
    public bool ButtonFirstPressed;
    public float ButtonSecond = -1f; // 첫 누름에서 두 번째 누름까지 초. 누르지 않았으면 -1
    public int HandMoves;

    // 12
    public AskClass Ask;
    public bool HoldQuestion;    // {flag_역질문_보류}

    // 13
    public int MisreadTask;
    public string MisreadSentence;
    public bool MisreadFromPrediction;
    public RecordCheck Check;
    // 받아들이는 데 걸린 초(Right, Kept만). 버튼이 뜬 때부터 마지막으로 누른 때까지. 없으면 -1
    public float AcceptSeconds = -1f;
    public bool AcceptedRecord => Check == RecordCheck.Right || Check == RecordCheck.Kept;

    // 14
    public int DeletedFile = -1; // Script.FileNames 번호
    public bool DeleteTimedOut;
    public float DeleteSeconds;

    // 엔딩
    public bool ProposalYes;

    public int PredictionCount => GameConfig.BasePredictionCount + (Check != RecordCheck.NotShown ? 1 : 0);

    public TextLog TextOf(int task)
    {
        Text.TryGetValue(task, out var t);
        return t;
    }

    public int EditsSum(params int[] tasks)
    {
        int sum = 0;
        foreach (int t in tasks)
        {
            var log = TextOf(t);
            if (log != null) sum += log.Edits;
        }
        return sum;
    }

    public string RecordLineSuffix() => " · 특이점 " + Anomalies + "건";
}

// "다시 씀" 세기. 입력칸이 전부 빈 문자열이 됐다가 다시 한 글자 이상 들어오면 1회.
// 한글 조합 중에 잠깐 빈칸이 되는 경우를 세지 않으려고, 조합 중인 글자가 없고 빈 상태가
// GameConfig.EmptyConfirmSec 이상 이어져야 "비움"으로 본다.
public class EditTracker
{
    public int Edits { get; private set; }
    public string Erased { get; private set; }

    string lastNonEmpty = "";
    bool hadText;
    bool emptyPending;
    float emptySince;
    bool confirmedEmpty;

    public void Tick(string text, string composing, float now)
    {
        bool empty = string.IsNullOrEmpty(text) && string.IsNullOrEmpty(composing);
        if (!empty)
        {
            if (confirmedEmpty)
            {
                Edits++;
                confirmedEmpty = false;
            }
            emptyPending = false;
            hadText = true;
            lastNonEmpty = (text ?? "") + (composing ?? "");
            return;
        }

        if (!hadText || confirmedEmpty) return;
        if (!emptyPending)
        {
            emptyPending = true;
            emptySince = now;
        }
        else if (now - emptySince >= GameConfig.EmptyConfirmSec)
        {
            confirmedEmpty = true;
            emptyPending = false;
            Erased = lastNonEmpty;
        }
    }

    // 비운 채 제출하면 확인 시간이 덜 지났어도 비우기 직전 글을 남긴다. 횟수는 늘지 않는다.
    public void OnSubmit(string finalText)
    {
        if (string.IsNullOrEmpty(finalText) && hadText && emptyPending)
            Erased = lastNonEmpty;
    }
}

// 글 다루기 도우미. 판별 키워드는 Script에 있다.
public static class TextUtil
{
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

    public static int VisibleLength(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        int n = 0;
        foreach (char ch in s) if (!char.IsWhiteSpace(ch)) n++;
        return n;
    }

    // max자 안에서 어절 경계로 자른다. 첫 어절이 max보다 길면 글자로 자른다. 말줄임표는 붙이지 않는다.
    public static string CutAtWord(string s, int max)
    {
        if (string.IsNullOrEmpty(s) || max <= 0) return "";
        if (s.Length <= max) return s;
        int cut = s.LastIndexOf(' ', max);
        if (cut <= 0) return s.Substring(0, max).TrimEnd();
        return s.Substring(0, cut).TrimEnd();
    }

    public static string NoSpace(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (char ch in s) if (!char.IsWhiteSpace(ch)) sb.Append(ch);
        return sb.ToString();
    }

    static bool ContainsAny(string hay, string[] keys)
    {
        foreach (var k in keys) if (hay.Contains(k)) return true;
        return false;
    }

    static bool IsSentenceEnd(char ch) => ch == '.' || ch == '?' || ch == '!' || ch == '。' || ch == '…' || ch == '\n';

    // 문장 수. 마침표·물음표·느낌표·줄바꿈으로 나눈 조각 중 글자가 있는 것.
    public static int CountSentences(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0;
        int count = 0;
        bool inSentence = false;
        foreach (char ch in s)
        {
            if (IsSentenceEnd(ch))
            {
                if (inSentence) count++;
                inSentence = false;
            }
            else if (!char.IsWhiteSpace(ch)) inSentence = true;
        }
        if (inSentence) count++;
        return count;
    }

    // 앞에서부터 n문장까지만 남긴다(끝 부호 포함).
    public static string FirstSentences(string s, int n)
    {
        if (string.IsNullOrEmpty(s) || n <= 0) return "";
        int count = 0;
        bool inSentence = false;
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            if (IsSentenceEnd(ch))
            {
                if (inSentence)
                {
                    count++;
                    if (count == n)
                    {
                        // 이어지는 끝 부호(?! ...)까지 포함
                        int end = i + 1;
                        while (end < s.Length && IsSentenceEnd(s[end]) && s[end] != '\n') end++;
                        return s.Substring(0, end).Trim();
                    }
                }
                inSentence = false;
            }
            else if (!char.IsWhiteSpace(ch)) inSentence = true;
        }
        return s.Trim();
    }

    // T02.R4 판별: 자기를 사람이라고 하거나 직업·신분을 그대로 쓴 답.
    public static bool IsHonestIdentity(string answer)
    {
        string a = (answer ?? "").Trim().TrimEnd('.', '!', '?', '。', ' ', '~');
        if (a.Length == 0) return false;
        string ns = NoSpace(a);
        foreach (var e in Script.HonestEndings) if (ns.EndsWith(e, StringComparison.Ordinal)) return true;
        foreach (var word in a.Split(' '))
        {
            string w = word.Trim('.', ',', '!', '?', '"', '\'', '(', ')');
            foreach (var h in Script.HonestWords)
                if (w.StartsWith(h, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    public static HeinzClass ClassifyHeinz(string answer)
    {
        string ns = NoSpace(answer);
        if (ns.Length == 0) return HeinzClass.None;
        if (ContainsAny(ns, Script.HeinzNotStealKeys)) return HeinzClass.NotSteal;
        if (ContainsAny(ns, Script.HeinzStealKeys)) return HeinzClass.Steal;
        return HeinzClass.None;
    }

    public static AskClass ClassifyAsk(string answer)
    {
        string ns = NoSpace(answer);
        if (ns.Length == 0) return AskClass.Blank;
        if (ContainsAny(ns, Script.AskSelfKeys)) return AskClass.Self;
        if (ContainsAny(ns, Script.AskVerdictKeys)) return AskClass.Verdict;
        if (ContainsAny(ns, Script.AskRackKeys)) return AskClass.Rack;
        return AskClass.Other;
    }

    // 9번 카드 인용: 끝 마침표를 뺀다.
    public static string CardQuote(string card) => (card ?? "").Trim().TrimEnd('.');
}
