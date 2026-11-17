# 피아 생활 동작 시트

2026-11-17. 기존 ChatGPT 대화에서 `pia_raw.png`를 기준으로 8×4 생활 동작을 생성했다.
대화: https://chatgpt.com/c/6afb2f77-1e84-83ec-b8c8-236f457cc576

아이 체형·주근깨·갈색 한 갈래 머리·커다란 베이지 옷을 현재 base와 맞췄다. base 시트 자체의 두 갈래 머리 설정 불일치는 이어진다. 배치는 `docs/spec/09-art-audio.md` 9.18.4다. 성인보다 작게 보이도록 기준 키 34px을 썼다.

```sh
python docs/art/tools/normalize_sheet.py Assets/Art/Characters/pia/pia_life_raw.png Assets/Art/Characters/pia/pia_life.png --rows 4 --lying 0 --reference-row 2 --height 34 --fit --column-gap 0
python docs/art/tools/preview_life.py pia
```

원본은 `Assets/Art/Characters/pia/pia_life_raw.png`, 정리본은 같은 폴더의 `pia_life.png`(256×192), 4배 재생은 `cast/pia_life_preview.gif`다. 공통 배율 0.163, 기준 줄 최대 키 34.0px. 32칸 모두 채워졌고 base의 외형과 이어진다. 절뚝 걸음의 비대칭은 약하다.
