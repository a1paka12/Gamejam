// 팀원마다 바꿀 수 있는 값은 여기 모아 둔다.
public static class GameConfig
{
    // Claude API (Messages).
    public const string ApiUrl = "https://api.anthropic.com/v1/messages";
    public const string ApiVersion = "2023-06-01";
    public const string Model = "claude-haiku-5-5";
    public const int MaxTokens = 300;

    // 키는 저장소에 올리지 않는다. 환경 변수가 먼저, 없으면 프로젝트 폴더(GameJam/)의 이 파일.
    public const string ApiKeyEnv = "ANTHROPIC_API_KEY";
    public const string ApiKeyFile = ".env";

    public const int RequestTimeoutSec = 30;

    // 기계 판정 점수가 이 값 이상이면 "인간 실격"(= 클리어).
    public const float MachineThreshold = 70f;

    // 표준편차 1점당 기계 점수 감점. 표준편차 25면 0점이 된다.
    public const float StdPenalty = 4f;

    // 기계 점수에서 일관성이 차지하는 비율.
    public const float ConsistencyWeight = 0.25f;

    // 속답 구간에서 진술 하나에 주는 시간(초). 넘기면 무응답.
    public const float RapidSecondsPerItem = 4f;
}
