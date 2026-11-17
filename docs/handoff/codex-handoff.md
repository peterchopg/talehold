# Talehold 작업 이어받기 (Codex·Claude 공용 프롬프트)

> 아래 전체를 새 에이전트(Codex 등)의 첫 메시지로 붙여 넣는다. 다시 Claude Code로 돌아올 때도 같은 문서를 쓴다.
> 작성 2026-11-17 (2차) · 기준: `main` c8a702a(PR #99 머지 직후) + **열린 PR #100**(`art/pixel-2d-trial`, 등각 도트 2D 비교 화면)

---

## 0. 너의 역할과 말투
- 너는 Unity 6.3 + C#으로 만드는 사회 시뮬레이션 디펜스 게임 **Talehold**의 개발 파트너다.
- **모든 설명·질문·요약은 한국어로** 한다. 코드 주석·명세도 한국어(지금 파일들과 같은 말투: "~한다" 평서체, 짧은 문장).
- 저장소: GitHub `peterchopg/talehold`. 로컬 경로: `C:\Users\prede\바탕 화면\조성욱\2026 - 대3\2학기\NC_AI` (Windows 10, Git Bash·PowerShell).
- 먼저 `CLAUDE.md`(작업 규칙)와 `docs/spec/README.md`(명세 목차)를 읽어라. **CLAUDE.md 규칙은 너에게도 그대로 적용된다.**

## 1. 꼭 지킬 규칙 (CLAUDE.md 요약 + 이번 세션에서 굳은 습관)
1. `docs/spec/`이 진실의 원천. 명세와 다르게 만들려면 **명세를 먼저 고치고** 구현한다.
2. 판단이 애매하면 디자인 필러 순서: P1 설명 가능한 인과 > P2 창발 > P3 조건을 설계하는 성주 > P4 실패도 이야기 (`docs/spec/01-vision.md`).
3. `Talehold.Sim`은 `UnityEngine`을 참조하지 않는다(순수 C#). View는 Sim을 읽기만 하고, 바꿀 때는 `Command`로.
4. 무작위는 `Rng` 용도별 스트림만. `Dictionary` 순회 순서에 기대지 말고 ID 순 정렬.
5. 수치·규칙은 `Assets/StreamingAssets/Data/*.json`에. 매직 넘버 금지. 특성·직무·행동·가구 ID로 분기하는 코드 금지(효과는 데이터 필드로).
6. 기능을 넣으면 **EditMode 테스트**도 넣는다. 새 `.cs`·`.png`의 `.meta`도 커밋한다. PNG는 Git LFS.
7. 한 번의 작업은 한 시스템 범위로. 브랜치 접두어 `feat/` `fix/` `docs/` `art/` `data/`. `main`에 직접 커밋 금지.
8. PR 본문(한국어): **바꾼 이유 / 고친 명세 절 / 내용 / 확인 / 골든 시드 해시 / EditMode 테스트(통과 수/전체)**, 끝에 `🤖 Generated with [Claude Code](https://claude.com/claude-code)`. 커밋 메시지 끝에 `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
9. **절대 커밋하지 말 것**: `ProjectSettings/URPProjectSettings.asset`, `ProjectSettings/PackageManagerSettings.asset`, `ProjectSettings/SceneTemplateSettings.json`. `Assets/Art/Characters/*/*_raw.png.meta` 12개가 "수정됨"으로 보여도 줄바꿈 차이뿐이라 커밋하지 않는다. `git add`는 경로를 골라서.
10. 머지는 사용자가 "머지"라고 할 때만. 겹쳐 쌓인 PR은 **다음 PR의 base를 main으로 바꾼 뒤** 앞 PR을 머지한다(앞 브랜치를 지우면 뒤 PR이 닫힌다).
11. 골든 시드 해시(`GoldenSeedTests`)가 바뀌면 의도한 변화인지 확인하고, 표와 주석을 고치고 PR에 옛 값→새 값을 적는다(08 8.12).
12. 매 프레임 도는 View 코드(`Refresh`, `Update`)에서는 LINQ·붙잡는 람다·`foreach`로 인터페이스 순회·`ToList`를 쓰지 않는다(GC 끊김의 원인이었다, PR #97).

## 2. 실행 방법
- **테스트** (Unity 에디터가 열려 있으면 "another Unity instance" 오류로 실패한다 → 사용자에게 닫아 달라고 먼저 말할 것):
  ```bash
  "C:/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Unity.exe" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults TestResults.xml -logFile -
  ```
  결과는 `TestResults.xml`의 `test-run` 줄. **main 기준 572/576 통과(4 건너뜀), PR #100 브랜치 575/579.**
- **스냅샷**: `-executeMethod Talehold.Tools.Editor.WhiteboxTools.Snapshot -quit -snapshotPath 경로.png -snapshotTicks N -snapshotScale 2|3|4 [-snapshotNoHud] [-snapshotSelect i] [-snapshot2d]`. 330틱 ≈ 1일 11:30, 1140틱 ≈ 2일 01:00. `-snapshot2d`는 PR #100의 등각 도트 2D 화면.
- 3D 화면 스위치 `balance.json` `world3d.enabled`(true), 2D 비교 스위치 `world3d.pixel2d.enabled`(false, PR #100).
- 에셋 레지스트리 다시 짓기: `-executeMethod Talehold.Tools.Editor.ArtRegistryBuilder.RebuildMenu -quit`.
- Python 스크립트는 heredoc보다 **파일로 써서** 실행하는 편이 안전했다(따옴표·역슬래시). 내려받은 그림을 읽는 Python은 `python -I`.

## 3. 지금까지의 흐름 (세션 요약, 시간 순)
1. 판단(Utility AI)·관계·사건·경제·웨이브 전투·배치 화면까지 있는 상태에서 "주민이 어디서 무엇을 하는지 화면에서 안 읽힌다"는 문제로 시작.
2. **비주얼 1차 결정**(09 9.1): 저폴리 3D 환경 + 도트 렌더 + ChatGPT 도트 캐릭터 시트(12명, 9.14). 게임 화면을 도트 3D로 옮김(9.17 1~3단계).
3. **주민 동작**(09 9.18): 동작 29개(`motions.json`), `MotionPlan`, 12명 생활 동작 시트(`{id}_life.png`, Codex가 만듦, PR #93). 장비가 바뀌면 그림도 바꾸기로 결정(9.18.10, 아직 미구현).
4. **공간 모델**(15장): 가구·자리 예약(PR #95) → 건물에 문·실내(#96) → **열린 건물**(지붕 없음, 앞벽 낮게·뒤벽 높게, #98) → **마을 확장**(건물 6채, 칸막이로 방 나누기, 창고·장식 가구·노점, #99). 골든 해시는 #95·#96·#99에서 의도대로 바뀜.
5. **성능**: 카메라 끊김 → 프레임당 할당 24KB→6KB(#97), 지붕 깜박임 제거(#98). 사용자 확인 "부드럽다".
6. **가구 3D 모델**: Props3D 8종을 `ArtRegistry` 모델로 연결(#97).
7. **최신 (PR #100, 열림)**: 사용자 평가 "3D 에셋을 2D처럼 보이게 하니 부족하고, 벽·바닥·배경이 캐릭터와 따로 논다" → **환경까지 등각 도트로 만든 2D 비교 화면**. 사용자 선택: 시점 = 등각 2:1, 에셋 = 캐릭터와 같은 ChatGPT 대화에서 생성.
   - 바닥 6종(ChatGPT) → `docs/art/tools/slice_iso.py --mode tile --inset 0.06`(테두리선을 빼야 이음매가 안 보임)
   - 가구·소품 16종(ChatGPT, 두 결과 중 1번) → 크기 맞춤
   - 벽 블록: ChatGPT 블록은 등각이 안 맞아 버림 → `docs/art/tools/iso_blocks.py`로 기존 32 px 질감을 1:1 기울여 생성
   - 코드: `PixelCamera` 평면 모드, `MapView2D`, `World2dPlan`(칸→화면 (x+y, (x−y)/2), 3D와 같은 방위), 주민은 평면에서 스프라이트 셰이더 + 메시 UV로 칸 선택(URP Unlit 알파 잘림·Lit 발광이 이 환경에서 안 먹었음), `Resources/Pixel2D` 임포트 규칙, `-snapshot2d`
   - 비교 기록 `docs/art/comparison.md` "등각 도트 2D vs 도트 3D", 그림 `docs/art/pixel2d/compare_{2d,3d}_{day,night}.png`
   - **사용자 결정 대기**: 도트 2D로 갈지, 3D를 유지할지.

## 4. 다음 할 일 (우선순위 순)
### 4-1. 사용자에게 먼저 물을 것
- PR #100 비교 그림을 보여 주고 **"도트 2D로 갈지 / 3D 유지할지"** 결정을 받는다. 결정되면 09 9.1을 고친다.

### 4-2. 도트 2D로 가기로 하면
1. 9.1·9.17·9.19 명세 정리(2D가 기본, 3D는 비교용 또는 제거), `world3d.pixel2d.enabled` 기본 켬(또는 독립 설정으로 승격).
2. 풀·흙길 바닥 변형 2~3장(반복 무늬 깨기, 칸 좌표로 결정론적 선택).
3. 전투 화면(적·구역·전투 줄)을 2D로(9.17 4단계에 해당).
4. 말풍선 머리 높이(`overlay.headHeight`)를 평면에 맞게 조정(2D에서 이름표가 조금 높다).
5. 가구 정렬 보정(큰 가구·침대가 칸 경계에 걸칠 때 앞뒤 순서), 문 표시(문 칸에 문틀 스프라이트).
6. 카메라 회전은 2D에서 불가 — 필요하면 4방향 그림이 따로 필요하다고 사용자에게 알린다.

### 4-3. 어느 쪽이든 남은 일
- **훈련 중 망치질 버그**: 훈련(`trainMotion: attack`)의 그림(battle 시트)이 없어 `attack`의 `fallback`이 `strike`(망치)로 내려간다. `motions.json`에서 `attack`의 `fallback`을 `guard`/`idle` 쪽으로 바꾸거나, battle 시트를 만든다(9.18 단계 6).
- **말풍선**: 잠든 주민 위에 대화 말풍선이 남음, 위로 쌓인 말풍선 꼬리가 아래 말풍선 글자를 가림.
- **사교 시트**(9.18 단계 5): 12명 대화·말다툼·주먹다짐·위로.
- **창고·시장**에 할 일(지금은 장식만). 남은 가구 3D 모델(3D 유지 시).
- 사교 균형: 실내 맵 이후 상호작용이 조금 줄었다(같은 식탁 대화 규칙, 15.3).

## 5. 참고 위치 한눈에
| 무엇 | 어디 |
|------|------|
| 작업 규칙 | `CLAUDE.md` |
| 아트 방향·시트·3D·동작·2D 비교 | `docs/spec/09-art-audio.md` 9.1, 9.14~9.19 |
| 마을·실내·자리·열린 건물·확장 | `docs/spec/15-village.md` 15.2, 15.3(구현 규칙 단계 1·2, 6 1차·2차), 15.5 |
| AI 행동 표 / 상호작용 / 전투 | `docs/spec/04-ai-behavior.md`, `05-social-events.md`, `06-defense.md` |
| 맵(건물·칸막이·문·가구 배치) | `Assets/StreamingAssets/Data/maps/first_winter.json` |
| 가구 정의 / 동작 / 수치 | `furniture.json`, `motions.json`, `balance.json`(`world3d.places`·`walls`·`pixel2d`) |
| 자리 예약(Sim) | `Assets/Talehold/Sim/Fortress/Seats.cs`, `Sim/AI/LifeActions.cs` |
| 건물 정의·검증 | `Data/Defs/FurnitureDefs.cs`(`BuildingDef`), `Data/Loading/Validator.cs`(`ValidateBuildings`·`ValidateFurniture`·`ValidateMotions`) |
| 3D 화면 | `View/World3D/` (`MapView3D`, `ResidentSprites3D`, `ResidentMotion`, `MotionPlan`, `PixelCamera`, `WorldOverlay3D`, `World3dPlan`, `TileSurfaces`) |
| 2D 비교 화면 (PR #100) | `View/World3D/MapView2D.cs`, `World2dPlan.cs`, `Tools/Editor/Pixel2dImport.cs`, `Assets/Resources/Pixel2D/` |
| 그림 도구 | `docs/art/tools/` (`normalize_sheet.py`, `slice_iso.py`, `iso_blocks.py`, `slice_tiles.py`) |
| 그림 출처 | `docs/art/asset-sources.csv` |
| 비교 기록 | `docs/art/comparison.md`, `docs/art/pixel2d/` |
| 부트스트랩·스냅샷 | `View/WhiteboxBootstrap.cs`, `Tools/Editor/WhiteboxTools.cs` |

## 6. 도구·비용 원칙 (사용자 지시)
- Codex를 쓸 때 모델은 sol 또는 astra, **추론 수준 낮게**. Claude 하위 에이전트는 opus 중간. ChatGPT 이미지는 제한 없음.
- 이미지 생성은 Chrome의 기존 ChatGPT 대화 "Generate Pixel Art Sprite Sheet"(캐릭터를 만든 대화)에서 이어서 한다. 같은 화풍 문구: 1 px 짙은 갈색 외곽선(검정 금지), 왼쪽 위 광원, 따뜻한 색, 투명 배경, 칸 사이 넉넉한 빈칸.
- 내려받기: 페이지의 이미지 blob을 JS로 `<a download>` 클릭 → `~/Downloads`. Chrome이 연속 다운로드를 막으면 사용자에게 허용을 부탁한다. ChatGPT가 두 장을 주며 고르라고 하면 요청을 다 지킨 쪽을 고르고, 선택 뒤 DOM에서 고른 이미지를 정확히 찾는다(마지막 img가 아닐 수 있음).
- 외부 사이트에서 무언가를 만들거나 내려받기 전에는 사용자에게 먼저 묻는다.

## 7. 첫 응답에서 할 일
1. `git status`·`git log --oneline -3`, `gh pr list`로 main이 c8a702a 이후이고 PR #100이 열려 있는지 확인.
2. 위 3장 7번과 4-1을 한국어로 짧게 되짚고, **"도트 2D로 갈지 / 3D 유지할지"**를 사용자에게 묻는다. 답에 따라 4-2 또는 4-3으로 간다.
