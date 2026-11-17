# 브론 생활 동작 시험

2026-11-17. 기존 ChatGPT 대화에 `bron_raw.png`를 다시 첨부해 생성했다.
대화: https://chatgpt.com/c/6afb2f77-1e84-83ec-b8c8-236f457cc576

## 생성 조건

브론 base의 얼굴·구리빛 머리와 땋은 수염·체형·크림색 소매·갈색 앞치마·벨트·장화·팔레트·외곽선을 유지한다.
8칸×4줄, 32×48 칸 비율, 투명 배경, 왼쪽 위 광원. 문자·격자·효과·가구·다른 사람은 넣지 않는다.
행 배치는 09 9.18.4와 같다. 도구가 칸을 넘지 않고 각 연속 프레임의 자세 변화가 보여야 한다.
등 도끼는 원본처럼 유지한다. 자루를 지는 칸에서는 충돌하지 않게 한다.

첫 원본의 (0,3)이 망치였다. 두 차례 수정 뒤 ㄱ자 괭이가 됐으나 수정본의 오른쪽 인물이 잘려, 그 칸만 가져온다.
수정 요청: “긴 나무 자루 끝에서 쇠날이 한쪽으로만 직각으로 꺾여 아래로 길게 내려오는 뚜렷한 ㄱ자 농기구 괭이. 나머지 31칸과 외형·화풍·투명 배경·배열은 그대로.”

## 재현

```sh
python docs/art/tools/normalize_sheet.py Assets/Art/Characters/bron/bron_life_raw.png Assets/Art/Characters/bron/bron_life.png --rows 4 --lying 0 --reference-row 2 --height 44 --fit --patch-sheet docs/art/cast/bron_life_hoe_patch.png --patch-cell 0,3
```

- 원본: `Assets/Art/Characters/bron/bron_life_raw.png`.
- 수정 원본: `docs/art/cast/bron_life_hoe_patch.png`. 다른 칸은 쓰지 않는다.
- 정리본: `Assets/Art/Characters/bron/bron_life.png` (256×192).
- 배율 0.187. 서 있는 기준 줄의 최대 키는 약 40.5px다(목표 44px). 넓은 프레임과 도구를 자르지 않기 위한 제한이다.
- 4배 확대 비교: `cast/bron_life_preview.gif`. base 대기를 나란히 둔다. 재생 속도는 motions.json을 따른다.

## 시각 확인

머리·수염·소매·앞치마와 색감은 base와 일관된다. 식사·음주·짐 나르기는 작은 칸에서도 읽힌다.
괭이 준비 칸은 ㄱ자 날로 바뀌었다. 전체 수정본의 다른 칸은 채택하지 않았다.
제약: base보다 몸이 약간 작다. 절뚝 걷기의 비대칭이 약하고, 치료의 붕대는 축소하면 작다.
나머지 11명 확대 전에 이 시험을 기준으로 도구의 높이·폭과 절뚝 자세를 개선한다.

## 게임 연결 확인

- 대장간: 실제 생활 진행에서 1일 10:02에 작업을 찾아 `cast/bron_strike_game.png`로 확인했다.
- 식사·음주: 기본 판에서 브론 식사를 찾는 자동 탐색은 실패했다. AI 밸런스를 바꾸지 않았다.
- `-snapshotFixture`는 에디터 전용 명령으로 확인용 행동을 시작한다. 런은 저장하지 않는다. `cast/bron_eat_fixture.png`와 `cast/bron_drink_fixture.png`는 시트 연결 증거이며 AI가 자연스럽게 고른 증거가 아니다.
- 모든 캡처에서 브론의 동작과 HUD 행동이 맞고, 생활 시트가 없는 주민은 base fallback을 쓴다.
- EditMode: 561개 중 557 통과, 4 건너뜀, 실패 0. 골든 시드 1·2·3의 10일 해시는 그대로다.
