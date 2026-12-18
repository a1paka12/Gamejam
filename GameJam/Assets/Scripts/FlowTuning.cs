using UnityEngine;

// 손버릇 연출에 쓰는 값과 문구.
//  - 넘어가는 버튼(주 버튼)은 화면마다 같은 자리·크기·모양. 부 버튼은 떨어진 자리에 작고 흐리게.
//  - 3D 과제에서 예측대로 하면 바로 넘어가고, 다르게 하면 "장부 정정 중"으로 잠깐 멈춘다.
//  - 13번 기록 확인의 갈래 문구와 엔딩 요약 첫 항목 문구.
// 좌표는 GameFlow.Place와 같다(1920x1080 stage 왼쪽 위 기준, y는 아래로).
public static class FlowTuning
{
    // ---------- 색 (화면 전체의 색은 여기 한곳. GameFlow.UI의 색 이름은 이 값을 가리킨다) ----------
    // 대비(WCAG, 배경 #101216 기준): 본문 13.7:1, 흐린 글 5.0:1, 강조 8.2:1.
    public static readonly Color BgColor = new Color32(0x10, 0x12, 0x16, 0xFF);
    public static readonly Color PaperColor = new Color32(0x16, 0x19, 0x1E, 0xFF);
    public static readonly Color FieldColor = new Color32(0x18, 0x1C, 0x22, 0xFF);
    public static readonly Color FieldDisabled = new Color32(0x14, 0x16, 0x1A, 0xFF);
    public static readonly Color MaskColor = new Color32(0x2A, 0x2F, 0x37, 0xFF);
    public static readonly Color TextColor = new Color32(0xD9, 0xDD, 0xE2, 0xFF);
    public static readonly Color DimColor = new Color32(0x7C, 0x85, 0x90, 0xFF);
    public static readonly Color AccentColor = new Color32(0x86, 0xB5, 0xAB, 0xFF); // 청록 강조색
    public static readonly Color HumanColor = new Color32(0xC4, 0x92, 0x80, 0xFF);
    public static readonly Color ButtonColor = new Color32(0x24, 0x29, 0x31, 0xFF);
    public static readonly Color ButtonHover = new Color32(0x2F, 0x36, 0x40, 0xFF);
    public static readonly Color ButtonPressed = new Color32(0x1C, 0x20, 0x26, 0xFF);
    public static readonly Color ChoiceSelected = new Color32(0x35, 0x52, 0x4D, 0xFF);
    public static readonly Color ChoiceSelectedHover = new Color32(0x3E, 0x5E, 0x58, 0xFF);

    // ---------- 버튼 테두리 ----------
    // 모든 버튼 안쪽 가장자리에 BorderWidth px 선. 배경(#101216) 대비 3:1 이상.
    public const float BorderWidth = 2f;
    public static readonly Color ButtonBorder = new Color32(0x6B, 0x74, 0x80, 0xFF);    // 일반 버튼 3.96:1
    public static readonly Color PrimaryBorder = AccentColor;                            // 주 버튼 8.22:1
    public static readonly Color SecondaryBorder = new Color32(0x62, 0x6B, 0x77, 0xFF); // 부 버튼 3.47:1
    public static readonly Color SelectedBorder = AccentColor;                           // 9번 등에서 고른 쪽

    // ---------- 주 버튼 ----------
    // 오른쪽 아래. 자막(y 825~915, 가운데 정렬)과 기록 줄(왼쪽 정렬), 12~14번 랙 자리(y 780까지)를 피한다.
    public const float PrimaryX = 1500f;
    public const float PrimaryY = 900f;
    public const float PrimaryW = 300f;
    public const float PrimaryH = 80f;
    public const int PrimaryFontSize = 30;
    public static readonly Color PrimaryColor = new Color32(0x2B, 0x40, 0x3C, 0xFF);
    public static readonly Color PrimaryHover = new Color32(0x35, 0x4E, 0x49, 0xFF);

    // ---------- 부 버튼 ----------
    // 왼쪽, 주 버튼과 멀리. 기록 줄(y 935)보다 위.
    public const float SecondaryX = 120f;
    public const float SecondaryY = 760f;
    public const float SecondaryW = 220f;
    public const float SecondaryH = 60f;
    public const int SecondaryFontSize = 26;
    public static readonly Color SecondaryColor = new Color32(0x18, 0x1C, 0x22, 0xFF);
    public static readonly Color SecondaryHover = new Color32(0x22, 0x27, 0x2E, 0xFF);
    public static readonly Color SecondaryTextColor = new Color32(0x8E, 0x97, 0xA2, 0xFF); // 부 버튼 바탕 대비 5.78:1

    // ---------- 따르면 빠르고, 어기면 걸리적거린다 ----------
    // 예측대로 한 과제(정정하지 않는 한 곳 포함)의 기록 줄 유지 시간. 보통은 GameConfig.RecordLineHoldSec.
    public const float FollowRecordHoldSec = 1.0f;
    // 예측과 다르게 한 과제에서 반응 줄 전에 멈추는 시간과 점 하나가 늘어나는 간격.
    public const float CorrectionPauseSec = 2.5f;
    public const float CorrectionDotSec = 0.6f;
    public const string CorrectingLabel = "장부 정정 중";
    // 기록 줄은 다음 과제의 첫 대사가 나올 때까지 남긴다. 그래도 뜬 뒤 이만큼은 보인다.
    public const float RecordMinVisibleSec = 2f;
    // 기록 줄 끝의 "특이점 n건"만 크고 밝게. 기록 줄(24) 기준선에 맞추려고 위로 올린다.
    public const int RecordCountFontSize = 36;
    public const float RecordCountOffsetY = -10f;
    // 그 과제에서 특이점이 늘었으면 숫자를 강조색으로 잠깐 두었다가 본문색으로 바꾼다.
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
