# 복도 벽 키트 (19종)

`make_wall_kit.py` 하나가 부품을 짓고 `fbx/`로 내보낸 뒤, 부품별 그림(`renders/<이름>.png`)과 임시 복도 그림(`_corridor.png`, `_corridor_bare.png`, `_door.png`, `_door_bare.png`)을 뜨고, 끝으로 FBX를 다시 불러와 `verify.md`를 쓴다. 다시 돌려도 결과는 같다.

```
/Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python make_wall_kit.py
  -- --no-corridor            부품·확인만 (복도 그림 생략)
  -- --only WallPanel,DoorSkin 일부만 (복도·확인 생략)
  -- --samples 64              복도 그림 표본 수 (기본 96)
  -- --verify-only             FBX 재불러오기 확인만
```

내보내기 설정은 `art-source/vent-hatch/make_vent_hatch.py`와 같다(-Z 앞, Y 위, Apply Transform, 단위 1). 아래 축은 모두 Unity 기준이다.

## 공통 규칙

- 단위 m, +Y 위, **로컬 +Z가 벽(문짝) 면에서 방 쪽으로 나오는 방향**. 루트 회전 0, 스케일 1.
- 재질 슬롯: `Body` 짙은 도장 판, `Trim` 밝은 금속 테두리, `Dark` 틈·안쪽, `Emissive` 빛나는 면, `Cable` 전선·고무, `Glass`(DoorWindow만). 텍스처 없음, UV는 스마트 언랩.
- 스무드 셰이딩 + 가중 노멀(50도 넘는 모서리는 날카롭게). Unity에서 Normals는 `Import`로 둔다.
- 벽쪽을 보는 면은 지웠다(벽 뒤에서 보면 비어 있다). CeilingTray는 위를 보는 면, FloorStrip·ThresholdStrip은 아래를 보는 면도 지웠다.
- 볼트 머리가 판 앞으로 3~5mm 더 나온다(재불러오기 표의 Z 범위 차이는 이것 때문).
- 이어 붙이는 부품(WallPanel, WallPanelUpper, Baseboard, ConduitRun, CeilingTray)은 길이가 정확하고, 이음매는 부품 가장자리의 반쪽 홈 두 개가 만나 생긴다.

## 부품

| 부품 | 크기 (X × Y × Z) | 원점 | 늘이기 | 자식 | 슬롯 | 삼각형 |
|---|---|---|---|---|---|---|
| WallPanel | 1.20 × 2.40 × 0.03 | 벽 닿는 면 아래 가운데 | - | - | Body, Trim, Dark | 210 |
| WallPanelUpper | 1.20 × 0.60 × 0.03 (살 5줄) | 아래 가운데 | - | - | Body, Dark | 116 |
| Pilaster | 0.16 × 3.00 × 0.10 | 아래 가운데 | Y (몸통 홈이 늘어남) | - | Body, Trim, Dark | 140 |
| Baseboard | 1.20 × 0.14 × 0.035, 윗면 경사 | 아래 가운데 | - | - | Trim, Dark | 60 |
| ConduitRun | 2.40 × 0.195 × 0.09, 관 3줄 | 벽 닿는 면 한가운데 | - | - | Trim, Cable | 380 |
| VentGrille | 0.60 × 0.30 × 0.04 | 한가운데 | - | - | Body, Trim, Dark | 222 |
| SignPlate | 0.60 × 0.20 × 0.02 | 한가운데 | - | TextAnchor(빈, 0,0,0.014, +Z 바깥) | Body, Trim | 118 |
| JunctionBox | 0.24 × 0.32 × 0.09 (+위아래 배관 토막 0.08씩) | 상자 한가운데 | - | - | Body, Trim, Dark | 290 |
| WallLight | 0.90 × 0.08 × 0.07 | 한가운데 | - | Glow(아래·앞 렌즈) | Body, Trim / Emissive | 72 + 18 |
| CeilingTray | 2.40 × 0.275(매달린 깊이) × 0.39(걸이 포함, 트레이 0.30) | 천장 닿는 면 가운데, -Y로 매달림 | - | - | Trim, Cable | 628 |
| FloorStrip | 1.20 × 0.012 × 0.06 | 바닥 면 가운데 | - | Glow | Trim, Dark / Emissive | 70 + 18 |
| DoorHeader | 2.40 × 0.22 × 0.12 | 벽 닿는 면 **아래** 가운데(문 윗변) | - | Glow(가운데 표시창) | Body, Trim, Dark / Emissive | 172 + 18 |
| DoorSkin | 1.00 × 2.20 × 0.02 | 문짝 닿는 면 한가운데 | X, Y | - | Body, Trim, Dark | 112 |
| DoorWindow | 0.24 × 0.36 × 0.03, 둥근 틀 | 한가운데 | 안 함 | - | Trim, Dark, Glass | 238 |
| DoorHandle | 0.50 × 0.06 × 0.05 | 한가운데 | 안 함 | - | Trim, Cable | 264 |
| DoorKick | 1.00 × 0.22 × 0.012, 홈 3줄 | 아래 가운데 | X | - | Trim, Dark | 102 |
| DoorJamb | 0.12 × 2.40 × 0.08 | 아래 가운데 | Y | - | Trim, Dark, Cable | 70 |
| DoorPanelBox | 0.14 × 0.22 × 0.05 | 한가운데 | 안 함 | Glow(위 표시창) | Body, Trim, Dark / Emissive | 196 + 18 |
| ThresholdStrip | 1.00 × 0.012 × 0.16, 홈 6줄 | 바닥 면 가운데 | X | - | Trim, Dark | 114 |

부품별 메모
- WallPanel: 높이 1.0에 가로 이음선, 위 판(1.0~2.4)은 안쪽이 6mm 낮은 판. 볼트 8개(네 귀 + 이음선 위아래).
- Pilaster: 받침·갓 0.18씩, 몸통 앞면에 세로 홈. 맞붙은 벽판 이음을 덮는다(양쪽 벽판을 0.08씩 가림).
- ConduitRun: 굵은 관(Trim) 끝에 커플러 반쪽이 있어 이으면 커플러 하나가 된다. 클램프는 x = -1.12, 0, 1.12. 관 중심 높이 +0.055 / -0.012 / -0.060.
- JunctionBox: 위 배관 토막 끝이 원점에서 +0.24. 배관(ConduitRun) 아래 관 밑면에 닿게 하려면 상자 중심 = 배관 높이 - 0.312. 문짝 선·경첩(왼쪽)·잠금 자리(오른쪽).
- CeilingTray: 사다리형(가로대 0.3 간격)이라 아래에서 전선이 보인다. 걸이는 x = ±0.6이라 이으면 1.2 간격이 된다.
- DoorJamb: 로컬 +X 쪽 모서리에 고무 띠. 반대편 문설주는 X 스케일 -1로 뒤집어 쓴다.

## 권하는 배치 리듬 (임시 복도 4 × 3.3 × 12 m에서 시험한 값)

벽에 붙는 것은 벽면에서, 벽판 위에 붙는 것은 벽면 + 0.03(벽판 두께) 앞에 둔다. 벽 방향 좌표 s는 복도 시작에서 잰다.

| 부품 | 어디에 | 간격 | 높이(원점) | 비고 |
|---|---|---|---|---|
| Baseboard | 양쪽 벽 끝까지 | 1.2 (중심 0.6 + 1.2i) | 0 | 맨벽 칸에도 깐다 |
| WallPanel | 양쪽 벽 | 1.2 (Baseboard와 같은 자리) | 0 | 벽마다 12m에 한 칸은 비운다(왼벽 i=6, 오른벽 i=2처럼 두 벽을 엇갈리게) |
| WallPanelUpper | 벽판이 있는 칸마다 | 1.2 | 2.4 | 벽 높이가 3.0 넘을 때. 3.0~천장은 비워 둠 |
| Pilaster | 양쪽 벽 | 4.8 (벽판 4장마다, 이음 자리) | 0 | Y 스케일 = 벽 높이 / 3.0 (3.3이면 1.1) |
| ConduitRun | 한쪽 벽만 | 2.4로 이어서 끝까지 | 2.6 | 기둥(돌출 0.10)을 그대로 뚫고 지나가게 둔다 |
| JunctionBox | 배관 벽 | 9~12 | 배관 높이 - 0.312 (2.288) | 맨벽 칸에 두면 빈 칸이 덜 허전하다 |
| WallLight | 벽마다 VentGrille와 번갈아 | 6~8 | 2.2 | 왼벽 s=3.0, 오른벽 s=10.2 |
| VentGrille | 벽마다 WallLight와 번갈아 | 6~8 | 0.40 | 왼벽 s=10.2, 오른벽 s=4.2 |
| SignPlate | 필요한 곳 | - | 1.75 | |
| CeilingTray | 천장, 한쪽으로 치우쳐 | 2.4로 이어서 끝까지 | 천장 | 중심이 벽에서 0.85 (4m 복도에서 가운데선 + 1.15) |
| FloorStrip | 바닥 양쪽 가장자리 | 2.4 (중심 1.2 + 2.4i) | 0 | 중심이 벽면에서 0.085 (걸레받이 앞 0.05) |
| 천장 조명 | 가운데에서 조금 비켜 | 약 4 | | 시험 그림은 3개만 켰다 |

## 문 부품 배치 (시험 문: 구멍 1.2 × 2.3, 문짝 앞면이 벽면에서 0.06 안쪽)

| 부품 | 위치(원점) | 스케일 |
|---|---|---|
| DoorSkin | 문짝 앞면 한가운데 | X = 문짝 가로/1.0, Y = 문짝 세로/2.2 |
| DoorKick | 문짝 아래 가운데, 문짝 앞면 + 0.02(스킨 두께) | X = 문짝 가로/1.0 |
| DoorWindow | 가운데, 바닥에서 1.55, 문짝 앞면 + 0.02 | 1 |
| DoorHandle | 가운데, 바닥에서 1.05, 문짝 앞면 + 0.02 | 1 |
| DoorHeader | 구멍 윗변 가운데, 벽면 | 1 |
| DoorJamb | 구멍 가장자리에서 바깥으로 0.0475, 바닥, 벽면 | Y = 구멍 높이/2.4, 오른쪽은 X = -1 |
| DoorPanelBox | 구멍 가장자리에서 0.42 옆, 높이 1.30, 벽판 앞면 | 1 |
| ThresholdStrip | 문 구멍 바닥, 벽면에서 0.02 안쪽 | X = 구멍 가로/1.0 |

옆으로 밀리거나 위로 올라가는 문이면 DoorSkin·DoorKick·DoorWindow·DoorHandle을 문짝 자식으로 두고, 나머지(Header, Jamb, PanelBox, Threshold)는 벽에 둔다.

## 그림을 보고 고친 것

- 첫 판에서 문이 벽판과 똑같아 보여(같은 Body 판, 같은 이음선) 문으로 읽히지 않았다. DoorSkin 둘레에 밝은 Trim 틀(0.04)을 두르고 판 셋을 그 안에 앉혔고, DoorJamb 앞면도 Trim으로 바꿨다. 그 뒤로는 머리보·문설주·창·손잡이·발판이 겹쳐 맨 문(`_door_bare.png`)과 확실히 달라 보인다.
- 시험 그림의 Trim을 금속도 0.85에서 0.55로 낮췄다. 어두운 방에서 금속도가 높으면 비칠 것이 없어 Body와 거의 같은 색으로 나온다. Unity에서도 Trim은 금속도 0.5 안팎, Body보다 확실히 밝게 두기를 권한다.

## 재불러오기 확인 (`verify.md`, FBX를 Blender로 다시 불러와 잰 값)

원점은 모든 부품이 (0,0,0). 범위는 Unity 축으로 바꿔 적었다(X 가로, Y 위, Z 벽에서 나옴). 삼각형은 오브젝트별(자식 Glow가 앞).

| 부품 | 루트 이름 | 원점 | X 범위 | Y 범위 | Z 범위 | 기대와 최대 차 | 슬롯 | 삼각형 | 자식(이름, 종류, 위치 X,Y,Z) |
|---|---|---|---|---|---|---|---|---|---|
| WallPanel | WallPanel | +0,+0,-0 | -0.600~+0.600 | +0.000~+2.400 | -0.000~+0.035 | 5.0 mm | Body, Trim, Dark | 210 | - |
| WallPanelUpper | WallPanelUpper | +0,+0,-0 | -0.600~+0.600 | +0.000~+0.600 | -0.000~+0.036 | 6.4 mm | Body, Dark | 116 | - |
| Pilaster | Pilaster | +0,+0,-0 | -0.080~+0.080 | +0.000~+3.000 | -0.000~+0.105 | 5.0 mm | Body, Trim, Dark | 140 | - |
| Baseboard | Baseboard | +0,+0,-0 | -0.600~+0.600 | +0.000~+0.140 | -0.000~+0.035 | 0.0 mm | Trim, Dark | 60 | - |
| ConduitRun | ConduitRun | +0,+0,-0 | -1.200~+1.200 | -0.095~+0.100 | -0.000~+0.092 | 5.0 mm | Trim, Cable | 380 | - |
| VentGrille | VentGrille | +0,+0,-0 | -0.300~+0.300 | -0.150~+0.150 | -0.000~+0.044 | 4.0 mm | Body, Trim, Dark | 222 | - |
| SignPlate | SignPlate | +0,+0,-0 | -0.300~+0.300 | -0.100~+0.100 | -0.000~+0.023 | 3.0 mm | Body, Trim | 118 | TextAnchor(empty, +0.000,+0.000,+0.014) |
| JunctionBox | JunctionBox | +0,+0,-0 | -0.120~+0.120 | -0.240~+0.240 | -0.000~+0.102 | 2.5 mm | Body, Trim, Dark | 290 | - |
| WallLight | WallLight | +0,+0,-0 | -0.450~+0.450 | -0.040~+0.040 | -0.000~+0.072 | 2.0 mm | Body, Trim, Emissive | 18 + 72 | Glow(mesh, +0.000,+0.000,-0.000) |
| CeilingTray | CeilingTray | +0,+0,-0 | -1.200~+1.200 | -0.275~+0.000 | -0.197~+0.197 | 2.0 mm | Trim, Cable | 628 | - |
| FloorStrip | FloorStrip | +0,+0,-0 | -0.600~+0.600 | -0.000~+0.012 | -0.030~+0.030 | 0.0 mm | Trim, Dark, Emissive | 18 + 70 | Glow(mesh, +0.000,+0.000,-0.000) |
| DoorHeader | DoorHeader | +0,+0,-0 | -1.200~+1.200 | +0.000~+0.220 | -0.000~+0.125 | 5.0 mm | Body, Trim, Dark, Emissive | 18 + 172 | Glow(mesh, +0.000,+0.000,-0.000) |
| DoorSkin | DoorSkin | +0,+0,-0 | -0.500~+0.500 | -1.100~+1.100 | -0.000~+0.020 | 0.0 mm | Body, Trim, Dark | 112 | - |
| DoorWindow | DoorWindow | +0,+0,-0 | -0.120~+0.120 | -0.180~+0.180 | -0.000~+0.033 | 3.0 mm | Trim, Dark, Glass | 238 | - |
| DoorHandle | DoorHandle | +0,+0,-0 | -0.250~+0.250 | -0.030~+0.030 | -0.000~+0.052 | 1.5 mm | Trim, Cable | 264 | - |
| DoorKick | DoorKick | +0,+0,-0 | -0.500~+0.500 | +0.000~+0.220 | -0.000~+0.012 | 0.0 mm | Trim, Dark | 102 | - |
| DoorJamb | DoorJamb | +0,+0,-0 | -0.061~+0.060 | +0.000~+2.400 | -0.000~+0.081 | 1.0 mm | Trim, Dark, Cable | 70 | - |
| DoorPanelBox | DoorPanelBox | +0,+0,-0 | -0.070~+0.070 | -0.110~+0.110 | -0.000~+0.057 | 7.0 mm | Body, Trim, Dark, Emissive | 18 + 196 | Glow(mesh, +0.000,+0.000,-0.000) |
| ThresholdStrip | ThresholdStrip | +0,+0,-0 | -0.500~+0.500 | -0.000~+0.012 | -0.080~+0.080 | 0.0 mm | Trim, Dark | 114 | - |

## Unity에서 확인할 것

- 루트 회전이 (0,0,0)이고 +Z가 방 쪽인지. JunctionBox를 앞에서 볼 때 경첩이 왼쪽, 잠금이 오른쪽이면 좌우도 맞다.
- DoorJamb을 X -1로 뒤집었을 때 면이 뒤집혀 보이지 않는지, 고무 띠가 구멍 쪽에 오는지.
- SignPlate의 TextAnchor +Z가 바깥인지(글자가 판 앞 2mm에 뜨는지).
- 재질 슬롯 이름(Body/Trim/Dark/Emissive/Cable/Glass)이 그대로 들어와 Remap으로 바꿀 수 있는지. Glass는 어두운 반투명, Emissive는 Bloom이 있으면 강도 2~4면 충분하다.
- 이어 붙인 WallPanel·Baseboard·ConduitRun 사이에 틈이나 겹친 면의 깜빡임이 없는지.
