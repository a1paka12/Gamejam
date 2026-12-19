# 채점 중계 서버

게임 빌드에 API 키를 넣지 않으려고 둔 서버다. 게임은 `system`, `user` 글만 보내고 키는 서버만 갖는다.

- 주소: `https://gamejam.161-33-152-102.sslip.io/v1/judge` (상태 확인은 `/health`)
- 위치: 서버의 `/srv/gamejam-proxy/`, 서비스 이름 `gamejam-proxy`, 안쪽 포트 8791, 앞단은 Caddy(443)
- 키와 설정: 서버의 `/srv/gamejam-proxy/.env` (저장소에 없음)
- 모델과 출력 길이는 서버가 정한다(`MODEL`, `MAX_TOKENS`). 게임이 바꿀 수 없다.
- 제한: 주소 하나당 1분 60회·하루 3,000회, 전체 하루 8,000회. `.env`의 `PER_IP_MIN`, `PER_IP_DAY`, `GLOBAL_DAY`로 바꾼다.
- 기록: 시각, 주소 해시, 상태, 토큰 수만 남긴다. 플레이어가 쓴 글은 저장하지 않는다.

고친 뒤 반영:

    scp server.mjs stockllm:/srv/gamejam-proxy/server.mjs
    ssh stockllm 'sudo systemctl restart gamejam-proxy && journalctl -u gamejam-proxy -n 5 --no-pager'

게임 쪽 설정은 `GameJam/Assets/Scripts/GameConfig.cs`의 `ProxyUrl`, `ProxyClientId`다. `ProxyUrl`을 비우면 예전처럼 `GameJam/.env`의 키로 직접 부른다.
