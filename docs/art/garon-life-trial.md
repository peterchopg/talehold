# 가론 생활 동작 시트

2026-11-17. 기존 ChatGPT 대화에 `garon_raw.png`를 첨부해 8×4 생활 동작을 생성했다.
대화: https://chatgpt.com/c/6afb2f77-1e84-83ec-b8c8-236f457cc576

녹색 피부·작은 엄니·움츠린 자세·넓은 밀짚모자·올리브색 옷·쇠스랑을 base와 맞췄다. 행 배치는 `docs/spec/09-art-audio.md` 9.18.4다. 이번 첫 생성본에는 괭이 준비 칸부터 ㄱ자 날이 보여 별도 수정본이 필요하지 않았다.

```sh
python docs/art/tools/normalize_sheet.py Assets/Art/Characters/garon/garon_life_raw.png Assets/Art/Characters/garon/garon_life.png --rows 4 --lying 0 --reference-row 2 --height 44 --fit
python docs/art/tools/preview_life.py garon
```

- 원본: `Assets/Art/Characters/garon/garon_life_raw.png`.
- 정리본: `Assets/Art/Characters/garon/garon_life.png` (256×192).
- 4배 재생: `cast/garon_life_preview.gif`.
- 공통 배율 0.185, 기준 줄 최대 키 약 40.7px. 모든 칸이 들어오도록 목표 44px보다 작게 맞췄다.
- base의 얼굴·옷·쇠스랑과 연결된다. 괭이·식사·짐 나르기가 축소 후에도 보인다. 절뚝 걸음의 비대칭은 약하다.

## 연결 확인

- Unity ArtRegistry 재생성 뒤 `garon/life`가 등록됐다. 256×192의 32칸 모두 불투명 픽셀을 포함하고 알파는 0/255다.
- EditMode: 561개 중 557 통과, 4 건너뜀, 실패 0.
- 실제 게임에서 가론 동작이 선택되는 장면은 아직 캡처하지 않았다.
