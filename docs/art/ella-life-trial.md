# 엘라 생활 동작 시트

2026-11-17. 기존 ChatGPT 대화에서 `ella_raw.png`를 기준으로 8×4 생활 동작을 생성했다.
대화: https://chatgpt.com/c/6afb2f77-1e84-83ec-b8c8-236f457cc576

갈색 땋은 머리·뾰족한 귀·채집꾼 옷·등의 바구니와 짧은 활을 base와 맞췄다. 배치는 `docs/spec/09-art-audio.md` 9.18.4다.

```sh
python docs/art/tools/normalize_sheet.py Assets/Art/Characters/ella/ella_life_raw.png Assets/Art/Characters/ella/ella_life.png --rows 4 --lying 0 --reference-row 2 --height 44 --fit --column-gap 0
python docs/art/tools/preview_life.py ella
```

원본은 `Assets/Art/Characters/ella/ella_life_raw.png`, 정리본은 같은 폴더의 `ella_life.png`(256×192), 4배 재생은 `cast/ella_life_preview.gif`다. 공통 배율 0.198, 기준 줄 최대 키 44.0px. 32칸 모두 채워졌고 base의 외형과 이어진다. 절뚝 걸음의 비대칭은 약하다.
