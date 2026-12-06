# 08. 기술 아키텍처

## 8.1 스택

| 항목 | 선택 | 비고 |
|------|------|------|
| 엔진 | Unity 6.3 LTS (6000.3.28f1) | |
| 렌더 | URP Universal Renderer, 실시간 3D 마을과 리깅 주민. 후처리는 SSAO·LUT 중심, 블룸·심도 흐림은 약하게(09 §9.0.3) | Sim 격자·활동을 View가 읽는다. 도트 화면은 기존 기능 비교용이다(09 §9.0). |
| 맵 | Sim 격자 → 3D 모듈 배치(`View/World3D`). 클릭은 카메라 광선 → 바닥 평면 → 타일 | (기록) 2D 대안: Tilemap *Isometric Z as Y*, Custom Axis (0, 1, 0) 정렬 |
| 캐릭터 애니메이션 | **Unity Humanoid Animator**: 바탕 몸 3종이 같은 클립 공유, 나르기·들기는 상체 층, 소품은 손 뼈 소켓 (09 9.0.4·9.0.5) | 옛 설계(2D Animation + PSD 페이퍼돌, 09 9.2)는 쓰지 않음 |
| 3D 가져오기 | FBX(Unity 기본). VARCO가 GLB만 내보내면 glTFast(`com.unity.cloud.gltfast`) | 09 9.0.9 |
| 데이터 | JSON (`com.unity.nuget.newtonsoft-json`) | LLM이 쓰고 사람이 diff 보기 쉬움 |
| UI | uGUI (확정) | 월드 공간 UI 포함 전부 uGUI. 07 문서. TextMeshPro는 지금 쓰지 않는다(미구현(계획), 07 7.1). 글꼴은 07 7.12 |
| 입력 | Input System 패키지 | |
| 테스트 | Unity Test Framework (EditMode) | 시뮬레이션 로직 위주 |
| 버전 관리 | Git + Git LFS (이미지·오디오) | `.gitattributes`에 png/psd/wav/ogg LFS 지정 |

## 8.2 가장 중요한 원칙: 시뮬레이션과 화면의 분리

```
┌──────────────────────────────┐
│ Talehold.View (MonoBehaviour)  │  렌더, 애니메이션, UI, 입력, 카메라, 사운드
│   - World를 읽고 그림(8.2 아래)   │
│   - 입력을 Command로 변환         │
└───────┬───────────────┬──────┘
        │ 읽기·Command·구독 │ 정의·텍스트 읽기
┌───────▼──────────┐    │
│ Talehold.Sim      │    │       시간, 캐릭터, AI, 관계, 사건, 경제, 전투, 로그
│  (순수 C#, 결정론) │    │
└───────┬──────────┘    │
        │ 정의 참조       │
┌───────▼───────────────▼──────┐
│ Talehold.Data                  │  JSON → 불변 정의 객체, 검증기, 저장 DTO 직렬화, 텍스트 테이블
└──────────────────────────────┘
```

| 어셈블리 | 참조 | 금지 |
|----------|------|------|
| `Talehold.Data` | Newtonsoft.Json | UnityEngine (`noEngineReferences`), Sim |
| `Talehold.Sim` | Data | UnityEngine (`noEngineReferences`), Newtonsoft |
| `Talehold.View` | Sim, Data, Input System, uGUI, TMP(참조만, 쓰지 않음), URP | — |
| `Talehold.Tests.EditMode` | Sim, Data, View(순수 C# 모델 시험), uGUI, NUnit | — (Sim 테스트에 MonoBehaviour를 쓰지 않는다) |

- View는 Sim을 **읽기만** 한다. 상태 변경은 반드시 `Command`를 통해 Sim에 전달한다. 전체 목록은 07 7.11.
- 지금 View는 `SimRunner.World`(Sim의 `World`)를 직접 읽고, `World.Enqueue`로 Command를 넣고, `World.Events.Subscribe`로 틱 끝 사실 묶음을 받는다. 화면 계산은 View 어셈블리의 순수 C# 모델이 한다.
- 미구현(계획): View가 쓰는 Sim 인터페이스를 두 가지로 나눈다: 상태를 읽는 `ISimView`(읽기 전용), 상태를 바꾸지 않는 가정 계산(예상 영향, 거부 위험)을 하는 `ISimQuery`.
- 수학 타입은 Sim 내부에 자체 `Int2`/`Vec2`를 둔다(Unity 타입 의존 회피).
- Sim은 **단일 스레드**다. View의 메인 스레드에서 `Tick()`을 부르고, 같은 프레임 안에서 읽는다.

## 8.3 폴더 구조

> 2026-12-04 현행(실제 폴더를 2~3단계 깊이까지 옮겨 적음). 처음 쓴 목표 구조와 다른 곳은 아래 "계획했으나 없는 것"에 모았다.

```
Assets/
  Talehold/
    Sim/                    (Talehold.Sim.asmdef, noEngineReferences)
      Core/                 World, SimClock, Rng, Commands, EventBus, Ids, TickPipeline
      Characters/           캐릭터·생성·시작 주민·기억·기분 요인·동기(04 4.15)·일과·기술 성장·특성 규칙·영웅
      AI/                   Utility 점수·결정, 생활 행동 실행, DecisionTrace, 태업·탈영·치료
      Social/               관계, 상호작용, 수동 상호작용, 대사, 요새 지표
      Events/               스토리렛, 스토리텔러, 결정, 이야기 장면(StoryScenes, 17.13)
        Dsl/                DSL 평가기 (05 5.7)
      Combat/               전투 시뮬레이션·배치·전투 Command (전투 담당)
      Fortress/             맵, 길찾기, 시설·공사·이전(FacilityOrders), 이동
      Economy/              금고·지갑·창고·시장·생산·급여·농장·채집·지형 작업 (13장)
      Run/                  RunState(단계), NewRun(런 만들기), Chapters, HeadlessRun, StateHasher, 지형 생성
      Log/                  EventLog, LogEntry, Ledger, SourceRef, 임계값 검사 (12장)
      Save/                 SaveBuilder (Sim 상태 ↔ SaveData DTO)
    Data/                   (Talehold.Data.asmdef)
      Defs/                 정의 클래스 (TraitDef, ActionDef ...)
      Loading/              JsonData, DataLoader, Validator, MapComposer, DecorPlanner 등
      Dsl/                  DSL 토큰·파서·식 트리·어휘 검사 (05 5.7)
      Save/                 SaveData DTO, SaveSerializer
      Text/                 Strings, Josa (조사 처리, 07 7.12)
    View/                   (Talehold.View.asmdef) 바로 아래: SimRunner, WhiteboxBootstrap(도트 화면)
      Main3D/               시작 장면 Main3D의 부트스트랩·카메라·지도·배치 편집 모드 (09 9.0)
      World3D/              Sim 격자 → 3D 디오라마 (09 9.0)
      Ui/                   HUD(GameHud)·UiKit·UiTheme·HUD 모델 (07 7.3)
      Hud/                  TopBar (07 7.3 상단 바)
      Info/  Jobs/  Fortress/  Events/  Feed/  Portraits/   정보창·직무 보드·시설 보드·결정 창·알림 피드·초상화 목록
      Front/                메뉴·런 준비·프롤로그·결말·연대기 책·이야기 보관소·설정 (22장, 07 7.10·7.14)
      Battle/  BattleProto/ 배치 화면·전투 화면과 전투 프로토타입 (전투 담당)
      Map/  Characters/  Bubbles/  Art/  Save/   도트 맵·주민 표식·말풍선·아트 레지스트리·SaveService
    Main3D/                 Main3D 장면이 쓰는 재질·애니메이터·지형 에셋 (코드 아님)
    Tools/Editor/           (Talehold.Tools.Editor.asmdef) 헤드리스 러너 진입점, 디오라마·아트 도구, 스냅샷 (Editor 전용)
    Proto/                  실험 (`Talehold.Proto`). Interior3D(지난 3D 시험), Diorama3D(09 9.0.11), Trial2(디오라마 시험 장면)
    Tests/EditMode/         테스트
  Art/  Art3D/  Resources/  3D·2D 에셋(09 9.0.9), 글꼴(`Resources/Fonts`, 07 7.12)·도트 블록(`Resources/Pixel2D`)
  Scenes/                   Main3D.unity(시작), Main.unity(도트), GaronPreview.unity
  StreamingAssets/
    Data/
      balance.json  schedule.json  races.json  ages.json  traits.json  traitRules.json  skills.json
      archetypes.json  memories.json  motives.json (04 4.15)  moodFactors.json  heroes.json
      actions.json  interactions.json  storylets/*.json  lines/*.json
      economy.json  jobs.json  facilities.json  policies.json  decor.json (15.3)
      weapons.json  tools.json (09 9.18.11)  enemies.json  furniture.json (15.3)  motions.json (View 전용, 09 9.18)  view3d.json (View 전용)
      old-growth.json  terrains.json (19.5)
      anchors/*.json (원형별 손 기준점, 09 9.18.11)
      maps/first_winter.json  campaigns/first_winter.json  campaigns/demo.json  campaigns/proto_fronts.json
      strings/ko.json
    Proto/                  전투 프로토타입 전용 수치 trial.json · siege.json · campaign.json (View/BattleProto가 읽는다, 06 6.16)
docs/
  spec/                     이 명세
Tools/agent/                에이전트 검사·측정 스크립트 (8.14)
CLAUDE.md                   에이전트 작업 규칙 (8.14)
```

- 계획했으나 없는 것: `Sim/AI/Motives/`(동기는 `Sim/Characters`), `Sim/Social/Loans/`(빌려주기 미구현, 13.7), `Sim/Events/Scenes/`(장면은 `Events/StoryScenes`), `Sim/Query/`(`ISimView`·`ISimQuery` 미구현, 8.2), `Run/RunFactory`(지금 `NewRun`), `Loading/DefLoader`(지금 `DataLoader`), `View/Camera/`·`View/Audio/`, `Tools/`의 Editor 밖 봇·디버그 패널(봇은 `Sim/Run/HeadlessRun`), 데이터 `titles.json`·`abilities.json`(`DataLoader.LoadOrder`에 이름만 있다).

- 저장 직렬화는 Data에 있다. Sim은 Newtonsoft를 모르므로 `SaveBuilder`가 Sim 상태를 Data의 `SaveData` DTO(평범한 클래스)로 옮기고, Data의 `SaveSerializer`가 JSON으로 쓴다.

## 8.4 시뮬레이션 루프

### View 쪽
```csharp
// SimRunner (MonoBehaviour)
void Update() {
    accumulator += Time.unscaledDeltaTime * speedMultiplier;   // 0, 1, 2, 4
    int n = 0;
    while (accumulator >= secondsPerTick && n < maxTicksPerFrame) {
        sim.Tick();                 // 생활: 1틱 = 게임 1분 / 전투: 1스텝 = 0.05초
        accumulator -= secondsPerTick;
        if (sim.RequestsPause) { speedMultiplier = 0; accumulator = 0; break; }
        n++;
    }
    view.Sync(sim.View);            // 보간 렌더
}
```

| 항목 | 값 |
|------|----|
| 생활 틱 | 1틱 = 게임 1분, 하루 1440틱 |
| 1× 속도 | 1일 270초 → 초당 약 5.3틱 (2026-11-24 ×3, 02 2.4) |
| 4× 속도 | 초당 약 21틱 |
| 전투 | `BattleSim`, 고정 스텝 0.05초 (초당 20스텝 × 배속) |
| 한 프레임 최대 처리 | 240틱 (넘치면 남은 시간을 버린다) |

- `RequestsPause`는 Sim이 자동 일시정지(07 7.7)를 요청하는 플래그다. 그 틱까지만 처리하고 멈춘다.

### Sim 쪽: 한 틱의 처리 순서 (고정)
`TickPipeline`이 아래 순서를 **코드 한 곳**에 적는다. 단계를 추가할 때는 이 표를 먼저 고친다.

| # | 단계 | 내용 |
|---|------|------|
| 1 | Command 적용 | 큐에 들어온 순서대로. 검증 실패는 거절 사유 기록 |
| 2 | 시계 진행 + 시각 처리 | 02 2.4의 00:00 / 06:00 / 18:00 / 경보. 00:00에 시설 수요 성장 판정(16.7), 06:00에 시설 열림 판정(23.5, 시설 ID 순, 런을 만들 때도 한 번, 2026-12-01), 동기 강도 감쇠(04 4.15), 빌린 돈 기한 검사(13.7, 미구현(계획)). 16:00 좌판 주인 정하기(13.6 시장, 2026-11-27). 18:00 급여 지급(장면 `payday`는 그 사실을 따라가는 연출, 13.8). 06:00 시설 열림 판정 뒤 짬 차기와 `AttentionRefilled`(24.3). 18:00 급여 뒤 성주의 식탁 모이기 시작과 자리 막기(24.5) |
| 3 | 상태 감쇠 | 욕구·피로·체력 회복·기분 요인 만료·스트레스 (03 3.9) |
| 4 | 행동 진행 | 놓아야 할 자리 놓기(15.3), 진행 중 행동의 남은 시간 감소(이야기 장면 행동 S1~S17도 보통 행동처럼 여기서 진행, 17.13. 옛 **장면 진행**(모임·차례·끝나면 효과)은 기록(폐기)), 끝난 행동의 결과 처리(생산, 상호작용 결과 — 빌려주기·갚기 포함(빌려주기·갚기는 미구현(계획), 13.7), 치료), 단골 자리 사용 횟수(15.3), 끝에 **사건으로 생기는 시설**(16.5 묘지, 미구현(계획), 16.14 단계 11)과 시설 완공과 맵 바꾸기(16.9) 이후 성 밖 벌목·채석의 채집 및 반납 확정(13.5), 지형 환경 전환 및 명령 작업(19.5). 자리에 닿아 먹기 시작한 틱의 함께 먹는 자리 판정(05 5.4, 2026-12-05). 맨 끝에 성주의 자리 진행(24.4: 모이기·도착·차려짐·식탁의 대화·기다림 한도·끝, `OccasionId` 순. 옛 장면 진행을 되살린 것이 아니다) |
| 5 | 의사결정 | 결정 시점이 된 캐릭터만(04 4.2), `CharacterId` 순 |
| 6 | 이동 | 경로 진행 |
| 7 | 정시 처리 (분 = 0일 때만) | 수동 상호작용(05 5.4, 이웃 일터·상비 분대 훈련 포함), 요새 지표(05 5.6), 동기 풀림 판정(04 4.15), 스토리렛 `hourly` 판정(05 5.7), 결정 기한 만료 |
| 8 | 임계값 검사 | 12.7 경로 D (라벨 변화, 빈털터리, 밀린 급여 등) |
| 9 | `onFact` 처리 | 런의 첫 틱에는 먼저 시작 시각 이하로 잡힌 `scheduled` 스토리렛을 발생시킨다(7단계는 정시에만 돌아 시작 시각을 잡지 못한다, 07 7.13 1일 06시 환영). 이 틱에 기록된 사실에 걸린 스토리렛. 그 안에서 생긴 사실은 같은 단계에서 이어 처리하되 **깊이 3까지**. 동기 생김(`sources`)은 단계가 아니라 사실이 기록되는 그 자리에서 한다(기억과 같은 시점, 04 4.15). 이 틱에 차려진 자리(`OccasionHeld`)의 바탕 효과(24.4). 자리 사건 처리도 여기서 한다: 자리마다 한 번, `OccasionId` 순으로 자리 사건 고르기 → 바탕 효과 → 자리 사건 발생(24.4 자리 사건 엔진의 규칙, 단계 2a) |
| 10 | 상태 전환 검사 | 함락·경보·전투 시작 (02 2.3). `WaveAlert`로 바뀔 때 잡힌 자리 접기, `BattleResult` → `Life`일 때 전투 뒤 짬(둘 다 `RunState.TransitionTo`의 걸이, `BattleResult` → `Life`는 1단계 확인 Command에서 일어난다, 24.3·24.4) |
| 11 | 이벤트 발행 | 이 틱에 기록된 사실을 `EventBus`로 View에 한꺼번에 보낸다 |

- 전투 스텝의 순서는 06 6.6. `Battle` 단계에서 `Tick()` 한 번은 전투 1스텝이고, 20스텝마다 위 표의 생활 틱을 한 번 돈다(02 2.8, 06 6.5 구현 규칙).
- 비싼 작업(Utility 평가)은 매 틱이 아니라 **결정 시점에만** 한다(04 4.2).
- 캐릭터 이동은 Sim에서 타일 단위 경로 + 진행률로 관리하고, View가 보간한다.
- 경로 탐색: 맵 그리드(고정 요새 64×64, 영지 지형 크기는 19.8. 기록: 맵 v2는 48×48) 8방향 A* 직접 구현. 같은 비용이면 정해진 방향 순서로 고른다(결정론).
  - 비용은 정수: 직선 10, 대각선 14. 휴리스틱은 옥타일 거리(같은 정수 비용).
  - 대각선 이동은 양옆 직선 칸이 둘 다 걸을 수 있을 때만(모서리 자르기 금지).
  - 이웃 순서: 북 · 동 · 남 · 서 · 북동 · 남동 · 남서 · 북서. 열린 목록은 (f, h, 넣은 순서)가 작은 것부터 꺼낸다. g가 같으면 먼저 찾은 경로를 유지한다.
  - 결과는 출발 칸을 뺀 도착 칸까지의 칸 목록. 닿을 수 없으면 경로 없음.
- 생활 이동(6단계): 캐릭터마다 `CharacterId` 순으로, 한 틱에 생활 이동 속도(03 3.7, 타일/게임분)만큼 경로를 따라간다. 직선 한 칸은 길이 1, 대각선 한 칸은 `balance.json`의 `movement.diagonalStepLength`(1.4). 캐릭터는 지금 칸(`Position`)과 다음 칸으로의 진행률(0~1)을 갖고, View가 그 사이를 보간한다. 이동 중에 새 목적지를 받으면 가던 다음 칸까지는 마저 가고 거기서 새 경로를 잇는다. 도착하면 `CharacterArrived` 이벤트. 전투 단계에서는 전투 시뮬레이션(06 6.6)이 이동을 맡으므로 이 단계는 쉰다.
  - 속도 기준 (2026-11-24 ×3): 하루 270초(1×)에서 게임 1분은 실제 3/16초다. 민첩 10(0.9타일/분)이면 화면에서 초당 약 4.8타일(예전과 같음), 20타일 출퇴근은 게임 약 22분(실제 약 4초). 예전(하루 90초, 0.3타일/분)에는 같은 출퇴근이 게임 67분이라 깨어 있는 시간의 64%를 걸었다(18.3). (기록, 하루 90초 시절) 걷는 모습이 사람처럼 보이는 쪽을 택했고, 대신 출퇴근이 식사 칸 하나 정도를 쓴다. 사람처럼 보이는 초당 2~3타일까지 낮추면 출퇴근이 3시간을 넘어 일과가 깨지므로 그 아래로는 내리지 않는다.

## 8.5 결정론과 난수

- 모든 무작위는 `Rng` 클래스 하나를 거친다. `System.Random`이나 `UnityEngine.Random`을 직접 쓰지 않는다.
- 알고리즘: PCG32 직접 구현 (구현 완료, `Sim/Core/Rng.cs`).
- **용도별 스트림 분리**: `AI`, `Social`, `Events`, `Combat`, `Generation`. 한 시스템을 고쳐도 다른 시스템의 난수 흐름이 밀리지 않게 한다.

| 스트림 | 쓰는 곳 |
|--------|---------|
| `AI` | 근소한 차이 비례 선택(04 4.3), 노이즈 |
| `Social` | 첫인상, 상호작용 종류·성공(빌려주기 포함 — 빌려주기는 미구현(계획)), 구경꾼, 대사 |
| `Events` | 스토리렛 배역·추첨, 스토리텔러, 장비 품질, 자리 사건 고르기(24.4: 후보가 있는 자리마다 한 번. 자리 사건의 배역 묶기는 난수를 쓰지 않는다) |
| `Combat` | 명중, 부상 판정, 정찰, 웨이브 구성 |
| `Generation` | 런 생성, 합류 주민 변이, 지갑 |

- 자리 고르기(15.3)·동기 가산은 난수를 쓰지 않는다(점수 동률은 번호 순).
- 이야기 장면(17.13)은 스토리렛이 `Events` 스트림으로 묶은 배역을 그대로 쓰고, 장면을 시작할 때는 난수를 쓰지 않는다(`StoryScenes`).
- **금지 목록** (Sim 안): `Dictionary`/`HashSet` 순회 결과에 의존, `DateTime.Now`, `Guid.NewGuid`, `GetHashCode()`를 정렬·저장에 사용, 스레드·`Task`, 정적 가변 상태.
- 정렬은 항상 ID 기준. LINQ `OrderBy`는 안정 정렬이라 써도 되지만 키가 같을 때의 보조 키(ID)를 반드시 준다.
- `float`는 써도 된다. 같은 머신·같은 빌드에서 같은 결과면 된다. 플랫폼 간 완전 일치는 목표로 하지 않는다.
- **상태 해시**: `StateHasher`(`Sim/Run`)가 아래 정규 덤프의 UTF-8 바이트로 FNV-1a 64비트 해시를 낸다. 결정론 테스트와 디버그 패널이 쓴다.
  - 저장(8.8)은 입력 기록 방식이라 상태 DTO가 없다. 그래서 Sim이 자기 상태를 **정해진 순서의 텍스트**(정규 덤프)로 쓰고 그 UTF-8 바이트를 해시한다(`Sim/Run/StateHasher`). 실수는 비트 그대로(16진) 써서 반올림 차이를 숨기지 않는다. 담는 것: 시계·단계·디버그 표시, `Rng` 스트림 상태, ID 발급기, 캐릭터 전체(`GenderId`·상태·위치·이동·행동·기분 요인·추적 값과 장부), 로그의 모든 사실(원인 포함). 저장의 상태 해시도 이 값이다. 덤프 끝에 성주의 짬·자리 기록·막힌 자리·약속 장부를 머리줄과 함께 덧붙인다(비어도 머리줄은 쓴다, 24.14).
  - **런 상태는 `World` 아래에 둔다.** 틱을 넘어 살아남는 상태를 시스템 객체의 필드에 두면 해시가 보지 못해 결정론 지킴이(골든 시드, 불러온 뒤 해시 비교)가 그 차이를 놓친다. 시스템 객체에는 정의에서 다시 만들 수 있는 캐시만 둔다.
  - **스토리렛 장부**(`World.StoryletLedger`, 5.7): 처리 대기 중인 계기 사실, 스토리렛별 마지막 발생 시각, 배역별 쿨다운, 한 번이라도 발생한 스토리렛, 전투 중 미뤄 둔 이야기 장면은 `World`의 상태이고 상태 해시에 든다. 결정(PM 2026-12-05, 사용자 승인 전).
    - 덤프에는 **덧붙이기만** 한다. 기존 줄의 순서와 형식은 그대로 두고 덤프의 맨 끝에 `storylet …` 줄을 더한다(그 뒤에 성주의 줄이 붙는다, 24.14). 장부가 비어 있으면 덤프가 이 변경 전과 같다("없으면 덤프 그대로" 관례).
    - 집합과 사전은 ID 순으로 정렬해 쓴다(발생 기록·마지막 발생은 스토리렛 ID 순, 배역 쿨다운은 스토리렛 ID 다음 캐릭터 ID 순). 대기 사실과 대기 장면은 처리할 순서(들어온 순서) 그대로 쓴다. 장면의 배역은 배역 이름 순이다.
    - 해시에 든 내용이 늘었으므로 **이 변경 전에 만든 저장은 불러오지 못한다**(재실행 뒤 상태 해시가 저장 때와 다르다, 8.8). 저장 DTO와 `version`은 바꾸지 않는다. 저장은 입력 기록이라 장부를 파일에 쓰지 않고, 불러오기는 해시 불일치로 이미 막힌다.
- 같은 시드 + 같은 Command 기록 → 같은 상태 해시. 이를 테스트로 보장한다(8.12).

## 8.6 데이터 정의

### 로딩
1. `StreamingAssets/Data/`의 파일을 정해진 순서로 읽는다. 순서는 `DataLoader.LoadOrder`가 정한다 — 코드가 정본이다(데이터 해시가 읽는 순서에 기댄다, 8.8). 목록의 `abilities.json`·`titles.json`은 파일과 로더가 없다(미구현(계획)). `view3d.json`은 `DataLoader`가 읽지 않는다(View 전용).
2. `DataLoader`가 파일마다 `JsonData`로 정의 객체로 바꾼다(`MissingMemberHandling.Error`).
   - **문자열**(`strings`)은 한 언어를 여러 파일로 나눌 수 있다 (결정(PM 2026-12-05, 사용자 승인 전)). 읽는 순서는 언어 이름의 서수 순, 언어마다 `strings/<언어>.json`을 먼저, 그다음 `strings/<언어>/*.json`을 파일 이름의 서수 순으로 읽고 하위 폴더는 읽지 않는다. 같은 언어에서 키가 겹치면 읽기 오류(키와 두 파일을 적는다)다. 같은 파일 안에서 겹쳐도 읽기 오류다(키와 그 파일을 적는다). 읽은 파일은 데이터 해시(8.8)에 읽는 순서대로 들어간다(경로는 `strings/ko/log.json`처럼 `/`로 쓴다). 자세한 규칙은 07 7.12.
3. **검증기**가 전체를 한 번에 검사하고 오류를 **모아서** 보여준다: 없는 ID 참조, 상반 특성 불일치, 잘못된 DSL 식, 범위 밖 수치, 중복 ID.
4. 오류가 하나라도 있으면 런을 시작하지 않는다(개발 빌드는 오류 목록 화면, 릴리스 빌드는 "데이터 오류" 화면).

### ID
- 정의 데이터는 문자열 ID(`"coward"`)를 쓴다. 로드할 때 정의 종류별로 정수 핸들(`TraitRef`, `ActionRef` 같은 `readonly struct`)로 바꿔 Sim은 핸들만 쓴다.
- 런 안의 개체는 타입별 정수 ID: `CharacterId`, `EntryId`(로그), `MemoryId`, `EnemyId`, `LotId`. 생성 순서대로 1부터 증가하고 재사용하지 않는다. 성주의 자리 `OccasionId`와 약속 `PromiseId`도 같다(24.14).
- 저장 파일에는 정의를 **문자열 ID**로 쓴다(데이터 순서가 바뀌어도 저장이 깨지지 않게).

### 정식 ID 표
데이터·코드·문서는 아래 ID만 쓴다. 문서의 한국어 이름과 1:1로 대응한다. 새 ID를 만들면 이 표를 먼저 고친다.

- 표기: 데이터 ID는 `snake_case` 영문. 예외로 **행동 ID는 `코드_PascalCase`**(04 표의 코드와 맞춤), **기억 타입·사실 타입은 `PascalCase`**(C# enum).

| 종류 | ID (한국어 이름) |
|------|------------------|
| 능력치 | `str` 근력 · `agi` 민첩 · `int` 지능 · `wil` 의지 · `cha` 매력 · `dex` 손재주 |
| 기술 | `melee` 근접전 · `ranged` 사격 · `magic` 마법 · `farming` 농업 · `craft` 제작 · `cooking` 요리 · `healing` 치유 · `command` 지휘 |
| 종족 | `human` 인간 · `elf` 엘프 · `orc` 오크 · `dwarf` 드워프 · `half_elf` 하프엘프 · `troll` 트롤 |
| 나이대 | `child` 아이 · `young` 청년 · `adult` 장년 · `elder` 노인 |
| 성별 | `male` 남성 · `female` 여성 · `unspecified` 미지정 |
| 잠재력 | `normal` 보통 · `gifted` 뛰어남 · `exceptional` 비범 |
| 가치관 | `honor` 명예 · `survival` 생존 · `bond` 유대 · `order` 질서 · `freedom` 자유 |
| 특성 (생성) | `coward` 겁쟁이 · `brave` 용맹 · `kind` 다정함 · `cold` 냉담 · `proud` 자존심 · `humble` 겸손 · `lazy` 게으름 · `workaholic` 일 중독 · `drunkard` 술꾼 · `teetotaler` 금주가 · `honorable` 명예 중시 · `rebel` 반골 · `loyal` 충직 · `sharp_tongue` 독설가 · `open_minded` 개방적 · `bigoted` 편협 · `glutton` 대식가 · `berserker` 광전사 · `night_owl` 올빼미 |
| 특성 (런 중) | `overcomer` 극복한 자 · `war_trauma` 전쟁 트라우마 · `cynic` 냉소 · `limp` 다리를 저는 · `one_eyed` 한쪽 눈을 잃은 |
| 감정 | `calm` 평온 · `joy` 기쁨 · `anxiety` 불안 · `anger` 분노 · `sorrow` 슬픔 · `fear` 공포 |
| 동기 | `grudge` 앙금 · `worry` 걱정 · `grief` 슬픔 · `shame` 수치 (04 4.15) |
| 부상 | `none` · `minor` 경상 · `serious` 중상 · `critical` 빈사 · `dead` 사망 |
| 직무 | `farmer` 농부 · `cook` 요리사 · `innkeeper` 선술집 주인 · `gatherer` 채집꾼 · `smith` 대장장이 · `knight` 기사 · `soldier` 병사 · `scout` 정찰병 · `healer` 치유사 · `laborer` 인부 · `handyman` 잡역 · `carpenter` 목수 · `none` 무직 |
| 시설 | `farm` 농장 · `training_ground` 훈련장 · `smithy` 대장간 · `quarters` 숙소 · `tavern` 선술집 · `canteen` 식당 · `infirmary` 의무실 · `market` 시장 · `keep` 성 · `storehouse` 창고 · `workshop` 목공소 · `barracks` 병영 · `armory` 무기고 · `shrine` 사당 · 미구현(계획): `gather_site` 채집지(성 밖. 지금 성 밖 작업 지점은 아래 지역 작업터) |
| 재화 | `silver` 은화 · `food` 식량 · `material` 자재 · `meal` 끼니 · `drink` 술 · `gear` 장비 |
| 무기 | `unarmed` 맨손 · `pitchfork` 쇠스랑 · `kitchen_knife` 부엌칼 · `axe` 도끼 · `sword` 검 · `spear` 창 · `bow` 활 · `crossbow` 석궁 · `staff` 지팡이 |
| 방어구·장신구 | `no_armor` · `leather` 가죽 · `chain` 사슬 · `plate` 판금 · `charm` 부적 · `ring` 반지 · `keepsake` 기념품 |
| 행동 | `L1_FarmTill` · `L1_FarmPlant` · `L1_FarmWater` · `L1_FarmHarvest`(농부의 밭 작업, 13.5.1) · `L1_Work` · `L2_Train` · `L3_Eat` · `L4_Sleep` · `L5_Rest` · `L6_Drink` · `L7_Socialize` · `L8_Help` · `L9_GetTreatment` · `L10_Treat` · `L11_Wander` · `L12_Pray` · `L13_Visit` · `L14_Practice` · `L15_Mourn` · `L16_Haul` · `L17_Vend` · `L18_Shop`(13.6 시장, 2026-11-27) · `X1_Binge` · `X2_Withdraw` · `X3_Outburst` · `X4_Desert` · `X5_Vent` · `B1_Hold` · `B2_Engage` · `B3_Ability` · `B4_Rescue` · `B5_TreatAlly` · `B6_Retreat` · `B7_Flee` · `B8_Charge` · `B9_Freeze` · `B10_MoveZone` · `S1_SceneTalk` · `S2_SceneListen` · `S3_SceneComfort` · `S4_SceneToast` · `S5_SceneRaiseCup` · `S6_SceneSing` · `S7_SceneSingAlong` · `S8_SceneConfront` · `S9_SceneRetort` · `S10_SceneSneakEat` · `S11_SceneEatGift` · `S12_SceneHandOver` · `S13_SceneBrood` · `S14_SceneShaken` · `S15_SceneMourn` · `S16_SceneWorry` · `S17_SceneHurt`(이야기 장면, 17.13) · `S18_SceneDine`(성주의 식탁 자리 행동, 24.5) · `S19_SceneAudience`(부름 자리 행동, 24.6) · `M1_Muster` · `M2_Evacuate` |
| 상호작용 | `chat` 잡담 · `deep_talk` 깊은 대화 · `compliment` 칭찬 · `comfort` 위로 · `argue` 언쟁 · `insult` 모욕 · `brawl` 주먹다짐 · `help` 돕기 · `outburst` 폭발 · `passive_teach` 가르침 · `friction` 마찰 · `reconcile` 화해 · `apologize` 사과 · 미구현(계획): `teach` · `drinking` 술자리 · `joke` 농담 · `gift` 선물 |
| 기억 타입 | `SavedBy` · `Saved` · `FoughtTogether` · `Abandoned` · `WitnessedDeath` · `FriendDied` · `Taught` · `LearnedFrom` · `Insulted` · `Fought` · `Reconciled` · `Comforted` · `GiftReceived` · `Punished` · `WishGranted` · `WishDenied` |
| 관계 라벨 | `best_friend` 단짝 · `friend` 친구 · `rival` 맞수 · `awkward` 어색함 · `hostile` 적대 · `nemesis` 숙적 · 특수: `mentor` 사제 · `comrade` 전우 · `benefactor` 은인 |
| 영웅 분야 | `valor` 무용 · `command` 지휘 · `healing` 치유 · `farming` 농업 · `craft` 제작 · `cooking` 요리 |
| 적 | `raider` 약탈병 · `archer` 궁수 · `siege` 공성병 · 미구현(계획): `assault` 돌격대 · `commander` 지휘관 (`enemies.json`에 없다, 11 Q58) |
| 능력 (미구현(계획), `abilities.json` 없음) | `shield_bash` · `taunt` · `whirlwind` · `aimed_shot` · `volley` · `first_aid` · `fireball` · `barrier` · `rally_cry` · `charge_signal` |
| 구역 | `north_wall` · `west_wall` · `east_wall` · `gate` · `keep_front` · `tower_n` · `tower_w` · `tower_e` · `tower_s` |
| 지형 | `old_growth` 고목림 · `coast` 갈매기 절벽 · `cave` 별빛 갱구 · `ford` 버들 여울 |
| 지역 작업터 | `landing` 바닷가 나루 · `gallery` 열린 갱도 · `far_bank` 강 건너 둔치 · `timber` 벌목터 · `stone` 채석터 |
| 정책 | `ration` 배급 · 미구현(계획): `public_works` 공영 일터(13.9, 11 Q62) · `tax_rate` 소득세율 · `relief` 구호 · `work_hours` 노동 시간 · `drinking` 음주 · `curfew` 통금 |
| 사실 타입 (`LogType`) | 12.3의 목록 |
| 자리 종류 | `dinner` 식탁 (24.5) · 미구현(계획): `audience` 부름 · `inspection` 둘러보기 · `feast` 큰 식탁 |

### 규칙
- 게임 규칙은 가능한 한 JSON 데이터로 정의한다: 특성, 행동과 고려 곡선, 상호작용, 스토리렛, 대사, 적, 웨이브, 캠페인, 정책, 경제.
- 조건식과 효과는 작은 DSL로 쓴다. 문법은 05 5.7. 문법(파서·식 트리)과 어휘 검사는 `Talehold.Data`의 `Dsl/`에 두고(검증기가 로드 직후 모든 식을 파싱해 본다), 평가기는 Sim의 `Events/Dsl`에 둔다.
- **핫 리로드(에디터 전용, 미구현(계획))**: 디버그 패널의 [데이터 다시 읽기]. 수치만 바뀐 경우 진행 중인 런에 바로 반영한다. ID가 추가·삭제되면 반영하지 않고 "새 런에서 적용" 경고를 띄운다.

## 8.7 이벤트 버스와 로그

- 사실은 `EventLog.Record(...)`로 만든다. 원인 링크는 이 시점에 [12. 인과 기록](12-causality.md)의 다섯 경로 규칙으로 붙고, 이후 바뀌지 않는다.
- 관계·충성·스트레스·자원 같은 추적 값은 **사실 ID를 인자로 받는 API로만** 바꿀 수 있다 (`relation.AddAffinity(entryId, delta)`). 이 제약이 인과 기록의 정확성을 보장한다.
- 기록된 사실은 틱 끝(8.4 단계 11)에 `EventBus`로 한꺼번에 발행된다. View는 이를 구독해 말풍선, 알림, 효과음을 띄운다.
- Sim은 View의 콜백을 틱 도중에 부르지 않는다. View는 받은 사실로 Sim을 바꾸지 않는다(바꾸려면 Command).

## 8.8 저장

| 항목 | 규칙 |
|------|------|
| 내용 | **입력 기록 방식**(W6 확정): 런 설정(시드·맵·캠페인·시작 단계·런 옵션·영주 이름·다시 뽑기 목록, 22.6) + 디버그 사용 표시(Command 밖의 디버그 도구가 켜는 값이라 입력으로는 다시 만들 수 없다. 불러올 때 그대로 되살린다, 2026-12-01) + 메뉴 한 줄용 메타(장 번호·다음 웨이브 날, 22.3) + 입력 기록(모든 Command·전투 Command와 그 틱 번호) + 저장 시점 틱 수 + 상태 해시 + 데이터 해시 + 런 메타데이터(날짜, 플레이 시간). Sim이 결정론적이고 상태를 바꾸는 입력이 전부 Command이므로, 불러오기는 같은 설정으로 런을 만들고 기록을 같은 틱에 다시 넣어 저장 시점까지 돌린다 |
| 위치 | `Application.persistentDataPath/Saves/run.json` (슬롯 하나, 02 2.9) |
| 쓰기 | 임시 파일에 쓴 뒤 이름 바꾸기(쓰다가 꺼져도 이전 저장이 남게) |
| 버전 | 정수 `version`. **버전이 다르면 불러오지 않는다**("이 저장은 이전 버전에서 만들어졌습니다"). 대회 기간에는 마이그레이션을 만들지 않는다. 데이터 해시가 다르거나, 재실행 뒤 상태 해시가 저장 때와 다르면(규칙 코드가 바뀜) 역시 불러오지 않는다 |
| 자동 저장 | 02 2.9 |
| 이야기 보관소 | 런이 끝나면 연대기 책만 `persistentDataPath/chronicles/{보관 ID}.json` (07 7.10) |
| 설정 | `persistentDataPath/settings.json` (07 7.14) |

#### 구현 규칙 (W6 저장·불러오기)
- **틱 번호**: `World.Ticks`는 `World.Tick()`을 부른 횟수다(전투 스텝도 한 번). 시계(`Clock.Tick`)는 전투 중 20스텝마다 1분이라 입력 시각으로 쓸 수 없다.
- **입력 기록**(`World.Inputs`): `World.Enqueue`와 `BattleSim.Enqueue`로 들어온 입력을 그때의 `World.Ticks`와 함께 저장 DTO 한 줄(`SaveInput { at, kind, args }`)로 바로 옮겨 둔다(넣은 뒤 원본 객체가 바뀌어도 기록은 그대로). Sim 안의 시스템은 Command를 넣지 않는다(봇·View만 넣는다). 종류는 Command 타입 이름, 전투 Command는 `battle.` 접두. 정의는 문자열 ID로 쓴다(8.6).
- **저장 DTO**(`Data/Save/SaveData`): `version`, `dataHash`, 런 설정, `ticks`, `stateHash`, `day`, `playSeconds`, `inputs`. 직렬화는 `SaveSerializer`(Newtonsoft). Sim 쪽 변환은 `Sim/Save/SaveBuilder`(DTO ↔ Command, 저장 만들기, 불러오기).
- **확정 지형**(19.5): 고목림은 `oldGrowth`에 기본 격자, 시작 시설, 성벽·길·등성이·작업터·약초 좌표를 담는다. 갈매기 절벽·별빛 갱구·버들 여울은 `terrain`에 지형 버전과 종류, 기본 격자, 시작 시설, 자연 지형과 높이, 성벽·길·작업터·자원·남쪽 접근로 좌표를 담는다. 두 키가 없는 저장은 원래 고정 맵을 사용한다. 채집과 운송은 입력 기록으로 재생한다.
- **데이터 해시**: `DataLoader`가 읽은 파일(경로 + 바이트, 읽는 순서)의 FNV-1a 64비트. 배치 편집 고정 목록(09 9.0.12)은 내용 중 Sim을 바꾸는 자동 꾸밈의 이동·삭제만 지도와 출처 키 순으로 해시에 넣는다. 표시 전용 수정과 빈 목록은 세이브 호환성에 영향을 주지 않는다.
- `old-growth.json`과 `terrains.json`의 생성 후보와 추가 문자열은 공통 데이터 해시에서 제외한다. 시작한 런은 저장한 확정 지형을 사용한다. 지역 작업 규칙은 지역 지형을 사용한 런의 `terrainWorkHash`로 검사한다.
- **캐릭터 성별**은 입력 재생 중 캐릭터가 생성될 때 원형 데이터에서 복원한다(03 3.4). 저장 DTO에는 별도 성별 필드가 없고, `archetypes.json`의 성별이 바뀌면 데이터 해시 검사에 따라 변경 전 저장을 불러올 수 없다.
- **불러오기**: 버전·데이터 해시 확인 → `NewRun.Create`(같은 설정) → `World.Ticks`가 저장의 `ticks`가 될 때까지, 각 틱 전에 `at`이 그 틱인 입력을 기록 순서대로 넣고 `Tick()` → 상태 해시 비교. 실패하면 `err.save_*` 문구로 알리고 새 런을 시작한다.
- **View**(`SaveService`): `persistentDataPath/Saves/run.json`, 임시 파일에 쓴 뒤 이름 바꾸기. `SimRunner`가 자동 저장 시점(02 2.9)과 종료 시 저장을 한다. 메인 메뉴 전까지는 `SimRunner.resume`(기본 켬)이 켜져 있고 저장이 있으면 시작할 때 이어한다. `Chronicle` 확인(→ `Over`) 때 저장을 지운다.
- 상태 해시(8.5)는 지금처럼 정규 덤프를 쓴다(저장이 상태 DTO가 아니므로).
- **성주의 자리**(24.14, 2026-12-05 단계 1a): 입력 종류 `HoldOccasion`. `args`는 종류, 참석자 수 n, 참석자 n개(넣은 순서), 시설, 갈래, 인용 사실 ID, 약속 종류, 다른 주민 순이다. 없는 인자는 빈 문자열. 이 입력 종류가 생겨 `version`을 5에서 6으로 올렸다.

## 8.9 헤드리스 검증 (창발 측정기)

창발 게임은 "재미있는 일이 실제로 일어나는가"를 **측정**해야 밸런싱할 수 있다.

- `HeadlessRunner`: 화면 없이 시드 N개 × 90일을 돌린다. 성주 입력은 **봇**이 Command로 대신 보낸다(View와 같은 경로).
- 실행: 에디터 메뉴 `Talehold/Headless Run` 또는 배치모드
  ```
  Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.HeadlessRunner.Run -seeds 200 -days 90 -bot basic -quit
  ```

### 봇
| 봇 | 목적 | 행동 |
|----|------|------|
| `idle` (방치) | 하한선 | 아무 Command도 보내지 않는다. 결정은 전부 기한 만료·기본 선택, 배치는 기본 계획(06 6.5 `ConfirmDeployment`, 아래 규칙 7과 같다) |
| `basic` (기본) | **모든 밸런스 목표의 기준** | 아래 규칙 |
| `planner` (설계, 미구현(계획), 10 W9) | "잘 설계한 요새는 버틴다"의 기준 (13.10 균형 원칙, 13.13) | `basic` 규칙 + 생업 ≥ 고용 유지, 상인 방문마다 남는 식량·자재 판매, 특산 주문 품목의 생산자를 방문 3일 전에 배치, 세율 20% |
| `builder` (공사) | 공사 자재 나르기 측정 (20.4 3단계) | `basic` 규칙 + 둘째 날 06:01 대장간 강화 주문, 인부가 없으면 무직(없으면 ID가 가장 큰 비농부·비병사) 한 명을 인부로. 지표: 공사 완공, 주문 → 완공 시간, 자재 기다린 분 |
| `lever_all` (늘 다 씀) | 성주의 손잡이가 결과를 바꾸는지 (24.15) | `basic` 규칙 + 생활 단계의 짬이 찬 뒤(`lord.attentionHour`:01)에 자리를 연다. 규칙·손님 돌림·술 갈래는 24.15 봇 표. 여는 차례는 `balance.json` `headless.leverAll.occasions`(처음 값 `["dinner"]`, 정의에 없는 종류는 검증기 오류). 헤드리스 전용이다 |

`basic` 봇 규칙 (매일 06:00과 경보 때 판단, 위에서부터):
1. **식량**: 농부 1인 하루 산출 추정치로 필요한 농부 수 = ceil(인구 × 3 / 추정치). 시장 식량이 하루치(인구 × 3) 미만이면 한 명 더(W6: 추정치는 기술 5·결근 없음 기준이라 실제 산출이 모자라 시장이 자주 비었다). 모자라면 무직 → 채집꾼 → 생업 직무 순으로 농업이 가장 높은 주민을 농부로.
2. **군인**: 병사 2명 유지(근접전 + 사격이 가장 높은 주민). 기사는 원형 기본값 그대로.
3. **정찰** (미구현(계획), `HeadlessRun`에 없음): 웨이브 D-6에 사격·지휘가 가장 높은 비군인 1명을 정찰병으로, D-2에 원래 직무로.
4. **비축** (미구현(계획). 지금은 규칙 0의 자재 비축 구매만 있다): 상인 방문일 또는 60일 이후, 창고 식량 < 인구 × 3 × 10이면 금고의 30%까지 식량 구매.
5. **건설** (미구현(계획). 지금 짓기는 아래 v1의 규칙 0): 금고 > 300이고 자재 ≥ 20이면 망루를 남쪽부터 하나씩.
6. **결정**: `urgent`는 주민 반응 합(3.11)이 가장 큰 선택지. `request`는 반응 합 ≥ 0이면 수락, 아니면 기한 만료.
7. **배치**: 봇은 `SaveDeployment`를 보내지 않고, 러너가 경보 때 기본 계획(`Deployment.DefaultPlan`, 06 6.5)으로 확정한다. 군인은 기본 구역. 남은 `Active` 주민(중상·빈사 제외)은 전투 점수(근접전 + 사격 + 근력/4)가 높은 순으로 예비대(성채 앞) → 정찰 주공 방향 구역 → 나머지 성벽·성문 구역 슬롯에 채운다. 분대장은 지휘 최고. 교전 방침은 유연. 나머지는 대피.
8. **전투**: 긴급 명령은 쓰지 않는다. 적이 성벽 위(`OnWall`)나 성 안(`Inside`·`Loot`)에 들어오면, 퇴각하지 않은 적이 노리는 구역(`EnemyBrain.Zone`, 그 적이 아직 성벽 밖일 때)이 아닌 성벽·성문 분대를 예비대(성채 앞)로 옮긴다(`MoveSquad`). 그 밖의 일반 명령은 보내지 않는다. (W6 밸런스: 명령이 전혀 없으면 덜 지켜진 성벽으로 넘어온 적이 예비대를 무너뜨리는 동안 다른 성벽의 주민이 반응하지 않아 웨이브 2에서 30시드 중 18개가 함락됐다. 6.5 "성주가 분대 이동으로 대응하는 것이 본래 흐름"의 가장 단순한 형태다.)
9. **정책**: 기본값 유지.

### v1 (W3)
- 러너 핵심(`Sim/Run/HeadlessRun`)은 순수 C#이라 EditMode 테스트에서도 돈다. 에디터 진입점은 `Talehold.Tools.HeadlessRunner.Run`(배치모드) · 메뉴 `Talehold/Headless Run`. 인자 `-seeds N`(기본 20, 시드 1~N) · `-days D`(기본 90) · `-bot idle|basic|builder|lever_all` · `-out 폴더`.
- 런은 생활 단계로 바로 시작한다(프롤로그 확인 생략).
- 봇: `basic`은 규칙에 필요한 Command가 생길 때마다 해당 규칙을 켠다. 경제 2차부터 규칙 1(식량: 농부 수)·2(군인: 병사 2명)가 `AssignJob`으로 동작한다. 농부 1인 하루 산출 추정치 = 시간당 산출 × 기본 일과의 근무 시간 × 기술 5의 계수(1.0). 규칙 0(2026-12-01, 23.4; 2026-12-02 단계 8): 06:00에 공사 줄이 비어 있으면 짓는 순서(아래)에서 열렸고 아직 없는 첫 시설을 견본 자리에 짓는다. 인부가 없으면 무직 → 채집꾼 가운데 한 명을 인부로 둔다. 그 시설이 자재만 모자라면 모자란 만큼 비축 구매를 하고 그날은 짓지 않는다. 은화·선행 시설·자리 때문에 못 지으면 다음 시설을 본다. 자재가 모자란데 채집꾼이 없으면 한 명을 채집꾼으로 두고, 규칙 1은 마지막 채집꾼을 농부로 돌리지 않는다. 짓는 순서는 농장 → 훈련장 → 의무실 → 대장간 → 창고 → 선술집 → 목공소 → 사당 → 병영 → 무기고(창고는 자재를 나르게 해 공사를 늦추므로 뒤로).
- 경제 지표(경제 2차): 첫 급여 체불일, 빈털터리(지갑 < 끼니 가격) 주민 수의 하루 평균(매일 00:00 표본), 은화 보존 위반 일수, 70일 식량(시장 + 창고, 70일 이상 돌릴 때), 마지막 금고, 식사 방법별 횟수.
- v1 지표(지금 있는 시스템만): 행동별 시간 비율(전체 주민·전체 시간), 욕구 위급(10 미만) 분, 평균·최대 스트레스, 사실 종류별 수, 하루 중요도 3+ 사실 수, 의미 있는 결정 수(행동별), 임계 사실 수, 상태 해시. 아래 표의 나머지 지표는 해당 시스템과 함께 더한다.

### v2 (W6: 캠페인과 전투)
- 인자 `-campaign ID`(기본 `first_winter`, `none`이면 웨이브 없음). 러너 핵심 `HeadlessRun.Run(…, campaignId)`의 기본값은 캠페인 없음(골든 시드는 그대로).
- 런 길이는 **시계** 기준이다: 시작 시각 + D일에 이르거나 `Fallen`·`Ending`·`Chronicle`·`Over`면 끝난다(전투 스텝은 시계를 20스텝에 1분만 움직이므로 `Tick` 횟수로 세지 않는다). 생활 지표(행동 분, 욕구, 스트레스 표본)는 시계가 움직인 틱에만 센다.
- 러너가 봇과 상관없이 하는 일: `WaveAlert`면 `ConfirmDeployment`(저장한 계획이 없으면 기본 계획, 06 6.5), `BattleResult`면 `Acknowledge`.
- 봇의 결정(규칙 6): `idle`은 `urgent`만 기본 선택으로 고르고(시계가 멈추지 않게) `request`는 만료시킨다. `basic`은 결정마다 선택지별 주민 반응 합(3.11, 활동 중 주민)을 내어, `urgent`는 가장 큰 것, `request`는 가장 큰 것이 0 이상이면 그것을 고르고 아니면 만료시킨다.
- 전투·이야기 지표: 끝난 단계·날짜, 치른 웨이브 수, 함락 웨이브(없으면 −1), 사망·부상 수, 전투 길이(초, 평균), 명령 거부 수, 구원 수, 영웅의 순간·영웅 탄생·특성 변화 수.

### 출력
- `HeadlessResults/{날짜}/runs.csv`: 시드별 한 줄. `summary.md`: 지표별 평균·중앙값·분포.

| 지표 | 의미 | 목표 출처 |
|------|------|-----------|
| 함락 여부·시점, 엔딩 | 난이도 | 06 6.13 |
| 사망·부상 수 (웨이브별) | 런당 2~4명 | 03 3.9, 06 6.13 |
| 우정·적대 성립 수 | 관계가 움직이는가 | 05 |
| 하루 중요도 3+ 사건 수, 성주 결정 사건 간격 | 사건 밀도 | 05 5.7 |
| 명령 거부 수 / 경고 동반 비율 | 거부 가드레일 | 04 4.12 |
| 특성 변화 수 | 경험이 사람을 바꾸는가 | 03 3.10 |
| 영웅 탄생 수, 탄생자의 시작 직무 | "평범한 주민이 영웅이 되는가" | 03 3.13 |
| 기술 상승량 (주민별) | 런당 +4~5 | 03 3.8 |
| 첫 급여 체불일, 빈털터리 수, 겨울 식량 | 경제 | 13.13 |
| 사건 카테고리별 발생 수 | 사건 편중 확인 | 05 |
| 인과 사슬 길이 분포 | 사건들이 서로 이어지는가 | 12 |
| 전투 길이 | 3~6분 | 06 6.13 |
| 동일 시드 재실행 결과 해시 | 결정론 확인 | 8.5 |
| 주민당 동기 수, 풀린 비율 (2026-11-19) | 경험이 마음에 남고 풀리는가 | 04 4.16 단계 13 |
| 끝까지 간 줄기 수, 줄기별 갈림길 분포 | 사건이 사건을 부르는가 | 05 5.11 단계 14 |
| 사연 대사 비율 | "말하는 척"이 아닌가 (40% 이상) | 05 5.9 |
| 첫 7일 세 조건 만족률 | 처음 몇 분에 이야기가 굴러가는가 (90% 이상) | 02 2.5 |
| 빌려주기 건수·갚은 비율 (빌려주기 미구현(계획)) | 돈이 관계를 만드는가 | 13.13 |
| 식탁 이웃 다양성 (서로 다른 쌍 수) | 자리·갈래 강화가 만남을 바꾸는가 | 15.3, 16.5 |
| 4·10·20·30일째(그날 23:59) 친구가 1명 이상인 주민 비율, 끝날 때 단짝이 있는 주민 비율 (2026-12-05. 그날까지 가지 못한 런은 빈칸) | 친구가 생기는 속도 | 05 5.4 함께 먹는 자리, 5.11 단계 17 |
| 두 봇의 첫 체불일 (`basic`·`planner`, `planner`는 미구현(계획)) | 설계로 버틸 수 있는가 | 13.13 |

- 상호작용 수(2026-12-05)는 `interactions.json`에 있는 종류만 센다. 단골 자리 마찰 `SeatTaken`(15.3)은 관계 내력에 남도록 사실 종류가 `Interaction`이지만 상호작용으로 세지 않고 따로 센다(`seat_taken`). `runs.csv`의 새 칸은 있던 칸 뒤 끝에 붙는다.
- 친구 지표의 기준(2026-12-05): "친구 이상"은 `balance.seats.friendLabels`를 읽는다. 재는 날(4·10·20·30일째)과 단짝 라벨 ID `best_friend`(05 5.1 관계 라벨)는 측정 전용이라 코드 상수(`RunMetrics.FriendDays`, `HeadlessRun.BestFriendLabel`)로 둔다. 게임 규칙에는 쓰지 않는다. 라벨 ID를 바꾸면 이 상수도 함께 고친다.
- 친구 없음(24.15 `FriendlessDay10`·`FriendlessEnd`)은 새 칸을 만들지 않는다. 친구 없음 = 1 − `friend_share_d10`(10일째), 1 − 런이 끝난 날에 가장 가까운 `friend_share_d*`로 읽는다.

### 성주의 손잡이 지표 (24장 단계 1c, 2026-12-05)

뜻과 판정 기준은 24.15다. 여기에는 `runs.csv` 칸 이름과 세는 법만 적는다. 모든 봇에서 잰다(`basic`은 자리를 열지 않아 대부분 0). 칸은 있던 칸 뒤 끝에 붙는다. 지표는 세계를 읽기만 한다(상태 해시에 닿지 않는다). 세는 법은 결정(PM 2026-12-05, 사용자 승인 전).

| 칸 | 24.15 지표 | 세는 법 |
|----|-----------|---------|
| `occ_sent` · `occ_accepted` · `occ_reject_{키}` | (진단) | 처리된 `HoldOccasion` 명령 수, 그 가운데 받은 수, 처리기가 거절한 키별 수(`Commands.History`) |
| `occ_bot_skip_{키}` | (진단) | `lever_all`이 `Occasions.Check` 거절이나 손님 모자람(`below_min`)으로 보내지 않은 수 |
| `attention_spent` · `attention_refunded` · `attention_per_day` | `AttentionSpentPerDay` | 받은 자리의 짬 합, 접혀 돌려받은 짬 합, (쓴 짬 − 돌려받은 짬) / 돈 날 수 |
| `occ_held_{종류}` · `occ_cancelled_{종류}` | `OccasionsByKind` | 차려진 자리 수, 접힌 자리 수 |
| `occ_fold_{까닭}` | (진단) | 접힘의 까닭: `wave_alert`(경보), `place_changed`(장소 가구가 바뀜, 계기 = 시설 사실), `place_unusable`(모이기 시작 때 장소를 못 씀), `below_min`(빠진 사람 때문에 최소 인원 미만), `timeout`(기다림 한도에 모인 사람이 최소 인원 미만) |
| `occ_absent_{drop\|late}:{까닭}` | (진단) | 명단에서 빠진 손님(`drop`)의 까닭(24.4 5번 `occasion.why.*`), 기다림 한도로 접힌 자리에서 끝내 오지 못한 손님(`late`)의 마지막 상태(까닭 키, `on_way` 자리로 가는 중, `not_started` 자리 행동을 아직 시작하지 못함) |
| `occ_event_{스토리렛 ID}` · `occ_event_kinds` · `occ_event_repeat` | `OccasionEventKinds` · `OccasionEventRepeat` | 자리 사건(트리거 `onOccasion`)이 난 수, 가짓수, (난 수 − 가짓수) / 난 수 |
| `table_talk_{종류}[.fail]` · `table_talk_hostile_{종류}[.fail]` | `TableTalkByKind` | 원인에 `OccasionHeld`가 있는 상호작용 사실, 그리고 그 사실이 계기인 악화(주먹다짐 등)의 종류별 수. 실패는 `.fail`. `hostile`은 그 쌍이 차려지기 직전에 사이가 나쁜 쌍(`Occasions.HostilePair`)이었던 것만 |
| `tables_done` · `guests_left` · `guests_dropped` · `occ_left_{행동 ID}` | (진단) | 끝까지 간 식탁 수, 차려진 뒤 자리를 뜬 손님 수(`Left`), 모이는 동안 빠진 손님 수(`Dropped`), 자리를 뜬 틱에 그 손님이 하던 행동별 수(끝난 행동이면 `-`. 행동 ID는 칸 이름으로만 쓴다) |
| `d2f_median` · `d2f_reached` · `d2f_unreached` | `DinnersToFriend` | 쌍마다 첫 식탁이 차려지기 직전의 두 방향 호감 절댓값이 모두 `balance.json` `headless.leverAll.strangerAffinity`(처음 값 10) 미만이면 센다. 함께 차려진 식탁마다 1을 더하고, 끝날 때(또는 다음 식탁이 차려질 때, 런 끝)에 한쪽이라도 친구 이상 라벨이면 그때까지의 수로 닿는다. 닿지 못한 쌍은 따로 센다 |
| `hostile_up` · `hostile_down` · `hostile_same` | `HostileDinnerSplit` | 차려지기 직전에 사이가 나쁜 쌍이 있던 식탁 가운데 끝(`Done`)까지 간 것. 그 쌍들의 두 방향 호감 합을 차려지기 직전과 끝에서 견준다 |
| `place_grow_day_{시설}` | `CanteenGrowDay` | 자리 장소 시설(정의의 `gather.place`)의 레벨이 런 시작보다 처음 오른 날. 오르지 않았으면 빈칸 |
| `merit_open_avg` | `MeritOpenResidents` | (2026-12-06, 단계 3) 생활 단계의 날마다 `lord.attentionHour`:00에 `Active` 주민마다 상 갈래(`silver` > 0)의 인용 후보(`Occasions.CiteCandidates`)가 하나라도 있는 주민 수를 센다. 표본 평균. 인용이 필요한 갈래가 없으면 표본을 남기지 않는다 |
| `occ_cite_checks_{종류.갈래}` · `occ_cite_locked_{종류.갈래}` | (진단, 잠긴 갈래 비율) | 위 표본에서 인용이 필요한 갈래마다 본 수, 그 가운데 후보가 없어 잠긴 수 |
| `occ_option_held_{종류.갈래}` | (진단) | 갈래가 있는 자리의 갈래별 차려진 수(갈래 없는 자리는 `occ_held_{종류}`에만 센다) |
| `reward_silver` · `silver_flow_violations` | 은화 흐름 보존 | 상으로 옮긴 은화 합(`RewardPaid` × 참석자 수), 차려진 자리마다 금고 장부의 그 `OccasionHeld` 몫이 −(`RewardPaid` × 참석자 수)와 다른 수 |
| `concerns_heard` · `concern_source_{출처}` | (진단) | `ConcernHeard` 사실 수, 출처별 수(기분 요인 근심이면 요인 ID, 아니면 근거 사실의 종류) |

- "차려지기 직전"은 자리가 잡히거나 모이는 동안 마지막으로 잰 틱의 값이다(차려진 틱의 첫 대화가 값을 바꾸기 전). 손님이 이미 자리에 있으면 모이기 시작한 틱에 바로 차려질 수 있어서 잡힌 동안에도 잰다.
- `lever_all`의 여는 시각(2026-12-05 구현): 06:01에는 주민 대부분이 자고 있어(24.4 5번 `asleep`) 손님이 최소 인원에 못 미친다. 그래서 그날 차릴 수 있는 동안(`GatherDay`가 오늘) 매 정시 :01에 다시 본다. `Check` 거절은 그날 다시 묻지 않는다. 결정(PM 2026-12-05, 사용자 승인 전, 구현자 기본안).

- (기록, 2026-11 계획) 중간발표 때 이 통계를 "창발 가설 검증" 근거로 쓸 수 있다.

## 8.10 디버그 도구 (인게임, 개발 빌드 전용)

- 지금 있는 것: `` ` `` 키(또는 F11)의 임시 디버그 도구 `DebugDateTool`(`View/BattleProto`, Main3D에 붙음) — 날짜·웨이브 경보·전투 시작까지 실제 Sim 틱을 빠르게 돌려 앞으로 간다(되돌리기 없음). Command를 거치지 않고 `RunState.MarkDebugUsed`로 디버그 사용을 켠다(8.8 "디버그 사용 표시"). 그리고 아래 표의 `DebugMove`.
- 미구현(계획): `~` 키로 디버그 패널: 시간 점프, 자원 조작, 사건 강제 발생, 웨이브 즉시 시작, 데이터 다시 읽기, 되돌리기(직전 자동 저장 불러오기)
- 미구현(계획): 상태 해시와 시드 표시·복사
- 미구현(계획): 캐릭터 선택 시 Utility 점수표 실시간 오버레이
- 미구현(계획): 관계 수치 직접 수정, 특성 부여·제거
- 미구현(계획): 이벤트 로그 원본 보기 (causes 링크 포함), 선택한 사실의 인과 그래프
- 디버그 조작은 Command(`Debug*`)로 보내 기록에 남기는 것이 원칙이다(지금 Command는 `DebugMove`뿐이고, 위 디버그 도구는 Command 밖에서 표시만 켠다). 디버그를 쓴 런(`RunState.DebugUsed`)은 연대기에 표시한다(연대기 표시는 미구현(계획). 지금은 저장과 상태 해시에만 들어간다).

| 디버그 Command | 인자 | 가능한 상태 | 거절 키 |
|----------------|------|-------------|---------|
| `DebugMove` | 주민, 목적지 칸 | `Life`, `Muster` | `err.no_character` · `err.wrong_phase` · `err.unreachable` |
| `DebugAddMotive` (미구현(계획)) | 주민, 동기 종류, 강도, 대상(선택) | `Life` | `err.no_character` · `err.unknown_motive` |
| `DebugStartStorylet` (미구현(계획)) | 스토리렛 ID, 배역 지정(선택) | `Life` | `err.unknown_storylet` · `err.roles_unbound` |

- **새 시스템 보기** (2026-11-19, 데모 시드 고르기용): 주민의 동기 목록과 강도, 자리 점수 표(15.3, 고른 자리와 2·3위), **줄기 진행판**(어느 쌍이 어느 줄기 몇 단계인지, 다음 단계 조건 중 무엇이 아직 거짓인지). 보기만 하는 패널은 Command가 아니다.

- 디버그 Command는 명령 사실(12.7 경로 A)을 만들지 않는다. 대신 수락되면 `RunState.DebugUsed`를 켠다.

- `DebugMove`는 Utility AI(W3) 전에 화이트박스에서 이동을 보려고 만들었다(기록). 지금은 AI가 같은 이동 API를 부르고, `DebugMove`는 도트·Main3D 화면의 디버그 이동으로 남아 있다.

## 8.11 성능 목표

| 항목 | 목표 |
|------|------|
| 프레임 | 1080p 60fps (중급 노트북). **3D는 후처리(심도·SSAO·비네트)를 켠 상태로** 잰다 |
| 주민 수 | 최대 16 + 적 최대 40 |
| 3D 드로우콜 (2026-11-19) | 기본 줌 300 이하(건물 모듈 정적 배칭, 캐릭터 GPU 인스턴싱 가능한 재질). 숫자는 3D 시험(09 9.0.11) 결과로 확정 |
| 4× 속도에서 | 틱 처리 프레임당 2ms 이하 |
| 헤드리스 90일 1회 | 5초 이내 |
| 이벤트 로그 | 90일 영구 사실 5,000개 이하, 임시 사실은 7일 창 유지 (12) |
| GC | 틱 처리 중 할당 최소화. 매 틱 LINQ·람다 캡처 금지(결정 시점 처리에서는 허용) |

## 8.12 테스트 규칙

- **이름**: `시스템_조건_기대` (예: `Payroll_TreasuryShort_PaysProRata`).
- **픽스처**: 지금 많은 테스트(`GoldenSeedTests` 등)는 실제 `StreamingAssets` 데이터를 `DataLoader.LoadAll`로 읽고 세계를 만든다(`NewRun.Create`, 골든 시드는 `HeadlessRun.Run`). 데이터 전체 로드 + 검증기 오류 0은 `DataLoaderTests.DataIntegrity_StreamingAssetsLoadWithoutErrors`가 본다(검증기 규칙 시험은 같은 파일에서 실제 데이터를 임시 폴더에 복사해 한 파일만 바꾼다).
- 미구현(계획): `TestWorldBuilder`로 필요한 정의만 인라인 JSON으로 만들고, 실제 데이터에 의존하는 테스트는 `DataIntegrityTests` 하나에 모은다.
- **골든 시드 테스트**: 고정 시드 3개로 10일을 돌린 상태 해시를 기록해 둔다. 해시가 바뀌면 테스트가 실패한다. 의도한 변경이면 PR 설명에 이유를 적고 해시를 갱신한다. 해시는 `GoldenSeedTests`의 표에 두고, 실패 메시지가 새 해시를 알려 준다(`idle` 봇, `first_winter`, 생활 단계 시작).
- **결정론 테스트**: 같은 시드 두 번 실행, 저장 → 불러오기 후 이어 실행이 같은 해시.
- 각 문서의 "구현 순서와 완료 기준" 표가 그 시스템의 최소 테스트 목록이다.
- PR 전에 EditMode 테스트 전체를 로컬 배치모드로 돌린다(CLAUDE.md의 명령).

## 8.13 협업과 Git (확정)

- 인원은 3명이다(2026-12-04 확정: 생활 · 전투 · 캠페인·세계관, 표는 `docs/process/ownership.md`). **일정은 1인 + AI 기준**으로 짠다(10 문서). 다른 인원의 작업은 여유분으로 본다.
- **브랜치**: `main`에 직접 커밋하지 않는다. `feat/`, `fix/`, `docs/`, `art/`, `data/` 접두어 + 짧은 이름.
- **PR**: 무엇을 왜 바꿨는지, 고친 명세 절, 테스트 결과(통과 수/전체)를 적는다. 리뷰는 선택, 테스트 통과는 필수.
- **커밋**: 새 `.cs`/`.asmdef`/에셋의 `.meta`를 함께 커밋한다. 바이너리 에셋은 LFS.
- **역할 분담** (2026-11-19, 2026-12-04 갱신): 전투(06의 능력·조작·전투 중 상호작용·전투 표시, 스킬트리·장비)와 캠페인·세계관(14, 시나리오·장면 연출)은 각각 팀원 담당이다. 생활 쪽에서 필요한 것은 11에 열린 질문(Q21 등)으로 남기고 직접 고치지 않는다. 전투에 닿는 공용 변경(맵 크기·성벽·접근로, 11 결정됨 구 Q22)은 합의 뒤에 한다.
- **실험**: 화면·에셋 실험은 별도 워크트리의 `Proto/` 씬에서 하고 시작 장면 `Main3D.unity`와 기존 경로를 건드리지 않는다(09 9.0.11 3D 시험 방식). 결과는 보고서와 PR로 남기고, 채택하면 명세를 먼저 고친 뒤 옮긴다.
- **충돌 줄이기**: 씬(`Main3D.unity`)과 큰 프리팹은 한 번에 한 사람만 고친다. 기능은 가능하면 별도 프리팹으로 만들어 씬에는 끼우기만 한다. 데이터 JSON은 파일을 기능별로 쪼개 같은 파일을 동시에 고치지 않게 한다.
- **CI**: 지금은 두지 않는다(로컬 테스트). 필요하면(처음 계획은 중간발표 뒤, 기록) GameCI로 EditMode 테스트를 붙인다(11 Q18).

## 8.14 에이전트와 일하는 규칙

규칙의 원천은 저장소 루트의 `CLAUDE.md`다. 같은 목록을 여기에 다시 적지 않는다(2026-12-04, 두 곳이 어긋나던 것을 정리).

| 무엇 | 어디 |
|------|------|
| 늘 지킬 규칙, 무엇을 할 때 무엇을 읽는지 | `CLAUDE.md` |
| 영역별 세부 규칙 (Sim·View·데이터·테스트·명세·에셋) | `.claude/rules/` |
| 작업 단계와 넘어가는 조건 | `docs/process/pipeline.md` |
| 테스트·측정·캡처 실행 | `docs/process/testing.md`, 도구 `Tools/agent/` |
| Git·PR | `docs/process/git-pr.md` |
| 팀 분담 | `docs/process/ownership.md` (8.13의 역할 분담을 표로 옮김) |
| 지금 상태 | `docs/status/STATUS.md` |

기계가 잡을 수 있는 규칙(Sim 금지 API, 데이터 JSON 문법, `.meta` 짝, 커밋 금지 경로, `main` 직접 커밋)은 `Tools/agent/check_rules.py`가 검사한다. Claude Code에서는 편집 직후와 커밋 직전에 훅으로 자동 실행된다.
