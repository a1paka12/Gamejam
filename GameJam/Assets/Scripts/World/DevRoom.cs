using UnityEngine;

// 개발자 방(뉴스를 보는 방). 팀원 맵의 작은 사무실을 그대로 쓴다.
// 씬을 만들 때 PlaySceneBuilder가 이 컴포넌트를 하나 달아 두고, 실행 중에는 WorldBridge가 찾아 쓴다.
// 없으면(맵 없는 씬, 방을 못 찾은 경우) 뉴스는 지금처럼 전체 화면으로만 나온다.
public class DevRoom : MonoBehaviour
{
    // 책상 앞에 앉은 눈높이. 방과 모니터가 함께 보이는 자리.
    public Transform ViewPoint;
    public float ViewFov = 55f;

    // 뉴스가 나오는 책상 모니터. Screen.ViewPoint가 화면이 가득 차는 자리다.
    public MonitorScreen Screen;

    // 방 안의 빛(모니터 빛, 책상 등). 뉴스 화면이 켜지고 꺼질 때 세기를 같이 움직인다.
    public Light[] ScreenLights;
}
