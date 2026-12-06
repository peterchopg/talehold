# 사건 묶음 파일

스토리렛 사건의 설계 원본이다(명세 18.6). 묶음 하나 = 주제 하나 = `{묶음}.json` 하나. 칸의 뜻과 예시는 18.6 "묶음 파일의 꼴"을 본다. 여기에 되풀이하지 않는다.

- 한 작업은 한 묶음 파일만 고친다.
- `Assets/StreamingAssets/Data/storylets/gen_*.json`·`strings/ko/gen_*.json`은 도구가 만든다. **손으로 고치지 않는다.**
- `balance.json`의 말풍선(`bubbles.facts`)은 도구가 고치지 않는다. 묶음의 `bubble`과 손으로 맞춘다.

## 명령 (저장소 뿌리에서)

```bash
python -B -X utf8 docs/design/tools/build_events.py --write   # 묶음 → gen_ 파일 (새 파일이면 .meta도)
python -B -X utf8 docs/design/tools/build_events.py --check   # 검사만. 규칙 검사(check_rules.py --all)도 이것을 돌린다
python -B -X utf8 docs/design/tools/build_events.py --xlsx    # 엑셀 "사건 목록" 줄을 묶음 값으로 (PM이 통합 때)
```

옛 스토리렛 파일에서 옮길 때: `--import-storylets <스토리렛 파일> --strings <문자열 파일> --bundle <이름> [--ids-prefix 머리_]`. 엑셀 줄의 글은 `design`으로, `*.{id}` 문자열은 그 사건으로, 나머지 문자열은 묶음 머리로, `balance.json`의 `story.{id}` 말풍선은 `bubble`로 간다. 옛 파일의 그 줄은 사람이 지운다. 지우기 전에는 `--check`가 ID·문자열 겹침을 낸다.

## 흔한 오류와 고치는 법

| 오류 | 고치는 법 |
|------|-----------|
| 만든 파일이 묶음과 다르다 / 만든 파일이 없다 | 묶음을 고친 뒤 `--write`를 돌린다. gen_ 파일을 손으로 고쳤다면 그 고침을 묶음으로 옮긴다 |
| 남은 파일 | 묶음을 지웠거나 모든 사건이 `계획`·`제안`이 됐다. 그 gen_ 파일과 `.meta`를 지운다 |
| 사건 ID가 손으로 쓴 스토리렛 파일에도 있다 | 한 ID는 한 곳에만. 옮겼으면 옛 파일의 그 줄을 지운다 |
| 문자열 키가 …에도 있다 | 옛 문자열 파일이나 다른 묶음에서 그 키를 지운다 |
| 상태가 '있음'인데 storylet이 없다 / story.{id}가 없다 | 정의와 문장을 넣거나, 아직이면 상태를 `계획`으로 둔다 |
| bubble이 balance.json과 다르다 / 묶음에 bubble이 없다 | `balance.json`의 `story.{id}` 값과 묶음의 `bubble`을 같게 맞춘다 |
| design에 빠진 칸 / 모르는 칸 | 열네 칸 이름을 18.6 표대로. 모르는 값은 빈 글 `""` |
| storylet 안에 id를 쓰지 않는다 | `storylet`의 `id`를 지운다. 도구가 사건 `id`를 넣는다 |
| bundle 이름 | `bundle` 값을 파일 이름과 같게, `[a-z0-9_]+`로 |
