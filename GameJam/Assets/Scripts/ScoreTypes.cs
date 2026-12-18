// 채점·판정 결과 타입. UI 쪽과 공유하는 계약이라 필드 이름을 바꾸지 않는다.

public class ScoreResult
{
    public float[] Scores;      // 길이 6, Axis 순서, 0~100. 이 문항이 채점하지 않는 축은 -1
    public float Consistency;   // 0~100. Consistency 문항이 아니면 -1
    public string Comment;      // 심사관의 한 줄 반응(한국어, 건조한 관료 말투)
    public bool Offline;        // LLM 실패로 오프라인 채점을 썼으면 true
}

public class Verdict
{
    public float[] AxisAverages; // 길이 6, 0~100. 한 번도 채점 안 된 축은 50
    public float StdDev;         // 여섯 축 평균값의 표준편차
    public float Consistency;    // 0~100. 측정 안 됐으면 50
    public float MachineScore;   // 0~100
    public bool IsMachine;       // MachineScore >= GameConfig.MachineThreshold
}
