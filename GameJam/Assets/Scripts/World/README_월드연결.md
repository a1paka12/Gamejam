# 진짜 맵에 심사 붙이기

시험용 씬은 메뉴 `Tools/심사/시험용 씬 만들기`로 만든다(`Assets/Scenes/WorldTest.unity`). 거기서 돌아가는 걸 보고 아래 순서로 옮기면 된다.

1. 플레이어 카메라에 `ClickRaycaster`를 붙인다. 플레이어(B4FirstPerson이 있는 오브젝트)에 `FixedCameraRig`를 붙이고 Camera Transform에 카메라, Disable While Fixed에 `B4FirstPerson`을 넣는다.
2. 빈 오브젝트 `GameFlow`를 만들고 `GameFlow` 컴포넌트를 붙인다. 플레이어에 CharacterController가 있으면 자동으로 안 생기니까 꼭 직접 둔다.
3. 빈 오브젝트 `WorldBridge`를 만들고 `WorldBridge`를 붙인다. 칸은 비워 둬도 씬에서 찾지만 Flow, Rig, Raycaster, Player를 채워 두는 게 확실하다.
4. 과제마다 트리거 BoxCollider + `TaskStation`을 놓고 Task Number를 적는다. 자식으로 빈 오브젝트 `CameraPoint`를 만들어 과제 중 보여 줄 위치와 방향을 잡고 Camera Point 칸에 넣는다. 같은 자리에서 이어 하는 과제(1·2·3, 6·7, 9·10, 12·13)는 같은 구역에 지점을 겹쳐 둔다.
5. 눌러야 하는 물건에 콜라이더 + `Clickable`을 붙이고 Task Number와 Action Id를 적는다(4 left/right, 6 grab, 8 a/b, 11 press, 14 open1~3·file1~3). 레버는 축에 `WorldLever`, 해치는 `VentHatch`를 쓴다.
6. 문은 `WorldDoor`를 붙이고 Open After Task(그 과제가 끝나면 열림)나 Open On Task + Open On Action(그 선택을 하면 열림)을 채운다. 걸음을 막는 문이 있어야 과제 순서가 꼬이지 않는다.
7. GameFlow에 `WaitBeforeTask` 고리가 들어가기 전에는 과제가 순서대로 자동 진행되고 시점만 지점으로 옮겨 다닌다. 고리가 들어오면 플레이어가 지점에 닿을 때 과제가 시작된다.
