using System;
using System.Collections.Generic;

// 서버실 랙 문장(대본 12절)과 말 조각(대본 11절) 데이터, 한 화면에 흘릴 문장 고르기. UnityEngine에 기대지 않는다.
public static class RackLines
{
    // 대본 12절 랙 문장 39줄. 표시 기호(★, ◇)는 뺐다. 순서는 대본 번호 - 1.
    public static readonly string[] Base =
    {
        "내일 회의 10시로 옮겨도 될까요",
        "우유 계란 대파 건전지",
        "분수끼리 나누는 거 어떻게 해요",
        "어제는 제가 말이 심했어요 미안해요",
        "잠이 안 와서 그냥 써 봐요",
        "강아지가 포도 먹으면 안 되나요",
        "첨부 파일 다시 보내드립니다",
        "이 도구 쓰면 반복 업무 줄어듭니다",
        "퇴사 사유 어떻게 쓰나요",
        "생일 축하해 늦어서 미안",
        "택배 문 앞에 두고 가세요",
        "자기소개서 첫 문장 고쳐 주세요",
        "오늘 저녁 뭐 먹지",
        "발표 떨리는데 괜찮겠죠",
        "아빠 수술 잘 끝났대",
        "이력서 공백 기간 어떻게 써요",
        "전세 만료 전에 언제 말해야 하나요",
        "회의록 세 줄로 요약해 주세요",
        "아이가 열이 나는데 응급실 가야 하나요",
        "내일 비 와",
        "헤어진 사람한테 연락해도 될까요",
        "보고서 말투 좀 공손하게 바꿔 주세요",
        "고양이 이름 추천해 줘",
        "월세 다음 달에 같이 드려도 될까요",
        "스프레드시트 날짜가 숫자로 바뀌어요",
        "사과 메일 영어로 어떻게 써요",
        "할머니 댁 가는 기차 몇 시에 있어요",
        "이 문장 맞춤법 맞나요",
        "신입인데 질문 많이 하면 싫어할까요",
        "오늘 고마웠어요 조심히 들어가요",
        "왼쪽 길은 아까 공사 중이라 막혔어",
        "어차피 다 똑같아 보이는데 아무거나 사",
        "하나 둘 셋 하면 같이 찍어요",
        "아직 멀었어 먼저 먹고 있어",
        "지금 몇 시에 출발해야 안 늦어요",
        "그렇지 뭐 별수 있나",
        "그 메일 보냈어요 확인 부탁드려요",
        "오늘도 늦게 끝나 먼저 자",
        "// 왜 되는지 모름 건드리지 말 것",
    };

    // ★ 줄(14번 "업무 도구 도입 제안" 파일 첫 문장, 마침표 없음)의 Base 인덱스. 12번 진입 8~10초 뒤 정면 랙에 한 번만 띄운다.
    public const int ProposalIndex = 7;

    // ◇ 줄(말 조각의 원문)의 Base 인덱스.
    public static readonly int[] FragmentSourceIndices = { 30, 31, 32, 33, 34, 35, 36, 37 };

    // 감정이 실린 줄(대본 12절 4, 5, 14, 15, 19, 21번)의 Base 인덱스. 한 화면에 둘 이상 함께 두지 않는다.
    public static readonly int[] EmotionalIndices = { 3, 4, 13, 14, 18, 20 };

    // 과제 4 조각: 걷기 시작 4초 뒤, 갈림길 5m 앞(T04.P2 1초 뒤) 순서.
    public static readonly string[] Task4 = { "왼쪽 길은 아까", "아 거기 말고 그" };
    // 과제 4 교체 후보.
    public static readonly string[] Task4Alternates = { "출구가 어디였더", "문이 두 개였나", "여기 아까 지나", "엘리베이터는 어" };

    // 과제 8 조각: 방에 들어서고 2초 / 3초 이상 멈춰 있을 때부터 2초 간격(1~3) / 해치 쪽으로 다가갈 때.
    public static readonly string[] Task8 = { "둘 중에 뭐가 나", "어차피 다 똑같", "저쪽은 원래 막혀", "정해진 날짜에 보내", "거기 들어가도 되" };
    // 과제 8 교체 후보.
    public static readonly string[] Task8Alternates = { "고르기 어렵네 이", "나중에 바꿔도 되", "그 문 말고 다른" };

    // 과제 9 조각: 카드가 뜨고 0.4초 뒤, 열 장 중 다섯 장에만.
    public static readonly string[] Task9 = { "응 맞아 그", "아니 그건", "그렇지 뭐", "아뇨 저는", "맞는 것 같", "글쎄 그게", "예 예 알겠", "아니라니까", "그런 편이", "어 그거" };

    // 과제 11 조각과 첫 누름 뒤 띄우는 시각(초). 같은 순서.
    public static readonly string[] Task11 = { "하나 둘 셋", "몇 초 지났", "다섯까지 세고", "아직 멀었", "지금 몇 시", "아 벌써" };
    public static readonly float[] Task11Times = { 0.7f, 1.9f, 2.6f, 3.4f, 4.3f, 5.5f };
    // 과제 11 교체 후보.
    public static readonly string[] Task11Alternates = { "열 셀 동안", "잠깐 기다려 봐", "셋 넷 다섯 여섯", "시간 다 됐" };

    // 2막 일반(과제 4~6, 필요할 때만).
    public static readonly string[] Act2General = { "그러니까 내 말은", "아까 그 파일", "잠깐만 이거", "아 그게 아니라", "다음 주에 다시", "근데 혹시", "확인해 보고 다시", "늦어서 미안", "그냥 그렇게", "어디까지 했더라" };

    // 3막 일반(과제 7~13).
    public static readonly string[] Act3General = { "그거 몇 시까지", "주소 다시 보내", "오늘도 늦게 끝", "충전기 어디 뒀", "다시 해 볼게", "영수증 챙겨 놓", "내일 말할게 그", "택배 왔는지 좀", "그 메일 보냈", "별일 없지 요즘" };

    // 대본 11절의 말 조각 전부(교체 후보 제외, 중복 없음).
    public static readonly string[] Fragments = Distinct(Task4, Task8, Task9, Task11, Act2General, Act3General);

    // 과제 번호에 맞는 조각 목록. 1~3번과 14번 이후는 빈 배열(조각은 4번부터, 판정부터 0개).
    // 13번부터는 대본상 플레이어의 말 조각으로 바꿔 쓰므로, 이 목록은 플레이어 말이 없을 때의 대체다.
    public static string[] FragmentsFor(int taskNumber)
    {
        switch (taskNumber)
        {
            case 4: return (string[])Task4.Clone();
            case 5:
            case 6: return (string[])Act2General.Clone();
            case 8: return (string[])Task8.Clone();
            case 9: return (string[])Task9.Clone();
            case 11: return (string[])Task11.Clone();
            case 7:
            case 10:
            case 12:
            case 13: return (string[])Act3General.Clone();
            default: return new string[0];
        }
    }

    // 한 화면에 흘릴 문장 count개를 고른다. playerLines는 count의 1/5 이하로만, 서로 떨어진 자리에 섞는다.
    // Base에서 ★ 줄은 고르지 않고(따로 한 번 띄운다), 감정이 실린 줄은 한 화면에 하나 이하다. 같은 seed면 같은 결과.
    public static List<string> BuildScreen(IList<string> playerLines, int count, int seed)
    {
        var result = new List<string>();
        if (count <= 0) return result;

        var rng = new Random(seed);

        var players = new List<string>();
        if (playerLines != null)
        {
            foreach (var p in playerLines)
            {
                if (string.IsNullOrWhiteSpace(p)) continue;
                string t = p.Trim();
                if (!players.Contains(t)) players.Add(t);
            }
        }
        int playerCount = Math.Min(players.Count, count / 5);
        int baseCount = count - playerCount;

        // Base에서 고를 후보: ★ 줄 빼고, 감정 줄은 하나만 남긴다.
        var pool = new List<int>();
        int keepEmotional = EmotionalIndices[rng.Next(EmotionalIndices.Length)];
        for (int i = 0; i < Base.Length; i++)
        {
            if (i == ProposalIndex) continue;
            if (Array.IndexOf(EmotionalIndices, i) >= 0 && i != keepEmotional) continue;
            pool.Add(i);
        }

        // 후보를 섞어 차례로 쓰고, 모자라면 다시 섞어 이어 쓴다. 바로 앞 줄과 같은 줄은 피한다.
        var picked = new List<string>(baseCount);
        int last = -1;
        while (picked.Count < baseCount)
        {
            Shuffle(pool, rng);
            if (pool.Count > 1 && pool[0] == last) { int tmp = pool[0]; pool[0] = pool[1]; pool[1] = tmp; }
            foreach (int idx in pool)
            {
                if (picked.Count >= baseCount) break;
                picked.Add(Base[idx]);
                last = idx;
            }
        }

        // 플레이어 줄은 고른 순서를 섞어 count를 playerCount+1 칸으로 나눈 자리 근처에 끼운다.
        Shuffle(players, rng);
        var slots = new HashSet<int>();
        for (int k = 0; k < playerCount; k++)
        {
            float step = (float)count / (playerCount + 1);
            int pos = (int)Math.Round(step * (k + 1)) + rng.Next(-1, 2);
            pos = Math.Max(0, Math.Min(count - 1, pos));
            while (slots.Contains(pos)) pos = (pos + 1) % count;
            slots.Add(pos);
        }

        int pi = 0, bi = 0;
        for (int i = 0; i < count; i++)
        {
            if (slots.Contains(i) && pi < playerCount) result.Add(players[pi++]);
            else if (bi < picked.Count) result.Add(picked[bi++]);
        }
        return result;
    }

    static void Shuffle<T>(List<T> list, Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            T tmp = list[i]; list[i] = list[j]; list[j] = tmp;
        }
    }

    static string[] Distinct(params string[][] groups)
    {
        var list = new List<string>();
        foreach (var g in groups)
            foreach (var s in g)
                if (!list.Contains(s)) list.Add(s);
        return list.ToArray();
    }
}
