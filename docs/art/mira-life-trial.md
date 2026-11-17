# 미라 생활 동작 시트

2026-11-17. 기존 ChatGPT 대화에서 `mira_raw.png`를 기준으로 8×4 생활 동작을 생성했다.
대화: https://chatgpt.com/c/6afb2f77-1e84-83ec-b8c8-236f457cc576

얼굴·적갈색 올림머리와 머릿수건·크림색 옷·흰 앞치마·국자와 기존의 따뜻한 팔레트를 유지하도록 요청했다. 행 배치는 `docs/spec/09-art-audio.md` 9.18.4를 따른다. 첫 결과의 (0,3) 도구가 냄비/망치처럼 보여, 긴 자루와 직각으로 꺾인 작은 쇠날의 괭이를 요청해 해당 칸만 수정본에서 가져왔다.

```sh
python docs/art/tools/normalize_sheet.py Assets/Art/Characters/mira/mira_life_raw.png Assets/Art/Characters/mira/mira_life.png --rows 4 --lying 0 --reference-row 2 --height 44 --fit --patch-sheet docs/art/cast/mira_life_hoe_patch.png --patch-cell 0,3
```

- 원본: `Assets/Art/Characters/mira/mira_life_raw.png`.
- 수정 원본: `docs/art/cast/mira_life_hoe_patch.png`. (0,3)만 사용한다.
- 정리본: `Assets/Art/Characters/mira/mira_life.png` (256×192).
- 공통 배율 0.187, 기준 줄 최대 키 약 40.4px. 도구가 칸을 넘지 않도록 `--fit`이 목표 44px보다 낮췄다.
- 32칸 모두 채워졌고 머리·앞치마·색감이 기존 base와 이어진다. 음주·식사·요리 칸은 축소 후에도 읽힌다. 절뚝 걸음의 비대칭은 여전히 약하다.

## 연결 확인

- Unity ArtRegistry 재생성 뒤 `mira/life`가 등록됐다. 256×192 시트의 32칸이 모두 불투명 픽셀을 포함하고 알파는 0/255다.
- 4배 재생 비교: `cast/mira_life_preview.gif` (`preview_life.py`). base 대기와 아홉 가지 생활 동작을 함께 본다.
- EditMode: 561개 중 557 통과, 4 건너뜀, 실패 0.
- 기본 데모 시작 명단에 미라가 없어 `-snapshotResident mira -snapshotMotion stir`는 주민 조회에서 멈췄다. 실제 게임 속 미라 행동 캡처는 아직 확인하지 못했다.
