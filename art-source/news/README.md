# 뉴스 스튜디오 배경 (인간 실격 오프닝·엔딩)

`make_news.py` 하나로 장면을 만들고 렌더한다. Blender 5.3 Eevee, 백그라운드 실행.
글자·로고는 넣지 않았다. 자막 띠와 헤드라인은 게임 UI가 얹는다.

## 만드는 명령

```sh
B=/Applications/Blender.app/Contents/MacOS/Blender
cd ux/news
# 앵커 없는 판(지금 쓰는 것)
$B --background --factory-startup --python make_news.py -- --anchor none --still out/plate_still.png
$B --background --factory-startup --python make_news.py -- --anchor none --video      # out/plate_loop.mp4
# 사람 모델을 넣을 때
$B --background --factory-startup --python make_news.py -- --anchor blend:/경로/anchor.blend --still out/news_still.png
$B --background --factory-startup --python make_news.py -- --anchor blend:/경로/anchor.blend --video   # out/news_loop.mp4
# 빠른 확인: --preview 0,96 --res 640 --samples 16  → out/preview/
```

`--anchor primitive` 는 도형으로 만든 마네킹 시험판이다(형태가 어색해서 쓰지 않기로 함. 비교용으로만 남김).
`--variant A|B` 는 primitive 앵커의 조명·재질 두 안(A 역광, B 정면)이다. 배경 판은 A 설정을 쓴다.

## 영상 사양

- 1280×720, 24fps, 192프레임(8초), H.264 High, yuv420p, 약 4Mbps, 소리 없음, mp4 + faststart
- 반복: 모든 움직임이 frame/192 의 정수배 주파수 사인이라 192프레임째가 0프레임과 같다. 그대로 loop 재생하면 이음매가 없다.
- 움직임: 영상 벽 무늬(왼쪽 흐르는 가로줄, 가운데 점 지도 위 스캔 띠, 붉은 표지 고리, 오른쪽 막대), 어깨걸이 칸 안 고리의 느린 회전·스캔선, 카메라가 4초 동안 7cm 밀고 들어갔다 돌아옴.
- `out/frames_check/` 에 0, 2, 4, 6, 7.9초 프레임.

## 화면 영역 (1280×720 기준 픽셀, 왼쪽 위 원점)

- 어깨걸이 칸: x 794, y 84, 폭 384, 높이 216 (테두리 3px 포함, 안쪽은 x 797~1175, y 87~297). 16:9.
  카메라에 붙어 있어 카메라가 움직여도 화면 위치가 변하지 않는다. 게임에서 그림을 덮을 때 이 사각형을 그대로 쓰면 된다.
  1920×1080 정지 그림에서는 모두 1.5배 (x 1191, y 126, 576×324).
- 자막 띠 자리: y 480~720 (아래 3분의 1). 책상 윗면 앞 모서리가 약 y 510, 앞면 발광 띠가 약 y 550, 그 아래는 어두운 책상 앞면뿐이다.
- 앵커 자리: 화면 가로 약 42% 지점(x ≈ 540). 머리 꼭대기 약 y 76, 손 약 y 460.

## 앵커 넣기 (`--anchor blend:<경로>`)

- 넘겨받는 .blend 에 컬렉션 `Anchor` 가 있어야 한다. 그 안의 최상위 오브젝트들을 통째로 불러와(append) 빈 오브젝트 `AnchorSeat` 아래에 붙인다.
- 모델 좌표 규칙: 원점 = 앉은 사람의 골반(양 엉덩관절 가운데), 정면 = -Y, 위 = +Z, 1 = 1m. Blender 정면 뷰(넘패드 1)에서 얼굴이 보이는 방향이 맞다. 앵커 자신의 오른손은 -X 쪽(화면 왼쪽).
- `AnchorSeat` 세계 좌표: (-0.24, 0.86, 0.62). 회전 없음.
- 자세: 의자에 앉아 책상에 아래팔을 올린 자세여야 한다. 책상 윗면 높이 z = 0.765, 책상 안쪽(앵커 쪽) 모서리 y ≈ 0.66.
  손 자리는 대략 (-0.24, 0.23, 0.79) 근처, 팔꿈치는 y ≈ 0.6 부근 책상 위.
- 보이는 몸의 범위: 앵커 몸통 평면(y 0.86)에서 z 약 0.73 아래는 책상에 가려 안 보인다. 위로는 z 약 1.71 이 화면 위 끝이다. 머리 가운데가 z 1.30~1.36 이면 지금 구도(머리 위 여백 약 10%)와 맞는다.
- 머리 위치는 뼈대에서 이름이 head 인 뼈(Head, mixamorig:Head, DEF-head 등)를 찾아 정한다. 없으면 메시 꼭대기에서 12cm 아래를 얼굴 높이로 본다.
  그 높이를 기준으로 주광(왼쪽 위 앞), 채움(오른쪽 앞), 테두리 빛 둘(뒤 양쪽), 책상에서 올라오는 반사 빛을 다시 놓고, 카메라 초점도 거기에 맞춘다.
  테두리 빛과 책상 반사 빛은 빛 연결로 앵커에만 닿는다. 주광·채움은 앵커와 책상 위만 비춘다.
- 모델에 움직임(숨쉬기·고개)이 있으면 그 액션이 192프레임으로 반복되게 만들어 두어야 이음매가 없다. 이 스크립트는 불러온 모델에 움직임을 더하지 않는다.
