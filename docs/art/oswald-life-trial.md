# 오스왈드 생활 동작 시트

2026-11-17. 기존 ChatGPT 대화에 `oswald_raw.png`를 첨부해 8×4 생활 동작을 생성했다.
대화: https://chatgpt.com/c/6afb2f77-1e84-83ec-b8c8-236f457cc576

대머리·긴 흰 수염·굵은 눈썹·적갈색 조끼와 수건을 base와 맞췄다. 배치는 `docs/spec/09-art-audio.md` 9.18.4다. 드워프 노인 키 기준 40px을 썼다.

```sh
python docs/art/tools/normalize_sheet.py Assets/Art/Characters/oswald/oswald_life_raw.png Assets/Art/Characters/oswald/oswald_life.png --rows 4 --lying 0 --reference-row 2 --height 40 --fit --column-gap 0
python docs/art/tools/preview_life.py oswald
```

원본은 `Assets/Art/Characters/oswald/oswald_life_raw.png`, 정리본은 같은 폴더의 `oswald_life.png`(256×192), 4배 재생은 `cast/oswald_life_preview.gif`다. 공통 배율 0.191, 기준 줄 최대 키 40.0px. 32칸 모두 채워졌고 base의 수염·옷과 이어진다. 절뚝 걸음의 비대칭은 약하다.
