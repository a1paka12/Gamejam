using UnityEngine;

// 화면 모양과 손버릇 연출에 쓰는 값과 문구.
//  - 넘어가는 버튼(주 버튼)은 화면마다 같은 자리·크기·모양(오른쪽 아래, 채운 모양). 부 버튼은 그 왼쪽에 테두리만.
//  - 3D 과제에서 예측대로 하면 바로 넘어가고, 다르게 하면 "장부 정정 중"으로 잠깐 멈춘다.
//  - 13번 기록 확인의 갈래 문구와 엔딩 요약 첫 항목 문구.
// 좌표는 GameFlow.Place와 같다(1920x1080 stage 왼쪽 위 기준, y는 아래로).
public static class FlowTuning
{
    // ---------- 색 (화면 전체의 색은 여기 한곳. GameFlow.UI의 색 이름은 이 값을 가리킨다) ----------
    // 시안 "Screen-only HUD": 순검정 바탕, 흰색과 회색 단계, 남색(주 버튼)만. 초록·청록은 쓰지 않는다.
    // 붉은 기(AlertColor)는 정정·특이점에만. 값은 시안 그림(hud_screen_only_neodgm.png)의 픽셀을 잰 것.
    // 이 프로젝트는 선형 색 공간이라 UI 반투명 합성이 선형에서 일어난다(검정 위 흰색 알파 0.035가 sRGB 0.2로 보인다).
    // 그래서 옅은 선·칸은 반투명 흰색 대신 화면에 보일 색을 불투명으로 쓴다. 꼭 반투명이어야 하면 알파 ≈ 원하는 밝기^2.2.
    public static readonly Color BgColor = new Color32(0x00, 0x00, 0x00, 0xFF);
    public static readonly Color PaperColor = new Color32(0x0B, 0x0C, 0x0F, 0xFF);   // 틀 바탕(서명란, 그림 자리)
    public static readonly Color FieldColor = new Color32(0x16, 0x17, 0x1B, 0xFF);   // 입력 상자 바탕(시안 #0E0E0E보다 조금 밝게)
    public static readonly Color FieldDisabled = new Color32(0x0C, 0x0D, 0x10, 0xFF);
    public static readonly Color MaskColor = new Color32(0x42, 0x44, 0x4A, 0xFF);    // 테두리·꺼진 눈금(시안 입력 상자 위 테두리 #424242)
    public static readonly Color TextColor = new Color32(0xE8, 0xEA, 0xEE, 0xFF);
    public static readonly Color DimColor = new Color32(0x8A, 0x90, 0x9B, 0xFF);     // 흐린 글자
    public static readonly Color FaintColor = new Color32(0x5A, 0x60, 0x6B, 0xFF);   // 아주 흐린 글자, 회색 선
    public static readonly Color PanelColor = new Color32(0x0B, 0x0C, 0x0F, 0xFF);
    public static readonly Color CellColor = new Color32(0x12, 0x14, 0x18, 0xFF);
    public static readonly Color Line2Color = new Color32(0x1A, 0x1D, 0x22, 0xFF);   // 기록 줄 사이 옅은 선
    public static readonly Color BracketColor = new Color32(0x30, 0x31, 0x35, 0xFF); // 가운데 영역 네 모서리 꺾쇠(시안 #171717~#303030)
    public static readonly Color RuleColor = new Color32(0x70, 0x72, 0x77, 0xFF);    // 회색 선(제목 밑줄, 긴 선, 꼬리표 선. 시안 #626262~#787878)
    public static readonly Color ChoiceOffFill = new Color32(0x0A, 0x0B, 0x0D, 0xFF); // 꺼진 선택지 바탕(불투명)
    public static readonly Color TickDoneColor = new Color32(0xA8, 0xAA, 0xAE, 0xFF); // 끝난 과제 눈금
    public static readonly Color GridColor = new Color32(0x0B, 0x0B, 0x0C, 0xFF);    // 바탕 격자(시안 밝기 3~7, 거의 안 보임)
    public static readonly Color NavyColor = new Color32(0x29, 0x3B, 0x59, 0xFF);    // >> 버튼 채움(시안 #293B59)
    public static readonly Color NavyHover = new Color32(0x36, 0x4C, 0x73, 0xFF);
    public static readonly Color NavyDim = new Color32(0x16, 0x1D, 0x2E, 0xFF);      // 누름을 받기 전·꺼진 >> 버튼
    public static readonly Color NavyEdge = new Color32(0x8C, 0x98, 0xA8, 0xFF);     // >> 버튼 테두리(시안 #74818C보다 조금 밝게)
    public static readonly Color ChoiceFill = new Color32(0x10, 0x11, 0x15, 0xFF);   // 선택지 버튼 바탕(불투명, 3D 위에서도 읽히게)
    // 강조 = 글자색 그대로(밝기로 강조). 이름은 다른 파일(MonitorScreen 등)이 읽으므로 남긴다.
    public static readonly Color AccentColor = TextColor;
    public static readonly Color HumanColor = new Color32(0xC4, 0x92, 0x80, 0xFF);   // "사람" 표시(판정 도장, 응답 없음 도장)
    public static readonly Color ButtonColor = new Color32(0x11, 0x14, 0x1A, 0xFF);
    public static readonly Color ButtonHover = new Color32(0x1B, 0x1F, 0x27, 0xFF);
    public static readonly Color ButtonPressed = new Color32(0x0E, 0x10, 0x15, 0xFF);
    public static readonly Color ChoiceSelected = TextColor;   // 9번 등에서 고른 쪽
    public static readonly Color ChoiceSelectedHover = TextColor;
    // 줄어드는 막대가 얼마 남지 않았을 때의 색(붉은 기 대신 밝은 남회색).
    public static readonly Color TimerLowColor = NavyEdge;

    // ---------- HUD 움직임 ----------
    // 선은 왼쪽에서 LineDrawSec에 걸쳐 감속하며 그어지고, 글자는 선이 닿은 뒤 TextInSec에 걸쳐 뜬다.
    public const float LineDrawSec = 0.32f;
    public const float TextInSec = 0.2f;
    // 원형 표식: 쉴 때는 EmblemBreathSec 주기로 밝기가 IdleLow~IdleHigh를 오가고, 말하는 동안 Talk 밝기로 맥동한다.
    public const float EmblemBreathSec = 3.2f;
    // 표식 밝기는 알파로 준다(선형 합성이라 알파 0.3이 sRGB 0.58쯤으로 보인다).
    public const float EmblemIdleLow = 0.28f;
    public const float EmblemIdleHigh = 0.42f;
    public const float EmblemTalk = 1f;
    public const float EmblemGlowAlpha = 0.1f;
    // 바탕 격자: 160 간격 메시 선, 색은 GridColor(불투명). 끄려면 false.
    public const bool ShowGrid = true;
    public const float GridStep = 160f;
    // 3D 위 화면의 위·아래 어둡게 하는 정도(검정 알파. 선형 합성이라 sRGB로 덜 어두워 보여 높게 잡는다).
    public const float ShadeTopAlpha = 0.85f;
    public const float ShadeBottomAlpha = 0.9f;

    // 정정·특이점에만 잠깐 쓰는 붉은 기. "정정했습니다."가 뜰 때와 "특이점 n건"이 오를 때만.
    public static readonly Color AlertColor = new Color32(0xC8, 0x54, 0x3F, 0xFF);
    // 붉은 기를 두는 시간(글자가 다 찍힌 뒤)과 본문색으로 돌아가는 시간.
    public const float AlertHoldSec = 0.6f;
    public const float AlertFadeSec = 0.8f;

    // ---------- 화면 켜짐/꺼짐 ----------
    // 새 화면은 ScreenInSec에 걸쳐 감속하며 나타나고(살짝 커지며), 앞 화면은 ScreenOutSec에 걸쳐 사라진다.
    // UiGroup(화면 전체)은 맵 쪽이 움직이므로 여기서는 화면 안쪽(Screen)만 움직인다.
    public const float ScreenInSec = 0.25f;
    public const float ScreenOutSec = 0.18f;
    // 뉴스: 개발자 방에 앉은 시점에서 모니터 속 뉴스를 보는 시간(그 뒤 모니터로 다가간다). 월드 고리가 있을 때만.
    public const float NewsRoomHold = 2.0f;
    public const float ScreenInScale = 1f; // 키우지 않는다(모니터 평소 화면의 제목·밑줄과 같은 자리에서 그대로 겹치게)
    // 화면이 뜬 뒤 생기는 버튼이 나타나는 시간.
    public const float ButtonInSec = 0.2f;

    // ---------- 모니터 느낌(글 과제 화면만) ----------
    // 주사선 불투명도(4% 이하), 가장자리 어둡게 하는 정도(모서리 최대).
    public const float ScanlineAlpha = 0.035f;
    public const float VignetteAlpha = 0.12f;
    // 맵 과제 자막 띠의 가장 짙은 불투명도(띠 아래쪽). 위로 갈수록 옅어진다.
    public const float BandAlpha = 0.88f;
    // 맵 과제에서 설명 글·진행 표시 뒤에 까는 바탕의 불투명도.
    public const float PlateAlpha = 0.78f;
    // 14번(맵 과제)에서 말 조각 칼럼의 불투명도. 가운데 단말을 가리지 않게 오른쪽 끝에 흐리게 둔다.
    public const float Rack14Alpha = 0.45f;

    // ---------- 버튼 ----------
    // 모서리를 깎은 HUD 틀. 상태는 GameFlow.UI의 버튼 모양 갱신(UpdateSkins)이 칠한다.
    //  >> 버튼: 남색 채움 + 밝은 테두리. 올리면 밝은 남색. 하는 일(제출·계속)은 버튼 왼쪽 선 위 작은 글씨.
    //  선택지(예/아니오, 문, 서명): 어두운 바탕 + 흐린 테두리. 올리거나 고르면 남색으로 채워진다.
    //  생긴 뒤 ButtonArmSec 동안은 흐린 색에서 밝아진다(누름을 받지 않는 시간을 눈에 보이게).
    //  부 버튼: 테두리만. 올리면 밝아진다.
    public const float BorderWidth = 1f;
    public const float ButtonHoverSec = 0.12f;
    public const float ButtonPressDim = 0.18f;
    public static readonly Color ButtonBorder = TextColor;      // 주 버튼·선택지 테두리
    public static readonly Color PrimaryBorder = TextColor;
    public static readonly Color SecondaryBorder = MaskColor;   // 부 버튼·입력칸 테두리
    public static readonly Color SelectedBorder = TextColor;

    // ---------- 주 버튼 ----------
    // 가운데 긴 선 오른쪽 끝(x 1504까지, y 616)에 걸친다. 선이 없는 화면은 오른쪽 아래(y 968). 높이 48.
    public const float PrimaryX = 1512f;   // 글자에 맞춰 줄기 전의 기본 자리(쓰지 않으면 무시)
    public const float PrimaryY = 976f;
    public const float PrimaryW = 184f;
    public const float PrimaryMinW = 160f;
    public const float ButtonPadX = 32f;
    public const float PrimaryH = 48f;
    public const int PrimaryFontSize = 32;
    public static readonly Color PrimaryColor = TextColor;      // 올렸을 때의 채움
    public static readonly Color PrimaryHover = TextColor;
    public static readonly Color PrimaryTextColor = BgColor;    // 채워졌을 때의 글자

    // ---------- 부 버튼 ----------
    // 주 버튼 왼쪽 ButtonGap 떨어진 같은 줄. 가로는 글자에 맞추고 SecondaryMinW 이상.
    public const float SecondaryX = 1248f; // 주 버튼이 없을 때의 자리
    public const float SecondaryY = 976f;
    public const float SecondaryW = 240f;
    public const float SecondaryMinW = 128f;
    public const float SecondaryH = 48f;
    public const float ButtonGap = 16f;
    public const int SecondaryFontSize = 32;
    public static readonly Color SecondaryColor = BgColor;
    public static readonly Color SecondaryHover = BgColor;
    public static readonly Color SecondaryTextColor = DimColor;

    // ---------- 따르면 빠르고, 어기면 걸리적거린다 ----------
    // 예측대로 한 과제(정정하지 않는 한 곳 포함)의 기록 줄 유지 시간. 보통은 GameConfig.RecordLineHoldSec.
    public const float FollowRecordHoldSec = 1.0f;
    // 예측과 다르게 한 과제에서 반응 줄 전에 멈추는 시간과 점 하나가 늘어나는 간격.
    public const float CorrectionPauseSec = 2.5f;
    public const float CorrectionDotSec = 0.6f;
    public const string CorrectingLabel = "장부 정정 중";
    // 기록 줄은 다음 과제의 첫 대사가 나올 때까지 남긴다. 그래도 뜬 뒤 이만큼은 보인다.
    public const float RecordMinVisibleSec = 2f;
    // 기록 줄 끝의 "특이점 n건"만 크고 밝게. 기록 줄(22) 기준선에 맞추려고 위로 올린다.
    public const int RecordCountFontSize = 36;
    public const float RecordCountOffsetY = -12f;
    // 그 과제에서 특이점이 늘었으면 숫자를 붉은 기(AlertColor)로 잠깐 두었다가 본문색으로 바꾼다.
    public const float RecordCountFlashHoldSec = 0.4f;
    public const float RecordCountFlashFadeSec = 0.4f;

    // ---------- 버튼 ----------
    // 버튼이 생긴 뒤 이 시간 동안은 누름을 받지 않는다. 같은 자리에 주 버튼이 이어 생길 때
    // 더블클릭의 두 번째 클릭이 새 버튼(예: 3번 [예] 바로 뒤 [제출])을 누르지 않게.
    public const float ButtonArmSec = 0.4f;

    // ---------- 글 과제 ----------
    // 여러 줄로 쓰는 과제(Enter가 줄바꿈). 나머지는 입력칸에서 Enter가 제출이다.
    public static readonly int[] MultiLineTasks = { 5, 10 };
    public const string MultiLineHint = "줄을 바꾸려면 Enter, 제출은 버튼";
    // 플레이어 답을 화면에 다시 낼 최소 글자 수(공백·문장부호 뺀 글자·숫자). GameConfig.MinQuoteChars 대신 쓴다.
    // 자모뿐인 답과 같은 글자 반복은 TextFilter가 거른다.
    public const int MinQuoteChars = 3;

#if UNITY_EDITOR
    // 에디터 전용 진단 스위치. 켜면 글 입력 중 text, 조합 문자열, 최종 캡처 값을 Debug.Log로 찍는다.
    // 플레이어 글이 로그에 남으므로 빌드에는 들어가지 않는다(#if UNITY_EDITOR). 기본은 꺼 둔다.
    public static bool DebugIme = false;
#endif

    // ---------- 과제 1 서명 ----------
    // 서명란에 잉크가 없는데 [서명]을 누르면 띄우는 줄. 과제는 넘어가지 않는다.
    public const string SignEmptyLine = "서명란이 비어 있습니다.";

    // ---------- 문 옆 패널 ----------
    // 과제 3, 5, 7, 11이 끝난 뒤 패널이 뜨는 동안 다음 과제를 기다린다(서명이 있는 판만).
    public static readonly int[] DoorPauseAfterTasks = { 3, 5, 7, 11 };
    public const float DoorPauseSec = 1.8f;

    // ---------- 13번 기록 확인 ----------
    // 3번에서 "예"(고치지 않겠다)라고 한 판에서 [아닙니다]를 누르면 한 번 더 묻는다. 7번 대조 줄(T07.L1)과 같은 문장.
    public const string T13_PromiseReminder = Script.T07_L1;
    public const string T13_Keep = "그대로 둡니다";
    public const string T13_Fix = "고칩니다";
    // 제한 시간 안에 아무것도 누르지 않음. 받아들임과 따로 센다.
    public const string T13_NoResponse = "응답이 없습니다. 기록대로 둡니다.";

    // ---------- 엔딩 요약 첫 항목(근거 문장) ----------
    // 받아들인 갈래의 성향 문장은 Script.Sum_AcceptB를 그대로 쓴다.
    public const string Sum_AcceptInSecA = "{0}번 과제 기록을 {1}초 만에 맞다고 하셨습니다.";
    public const string Sum_KeptA = "{0}번 과제 기록을 고치려다 그대로 두셨습니다.";
    public const string Sum_NoResponseA = "{0}번 과제 기록을 고치지 않으셨습니다.";
    // 13번에서 끝내 고친 판(성향 문장은 Script.Sum_RejectB). 3번에서 고치지 않겠다고 했으면 뒤 문장을 덧붙인 쪽.
    public const string Sum_CorrectedA = "{0}번 과제 기록을 바로잡으셨습니다.";
    public const string Sum_CorrectedPromisedA = "{0}번 과제 기록을 바로잡으셨습니다. 3번 과제 전에는 고치지 않겠다고 하셨습니다.";
}
