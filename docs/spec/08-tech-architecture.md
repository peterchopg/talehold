# 08. 기술 아키텍처

## 8.1 스택

| 항목 | 선택 | 비고 |
|------|------|------|
| 엔진 | Unity 6.3 LTS (6000.3.28f1) | |
| 렌더 | URP 2D Renderer | 2D 조명은 선택(분위기용) |
| 맵 | Tilemap, Grid 레이아웃 *Isometric Z as Y* | 정렬 축: Transparency Sort Mode = Custom Axis (0, 1, 0) |
| 캐릭터 애니메이션 | 2D Animation + PSD Importer 패키지 | 본 리깅 페이퍼돌 (09 문서) |
| 데이터 | JSON (`com.unity.nuget.newtonsoft-json`) | LLM이 쓰고 사람이 diff 보기 쉬움 |
| UI | uGUI (또는 UI Toolkit) | 둘 중 하나로 통일. 바이브코딩 레퍼런스가 많은 uGUI 권장 |
| 테스트 | Unity Test Framework (EditMode) | 시뮬레이션 로직 위주 |
| 버전 관리 | Git + Git LFS (이미지·오디오) | `.gitattributes`에 png/psd/wav/ogg LFS 지정 |

## 8.2 가장 중요한 원칙: 시뮬레이션과 화면의 분리

```
┌────────────────────────────┐
│ Talehold.View (MonoBehaviour)│  렌더, 애니메이션, UI, 입력, 카메라, 사운드
│   - 시뮬레이션 상태를 읽고 그림  │
│   - 플레이어 입력을 Command로 변환│
└──────────────┬─────────────┘
               │ 읽기 + Command 전달 + 이벤트 구독
┌──────────────▼─────────────┐
│ Talehold.Sim (순수 C#)        │  시간, 캐릭터, AI, 관계, 사건, 전투, 로그
│   - UnityEngine 참조 금지      │
│   - 결정론적                   │
└──────────────┬─────────────┘
               │ 정의 데이터 로드
┌──────────────▼─────────────┐
│ Talehold.Data (정의 + 로더)    │  JSON → 불변 정의 객체
└────────────────────────────┘
```

- `Talehold.Sim` 어셈블리는 **UnityEngine을 참조하지 않는다**(asmdef의 `noEngineReferences: true`). 그래서:
  - 화면 없이 수백 일을 빠르게 돌릴 수 있다(헤드리스 검증, 8.7)
  - 단위 테스트가 쉽다
  - 바이브코딩 시 AI가 수정 범위를 명확히 이해한다
- View는 Sim을 **읽기만** 한다. 상태 변경은 반드시 `Command`(예: `AssignJobCommand`, `IssueOrderCommand`)를 통해 Sim에 전달한다.
- 수학 타입은 Sim 내부에 자체 `Int2`/`Vec2`를 둔다(Unity 타입 의존 회피).

## 8.3 폴더 구조

```
Assets/
  Talehold/
    Sim/                    (Talehold.Sim.asmdef, noEngineReferences)
      Core/                 World, SimClock, Rng, CommandQueue, EventBus
      Characters/           Character, Stats, Skills, Traits, Needs, Mood, Memory
      AI/                   Schedule, UtilityScorer, Considerations, Actions, DecisionTrace
      Social/               Relationship, Interactions, Prejudice
      Events/               Storylet, RoleBinder, EffectDsl, Storyteller
      Combat/               BattleSim, Squads, Fear, EnemyAI, Orders
      Fortress/             Map, Zones, Workplaces, Resources, Policies, Structures
      Log/                  EventLog, LogEntry, Chronicle
      Save/                 Serializer
    Data/                   (Talehold.Data.asmdef) 정의 클래스, JSON 로더, 검증기
    View/                   (Talehold.View.asmdef)
      Map/  Characters/  Bubbles/  UI/  Camera/  Audio/
    Tools/                  헤드리스 러너, 디버그 패널 (Editor 전용 포함)
    Tests/                  EditMode 테스트
  StreamingAssets/
    Data/
      traits.json  skills.json  races.json  archetypes.json
      actions.json  interactions.json  storylets/*.json  lines/*.json
      enemies.json  campaigns/first_winter.json  policies.json
docs/
  spec/                     이 명세
CLAUDE.md                   바이브코딩 규칙 (8.10)
```

## 8.4 시뮬레이션 루프

```csharp
// View 쪽 (MonoBehaviour)
void Update() {
    accumulator += Time.unscaledDeltaTime * speedMultiplier;   // 0, 1, 2, 4
    while (accumulator >= secondsPerTick) {
        sim.Tick();                 // 생활: 1틱 = 게임 1분
        accumulator -= secondsPerTick;
    }
    view.Sync(sim.State);           // 보간 렌더
}
```

| 항목 | 값 |
|------|----|
| 생활 틱 | 1틱 = 게임 1분, 하루 1440틱 |
| 1× 속도 | 1일 60초 → 초당 24틱 |
| 4× 속도 | 초당 96틱 |
| 전투 | `BattleSim`으로 전환, 고정 스텝 0.05초 (초당 20스텝 × 배속) |

- 비싼 작업(Utility 평가)은 매 틱이 아니라 **결정 시점에만** 한다(04 문서 4.2).
- 캐릭터 이동은 Sim에서 타일 단위 경로 + 진행률로 관리하고, View가 보간한다.
- 경로 탐색: 48×48 그리드 A* 직접 구현 (규모가 작아 외부 에셋 불필요).

## 8.5 결정론과 난수

- 모든 무작위는 `Rng` 클래스 하나를 거친다. `System.Random`이나 `UnityEngine.Random`을 직접 쓰지 않는다.
- 알고리즘: PCG32 또는 xorshift128+ 직접 구현 (버전·플랫폼에 따라 결과가 바뀌지 않도록).
- **용도별 스트림 분리**: `AI`, `Social`, `Events`, `Combat`, `Generation`. 한 시스템을 고쳐도 다른 시스템의 난수 흐름이 밀리지 않게 한다.
- 순회 순서 고정: `Dictionary` 순회 결과에 의존하지 말고 ID 순으로 정렬해 처리한다.
- 같은 머신에서 같은 시드 + 같은 Command 기록이면 같은 결과가 나와야 한다. 이를 테스트로 보장한다.
  (부동소수점 때문에 플랫폼 간 완전 일치는 목표로 하지 않는다.)

## 8.6 데이터 정의

- 게임 규칙은 가능한 한 JSON 데이터로 정의한다: 특성, 행동과 고려 곡선, 상호작용, 스토리렛, 대사, 적, 웨이브, 캠페인, 정책.
- 로드 시 **검증기**가 참조 무결성(없는 특성 ID, 잘못된 조건식)을 검사하고 오류를 콘솔에 모아서 보여준다.
- 조건식과 효과는 작은 DSL로 쓴다. 예: `"relation(learner, mentor).affinity >= 40"`, `"learner.mood += 15 (5d)"`. 파서는 최소 기능만 (비교, and/or, 함수 몇 개).
- 런타임 중 JSON 핫 리로드(에디터 전용)를 지원해 튜닝 속도를 높인다.

## 8.7 이벤트 버스와 로그

- 사실은 `EventLog.Record(...)`로 만든다. 원인 링크는 이 시점에 [12. 인과 기록](12-causality.md)의 다섯 경로 규칙으로 붙고, 이후 바뀌지 않는다.
- 관계·충성·스트레스·자원 같은 추적 값은 **사실 ID를 인자로 받는 API로만** 바꿀 수 있다 (`relation.AddAffinity(entryId, delta)`). 이 제약이 인과 기록의 정확성을 보장한다.
- 기록된 사실은 `EventBus`로 발행되고, View는 이를 구독해 말풍선, 알림, 효과음을 띄운다.

## 8.8 저장

- 저장 = Sim 상태 전체를 JSON으로 직렬화 + 시드 + 런 메타데이터.
- 자동 저장: 매일 06시, 웨이브 직전, 웨이브 직후.
- 이야기 보관소: 런이 끝나면 연대기 데이터만 별도 파일로 저장 (`Application.persistentDataPath/Chronicles/`).
- 저장 포맷에 `version` 필드를 둔다.

## 8.9 헤드리스 검증 (창발 측정기)

창발 게임은 "재미있는 일이 실제로 일어나는가"를 **측정**해야 밸런싱할 수 있다.

- `HeadlessRunner`: 화면 없이 시드 N개 × 90일을 돌린다. 성주 입력은 간단한 자동 정책(봇)으로 대체한다.
- 실행: 에디터 메뉴 또는 배치모드
  ```
  Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.HeadlessRunner.Run -seeds 200 -days 90 -quit
  ```
- 출력 (CSV + 요약):

| 지표 | 의미 |
|------|------|
| 우정·적대 성립 수 | 관계가 움직이는가 |
| 명령 거부 수 / 경고 동반 비율 | 4.6의 가드레일 |
| 특성 변화 수 | 경험이 사람을 바꾸는가 |
| 영웅 탄생 수, 탄생자의 시작 직무 | "평범한 주민이 영웅이 되는가" |
| 사건 카테고리별 발생 수 | 사건 편중 확인 |
| 인과 사슬 길이 분포 | 사건들이 서로 이어지는가 |
| 사망·함락 시점 분포 | 난이도 |
| 동일 시드 재실행 결과 해시 | 결정론 확인 |

- 중간발표 때 이 통계를 "창발 가설 검증" 근거로 쓸 수 있다.

## 8.10 디버그 도구 (인게임, 개발 빌드 전용)

- `~` 키로 디버그 패널: 시간 점프, 자원 조작, 사건 강제 발생, 웨이브 즉시 시작
- 캐릭터 선택 시 Utility 점수표 실시간 오버레이
- 관계 수치 직접 수정, 특성 부여·제거
- 이벤트 로그 원본 보기 (causes 링크 포함)

## 8.11 성능 목표

| 항목 | 목표 |
|------|------|
| 프레임 | 1080p 60fps (중급 노트북) |
| 주민 수 | 최대 16 + 적 최대 40 |
| 4× 속도에서 | 틱 처리 프레임당 2ms 이하 |
| 헤드리스 90일 1회 | 5초 이내 |

## 8.12 바이브코딩 운영 규칙 (CLAUDE.md에 들어갈 내용)

1. 이 명세(`docs/spec/`)를 진실의 원천으로 삼는다. 명세와 다르게 구현하면 명세를 먼저 고친다.
2. `Talehold.Sim`에 `UnityEngine`을 쓰지 않는다.
3. 무작위는 반드시 `Rng` 스트림을 거친다.
4. 새 규칙은 하드코딩보다 JSON 데이터와 고려 곡선으로 추가한다.
5. 상태를 바꾸는 모든 의미 있는 일은 `EventLog`에 원인과 함께 남긴다.
6. Sim 기능을 추가하면 EditMode 테스트를 함께 추가한다.
7. 한 번의 작업 요청은 한 시스템, 한두 파일 범위로 쪼갠다.
8. 수치는 `Balance.json` 같은 데이터로 빼고 코드에 매직 넘버를 두지 않는다.
