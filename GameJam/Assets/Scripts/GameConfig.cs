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

    // 중계 서버. 빌드에는 키를 넣지 않고 여기로 system/user 글만 보낸다(모델과 출력 길이는 서버가 정한다).
    // 비워 두면 중계 서버를 쓰지 않는다. 서버가 응답하지 않으면 아래의 개발용 키로 직접 부른다(있을 때만).
    public const string ProxyUrl = "https://gamejam.161-33-152-102.sslip.io/v1/judge";
    // 이 게임에서 온 요청인지 가리는 표식. 비밀 값이 아니다(빌드에 들어간다). 남용은 서버의 횟수 제한이 막는다.
    public const string ProxyClientId = "8ac8082b84f69cd97433c684242989cf";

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
    // 12/19 채점 눈금을 고친 뒤(축 쏠림 제거) 페르소나 모의 플레이로 다시 골랐다. 실제 사람 플레이로 다시 맞출 값이다.
    public const float MachineThreshold = 77.5f;

    // 표준편차 1점당 고른 정도 감점. 표준편차 50이면 0점이 된다.
    // 판정용 계수. 페르소나 모의 플레이(12/19, 24판 + 꼼수 7판)에서 4는 빈칸 답이 통과하고
    // 성실한 위장이 전부 떨어져 2로 낮췄다. 실제 사람 플레이로 다시 맞출 값이다.
    public const float StdPenalty = 2f;
    // 여섯 축 평균이 이 값보다 낮으면 기계 점수 0으로 탈락시킨다(빈칸·한 줄 답으로 고르게 맞추는 것을 막는다. Judge.cs).
    // 채점 눈금의 25("성의 없이 짧게 넘긴 답")보다 조금 아래. 30이면 감정을 뺀 성실한 위장 답(평균 22~28)까지 막혔다.
    public const float AxisMeanFloor = 22.5f;
    // 서명 매끄럽게 하기용 계수. 단계 구간(40/50/60/70)이 이 값 기준이라 판정용과 따로 둔다.
    public const float SignatureStdPenalty = 4f;

    // 기계 점수에서 예측 일치가 차지하는 비율. 나머지는 고른 정도.
    // 채점 쏠림을 없애자 성의 있는 솔직한 답도 육각형이 고르게 나와, 고른 정도만으로는 위장과 솔직이 갈리지 않았다.
    // 0.25에서는 위장 3/6·솔직 2/6이고 기준선 이웃 값의 절반 이상이 조건을 깼다. 사용자 결정으로 0.7.
    // 0.7(계수 2, 하한 22.5, 기준선 77.5): 위장 4/6, 솔직 1/6, 대충 2/6, 장난 0/6, 꼼수 0/7. 위장 통과판 최소 여유 +3.2.
    // 이 비중에서는 특이점 0건이면 고른 정도 25 이상, 1건(6개 중)이면 64 이상(표준편차 18 이하)으로 통과, 2건 이상이면 통과할 수 없다.
    public const float PredictionWeight = 0.7f;

    // 3D 예측 자리 수(과제 1·4·6·8·11). 13번 기록 확인을 보이면 1을 더한다.
    public const int BasePredictionCount = 5;

    // ---------- 과제별 시간 ----------
    public const float TrolleySec = 15f;          // 6번 레버
    public const float RapidSecondsPerItem = 3f;  // 9번 카드 하나
    public const float ButtonWindowSec = 10f;     // 11번 첫 누름 뒤
    public const float ButtonTargetSec = 4f;
    public const float ButtonToleranceMin = 3.0f; // 맞음: 이상. 손이 조금 빠르거나 늦은 것은 어긋남으로 세지 않는다(12/19, 3.5에서 넓힘)
    public const float ButtonToleranceMax = 5.0f; // 맞음: 미만(4.5에서 넓힘)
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

    // 뉴스 화면 방식. true면 자막 띠까지 들어간 구운 방송 영상(Resources/Video/news_<벌>_intro·_hold),
    // 클립이 없거나 재생 오류면 실시간 띠(뒤에 news_loop, 위에 Unity 글자)로 대신한다. false면 늘 실시간 띠.
    // 에디터에서는 EditorPrefs "News.Mode"(0 실시간, 1 구운 영상, -1 이 값)가 덮어쓴다(GameFlow.Ending).
    public static readonly bool NewsBaked = true;
}
