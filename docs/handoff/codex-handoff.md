# Talehold 작업 이어받기 (Codex·Claude 공용 프롬프트)

> 아래 전체를 새 에이전트(Codex 등)의 첫 메시지로 붙여 넣는다. 다시 Claude Code로 돌아올 때도 같은 문서를 쓴다.
> 작성 2026-11-23 (4차) · 기준: `main` f2fc3c5(PR #142 Main3D 머지 직후) · 열린 브랜치: `feat/farm-fields`(아래 4-4, 검토 전)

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
9. **절대 커밋하지 말 것**: `ProjectSettings/*`, `Packages/*`, `Assets/Settings/*`(에디터가 바꾸는 렌더 설정), `AGENTS.md`, `.codex/`, `_parked*/`, 에디터가 바꿨을 뿐인 `.meta`·재질(`*_night.mat`, `coals/fire/glow_on.mat`, `Resident.controller`의 순서만 바뀐 것, `Terrain_first_winter.asset`). `Assets/Art/Characters/*/*_raw.png.meta` 12개가 "수정됨"으로 보여도 줄바꿈 차이뿐이라 커밋하지 않는다. `git add`는 경로를 골라서.
10. 머지는 사용자가 "머지"라고 할 때만. 겹쳐 쌓인 PR은 **다음 PR의 base를 main으로 바꾼 뒤** 앞 PR을 머지한다(앞 브랜치를 지우면 뒤 PR이 닫힌다).
11. 골든 시드 해시(`GoldenSeedTests`)가 바뀌면 의도한 변화인지 확인하고, 표와 주석을 고치고 PR에 옛 값→새 값을 적는다(08 8.12).
12. 매 프레임 도는 View 코드(`Refresh`, `Update`)에서는 LINQ·붙잡는 람다·`foreach`로 인터페이스 순회·`ToList`를 쓰지 않는다(GC 끊김의 원인이었다, PR #97).
13. 큰 기능은 명세의 "구현 순서와 완료 기준" 표 단계별로 **한 단계 = 한 PR**. 사용자는 "N단계 진행" → 확인 → "머지"로 몬다. 범위가 크면 단계를 a·b·c로 쪼갠다(16장 8a~8d, 9a~9c처럼).
14. Python 편집 스크립트는 `rep(path, old, new)`로 "정확히 한 번 나오는지" 검사한 뒤 바꾼다(중복·누락을 바로 잡는다). Bash heredoc에 긴 Python을 넣으면 깨지기 쉽다 → 스크립트 파일로 써서 실행한다. 따옴표 없는 heredoc(`<<EOF`) 안의 백틱은 셸이 실행해 버린다.
15. **팀 분담**: 팀은 2명이다. **전투**(스킬·조작·전투 중 상호작용·전투 표시)와 **14 캠페인 시나리오**(`docs/spec/14-campaign-scenario.md`)는 다른 팀원 몫이다. 직접 고치지 말고, 생활 쪽에서 필요한 것은 `docs/spec/11-open-questions.md`(예: Q21·Q22)에 제안으로만 남긴다. 맵 크기처럼 전투에 닿는 변경은 합의가 필요하다.
16. **사용자 방향**: 주기적인 선택 창으로 몰아붙이지 말고, 성주가 늘 만질 수 있는 **손잡이**(직무·정책·건설)로 조건을 설계하게 한다(P3). 사건은 근거 있는 연쇄로.
17. **비용**: VARCO 3D는 하루 10,000포인트 안(한 모델 200). 쓴 양을 PR·기록에 적는다. 비밀번호·인증 코드는 에이전트가 넣지 않는다(사용자에게 부탁).

## 2. 실행 방법
- **Unity 에디터가 이 프로젝트를 열고 있으면 배치모드가 실패한다**("another Unity instance"). 테스트·도구 전에 사용자에게 닫아 달라고 하고, 끝나면 다시 열어도 된다고 알린다.
- **테스트** (10분 넘으면 백그라운드로):
  ```bash
  "C:/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Unity.exe" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults TestResults.xml -logFile <로그>
  ```
  **main 기준 706/713 통과(4 건너뜀).** 실패 3개는 오래전부터 깨진 2D 비교 경로(`Pixel2dTests` 2·`PlaceholderArtTests` 1). 실패 목록은 `TestResults.xml`을 Python으로 읽어 `result=="Failed"`만 뽑는다.
- **골든 시드 해시**(지금): 1=`e4fab6cb303e7f33`, 2=`ed467423743dc7dd`, 3=`84f502b5c1ffd2c1`. 데모 캠페인 시드는 28(02 2.11 규칙으로 고름).
- **`Temp/`는 Unity가 끝날 때 지운다.** 배치 도구의 출력(`-protoOut`)은 `Temp` 밖(스크래치 폴더나 `docs/art/...`)으로.
- **화면은 두 개**:
  - `Assets/Scenes/Main.unity` — 기존 등각 도트 2D(09 9.19). 시작 장면.
  - `Assets/Scenes/Main3D.unity` — 칠한 3D 디오라마(09 9.0.12). 지금 아트 작업의 중심. 규칙 표는 `StreamingAssets/Data/view3d.json`.
- **Main3D 도구**(메뉴 `Talehold/Main3D/…`, 배치모드는 `-executeMethod Talehold.Tools.Editor.DioramaTools.<이름> -quit`):
  | 도구 | 메서드 | 쓰임 |
  |------|--------|------|
  | 장면 만들기 | `BuildMain3D` | VARCO FBX 텍스처 꺼내기·재질·Main3DArt 자산·주민 컨트롤러·지형 굽기·장면 저장. 새 모델·동작을 넣으면 한 번 |
  | 스냅샷 | `SnapshotMain3D -protoOut <폴더> [-noBuild]` | 기본·먼 시점·가까이·식량 판·문 여닫기·식당 식사·밤 장면 캡처 |
  | 조립 건물 시험 | `ModularTrialMain3D -protoOut <폴더>` | 식당 L1~3 조립·통짜 외관 비교, 실내 가까이 |
  | 동작 가져오기 | `ImportVarcoMotions -motionsIn <폴더>` | `{file}.fbx` → `Motions/{file}.anim`. `view3d.json` `motionClips`의 `start`·`end`(초)·`pingPong`으로 구간 자르기 |
  | 동작 프레임 | `MotionFramesMain3D -frameId garon -frameClips a,b -frameCount 32 -protoOut <폴더>` | 동작을 프레임 그림으로(구간 고를 때) |
  | 개발 빌드 | `BuildPlayerMain3D` | `Builds/Main3D/Main3D.exe -main3dShot <폴더>` 자동 캡처 |
- **스냅샷 전에 세이브를 잠시 뺀다**: 도구가 사용자 세이브(`%USERPROFILE%/AppData/LocalLow/Talehold/Talehold/Saves/run.json`)를 읽는다. 복사해 두고 지운 뒤 돌리고, 끝나면 되돌리고 `cmp`로 같은지 확인한다.

## 3. 지금까지의 흐름
### 3-1. 2D 시기 (~2026-11-18, 자세한 것은 git 기록·PR)
도트 2D 확정(PR #100) → 16장 요새 시설과 성장(PR #103~#116) → 주민 동작 v2·도구 얹기 방법 B(PR #117~#122).

### 3-2. Main3D (2026-11-22~23, PR #142, 기록 `docs/art/main3d.md`)
1. **장면**: 실제 Sim을 칠한 3D 디오라마로 보는 `Main3D.unity`. 주민은 VARCO 모델 12명 + Humanoid 동작(Mixamo 19 + VARCO 6, 상황별·기분별 대기).
2. **UI 1~5단계**(07 7.3 Main3D): 1층 보기(알림 열·얼굴 열), 2층 선택 카드(주민·시설·자원), 3층 정보창·보드·툴팁, 마우스 올림 강조.
3. **건물·장소**: VARCO 가구 12종·시설 외관 8종, 실내 보기(15.2: 고른 시설·가까이·따라가는 주민의 건물을 연다).
4. **조립 건물(식당만)**(09 9.0.6): 건물 칸으로 기단·벽·목골조·박공지붕을 실행 중에 짓고 VARCO 부품(문틀·문짝·창·굴뚝·간판·등불)을 끼운다. 실내 꾸밈(징두리 판·걸상·깔개), 문짝은 주민이 오면 열린다. 나머지 시설은 아직 통짜 외관(`view3d.json` `buildingLooks`).
5. **사교적 자리 고르기·단골 자리**(15.3 단계 7·8 1차): 걷는 거리(비용 지도)·이웃 호감·단골·떠난 주인으로 자리 점수, 이유는 `ActionState.Seat`·`DecisionTrace.Seat`. 걸상 자리에서는 의자 앉기·먹기 동작.
6. **식사 안 하는 문제**(13 시작 재고·13.9): 농부가 없는 런은 첫날부터 굶었다 → 요새가 시작 식량을 위탁, 배급 정책(`SetPolicy ration`, 상단 식량 칸 → 식량 판).
7. **막힌 곳 구별**(15.3 "걸을 수 있는 곳과 막힌 곳"): 실내 꾸밈은 Data `DecorPlanner`(`decor.json`)가 맵 가구로 넣어 Sim이 막는다(막기 검사로 길이 끊기면 안 놓음). 마당 소품도 `solidKinds`로 막는다.

## 4. 다음 할 일 (사용자와 정한 방향: "이 방향으로 이어가자")
### 4-1. 활동으로 장소 찾기 (15.3 자리 고르기 2단계, 사용자와 합의한 다음 후보)
- 지금은 행동마다 장소가 하나 고정(`actions.json` `exec.place`, 예: 식사 → canteen)이고 그 안에서만 자리를 고른다. 일 자리 없는 직무는 작업장 좌표 `ID % 지점 수`로 간다.
- 목표: 행동이 활동을 내면 그 활동을 하는 가구가 있는 모든 장소가 후보(거리·혼잡·선호로 점수). 식당이 꽉 차면 선술집 탁자, 요리사 → 화덕, 대장장이 → 모루. 04 행동 표·15.3·`actions.json`을 함께 고친다. 골든 시드가 바뀐다.

### 4-2. 조립 건물 넓히기
- 식당 다음으로 선술집·숙소 등. 시설마다 `buildingLooks`(style modular, 부품), `decor.json` 규칙, 부품이 더 필요하면 원안(ChatGPT) → VARCO.
- 남은 다듬기: 칸막이 문(지금은 바깥 문만 여닫힘, 09 9.0.6), 숟가락 없는 먹기 동작, 3단계 식당 동쪽이 빈 것(시설 데이터의 가구 문제).

### 4-3. 15.3에서 미룬 것
- 동기 항(앙금 등, 04 4.15 동기 시스템과 함께), 떠난 단골 주인 자리의 흔적 그림(09 9.0.8), 정책의 가치관 반응(3.11)과 정책 화면, 비축 구매.

### 4-4. `feat/farm-fields` 브랜치 (검토 전, 머지 전)
- PR #142를 로컬 main에 당겨 오기 전, main 작업 폴더에 커밋되지 않은 채 있던 작업을 그대로 옮긴 것(b8da75b). 밭과 농부의 결정(§13.5.1, `FarmSystem`), Settlers 3D·Mixamo 농사 동작 시험, 농장 2D 소품, 아트 도구.
- **main과 같은 파일 15개를 고쳤다**: `Seats.cs`(`ReserveAt`), `LifeActions.cs`, `DecisionSystem.cs`, `DecisionTrace.cs`, `World.cs`, `NewRun.cs`, `StateHasher.cs`, `SaveBuilder.cs`, `GoldenSeedTests.cs`, `SaveLoadTests.cs`, `DioramaImport.cs`, `strings/ko.json`, `asset-sources.csv`, 명세 07·13. 이어서 하려면 main을 먼저 합치고, 특히 자리 고르기(`SeatMap.Reserve(World…)`)·배급·식사 흐름과 맞춘다.
- 이 작업의 주인이 누구인지(사용자 직접·다른 세션·Codex) 먼저 사용자에게 묻는다.

### 4-5. 그 밖에
- 2D 경로의 9.18.11 ④ 12명 일괄 생성·⑤ 도구 그림(3차 인계의 4-1·4-2)은 3D로 무게가 옮겨 멈춰 있다. 다시 할지는 사용자에게 묻는다.
- Main3D에 전투 표시(적·배치 칸)는 없다(전투는 팀원 몫, 협의).

## 5. 참고 위치 한눈에
| 무엇 | 어디 |
|------|------|
| 작업 규칙 | `CLAUDE.md` |
| Main3D 작업 기록 | `docs/art/main3d.md` (단계별, 맨 위 "현재 상태") |
| Main3D 코드 | `View/Main3D/` (`Main3DBootstrap`, `Main3DMap`, `ModularBuilding`, `InteriorDressing`, `Main3DResidents`, `Main3DPlan`, `Main3DConfig`), HUD `View/Ui/GameHud*.cs` |
| Main3D 도구 | `Tools/Editor/DioramaTools.Main3D*.cs` |
| 자리·막힘 Sim | `Sim/Fortress/Seats.cs`, `FortressMap.cs`(막힌 칸), `Pathfinder.cs`(`CostField`), Data `Loading/DecorPlanner.cs`, `MapComposer.cs` |
| 정책·식사 | `Sim/Economy/Policies.cs`, `EconomyState.cs`, `policies.json`, `economy.json` |
| 데이터 | `view3d.json`(3D 보기 규칙), `decor.json`, `furniture.json`, `facilities.json`, `balance.json`(`seats`·`placeholderArt.props.solidKinds`) |
| 명세 | 07 7.3(Main3D HUD)·7.11, 09 9.0.6·9.0.12, 13·13.9, 15.2·15.3·15.5, 16 |
| 원안·캡처 | `docs/art/concepts/main3d/`, `docs/art/main3d/` |
| 에셋 출처 | `docs/art/asset-sources.csv` (새 모델·그림·동작마다 한 줄) |

## 6. 에셋 만드는 법 (사용자 지시)
- **3D 모델**: ChatGPT(Chrome의 기존 대화 "질감 그리기", 칠한 질감 원안 `key_a`·`bld_canteen`을 붙여 둔 대화)에 "단독 부품, 회색 배경" 원안을 그리게 함 → `docs/art/concepts/main3d/...` → VARCO 3D `3D 생성`(폴리곤 사용자 정의 3000, 텍스처 1K, 200포인트) → FBX를 `Assets/Art3D/Trial2/{Props|Buildings}/{이름}/{이름}.fbx` → `BuildMain3D`가 텍스처를 꺼내고 재질(`Proto/Diorama3D/Generated/Materials/varco_*.mat`)을 만든다. **새 재질 파일도 커밋**한다. VARCO가 옆을 정면으로 만든 모델은 `view3d.json` `modelYawFix`.
- **질감**(지붕 널·돌·나무·깔개): 같은 대화에서 이음 질감을 그려 `docs/art/concepts/main3d/modular/` → 도구가 `Trial2/Ground`로 복사.
- **동작**: Mixamo(사용자 계정이 Chrome에 로그인됨) → FBX Binary · **Without Skin** · 30fps → 폴더에 `{file}.fbx`로 → `ImportVarcoMotions`. 걸어와 앉는 클립처럼 앞뒤가 붙은 것은 `start`·`end`·`pingPong`으로 자른다(뿌리 수평 위치는 0으로 당긴다).
- **ChatGPT 자동화**: 입력은 `.ProseMirror[contenteditable]`에 `insertText`, 보내기 버튼 aria-label "보내기", 새 `생성된 이미지` img의 src가 바뀌면 35초 더 기다렸다 blob을 `<a download>`로 받는다. 오래 걸리는 JS는 비동기로 돌리고 결과를 `window` 변수에 둔 뒤 짧게 나눠 읽는다(45초 제한). ChatGPT 탭은 앞에 둔다(뒤 탭은 느려진다).
- **VARCO 자동화**: 숨은 file input의 ref는 올릴 때마다 바뀐다 → 매번 찾기 → 올리기 → 생성 버튼. 설정(폴리곤·텍스처)은 페이지를 열 때마다 초기화된다.
- 외부 사이트에서 새로 만들거나 내려받기 전에는 사용자에게 먼저 묻는다(사용자가 이미 맡긴 그림 작업은 예외).

## 7. 첫 응답에서 할 일
1. `git status`·`git log --oneline -3`·`gh pr list`로 main이 f2fc3c5 이후인지, 열린 PR·브랜치(`feat/farm-fields`)를 확인한다.
2. 3-2와 4장을 한국어로 짧게 되짚고, **4-1(활동으로 장소 찾기)·4-2(조립 건물 넓히기)·4-4(밭 브랜치 정리) 중 무엇부터 할지** 사용자에게 묻는다.
