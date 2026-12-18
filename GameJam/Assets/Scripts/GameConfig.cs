// 팀원마다 바꿀 수 있는 값은 여기 모아 둔다.
public static class GameConfig
{
    // ---------- 개발 편의 ----------
    // 이 과제부터 시작한다(1~14). 1이면 시작 뉴스부터 정상 진행. 앞 과제 기록은 빈 값으로 둔다.
    public const int DebugStartTask = 1;

    // ---------- Claude API (Messages) ----------
    public const string ApiUrl = "https://api.anthropic.com/v1/messages";
    public const string ApiVersion = "2023-06-01";
    public const string Model = "claude-haiku-5-5";
    public const int MaxTokens = 300;

    // 키는 저장소에 올리지 않는다. 환경 변수가 먼저, 없으면 프로젝트 폴더(GameJam/)의 이 파일.
    public const string ApiKeyEnv = "ANTHROPIC_API_KEY";
    public const string ApiKeyFile = ".env";

    // HTTP 요청 자체의 시간 제한(ClaudeClient). 채점은 뒤에서 돌므로 길어도 진행을 막지 않는다.
    public const int RequestTimeoutSec = 30;

    // 화면 쪽에서 기다리는 시간 제한(대본 10절 LLM 운영). 넘기면 고정 문구.
    public const float ReactionTimeoutSec = 3f;   // (가) 과제 뒤 한 줄 반응
    public const float PredictionTimeoutSec = 3f; // (라) 글 과제 예측 문장
    public const float SummaryTimeoutSec = 8f;    // (다) 엔딩 성향 서술
    // 채점은 기다리지 않는다. 판정 화면 직전까지 안 끝난 채점은 오프라인 채점으로 바꾼다.

    // 호출이 연속 이만큼 실패하면 그 판의 남은 LLM 호출을 하지 않는다.
    public const int LlmMaxConsecutiveFailures = 2;

    // ---------- 판정 (서사 브리프 13절, 나 안) ----------
    // 기계 점수가 이 값 이상이면 "인간 실격"(= 위장 성공).
    public const float MachineThreshold = 70f;

    // 표준편차 1점당 고른 정도 감점. 표준편차 25면 0점이 된다.
    public const float StdPenalty = 4f;

    // 기계 점수에서 예측 일치가 차지하는 비율. 나머지는 고른 정도.
    public const float PredictionWeight = 0.25f;

    // 3D 예측 자리 수(과제 1·4·6·8·11). 13번 기록 확인을 보이면 1을 더한다.
    public const int BasePredictionCount = 5;

    // ---------- 과제별 시간 ----------
    public const float TrolleySec = 15f;          // 6번 레버
    public const float RapidSecondsPerItem = 3f;  // 9번 카드 하나
    public const float ButtonWindowSec = 10f;     // 11번 첫 누름 뒤
    public const float ButtonTargetSec = 4f;
    public const float ButtonToleranceMin = 3.5f; // 맞음: 이상
    public const float ButtonToleranceMax = 4.5f; // 맞음: 미만
    public const float NarrationIdleSec = 10f;    // 4번 갈림길에서 멈춰 있으면 T04.R3 한 번
    public const float RecordCheckLimitSec = 20f; // 13번 기록 확인. 0이면 제한 없음
    public const float FileDeleteLimitSec = 60f;  // 14번 파일 삭제. 0이면 제한 없음(game-designer 몫, 임시)

    // ---------- 화면 연출 ----------
    public const float SideBySideSec = 2.5f;      // 글 과제 제출 뒤 예측·기록 두 줄
    public const float RecordLineHoldSec = 2.5f;  // 과제 끝 기록 줄
    public const float SummaryItemGapSec = 3f;    // 엔딩 요약 항목 간격
    public const float TypeCharSec = 0.035f;      // 자막 글자 찍는 간격

    // 입력칸이 이만큼 계속 비어 있어야 "전부 비움"으로 본다(한글 조합 중 순간 빈칸을 세지 않으려고).
    public const float EmptyConfirmSec = 0.25f;

    // 플레이어 답을 화면에 다시 낼 때 이보다 짧으면 인용하지 않고 고정 문구로 간다.
    public const int MinQuoteChars = 5;
}
