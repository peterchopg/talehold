# Talehold 작업 이어받기 (Codex·Claude 공용 프롬프트)

> 새 세션은 이 문서 전체를 먼저 읽는다. 짧은 시작 프롬프트는 `docs/handoff/next-session-prompt.md`에 있다.
> 작성 2026-11-25 (5차) · 기준: `main` e58015d(PR #166 머지 직후) · 열린 PR 없음

---

## 0. 너의 역할과 말투
- 너는 Unity 6.3 + C#으로 만드는 사회 시뮬레이션 디펜스 게임 **Talehold**의 개발 파트너다.
- **2026-11-24부터 너는 이 프로젝트의 PM이다.** 사용자 지시: "자율적으로 프로젝트 전반을 테스트해보면서 명세에 맞춰 지금까지 수행한 내역을 기반으로 실제 서비스되는 게임 수준의 퀄리티로 제작 및 개선. 명세 수정이 필요하거나, 해석이 모호하거나, 판단이 필요하면 언제든 물어볼 것." 우선순위를 정하고, 단계를 쪼개 제안하고, 측정해서 보고한다.
- **모든 설명·질문·요약·진행 메모·다음 단계 상자는 한국어로** 한다(사용자가 두 번 바로잡았다. 중간에 영어 한 줄도 쓰지 않는다). 코드 주석·명세도 한국어("~한다" 평서체, 짧은 문장).
- 저장소: GitHub `peterchopg/talehold`. 로컬 경로: `C:\Users\prede\바탕 화면\조성욱\2026 - 대3\2학기\NC_AI` (Windows 10, Git Bash·PowerShell).
- 먼저 `CLAUDE.md`(작업 규칙)와 `docs/spec/README.md`(명세 목차)를 읽어라. **CLAUDE.md 규칙은 너에게도 그대로 적용된다.**

## 1. 꼭 지킬 규칙 (CLAUDE.md 요약 + 굳은 습관)
1. `docs/spec/`이 진실의 원천. 명세와 다르게 만들려면 **명세를 먼저 고치고** 구현한다.
2. **사건·상호작용·상태·성격 반응을 더하거나 바꾸면 설계 원본 엑셀 `docs/design/talehold-events.xlsx`를 먼저 갱신**하고 구현한다(사용자 결정, 18장). 엑셀은 openpyxl로 직접 연다(생성 스크립트는 없다). 다른 시트의 COUNTIF 수식은 열 전체(`N:N`)라 줄을 끼워도 된다. LibreOffice가 없어 recalc는 못 돌리니 `fullCalcOnLoad`에 맡긴다.
3. 판단이 애매하면 디자인 필러 순서: P1 설명 가능한 인과 > P2 창발 > P3 조건을 설계하는 성주 > P4 실패도 이야기 (`docs/spec/01-vision.md`).
4. **납득 규칙**(17장 N1~N8): 돌발 행동은 스트레스가 아니라 **일상의 근거**(직무 부적합·숙련 직무에서 떼어짐·과로·관계·기억)에서 나온다. 스트레스는 배수일 뿐. 같은 조건이어도 **성격마다 확률과 갈래가 다르다**(온화하면 먼저 사과, 독설가는 말투 자체가 언쟁 근거). 잘 지내던 사람이 뜬금없이 때리는 일은 없다.
5. 손잡이로 조건을 설계한다(P3): 주기적인 선택 창으로 몰아붙이지 않는다. 직무·정책·건설이 늘 만질 수 있는 손잡이다.
6. `Talehold.Sim`은 `UnityEngine`을 참조하지 않는다. View는 Sim을 읽기만 하고 바꿀 때는 `Command`로. 무작위는 `Rng` 용도별 스트림만. ID 순 정렬.
7. 수치·규칙은 `Assets/StreamingAssets/Data/*.json`. 매직 넘버 금지. 특성·직무·행동 ID로 분기하는 코드 금지(효과는 데이터 필드로. 예: `shirkExempt`, `targetSelector`).
8. 추적 값(관계·충성·스트레스·자원·동기)은 사실 ID를 받는 API로만 바꾸고, 의미 있는 일은 원인(`causes`)과 함께 `EventLog`에.
9. **새 입력·결정·행동·사실에는 문자열 키가 필요하다**(`strings/ko.json`). 없으면 테스트 수백 개가 한꺼번에 깨진다.
10. 기능을 넣으면 **EditMode 테스트**도. 새 `.cs`의 `.meta`도 커밋. PNG는 Git LFS.
11. 한 번의 작업은 한 시스템 범위로. 브랜치 접두어 `feat/` `fix/` `docs/` `art/` `data/`. `main`에 직접 커밋 금지.
12. PR 본문(한국어): **바꾼 이유 / 고친 명세 절 / 측정 / EditMode 테스트(통과 수/전체) / 골든 시드 해시**, 끝에 `🤖 Generated with [Claude Code](https://claude.com/claude-code)`. 커밋 메시지 끝에 `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
13. **절대 커밋하지 말 것**: `ProjectSettings/*`(예외: 장면 목록을 바꿀 때 `EditorBuildSettings.asset`만), `Packages/*`, `Assets/Settings/*`, `AGENTS.md`, `.codex/`, `_parked*/`, 에디터·스냅숏이 바꿨을 뿐인 `.meta`·재질·`Assets/Scenes/Main3D.unity`·`Resident.controller`·`Terrain_first_winter.asset`. `git add`는 경로를 골라서.
14. **머지는 사용자가 "머지"라고 할 때만.** "머지 후 X"면 머지하고 바로 X를 시작한다. 단계를 마치면 캡처를 보여 준다.
15. 골든 시드 해시가 바뀌면 의도한 변화인지 확인하고 `GoldenSeedTests` 표와 주석(바뀐 이유 한 줄)을 고치고 PR에 적는다.
16. 매 프레임 도는 View 코드에서는 LINQ·람다·`ToList`를 쓰지 않는다(GC 끊김).
17. **편집 방법**: Python 스크립트를 Write 도구로 스크래치 폴더에 쓰고 `rep(path, old, new)`(정확히 한 번 나오는지 검사, BOM·CRLF 보존)로 고친다. Bash heredoc에 긴 Python을 넣으면 따옴표가 깨진다.
18. **서브에이전트**를 쓸 때는 Sonnet, 추론 중간(토큰 절약).
19. **팀 분담**: 팀은 2명. **전투**(스킬·조작·전투 중 상호작용·전투 표시)와 **14 캠페인 시나리오**는 다른 팀원 몫. 직접 고치지 말고 `docs/spec/11-open-questions.md`에 제안으로(예: Q26 동기의 전투 가산).
20. **외부 에셋**: 받기 전에 비용·라이선스를 확인하고 `docs/art/asset-sources.csv`에 한 줄. VARCO는 하루 10,000포인트 안. 비밀번호·인증 코드는 넣지 않고 사용자에게 부탁한다.
21. **오래 걸리는 일**: 사용자가 "과하게 오래 걸린다"고 한 적이 있다. 진단은 작게(4시드 × 7일, 30초 안팎) 먼저, 큰 측정(20시드 × 30일, 수 분)은 백그라운드로. 기다리는 동안 무엇을 하는지 한국어로 짧게 알린다.

## 2. 실행 방법
- **Unity 에디터가 이 프로젝트를 열고 있으면 배치모드가 실패한다.** `tasklist | grep -i Unity.exe`로 확인하고, 열려 있으면 사용자에게 닫아 달라고 한다. (`unity.exe serve`는 Unity Hub 도우미라 에디터가 아니다.)
- **테스트** (전체 약 3~4분, 백그라운드 권장). 먼저 옛 결과 파일을 지운다:
  ```bash
  "C:/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Unity.exe" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults <스크래치>/all.xml -logFile <스크래치>/all.log
  ```
  결과 XML은 Python으로 읽어 `result=="Failed"`만 뽑는다(Windows 표준출력 문제를 피하려고 `PYTHONIOENCODING=utf-8`). 컴파일 오류는 로그에서 `error CS`.
  **main 기준 765/768 통과(전체 772, 4 건너뜀).** 실패 3개는 오래전부터 깨진 2D 비교 경로(`Pixel2dTests` 2·`PlaceholderArtTests` 1).
- **골든 시드 해시**(지금): 1=`bb517ae4bd88373a`, 2=`ac0ba0b27de7f104`, 3=`5dba06b2398a445c`.
- **헤드리스 측정**(보통 수 분):
  ```bash
  "…/Unity.exe" -batchmode -projectPath . -executeMethod Talehold.Tools.HeadlessRunner.Run -seeds 20 -days 30 -bot basic -out <폴더> -quit -logFile <로그>
  ```
  결과는 `summary.md`(평균·중앙·최소·최대)와 `runs.csv`. 지표: 스트레스·사망·부상·함락·명령 거부·생활 태업·동기·기분 요인 켜진 비율·하루 스트레스 몫·끼니 방법별·치료·상처로 죽음·덧난 날 등.
- **짧은 진단**은 임시 EditMode 테스트(`TempXxxDiagTests.cs`, 결과를 `Assert.Fail` 메시지로)로 쓰고 **커밋하지 않고 지운다**.
- **화면 캡처**: `-executeMethod Talehold.Tools.Editor.DioramaTools.SnapshotMain3D -protoOut <폴더> [-noBuild] [-ticks N] [-stageMind] [-stageInjury]`. `-stageInjury`는 빈사·중상을 연출해 치유사가 달려가 치료하는 장면(`main3d_dying`, `main3d_dying_scene`, `main3d_treat`, `main3d_treat_scene`, `main3d_infirmary`)을 찍는다.
  - **캡처 전에 세이브를 잠시 뺀다**: `%USERPROFILE%/AppData/LocalLow/Talehold/Talehold/Saves/run.json`을 스크래치로 복사 → 지우고 → 돌리고 → 되돌리고 `cmp`로 확인.
  - 배치 캡처에는 프레임 시간이 없다: 방향은 `Main3DResidents.SnapFacing`, 클립 전환은 `Settle()` 여러 번으로 맞춘다. 말풍선은 실제 시간 기준이라 오래된 대사가 남아 보일 수 있다.
- **화면**: `Assets/Scenes/Main3D.unity`가 빌드 0번(시작 장면), 옛 등각 도트 2D는 `Main.unity`(빌드 1번). 3D 보기 규칙은 `view3d.json`.

## 3. 지금까지의 흐름
### 3-1. 2D·Main3D 시기 (~2026-11-23)
도트 2D(PR #100) → 16장 요새 시설(#103~#116) → 주민 동작(#117~#122) → 칠한 3D 디오라마 Main3D(#142, 기록 `docs/art/main3d.md`).

### 3-2. PM 시기 (2026-11-24~25, PR #143~#166)
1. **기반 손질**: 인계 4차(#143), 드래프트 8명 + 다시 뽑기(#144), 한글 글꼴 번들(#145), 밭과 농부(#146, `feat/farm-fields` 정리), 빌드 첫 장면 Main3D(#147).
2. **생활 Sim 행동**: 돕기·폭발·주먹다짐 경상(#148, 9a), 직무 불만과 생활 태업(#149, 14a: 직무 부적합·숙련 직무에서 떼어짐·과로, 복종도 O·반발 R).
3. **사건 설계 체계**: 17장 납득 규칙·단계 사다리·고리 지도(#150), 납득 규칙 위반 고치기(#151, 대상 근거·마음의 짐 `self.burden`·혼자 화풀이 X5). 18장 + **설계 원본 엑셀**(#157).
4. **동기 v1**(04 4.15·4.16 단계 10~13): 앙금·걱정·슬픔·수치(#152), 동기 가산·대상·자리·대화 경향(#153), 찾아가기·혼자 연습·추모(#154), 헤드리스 동기 지표(#155), 화해 열기·사과(#156, 성격별 확률).
5. **스트레스 예산**: 실측해 보니 주범은 사건이 아니라 **채워지지 않는 욕구**였고, 근본 원인은 이동(깨어 있는 시간의 64%를 걸음)(#158). **하루 ×3**(270초/일, 걸음 0.9칸/분)으로 평균 스트레스 76 → 28.5(#159).
6. **화면 표시**: 정보창 "마음에 걸리는 것"(#160), 마음의 말풍선과 새 대사(#161).
7. **굶주림**: 잠든 동안 배고픔 ×0.5·장사꾼 생활비·빈털터리 `Broke` 사실(#162), 자기 식량 먹기(`own`)·식량 남음 할인(#163). 30일 굶주림 11% → 6.7%(치료 뒤 측정 8%).
8. **치료 9b**(#164): L9 치료받기(의무실에 누워 기다림)·L10 치료하기(선택기 `patient`, 실행 `treat`), 빈사는 쓰러져 6시간 안에 치료를 시작해야 산다(새 빈사마다 치료할 수 있는 사람을 한 번 깨움), 중상은 **사용자 결정**대로 미치료 매일 30% 사망 판정(6일 버티면 경상) · 치료 뒤 고비 max(5%, 30% − 치유 기술 × 2.5%p). 사망/런 0.65 → 2.5(명세 목표 2~4).
9. **부상 화면**(#165): 카드 고민 줄·정보창에 부상 상태("빈사 · 쓰러짐 — 6시간 안에 치료해야 산다" 등), 빈사의 "지금: 쓰러짐", 대상 이름("치료하기 · 엘라"), 부상 말풍선. **치료 자세**(#166): 바로 곁 1.5칸, 3D 동작 `treat` → 무릎 꿇은 `Pray`.

### 3-3. 최근 측정 (기본 봇 20시드 × 30일, #164 뒤)
| 지표 | 값 |
|---|---|
| 평균 스트레스 | 31.1 (목표 25~45) |
| 사망/런 · 상처로 죽음 | 2.5 · 1.15 |
| 함락 | 4/20 |
| 굶주림 `hunger_critical` | 8% |
| 고립감 `social_critical` | 약 25% (목표 20% 이하) |
| 생활 태업/런 | 5.6 |

## 4. 다음 할 일 (우선순위 제안, 사용자와 확인하고 시작)
### 4-1. 리엘 3D 모델 리그 점검 (진행하다 멈춤)
- 증상: 캡처마다 리엘(엘프·청년·남성·병사)만 같은 자세로 서 있다. 로그상 치료 동작은 `Pray`로 골라지고(`[Main3D] 치료 자세: 치유사 클립=Pray`), 같은 장면의 알버트·엘라는 클립대로 움직인다. → 리엘 모델(VARCO + AI 리깅)이 Humanoid 클립을 재생하지 못하는 것으로 보인다(아직 확인 전).
- 할 일: 메뉴 `Talehold/Main3D/리그 점검`(`Tools/Editor/DioramaTools.Main3DRig.cs`, 배치모드 `RigCheckMain3D`)으로 리엘과 다른 11명을 점검 → 아바타·임포트 설정·컨트롤러 확인 → 고친 뒤 `-stageInjury` 캡처로 무릎 꿇은 치료 장면 확인. 다른 모델에도 같은 문제가 있는지 함께 본다. 에셋을 새로 만들어야 하면 비용을 먼저 묻는다.
- 브랜치 이름 후보: `art/riel-rig`.

### 4-2. 부상의 나머지 (03 3.9)
- 작업 효율(경상 ×0.9, 중상 ×0.5), 영구 부상(중상 24시간 미치료 30%, 빈사에서 살아나면 25%: 능력치 −1~3과 특성 "다리를 저는" 등).
- 굶주림이 6.7 → 8%로 조금 오른 까닭(치료 행동이 시간을 쓰는지)도 함께 본다.

### 4-3. 고립감 25% → 20% 이하 (18.4 단계 3)
- `pleasant_chat`(즐거운 대화 +5)은 정의만 있고 잡담에 연결되지 않았다. 함께 일하며 대화. 엑셀 먼저.

### 4-4. 그 밖의 후보
- 9c 탈영, 14b 불만 표출 상호작용, 17장 단계 5(검증 도구·설계 필드), 화면 3단계(의도 표시)·4단계(렌즈).
- 선술집 주인의 구조적 가난(술 수요가 적다): 지금은 빈털터리 사실로 드러내고 직무 손잡이에 맡긴다.
- 11 Q27(8배속), 소리·메인 메뉴·설정, 알림 카드 잘림·식량 판 겹침 UI 버그.
- 활동으로 장소 찾기(15.3 2단계), 조립 건물 넓히기(4차 인계의 4-1·4-2).

## 5. 참고 위치 한눈에
| 무엇 | 어디 |
|------|------|
| 작업 규칙 | `CLAUDE.md` |
| 사건 설계 원본 | `docs/design/talehold-events.xlsx`(시트: 읽는 법·상태 변수·성격·사건 목록·스트레스 예산·손잡이·고리 점검), 명세 17·18장 |
| 생활 AI | `Sim/AI/`(`DecisionSystem`, `LifeActions`, `TargetSelection`, `Treatment`, `Grievance`, `Burden`, `MotiveEffects`, `LifeGateContext`, `CharacterInputs`), `actions.json`, 명세 04 |
| 동기 | `Sim/Characters/Motives.cs`·`MotiveSystem.cs`, `motives.json`, 04 4.15 |
| 부상·치료 | `Sim/Combat/Aftermath.cs`(`Injure`·`InjurySystem`), `Sim/AI/Treatment.cs`, `balance.json` `treatment`, 03 3.9 |
| 경제·식사 | `Sim/Economy/`(`EconomyState`, `Market`, `ProductionSystem`, `BrokeWatch`, `Payroll`), `economy.json`, 13장 |
| 상호작용 | `Sim/Social/Interactions.cs`, `interactions.json`, `lines/interactions.json`, 05장 |
| 헤드리스 | `Sim/Run/HeadlessRun.cs`(지표), 도구 `Tools/HeadlessRunner` |
| 정보창·카드·말풍선 | `View/Info/ResidentInfo.cs`·`InfoPanel.cs`, `View/Ui/HudModels.cs`·`GameHud.Card.cs`, `View/Bubbles/`, `balance.json` `bubbles.facts`, 07장 |
| Main3D | `View/Main3D/`(`Main3DResidents` 등), `view3d.json`, 도구 `Tools/Editor/DioramaTools.Main3D*.cs`, 기록 `docs/art/main3d.md` |
| 동작 | `motions.json`(2D), `view3d.json` `clips`(3D), 명세 09·09-resident-motion-3d |
| 에셋 출처 | `docs/art/asset-sources.csv` |

## 6. 에셋 만드는 법 (사용자 지시)
- **3D 모델**: ChatGPT(Chrome의 기존 대화 "질감 그리기")에 원안을 그리게 함 → `docs/art/concepts/main3d/...` → VARCO 3D `3D 생성`(폴리곤 3000, 텍스처 1K, 200포인트) → FBX를 `Assets/Art3D/Trial2/...` → `BuildMain3D`. **새 재질 파일도 커밋**. 옆을 정면으로 만든 모델은 `view3d.json` `modelYawFix`.
- **동작**: Mixamo(사용자 계정이 Chrome에 로그인됨) → FBX Binary · Without Skin · 30fps → `ImportVarcoMotions`. 구간은 `start`·`end`·`pingPong`.
- 외부 사이트에서 새로 만들거나 내려받기 전에는 사용자에게 먼저 묻는다(비용·라이선스 확인).

## 7. 첫 응답에서 할 일
1. `git status`·`git log --oneline -3`·`gh pr list`로 main이 e58015d 이후인지, 열린 PR이 있는지 확인한다.
2. 3-2·3-3과 4장을 한국어로 짧게 되짚고, **4-1(리엘 리그 점검)부터 이어갈지, 다른 후보를 먼저 할지** 사용자에게 묻는다.
