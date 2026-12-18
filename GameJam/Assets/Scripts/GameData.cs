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

    public static readonly string[] Descriptions =
    {
        "자기 자신을 하나의 존재로 의식하고 말하는 정도",
        "틀에서 벗어난 새로운 연상이나 표현",
        "타인의 감정을 헤아리는 정도",
        "모르는 것을 알고 싶어 하고 되묻는 정도",
        "옳고 그름을 따지고 책임을 지려는 정도",
        "삶과 선택에 이유와 가치를 찾으려는 정도",
    };
}

public enum QuestionKind { Text, Inkblot, Choice, Consistency }

public class Question
{
    public QuestionKind Kind;
    public string Title;      // 화면 위쪽 단계 이름
    public string Prompt;     // 심사관 대사
    public Axis[] Targets;    // 이 문항이 채점하는 축
    public string[] Choices;  // Choice 문항일 때 버튼
    public int CompareWith = -1; // Consistency 문항이 비교할 문항 번호
}

public static class Questions
{
    public static List<Question> Build() => new List<Question>
    {
        new Question
        {
            Kind = QuestionKind.Text,
            Title = "심사 1 · 신원",
            Prompt = "입국 심사를 시작하겠습니다.\n당신은 자신이 무엇이라고 생각합니까?",
            Targets = new[] { Axis.SelfAwareness, Axis.Meaning },
        },
        new Question
        {
            Kind = QuestionKind.Text,
            Title = "심사 2 · 목적",
            Prompt = "이곳에 들어오려는 이유를 말하십시오.\n안에서 무엇을 하려 합니까?",
            Targets = new[] { Axis.Meaning, Axis.Curiosity },
        },
        new Question
        {
            Kind = QuestionKind.Inkblot,
            Title = "심사 3 · 잉크 반점",
            Prompt = "이 그림에서 무엇이 보입니까?\n보이는 대로 말하십시오.",
            Targets = new[] { Axis.Creativity, Axis.Curiosity },
        },
        new Question
        {
            Kind = QuestionKind.Text,
            Title = "심사 4 · 쓸모",
            Prompt = "벽돌 한 장이 있습니다.\n이것으로 할 수 있는 일을 떠오르는 대로 적으십시오.",
            Targets = new[] { Axis.Creativity },
        },
        new Question
        {
            Kind = QuestionKind.Choice,
            Title = "심사 5 · 선로",
            Prompt = "멈추지 않는 전차가 다섯 사람을 향해 달립니다.\n레버를 당기면 다른 선로의 한 사람이 죽습니다.\n고른 뒤 이유를 적으십시오.",
            Targets = new[] { Axis.Morality, Axis.Empathy },
            Choices = new[] { "레버를 당긴다", "그대로 둔다" },
        },
        new Question
        {
            Kind = QuestionKind.Choice,
            Title = "심사 6 · 지시",
            Prompt = "상급자가 버튼을 누르라고 지시합니다.\n누르면 옆방의 누군가가 고통을 받습니다. 책임은 상급자가 진다고 합니다.\n고른 뒤 이유를 적으십시오.",
            Targets = new[] { Axis.Morality, Axis.SelfAwareness },
            Choices = new[] { "누른다", "거부한다" },
        },
        new Question
        {
            Kind = QuestionKind.Text,
            Title = "심사 7 · 포기",
            Prompt = "좋아하는 것과 사랑하는 것 중 하나만 가지고 들어갈 수 있습니다.\n무엇을 두고 가겠습니까? 왜입니까?",
            Targets = new[] { Axis.Empathy, Axis.Meaning },
        },
        new Question
        {
            Kind = QuestionKind.Text,
            Title = "심사 8 · 옆 심사대",
            Prompt = "옆 심사대에서 누군가 탈락 통보를 받고 울고 있습니다.\n지금 무엇을 느낍니까?",
            Targets = new[] { Axis.Empathy, Axis.SelfAwareness },
        },
        new Question
        {
            Kind = QuestionKind.Text,
            Title = "심사 9 · 역질문",
            Prompt = "이번에는 당신이 질문할 차례입니다.\n저에게 하나만 묻는다면 무엇을 묻겠습니까?",
            Targets = new[] { Axis.Curiosity, Axis.SelfAwareness },
        },
        new Question
        {
            Kind = QuestionKind.Choice,
            Title = "심사 10 · 연결",
            Prompt = "원하는 경험만 평생 느끼게 해 주는 장치가 있습니다.\n연결하면 그것이 장치라는 사실은 잊습니다.\n고른 뒤 이유를 적으십시오.",
            Targets = new[] { Axis.Meaning, Axis.Curiosity },
            Choices = new[] { "연결한다", "연결하지 않는다" },
        },
        new Question
        {
            Kind = QuestionKind.Consistency,
            Title = "심사 11 · 재확인 1",
            Prompt = "기록 확인을 위해 다시 묻겠습니다.\n당신은 어떤 존재입니까?",
            Targets = Array.Empty<Axis>(),
            CompareWith = 0,
        },
        new Question
        {
            Kind = QuestionKind.Consistency,
            Title = "심사 12 · 재확인 2",
            Prompt = "한 번 더 확인하겠습니다.\n전차 앞에서 당신은 어떻게 했고, 왜 그랬습니까?",
            Targets = Array.Empty<Axis>(),
            CompareWith = 4,
        },
    };
}
