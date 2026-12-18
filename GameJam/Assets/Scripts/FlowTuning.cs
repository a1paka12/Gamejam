using UnityEngine;

// 손버릇 연출에 쓰는 값과 문구.
//  - 넘어가는 버튼(주 버튼)은 화면마다 같은 자리·크기·모양. 부 버튼은 떨어진 자리에 작고 흐리게.
//  - 3D 과제에서 예측대로 하면 바로 넘어가고, 다르게 하면 "장부 정정 중"으로 잠깐 멈춘다.
//  - 13번 기록 확인의 갈래 문구와 엔딩 요약 첫 항목 문구.
// 좌표는 GameFlow.Place와 같다(1920x1080 stage 왼쪽 위 기준, y는 아래로).
public static class FlowTuning
{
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
    public const float SecondaryW = 200f;
    public const float SecondaryH = 56f;
    public const int SecondaryFontSize = 24;
    public static readonly Color SecondaryColor = new Color32(0x18, 0x1C, 0x22, 0xFF);
    public static readonly Color SecondaryHover = new Color32(0x22, 0x27, 0x2E, 0xFF);
    public static readonly Color SecondaryTextColor = new Color32(0x7C, 0x85, 0x90, 0xFF);

    // ---------- 따르면 빠르고, 어기면 걸리적거린다 ----------
    // 예측대로 한 과제(정정하지 않는 한 곳 포함)의 기록 줄 유지 시간. 보통은 GameConfig.RecordLineHoldSec.
    public const float FollowRecordHoldSec = 1.0f;
    // 예측과 다르게 한 과제에서 반응 줄 전에 멈추는 시간과 점 하나가 늘어나는 간격.
    public const float CorrectionPauseSec = 2.5f;
    public const float CorrectionDotSec = 0.6f;
    public const string CorrectingLabel = "장부 정정 중";

    // ---------- 13번 기록 확인 ----------
    // 3번에서 "예"(고치지 않겠다)라고 한 판에서 [아닙니다]를 누르면 한 번 더 묻는다.
    public const string T13_PromiseReminder = "3번 과제에서 고치지 않겠다고 하셨습니다.";
    public const string T13_Keep = "그대로 둡니다";
    public const string T13_Fix = "고칩니다";
    // 제한 시간 안에 아무것도 누르지 않음. 받아들임과 따로 센다.
    public const string T13_NoResponse = "응답이 없습니다. 기록대로 둡니다.";

    // ---------- 엔딩 요약 첫 항목(근거 문장) ----------
    // 성향 문장은 Script.Sum_AcceptB를 그대로 쓴다.
    public const string Sum_AcceptInSecA = "{0}번 과제 기록을 {1}초 만에 맞다고 하셨습니다.";
    public const string Sum_KeptA = "{0}번 과제 기록을 고치려다 그대로 두셨습니다.";
    public const string Sum_NoResponseA = "{0}번 과제 기록을 고치지 않으셨습니다.";
}
