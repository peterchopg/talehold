# 알버트 생활 동작 시트

2026-11-17. 기존 ChatGPT 대화에 `albert_raw.png`를 첨부해 두 시안 중 정확한 8×4 배치의 두 번째를 선택했다. 첫 시안은 칸 수가 부족해 채택하지 않았다.
대화: https://chatgpt.com/c/6afb2f77-1e84-83ec-b8c8-236f457cc576

갈색 머리·콧수염·녹색 망토·등의 활과 화살통을 base와 맞췄다. 배치는 `docs/spec/09-art-audio.md` 9.18.4다.

```sh
python docs/art/tools/normalize_sheet.py Assets/Art/Characters/albert/albert_life_raw.png Assets/Art/Characters/albert/albert_life.png --rows 4 --lying 0 --reference-row 2 --height 44 --fit --column-gap 0
python docs/art/tools/preview_life.py albert
```

원본은 `Assets/Art/Characters/albert/albert_life_raw.png`, 정리본은 같은 폴더의 `albert_life.png`(256×192), 4배 재생은 `cast/albert_life_preview.gif`다. 공통 배율 0.189, 기준 줄 최대 키 약 41.8px. 32칸 모두 채워졌고 base의 외형과 이어진다. 절뚝 걸음의 비대칭은 약하다.
