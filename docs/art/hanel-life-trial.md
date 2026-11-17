# 하넬 생활 동작 시트

2026-11-17. 기존 ChatGPT 대화에서 `hanel_raw.png`를 첨부해 base와 같은 얼굴·연갈색 포니테일·밝은 베이지/흰 치유사 옷·약초 가방·팔레트의 8×4 생활 동작을 생성했다.
대화: https://chatgpt.com/c/6afb2f77-1e84-83ec-b8c8-236f457cc576

행 배치는 `docs/spec/09-art-audio.md` 9.18.4를 따른다. 첫 결과의 (0,3)이 양날 망치여서 한쪽으로만 쇠날이 꺾인 ㄱ자 괭이로 수정하고, 그 한 칸만 가져왔다.

```sh
python docs/art/tools/normalize_sheet.py Assets/Art/Characters/hanel/hanel_life_raw.png Assets/Art/Characters/hanel/hanel_life.png --rows 4 --lying 0 --reference-row 2 --height 44 --fit --patch-sheet docs/art/cast/hanel_life_hoe_patch.png --patch-cell 0,3
python docs/art/tools/preview_life.py hanel
```

- 원본: `Assets/Art/Characters/hanel/hanel_life_raw.png`.
- 수정 원본: `docs/art/cast/hanel_life_hoe_patch.png`. (0,3)만 사용한다.
- 정리본: `Assets/Art/Characters/hanel/hanel_life.png` (256×192).
- 4배 재생: `cast/hanel_life_preview.gif`.
- 공통 배율 0.183, 기준 줄 최대 키 약 41.0px. `--fit` 때문에 목표 44px보다 작다.
- 머리·옷·가방은 base와 이어진다. 32칸 모두 채워졌고, 치료·식사·짐 나르기는 축소 후에도 읽힌다. 절뚝 걸음의 비대칭은 약하다.

## 연결 확인

- Unity ArtRegistry 재생성 뒤 `hanel/life`가 등록됐다. 256×192의 32칸 모두 불투명 픽셀을 포함하고 알파는 0/255다.
- EditMode: 561개 중 557 통과, 4 건너뜀, 실패 0.
- 실제 게임에서 하넬 동작이 선택되는 장면은 아직 캡처하지 않았다. 기본 데모 시작 명단에는 요청한 주민이 없을 수 있으므로 별도 확인이 필요하다.
