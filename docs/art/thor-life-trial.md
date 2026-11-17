# 토르 생활 동작 시트

2026-11-17. 기존 ChatGPT 대화에서 `thor_raw.png`를 기준으로 8×4 생활 동작을 생성했다.
대화: https://chatgpt.com/c/6afb2f77-1e84-83ec-b8c8-236f457cc576

짧은 검은 머리·수염·가죽 갑옷·붉은 목도리·등의 창을 base와 맞췄다. 배치는 `docs/spec/09-art-audio.md` 9.18.4다. 좁은 칸 간격 때문에 `--column-gap 0`이 필요하다.

```sh
python docs/art/tools/normalize_sheet.py Assets/Art/Characters/thor/thor_life_raw.png Assets/Art/Characters/thor/thor_life.png --rows 4 --lying 0 --reference-row 2 --height 44 --fit --column-gap 0
python docs/art/tools/preview_life.py thor
```

원본은 `Assets/Art/Characters/thor/thor_life_raw.png`, 정리본은 같은 폴더의 `thor_life.png`(256×192), 4배 재생은 `cast/thor_life_preview.gif`다. 공통 배율 0.180, 기준 줄 최대 키 약 41.5px. 32칸을 모두 읽을 수 있고 base와 외형이 이어진다. 절뚝 걸음의 비대칭은 약하다.
