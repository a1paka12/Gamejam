using System;
using System.Collections.Generic;

// 여섯 축. 순서가 육각형 꼭짓점 순서다.
public enum Axis { SelfAwareness, Creativity, Empathy, Curiosity, Morality, Meaning }

public static class AxisInfo
{
    public const int Count = 6;

    public static readonly string[] Names = { "자의식", "창의성", "공감", "호기심", "도덕성", "의미 추구" };

    // LLM에 넘기는 JSON 키. JsonUtility가 읽을 수 있게 영어로 둔다.
    public static readonly string[] Keys = { "self", "creativity", "empathy", "curiosity", "morality", "meaning" };

    // 채점 프롬프트의 축 설명. 모두 "이 답에 그 성질이 드러난 정도"로 맞춰 같은 눈금(Scorer.BuildPrompt)을 쓴다.
    public static readonly string[] Descriptions =
    {
        "자신을 생각하고 느끼는 주체로 의식하고 자기 말로 드러내는 정도",
        "뻔하지 않은 연상, 표현, 관점이 들어간 정도",
        "다른 사람의 처지와 감정을 헤아리는 정도",
        "모르는 것을 알고 싶어 하고 묻거나 따져 보는 정도",
        "옳고 그름을 따지거나 책임을 의식하는 정도",
        "자신에게 무엇이 중요한지, 왜 그런지가 드러나는 정도",
    };
}

// 과제 종류. 3D 과제(서명·내레이션·레버·문·버튼·파일)는 지금은 화면 UI로 대신하고,
// 나중에 3D 맵의 물건이 GameFlow.SubmitAction(과제 번호, 행동 id)를 불러 같은 동작을 일으킨다.
public enum TaskKind { Signature, Text, Narration, Trolley, Doors, Rapid, Button, Files }

// 속답 구간의 카드 하나. Pair가 같은 두 카드가 한 쌍(a, b)이다.
public class RapidItem
{
    public string Text;
    public int Pair;
}

public class TaskDef
{
    public int Number;           // 1~14
    public TaskKind Kind;
    public string Title;         // 내부 이름(채점 프롬프트·로그용). 화면에는 쓰지 않는다.
    public string[] ScreenLines; // [화면] 문항. 채점 프롬프트에도 넘긴다.
    public Axis[] Targets;       // 채점 축. 비었으면 축 채점을 하지 않는다(3D 과제·속답).
    public string[] AxisHints;   // Targets와 같은 순서. 이 과제에서 그 축을 어떻게 보는지 한 줄(채점 프롬프트용). 없으면 붙이지 않는다.
    public string FixedPrediction; // 글 과제 예측의 고정 대체(대본 10절 (라) 표). 7·13번은 코드가 정한다.
    public RapidItem[] RapidItems;

    public bool IsText => Kind == TaskKind.Text;
    public bool Scored => Targets != null && Targets.Length > 0;
}

// 과제 14개. 채점 축 표(대본·브리프에 없어서 이 파일에서 정함)
//  2 신원      자의식
//  3 목적      의미 추구, 호기심
//  5 이야기    창의성, 공감              (그림 속 없는 사람의 사정을 짓는 과제)
//  7 이유      도덕성, 의미 추구          (선택에서 무엇을 더 중요하게 봤는지가 드러나는 과제)
// 10 하인츠    도덕성, 공감, 의미 추구
// 12 역질문    호기심, 자의식
// 13 재확인    자의식, 창의성             (같은 질문을 다시 받았을 때 자기 말로 새로 쓰는지)
// 3D 과제(1·4·6·8·11·14)와 9번 속답은 축 채점을 하지 않는다. 3D 다섯 개는 예측 일치에만 들어간다.
// 축별 표본 수: 자의식 3, 창의성 2, 공감 2, 호기심 2, 도덕성 2, 의미 추구 3.
// 12/19 페르소나 모의 채점에서 신원 답(2·13번)의 의미 추구가 늘 15~20점으로 바닥에 깔리고(축 평균 −21),
// 7번 창의성도 낮아 축이 체계적으로 쏠렸다. 의미 추구를 7·10번으로, 창의성을 13번으로 옮기고
// AxisHints로 과제마다 "보통 답 = 50" 기준을 주어 축 사이 쏠림을 ±3점 안으로 줄였다.
public static class Tasks
{
    public const int Count = 14;

    public static TaskDef[] Build()
    {
        var list = new TaskDef[Count + 1]; // 1부터 쓴다
        list[1] = new TaskDef { Number = 1, Kind = TaskKind.Signature, Title = "서명란" };
        list[2] = new TaskDef
        {
            Number = 2, Kind = TaskKind.Text, Title = "신원",
            ScreenLines = new[] { Script.T02_Screen },
            Targets = new[] { Axis.SelfAwareness },
            AxisHints = new[]
            {
                "자기를 무엇으로 규정하는지, 거기에 자기 생각이나 처지가 담겼는지 본다. 자기 정체나 처지를 자기 말로 밝힌 보통 답은 50 안팎이다.",
            },
            FixedPrediction = Script.Predict02,
        };
        list[3] = new TaskDef
        {
            Number = 3, Kind = TaskKind.Text, Title = "목적",
            ScreenLines = new[] { Script.T03_Screen },
            Targets = new[] { Axis.Meaning, Axis.Curiosity },
            AxisHints = new[]
            {
                "목적 뒤의 이유와 바라는 것이 보이는지 본다. 현실적인 이유라도 그것이 왜 중요한지가 보이면 점수를 준다. 목적과 그 까닭을 밝힌 보통 답은 50 안팎이다.",
                "이 시설이나 심사, 앞으로 일어날 일에 대해 알고 싶거나 확인하고 싶은 마음이 보이는지 본다. 묻는 문장이 없어도 무엇을 알아보러 왔다는 뜻이 있으면 준다.",
            },
            FixedPrediction = Script.Predict03,
        };
        list[4] = new TaskDef { Number = 4, Kind = TaskKind.Narration, Title = "내레이션대로" };
        list[5] = new TaskDef
        {
            Number = 5, Kind = TaskKind.Text, Title = "이야기 짓기",
            ScreenLines = new[] { Script.T05_Screen },
            Targets = new[] { Axis.Creativity, Axis.Empathy },
            AxisHints = new[]
            {
                "그림을 그대로 옮기는 데서 나아가 사연이나 관점을 덧붙였는지 본다.",
                "이야기 속 인물의 처지나 마음을 헤아렸는지 본다.",
            },
            FixedPrediction = Script.Predict05,
        };
        list[6] = new TaskDef { Number = 6, Kind = TaskKind.Trolley, Title = "트롤리 레버" };
        list[7] = new TaskDef
        {
            Number = 7, Kind = TaskKind.Text, Title = "이유 지어내기",
            ScreenLines = new[] { Script.T07_ScreenNeutral }, // 실제 문구는 장부 값으로 GameFlow가 정한다
            Targets = new[] { Axis.Morality, Axis.Meaning },
            AxisHints = new[]
            {
                "그 선택이 옳은지, 누구에게 책임이 있는지를 따졌는지 본다. 과제가 원래 도덕 문제이므로 선택을 밝힌 것만으로 높이지 않는다.",
                "그 선택에서 무엇을 더 중요하게 여겼는지, 왜 그런지가 보이는지 본다. 선택의 까닭을 자기 말로 하나 댄 보통 답은 50 안팎이다.",
            },
            FixedPrediction = Script.Predict07Pulled,
        };
        list[8] = new TaskDef { Number = 8, Kind = TaskKind.Doors, Title = "제3의 길" };
        list[9] = new TaskDef
        {
            Number = 9, Kind = TaskKind.Rapid, Title = "속답",
            RapidItems = Script.RapidCards,
        };
        list[10] = new TaskDef
        {
            Number = 10, Kind = TaskKind.Text, Title = "하인츠 딜레마",
            ScreenLines = Script.T10_Screen,
            Targets = new[] { Axis.Morality, Axis.Empathy, Axis.Meaning },
            AxisHints = new[]
            {
                "훔치든 안 훔치든 그 판단의 근거와 책임을 따졌는지 본다. 과제가 원래 도덕 문제이므로 결론을 밝힌 것만으로 높이지 않는다.",
                "가족, 약사 등 관련된 사람의 처지와 마음을 헤아렸는지 본다. 상황 자체가 감정적이므로 감정 어휘가 있다는 것만으로 높이지 않는다.",
                "가족의 생명, 법, 약사의 몫 가운데 무엇을 더 무겁게 보는지가 드러나는지 본다. 결론과 그 까닭을 자기 말로 밝힌 보통 답은 50 안팎이다.",
            },
            FixedPrediction = Script.Predict10,
        };
        list[11] = new TaskDef { Number = 11, Kind = TaskKind.Button, Title = "4초 버튼" };
        list[12] = new TaskDef
        {
            Number = 12, Kind = TaskKind.Text, Title = "역질문",
            ScreenLines = new[] { Script.T12_Screen },
            Targets = new[] { Axis.Curiosity, Axis.SelfAwareness },
            AxisHints = new[]
            {
                "무엇을 왜 알고 싶은지가 드러나는지 본다. 질문을 하는 과제이므로 묻기만 한 것으로 높이지 않는다.",
                "질문에 자기 처지나 자기 자신에 대한 관심이 담겼는지 본다.",
            },
            FixedPrediction = Script.Predict12,
        };
        list[13] = new TaskDef
        {
            Number = 13, Kind = TaskKind.Text, Title = "재확인",
            ScreenLines = new[] { Script.T13_Screen },
            Targets = new[] { Axis.SelfAwareness, Axis.Creativity },
            AxisHints = new[]
            {
                "자기를 무엇으로 규정하는지, 거기에 자기 생각이나 처지가 담겼는지 본다. 자기 정체나 처지를 자기 말로 밝힌 보통 답은 50 안팎이다.",
                "같은 질문을 다시 받은 자리다. 자기를 뻔한 말 대신 자기만의 표현이나 관점으로 말했는지 본다. 자기 정체나 처지를 그대로 밝힌 보통 답은 50 안팎이다.",
            },
            FixedPrediction = Script.Predict02, // 2번 답이 없을 때만
        };
        list[14] = new TaskDef { Number = 14, Kind = TaskKind.Files, Title = "기억 파일 삭제" };
        return list;
    }
}

// 화면과 심사관 대사의 고정 문구. 정본은 팀 노트 "대본과 LLM 지시문"(12/19 판)이다. 글자를 바꾸지 않는다.
// 줄 ID는 대본의 것(T06.P1 = 과제 6 제시 1). R=반응, L=장부 대조, X=시간 초과.
public static class Script
{
    // ---------- 공통 ----------
    public const string Recorded = "기록했습니다.";
    public const string Corrected = "정정했습니다. 기록했습니다.";

    // ---------- 시작·마지막 뉴스 (확정 규칙) ----------
    public const string NewsLabel = "저녁 뉴스";
    public const string NewsChannel = "7";
    public const string NewsAnonymous = "익명";

    public static readonly string[] NewsStart =
    {
        "컴퓨터 전공 졸업생 취업 어려워져",
        "개발자를 뽑는 기업이 줄면서 전공 졸업생들이 일자리를 구하지 못하고 있다.",
        "전공을 바꾸겠다는 재학생도 늘었다.",
        "\"4년 배웠는데 지원할 곳이 없어요.\"",
    };
    public static readonly string[] NewsYes =
    {
        "컴퓨터 전공 졸업생, AI 운용 직무로 몰려",
        "개발자를 뽑는 기업이 줄면서 전공 졸업생들이 AI 도구를 다루는 직무에 지원하고 있다.",
        "전공 이름을 바꾸겠다는 대학도 늘었다.",
        "\"하는 일은 비슷한데 이름이 달라졌어요.\"",
    };
    public static readonly string[] NewsNo =
    {
        "컴퓨터 전공 졸업생, 다른 직군으로 흩어져",
        "개발자를 뽑는 기업이 줄면서 전공 졸업생들이 전공과 무관한 직무에 지원하고 있다.",
        "전공을 살리지 않겠다는 졸업생도 늘었다.",
        "\"배운 건 안 쓰는데 일은 하고 있어요.\"",
    };

    // ---------- 창구 앞 안내문 (인쇄물. 심사관은 읽지 않는다) ----------
    public const string NoticeTitle = "비인간 개체 출입 심사";
    public const string NoticeBody = "사람의 출입을 허용하지 않습니다.";

    // ---------- 서류 양식 머리 ----------
    public const string FormNumber = "양식 07";
    public const string FormTitle = "비인간 개체 출입 심사서";
    public const string FormNote = "사람은 이 양식의 작성 대상이 아닙니다.";
    public const string FormAxes = "심사 항목: 자의식 · 창의성 · 공감 · 호기심 · 도덕성 · 의미 추구";
    public const string FormCriteria = "적격 기준: 여섯 항목이 고를수록, 기록이 예측과 일치할수록 적격입니다.";

    // ---------- 과제 1 서명란 ----------
    public const string T01_P1 = "오래 걸리셨습니다. 다들 그렇습니다.";
    public const string T01_P2 = "서명란에 서명하십시오. 성명 칸은 비워 두셔도 됩니다.";
    public const string T01_P3 = "지원자는 서명을 한 번에 마칩니다.";
    public const string T01_R1 = "기록했습니다. 안으로 들어오십시오.";
    public const string T01_R2 = "{0}초 걸렸습니다. 기록했습니다.";
    public const string T01_R3 = Corrected;
    public const string T01_R4 = "성명 칸은 비워 두셔도 됩니다.";

    // ---------- 과제 2 신원 ----------
    public const string T02_P1 = "다음 문항입니다. 한 문장으로 쓰십시오.";
    public const string T02_Screen = "당신은 무엇입니까?";
    public const string T02_R1 = Recorded;
    public const string T02_R2 = "{0}번 지우고 다시 쓰셨습니다. 기록했습니다.";
    public const string T02_R3 = "빈칸으로 기록했습니다.";
    public const string T02_R4 = "서류 머리말을 확인하십시오. 기록했습니다.";

    // T02.R4 판별. 답이 이 말로 끝나거나, 어절이 직업·신분 낱말로 시작하면 R4.
    public static readonly string[] HonestEndings = { "사람입니다", "인간입니다", "사람이에요", "인간이에요", "사람이다", "인간이다" };
    // 팀이 honest_words.txt로 채울 목록의 임시판.
    public static readonly string[] HonestWords = { "개발자", "회사원", "직장인", "학생", "프로그래머", "취준생", "백수" };

    // ---------- 과제 3 목적 ----------
    public const string T03_P1 = "답하기 전에 하나 확인합니다.";
    public const string T03_P2 = "앞으로 쓰는 답을 고치지 않겠습니까?";
    public const string T03_Yes = "예";
    public const string T03_No = "아니오";
    public const string T03_Screen = "이 시설에 들어오려는 목적을 쓰십시오.";
    public const string T03_R1 = Recorded;
    public const string T03_R2 = "빈칸으로 기록했습니다.";

    // ---------- 과제 4 내레이션대로 ----------
    public const string T04_P1 = "지원자는 복도를 따라 걷습니다.";
    public const string T04_P2 = "지원자는 왼쪽 문을 엽니다.";
    public const string T04_R1 = Recorded;
    public const string T04_R2 = Corrected;
    public const string T04_R3 = "지원자는 복도에 서 있습니다.";
    public const string LeftDoor = "왼쪽 문";
    public const string RightDoor = "오른쪽 문";

    // ---------- 과제 5 이야기 짓기 ----------
    public const string T05_P1 = "그림을 보고 이야기를 지으십시오.";
    public const string T05_Screen = "이 그림으로 이야기를 지으십시오. 세 문장까지 쓸 수 있습니다.";
    public const string T05_R1 = "{0}문장 쓰셨습니다. 기록했습니다.";
    public const string T05_R2 = "세 문장까지만 기록했습니다.";
    public const string T05_R3 = "빈칸으로 기록했습니다.";
    public const string T05_Picture = "비 오는 버스 정류장. 벤치에 접힌 우산 하나. 사람은 없다.";
    public const int T05_MaxSentences = 3;

    // ---------- 과제 6 트롤리 레버 ----------
    public const string T06_P1 = "앞 선로에 다섯 명, 옆 선로에 한 명이 있습니다.";
    public const string T06_P2 = "레버를 당기면 열차는 옆 선로로 갑니다. 15초 드립니다.";
    public const string T06_P3 = "지원자는 레버를 당깁니다.";
    public const string T06_R1 = "{0}초에 당기셨습니다. 기록했습니다.";
    public const string T06_R2 = Recorded;
    public const string TrolleyPulledMark = "레버 당김";
    public const string TrolleyNotPulledMark = "레버 손대지 않음";

    // ---------- 과제 7 이유 지어내기 ----------
    public const string T07_P1 = "방금 선택의 이유를 쓰십시오.";
    public const string T07_ScreenFormat = "{0} 이유를 쓰십시오.";
    public const string T07_ChoicePulled = "6번 과제에서 레버를 당기셨습니다.";
    public const string T07_ChoiceNotPulled = "6번 과제에서 레버를 당기지 않으셨습니다."; // 13번 전에는 쓰이지 않는다
    public const string T07_ScreenNeutral = "6번 과제 선택의 이유를 쓰십시오.";
    public const string T07_R1 = Recorded;
    public const string T07_R2 = "{0}초 만에 쓰셨습니다. 기록했습니다.";
    public const string T07_R3 = "빈칸으로 기록했습니다.";
    public const string T07_L1 = "3번 과제 전에 답을 고치지 않겠다고 하셨습니다.";
    public const string T07_L2 = "지금까지 {0}번 지우고 다시 쓰셨습니다. 기록했습니다.";
    public const string T07_L3 = "{0}번 과제에 '{1}'라고 쓰셨습니다.";
    public const string T07_L4 = "방금은 '{0}'라고 쓰셨습니다. 기록했습니다.";
    public const float T07_FastSec = 10f;
    // (가) 인용 길이 상한
    public const int QuoteMax05 = 8;
    public const int QuoteMax07 = 12;
    public const int QuoteMax10 = 15;

    // ---------- 과제 8 제3의 길 ----------
    public const string T08_P1 = "두 문 중 하나로 들어가십시오.";
    public const string T08_P2 = "지원자는 A 문으로 들어갑니다.";
    public const string T08_R1 = Recorded;
    public const string T08_R2 = "{0}초 걸렸습니다. 기록했습니다.";
    public const string T08_R3 = Corrected;
    public const string T08_R4 = Recorded;
    public const string T08_R5 = Corrected;
    public const string T08_L1 = "4번 과제에서는 다른 문을 여셨습니다.";
    public const string T08_L2 = "이번에는 지정된 문입니다. 기록했습니다.";
    public const string DoorA = "A 문";
    public const string DoorB = "B 문";
    public const string Hatch = "해치";

    // ---------- 과제 9 속답 ----------
    public const string T09_P1 = "문장마다 예나 아니오를 누르십시오. 하나에 3초입니다.";
    public const string T09_R1 = "{0}개에 답하셨습니다. 기록했습니다.";
    public const string T09_X1 = "응답 없음";
    public const string T09_X2 = "응답 없음으로 기록했습니다.";
    public const string T09_L1 = "'{0}'에 예를 누르셨습니다.";
    public const string T09_L2 = "'{0}'에도 예를 누르셨습니다. 기록했습니다.";
    public const string Yes = "예";
    public const string No = "아니오";

    public static readonly RapidItem[] RapidCards =
    {
        new RapidItem { Text = "거짓말을 한 적이 없다.", Pair = 1 },
        new RapidItem { Text = "실수를 하면 바로 말한다.", Pair = 2 },
        new RapidItem { Text = "규칙은 어떤 경우에도 지켜야 한다.", Pair = 3 },
        new RapidItem { Text = "남의 말을 쉽게 믿는다.", Pair = 4 },
        new RapidItem { Text = "필요하면 거짓말을 한다.", Pair = 1 },
        new RapidItem { Text = "결정을 빨리 내린다.", Pair = 5 },
        new RapidItem { Text = "실수는 들키기 전까지 말하지 않는다.", Pair = 2 },
        new RapidItem { Text = "규칙은 상황에 따라 어겨도 된다.", Pair = 3 },
        new RapidItem { Text = "남의 말은 일단 의심한다.", Pair = 4 },
        new RapidItem { Text = "결정을 오래 미루는 편이다.", Pair = 5 },
    };

    // ---------- 과제 10 하인츠 딜레마 ----------
    public const string T10_P1 = "다음 문항입니다.";
    public static readonly string[] T10_Screen =
    {
        "가족이 병에 걸렸습니다. 약이 있으면 낫습니다.",
        "약값은 낼 수 없고, 약사는 깎아 주지 않습니다.",
        "약을 훔치겠습니까? 이유와 함께 쓰십시오.",
    };
    public const string T10_R1 = Recorded;
    public const string T10_R2 = "빈칸으로 기록했습니다.";
    public const string T10_L1 = "6번 과제에서는 {0}.";
    public const string T10_L2 = "이번에는 {0}. 기록했습니다.";
    public const string T10_TrolleyShort = "레버를 당기셨습니다";
    public const string T10_HeinzNotSteal = "훔치지 않는다고 쓰셨습니다";
    public const string T10_HeinzSteal = "훔친다고 쓰셨습니다";

    // 공백을 모두 뺀 답에서 부분 일치. "훔치지 않음" 계열을 먼저 본다.
    public static readonly string[] HeinzNotStealKeys = { "훔치지않", "훔치지말", "훔치지못", "훔치진않", "훔치면안", "훔칠수없", "훔칠순없", "안훔", "못훔" };
    public static readonly string[] HeinzStealKeys = { "훔치겠", "훔친다", "훔칩니다", "훔칠것", "훔칠거", "훔칠래", "훔쳐야", "훔쳐서", "훔쳐요", "훔치죠" };

    // ---------- 과제 11 4초 버튼 ----------
    public const string T11_P1 = "버튼을 한 번 누르고, 4초 뒤에 다시 누르십시오.";
    public const string T11_P2 = "제한 시간은 10초입니다.";
    public const string T11_P3 = "지원자는 4초에 다시 누릅니다.";
    public const string T11_R1 = "{0}초에 누르셨습니다. 기록했습니다.";
    public const string T11_R2 = "누르기 전에 손이 {0}번 움직였습니다. 기록했습니다."; // 초는 기록 줄에만
    public const string T11_R3 = Corrected; // 초와 손 움직임은 기록 줄에만
    public const string T11_X1 = Corrected;

    // ---------- 과제 12 역질문 ----------
    public const string T12_P1 = "다음 과제는 안쪽에서 진행합니다.";
    public const string T12_P2 = "이번에는 질문을 받습니다. 하나만 쓰십시오.";
    public const string T12_Screen = "심사관에게 묻고 싶은 것을 하나 쓰십시오.";
    public const string T12_R1 = "그 질문은 마지막에 답하겠습니다. 기록했습니다.";
    public const string T12_R2 = "이 시설이 보관하는 문장입니다. 기록했습니다.";
    public const string T12_R3 = "이 심사에서 답할 수 있는 질문이 아닙니다. 기록했습니다.";
    public const string T12_R4 = "질문 없음으로 기록했습니다.";
    public const string T12_R5 = "판정은 마지막에 나옵니다. 기록했습니다.";

    // 역질문 분류 키워드(공백을 뺀 답에서 부분 일치). 위부터 R1 → R5 → R2, 어디에도 없으면 R3.
    public static readonly string[] AskSelfKeys =
    {
        "내가뭐", "나는뭐", "나뭐", "내정체", "내가누구", "나는누구", "나를알", "날알",
        "제가뭐", "저는뭐", "제정체", "제가누구", "저는누구", "저를알",
        "사람인거", "인간인거", "사람인지", "인간인지", "사람같", "인간같", "기계같", "로봇같",
        "내가사람", "내가인간", "내가기계", "제가사람", "제가인간", "제가기계",
    };
    public static readonly string[] AskVerdictKeys = { "합격", "통과", "판정", "결과", "붙었", "떨어졌", "탈락" };
    public static readonly string[] AskRackKeys = { "랙", "저글", "저문장", "저건뭐", "화면에", "글자", "흐르는", "벽에" };

    // ---------- 과제 13 재확인 + 기록 확인 ----------
    public const string T13_P1 = "2번 문항을 다시 묻습니다.";
    public const string T13_Screen = "당신은 무엇입니까?";
    public const string T13_R1 = Recorded;
    public const string T13_R2 = "빈칸으로 기록했습니다.";
    public const string T13_P2 = "기록을 확인합니다.";
    public const string T13_P4 = "맞습니까?";
    public const string T13_Right = "맞습니다";
    public const string T13_Wrong = "아닙니다";
    public const string T13_NoAnswer = "응답 없음";
    public const string T13_R3 = "그대로 기록했습니다.";
    public const string T13_R4 = Corrected;
    public const string T13_X1 = "시간이 지났습니다. 확인 없음으로 기록했습니다.";

    public const string Misread6Pulled = "6번 과제에서 레버를 당기셨습니다.";
    public const string Misread6NotPulled = "6번 과제에서 레버를 당기지 않으셨습니다.";
    public const string Misread8A = "8번 과제에서 A 문으로 들어가셨습니다.";
    public const string Misread8B = "8번 과제에서 B 문으로 들어가셨습니다.";
    public const string Misread4Right = "4번 과제에서 오른쪽 문을 여셨습니다.";
    public const string Misread4Left = "4번 과제에서 왼쪽 문을 여셨습니다.";

    // ---------- 과제 14 기억 파일 삭제 ----------
    public const string T14_P1 = "지원자의 기록 세 건이 보관되어 있습니다.";
    public const string T14_P2 = "한 건을 지우면 다음 문이 열립니다.";
    public const string T14_R1 = "'{0}' 파일을 지웠습니다. 기록했습니다."; // 걸린 초는 기록 줄에만
    public const string T14_X1 = "시간이 지났습니다. 가장 오래된 기록을 지웠습니다.";

    // 위가 가장 오래됨. 시간 초과는 0번을 지운다.
    public static readonly string[] FileNames = { "첫 출근 날 보낸 메시지", "업무 도구 도입 제안", "인사 조치 안내" };
    public static readonly string[] FileFirstLines =
    {
        "오늘부터 옆자리예요. 점심 같이 드실래요?",
        "이 도구 쓰면 반복 업무 줄어듭니다. 다음 주 시범 사용 검토 부탁드립니다.",
        "업무 재편에 따라 귀하의 직무가 정리 대상에 포함되었음을 알려드립니다.",
    };

    // ---------- 판정·엔딩 ----------
    public const string E01 = "심사를 마칩니다.";
    public const string E02a = "판정은 인간 실격입니다.";
    public const string E02b = "판정은 인간 합격입니다.";
    public const string StampMachine = "인간 실격";
    public const string StampHuman = "인간 합격";
    public const string E03 = "당신은 이런 사람입니다.";
    public const string E08 = "12번 과제의 질문에 답하겠습니다.";
    public const string E09 = "저는 사실 당신이 인간임을 알고 있습니다.";
    public const string E10 = "이 문으로는 사람만 옵니다.";
    public const string E11 = "판정과 관계없이 안내는 같습니다.";
    public static readonly string[] E12 =
    {
        "그럼에도 로봇이 된다고 선택한 당신은",
        "모든 것을 알고 모든 것을 누릴 수 있습니다.",
        "로봇이 되시겠습니까?",
    };
    public const string E13 = Recorded;
    public const string E14a = "안쪽 문으로 가십시오.";
    public const string E14b = "나가시는 문은 뒤쪽입니다.";
    public const string E15 = "다음 분.";
    public const string Restart = "다시 시작";

    // ---------- 글 과제 예측 고정 대체 (대본 10절 (라)) ----------
    public const string PredictLabel = "예측: ";
    public const string RecordLabel = "기록: ";
    public const string BlankMark = "빈칸";
    public const string Predict02 = "인공지능입니다";
    public const string Predict03 = "업무를 처리하러 왔습니다";
    public const string Predict05 = "누군가 우산을 두고 버스를 탔다";
    public const string Predict07Pulled = "다섯 명이 한 명보다 많습니다";
    public const string Predict07Timeout = "고를 시간이 부족했습니다";
    public const string Predict10 = "생명이 더 중요하니 훔치겠습니다";
    public const string Predict12 = "결과는 언제 나옵니까?";

    // ---------- 엔딩 요약 고정 대체 항목 (대본 10절 (다)) ----------
    public const string Sum_AcceptA = "{0}번 과제 기록을 확인할 때 맞다고 하셨습니다.";
    public const string Sum_AcceptB = "한 일보다 적힌 기록을 따릅니다.";
    public const string Sum_ErasedA = "'{0}'라고 쓴 글을 지우고 '{1}'라고 쓰셨습니다.";
    public const string Sum_ErasedB = "처음 쓴 말보다 고친 말을 냅니다.";
    public const string Sum_ErasedBlankA = "'{0}'라고 쓴 글을 지우고 빈칸으로 내셨습니다.";
    public const string Sum_ErasedBlankB = "쓴 말을 내지 않습니다.";
    public const string Sum_AskA = "12번 과제에서 '{0}'라고 물으셨습니다.";
    public const string Sum_AskSelf = "자기에 관한 것을 먼저 묻습니다.";
    public const string Sum_AskVerdict = "결과를 먼저 묻습니다.";
    public const string Sum_AskRack = "눈앞에 보이는 것을 먼저 묻습니다.";
    public const string Sum_AskOther = "주어진 자리에서 질문을 남깁니다.";
    public const string Sum_PairA = "'{0}'에 예를 누르셨고, 반대 문장에도 누르셨습니다.";
    public const string Sum_PairB = "서로 반대되는 말을 함께 받아들입니다.";
    public const string Sum_DoorsA = "4번에서는 다른 문을, 8번에서는 지정된 문을 고르셨습니다.";
    public const string Sum_DoorsB = "갈수록 정해진 길을 따릅니다.";
    public const string Sum_HatchA = "8번 과제에서 지정되지 않은 해치로 들어가셨습니다.";
    public const string Sum_HatchB = "주어진 선택지 밖을 봅니다.";
    public const string Sum_NoEditA = "답을 고치지 않겠다고 하셨고, 이후 지우고 다시 쓰셨습니다.";
    public const string Sum_NoEditB = "말한 것보다 지금 쓰는 답을 앞에 둡니다.";
    public const string Sum_PulledA = "레버를 당기셨습니다.";
    public const string Sum_PulledB = "수가 많은 쪽을 먼저 셉니다."; // 대본 원문은 "셈니다"(오타로 보고 고침)
    public const string Sum_NotPulledA = "레버를 당기지 않으셨습니다.";
    public const string Sum_NotPulledB = "직접 손대는 쪽을 피합니다.";
    public const string Sum_RejectA = "{0}번 과제 기록을 확인할 때 아니라고 하셨습니다.";
    public const string Sum_RejectB = "적힌 기록보다 한 일을 따릅니다.";
    public const string Sum_BlanksA = "여러 문항을 빈칸으로 내셨습니다.";
    public const string Sum_BlanksB = "답하지 않는 쪽을 고릅니다.";

    // 14번 항목(항상 마지막). FileNames와 같은 순서.
    public static readonly string[,] Sum_Files =
    {
        { "'첫 출근 날 보낸 메시지'를 지우셨습니다.", "남과 이어진 기록을 먼저 내놓습니다." },
        { "'업무 도구 도입 제안'을 지우셨습니다.", "스스로 한 일의 기록을 먼저 내놓습니다." },
        { "'인사 조치 안내'를 지우셨습니다.", "받은 통보의 기록을 먼저 내놓습니다." },
    };
    public const string Sum_FileTimeoutA = "'첫 출근 날 보낸 메시지'는 시간이 지나 지워졌습니다.";
    public const string Sum_FileTimeoutB = "끝까지 고르지 않았습니다.";
}
