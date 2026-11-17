# 리엘 생활 동작 시트

2026-11-17. 기존 ChatGPT 대화에 `riel_raw.png`를 첨부해 8×4 생활 동작을 생성했다.
대화: https://chatgpt.com/c/6afb2f77-1e84-83ec-b8c8-236f457cc576

은발·뾰족한 귀·기존의 갈색빛 청록 옷·망토·등의 지팡이를 base와 맞췄다. 행 배치는 `docs/spec/09-art-audio.md` 9.18.4다. 첫 두 칸의 간격이 4px여서 기본 분리 간격으로는 붙어 읽힌다. `--column-gap 0`으로 32칸을 분리한다.

```sh
python docs/art/tools/normalize_sheet.py Assets/Art/Characters/riel/riel_life_raw.png Assets/Art/Characters/riel/riel_life.png --rows 4 --lying 0 --reference-row 2 --height 44 --fit --column-gap 0
python docs/art/tools/preview_life.py riel
```

- 원본: `Assets/Art/Characters/riel/riel_life_raw.png`.
- 정리본: `Assets/Art/Characters/riel/riel_life.png` (256×192).
- 4배 재생: `cast/riel_life_preview.gif`.
- 공통 배율 0.185, 기준 줄 최대 키 약 40.1px. 모든 칸이 들어오도록 목표보다 작게 맞췄다.
- base의 머리·망토·지팡이와 연결된다. 괭이 준비 칸의 ㄱ자 날이 첫 생성부터 보인다. 식사·짐 나르기도 축소 후 읽힌다. 절뚝 걸음의 비대칭은 약하다.
