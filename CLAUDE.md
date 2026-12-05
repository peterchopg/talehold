# CLAUDE.md — Talehold 작업 헌법

Talehold는 Unity 6 + C#으로 만드는 **사회 시뮬레이션 + 디펜스 + 로그라이크** 게임이다. 플레이어(성주)는 주민을 조종하지 않고 그들이 살아갈 조건을 설계한다. 주민은 스스로 살고, 정해진 날 적이 온다.

이 문서는 모든 세션이 처음에 읽는다. 여기에는 **늘 지킬 것과 어디를 읽을지**만 둔다. 자세한 절차는 `docs/process/`, 게임 규칙은 `docs/spec/`, 지금 상태는 `docs/status/STATUS.md`에 있다.

## 1. 판단 기준

1. **`docs/spec/`이 진실의 원천이다.** 명세와 다르게 만들어야 하면 명세를 먼저 고치고 구현한다. 코드와 명세가 다르면 그 자체가 고칠 일이다.
2. 설계가 애매하면 디자인 필러 순서로 정한다(`docs/spec/01-vision.md`): **P1 설명 가능한 인과 > P2 창발 > P3 조건을 설계하는 성주 > P4 실패도 이야기.**
3. 일정이 애매하면 "이 일이 발표 화면에 보이는가"로 정한다(`docs/spec/10-roadmap.md`). 범위를 넓히는 일은 사용자에게 먼저 묻는다.
4. 명세가 모호하거나, 새 규칙·수치·범위를 정해야 하거나, 남의 담당 영역에 닿으면 **추측하지 말고 묻는다.** 기다리는 동안 답과 상관없는 부분은 계속한다.

## 2. 불변 규칙 (어기면 안 되는 것)

1. `Talehold.Sim`은 순수 C#이다. `UnityEngine`·Newtonsoft를 참조하지 않는다.
2. View는 Sim을 읽기만 한다. 상태는 `Command`로만 바꾼다.
3. 결정론을 지킨다. 무작위는 `Rng`의 용도별 스트림만 쓴다. 순서가 결과를 바꾸면 ID 순으로 정렬한다. Sim에서 실제 시각·`Guid`·스레드·정적 가변 상태를 쓰지 않는다.
4. 규칙과 수치는 `Assets/StreamingAssets/Data/*.json`에 둔다. 코드에 매직 넘버를 두지 않는다. 특성·직무·행동 ID로 분기하지 않는다(`if (trait == "coward")` 금지, 효과는 데이터 필드로).
5. 의미 있는 상태 변화는 원인(`causes`)과 함께 `EventLog`에 남긴다. 추적 값(관계·충성·스트레스·자원·동기)은 사실 ID를 받는 API로만 바꾼다.
6. Sim 기능에는 EditMode 테스트가 따른다. 명세의 "구현 순서와 완료 기준" 표가 최소 테스트 목록이다.
7. `main`에 직접 커밋하지 않는다. **머지는 사용자가 "머지"라고 할 때만 한다.**
8. 확인하지 않은 것을 확인했다고 쓰지 않는다. PR과 보고에는 돌린 것, 본 것, 보지 못한 것을 나눠 적는다.

영역별 세부 규칙은 해당 파일을 열 때 `.claude/rules/`에서 자동으로 붙는다(Sim·View·데이터·테스트·명세·에셋).

## 3. 작업 흐름 (요약)

모든 작업은 **착수 → 명세 → 계획 → 구현 → 검증 → PR → 머지 → 마무리**를 거친다. 단계마다 넘어가는 조건이 있다. 전문은 `docs/process/pipeline.md`.

- 한 번의 작업은 한 시스템 범위다. 큰 기능은 명세의 단계 표를 따라 **한 단계 = 한 PR**로 나눈다.
- 사건·상호작용·상태·성격 반응을 바꾸면 설계 원본을 먼저 고친다. 사건 묶음 파일(`docs/design/events/`, 18.6)에 든 스토리렛은 묶음 파일이, 그 밖은 엑셀 `docs/design/talehold-events.xlsx`가 원본이다.
- 단계를 마치면 측정값이나 화면 캡처를 보여 준다.

## 4. 무엇을 할 때 무엇을 읽나

명세는 1.2MB다. 전부 읽지 않는다. `docs/spec/README.md`의 목차에서 닿는 장만 읽고, 큰 장은 제목을 먼저 훑은 뒤 필요한 절만 읽는다.

| 하려는 일 | 먼저 읽을 것 |
|---|---|
| 처음 왔다 / 무엇부터 할지 모른다 | `docs/status/STATUS.md` → `docs/process/pipeline.md` |
| 주민 행동·AI·명령 거부 | 04, `actions.json`, `.claude/rules/sim.md` |
| 관계·상호작용·사건·스토리렛 | 05, 17(납득 규칙), 18, 21, 사건 엑셀 |
| 경제·직무·시장·급여 | 13, 23, `economy.json`·`jobs.json` |
| 시설·짓기·마을 | 15, 16, 23(새 시설 추가 절차 23.11) |
| 전투·디펜스·스킬트리·장비 | 06 — **전투 담당 영역. 고치기 전에 `docs/process/ownership.md`** |
| 캠페인·세계관·시나리오·장면 연출 | 14 — **캠페인 담당 영역** |
| 화면·UI·입력 | 07(Command 목록 7.11), `.claude/rules/view.md` |
| 틱 순서·저장·결정론·헤드리스 | 08 |
| 인과 기록·[왜?] | 12 |
| 3D 화면·에셋·동작 | 09 9.0, `docs/art/main3d.md`, `docs/process/art-pipeline.md` |
| 시작 흐름·장·연대기 | 22, 02 |
| 새 명세를 쓰거나 고친다 | `docs/process/spec-guide.md` |
| 테스트·측정·캡처를 돌린다 | `docs/process/testing.md` |
| 커밋·PR·머지 | `docs/process/git-pr.md` |
| 다른 에이전트에게 일을 넘긴다 | `docs/process/agent-ops.md` |
| 아직 정해지지 않은 것 | `docs/spec/11-open-questions.md` |

문서 전체 지도는 `docs/README.md`.

## 5. 자주 쓰는 명령

저장소 루트에서 실행한다. 자세한 설명과 함정은 `docs/process/testing.md`.

```bash
python Tools/agent/check_rules.py            # 규칙 검사 (몇 초, Unity 없이)
python Tools/agent/unity.py test             # EditMode 전체 (6~8분, 백그라운드 권장)
python Tools/agent/unity.py test --filter 이름
python Tools/agent/unity.py headless --seeds 4 --days 7    # 짧은 진단
python Tools/agent/unity.py headless --seeds 20 --days 30  # 균형 측정 (수 분, 백그라운드)
```

- **Unity 에디터가 그 폴더를 열고 있으면 배치모드는 실패한다.** 도우미가 미리 알려 준다. 사용자에게 닫아 달라고 하거나 다른 워크트리에서 돌린다.
- 새 `.cs`·에셋에는 Unity가 만든 `.meta`를 함께 커밋한다. PNG·FBX 등은 Git LFS다.
- 새 입력·결정·행동·사실에는 문자열 키가 필요하다(`strings/ko.json`). 빠지면 테스트가 무더기로 깨진다.

## 6. 프로젝트 한눈에

- Unity 6.3 LTS `6000.3.28f1`, URP. 시작 장면 `Assets/Scenes/Main3D.unity`(빌드 0번). 옛 등각 도트 화면 `Main.unity`는 비교용이다.
- 어셈블리: `Talehold.Data`(정의·JSON·저장 DTO) ← `Talehold.Sim`(순수 C#) ← `Talehold.View`(MonoBehaviour). 도구는 `Talehold.Tools.Editor`, 테스트는 `Talehold.Tests.EditMode`, 실험은 `Talehold.Proto`.
- 코드 `Assets/Talehold/`, 데이터 `Assets/StreamingAssets/Data/`, 3D 에셋 `Assets/Art3D/`, 에디터 밖 도구 `Tools/`와 `docs/art/tools/`.

## 7. 사람과 일하는 방식

- **모든 설명·질문·요약·PR·커밋 본문·코드 주석·명세는 한국어로 쓴다.** 평서체("~한다"), 짧은 문장.
- 팀은 3명이고 분담이 있다(`docs/process/ownership.md`): **생활**(생활 사건, 주민 판단·상호작용, 에셋 제작) · **전투**(06, 스킬트리·장비 포함) · **캠페인·세계관**(14, 시나리오·장면 연출). 에이전트는 자기를 부른 사람의 영역에서 일한다. 남의 영역은 직접 고치지 않고 `docs/spec/11-open-questions.md`에 제안으로 남긴다.
- 외부 사이트에서 무언가를 만들거나 내려받기 전에, 돈·포인트가 드는 일 전에 사용자에게 묻는다. 비밀번호·인증 코드는 사용자가 넣는다.
- 오래 걸리는 일은 작게 먼저 재고(4시드 × 7일), 큰 측정은 백그라운드로 돌린다. 기다리는 동안 무엇을 하는지 짧게 알린다.
- 세션을 마칠 때는 `docs/process/agent-ops.md`의 마무리 절차를 따른다(상태 문서 갱신 포함).

## 8. 지금 상태

@docs/status/STATUS.md
