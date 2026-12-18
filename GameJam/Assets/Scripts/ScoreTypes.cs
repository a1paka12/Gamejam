// 채점·판정 결과 타입. UI 쪽과 공유하는 계약이라 있던 필드 이름은 바꾸지 않는다.

public class ScoreResult
{
    public float[] Scores;      // 길이 6, Axis 순서, 0~100. 이 과제가 채점하지 않는 축은 -1
    public float Consistency;   // 나 안에서는 쓰지 않는다. 항상 -1
    public string Comment;      // LLM이 준 한 줄(지금은 화면에 쓰지 않음. 로그용)
    public bool Offline;        // LLM 실패로 오프라인 채점을 썼으면 true
}

public class Verdict
{
    public float[] AxisAverages;   // 길이 6, 0~100. 한 번도 채점 안 된 축은 50
    public float StdDev;           // 여섯 축 평균값의 모표준편차
    public float Uniformity;       // 고른 정도 = clamp(100 - StdDev × StdPenalty, 0, 100)
    public float PredictionMatch;  // 예측 일치 = 100 × (1 - 특이점 ÷ 예측 수), 0~100
    public int Anomalies;          // 특이점 건수
    public int PredictionCount;    // 예측 수
    public float Consistency;      // 옛 필드. PredictionMatch와 같은 값을 넣어 둔다
    public float MachineScore;     // 고른 정도 × (1 - w) + 예측 일치 × w
    public bool IsMachine;         // MachineScore >= GameConfig.MachineThreshold (인간 실격 = 위장 성공)
}
