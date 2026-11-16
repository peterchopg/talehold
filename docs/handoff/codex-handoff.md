# Talehold 작업 이어받기 (Codex·Claude 공용 프롬프트)

> 아래 전체를 새 에이전트(Codex 등)의 첫 메시지로 붙여 넣는다. 다시 Claude Code로 돌아올 때도 같은 문서를 쓴다.
> 작성 2026-11-17 · 기준 커밋 `main` 1d61671 (PR #91 머지 직후)

---

## 0. 너의 역할과 말투
- 너는 Unity 6.3 + C#으로 만드는 사회 시뮬레이션 디펜스 게임 **Talehold**의 개발 파트너다.
- **모든 설명·질문·요약은 한국어로** 한다. 코드 주석·명세도 한국어(지금 파일들과 같은 말투: "~한다" 평서체, 짧은 문장).
- 저장소: GitHub `peterchopg/talehold`. 로컬 경로: `C:\Users\prede\바탕 화면\조성욱\2026 - 대3\2학기\NC_AI` (Windows 10, Git Bash·PowerShell).
- 먼저 `CLAUDE.md`(작업 규칙)와 `docs/spec/README.md`(명세 목차)를 읽어라. **CLAUDE.md 규칙은 너에게도 그대로 적용된다.**

## 1. 꼭 지킬 규칙 (CLAUDE.md 요약)
1. `docs/spec/`이 진실의 원천. 명세와 다르게 만들려면 **명세를 먼저 고치고** 구현한다.
2. 판단이 애매하면 디자인 필러 순서: P1 설명 가능한 인과 > P2 창발 > P3 조건을 설계하는 성주 > P4 실패도 이야기 (`docs/spec/01-vision.md`).
3. `Talehold.Sim`은 `UnityEngine`을 참조하지 않는다(순수 C#). View는 Sim을 읽기만 하고, 바꿀 때는 `Command`로.
4. 무작위는 `Rng` 용도별 스트림만. `System.Random`·`UnityEngine.Random` 금지. `Dictionary` 순회 순서에 기대지 말고 ID 순 정렬.
5. 수치·규칙은 `Assets/StreamingAssets/Data/*.json`에. 매직 넘버 금지. 특성·직무·행동 ID로 분기하는 코드 금지(효과는 데이터 필드로).
6. 기능을 넣으면 **EditMode 테스트**도 넣는다. 새 `.cs`/`.asmdef`의 `.meta`도 커밋한다.
7. 한 번의 작업은 한 시스템, 한두 파일 범위로.
8. Git: `main`에 직접 커밋 금지. 브랜치 접두어 `feat/` `fix/` `docs/` `art/` `data/`. PR 본문(한국어)에 **바꾼 이유 / 고친 명세 절 / 확인 / 골든 시드 해시 / EditMode 테스트(통과 수/전체)**.
9. **절대 커밋하지 말 것**: `ProjectSettings/URPProjectSettings.asset`, `ProjectSettings/PackageManagerSettings.asset`, `ProjectSettings/SceneTemplateSettings.json` (로컬에서 바뀌어 있지만 무시). `git add`는 경로를 골라서 한다.
10. 머지는 사용자가 "머지"라고 할 때만. 겹쳐 쌓인 PR은 다음 PR의 base를 main으로 바꾼 뒤 앞 PR을 머지한다(앞 브랜치를 지우면 뒤 PR이 닫힌다).

## 2. 실행 방법
- **테스트** (Unity 에디터가 열려 있으면 실패한다. 사용자에게 닫아 달라고 먼저 말할 것):
  ```bash
  "C:/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Unity.exe" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults TestResults.xml -logFile -
  ```
  결과는 `TestResults.xml`의 `test-run` 줄. **현재 main: 554개 중 550 통과, 4 건너뜀, 실패 0.**
- **스냅샷**(화면 확인용 PNG): `-executeMethod Talehold.Tools.Editor.WhiteboxTools.Snapshot -quit` + 인자 `-snapshot3d`, `-snapshotScale n`, `-snapshotNoHud`, `-snapshotSelect`, `-snapshotDeploy`. 코드는 `Assets/Talehold/Tools/Editor/WhiteboxTools.cs`. 이제 `world3d.enabled`가 true라 인자 없이도 3D로 찍힌다.
- 시작 씬 `Assets/Scenes/Main.unity`. 3D 화면 스위치: `Assets/StreamingAssets/Data/balance.json`의 `world3d.enabled`(true = 도트 3D, false = 옛 2D 화이트박스).
- Python 스크립트는 heredoc보다 파일로 써서 실행하는 편이 안전했다(역슬래시·따옴표 문제).

## 3. 지금까지의 흐름 (이번 세션 요약)
1. **게임 상태**: Utility AI 생활·전투, 관계·기억·스토리렛, 경제, 웨이브 전투, 배치 화면까지 들어가 있다(명세 각 장의 "구현 순서와 완료 기준" 표 참고).
2. **문제의식**: 주민이 "왜 저기서 뭘 하는지" 화면에서 안 보였다 → 실내(`docs/spec/15-village.md`)와 동작이 필요하다고 판단. 대화 주고받기는 뒤로 미룸.
3. **비주얼 확정** (09 9.1): 저폴리 3D 환경 + 낮은 해상도 도트 렌더(정수배 확대) + **ChatGPT로 만든 도트 캐릭터 시트**를 3D 공간에 세운 판(빌보드)으로. 실내는 "한 맵 + 지붕 걷기"(15.2).
4. **에셋**:
   - 캐릭터 12명 시트 `Assets/Art/Characters/{id}/{id}_sheet.png`(정리본) + `{id}_raw.png`(원본). 규격 09 9.14 (32×48 칸, 8칸×2줄: 대기2·걷기4·앉기·눕기 / 줄0 앞3/4, 줄1 뒤3/4). 인물 설정·알려진 문제: `docs/art/characters.md`.
   - 3D 가구 8종 `Assets/Art/Props3D/{id}/` (VARCO 3D, 09 9.15, `docs/art/props.md`).
   - 타일 텍스처 8종 `Assets/Art/Tiles/` (09 9.16, `docs/art/tiles.md`).
   - 도구: `docs/art/tools/normalize_sheet.py`(생성 시트 → 32×48 칸 정리), `slice_tiles.py`. 출처 기록 `docs/art/asset-sources.csv`.
5. **게임 화면을 도트 3D로 옮기기** (09 9.17): 1단계 카메라·맵, 2단계 주민 스프라이트, 3단계 말풍선·머리 위 아이콘을 main에 넣었고 기본값을 켬으로 바꿨다(PR #89). 4단계(전투)·5단계(실내·가구 자리)는 아직.
6. **배치 화면** 1차(PR #79) 머지.
7. **주민 동작** (09 9.18, 이번 세션 마지막 작업): 시트가 4자세뿐이라 일·훈련·식사·대화·전투가 다 서 있거나 앉아 보이는 문제 →
   - 명세 9.18 작성·머지(PR #90): 동작은 동사(29개), 도구는 그림에 포함, 얼굴은 안 바꿈, 없는 그림은 `fallback`, 시트 묶음(base·life·social·battle·enemy), 고르기 순서, 빠뜨리기 쉬운 장면 점검표(9.18.6), 장비 그림 결정(9.18.10).
   - **1·2단계 머지(PR #91)**: `motions.json` + 연결 필드 + 검증기, 순수 함수 `MotionPlan` + 시험 9개.
   - 사용자 결정: **장비가 바뀌면 그림도 바뀐다.** 안 = 무기는 손 기준점에 얹기(B), 갑옷은 팔레트 바꾸기부터 시험. battle 시트 전에 한 인물로 시험.

## 4. 다음 할 일 (우선순위 순)
### 4-1. 주민 동작 3단계: 한 인물 life 시트 시험 (지금 바로 할 것)
명세 09 9.18.4·9.18.8 단계 3.
1. **그림 만들기 (사용자가 ChatGPT에서 하거나, 사용자 허락 하에 브라우저로)**: 기준 인물 하나(예: 대장장이 `bron` 또는 요리사 `mira`)의 base 시트를 참고 그림으로 보여 주고, **같은 대화에서** life 시트를 요청한다. 칸 배치(가로 8칸, 32×48):
   - 줄 0: `strike` 3(망치) · `dig` 3(괭이) · `stir` 2(국자)
   - 줄 1: `serve` 2(잔) · `tend` 2(무릎 꿇고 붕대) · `eat` 2(앉아 그릇) · `drink` 2(앉아 잔)
   - 줄 2: `carry` 앞 4(자루) · `limp` 앞 4
   - 줄 3: `carry` 뒤 4 · `limp` 뒤 4
   - 9.14 프롬프트 틀(투명 배경, 1px 짙은 갈색 외곽선, 왼쪽 위 광원, 효과 표시 없이)을 따른다. 줄이 많으면 두 줄씩 나눠 만들어 잇는다. 프롬프트 틀이 정해지면 9.14 옆(9.18.8)에 적는다.
2. **정리 도구 확장**: `normalize_sheet.py`가 지금은 8칸×N줄 고정이다. 줄마다 칸 수가 다르지 않으니(모두 8칸) `--rows 4 --lying 0`처럼 쓰되, 서 있는 키 기준(`--height`)을 base와 같게(성인 44, 오스왈드 40, 피아 34) 맞춘다. 앉기·무릎 칸 때문에 키 계산이 틀어지면 `motions.json`의 배치를 읽어 "서 있는 칸"만 키 계산에 쓰도록 고친다.
3. 결과를 `Assets/Art/Characters/{id}/{id}_life.png`(+ `_life_raw.png`)로 두고 `asset-sources.csv`에 기록.
4. **등록**: `Assets/Talehold/View/Art/ArtNames.cs`·`ArtRegistryBuilder.cs`가 지금 `sheet`·`raw` 변형만 안다 → `life`·`social`·`battle` 변형 추가(임포트: 점 필터, 밉맵 없음, 압축 없음). `ArtRegistry.CharacterSheet(id)`를 시트 이름을 받는 형태로 넓힌다. `ArtRegistryTests`에 케이스 추가.
5. **화면 연결**: `Assets/Talehold/View/World3D/ResidentSprites3D.cs`(137~139행)가 `ResidentPose.Column`으로 칸을 고른다 → `MotionPlan.Choose`/`Frame`/`Cell`로 바꾼다.
   - `MotionState` 채우기: `Character.Status`(Dead·Deserted·Away → Hidden), `Character.Injury`, 걷는 중 여부(지금 코드가 이미 계산), `Character.Action.Def`(→ `MotionPlan.ActionMotion(def, data.Job(c.Job), 훈련 기술)`), 상호작용 중이면 역할별 동작(`InteractionMotion`), 특성 `gait`, 감정 `PortraitList.EmotionOf`.
   - `has(id)` = 그 인물에게 그 시트 텍스처가 있고 그 칸이 투명이 아님.
   - 시트가 여러 장이므로 주민 판의 재질 텍스처를 동작의 시트로 바꾸고 UV는 `ResidentPose.Uv`와 같은 계산(시트의 줄 수 사용).
   - 순간 동작(피격·공격)은 전투 4단계에서. 지금은 비워 둔다.
6. **확인**: 스냅샷으로 선술집·대장간·밭에서 일·식사·음주 모습. base와 얼굴·옷이 같은지 눈으로 비교해 `docs/art/characters.md`에 기록. EditMode 테스트 통과.
7. 9.17 2단계 "그림 고르기" 문단을 "MotionPlan이 대신한다"로 정리.

### 4-2. 그다음
- 9.18 단계 4~5: 나머지 11명 life → social 12명.
- 9.18.10 장비 그림 시험(무기 기준점·갑옷 팔레트) → battle 시트(9.17 4단계 전투와 함께) → 적 시트.
- 9.17 4단계(전투 3D), 5단계 = 15장 실내·가구 자리(15.5 단계 1~6).
- `docs/art/characters.md` "알려진 문제": 눕기 칸 잘림, 가론 땀방울, 하넬·리엘 옷색, 피아 머리.
- 뒤로 미룬 것: 캐릭터 간 대화 주고받기.

## 5. 참고 위치 한눈에
| 무엇 | 어디 |
|------|------|
| 작업 규칙 | `CLAUDE.md` |
| 명세 목차 | `docs/spec/README.md` |
| 아트 방향·시트·3D 이전·동작 | `docs/spec/09-art-audio.md` 9.1, 9.14~9.18 |
| AI 행동 표 | `docs/spec/04-ai-behavior.md` 4.6~4.7 |
| 상호작용·사건 | `docs/spec/05-social-events.md` |
| 전투 | `docs/spec/06-defense.md` |
| 마을·실내 | `docs/spec/15-village.md` |
| 동작 데이터 | `Assets/StreamingAssets/Data/motions.json`, 정의 `Assets/Talehold/Data/Defs/MotionDefs.cs`, 검증 `Assets/Talehold/Data/Loading/Validator.cs`의 `ValidateMotions` |
| 동작 고르기 | `Assets/Talehold/View/World3D/MotionPlan.cs`, 시험 `Assets/Talehold/Tests/EditMode/MotionTests.cs` |
| 3D 화면 | `Assets/Talehold/View/World3D/` (`PixelCamera`, `MapView3D`, `ResidentSprites3D`, `ResidentPose`, `WorldOverlay3D`, `OverlayPlan`, `World3dPlan`, `TileSurfaces`) |
| 부트스트랩 | `Assets/Talehold/View/WhiteboxBootstrap.cs` |
| 아트 등록 | `Assets/Talehold/View/Art/` (`ArtRegistry`, `ArtNames`), 에디터 `ArtRegistryBuilder` |
| 캐릭터 그림·설정 | `Assets/Art/Characters/`, `docs/art/characters.md`, `docs/art/cast/sheets_all12.png` |
| 그림 도구 | `docs/art/tools/` |
| 버리는 시험 장면 | `Assets/Talehold/Proto/Interior3D/` |

## 6. 도구·비용 원칙 (사용자 지시)
- Codex를 쓸 때 모델은 sol 또는 astra, **추론 수준 낮게**. Claude 하위 에이전트는 opus 중간. ChatGPT 이미지는 제한 없음.
- 외부 사이트(ChatGPT·VARCO)에서 무언가를 만들거나 내려받기 전에는 사용자에게 먼저 묻는다.

## 7. 첫 응답에서 할 일
1. `git status`·`git log --oneline -5`로 main이 `1d61671` 이후인지 확인.
2. 위 4-1 계획을 한국어로 짧게 되짚고, **기준 인물을 누구로 할지**와 **그림을 사용자가 만들지/네가 만들지**를 사용자에게 묻는다.
