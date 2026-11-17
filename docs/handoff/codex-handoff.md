# Talehold 작업 이어받기 (Codex·Claude 공용 프롬프트)

> 아래 전체를 새 에이전트(Codex 등)의 첫 메시지로 붙여 넣는다. 다시 Claude Code로 돌아올 때도 같은 문서를 쓴다.
> 작성 2026-11-18 (3차) · 기준: `main` e183405(PR #122 머지 직후), **열린 PR 없음**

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
13. 큰 기능은 명세의 "구현 순서와 완료 기준" 표 단계별로 **한 단계 = 한 PR**. 사용자는 "N단계 진행" → 확인 → "머지"로 몬다. 범위가 크면 단계를 a·b·c로 쪼갠다(16장 8a~8d, 9a~9c처럼).
14. Python 편집 스크립트는 `rep(path, old, new)`로 "정확히 한 번 나오는지" 검사한 뒤 바꾼다(중복·누락을 바로 잡는다).

## 2. 실행 방법
- **테스트** (Unity 에디터가 열려 있으면 실패 → 사용자에게 닫아 달라고 먼저 말할 것). 10분이 넘으면 `run_in_background`로, 로그가 오래 멈추면(에셋 인덱싱) 프로세스를 끄고 다시 돌린다:
  ```bash
  "C:/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Unity.exe" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults TestResults.xml -logFile <로그>
  ```
  **main 기준 631/635 통과(4 건너뜀).** 실패 목록은 `TestResults.xml`을 Python으로 읽어 `result=="Failed"`만 뽑는다.
- **골든 시드 해시**(지금): 1=`8ac95da4fa929cc9`, 2=`76054b5dfee7cda3`, 3=`25d505573d45093f`.
- **아트 등록부**: `Assets/Art`에 그림을 넣으면 `-executeMethod Talehold.Tools.Editor.ArtRegistryBuilder.ReimportArt -quit`(이름 규칙 `ArtNames.cs`: 시트는 `{id}_{sheet|life|social|battle|work|craft}.png`).
- 화면: 기본은 **등각 도트 2D**(`balance.json` `world3d.pixel2d.enabled: true`, 09 9.19). 3D는 비교용.
- `Resources/Pixel2D` 그림의 임포트 규칙은 `Tools/Editor/Pixel2dImport.cs`가 강제한다(바닥=가운데, 가구=아래 가운데, **Tools/=왼쪽 위**). `.meta`를 손으로 바꿔도 되돌려지니 규칙 쪽을 고친다.

## 3. 지금까지의 흐름 (2차 이후, 시간 순)
1. **도트 2D 확정**(PR #100, 09 9.19). 이후 모든 화면 작업은 2D 기준.
2. **16장 요새 시설과 성장** (PR #103~#116, `docs/spec/16-facilities.md` 16.14 표 1~9단계 완료):
   - 맵 v3 64×64(성 가운데), `facilities.json`(레벨별 건물·가구·정원·효과·비용), `MapComposer`로 레벨에서 맵 합치기
   - 정원, 성주 건설·강화 명령(`OrderBuild`/`OrderUpgrade`)·선불·공사·완공, 인원 계수·시설 계수, 수요 성장(식당·선술집·숙소·시장·사당)
   - optional 시설 8a 사당(기도 L12, 스트레스 지표) · 8b 목공소(목수, 공사 속도) · 8c 병영(병사 침상, 예비대 슬롯) · 8d 무기고(출전 지급)
   - View 9a 시설 보드(HUD [시설]/B, 완공 뒤 맵 다시 그리기) · 9b 공사 현장(새 벽 칸 막기, 인부가 현장으로) · 9c 공사 소품(제단·비계·자재·표지판·먼지, ChatGPT)
   - 미룬 것(16장 각 구현 규칙에 적힘): 제작 주문·기술 경험치(품질·배움), 수요 성장 비용·승인 정책, 시장 지표의 지갑·수확량, 가공 자재
3. **PR #102**(Codex의 생활 소식) main과 합쳐 머지.
4. **주민 동작 정리**:
   - 방향 판정 여유(PR #117): 맵 대각선 이동이 화면 가로·세로라 판정이 흔들리던 것 → `residents.facingHold`.
   - 동작 목록 v2(PR #118, 09 9.18 v2): 일 자리는 카메라 쪽(남·서)을 보게(밭고랑·제단·작업대 돌림), 새 동작 `pray`·`saw`·`build`, 직무 `siteMotion`/`siteMoveMotion`.
   - 진단: 12명 모두 **social·battle 시트가 없다** → 병사 훈련이 `strike`(망치질)로 그려졌다.
5. **도구·무기 따로 얹기(방법 B) 확정** (PR #119, 09 9.18.11). 가론·피아·그룩으로 두 번 시험(`docs/art/tool-overlay-trial.md`):
   - 캐릭터는 빈손(두 손 쥐는 동작은 주먹을 붙여), 도구는 각도 그림 3장(위·앞·앞 아래), 쥐는 점을 손 기준점에, 앞모습은 몸 위 + 주먹 다시 그리기, 뒷모습은 몸 뒤, 도구 길이는 키 비례(작은 인물은 `toolSet` 사본).
   - 구현 ① 데이터(PR #120): `tools.json`, 무기 `verb`, 동작 `tool`, `anchors/{원형}.json` 형식·검증기
   - 구현 ② 화면(PR #121): `ToolOverlay`(순수) + `ResidentSprites3D`가 도구·주먹 조각을 그림. `strike`·`dig`·`build`는 work 시트, 없으면 `*_baked`(옛 life 그림). **가론만** 시험 그림 연결(`garon_work.png`, `anchors/garon.json`, `Resources/Pixel2D/Tools/` 망치·괭이·창)
   - 구현 ③ 손 위치 고르는 도구(PR #122): 에디터 창 `Talehold/Art/Anchor Picker`, `HandCandidates`, `AnchorsJson`

## 4. 다음 할 일 (우선순위 순)
### 4-1. 9.18.11 ④ 12명 일괄 생성 (다음 차례, 한 사람 = 한 PR 권장)
- 시트 배치는 09 9.18.11 "동사와 시트" 표: **base(빈손으로 다시)** 16 · **work** 22 · **social** 24 · **battle** 14 = 한 사람 76칸.
- 순서: ChatGPT에 `{id}_raw.png` 첨부 → 줄마다 생성(빈손, 두 주먹 붙이기, 앞/뒤 지정) → `docs/art/tools/normalize_sheet.py --rows N --height <base 키에 맞춘 값>`(아이는 작게) → `Assets/Art/Characters/{id}/{id}_{sheet}.png` → ReimportArt → Anchor Picker로 손 기준점 → 테스트 → PR.
- 시험에서 배운 것: 붙은 주먹·피부와 옷 색이 비슷한 인물(피아)·피부와 비슷한 띠(그룩)는 자동 후보가 섞여 사람이 고른다. 생성이 자세를 안 지키면(피아 "머리 위로") 그 칸만 다시 생성.
- base를 빈손으로 바꾸면 대기·걷기의 무기는 얹기(`tool: weapon`)로 보인다 → base 칸에도 기준점이 필요하다.
- work 시트가 생긴 인물부터 `stir`·`serve`·`tend`·`pray`·`saw` 칸을 work로 옮긴다(지금은 life·craft 칸).

### 4-2. 9.18.11 ⑤ 도구·무기 그림
- `tools.json`에 항목만 있고 그림이 없는 것: 톱·국자·주전자, 무기 전부(쇠스랑·부엌칼·도끼·검·활·석궁·지팡이). 같은 대화에서 "도구 단독, 각도 3(위·오른쪽·오른쪽 아래 45°)" 시트 → `docs/art/tools/slice_tools.py 원본 출력 이름:길이,...` → `Resources/Pixel2D/Tools/` + `tools.json`의 `sprite`·`grip`.

### 4-3. 그 밖에 남은 일
- 전투 화면·3D 화면에는 아직 도구를 얹지 않는다(9.18.11 ② 규칙). 전투는 battle 시트가 생긴 뒤.
- 동작 목록에서 비슷한 사회 동작 합치기(그림 양 줄이기, 사용자와 상의).
- 에디터에서 아직 눈으로 확인하지 않은 것: 시설 보드, 공사 현장·비계, 가론 도구 얹기, Anchor Picker 창.
- 16장에서 미룬 것(3-2 참고), 말풍선 정리, 창고·시장의 할 일.

## 5. 참고 위치 한눈에
| 무엇 | 어디 |
|------|------|
| 작업 규칙 | `CLAUDE.md` |
| 요새 시설과 성장 | `docs/spec/16-facilities.md` (16.14 구현 순서, 단계별 구현 규칙) |
| 주민 동작·도구 얹기 | `docs/spec/09-art-audio.md` 9.18(v2·v3 블록), 9.18.10, **9.18.11** |
| 도트 2D 화면 | 09 9.19, `View/World3D/MapView2D.cs`, `World2dPlan.cs`, `SiteMarks.cs`, `ResidentSprites3D.cs` |
| 시설 Sim | `Sim/Fortress/` (`FacilityLevels`, `FacilityOrders`, `FacilityDemand`, `ConstructionSite`, `FortressMap`) |
| 시설 View | `View/Fortress/FacilityBoardPanel.cs`, `FacilityBoardModel.cs` |
| 도구 얹기 코드 | `View/World3D/ToolOverlay.cs`, `View/Art/HandCandidates.cs`, `Data/Loading/AnchorsJson.cs`, `Data/Defs/ToolDefs.cs`, `Tools/Editor/AnchorPickerWindow.cs` |
| 데이터 | `facilities.json`, `tools.json`, `anchors/*.json`, `motions.json`, `weapons.json`, `jobs.json`, `furniture.json`, `balance.json` |
| 그림 도구 | `docs/art/tools/` (`normalize_sheet.py`, `slice_iso.py`, `slice_tools.py`, `find_hands.py`, `overlay_trial.py`) |
| 시험 기록 | `docs/art/tool-overlay-trial.md`, `docs/art/trial-overlay/` |
| 그림 출처 | `docs/art/asset-sources.csv` (새 그림마다 한 줄) |

## 6. 도구·비용 원칙 (사용자 지시)
- 이미지 생성은 Chrome의 기존 ChatGPT 대화 "Generate Pixel Art Sprite Sheet"(`https://chatgpt.com/c/6afb2f77-1e84-83ec-b8c8-236f457cc576`, 캐릭터·가구·소품을 모두 만든 대화)에서 이어서 한다. 화풍 문구: 1 px 짙은 갈색 외곽선(검정 금지), 왼쪽 위 광원, 따뜻한 색, 투명 배경, 칸 사이 넉넉한 빈칸, 글자 없음.
- 첨부: 숨은 file input(`사진 첨부`)에 파일 업로드 도구로 넣는다(버튼을 누르지 말 것).
- 내려받기: 새로 생긴 `생성된 이미지` img의 blob을 JS로 `<a download>` → `~/Downloads`. 이미 받은 이미지의 blob id를 기억해 두고 "새 것"만 고른다(마지막 img가 아닐 수 있음, 오래 기다리는 JS는 45초 제한에 걸리니 짧게 나눠 폴링).
- 외부 사이트에서 무언가를 만들거나 내려받기 전에는 사용자에게 먼저 묻는다(사용자가 이미 맡긴 그림 작업은 예외).

## 7. 첫 응답에서 할 일
1. `git status`·`git log --oneline -3`, `gh pr list`로 main이 e183405 이후이고 열린 PR이 없는지 확인.
2. 위 3장 5번과 4-1을 한국어로 짧게 되짚고, **④ 일괄 생성을 누구부터 시작할지**(권장: 가론 — 시험 그림·기준점이 있어 비교가 쉽다) 사용자에게 묻는다.
