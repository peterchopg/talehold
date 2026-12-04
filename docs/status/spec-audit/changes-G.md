# 명세 점검 G — 고친 것 (2026-12-04)

브랜치 `docs/spec-review-1`, 커밋하지 않음. 고친 파일: 07·08 + 11(Q58·Q60에 덧붙임, 새 Q 없음) + 참조만 고친 22(6줄·260줄). 06·14 본문, 데이터 JSON·코드·`strings/ko.json`·CLAUDE.md는 손대지 않았다.
확인한 구현: Command 등록 전체(`Register<>` Grep, `BattleCommand` 클래스), `OutdoorGathering.cs`·`OutdoorGathering.Area.cs`(`PostContract`·`CheckContract`·`CheckCancelContract`·`MarketOrderArea`), `FortressMap.cs`(`ClearSceneryCommand`), `RunState.cs`(`Acknowledge`·`RunPhase`), `SimRunner.cs`(`World`·`Hold`·`Paused`), `Hold` 호출부 4곳(`InfoPanel`·`JobBoardPanel`·`FacilityBoardPanel`·`Main3DPlacementMode`), `DeploymentPanel`(`Paused`), `InfoPanel.Tab`·줄 종류, `NotificationFeed`, `GameHud`(장원/도트 분기), `TopBar`, OnGUI 사용처(배치 편집 모드뿐), `DataLoader.LoadOrder`·로더 등록, `DataLoaderTests`·`GoldenSeedTests`, 두 asmdef, `StateHasher`(FNV-1a, 정규 덤프), `StoryScenes`·`StoryletSystem`(Rng 사용처), `HeadlessRun`(봇 Command), `DebugDateTool`·`MarkDebugUsed` 사용처, `ChronicleArchive.DefaultDir`, `GameSettings`(자동 일시정지 문턱), 키 입력(`B`·`J`·`F`·`Tab`만 있음), 데이터 `id` 추출(jobs·interactions·enemies·policies·motives·facilities), `ko.json`(난이도·화면·재화·감정·장소 이름), `storylets/w6.json` `rest_request`, 실제 폴더 목록.

## 항목별

| 항목 | 고친 곳 / 무엇을 무엇으로 |
|---|---|
| G-1 | 7.11 표에 `SetGatherArea`·`PostTimberContract`·`CancelTimberContract`·`ClearScenery` 네 행(인자·가능한 상태·거절 키를 코드 순서대로). `PostTimberContract`는 구역 `market`이면 물품 매입 의뢰라는 것도 행에 적음. 양쪽 대조: 코드에 있고 표에 없는 Command는 이 넷과 `DebugMove`(08 8.10 표에 있음 → 7.11 아래 "디버그 Command는 08 8.10" 한 줄) |
| G-2 | 7.11 표에 "상태" 열(구현/미구현(계획)/—)과 열 설명 한 줄. 미구현: `SetTraining`·`SetTrainingPartner`·`AssignBed`·`OrderCraft`·`MerchantTrade`·`EquipGear`/`EquipAbility`·`Exile`. `StartRun` 행 → "Command가 아니다. View의 `SimRunner.StartRun`이 `NewRun.Create`를 부른다. 런 설정은 8.8". `OrderBuild`/`OrderUpgrade` 갈래 인자 → "미구현(계획, 16.14 단계 10)". 7.5 표 `OrderCraft`·`MerchantTrade`에도 표시. 22.6줄 "Command는 이미 있다(… `StartRun`)" → "`StartRun`은 Command가 아니라 View의 `SimRunner.StartRun`", 22.260줄 "런 준비 → `StartRun`(View 호출, 아래 줄)" |
| G-3 | 코드: View는 `SimRunner.World`를 직접 읽고 `World.Enqueue`로 Command, `World.Events.Subscribe`로 사실 묶음을 받는다. 8.2 그림 "ISimView로 상태를 읽고" → "World를 읽고", 8.2 글머리에 지금 방식 한 줄 + `ISimView`·`ISimQuery` 줄 앞에 "미구현(계획)". 7.5 직무 보드·예상 영향 미리보기의 `ISimQuery`에 "미구현(계획)"과 지금 방식(`JobBoardModel.Hint`가 `Character`를 직접 읽음). 7.16 `UIRouter` 줄 뒤 "미구현(계획) … 지금 패널은 `SimRunner.World`를 직접 읽고 `GameHud`가 패널을 붙들어 연다". 14장 64줄 `ISimQuery`는 안 건드림(아래 보고) |
| G-4·G-5 | 8.6 정식 ID 표: 직무 `handyman` 잡역 추가 / 시설 `keep` 성채 → 성, `storehouse` 창고·`workshop` 목공소·`barracks` 병영·`armory` 무기고·`shrine` 사당 추가, `gather_site` → "미구현(계획)" / 재화 `meal` 식사 → 끼니 / 감정 `anxious`·`angry`·`sad` → `anxiety`·`anger`·`sorrow` / 동기 행 추가(`grudge` 앙금·`worry` 걱정·`grief` 슬픔·`shame` 수치) / 상호작용을 데이터 13개로, `teach`·`drinking`·`joke`·`gift`는 "미구현(계획)" / 적: 3종 구현, `assault`·`commander` "미구현(계획)"(11 Q58 ④) / 정책: `ration` 배급, 미구현(계획): `public_works`(13.9, Q62)·`tax_rate`·`relief`·`work_hours`·`drinking`·`curfew` / 능력 행 "(미구현(계획), `abilities.json` 없음)". 한국어 이름은 `jobs.json`·`interactions.json`·`enemies.json` `name`과 `ko.json`(`place.*`·`emotion.*`·`motive.*`·`item.*`) |
| G-6 | 7.5 W6 화이트박스 직무 보드, 7.8 v1 "열면 일시정지하고, 닫으면 열기 전 상태로 되돌린다" → "7.3 창이 붙드는 멈춤을 따른다", 7.8 W6 UI 3차의 "닫으면 되돌림" 삭제. **7.9 배치 화면(545줄)은 점검과 달리 옛 동작이 맞다**: `DeploymentPanel`은 `Hold`가 아니라 `Paused`를 쓰고 "연 사람이 멈춘 것이 아니었을 때만 다시 흐른다"를 그대로 한다(7.3 216줄과 일치). 그래서 "(직무 보드와 같다)"만 "(창의 붙들기 `Hold`가 아니라 플레이어 일시정지 `Paused`를 쓴다, 7.3)"로 고침 |
| G-7 | 코드: `Hold("placement")`는 `Main3DPlacementMode`(09 9.0.12, F2, 에디터 Play 전용 꾸밈 배치 편집). 7.3 "배치 편집" → "배치 편집 모드(꾸밈 배치, 09 9.0.12, F2, 에디터 전용)". 전투 배치 창은 `Paused`라 216줄과 모순 없음 |
| G-8 | 코드 `InfoPanel.Tab { Overview, Relations, Life }`. 7.8 "탭 5개" → "지금 탭은 3개(개요·관계·인생 기록)", 개요 행에 능력치·숙련도 구획(정보창 개선 2026-12-03)과 "칭호는 미구현(계획)". 능력·장비·능력 탭은 표 끝에 "(미구현(계획))" 행으로 옮겨 남김(장비는 "전투 담당 범위"). 깨진 열(끝의 빈 `|`) 해소 |
| G-9 | 8.12 픽스처: 지금 관행(실데이터 `DataLoader.LoadAll` + `NewRun.Create`/`HeadlessRun.Run`), 데이터 무결성은 `DataLoaderTests.DataIntegrity_StreamingAssetsLoadWithoutErrors`(검증기 시험은 같은 파일에서 실데이터 복사 후 한 파일만 바꿈). `TestWorldBuilder`·`DataIntegrityTests` 원칙은 "미구현(계획)" 줄로 |
| G-10 | 8.5 상태 해시 → "`StateHasher`(`Sim/Run`)가 아래 정규 덤프의 UTF-8 바이트로 FNV-1a 64비트 해시"(코드 `Fnv1a64(UTF8(Dump))`) |
| G-11 | 8.2 표: 테스트 참조 → "Sim, Data, View(순수 C# 모델 시험), uGUI, NUnit", 금지 칸 → "—(Sim 테스트에 MonoBehaviour를 쓰지 않는다)". View 참조에 "TMP(참조만, 쓰지 않음), URP" |
| G-12 | 8.8 이야기 보관소 → "`persistentDataPath/chronicles/{보관 ID}.json` (07 7.10)" |
| G-13 | 코드: `.cs`에 `TMPro` 0건, View asmdef 참조만. 7.1 표 UI → "uGUI(확정) … TextMeshPro는 지금 쓰지 않는다. 미구현(계획)", 글꼴 → "7.12 글꼴". 7.3 W6 2차 테마 "OS 한글 글꼴(정식 글꼴·TMP는 7.1 …)" → "7.12 글꼴". 8.1 UI 행도 같게 |
| G-14 | 8.3을 현행 폴더 구조로(머리에 "2026-12-04 현행"). `Sim`·`Data`·`View`·`Main3D`(에셋)·`Tools/Editor`·`Proto`(Trial2 포함)·`Tests`, `Art/Art3D/Resources`, `Scenes`, `StreamingAssets/Data`(실제 파일: `decor`·`view3d`·`old-growth`·`terrains`·`proto_fronts` 추가, `titles`·`abilities` 뺌), `Tools/agent`. 폴더마다 한 줄. 없는 폴더·이름은 끝 "계획했으나 없는 것" 한 줄(`Sim/AI/Motives`·`Social/Loans`·`Events/Scenes`·`Query`·`RunFactory`·`DefLoader`·`View/Camera`·`Audio`·Editor 밖 Tools·`titles`·`abilities`). "(8.13)" → 8.14 |
| G-15 | 8.6 로딩 1번 → "순서는 `DataLoader.LoadOrder`가 정한다 — 코드가 정본(데이터 해시가 읽는 순서에 기댄다). `abilities.json`·`titles.json`은 파일과 로더가 없다(미구현(계획)). `view3d.json`은 읽지 않는다(View 전용)". 2번 "이미 구현된 `JsonData`" → "`DataLoader`가 파일마다 `JsonData`로" |
| G-16 | 코드: 디버그 도구 `DebugDateTool`(` / F11, `View/BattleProto`, Main3D에 붙음)은 Command 없이 `RunState.MarkDebugUsed`를 부른다. Command는 `DebugMove`뿐(수락 시 `MarkDebugUsed`). 8.10: 지금 있는 것 한 줄, 패널 기능 5줄에 "미구현(계획)", "디버그 조작도 Command로" → 원칙 + 지금 사실, 연대기 표시는 "미구현(계획)"(View에서 `DebugUsed`를 읽는 곳은 디버그 도구뿐). 표 `DebugAddMotive`·`DebugStartStorylet` "미구현(계획)". 352줄 → "만들었다(기록). 지금은 … 디버그 이동으로 남아 있다". 8.6 핫 리로드 "미구현(계획)". 7.15 `~` 행 → "~ (` 또는 F11) 디버그 도구 (지금은 날짜·웨이브로 건너뛰기, 08 8.10)" |
| G-17 | 8.9 봇 표 `planner` "(설계, 미구현(계획), 10 W9)", 지표 표 두 봇 첫 체불일에 "`planner`는 미구현(계획)" |
| G-18 | 코드 `GameSettings.autoPauseMin`(문턱 하나). 7.7 "중요도별로 켜고 끌 수 있다" → "자동 일시정지 문턱을 고른다: 끔/3 이상/4 이상(기본)/5만(7.14). 위 표의 켬·끔은 기본 문턱과 같다", "4× 속도에서" → "4× 또는 2× 속도에서". 7.14 표 글자 크기 "80~140%" → "80~120%. 140%까지는 1차 구현 규칙의 조건이 생기면" |
| G-19 | 7.8 지시 영역 머리에 "미구현(계획). 지금 손잡이는 7.3 Main3D 2층 주민 카드 표의 행동 칸 … `AssignBed`·`SetTraining`·`SetTrainingPartner`는 Command가 없다" |
| G-20 | 코드 `NotificationFeed.Add`를 확인해 7.3 알림 피드 구현 규칙의 글머리 4개를 번호 목록 하나(1 최소 중요도 → 2 같은 문구 키 묶기(강조 칸 포함, `ungrouped` 제외, 그 칸의 마지막 사실과 60분) → 3 맨 위 칸과 type·subType 묶기(둘 다 강조 미만) → 4 새 칸·30칸 → 5 묶인 칸 표시·중요도·강조 → 6 묶인 문구 키)로. 중복된 `highlightImportance` 3 서술은 하나로. 241줄(설계) 끝에 "(같은 문구 키는 중요도와 상관없이 묶는다, 아래 구현 규칙 2)" |
| G-21 | 7.2 표 배치 화면 7.8 → 7.9, 엔딩·연대기 7.9 → 7.10 |
| G-22 | 아래 "G-22 표시" 참고 |
| G-23 | 07 안은 이미 "이야기·성주·냉혹"으로 통일돼 있어 고칠 곳 없음(`ko.json`에는 `front.setup.difficulty` "성주"만 있다). 06 6.14 단계 12 "쉬움·보통·어려움"은 11 Q60에 덧붙임 |
| G-24 | 코드: `StoryScenes`는 난수를 쓰지 않고, 배역은 `StoryletSystem`이 `Events` 스트림으로 묶은 것을 그대로 받는다. 8.5 → "자리 고르기·동기 가산은 난수를 쓰지 않는다" / "이야기 장면(17.13)은 스토리렛이 `Events` 스트림으로 묶은 배역을 그대로 쓰고, 장면을 시작할 때는 난수를 쓰지 않는다(`StoryScenes`)" 두 줄 |
| G-25 | 8.14는 이미 가리킴 표(2026-12-04)이고 가리키는 파일이 모두 있음(`Tools/agent/check_rules.py`, `docs/process/*`, `.claude/rules`, `STATUS.md`). 남은 불일치: 7.11 "(CLAUDE.md 원칙 1)" → "(CLAUDE.md 코드 규칙 8)". 8.13 실험·충돌 줄의 `Main.unity` → 시작 장면 `Main3D.unity` |
| G-26 | 코드 `InfoPanel`이 기분·피로·욕구·충성·스트레스 수치를 막대 옆에 바로 그림. 7.4 라벨표 아래 "지금 정보창(3층)은 … 수치를 막대 옆에 바로 보인다. 라벨만 보이는 곳은 1층·2층 카드". 7.8 v1 455줄 → "정보창은 충성·스트레스를 막대 + 수치로 보인다(7.4. 라벨은 2층 카드에 있다, `balance.hud.stressBands`·`loyaltyBands`)" |
| G-27 | 절은 옮기지 않음. "(4단계)" → "(19.8 단계 4)". "주민이 세부 정보에 마우스를 올리면" → "플레이어가". "목재 납품 의뢰 명령"·"취소 명령" → `PostTimberContract`·`CancelTimberContract`(7.11). "물품 매입 의뢰" → "(`PostTimberContract`, 구역 `market`, 7.11)"(점검은 Command를 못 찾았다고 했지만 `MarketOrderArea = "market"`인 같은 Command다). 뜻이 두 가지로 읽히는 문장은 보고만 |
| G-28 | 7.6 결정 창 그림을 `storylets/w6.json` `rest_request`(urgency `request`, 24시간, 기본 선택 `deny`)로: 머리 `story.rest_request`, 본문 `.prompt`, ① `.grant` "쉬게 해 준다"(자유·생존 +, 질서 −, 스트레스 −15·오락 욕구 +40) ② `.deny` "지금은 일손이 필요하다"(질서 +, 스트레스 +5·충성 −3), "답하지 않으면 → 지금은 일손이 필요하다". 주민 이름은 예시 |
| G-29 | 8.3 "(8.13)" → 8.14(G-14). 7.5 "16.11 구현 규칙 단계 9a"는 **점검이 틀림**: 16.11 안에 "구현 규칙 (단계 9a: 맵 다시 그리기·시설 보드)"가 있어 맞는 참조라 그대로. 7.3 "04 단계 9b" → "04 4.16 단계 9b". 장 번호 표기 섞임("12 문서"·"3.11" 등)은 문체라 그대로 |
| G-30 | 7.15: `B` 시설 보드 행 추가, `F` "따라가기" → "시점 고정 (7.3 카메라)", `R`·`P`·`L`·`I`·`K`·`V`에 "미구현(계획)"(코드에 키 입력 없음. `I`는 "지금은 명령 메달·알림 열을 누른다") |
| G-31 | `ko.json`에 기준이 있는 것만: 7.8 "주민 상세창 개선" → "정보창 개선"(부관 문구가 "정보창"). 08 "훈련소" → 훈련장, "밭"(시설) → 농장(8.9 짓는 순서), `keep` 성채 → 성. 나머지는 아래 "물어야 할 화면 이름 묶음" |
| G-32 | 8.4 맵 그리드 → "고정 요새 64×64, 영지 지형 크기는 19.8. 기록: 맵 v2는 48×48". 8.4 "이전 기록:" → "(기록, 하루 90초 시절)". 8.9 "중간발표 때 …" 앞 "(기록, 2026-11 계획)", 7.16 "중간발표 범위" 앞 "(기록, 10.2 옛 주차 계획)", 8.13 CI "중간발표 뒤 필요하면" → "필요하면(처음 계획은 중간발표 뒤, 기록)". 8.1 "2D 대안" 앞 "(기록)". 8.9 `basic` 봇 규칙 3(정찰)·4(비축)·5(망루) "미구현(계획)"(`HeadlessRun`이 보내는 Command는 `AssignJob`·`OrderBuild`·`OrderStockpile`(자재)·`OrderUpgrade`(builder)·`ChooseDecision`·`MoveSquad`뿐). 7.3 지켜보기 핀·렌즈, 7.5 관계도·정책·요새 현황·기록·상인 거래 화면에 "미구현(계획)"(View에 클래스·키 없음) |
| 넘어온 것: 묘지 | 8.4 단계 4 "(16.5 묘지, 미구현(계획), 16.14 단계 11)" |
| 넘어온 것: `lend` | 8.4 단계 2 "빌린 돈 기한 검사(13.7, 미구현(계획))", 단계 4 "빌려주기·갚기는 미구현(계획)", 8.5 `Social` 스트림 "빌려주기는 미구현(계획)", 8.9 지표 "빌려주기 미구현(계획)", 8.3 "계획했으나 없는 것"에 `Social/Loans`. 07에는 `lend`가 없다 |
| 넘어온 것: 이름 | 07 7.3 렌즈 관계 선 "절친·라이벌·서먹함·원수" → "단짝·맞수·어색함·숙적". 7.13 "포구" → "나루"(두 곳). 08 "훈련소" → 훈련장(남은 1곳), 8.9 "식사 가격" → "끼니 가격". "식사 방법별 횟수"(행위)는 그대로 |
| 넘어온 것: 화면 이름 대응 | 아래 "물어야 할 화면 이름 묶음" |

### G-22 표시 (View 코드로 확인한 것만)

- 7.3 맨 위 그림: "기록(첫 설계 그림). 지금 화면은 아래 W6 UI 2차와 Main3D 장원 HUD 구현 규칙".
- 7.3 W6 UI 2차: "현행(Main3D·도트 공용: 상단 바·최근 소식·명령·시간·장소 이름표). 주민 표·아래 가운데 카드는 기록(도트 `Main.unity` 전용). 그림과 'IMGUI 그대로' 글머리는 기록(지금 IMGUI 창은 없다)"(`GameHud`의 `Estate` 분기, OnGUI는 배치 편집 모드뿐), 첫 문장 앞 "(기록)".
- 7.3 상단 바 표: "기록(첫 설계 표) … 📥 알림함 칸·🧳 상인 아이콘·금고 장부 툴팁은 미구현(계획)".
- 7.3 초상화 목록 W4 "화이트박스는 좌측 IMGUI 패널로 그리고" 앞 "(기록)".
- 7.5 W6 화이트박스 직무 보드, 7.6 화이트박스 결정 창·알림함, 7.9 화이트박스 전투: "IMGUI 모양은 기록. 동작 규칙은 지금도 쓴다(아래 W6 UI 3차)".
- Main3D 장원 HUD 소절(1층·2층·식량 판·마우스 올림 등)은 제목에 이미 "Main3D"가 있어 따로 붙이지 않았다.

## 11에 넘긴 것 (새 Q 없음)

- Q58에 ④ 08 8.6 적 행 `assault`·`commander` 미구현 표시, ⑤ 06 6.5 "(`StartRun`, 07 7.11)" — `StartRun`은 Command가 아님. 기본안 ④ 두 적이 들어오면 표시를 뗀다 ⑤ "(런 설정, 08 8.8)".
- Q60에 06 6.14 단계 12 정보 난이도 "쉬움·보통·어려움" ↔ "이야기·성주·냉혹". 관련 장에 6.14 추가.

## 점검이 틀렸거나 바뀐 것

- G-6: 7.9 배치 화면의 "닫으면 연 사람이 멈춘 것이 아니었을 때만 다시 흐른다"는 지금 코드(`DeploymentPanel`, `Paused`)와 맞다. 틀린 것은 "(직무 보드와 같다)"뿐이었다.
- G-29: 7.5 "16.11 구현 규칙 단계 9a"는 맞는 참조다(16.11에 그 구현 규칙이 있다).
- G-27: "물품 매입 의뢰"에 해당하는 Command가 있다 — `PostTimberContract`의 구역 `market`.
- G-23: 07에는 고칠 곳이 없었다(이미 통일).
- G-15: 코드 순서는 명세와 거의 같았다(다른 점: `decor.json`·`placement-overrides.json`이 furniture 뒤, maps 앞에 있음). 지시대로 "코드가 정본"으로 줄였다.

## 안 고친 것 (보고만, 또는 확인 못 함)

- 14장 64줄 "부관의 말은 … `ISimQuery`에서 만든다" — `ISimQuery`는 없다(캠페인 담당, 지시대로 안 건드림).
- G-27 뜻이 두 가지로 읽히는 문장: 7.16 뒤 "선택 대상의 작업 상태" 785줄 "현재 수분이 남은 게임 시간 또는 물 대기·수확 가능 상태"(수분이 남은 시간인지, 남은 수분인지), "장터에서 비축 구매" 797줄 "진행 중 의뢰는 한 건이다"(코드는 요새 전체에 `Contract` 하나 — 목재 납품과 물품 매입을 합쳐 한 건). 791줄 `SetGatherArea`·`PostTimberContract` 등은 뒤에 Command 접미어 없이 백틱도 없음(문체).
- G-22에서 확인하지 못해 표시하지 않은 소절: 7.9 배치 화면 설계 글머리·전투 HUD(전투 담당, 전투 화면 구현 범위 미확인), 7.10 연대기 책 설계 표(일부만 구현: 삽화 소품 겹치기·책 넘기기 소리 등), 7.13 W6 1차 "지금 화이트박스에 있는 화면만 가리킨다", 7.14 설정 표, 7.7 표의 효과음·카메라 열, 7.4 표의 관계·체력·잠재력·명성 행.
- G-32: 7.10 "장마다 큰 일"(22.8의 장인지 책의 장인지), 7.2 `Prologue`~`BattleResult` 범위 표기, 8.9 "규칙 0"이 번호 목록 1~9 밖에 있음과 규칙 5와의 관계(규칙 5에 미구현만 표시), 8.4 의사코드 `view.Sync(sim.View)`(의사코드라 그대로). 7.3 "최근 6개" ↔ 그림 "최근 소식 (5)"는 그림의 (5)가 예시 개수라 모순 아님.
- 8.2 어셈블리 표에 `Talehold.Proto`·`Talehold.Tools.Editor`가 없다(보완이라 안 함).
- 8.6 재화 행에 데이터 품목 `fruit`(나무 열매, `item.fruit`) 등이 없다(보완이라 안 함). 정책 `drinking`과 상호작용 `drinking`이 ID가 겹친다(둘 다 미구현 표시만).
- 8.9 규칙 7(배치): 봇은 `SaveDeployment`를 보내지 않고 러너가 기본 계획으로 확정한다. 기본 계획(06 6.5)이 규칙 7과 같은지 확인하지 못해 표시하지 않음.
- 장 번호 표기 섞임(07 7.1 "12 문서", "3.11" 등) — 문체.

## 물어야 할 화면 이름 묶음 (G-31, 기준 문자열이 없거나 갈림)

| 같은 화면 | 명세에서 쓰는 이름 | `ko.json` |
|---|---|---|
| 시설 짓기·강화 보드 | 시설 보드(07·16·19) / 시설 판(07 7.3·7.13, 23.10) / 지형 시설 보드(07 7.11) | `facilities.title` "시설", `hud.cmd.facilities` "시설", 부관 문구 "시설 판" |
| 알림 목록 | 알림 피드 / 최근 소식 / 소식 판 / 알림 목록 | `feed.title` "알림", `hud.feed.title` "최근 소식", `hud.alert.news` "소식 · 안 읽은 n건" |
| 새 소식 팝업 | 소식 쪽지 / 토스트(7.11) | 없음 |
| 장터 | 장터 / 시장 | `place.market` "시장", `board.title` "장터 게시판", `market.shop` "장터 거래" |
| 직무 화면 | 직무 보드 / 직무 배치 | `jobs.title` "직무 보드", `hud.cmd.jobs` "직무 배치" |
| 정보창 | 정보창 / 주민 정보 | 명령 메달 `hud.cmd.info` "주민 정보", 부관 문구 "정보창" (명세는 "정보창"으로 통일함) |

(구역/분대, 성주/영주/플레이어, 런/판, 주민/캐릭터는 지시대로 건드리지 않음.)

## 추가 반영 (화면 이름 사용자 결정 2026-12-04)

위 표는 결정이 났다: 시설 보드 · 알림 피드(화면 제목 "최근 소식"은 인용 한 번) · 시장(`market`, "장터"는 화면 이름 "장터 게시판"·"장터 거래"와 인용에만) · 직무 보드(단추 "직무 배치"는 인용) · 소식 쪽지. 범위는 `docs/spec` 전체(06·14 제외). README "건별 결정"에 네 줄, 11에 Q66(문자열 정리, 2단계)을 올렸다.

| 장 | 고친 곳 | 무엇 |
|---|---|---|
| 04 | 2 | "13.6 장터" → "13.6 시장"(L17 행, `self.stallOwner`) |
| 05 | 2 | "장터의 `Vending`", "13.6 장터 단계 15" → 시장 |
| 07 | 16 | 시설 판 → 시설 보드(177·220·297·723줄), "지형 시설 보드" → 시설 보드(7.11 `OrderTerrainWork`), "최근 소식"·"소식 판"·"알림 목록" → 알림 피드(69·88·103·104·109·717·724줄. 88줄에 화면 제목 "최근 소식" 인용), 명령 "직무 배치(J)" → "직무 보드(J, 단추 문구 "직무 배치")", 절 제목 "장터에서 비축 구매" → "시장에서 비축 구매"와 본문 2곳 |
| 08 | 2 | "13.6 장터" → 13.6 시장(8.4 16:00, 8.6 행동 ID) |
| 09 | 2 | 아이콘 표 "최근 소식 판 머리" → 알림 피드 머리, "직무 배치 명령" → 직무 보드 명령 |
| 11 | 6 + Q66 | Q33·Q34·Q35의 "장터 단계·장터 사건·장터의 상인 마차" → 시장 |
| 13 | 17 | 시설 판(B) → 시설 보드(B), 13.6 소절 제목 "장터 — 자리·모습·운영" → "시장 — 자리·모습·운영"(가리키는 "아래 장터 절"도), "왜 시장인가", "넓은 시장"(2), 시장 사건 1·2·빈도, 시장 수다(2), "시장이 붐빌수록", 13.14 소절 제목 "장터 1" → "시장 1"과 단계 표 15·16, "시장 매출·공고" |
| 15 | 1 | 실내 대상 목록 "…훈련장·광장" → 시장 |
| 16 | 8 | "성·시장 광장" → 성·시장(19·22·87줄), 사교 시설 "시장 광장" → 시장, 사교 중심 "광장·식당·선술집 … 광장까지" → 시장, 맵 표 "시장 광장 `[27,39,11,10]`" → 시장, "(장터 설계: 13.6 장터" → 시장, "13.6 장보기·장터" → 시장 |
| 23 | 8 | 시설 판 → 시설 보드(단계 7 두 곳, 단계 10), "장터 자재·장터 물량" → 시장, "광장 고정이라" → "시장 자리가 고정이라", "성·광장(고정)"·"성·광장처럼" → 성·시장 |

합계 64곳(10개 장). 절 제목 3개(07 "시장에서 비축 구매", 13 "시장 — 자리·모습·운영", 13 "시장 1 …")를 바꿨고, 그 제목을 가리키는 곳("13.6 장터" 6곳, "아래 장터 절", README 2단계 줄)도 고쳤다.

### 뜻이 애매해 남긴 곳

- 07 676줄 "View는 이를 토스트로 띄운다"(Command 거절 이유) — 코드의 소식 쪽지(`HudToasts`)는 알림 피드 칸만 띄우고 거절 이유는 띄우지 않는다. 소식 쪽지로 바꾸면 틀린 말이 된다.
- 07 75·80줄 W6 그림(기록) 속 "최근 소식 (5)"·"직무 배치 J" — 그림 속 화면 문구.
- "광장"을 공간으로 쓴 곳: 13 217·223·225·228·229·233·250·327줄, 15 22·152줄, 16 38줄 셋째 칸 "성 앞 광장"·68줄 행 이름 "광장"·120줄 "(fixed, 광장)"·193줄, 22 136·137줄(프롤로그 카메라), 23 63줄 "광장 자체가 고정 자리다", 09 409·420·505·506·1058줄(`spawn` 광장·분수), 09 318줄 "시장(광장)".
- 기록이라 남긴 곳: 09 132줄 "광장·식당·선술집을 한가운데에"(옛 맵 배치 원칙인지 확인 못 함), 13 589·591줄(W3 화이트박스 "광장 둘레로 모음"), 16 421줄(처음 완료 기준 "광장까지 10칸").
- "직무 배치"를 화면이 아니라 직무를 맡기는 행위로 쓴 곳(02·03·04·05·12·13·16·17·18·22·23, 07 699줄)은 그대로.
- 범위 밖: `docs/art/main3d.md` 168줄 "소식 판" 두 곳.
