# 24. 성주의 손잡이 (초안)

> 상태: 초안 2026-12-05 · 검토 반영 2026-12-05 · PM 검토 2차 반영 2026-12-05 · 규칙 확정 전. 원안은 PM 설계 결정 2판(2026-12-05)이고, 방향은 `docs/design/v2-direction.md` 3.1이다.
> - 이 장의 모든 규칙과 수치는 사용자 승인 전이다(11 Q81). 원안에서 온 규칙은 따로 표시하지 않는다. **초안이 원안의 빈칸을 채운 곳**에는 `결정(PM 2026-12-05, 사용자 승인 전)`을 붙인다. 표에서는 "근거" 열에 적는다.
> - 수치는 24.11의 표와 24.15의 판정 기준 표에만 둔다. 본문은 필드 이름으로 가리킨다.
> - 닿는 장: 02 2.4, 03 3.9, 04 4.6·4.15, 05 5.0·5.3·5.4·5.7, 07 7.5·7.8·7.11·7.13, 08 8.4·8.5·8.6·8.8·8.9, 12 12.3·12.5·12.6·12.7, 13.7·13.9·13.10·13.11, 15 15.3, 16 16.7, 17.5·17.6. 고칠 곳은 24.16에 모았다. 실제로 고치는 것은 각 단계의 PR이다.

## 24.1 왜 하나

2026-12-05 플레이 평가(`docs/design/playtest-2026-12-05.md`)에서 9일 동안 의미 있는 선택은 9번이었다. 하넬·오스왈드가 쓰러진 뒤 죽기까지 열 시간 동안 화면은 무엇을 하면 살릴 수 있는지 말하지 않았다. 보는 재미는 있는데 성주가 할 일이 모자라다.

이 장은 성주에게 **세 번째 자원(짬)**과 그것을 쓰는 **자리**를 준다. 일이 터지기 전에는 **징후**가 보이고, 큰 상실 뒤에는 **되짚기**가 남는다.

- 목표: 하루에 의미 있는 끼어듦 3~6번. 끼어듦은 사실로 남고 [왜?] 사슬에 보인다.
- "늘 다 쓰는 것이 정답"이면 실패다. 손잡이마다 맞교환이 있어야 한다(24.15에서 잰다).

디자인 필러:
- **P3 조건을 설계하는 성주**: 성주는 명령하지 않고 자리를 연다. 자리에 누가 있느냐가 일어나는 일을 정한다.
- **P1 설명 가능한 인과**: 자리·약속·징후·되짚기는 모두 사실과 원인 링크로 남는다. 되짚기는 기록에서만 뽑는다.
- **P2 창발**: 자리에서 일어나는 일은 스토리렛이 정한다. 같은 식탁도 누구를 앉히느냐에 따라 다르다.
- **P4 실패도 이야기**: 되짚기는 꾸짖지 않는다. 함락 화면에도 붙는다.

## 24.2 원칙

1. **손잡이는 늘 거기 있다.** 성주에게 주기적으로 선택 창을 띄우지 않는다. 짬은 시각에 묶인 칸이 아니다. "몇 시에 해야 하는 일"을 만들지 않는다.
2. **관계에 직접 명령하지 않는다**(05 5.0). "화해해라", "친해져라" 같은 자리·갈래는 없다. 식탁은 사이를 바꾸라는 명령이 아니다. 손님을 한자리에 앉히는 조건이고, 사이는 손님 쌍의 상호작용 판정(24.5 식탁의 대화)이 정한다.
3. **근거 없는 일은 없다**(17.2). 상과 꾸짖음은 인용할 사실이 있어야 한다. 징후는 상황과 근거만 말한다. 되짚기는 지어내지 않는다.
4. **코드는 작고 내용은 데이터다.** 자리·갈래·약속·징후의 종류는 JSON이다. 코드는 종류 ID·특성 ID·직무 ID·행동 ID로 분기하지 않는다. 성격으로 갈리는 반응은 자리 사건(스토리렛)의 조건으로 쓴다.
5. **공용 뼈대에는 덧붙이기만 한다**(11 Q73). Command는 하나(`HoldOccasion`)를 7.11 표 끝에 더한다. 틱 순서에 새 단계를 넣지 않는다. Rng는 있는 스트림만 쓴다. 닿는 곳은 24.14에 모았다.
6. **전투에 닿지 않는다.** 전투 단계의 자리는 없다. 전투 명령·전투 능력·06·14 본문은 고치지 않는다.

## 24.3 짬

| 항목 | 규칙 | 근거 |
|------|------|------|
| 뜻 | 성주의 세 번째 자원(은·일손·짬). 코드 이름 `Attention`, 화면 이름 "짬" | 원안 |
| 상태 | `World.Lord.Attention`(정수). 시작값 `lord.attentionStart` | 원안 |
| 차기 | 매일 `lord.attentionHour`(06:00)에 `lord.attentionPerDay`만큼 찬다. 02 2.4의 06:00 처리(시설 열림 판정, 23.5) 뒤에 붙인다. 틱 순서에 새 단계를 넣지 않는다. 차기도 사실 ID를 받는 API로 한다(아래 "바꾸는 API") | 원안 / 사실을 남기는 것은 결정(PM 2026-12-05, 사용자 승인 전) |
| 상한 | `lord.attentionMax`. 넘는 몫은 버린다. 돌려받은 짬(24.4 접기)과 전투 뒤 짬도 상한에서 자른다 | 원안 / 상한 값 6(사흘 치)과 자르기는 결정(PM 2026-12-05, 사용자 승인 전) |
| 전투 뒤 | 웨이브가 끝나 런 단계가 `BattleResult`에서 `Life`로 돌아올 때 `lord.attentionAfterWave`만큼 찬다. 원인은 그 단계 전환 사실(`LogType.Phase` / `Life`)이다. 0이면 없다. 걸이 자리는 웨이브 경보의 자리 접기와 같다(`RunState.TransitionTo`, 11 Q89). `Prologue`에서 `Life`로 가는 첫 전환에는 주지 않는다 | 결정(PM 2026-12-05, 사용자 승인 전). 전투 뒤는 돌볼 사람이 가장 많은 때다 |
| 쓰기 | 자리를 열 때 자리 종류의 `attention`만큼 준다(24.4). **짬은 자리를 여는 데만 든다.** 있던 Command(약초 탐색·직무 배치·짓기·비축 구매·정책)에는 짬을 붙이지 않는다 | 원안 / 있던 Command에 붙이지 않는 것은 결정(PM 2026-12-05, 사용자 승인 전). 7.11의 있던 줄을 바꾸지 않고, 위기에 대응하는 손에 세금을 매기지 않는다 |
| 벌 | 쓰지 않아도 벌이 없다. 며칠 모았다가 한꺼번에 쓸 수 있다. 상한이 사흘 치라 경보·전투로 손잡이를 못 쓰는 날의 짬이 버려지지 않는다 | 원안 / 사흘 치는 결정(PM 2026-12-05, 사용자 승인 전) |
| 바꾸는 API | 짬을 바꾸는 함수는 모두 사실 ID를 받는다. 예외는 없다. 쓰기는 `HoldOccasion` 명령 사실, 돌려받기는 `OccasionCancelled` 사실, 차기는 `AttentionRefilled` 사실(24.12), 전투 뒤는 단계 전환 사실. ID가 없으면 바꿀 수 없다. 쓴 양·돌려받은 양·찬 양은 앞의 셋에서는 그 사실의 문구 인자에 담는다("짬 −1") | 원안 기본안("자리 사실에 짬 −1을 담는다") / 모든 변화에 사실 ID를 받는 것은 결정(PM 2026-12-05, 사용자 승인 전). 불변 규칙 5에 예외를 두지 않는다 |
| 장부 | 짬은 기여 장부를 갖지 않는다. 12.6 "장부가 붙는 값" 표에 넣지 않는다 | 결정(PM 2026-12-05, 사용자 승인 전) |

- 장부를 두지 않는 까닭: 기여 장부는 여러 사건이 조금씩 바꾸는 값(12 12.1 "출처 추적 값")의 상위 기여자를 고르려고 둔다. 짬은 바뀔 때마다 그 변화의 사실이 하나 있다(위 "바꾸는 API"). [왜?]는 그 사실을 따라가면 된다. 상위 기여자를 고를 일이 없다. 결정(PM 2026-12-05, 사용자 승인 전).
- **06:00 처리의 사실**: 지금 06:00 하루 처리(시설 열림 판정, `FacilityUnlocks.Run`)는 시설이 새로 열린 날에만 사실(`FacilityUnlocked`)을 남긴다(2026-12-05 확인, `Sim/Fortress/FacilityUnlocks.cs:54·82`). 날마다 남는 사실이 없으므로 차기는 따로 사실 `AttentionRefilled`(중요도가 가장 낮은 1, 피드에 띄우지 않는다)를 남긴다. 찬 양이 0이면(이미 상한) 남기지 않는다. 00:00의 하루 세수 사실(`DailyTax`, 세수가 0이면 남기지 않는다, `Sim/Economy/EconomyState.cs:131-132`)과 같은 방식이다. 결정(PM 2026-12-05, 사용자 승인 전).
- **짬이 다른 결핍과 다투는 곳**은 짬 자체가 아니라 자리의 대가다: 식량·은화·일손 시간·식당 자리(24.4 대가 표). 짬은 "오늘 누구를 돌볼까"를 고르게 하고, 대가는 "그 돌봄이 무엇과 바뀌나"를 고르게 한다. 지배 전략 판정(24.15)은 그대로 둔다. 결정(PM 2026-12-05, 사용자 승인 전).

## 24.4 자리 (Occasion) — 공통 규칙

**자리**: 성주가 여는 만남. 종류는 `occasions.json`의 데이터다. 1차 종류는 식탁(`dinner`, 24.5), 부름(`audience`, 24.6), 둘러보기(`inspection`, 24.10, 되면)다.

### Command

`HoldOccasion` 하나로 모든 종류를 연다. 종류를 늘려도 7.11 표가 늘지 않는다.

| 인자 | 뜻 | 쓰는 종류 | 근거 |
|------|----|-----------|------|
| `kind` | 자리 종류 ID | 모두 | 원안 |
| `participants` | 주민 ID 목록. 처리기가 `CharacterId` 순으로 정렬해 담는다 | 식탁·부름 | 원안 |
| `facility` | 시설 ID | 둘러보기(대상 시설), 약속 `build_facility`(지을 시설) | 원안 |
| `option` | 갈래 ID. 식탁은 `drink` 또는 없음, 부름은 24.6의 갈래 | 식탁·부름 | 원안 |
| `cite` | 인용 사실 ID(`EntryId`) | 부름 `reward`·`reward_generous`·`reprimand` | 결정(PM 2026-12-05, 사용자 승인 전) |
| `promise` | 약속 종류 ID(24.7) | 부름 `promise` | 결정(PM 2026-12-05, 사용자 승인 전) |
| `subject` | 다른 주민 ID | 약속 `separate_from` | 결정(PM 2026-12-05, 사용자 승인 전) |

- 원안의 인자 넷(`kind`·`participants`·`facility`·`option`)에 셋을 더했다. 부름의 상·꾸짖음·약속이 무엇을 가리키는지 입력 기록에 남아야 재현된다(08 8.8, 직렬화 순서는 24.14).
- 가능한 상태: `Life`.

### 거절 (판정 순서)

사람·장소·근거를 먼저 보고, 짬과 비용은 마지막에 본다. 비용을 낼 수 있어도 장소가 막혔으면 장소 쪽 까닭이 먼저 보인다. 순서는 결정(PM 2026-12-05, 사용자 승인 전).

| 순서 | 조건 | 거절 키 | 근거 |
|------|------|---------|------|
| 1 | 생활 단계가 아니다 | `err.wrong_phase` (있음) | 원안 |
| 2 | 없는 자리 종류 | `err.unknown_occasion` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 3 | 없는 갈래, 또는 그 종류에 갈래가 필요한데 없다 | `err.unknown_option` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 4 | 인원이 `participants` 범위 밖이거나 같은 사람이 두 번 들었다 | `err.occasion_size` | 원안 |
| 5 | 그 사람이 올 수 없다(아래) | `err.occasion_unavailable` | 원안 |
| 6 | 같은 사람이 그 종류의 자리에 그날 `dailyPerPerson`번 이상 들었다(잡힌 자리 포함, 차리는 날로 센다) | `err.occasion_daily_limit` | 원안 |
| 7 | 장소를 쓸 수 없다: 장소 시설이 공사·옮기는 중·파손이다, 막을 가구가 맵에 `gather.furnitureCount`개 없다, 그날 같은 장소에 이미 잡힌 자리가 `gather.perDay`개다 | `err.occasion_place` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 8 | 부름의 시각이 `gather.slots` 밖이다(24.6) | `err.occasion_time` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 9 | 둘러보기: 대상 시설이 지어지지 않았다 | `err.no_facility` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 10 | 갈래의 인용 사실이 없거나 맞지 않다 | `err.no_cite` | 원안 |
| 11 | 약속: 상한에 닿았다 | `err.no_promise_slot` | 원안 |
| 12 | 약속: 지금 걸 수 없다(24.7) | `err.promise_unavailable` | 원안 |
| 13 | 짬이 모자란다 | `err.no_attention` | 원안 |
| 14 | 식량이 창고와 시장을 합쳐 모자란다 | `err.no_food` | 원안 |
| 15 | 술이 창고와 시장을 합쳐 모자란다 | `err.no_drink` | 결정(PM 2026-12-05, 사용자 승인 전). 있는 `err.no_stock`("시장에 그 물건이 없습니다")은 뜻이 달라 쓰지 않는다 |
| 16 | 은화가 모자란다(상, 또는 시장에서 사야 할 식량·술 값) | `err.no_silver` (있음) | 원안 |

**올 수 없는 사람**(5번). 결정(PM 2026-12-05, 사용자 승인 전). 모두 상태나 데이터 필드로 판정한다. 행동 ID·직무 ID로 가르지 않는다.

- 상태가 `Active`가 아니다(`Away`·사망·탈영 등).
- 부상이 `Severe`·`Dying`이다(누워 있다).
- 자고 있다(활동 `Sleeping`). 깨우지 않는다.
- 성 밖 일에 묶여 있다. 채집·탐색·지형 작업이 저마다 아는 "성 밖에 있음" 판정을 단계 1a에서 함수 하나(`OutsideWork.IsOut(world, c)`)로 모은다. 그 함수를 부른다.
- 지금 행동의 범주(`actions.json` `category`)가 자리 종류의 `unavailableCategories`에 든다(처음 값 `breakdown`, 붕괴 중).
- 다른 자리에 `Gathering`·`Held`로 잡혀 있다. `Booked`는 막지 않는다. 그 자리가 모이기 시작할 때 그 사람이 이 자리에 있으면 24.4 "모이는 동안"의 규칙대로 다시 시도한다.

- 판정은 `Occasions.Check(world, command)`(순수 함수)에 둔다. 화면의 미리보기와 봇이 같은 함수를 쓴다(23장의 `FacilityOrders.Check`와 같은 방식).
- 화면이 쓰는 읽기 질의(상태·해시·저장·난수에 닿지 않는다). 판정이 같은 함수를 쓴다(셈은 한 곳에만 있다). 결정(PM 2026-12-05, 사용자 승인 전).
  - `Occasions.Quote(world, def, 손님 수)`: 짬, 식량, 창고에서 낼 몫, 시장에서 살 몫, 그 은화 값(지금 시세 × 살 몫), 차리는 날, 시각. 손님이 최소 인원보다 적어도 값을 낸다(고르는 중에 보인다). 판정 14·16번이 이 값을 본다. 은화 값은 금고에 있어야 하는 액수다. 실제로 금고에서 빠지는 값(`SilverPaid`)은 시장 재고의 맡긴 이가 요새 자신이거나 세금이 금고로 돌아오면 이보다 작다.
  - `Occasions.AtDailyLimit(world, def, 사람, 날)`: 그 사람이 그날 그 종류 자리에 이미 `dailyPerPerson`번 들었는가(6번과 같은 셈). 화면의 사람별 까닭은 `occasion.why.daily_limit`("오늘은 이미 불렸다")이다.
  - `Occasions.CheckOpen(world, kind)`: 사람과 상관없는 판정(1·2·7·13번과 최소 인원의 14·16번). 띠의 [식탁]이 막힌 까닭이다(07 7.17).

### 자리의 진행

자리마다 런 안 순번 `OccasionId`를 준다. 상태는 아래 다섯이다. 결정(PM 2026-12-05, 사용자 승인 전).

| 상태 | 들어가는 때 | 하는 일 |
|------|-------------|---------|
| `Booked` (잡힘) | Command 수락 | 짬과 비용을 낸다. 손님 명단이 "성주의 하루" 띠에 걸린다 |
| `Gathering` (모이는 중) | 종류의 `gather.when`: `now`면 바로, `hour`면 `gather.hour` | 장소 가구의 자리를 이 자리 몫으로 막는다(24.5). 참석자마다 `gather.action`(장면 행동, 04 S 표)을 시작한다. 지금 행동을 끊을 수 없는 사람(`BusyUntilTick`)은 매 틱 다시 시도한다 |
| `Held` (차려짐) | 모든 참석자가 장소에 도착했다 | 사실 `OccasionHeld`. 바탕 효과와 자리 사건(아래) |
| `Done` (끝) | 차려진 뒤 `gather.durationMinutes`가 지났다 | 참석자의 자리 행동을 끝낸다. 자리 몫 막기를 푼다 |
| `Cancelled` (접힘) | 아래 "접기" | 짬과 비용을 돌려준다. 사실 `OccasionCancelled` |

- **자리 행동에 묶이기**: 참석자가 자리 행동을 시작하면 `Done`이나 `Cancelled`까지 재평가를 받지 않는다(04 4.2 자리 행동의 예외. 구현 방식은 그곳에 적는다). 먼저 온 손님은 장소에서 기다린다. 자리 행동의 길이는 행동 정의가 아니라 자리가 정한다(`gather.durationMinutes`). 그래서 `S18_SceneDine`·`S19_SceneAudience`의 정의에는 길이를 두지 않는다.
- **모이는 동안 빠지는 사람**: 올 수 없게 된 참석자(위 5번 조건)는 명단에서 빠진다. 남은 인원이 최소 인원보다 적으면 자리를 접는다.
  - 아직 자리 행동을 시작하지 않은 참석자는 까닭이 잠깐인 것(자는 중·성 밖·지금 행동의 범주·다른 자리)이면 빼지 않고 기다림 한도 안에서 매 틱 다시 시도한다. Active가 아니거나 중상이면 바로 빠진다. 완료 기준 "접힘은 기다림 한도 안에서만 난다"와 맞춘 것이다. 기본안. 결정(PM 2026-12-05, 사용자 승인 전).
  - 자리 행동을 시작한 참석자는 다른 행동이 끼어들면(인터럽트·이야기 장면) 빠진다. 자리로 가는 길이 막혀 자리 행동이 저절로 끝났으면 빼지 않고 다시 시도한다. 기본안. 결정(PM 2026-12-05, 사용자 승인 전).
  - 막은 자리 가운데 손님에게 쥐어 줄 자리는 번호 순이되, 다른 사람이 서 있는 칸의 자리는 뒤로 미룬다. 쉬는 사람은 길을 비키지 않아(이동의 길 비키기는 `Idle`인 사람만 움직인다) 그 칸에 닿지 못한다. 기본안. 결정(PM 2026-12-05, 사용자 승인 전).
  - 사람이 빠져 접힌 자리의 `OccasionCancelled`는 계기 사실을 붙이지 않는다(빠짐은 상태 변화라 사실이 없다). 원인은 자리를 잡은 Command다.
- **기다림 한도**: `gather.timeoutMinutes` 안에 다 모이지 못하면, 모인 사람이 최소 인원 이상이면 그대로 차린다. 아니면 접는다.
- **접기**: `Booked`·`Gathering` 자리를 접으면 짬과 식량·술을 창고로 돌려준다. 시장에서 산 몫도 창고로 간다(은화로 돌려주지 않는다). 장면 행동 중인 참석자는 그 행동을 끝낸다. 사실 `OccasionCancelled`를 남긴다.
- **장소가 바뀌면**: `Booked`·`Gathering` 동안 장소 시설이 승급·이동해 가구 번호가 바뀌면(15 15.3 `Rebuild`) 같은 규칙(24.5 장소)으로 가구를 다시 고른다. 고를 가구가 없으면 접는다(계기 = 그 시설 사실).
- **웨이브 경보**: 런 단계가 `WaveAlert`로 바뀌면 `Booked`·`Gathering` 자리를 모두 접는다(원안). `Held`는 효과가 이미 적용됐으므로 그대로 둔다. 전투 단계의 자리는 없다. 걸이 자리는 `RunState.TransitionTo`의 기존 걸이 자리(성 밖 의뢰 끊기 옆)이고, 전투 상태·명령에는 닿지 않는다(11 Q89).
- **처리 순서**: 자리는 `OccasionId` 순으로 처리한다. 진행(도착·차려짐·식탁의 대화·기다림 한도·끝)은 틱 4단계 끝이다. 08 8.4 4단계 표의 "옛 장면 진행"(기록, 폐기)을 되살리는 것이 아니다. `Occasions`의 새 처리를 그 단계 끝에 덧붙인다.

### 자리 기록

**자리 기록**: 끝나거나 접힌 자리도 `World.Occasions`에 런 끝까지 남긴다. 항목: `OccasionId`·종류·갈래·참석자·인자(시설·인용 사실·약속·다른 주민)·상태·잡힌 틱·차린 날·차려진 틱·낸 비용(짬·식량·술·은화)·막은 가구. 저장·해시에 든다(24.14). 결정(PM 2026-12-05, 사용자 승인 전).

- 하루 상한(6번), 같은 장소의 하루 수(7번), 되풀이(24.6), 이미 인용된 사실(24.6), 어휘 `attended`·`othersAttended`(24.11)는 모두 이 기록을 읽는다. 사실의 문구 인자를 읽어 판정하지 않는다.

### 바탕 효과와 자리 사건

- 자리 종류와 갈래마다 **바탕 효과**(`baseEffects`, 05 5.7 효과식)를 둔다. 자리 사건이 하나도 맞지 않아도 빈손이 아니다.
- 바탕 효과의 배역 이름: `guest`(참석자), `victim`(꾸짖음의 인용 사실에서 참석자를 뺀 관련자, 24.6). 효과식은 배역 하나에 한 사람이므로, 여럿이면 `CharacterId` 순으로 한 사람씩 같은 식을 적용한다. 효과의 출처 ID는 `occasion.{kind}`(갈래가 있으면 `occasion.{kind}.{option}`)이고, 기분 요인 ID는 05 5.7 규칙대로 `event.occasion.{kind}`(·`.{option}`)가 된다. 결정(PM 2026-12-05, 사용자 승인 전).
  - 갈래가 있는 자리는 종류의 바탕 효과(출처 `occasion.{kind}`)를 먼저, 갈래의 바탕 효과(출처 `occasion.{kind}.{option}`)를 그 뒤에 적용한다. 그래서 술을 올린 식탁의 손님도 "성주의 식탁에 불렸다"를 받고, 술 갈래는 바탕 효과가 없다(24.5). 갈래만 바탕 효과를 갖는 부름(24.6)은 이 규칙으로도 출처가 `occasion.audience.{option}`이다. 결정(PM 2026-12-05, 사용자 승인 전).
- **자리 사건**: 트리거 `onOccasion`인 스토리렛(05 5.7에 더한다). 자리 사실이 계기이고 참석자가 배역이다. 성격·관계·기억·동기·그날의 상태가 조건이다.
- 자리 하나에 자리 사건은 많아야 하나다. 후보(종류·갈래가 맞고, 모든 배역이 묶이고, 조건이 참인 것) 가운데 `weight`로 하나를 고른다(`Events` 스트림). 결정(PM 2026-12-05, 사용자 승인 전).
- 적용 순서: 자리 사건 고르기 → 바탕 효과 → 자리 사건 효과. 뽑힌 자리 사건에 `replacesBase`(24.11)가 있으면 바탕 효과를 건너뛴다(말수가 적은 사람이 근심을 하나만 말하는 갈래 같은 것). 결정(PM 2026-12-05, 사용자 승인 전).
- 이 처리는 틱 9단계(`onFact` 처리)에서 `OccasionHeld` 사실을 받아 한다. 사실은 4단계 끝에 기록되므로 같은 틱에 처리된다.

**자리 사건 엔진의 규칙** (단계 2a). 결정(PM 2026-12-05, 사용자 승인 전). 필드와 어휘의 모양은 24.11, 스토리렛 일반 규칙은 05 5.7이다.

| 항목 | 규칙 |
|------|------|
| 계기 | `trigger.type: "onOccasion"`, `trigger.occasion`(자리 종류, 필수), `trigger.option`(갈래, 선택. 있으면 그 갈래의 자리에서만, 없으면 갈래와 상관없이). 단계 1b가 9단계에서 하던 바탕 효과는 이 처리 안으로 들어왔다. 자리 사건이 하나도 맞지 않으면 바탕 효과만 적용하고, 결과와 상태 해시는 단계 1b와 같다 |
| 배역 범위 | 배역마다 `from`(24.11)이 정한 범위에서 묶는다. 범위 안의 사람은 묶는 그 틱의 자리 기록과 상태로 정한다 |
| 배역 묶기 | **남김없이, 정해진 차례로, 무작위 없이** 묶는다. 배역 차례대로 후보를 `priority` 내림차순 → `CharacterId` 오름차순으로 늘어놓고, 뒤 배역까지 모두 묶이고 `conditions`도 참인 **첫 조합**을 쓴다(되짚기). 한 사람은 한 배역만 맡는다. 식탁은 많아야 네 명이라, 앞 배역을 먼저 뽑고 뒤 배역이 안 묶이면 포기하는 길(05 5.7 배역 묶기)로는 한 쌍만 맞는 식탁에서 사건을 놓친다. `hourly`·`onFact`·`scheduled`의 묶기는 그대로다 |
| filter 없는 배역 | 그 범위의 누구나 |
| 고르기 | 후보(종류·갈래가 맞고, 모든 배역이 묶이고, `conditions`가 참이고, 쿨다운·`once`에 걸리지 않은 것)를 스토리렛 ID 순으로 늘어놓고 `weight`로 하나를 뽑는다(`Events` 스트림). 후보가 없으면 난수를 쓰지 않는다. 쿨다운과 `once`는 다른 스토리렛과 같은 장부(05 5.7 스토리렛 장부)를 쓴다. 스토리텔러(05 5.7)의 정시 배수·후보 거르기·가중치 배수는 적용하지 않는다. 자리는 성주가 연 것이다 |
| 사건 사실 | 24.12 표 그대로(`Storylet` / 스토리렛 ID, 관련 캐릭터 = 배역 순서, 원인 = `OccasionHeld`(`Trigger`) + 조건 출처). 효과의 원인은 사건 사실이다. 문구 자리표시자는 배역 순서 `{0}{1}…`이고 그 뒤에 `OccasionHeld`의 첫 참석자 이름이 붙는다(onFact와 같은 꼴) |
| 자리를 뜨는 효과 | `leaveOccasion`(24.11)이 적용되면 주먹다짐 때와 같은 길로 간다(자리 행동을 끝내고 바로 다시 결정한다, 24.5). 받은 바탕 효과는 되돌리지 않는다. 남은 사람이 최소 인원에 못 미쳐도 자리는 `Done`까지 간다 |
| 장면 | 쓰지 않는다. 손님은 자리 행동에 묶여 있어 장면 행동을 시작하지 못한다. 화면에는 말풍선·피드·정보창으로 보인다 |
| 저장 | 새 상태가 없다. 자리 기록(24.4)과 스토리렛 장부(05 5.7)가 이미 저장·해시에 든다 |
| 결정론 | 같은 시드·같은 입력이면 같은 사건이 같은 배역으로 난다. 자리는 `OccasionId` 순, 후보는 스토리렛 ID 순, 사람은 위 묶기 차례 |

- 검증기(읽기 때 오류): `trigger.occasion`이 `occasions.json`에 없는 종류, `trigger.option`이 그 종류에 없는 갈래, `from`이 `participants`·`all`이 아님, `from`·`replacesBase`·`occasion.*`·`leaveOccasion`을 `onOccasion` 밖에서 씀, `leaveOccasion`의 배역이 `from: all`, `onOccasion`에 `scene`이 있음.
- 납득 검사기(17.4 검사기 1판)는 `onOccasion`을 `onFact`처럼 계기가 근거인 것으로 본다(N1 통과, N2·N8·P1·V1·F1은 그대로).

### 대가 (맞교환)

| 손잡이 | 드는 것 |
|--------|---------|
| 모든 자리 | 짬 |
| 식탁 | 손님 수만큼 식량(+고르면 술). 창고가 모자라면 시장에서 은화로 산다. 손님의 저녁 시간. 저녁 식사 때 식당 식탁을 `gather.furnitureCount`개(처음 값 1) 막는다(24.5). 앙숙을 앉히면 언쟁·모욕도 후보에 든다(24.5 식탁의 대화) |
| 부름 | 그 사람의 일 시간이나 쉬는 시간(걸어가는 시간 + 자리 시간, 24.6) |
| 상 | 은화. 맞수가 시샘한다(자리 사건) |
| 꾸짖음 | 성격에 따라 고치기도 하고 앙금이 되기도 한다(자리 사건) |
| 약속 | 기한 안에 지킬 비용(직무 바꾸기, 급여, 짓기, 비축). 어기면 충성과 믿음을 잃는다(24.7) |
| 같은 사람만 되풀이 | 인정을 바라는 다른 주민에게 "나는 불리지 않는다"가 쌓인다(아래) |

- **"나는 불리지 않는다"**: 스토리렛 조건으로 쓴다. 조건 어휘 `attended(a, '종류', 일수)`·`othersAttended(a, '종류', 일수)`와 특성 정의 필드 `recognition`(경로 `self.recognition` = 가진 특성의 `recognition` 합)을 더한다(24.11). 특성 ID로 분기하지 않는다. 이 사건 하나는 단계 2에서 반드시 만든다(24.18). 단계 2a의 `dinner_overlooked`(24.5 자리 사건 첫 묶음)가 이것이다.
- **부름에 응하지 않는 주민**(근거 있는 거부, 04 4.9와 같은 뿌리)은 뒤 단계다.

## 24.5 식탁 (`dinner`)

주민 2~4명을 저녁 식사 때 성주의 식탁에 부른다. 무슨 일이 날지는 그들이 정한다.

| 항목 | 규칙 | 근거 |
|------|------|------|
| 장소 | **식당(`canteen`)의 첫 `table` 가구**(맵 가구 순서로 가장 앞)를 성주의 식탁으로 쓴다. 성(`keep`)에는 식사 자리가 없다(가구는 `shelf`·`crate`·`war_table`이고 `war_table`은 자리가 없다) | 결정(PM 2026-12-05, 사용자 승인 전). 새 가구·시설 없이, 맵 뼈대에 닿지 않는 길 |
| 장소 데이터 | `gather.place`(시설 ID), `gather.furniture`(가구 종류), `gather.furnitureCount`(막는 가구 수, 처음 값 1). 코드는 그 시설의 그 종류 가운데 맵 가구 순서로 앞에서 `furnitureCount`개를 고른다. 식탁은 가구 하나만 막는다고 코드에 못 박지 않는다(큰 식탁, 아래) | 결정(PM 2026-12-05, 사용자 승인 전) |
| 하루에 몇 번 | 같은 장소에 하루 `gather.perDay`번. 넘으면 `err.occasion_place`. 미리보기에 "그날 식탁은 이미 잡혔다"를 보인다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 시각 | `gather.hour`(기본 일과의 저녁 식사 칸 시작). 연 때가 그 시각 전이면 그날, 그 시각이거나 뒤면 다음 날 저녁이다. 하루 상한은 차리는 날로 센다. 일과 변형(`schedule.json` `short`·`long`)의 저녁 칸은 18시가 아니지만 지금은 `gather.hour` 18(기본 일과)을 쓴다. 일과 변형을 고르는 정책이 생기면 다시 본다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 자리 막기 | `Gathering`에 들어가는 틱(2단계 `Daily`의 `gather.hour` 처리)에 그 가구의 자리를 이 자리 몫으로 막는다. 같은 틱의 결정(3단계)보다 앞이라 다른 주민이 먼저 앉지 않는다. 이미 앉아 있는 사람은 내쫓지 않는다. 그 자리가 비면 그때 막는다. 새 고정 시각을 만들지 않는다(02 2.4의 18:00 처리에 붙는다) | 결정(PM 2026-12-05, 사용자 승인 전) |
| 막기의 구현 | `Seat`에 `ReservedFor`(`OccasionId`)를 더한다. `Reserve`·`ReserveOn`·`FreeOn`·`AnyFree`·`Covers`·`Sweep`·`Rebuild`가 그것을 존중한다. 막힌 자리는 그 자리 참석자만 쥘 수 있고, `Sweep`은 쥔 사람이 없어도 막힌 자리를 풀지 않는다(15 15.3에 더한다) | 결정(PM 2026-12-05, 사용자 승인 전) |
| 모이기 | 손님마다 장면 행동 `S18_SceneDine`(식당의 막힌 자리에서 먹기, 활동 `Eating`, 배고픔을 채운다). 일하던 사람(요리사 등)은 일을 놓는다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 끼니의 질 | `S18_SceneDine`은 식당의 끼니(13.7 식사 방법 `meal`)와 같은 질로 센다. 거친 끼니 요인(`rough_meal`)을 붙이지 않는다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 비용 | 식량 `cost.foodPerGuest` × 손님 수. 연 순간 창고(`Stockpile.Food`)에서 먼저 내고, 모자란 몫은 시장 위탁 재고에서 금고로 산다(13.9 비축 구매와 같은 길, 사실 `StockpileBought`). 창고 식량은 배급(13.7)과 같은 몫이라 이것도 맞교환이다 | 원안(값은 결정) / 창고가 모자랄 때 사는 길은 결정(PM 2026-12-05, 사용자 승인 전) |
| 술 (갈래 `drink`) | 손님 수 × `drinkPerGuest`. 식량과 같은 길이다: 창고의 술 → 모자라면 시장에서 산다. 술은 선술집 주인(`innkeeper`)이 만들어 시장에 맡긴다(`EconomyState.SalesCounter`). 선술집은 시작에 잠겨 있으므로 초반에는 술이 없어 이 갈래가 잠긴다(`err.no_drink`). 판정 15번은 술의 시장 몫이 시장 재고보다 크면 거절하고, 16번의 은화는 식량과 술의 시장 몫을 합쳐 본다. 접히면 낸 술도 창고로 돌려준다(시장에서 산 몫 포함). 자리 기록의 `DrinkPaid`가 낸 술이다(창고 몫 + 산 몫). 명령 문장은 그대로다(술 수는 문구 인자 `{3}`에만 담는다). 구현 2026-12-05(단계 2a) | 원안(고를 수 있다) / 사는 길은 결정(PM 2026-12-05, 사용자 승인 전) |
| 술의 효과 | 바탕 효과가 없다. 술은 자리 사건의 조건(`occasion.drink`)으로만 쓴다(술김의 화해, 술을 멀리하는 사람의 불편). 성격으로 갈려야 할 반응을 바탕 효과로 평평하게 만들지 않는다. 그래서 갈래 `drink`는 자리 사건이 들어오는 단계 2에 연다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 바탕 효과 | "성주의 식탁에 불렸다" 기분 요인. 손님끼리 함께 먹는다: 05 5.4 "곁에 있기"가 그대로 돈다(같은 식당에서 먹기) | 원안 |
| 손님 쌍 상호작용 | **식탁의 대화**(아래). 차려진 동안 손님 쌍마다 정해진 간격으로 능동 상호작용 판정(05 5.3)을 한 번씩 한다. 무슨 일이 날지는 종류 추첨이 정한다 | 결정(PM 2026-12-05, 사용자 승인 전). 앞 초안의 "같은 일터처럼 묶기 + 배수(`pairInteractionFactor`)"를 버렸다 |

- **손님 고르는 화면**은 고른 사람들 사이의 관계 라벨을 **사실로** 보인다("가론↔미라: 앙숙"). 예상(반응)은 사실과 나눠 보인다(07 7.5, 정보 난이도). 앙숙(`hostile`·`nemesis`) 쌍이 있으면 "다툼이 날 수 있다"를 예상 쪽에 보인다.
- **자리 사건 첫 묶음**: 아래 표. 설계 원본은 사건 엑셀(`docs/design/talehold-events.xlsx` "사건 목록"의 `dinner_*` 14줄, ID는 데이터의 스토리렛 ID와 같다)이고, 사건을 더하거나 바꿀 때는 엑셀을 먼저 고친다(11 Q82의 답 전까지). 단계 2a는 ★ 넷을 `storylets/occasions.json`에 넣었고, 나머지 열은 단계 2b가 데이터만으로 더한다. 수치는 모두 처음 값이다. 결정(PM 2026-12-05, 사용자 승인 전).
  - 모두 `trigger` `onOccasion`·`dinner`, `category` `relationship`(1·5는 `personal`), 중요도는 따로 적지 않으면 3이다. 문구 `story.{id}`의 `{0}{1}{2}`는 배역 순서다. 말풍선은 사건마다 한 사람 한 줄이다(`balance.json` `bubbles.facts`, 05 5.9).
  - 앞 초안의 "서먹한 침묵"은 따로 사건으로 만들지 않는다. 밥상 이야기(`table_talk`)의 실패가 이미 그 문구를 낸다(24.11). "뜻밖의 고백"은 넣지 않는다.

| # | id · 이름 | 배역(차례대로)과 filter | 조건 | 효과 | 가중치 · 쿨다운 |
|---|---|---|---|---|---|
| ★1 | `dinner_overlooked` 나는 불리지 않는다 | `overlooked`(`from: all`): `self.recognition >= 0.5 && attended(self, 'dinner', 5) == 0 && othersAttended(self, 'dinner', 5) >= 6`, 우선 `self.recognition` | — | `overlooked.mood -= 6 (2d)` · `overlooked.loyalty -= 2` · `addMemory(overlooked, 'Overlooked')` | 2 · `perRole:overlooked` 3일 |
| ★2 | `dinner_overturned_table` 엎어진 식탁 (`replacesBase: true`) | `aggrieved`: `motive(self, 'grudge') >= 30 && self.stress >= 30`, 우선 `motive(self, 'grudge')` → `target`: `motive(aggrieved, 'grudge', self) >= 30 && relation(aggrieved, self).affinity <= -20` | — | `fortress.food -= 2` · `relation(target, aggrieved).affinity -= 4` · `addMemory(target, 'Insulted', aggrieved)` · `aggrieved.stress -= 6` · `target.stress += 4` · `target.mood -= 6 (1d)` · `aggrieved.mood -= 3 (1d)` · `leaveOccasion(aggrieved)` | 3 · `perRole:aggrieved` 3일 |
| ★3 | `dinner_drink_peace` 술김의 화해 (`option: drink`) | `first`: `motive(self, 'grudge') >= 20 && !has(self, 'teetotaler') && !has(self, 'sharp_tongue')`, 우선 `motive(self, 'grudge')` → `second`: `motive(first, 'grudge', self) >= 20 && relation(first, self).affinity > -40 && !has(self, 'teetotaler')` | — | `addMemory(first, 'Reconciled', second)` · `addMemory(second, 'Reconciled', first)` · `relation(first, second).affinity += 10` · `relation(second, first).affinity += 8` · `first.stress -= 4` · `second.stress -= 4` | 4 · `perRole:first` 3일 |
| ★4 | `dinner_drink_sharp_words` 술 오른 말 (`option: drink`) | `speaker`: `motive(self, 'grudge') >= 30 && !has(self, 'teetotaler')`, 우선 `motive(self, 'grudge')` → `listener`: `motive(speaker, 'grudge', self) >= 30 && (relation(speaker, self).affinity <= -40 \|\| (has(speaker, 'sharp_tongue') && relation(speaker, self).affinity <= -20))` | — | `relation(listener, speaker).affinity -= 8` · `addMemory(listener, 'Insulted', speaker)` · `listener.mood -= 6 (1d)` · `speaker.stress -= 5` · `listener.stress += 4` | 4 · `perRole:speaker` 3일 |
| 5 | `dinner_first_call` 뒤늦게 불린 날 | `guest`: `memory(self, 'Overlooked')`, 우선 `self.recognition` | — | `guest.mood += 8 (2d)` · `guest.loyalty += 3` · `guest.stress -= 4` | 5 · `perRole:guest` 5일 |
| 6 | `dinner_shop_talk` 일터 이야기 (중요도 2) | `master`: `self.job != 'none' && self.skill.job >= 2`, 우선 `self.skill.job` → `apprentice`: `self.job == master.job && hoursWorkedNear(master, self) >= 8 && self.skill.job.interest == 'none'` | — | `apprentice.skill.job.interest = 'interest'` · `addMemory(apprentice, 'LearnedFrom', master)` · `relation(apprentice, master).respect += 4` · `relation(master, apprentice).affinity += 3` · `apprentice.mood += 3 (1d)` | 2 · `perRole:apprentice` 5일 |
| 7 | `dinner_third_bridge` 셋째의 중재 | `mediator`(filter 없음) → `left`: `relation(mediator, self).affinity >= 30 && relation(self, mediator).affinity >= 30` → `right`: 같은 조건 그리고 `left`와의 라벨(어느 방향이든)이 `awkward`·`hostile` | `occasion.size >= 3` | 둘 사이 호감 +6씩 · 둘의 중재자 신뢰 +3씩 · 둘에게 `Comforted`(중재자) · `mediator.stress += 3` | 4 · `global` 2일 |
| 8 | `dinner_empty_chair` 빈자리 곁에 앉은 사람 | `mourner`: `motive(self, 'grief') >= 20`, 우선 그 강도 → `companion`: `relation(mourner, self).affinity >= 0 && !memory(mourner, 'Comforted', self)`, 우선 그 호감 | — | `addMemory(mourner, 'Comforted', companion)` · `mourner.stress -= 4` · `relation(mourner, companion).trust += 4` · `relation(companion, mourner).affinity += 2` · `mourner.mood += 4 (2d)` | 4 · `perRole:mourner` 1일 |
| 9 | `dinner_friend_remembered` 먼저 간 친구의 이야기 | `mourner`: `motive(self, 'grief') >= 10` → `companion`: `memory(mourner, 'Comforted', self) && relation(mourner, self).affinity >= 10`, 우선 그 신뢰 | — | 서로 호감·신뢰(+7·+5 / +5·+3) · `mourner.stress -= 3` · 기분 +5·+3 (2d) | 4 · `perRole:mourner` 2일 |
| 10 | `dinner_hurt_guest` 다친 이의 접시 (중요도 2) | `hurt`: `self.injured` → `worrier`: `motive(self, 'worry', hurt) >= 30`, 우선 그 강도 | — | `addMemory(hurt, 'Comforted', worrier)` · `relation(hurt, worrier).trust += 5` · `relation(worrier, hurt).affinity += 3` · `hurt.stress -= 5` · `worrier.stress -= 3` · `hurt.mood += 4 (2d)` | 3 · `perRole:hurt` 2일 |
| 11 | `dinner_unpaid_bowl` 밀린 품삯과 따뜻한 밥 | `owed`: `self.arrears > 0`, 우선 그 액수 → `witness`: `relation(owed, self).affinity >= 0`, 우선 그 호감 | `daysSince('WageArrearsStarted') <= 10` | `owed.loyalty -= 3` · `owed.mood -= 4 (1d)` · `addMemory(owed, 'Comforted', witness)` · `relation(owed, witness).trust += 3` | 3 · `perRole:owed` 3일 |
| 12 | `dinner_war_comrades` 함께 싸운 사람들 (중요도 2) | `first`: `memory(self, 'FoughtTogether')` → `second`: `memory(first, 'FoughtTogether', self) && relation(first, self).affinity >= -10 && relation(first, self).trust < 40` | `daysSince('WaveDefended') <= 3` | 서로 신뢰 +4·존경 +3 · 기분 +4 (1d) | 2 · `perRole:first` 5일 |
| 13 | `dinner_kept_cup` 물로 바꿔 준 잔 (`option: drink`, 중요도 2) | `abstainer`: `has(self, 'teetotaler')` → `friend`: `label(self, abstainer)`가 `friend`·`best_friend`, 우선 그 신뢰 | — | `addMemory(abstainer, 'GiftReceived', friend)` · `relation(abstainer, friend).trust += 3` · `abstainer.mood += 4 (1d)` | 3 · `perRole:abstainer` 4일 |
| 14 | `dinner_abstainer_unease` 잔을 비켜 앉은 사람 (`option: drink`, 중요도 2) | `abstainer`: `has(self, 'teetotaler')` | — | `abstainer.mood -= 5 (1d)` · `abstainer.need.social -= 5` | 2 · `perRole:abstainer` 4일 |

- **얕은 앙금은 술이 풀고, 깊은 앙금은 술이 터뜨린다.** 3과 4는 같은 식탁에서 호감의 깊이(−40)와 독설가 특성으로 갈린다. 서로 방향이 다르면 둘 다 후보가 되어 가중치로 갈린다. "앙숙 식탁의 결과가 한쪽으로 쏠리지 않는다"(24.15)의 한 축이다.
- 2는 술 없는 식탁에서 앙금이 터지는 길이다(술이 있어도 후보다. 갈래를 묻지 않는다). 한 사람이 일어나 나가고, 식탁 전체의 "불렸다" 기분이 사라진다(`replacesBase`).
- 1은 참석하지 않은 사람이 배역이다. 5일 동안 한 번도 못 앉았는데 남들의 참석이 여섯 번(둘씩 세 번, 셋씩 두 번)을 넘으면 걸린다. 첫 식탁 한 번으로는 걸리지 않는다. `Overlooked` 기억(이름 "불리지 못함", 감정 −20, 강도 40)은 5가 읽는다.
- 8 → 9는 죽음으로 친구를 잃은 사람이 다시 사람과 이어지는 두 단 사다리다. 근거는 오래 남는 `FriendDied` 기억이 아니라 날마다 옅어지는 슬픔 동기다. 슬픔이 가시면 사다리도 끝난다.
- 7은 배역 차례가 중요하다. 중재자가 첫 배역이어야 `mediator.stress += 3`이 납득 검사 N2에 걸리지 않는다.
- 5·9·12·14는 수치만 남긴다(사다리의 끝 단이거나 가벼운 신호다). 고리 검사의 "수치만 바꾸는 사건" 기준 목록에 들어간다(단계 2b).
- 술 갈래의 사건은 3·4·13·14다. 술 자체에는 바탕 효과가 없다(위 "술의 효과").
- **맞교환**: 저녁 식사 칸은 모두의 식사 시각이다. 식탁 하나를 막으면 식당에서 돌려보내지는 사람이 생길 수 있다(16.7 수요 성장의 `turnedAway`). 식당의 식탁 수는 `facilities.json`·가구 데이터를 따른다. 결정(PM 2026-12-05, 사용자 승인 전):
  - 막힌 자리 때문에 돌려보낸 수도 `turnedAway`에 넣는다. 실제로 돌려보냈다.
  - 요리사도 손님으로 부를 수 있다(맞교환). 미리보기의 예상 쪽에 "그 시각 요리사가 일터를 비운다"를 보인다(문구는 07 7.17).
  - 단계 1c에서 `lever_all`과 `basic`의 식당이 처음 커진 날을 견준다(24.15 지표 `CanteenGrowDay`). 눈에 띄게 앞당겨지면 그때 "막힌 자리의 돌려보냄을 `turnedAway`에 넣을지"를 데이터 필드로 뺀다.
  - 성 안의 전용 식탁은 뒤로 미룬다. 성(`keep`)은 전투 거점이라 가구를 바꾸려면 전투 담당과 협의해야 한다.

### 식탁의 대화

결정(PM 2026-12-05, 사용자 승인 전).

**왜 바꿨나.** 앞 초안은 손님 쌍을 정시 수동 판정(05 5.4)에서 같은 일터처럼 묶고 확률에 배수 2.0을 곱했다. 식탁은 70분이라 정시 판정이 한 번(가끔 두 번) 든다. 기대 잡담은 쌍당 0.6회, 호감 +1.2다. 실측에서 친구가 못 된 주민의 가장 가까운 상대는 호감 중앙 8이고 문턱은 40이다(모자란 축은 신뢰가 아니라 호감, 2026-12-05 임시 진단, 기본 봇 24시드 × 30일, `v2` `d7014ae`). 그 길로는 식탁을 스무 번 넘게 차려야 친구가 된다. 수동 잡담은 실패가 없어서(05 5.4) 앙숙을 앉혀도 사이가 조금씩 좋아지기만 한다. 식탁이 헛손잡이가 되고 "앙숙을 앉히는 위험"도 없다.

| 항목 | 규칙 |
|------|------|
| 때 | 자리가 `Held`가 된 틱(`OccasionHeld`를 기록한 바로 뒤), 그리고 그 뒤 `gather.talkEveryMinutes`마다 `Done` 전까지. 자리 진행(틱 4단계 끝, 24.4)에서 한다 |
| 쌍 | 손님 쌍마다 한 번. 쌍은 `CharacterId` 순(작은 ID 쪽 먼저, 그다음 상대 ID 순)으로 돈다 |
| 판정 | 05 5.3의 능동 상호작용과 같은 길: 종류 추첨(조건·종류별 쿨다운·시도 경향, `InteractionSystem.TendencyWeight`), 성공 판정(`SuccessChance`), 효과, 기록(쿨다운·오늘 횟수). 언쟁 실패가 주먹다짐으로 번지는 악화(05 5.3)도 같다 |
| 쌍의 하루 상한 | `interactions.dailyPairCap`. 그 쌍의 오늘 횟수가 상한이면 그 판정을 건너뛴다(능동·수동과 함께 센다) |
| 건 쪽 | 쌍 가운데 사교 욕구(`social`) 값이 더 낮은 사람. 같으면 `CharacterId`가 작은 사람 |
| 무작위 | 지금 상호작용이 쓰는 `Social` 스트림만 쓴다 |
| 대화 가능 조건 | 05 5.3의 대화 가능 조건(활동이 `Idle`·`Resting` 등)을 보지 않는다. 손님은 `S18_SceneDine`으로 먹는 중(`Eating`)이다. 이 예외는 차려진 자리의 손님 쌍에만 준다 |
| 묶기 | 판정은 손님의 행동·활동·`BusyUntilTick`을 바꾸지 않는다. 손님은 이미 자리 행동에 묶여 있다(24.4) |
| 원인 | 05 5.3의 원인(조건의 출처)에 만남의 계기 `OccasionHeld`(12.7 경로 D2, `Trigger`)를 더한다 |
| 식탁 전용 종류 | `table_talk`("밥상 이야기", `interactions.json`, 24.11). 정의 필드 `occasionOnly: true`인 종류는 차려진 자리의 판정에서만 후보가 되고, 사교 행동(L7)의 판정에서는 후보가 아니다. 종류 ID로 분기하지 않는다 |
| 적용하지 않는 것 | 가르침(`passive_teach`), 함께 일한 시간(`AddWorkedNear`), 일로 쌓는 신뢰(`TrustFromWork`). 일터의 일이고 함께 일한 것이 아니다. 원인의 배치 명령(`Placement`)도 쓰지 않는다. 이 만남을 만든 것은 식탁이다 |

- 그래서 사이가 좋은 둘은 깊은 대화·칭찬이, 앙숙 둘은 언쟁·모욕·화해가 실제로 후보에 든다. "무슨 일이 날지는 그들이 정한다"가 규칙으로 선다.
- `table_talk`의 처음 값(24.11): 시도 경향 12, 기본 성공 0.8, 성공 때 양쪽 호감 +6·신뢰 +3, 실패 때 양쪽 호감 −2("서먹한 침묵"), 쿨다운 12시간. 종류별 쿨다운 때문에 한 식탁에서 같은 종류가 되풀이되지 않는다. 처음 값(`talkEveryMinutes` 20, 길이 70분)이면 쌍마다 판정이 네 번 든다. 낯선 둘은 한 식탁에서 대개 밥상 이야기 한 번과 잡담 한두 번(잡담 쿨다운 1시간)을 나눈다.
- 목표: 낯선 두 사람이 같은 식탁에 3~5번 앉으면 친구 문턱에 닿는다. 앙숙 쌍을 앉힌 식탁의 결과는 한쪽으로 쏠리지 않는다. 판정 값은 24.15 판정 기준 표에 둔다.
- 판정 대상은 "차려진 식탁의 손님 쌍"으로 따로 모은다. 일하는 사람 목록(`Present`)과 정시 수동 판정(05 5.4)에 섞지 않는다.
- **확인한 사실**(2026-12-05, `v2` `d7014ae`): 종류 추첨·성공·효과·기록을 한 번에 하는 함수 `InteractionSystem.Interact(world, self, target)`(`Sim/Social/Interactions.cs:189`)는 공개 함수이고 L7 행동 처리(`LifeActions.StepInteract`, `Sim/AI/LifeActions.cs:243`)가 부른다. 행동 정의에 묶여 있지는 않다. 그러나 그대로는 자리에서 부를 수 없다: (가) 끝에 두 사람을 묶는다(`Bind`: `BusyUntilTick`, 이동 멈춤, 활동 `Socializing`, `Interactions.cs:261-262·530-535`). 손님의 `Eating`과 자리 행동을 덮는다. (나) 원인에 만남의 계기를 더할 길이 없다(원인은 조건의 출처뿐, `CausesOfChoice`). (다) 쌍의 하루 상한은 이 함수가 보지 않고 부르는 쪽이 본다(`Interactions.cs:151`, `PassiveInteractions.cs:86`). 그래서 단계 1b의 "앞서야 할 것"에 **상호작용 판정을 행동 밖에서 부르는 진입점**을 둔다: 같은 추첨·판정·효과·기록을 쓰고, 묶지 않고, 계기 사실을 원인에 더하고, `occasionOnly` 종류를 후보에 넣는다. L7 경로는 `occasionOnly` 종류를 빼는 것 말고는 바뀌지 않는다.
- **주먹다짐이 나면**: 식탁의 대화는 둘 다 자리 행동 중인 쌍만 판정한다. 언쟁이 주먹다짐으로 번지면(05 5.3.1) 그 둘은 자리를 뜬다: 둘의 자리 행동을 끝내고, 둘은 바로 다시 결정한다(다친 사람은 쉬거나 치료를 찾는다). 자리 기록의 참석자 명단은 그대로 둔다. 자리는 남은 손님으로 `Done`까지 간다(`Held`는 접지 않는다, 24.4). 받은 바탕 효과는 되돌리지 않는다. 앙숙을 앉힌 위험이 화면에서 "식탁을 박차고 나간 둘"로 보인다. 결정(PM 2026-12-05, 사용자 승인 전).
- 덧붙임: 식당에서 같은 식탁에 앉아 먹는 보통 주민의 대화는 05 5.4 "함께 먹는 자리"에서 따로 정한다(2026-12-05, 종류 `meal_talk`. 성주의 식탁에 앉은 손님 쌍은 그 판정을 받지 않는다). 종류를 따로 둔다. 식탁 전용 종류와 쿨다운이 겹치면 점심의 대화가 그날 저녁 성주의 식탁을 막기 때문이다. 성주의 식탁은 그보다 세다. 성주가 짬과 식량을 들인 자리다.

### 큰 식탁 (`feast`, 되면)

모았다 쓰는 큰 자리다. 짬 상한이 사흘 치(24.3)라 짬을 모을 까닭이 하나 있어야 한다. 결정(PM 2026-12-05, 사용자 승인 전). 세부는 단계 2를 마친 뒤 사람 시험을 보고 정한다(24.18 단계 9).

| 항목 | 규칙 |
|------|------|
| 손님 | 5~8명 |
| 짬 | 2 |
| 장소 | 식당(`canteen`)의 `table` 가구 **전부**를 막는다. 그 저녁 식당은 다른 사람을 받지 못한다. 막힌 자리 때문에 돌려보낸 수는 `turnedAway`에 넣는다(위 맞교환) |
| 식량 | 손님 수대로(`cost.foodPerGuest` × 손님 수) |
| 그 밖 | 시각·모이기·자리 행동·식탁의 대화·바탕 효과는 식탁과 같은 길이다 |

- "가구 전부"를 데이터로 어떻게 적을지(`gather.furnitureCount`의 값 표현)는 단계 9에서 정한다. 단계 1b의 식탁은 `furnitureCount` 1로 가구 하나만 막는다.
- 인원 범위 검증(24.11)은 "최대 ≤ 막는 가구들의 자리 수 합"으로 본다.

## 24.6 부름 (`audience`)

주민 1명을 성으로 부른다. 그 사람은 하던 일을 놓고 성으로 걷는다(장면 행동 `S19_SceneAudience`, 장소 `keep`. 성에는 자리 가구가 없으므로 맵 `workplaces.keep` 지점에 선다). 도착하면 차려진다.

- **부를 수 있는 때**: 일과 칸이 `gather.slots`(처음 값 `work`·`free`)일 때만 연다. 밖이면 `err.occasion_time`. 일 칸에 부르면 일 시간을, 쉬는 칸에 부르면 쉬는 시간을 쓴다. 자는 사람은 깨우지 않는다(24.4 5번). 결정(PM 2026-12-05, 사용자 승인 전).
- **서는 곳이 화면에 보여야 한다**: 단계 3을 시작할 때 성의 `workplaces.keep` 지점에 선 주민이 화면에 보이는지(지붕에 가리지 않는지) 확인한다. 보이지 않으면 성 앞 칸(성 밖의 걸을 수 있는 칸)에서 차린다. 결정(PM 2026-12-05, 사용자 승인 전).

부를 때 **갈래**를 고른다. 성주가 스스로 당기는 손잡이라서 "게임이 내민 선택지"가 아니다. 갈래도 데이터다. 잠긴 갈래는 잠긴 까닭을 보인다.

| 갈래 | 필요한 것 | 바탕 효과 | 성격으로 갈리는 것(자리 사건이 정한다) |
|------|-----------|-----------|----------------------------------------|
| **듣는다** `listen` | — | 그 사람의 가장 큰 근심 `listen.concerns`개가 **문장과 출처 사실**로 드러난다(아래). 기억 `LordListened`, 작은 기분 요인 | 말수가 적은 사람은 하나만 말한다. 충성이 낮으면 겉도는 말만 한다(`replacesBase` 자리 사건) |
| **상을 준다** `reward`·`reward_generous` | 인용할 **공적 사실** + 은화(갈래마다 `silver`, 단계 둘) | 은화가 금고에서 그 사람 지갑으로. 충성·기분이 오른다. 기억 `LordRewarded` | 맞수(앙금·경쟁 관계)는 시샘한다. 공정을 아끼는 사람은 공적이 클수록 좋게 본다(`occasion.silver`) |
| **꾸짖는다** `reprimand` | 인용할 **잘못 사실** | 충성·기분이 내린다. 기억 `LordReprimanded`. 그 잘못을 당한 사람(`victim`)에게 기억 `LordSidedWithMe` | 성실한 사람은 고친다(수치 동기). 자존심이 센 사람은 앙금을 품는다. 겁 많은 사람은 움츠러든다 |
| **약속한다** `promise` | 지금 걸 수 있는 약속(24.7) | 약속이 장부에 오른다. 기대(기분 요인) | 약속을 여러 번 어긴 성주의 약속은 덜 먹힌다(24.7) |

- **인용할 사실**(`cite`): 그 사람이 첫 관련 캐릭터인 사실 가운데, 갈래의 `citeKinds`(사실 `SubType` 목록)에 들고, `citeWindowDays` 안이며, 같은 `citeGroup`의 갈래로 아직 인용되지 않은 것(자리 기록에서 본다). 없으면 그 갈래는 잠겨 있다(17.2). 결정(PM 2026-12-05, 사용자 승인 전): "이미 인용된 사실은 다시 못 쓴다". `reward`와 `reward_generous`는 같은 묶음(`citeGroup: "reward"`)이라 한 공적으로 상을 두 번 줄 수 없다.
- 인용 후보는 기록에 남아 있는 사실이다. 중요도가 낮은 임시 사실(12.5)은 기간이 지나기 전에도 지워질 수 있고, 지워진 사실은 인용할 수 없다. 인용된 사실은 `OccasionHeld`(영구)의 원인이 되어 영구로 올라간다(12.5 승격).
- **잘못을 당한 사람**(`victim`): 인용한 잘못 사실의 관련 캐릭터에서 참석자를 뺀 사람들. 없으면(태업처럼 대상이 없는 잘못) 그 효과는 건너뛴다.
- **되풀이**: 같은 사람에게 같은 갈래를 `repeatWindowDays` 안에 다시 하면 바탕 효과 대신 `repeatEffects`를 쓴다. 판정은 자리 기록(24.4)에서 한다. 결정(PM 2026-12-05, 사용자 승인 전).

### 듣는다: 근심 고르기

결정(PM 2026-12-05, 사용자 승인 전). 근심 후보와 점수:

| 후보 | 출처 사실 | 점수 |
|------|-----------|------|
| 스트레스를 올린 기여자 | 스트레스 장부 상위 기여자(+ 방향, 12.6 `TopContributors`) | 장부 무게(`delta`의 절댓값 × 최신성) |
| 충성을 내린 기여자 | 충성 장부 상위 기여자(− 방향) | 장부 무게 |
| 동기(앙금·걱정·수치·슬픔) | 동기를 만든 사실(`CauseEntry`) | 강도 × `listen.motiveWeight` |
| 바라는 직무 | `JobRequested` 사실(`Character.RequestedJob`이 있을 때) | `listen.requestWeight` |
| 근심으로 말할 수 있는 기분 요인 | 없음(출처 사실이 없는 결핍) | 요인의 기분 값 크기(`value`의 절댓값) × `listen.factorWeight` |

- 점수 내림차순, 같으면 사실 ID가 큰 것(최근)부터. 같은 출처 사실은 한 번만. 위에서 `listen.concerns`개. 기분 요인 후보끼리 점수가 같으면 `moodFactors.json`의 정의 순서를 따르고, 출처 사실이 있는 후보와 점수가 같으면 출처 사실이 있는 쪽이 먼저다.
- 근심마다 사실 `ConcernHeard`를 남긴다(24.12). 문장은 출처 사실의 문장을 인용한다. 효과식 함수 `revealConcerns(role, n)`이 이 일을 한다. 바탕 효과는 `revealConcerns(guest, listen.concerns)`이고, 성격 갈래의 자리 사건은 `n`을 바꿔 부른다.
- **출처 사실이 없는 결핍**(친구 없음·외로움·거친 끼니 같은 기분 요인)도 근심 후보다. 결정(PM 2026-12-05, 사용자 승인 전).
  - `moodFactors.json` 정의에 필드 `concern`(참이면 근심으로 말할 수 있다, 기본 거짓)을 더한다. 그 표시가 있고 지금 그 주민에게 켜져 있는 음수 기분 요인이 후보다.
  - 처음 표시하는 요인(ID는 `moodFactors.json`에서 확인, 2026-12-05): `no_friends`(마음 붙일 사람이 없음, −2), `social_low`(외로움, −3), `social_critical`(고립감, −6), `rough_meal`(거친 끼니, −3), `missed_meal`(끼니를 거름, −6). 다섯 모두 출처 사실 없이 붙는다(2026-12-05 확인). 끼니 쪽 두 요인은 식사 방법(`economy.json` `mealMethods`)이 붙인다(`Sim/Economy/EconomyState.cs:245`). `no_friends`는 관계 기분 요인 갱신이, `social_low`·`social_critical`은 욕구 기분 요인 갱신이 붙인다(`Sim/Characters/CharacterStateSystem.cs:125·180`). 모두 `MoodFactors.Add`에 출처(`source`)를 넘기지 않는다.
  - 켜진 날 수는 쓰지 않는다. 지금 기분 요인 상태(`MoodFactor`)에는 붙은 때가 없다(정의 ID·값·만료 틱·쌓임 키·출처만, `Sim/Characters/MoodFactors.cs:9-31`). 새 상태를 만들지 않는다.
  - `ConcernHeard`의 원인은 `OccasionHeld`뿐이다(출처 사실이 없다). 나중에 `concern` 표시를 받는 요인이 출처 사실(`Source`)을 가지면 그 사실을 원인(`Condition`)에 더한다. 사실의 문구 인자에 요인 ID를 담는다. 문장은 그 요인의 [왜?] 문구 `mood.why.{요인 ID}`(`strings/ko.json`, 예: "친구가 아직 없다")로 만든다.
  - 일상 징후 "마음 붙일 사람이 없다"(24.8)는 그대로 둔다. 징후는 판에 띄우고, 근심은 부른 자리에서 그 사람의 입으로 드러난다.

### 인용 목록 (초기값)

`SubType`과 첫 관련 캐릭터는 코드에서 확인했다(2026-12-05, `v2` `d7014ae`). 전투 사실(`Rescue`·`HeroicMoment`)을 읽기만 하는 것은 11 Q90에서 전투 담당에게 알렸다.

| 갈래 | `SubType` | 기록하는 곳 | 첫 관련 캐릭터 | 근거 |
|------|-----------|-------------|----------------|------|
| 상 | `HeroicMoment` | `Sim/Characters/Heroes.cs` | 그 사람 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 상 | `Treated` | `Sim/AI/Treatment.cs` | 치료한 사람 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 상 | `Rescue` | `Sim/Combat/Aftermath.cs`(읽기만) | 구한 사람 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 상 | `HerbFound` · `TimberFound` | `Sim/Economy/TimberSearch.cs` | 찾은 사람 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 상 | `help` · `comfort` · `reconcile` (상호작용) | `Sim/Social/Interactions.cs` | 먼저 다가간 사람 | 결정(PM 2026-12-05, 사용자 승인 전). 전투·탐색을 하지 않는 주민도 일상의 공적으로 상을 받을 길 |
| 꾸짖음 | `argue` · `insult` · `brawl` · `outburst` (상호작용) | `Sim/Social/Interactions.cs` | 먼저 건 사람 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 꾸짖음 | `X3_Outburst` (결정 사실, 행동 ID가 `SubType`) | `Sim/AI/DecisionSystem.cs` | 그 사람 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 꾸짖음 | `Shirked` | `Sim/AI/DecisionSystem.cs` | 그 사람 | 결정(PM 2026-12-05, 사용자 승인 전) |

- 원안의 "훔침"은 지금 사실로 남지 않아 목록에서 뺐다. 훔침을 사실로 남기는 사건이 생기면 더한다.
- 시설 완공(`FacilityBuilt`)은 관련 캐릭터가 없는 사실이라 인용할 수 없다. 공사에 참여한 사람을 사실에 담게 되면 더한다.
- 검증기는 `citeKinds`가 "알려진 `SubType` 목록"(상호작용 ID, 행동 ID, 그리고 코드가 기록하는 고정 `SubType`을 모은 표)에 드는지 본다. 고정 `SubType` 표는 단계 3에서 `Talehold.Data`에 상수로 모은다.

## 24.7 약속

부름의 `promise` 갈래로 건다. **장부**(`World.Promises`, 저장·해시에 든다)에 오르고 기한이 진행 막대로 보인다. 플레이어가 스스로 만든 기한 있는 목표다.

### 장부 항목

`PromiseId`(런 안 순번) · 종류 · 받은 사람 · 인자(직무·시설·품목·수량·다른 주민) · 건 틱 · 기한 틱 · 건 사실(그 부름의 `OccasionHeld`) · 상태(`Open`·`Kept`·`Broken`·`Void`).

### 공통 규칙

결정(PM 2026-12-05, 사용자 승인 전).

- **근거가 있어야 건다.** 약속은 받는 사람에게 지금 그 근심이 있을 때만 걸 수 있다(17.2). 정의의 `grounds`(판정 종류 목록, 받는 사람 기준)에서 하나는 참이어야 한다. 모두 거짓이면 `err.promise_unavailable`. `grounds`는 "받는 사람이 그것을 바라는가"이고, `available`은 "성주가 지금 그것을 걸 수 있는가"(시설이 열렸나, 창고가 모자라나 같은 것)다. 둘을 나눠 적는다.
- **이미 지켜진 약속은 걸 수 없다.** 거는 순간 지킨 조건(`judge`)이 참이면 `err.promise_unavailable`. 건 다음 정시에 공짜로 지켜지는 약속을 막는다.
- **지킨 것은 건 뒤의 일이다.** `Kept`의 원인(`Condition`)은 건 틱 뒤에 기록된 사실이어야 한다(직무 변경 명령·`ArrearsPaid`·`FacilityBuilt`·`StockpileBought`). 그런 사실이 없으면 지킨 조건이 참이어도 `Kept`로 보지 않는다.
- 충성은 거는 순간이 아니라 지켰을 때 온다. 거는 순간의 효과(`onMade`)는 기대 기분 요인뿐이다.

### 판정

| 때 | 조건 | 결과 |
|----|------|------|
| 정시마다(틱 7단계) | `Open`이고 지킨 조건이 참이고 건 뒤의 원인 사실이 있다 | `Kept`. 사실 `PromiseKept`, `onKept` 효과 |
| 정시마다 | `Open`이고 지금 ≥ 기한 | `Broken`. 사실 `PromiseBroken`, `onBroken` 효과 |
| 정시마다 | 받은 사람이 죽거나 떠났다(상태 `Dead`·`Deserted`·`Exiled`) | `Void`. 사실 `PromiseVoid`, 효과 없음 |

- 판정은 `PromiseId` 순. 지킨 조건과 기한을 같은 정시에 함께 만족하면 지킨 것이 먼저다. 결정(PM 2026-12-05, 사용자 승인 전).
- `Away`(성 밖)는 무효로 보지 않는다. 기한은 그대로 흐른다. 결정(PM 2026-12-05, 사용자 승인 전).
- **덜 먹히는 약속**: 이 런에서 어긴 약속 수가 `promises.distrustAfter` 이상이면 `onMade` 대신 `onMadeDistrusted`를 쓴다. 스토리렛 어휘 `lord.promisesKept`·`lord.promisesBroken`도 둔다.
- 한꺼번에 열린 약속 수의 상한은 `promises.maxOpen`이다.

### 1차 종류

원안의 후보를 코드에 있는 상태·사실로 판정할 수 있는지 확인했다(2026-12-05, `v2` `d7014ae`).

| 종류 ID | 근거(`grounds`, 받는 사람) | 걸 수 있는 조건(`available`) | 지킨 조건(`judge`) | 판정에 쓰는 상태 | 근거 |
|---------|----------------------------|-------------------------------|--------------------|------------------|------|
| `job_request` 바라는 일로 옮겨 준다 | `hasRequestedJob`: 받는 사람의 `RequestedJob`이 있다. 건 때의 값을 인자로 적는다 | 없음 | `jobIs`: 그 사람의 직무 = 인자 | `Character.RequestedJob`·`JobId` | 원안 / `grounds`로 옮긴 것은 결정(PM 2026-12-05, 사용자 승인 전) |
| `pay_arrears` 밀린 급여를 준다 | `hasArrears`: 받는 사람의 밀린 급여 기록(`WageArrears`)이 열려 있다 | 없음 | `noArrears`: 그 기록이 닫혔다(`ArrearsPaid` 사실) | `EconomyState.Arrears` | 원안 / `grounds`로 옮긴 것은 결정(PM 2026-12-05, 사용자 승인 전) |
| `build_facility` 그 시설을 짓는다 | `workplaceIs`: 받는 사람의 직무 또는 바라는 직무(`RequestedJob`)의 일터(`jobs.json` `workplace`)가 인자 `facility`다 | `facilityBuildable`: 인자 `facility`가 열렸고(23.5) 레벨 0이다 | `facilityBuilt`: 레벨 ≥ 1(`FacilityBuilt`) | `JobId`·`RequestedJob` → `workplace`, `Map.Facilities` | 원안 / `grounds`는 결정(PM 2026-12-05, 사용자 승인 전) |
| `stock_food` 식량을 들여놓는다 | `hasMoodFactor`: 받는 사람에게 목록의 기분 요인 가운데 하나가 지금 켜져 있다. 처음 목록 `hunger_critical`(굶주림)·`rough_meal`(거친 끼니)·`missed_meal`(끼니를 거름) | `stockBelow`: 창고의 `item` < `amount` | `stockAtLeast`: 창고의 `item` ≥ `amount` | `Character.MoodFactors`, `Stockpile.Count` | 원안 / `grounds`·`stockBelow`는 결정(PM 2026-12-05, 사용자 승인 전) |
| `separate_from` 그 사람과 다른 일터로 떼어 준다 | `dislikesSubject`: 받는 사람 → `subject`의 관계 라벨이 목록(처음 `hostile`·`nemesis`)에 들거나, 호감이 `maxAffinity`(처음 값 −10) 이하다 | `sharesWorkplace`: `subject`와 직무의 일터(`jobs.json` `workplace`)가 같다. 둘 다 직무가 있어야 한다 | `workplaceDiffers`: 일터가 다르다(어느 쪽이든 직무가 없어도 참) | `Relations`, `JobId` → `workplace` | 원안 / `grounds`는 결정(PM 2026-12-05, 사용자 승인 전) |

- **뺀 것**: "쉬게 해 준다". 쉬는 날을 주는 손잡이가 없다. 성주가 지킬 길이 직무를 없음으로 바꾸는 것뿐이고, 그것은 수입을 끊는다. 정책 "노동 시간"(13.9, 미구현)이 생기면 다시 본다. 결정(PM 2026-12-05, 사용자 승인 전).
- **뺀 것**: "술을 들여놓는다"(`stock_drink`). 받는 사람의 근거가 될 필드가 없다(술을 좋아하는 특성 필드가 없다). 그 필드가 생기면 다시 넣는다. 결정(PM 2026-12-05, 사용자 승인 전).
- **확인한 사실**(2026-12-05, `v2` `d7014ae`):
  - `build_facility`의 근거는 코드에서 판정할 수 있다. 직무 정의마다 일터 `workplace`가 시설 ID다(`farmer`→`farm`, `healer`→`infirmary`, `cook`→`canteen` 등). `gatherer`·`scout`의 일터 `gather_site`는 시설이 아니라서 그 두 직무로는 이 근거가 서지 않는다. 바라는 직무는 `Character.RequestedJob`(`Sim/Characters/Character.cs:224`)이다.
  - `stock_food`의 근거 "최근 n일 안에 배고픔 위급이었다"는 지금 상태로 읽을 수 없다. 배고픔 위급은 사실로 남지 않고(`balance.json` `thresholds`에는 스트레스·충성만 있다), 기분 요인에는 붙은 때가 없고, 위급 판정의 표(`DecisionSystem._criticalMask`)는 결정 시스템 안의 값이다. 그래서 가장 가까운 길로 "지금 켜진 요인"만 본다: 굶주림 요인(`hunger_critical`, 배고픔 10 미만인 동안), 끼니 요인 둘(`rough_meal`·`missed_meal`, 6시간). "최근 n일"을 쓰려면 새 상태나 사실이 필요하다(PM에게 올렸다).
  - `separate_from`의 경계 −10은 언쟁 조건과 마찰 조건이 쓰는 호감 경계와 같다(`interactions.json` `argue` 조건 `relation(self, target).affinity <= -10`, 05 5.4 마찰).
- `grounds`·`available`·`judge`의 **판정 종류**는 코드가 안다(23.5 열림 조건 네 종류와 같은 방식). 무엇을 볼지(요인 목록, 라벨 목록, 경계)는 데이터가 정한다. 종류 ID로 분기하지 않는다.

## 24.8 징후 (화면 이름: 눈에 띄는 일)

**징후**: 일이 터지기 전에 보이는 것(17.2 N5 "징후 먼저"). 사다리의 첫 단, 위기의 시작, 쌓이는 불만이 징후다.

### 길

- **스토리렛으로 쓴다.** 새 정의 파일 형식을 만들지 않는다. 스토리렛 정의에 필드 `notice`를 더한다.
- 지금 부관 쪽지(07 7.13)는 정의에 `speaker`가 있는 스토리렛의 사실을 View가 골라 띄운다. 효과도 사실 표시도 아니고 **정의의 필드**다. 징후도 같은 길로 간다: 정의에 `notice`가 있는 스토리렛의 사실이 징후다. 사실의 형식·`LogFlags`는 바꾸지 않는다. 결정(PM 2026-12-05, 사용자 승인 전): 원안이 열어 둔 둘(효과 더하기, 사실 표시) 대신 지금 구조에 맞는 셋째 길이다.
- 17.4의 설계 필드 `design.sign`(보이는 방식)과 이름이 겹치지 않게 `notice`라고 부른다.
- 생활 쪽 징후는 `storylets/notices.json`에 둔다. `storylets/tutorial.json`(캠페인 담당)은 고치지 않는다.

### 규칙

| 항목 | 규칙 | 근거 |
|------|------|------|
| 주어 | 징후의 첫 배역이 주어다. 사람 징후는 `cooldownScope: "perRole:{주어 배역}"`을 쓴다(검증기 오류). 그래서 같은 전투에서 둘이 쓰러지면 둘 다 징후가 뜬다. 열림은 (스토리렛, 주어) 단위로 계산한다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 열림 | 징후 사실이 기록된 때부터 `notice.openDays` 동안 열려 있다. 그 안에 아래 "닫힘"이 오면 그때 닫힌다 | 원안(쿨다운 규칙을 쓴다) / 열림 기간 필드는 결정(PM 2026-12-05, 사용자 승인 전) |
| 닫힘 | 정시마다(7단계) 열린 징후의 `notice.closeWhen`(조건식, 주어 배역을 쓴다)을 본다. 참이면 닫는다. 주어가 `Active`가 아니게 되어도 닫는다. 닫을 때 사실 `NoticeClosed`를 남긴다(원인 = 징후 사실, 풀린 계기가 있으면 그 사실) | 결정(PM 2026-12-05, 사용자 승인 전). 상황이 풀린 징후가 판에 남지 않게, 되짚기가 닫힌 때를 기록에서 알 수 있게 |
| 판 | 열린 징후 가운데 많아야 `notices.boardMax`개. 정렬: 중요도 내림차순 → 닫히는 때(기록 틱 + `openDays`)가 가까운 순 → 사실 ID 오름차순 | 원안 / 마지막 동률 규칙은 결정 |
| 발생 | 징후 스토리렛(`notice`가 있는 `hourly`)은 **스토리텔러의 확률 굴림을 받지 않는다**. 정시마다 후보를 데이터 순서로 전부 보고, 쿨다운이 허락하는 것을 띄운다. 하루 상한 `notices.maxPerDay`. `onFact` 징후는 지금처럼 바로 난다. 도배가 측정되면 쓸 다음 수는 징후만 따로 확률(데이터 값)을 두는 것이다 | 결정(PM 2026-12-05, 사용자 승인 전). 확률 0.06 아래서는 "징후 먼저"를 지킬 수 없다 |
| 같은 종류 상한 | 정의 필드 `notice.maxOpen`(없으면 제한 없음). 그 징후 종류(`notice.kind`)의 열린 징후가 그 수면 새로 띄우지 않는다. `hourly`·`onFact` 징후 모두에 건다. 처음 값은 아래 일상 징후 표. 위기 묶음과 `job_wish`는 두지 않는다 | 결정(PM 2026-12-05, 사용자 승인 전). 실측에서 4일째 친구 없는 주민이 87%, 10일째 57%다(기본 봇 24시드 × 30일, 2026-12-05, `v2` `d7014ae`). 상한이 없으면 같은 문장이 판을 덮는다 |
| 중요도 | 징후 스토리렛의 중요도는 `log.permanentImportance` 이상이어야 한다(검증기 오류). 징후 사실은 처음부터 영구 기록이다. 되짚기 재료 ③은 "인용되지 않은" 징후라 승격으로는 남지 않기 때문이다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 문장 | **상황과 근거만** 말한다("미라와 가론이 사흘째 말을 섞지 않는다"). 무엇을 하라고 하지 않는다. 화자가 없다(11 Q80) | 원안 |
| 의무 | 따를 의무도, 보상도, 체크 표시도 없다(07 7.13). 일부 징후는 좋은 답이 없는 상황이다 | 원안 |
| 상태 | 열린 징후 목록은 **상태가 아니다.** 기록(징후 사실·`NoticeClosed`)과 정의에서 계산한다(`Notices.Open(world, data)`, 순수 함수). 틱마다 한 번 계산해 캐시한다. 캐시는 파생값이라 해시·저장에 넣지 않는다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 정보 난이도 | 냉혹(06 6.5)이면 View가 징후판을 그리지 않는다. Sim은 난이도와 무관하게 같다(같은 시드·같은 입력이면 같은 해시, 06 6.5 단계 12). 정보 난이도 값이 런 설정에 생기기 전까지 징후판은 늘 보인다(11 Q88) | 원안 / 값이 생기기 전의 처리는 결정(PM 2026-12-05, 사용자 승인 전) |
| 전투 중 | 징후는 단계와 무관하게 뜨고 열려 있다. 손잡이 Command는 `Life`에서만 받으므로 전투·경보 단계에는 [할 수 있는 일]이 비고 "생활로 돌아오면 쓸 수 있다"를 보인다. 생활로 돌아오면 다시 보인다 | 결정(PM 2026-12-05, 사용자 승인 전) |

- 발생 규칙의 무작위: 징후 판정은 확률 굴림이 없고 배역 묶기에만 `Events`를 쓴다. `Events` 스트림을 새로 소비하는 곳이 생기지만, 징후 스토리렛이 하나도 없는 런(단계 4 이전, 그리고 `notices.json`이 없는 데이터)에서는 소비가 없어 골든 해시가 바뀌지 않는다. `notices.json`이 들어오는 PR은 골든 값이 바뀐다고 보고한다.

### [할 수 있는 일]

- 플레이어가 징후를 펼치면 그 징후가 잇는 손잡이를 보인다. 잇는 표는 `levers.json`의 `links`다(징후 종류 → 손잡이 목록). **지금 쓸 수 있는 것만** 보인다: 손잡이마다 그 Command의 판정 함수(`Occasions.Check`·`FacilityOrders.Check`·`StockpileOrders.Check` 등)가 거절하지 않는 것.
- **늦는 손잡이**: 징후에 `notice.deadline`(조건식, 남은 시간을 시간 단위로 돌려준다. 예: `subject.injuryHoursLeft`)이 있으면, 손잡이의 `leadMinutes`(당긴 뒤 효과가 시작되기까지의 대략의 시간, 데이터)가 남은 시간보다 긴 손잡이는 회색으로 "늦다"고 보인다. 이 판정은 사실이 아니라 예상이므로 예상 쪽에 둔다(07 7.5). 결정(PM 2026-12-05, 사용자 승인 전).
- 위독에서 효과가 시작되는 때: 위독의 시한은 치료가 **시작되면** 멈춘다(`Aftermath.cs`, 치료 중이면 시한이 멈춘다). 그래서 치유사 배치의 `leadMinutes`는 치료를 마치는 시간이 아니라 치유사가 걸어가 치료를 시작하기까지의 시간으로 잡는다.
- **손잡이의 사람 고르기**: 손잡이마다 `personMatch`(데이터)를 둔다. `notice`는 Command가 가리키는 사람이 징후의 관련 캐릭터여야 한다(부름·식탁). `any`는 사람을 보지 않는다(약초 탐색·비축 구매·짓기·정책). 직무 배치(`AssignJob`)는 `any`이고, 누구를 배치할지는 `pick` 규칙(데이터)으로 정한다: `bestSkill`이면 `Check`가 받는 `Active` 주민 가운데 그 직무 기술이 가장 높은 사람(같으면 ID). View의 [할 수 있는 일]과 봇이 같은 규칙을 쓴다. 결정(PM 2026-12-05, 사용자 승인 전).
- **징후를 보고 썼다**: 징후가 열려 있는 동안 그 징후가 잇는 손잡이의 Command가 수락되면, 그 명령 사실의 원인에 징후 사실을 `Trigger`로 붙인다(라벨 `cause.notice`). 맞는 징후가 여럿이면 사실 ID가 가장 큰 것 하나. 12.7 경로 A("원인 없음")의 예외로 더한다(결정 선택이 사건 사실을 `Trigger`로 붙이는 것과 같은 자리).
- **맞는다**의 뜻: 손잡이의 `command`가 명령 사실의 세부 종류와 같고, 손잡이에 적힌 고정 인자(`occasion`·`option`·`promise`·`job`·`facility`·`item`·`policy`·`value`)가 Command의 인자와 같고, `personMatch`가 `notice`이면 Command가 가리키는 사람이 징후의 관련 캐릭터 가운데 하나다. 수량(`quantity`)은 맞춤에 쓰지 않는다. 결정(PM 2026-12-05, 사용자 승인 전).
- 이 비교를 위해 해당 Command 클래스는 인자를 돌려주는 작은 인터페이스(`ILeverCommand`)를 갖는다. 코드 안의 인터페이스일 뿐 7.11 표의 있던 줄(인자·거절 키·사실)은 바꾸지 않는다. 바뀌는 것은 명령 사실의 원인 규칙(12.7)뿐이다. 비교는 데이터의 문자열과 하므로 ID 분기가 아니다.

### 위기 징후 묶음

죽음으로 가는 길마다 그 사이에 쓸 수 있는 손잡이가 하나는 화면에 보여야 한다. 아래 Command는 모두 7.11과 코드에 있다(2026-12-05 확인). 새 Command(치료 순서 등)는 이 장에 넣지 않는다. 계기 `SubType`과 첫 관련 캐릭터는 코드에서 확인했다(2026-12-05, `v2` `d7014ae`). 전투 쪽 사실(부상 등급·덧남)을 읽기만 하는 것은 11 Q90에서 전투 담당에게 알렸다.

| 위기 징후 | 계기 | 계기를 기록하는 곳 · 주어 | 닫힘(`closeWhen`) | 잇는 손잡이 | 근거 |
|-----------|------|---------------------------|--------------------|-------------|------|
| 중상 | `onFact InjurySevere` | `Aftermath.Injure`(`"Injury" + 등급`) · 다친 사람 | `subject.injured == false` 또는 치료받음(`subject.treated`) | 약초 탐색 · 치유사 배치 · 의무실 짓기 | 원안 / 의무실 짓기는 결정(PM 2026-12-05, 사용자 승인 전) |
| 위독 | `onFact InjuryDying` · `onFact WoundFestering` | `Aftermath.Injure` · `Aftermath`의 덧남 처리 · 다친 사람 | 위와 같다 | 위와 같다. `deadline`: `subject.injuryHoursLeft` | 원안 |
| 굶주림 | `hourly`: `subject.need.hunger <= {위급 경계}` 그리고 (`daysSince('Broke') <= 1` 또는 `subject.arrears > 0` 또는 `resource('food') + market('food') < {하루치}`) | 스토리렛 · 배고픈 사람 | `subject.need.hunger > {위급 경계}` | 비축 구매(식량) · 농부 배치 · 배급 정책 | 원안. 경계와 하루치는 `balance.json`의 지금 값을 단계 4에서 조건식에 옮긴다 |
| 체불 | `onFact WageArrearsStarted` | `Payroll`(`Sim/Economy/Payroll.cs`) · 못 받은 사람 | `subject.arrears == 0` | 부름 약속(`pay_arrears`) · 생업 직무 배치 | 원안 |
| 탈영 조짐 | `onFact LoyaltyBelow20` | `ThresholdSystem`(접두사 `LoyaltyBelow` + 경계 20, `balance.json` `thresholds.loyaltyBelow`) · 그 사람 | `subject.loyalty >= 25` | 부름(`listen`) · 식탁 | 원안 |

- 원안은 중상·위독에 비축 구매를 잇는다. 지금 치료에 닿는 품목이 없다(약초는 약초 탐색으로만 들어오고 `OrderStockpile` 품목이 아니다). 그래서 비축 구매는 굶주림에만 잇는다. 결정(PM 2026-12-05, 사용자 승인 전).
- 조건식의 `{ }`와 닫힘의 수(25 등)는 단계 4에서 데이터(`notices.json`)에 적는 값이다. 경계값은 `balance.json`의 지금 값을 따른다.
- 둘러보기(24.10)가 생기면 중상·위독에 "진료소 둘러보기(병문안)"를 더한다.

### 일상 징후 첫 묶음

사다리의 첫 단과 쌓이는 불만도 징후다. 위기만 있으면 징후판이 웨이브 날 말고는 빈다. 아래는 지금 사실·관계로 쓸 수 있는 첫 묶음이다. 단계 4에서 엑셀을 먼저 고치고 넣는다. 결정(PM 2026-12-05, 사용자 승인 전).

| 징후 종류 | 문장의 예 | 계기·조건 | 닫힘 | 잇는 손잡이 | `maxOpen` |
|-----------|-----------|-----------|------|-------------|-----------|
| `friendless` 마음 붙일 사람이 없다 | "가론에게는 마음 붙일 사람이 없다." | `hourly`: `friends(subject) == 0` 그리고 `day >= {no_friends 요인의 fromDay}` | `friends(subject) > 0` | 식탁 · 부름(`listen`) | 2 |
| `cold_pair` 말을 섞지 않는 둘 | "미라와 가론이 사흘째 말을 섞지 않는다." | `hourly`: `relation(a, b).affinity <= {}` 그리고 `sameWorkplace(a, b)` 그리고 `daysSinceBetween(a, b, 'chat') >= 3` | `daysSinceBetween(a, b, 'chat') < 1` | 식탁 · 부름 약속(`separate_from`) | 2 |
| `rival_coworkers` 같은 일터의 앙숙 | "브론과 하넬은 같은 일터에서 서로를 못 견딘다." | `hourly`: `sameWorkplace(a, b)` 그리고 `label(a, b)`가 `hostile`·`nemesis` | 조건이 거짓 | 부름 약속(`separate_from`) · 식탁 | 2 |
| `stress_high` 지쳐 가는 사람 | "오스왈드가 요즘 날이 서 있다." | `onFact Stress70` | `subject.stress < 65` | 부름(`listen`) · 식탁 | 2 |
| `job_wish` 다른 일을 바라는 사람 | "미라가 요리를 하고 싶어 한다." | `onFact JobRequested` | `subject.job`이 바라던 직무다, 또는 바람이 사라졌다 | 부름 약속(`job_request`) | 없음 |

- `friendless`의 `{no_friends 요인의 fromDay}`는 `moodFactors.json`의 `no_friends` `fromDay` 값을 따른다. 지금은 9다("친구 없음" 진단과 함께 먹는 자리(05 5.4) 뒤 4에서 바꿨다, 03 3.9). 결정(PM 2026-12-05, 사용자 승인 전).
- `maxOpen` 열의 값은 결정(PM 2026-12-05, 사용자 승인 전)이다.

- 위기·일상 묶음을 쓰려면 조건 어휘 다섯을 더한다(24.11): `friends(a)`, `sameWorkplace(a, b)`, `.injuryHoursLeft`, `.treated`, `market('품목')`. `daysSinceBetween(a, b, '사실 종류')`은 단계 2a에서 만들었다.
- 없었음을 요구하는 비교(`daysSinceBetween ≥ n`, `friends == 0`)는 원인을 남기지 않는다(12.7 경로 E). 그래서 이 징후들의 원인은 관계 장부·라벨 변화 사실·계기 사실에서 온다. 근거 어휘 검사(17.2 N1)에 새 어휘를 더한다.
- 목표: 20일 데모에서 하루 평균 징후 수와 징후가 0인 날의 비율(24.15 판정 기준 표).

### 첫 런의 안내

처음 하는 사람이 짬과 자리를 배우는 길이다. 방향서 5절("처음 20분에 새 장치 셋 이하, 첫날 징후 하나 → 부름 → 식탁", "처음 해 볼 일 하나와 처음 맞는 위기 하나")을 따른다. 안내 징후는 생활 쪽 징후로 쓴다(`tutorial: true` + `notice`, `storylets/notices.json`). 결정(PM 2026-12-05, 사용자 승인 전).

| 차례 | 무엇 | 언제 | 가리키는 손잡이 | 띠에서 처음 드러나는 것 |
|------|------|------|-----------------|--------------------------|
| 처음 해 볼 일 | 안내 징후: 스트레스가 가장 높은 `Active` 주민(같으면 ID)의 근심이 보인다는 문장 | 1일 09:00 | 부름(`listen`) | 짬(●●○○○○, 상한 6) |
| 둘째 | 안내 징후: 그 주민과 가장 사이가 먼 사람과 함께 먹을 자리 | 첫 부름이 차려진 다음 정시 | 식탁 | 오늘 잡힌 자리 칸(첫 자리를 연 뒤) |
| 처음 맞는 위기 | 첫 웨이브 뒤 첫 위기 징후(중상) | 계기 사실이 난 때 | 위기 묶음대로 | 징후판(첫 징후가 뜬 뒤) |
| 그 뒤 | 약속 칸 | 첫 약속을 건 뒤 | — | 약속과 남은 날 |

- 띠의 요소는 처음 쓰일 때 드러난다. 첫날 보이는 새 장치는 짬 하나다.
- `tutorial`은 Sim 기본값이 꺼짐이다(07 7.13). 단계 4의 테스트는 안내를 켠 런으로 따로 본다.

## 24.9 되짚기

큰 상실의 [왜?]에 "성주의 손이 닿을 수 있었던 곳"을 많아야 `recall.maxLines`줄 보인다. 함락 화면에도 붙는다.

| 항목 | 규칙 | 근거 |
|------|------|------|
| 큰 상실 | `levers.json` `losses`에 든 사실 `SubType`: `Death` · `DiedOfWounds` · `ScoutMissing` · `Deserted` · `X1_Binge` · `X2_Withdraw` · `X3_Outburst`(붕괴) | 원안(사실 종류에 데이터 표시) / 목록은 결정(PM 2026-12-05, 사용자 승인 전) |
| 재료 ① | 그 사실의 실제 원인 사슬(깊이 `recall.chainDepth`까지)에 있는 사실 | 원안 |
| 재료 ② | 그 사람의 스트레스(+)·충성(−) 장부의 기여 가운데 **상실 사실의 틱 이전에 기록된 것**만 모아, 상실 사실의 틱 기준 무게로 상위 `recall.ledgerTop`개. 붕괴처럼 살아 있어 장부가 계속 바뀌는 사람도 그때의 장부로 본다. 장부 크기를 넘어 밀려난 기여는 재료가 아니다 | 원안 / "틱 이전만"은 결정(PM 2026-12-05, 사용자 승인 전) |
| 재료 ③ | 그 사람이 관련 캐릭터인 징후 가운데, 상실 사실 이전에 닫혔거나 상실 때까지 열려 있었고, **열려 있는 동안** (가) 그 징후가 잇는 손잡이에 인용되지 않았고 (나) 그 징후의 관련 캐릭터를 가리키는 성주의 명령도 하나 없었던 것. 닫힌 때는 `NoticeClosed` 사실이나 `openDays` 끝이다 | 원안 / (나)와 닫힌 때 계산은 결정(PM 2026-12-05, 사용자 승인 전). 다른 손잡이로 손을 쓴 플레이어를 꾸짖지 않게 |
| 손잡이로 바꾸기 | 재료의 사실 `SubType`(징후는 징후 종류)을 `levers.json` `links`로 손잡이에 잇는다. 잇는 손잡이가 없는 재료는 버린다. 재료 ③은 징후가 열려 있던 동안 실제로 닿을 수 있었던 손잡이만 쓴다: 그때 `deadline` 안에 든 손잡이(24.8 늦는 손잡이) | 원안 / 닿을 수 있던 손잡이만은 결정(PM 2026-12-05, 사용자 승인 전) |
| 고르기 | 재료 ③ → ① → ② 순, 각 안에서 사실 ID 내림차순. 같은 손잡이는 한 줄만. 위에서 `recall.maxLines`줄 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 계산 | 상태를 더하지 않는다. Sim의 순수 함수 `Recall.For(world, data, lossFact)`가 기록에서 그때그때 계산한다. 테스트와 헤드리스가 같은 함수를 쓴다 | 원안 |
| 문장 | `recall.line` "{0}일째, {재료 사실의 문장}. {손잡이의 `couldKey` 문구}" | 결정(PM 2026-12-05, 사용자 승인 전) |

- 꾸짖지 않는다. `couldKey` 문구는 "…도 할 수 있었다"처럼 다른 길을 보이는 말로 쓴다. 원안의 어조: "12일째, 가론은 사흘째 혼자 밥을 먹었다. 식탁에 부를 수 있었다."
- 첫 묶음으로 실제로 나오는 줄의 예(일상 징후 `friendless`가 재료 ③): "12일째, 가론에게는 마음 붙일 사람이 없었다. 식탁에 부를 수도 있었다." 단계 6에 이 줄이 나오는 시험을 둔다.
- 재료에서만 뽑으므로 재료가 없으면 줄도 없다. 목표 비율은 24.15 판정 기준 표에 둔다.

## 24.10 둘러보기 (`inspection`, 되면)

시설 1곳과 그때 거기 있는 사람들. 한 곳을 넓게 본다.

- 인자 `facility`. 참석자는 Command가 정하지 않는다. 차려지는 순간 그 시설의 공간(05 5.4 "곁"의 공간 판정)에 있는 `Active` 주민이 참석자다. 결정(PM 2026-12-05, 사용자 승인 전). 지금 그 판정 함수(`PassiveInteractions`의 공간 판정)는 내부 함수이고 걷는 중이면 공간이 없다. 이 단계를 시작할 때 공개 함수로 꺼내고, 걷는 사람을 넣을지 정해 이 절에 적는다.
- 성주는 걷지 않는다. 연 순간 시설에 성주의 깃발이 서고(View), 바로 차려진다(`gather.when: now`, 모이기 없음).
- 바탕 효과: 그 시설의 **막힌 곳**이 문장으로 드러난다(사실 `BlockageSeen`). 막힌 곳의 종류는 판정 종류(재료 없음, 도구 없음, 멀다, 사이 나쁜 둘이 함께 일한다)이고 각각 근거 사실을 원인으로 단다. 거기 있던 사람들에게 "성주가 일터에 왔다" 기분 요인.
- 시설의 종류와 상태가 자리 사건의 조건이 된다(`occasion.facility`, `occasion.patients`). 진료소에 다친 사람이 누워 있으면 병문안이 된다. 따로 만든 자리 종류가 아니라 같은 둘러보기의 자리 사건이다.
- 막힌 곳 판정 종류의 정확한 조건은 이 단계를 시작할 때 이 절에 적는다(13.5 생산·20 운반의 지금 상태에 맞춘다).

## 24.11 데이터

모든 수치는 초기 튜닝값이다. 목표 지표는 24.15.

### `balance.json`

정의 클래스는 `BalanceDef`에 묶음 넷(`LordBalance`·`NoticeBalance`·`PromiseBalance`·`ListenRecallBalance`)을 더한다.

| 키 | 처음 값 | 왜 | 근거 |
|----|---------|----|------|
| `lord.attentionMax` | 6 | 사흘 치를 모을 수 있다. 경보·전투로 손잡이를 못 쓰는 날의 짬이 버려지지 않고, 큰 식탁(짬 2)을 위해 모을 수 있다 | 결정(PM 2026-12-05, 사용자 승인 전). 원안은 4(이틀 치) |
| `lord.attentionStart` | 2 | 첫날 하루 치 | 원안 |
| `lord.attentionPerDay` | 2 | 하루 끼어듦 목표 3~6번 가운데 짬이 드는 것 둘 | 원안 |
| `lord.attentionHour` | 6 | 06:00 하루 처리에 붙인다 | 원안 |
| `lord.attentionAfterWave` | 1 | 웨이브 뒤 생활로 돌아올 때 더 찬다(24.3). 0이면 없다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `lord.refilledImportance` | 1 | `AttentionRefilled`의 중요도(24.12). 피드는 2부터 보인다 | 결정(PM 2026-12-05, 사용자 승인 전). 값은 24.12 표 그대로, 단계 1a에서 데이터로 뺐다 |
| `lord.cancelledImportance` | 2 | `OccasionCancelled`의 중요도(24.12) | 결정(PM 2026-12-05, 사용자 승인 전). 값은 24.12 표 그대로, 단계 1a에서 데이터로 뺐다 |
| `lord.heldImportance` | 3 | `OccasionHeld`의 중요도(24.12) | 결정(PM 2026-12-05, 사용자 승인 전). 값은 24.12 표 그대로, 단계 1b에서 데이터로 뺐다 |
| `lord.hostileLabels` | `["hostile", "nemesis"]` | 앙숙 짝(24.5 손님 고르는 화면·식탁의 대화, 24.15 `HostileDinnerSplit`)을 가리는 관계 라벨. 두 사람 가운데 한쪽 방향이라도 이 라벨이면 적대 짝이다. `Occasions.HostilePair`가 읽는다. 검증기가 관계 라벨에 있는지 본다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `hud.lord.pickerColumns` | 8 | 손님 고르기판 초상 격자의 열 수(07 7.17). 주민 16명까지 두 줄 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `hud.lord.occasion` | `"dinner"` | 띠의 [식탁]이 여는 자리 종류(`occasions.json`의 ID). 검증기가 있는지 본다. 화면 코드에 종류 ID를 두지 않는다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `hud.lord.doneClearHour` | 6 | 끝난 자리를 띠에서 비우는 다음 날 시각(07 7.17) | 결정(PM 2026-12-05, 사용자 승인 전) |
| `headless.leverAll.occasions` | `["dinner"]` | 헤드리스 봇 `lever_all`이 짬이 있는 동안 여는 자리 종류의 차례(24.15). 게임 규칙이 아니라 측정 봇의 운영 방침이다. 검증기가 `occasions.json`에 있는지 본다. 부름은 단계 3이 한 줄 더한다. 정의 클래스 `HeadlessBalance` | 결정(PM 2026-12-05, 사용자 승인 전) |
| `notices.boardMax` | 5 | 판에 보이는 수 | 원안 |
| `notices.maxPerDay` | 6 | 확률 굴림이 없으니 도배를 막는다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `promises.maxOpen` | 5 | 한꺼번에 걸 수 있는 약속 | 원안 |
| `promises.distrustAfter` | 2 | 이 수 이상 어기면 약속이 덜 먹힌다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `listen.concerns` | 2 | 근심 둘 | 원안 |
| `listen.motiveWeight` | 0.2 | 동기 강도(0~100)를 장부 무게와 견줄 크기로 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `listen.requestWeight` | 8 | 바라는 직무 하나의 무게 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `listen.factorWeight` | 3 | 근심 요인의 기분 값 크기(2~6)를 장부 무게와 견줄 크기로. `no_friends` 6, `social_low`·`rough_meal` 9, `social_critical`·`missed_meal` 18이 된다. 가벼운 결핍은 바라는 직무(8)·동기(강도 50이면 10)와 비슷하고, 위급한 결핍은 그보다 앞선다 | 결정(PM 2026-12-05, 사용자 승인 전). 값은 개정자 제안이다. 단계 3에서 데모 시드의 근심 고르기를 보고 다시 본다 |
| `recall.maxLines` | 3 | 되짚기 줄 수 | 원안 |
| `recall.chainDepth` | 3 | [왜?] 펼침 깊이(12.10)와 같다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `recall.ledgerTop` | 2 | 장부 상위 기여자 수 | 결정(PM 2026-12-05, 사용자 승인 전) |

### `occasions.json` (새 파일)

정의 클래스 `OccasionDef`(`Talehold.Data`), 읽기는 다른 정의 파일과 같은 로더(`GameData`)다.

```json
[
  { "id": "dinner", "labelKey": "occasion.dinner", "participants": [2, 4], "attention": 1, "dailyPerPerson": 1,
    "unavailableCategories": ["breakdown"],
    "gather": { "when": "hour", "hour": 18, "place": "canteen", "furniture": "table", "furnitureCount": 1, "perDay": 1,
                "action": "S18_SceneDine", "timeoutMinutes": 90, "durationMinutes": 70, "talkEveryMinutes": 20 },
    "cost": { "foodPerGuest": 2 },
    "baseEffects": [ "guest.mood += 6 (1d)" ],
    "options": [ { "id": "drink", "drinkPerGuest": 1, "baseEffects": [] } ] },
  { "id": "audience", "labelKey": "occasion.audience", "participants": [1, 1], "attention": 1, "dailyPerPerson": 1,
    "unavailableCategories": ["breakdown"],
    "gather": { "when": "now", "place": "keep", "slots": ["work", "free"], "action": "S19_SceneAudience", "timeoutMinutes": 120, "durationMinutes": 45 },
    "optionRequired": true,
    "options": [
      { "id": "listen", "repeatWindowDays": 3,
        "baseEffects": [ "addMemory(guest, 'LordListened')", "guest.mood += 4 (2d)", "revealConcerns(guest, 2)" ],
        "repeatEffects": [ "guest.mood += 1 (1d)", "revealConcerns(guest, 1)" ] },
      { "id": "reward", "silver": 20, "citeGroup": "reward",
        "citeKinds": ["HeroicMoment", "Treated", "Rescue", "HerbFound", "TimberFound", "help", "comfort", "reconcile"],
        "citeWindowDays": 7, "repeatWindowDays": 5,
        "baseEffects": [ "guest.loyalty += 6", "guest.mood += 8 (3d)", "addMemory(guest, 'LordRewarded')" ],
        "repeatEffects": [ "guest.loyalty += 2", "guest.mood += 3 (2d)" ] },
      { "id": "reward_generous", "silver": 50, "citeGroup": "reward",
        "citeKinds": ["HeroicMoment", "Treated", "Rescue", "HerbFound", "TimberFound", "help", "comfort", "reconcile"],
        "citeWindowDays": 7, "repeatWindowDays": 5,
        "baseEffects": [ "guest.loyalty += 10", "guest.mood += 12 (3d)", "addMemory(guest, 'LordRewarded')" ],
        "repeatEffects": [ "guest.loyalty += 4", "guest.mood += 5 (2d)" ] },
      { "id": "reprimand", "citeGroup": "reprimand",
        "citeKinds": ["argue", "insult", "brawl", "outburst", "X3_Outburst", "Shirked"], "citeWindowDays": 3, "repeatWindowDays": 5,
        "baseEffects": [ "guest.loyalty -= 3", "guest.mood -= 6 (2d)", "addMemory(guest, 'LordReprimanded')",
                         "addMemory(victim, 'LordSidedWithMe', guest)", "victim.mood += 5 (2d)" ],
        "repeatEffects": [ "guest.loyalty -= 5", "guest.mood -= 8 (2d)" ] },
      { "id": "promise", "baseEffects": [] } ] }
]
```

- 위 값(손님당 식량 2, 은화 20·50, 기분·충성 크기, 기간, 창, 하루 자리 수, 부를 수 있는 칸, 막는 가구 수 1, 대화 간격 20분)은 모두 결정(PM 2026-12-05, 사용자 승인 전)이다. 원안이 정한 것은 인원 범위, 짬 1, 하루 1번, 은화가 단계 둘이라는 것이다.
- `gather.talkEveryMinutes`는 식탁의 대화(24.5)의 간격이다. 없으면 그 자리에서 대화 판정을 하지 않는다(부름). 앞 초안의 `pairInteractionFactor`는 지웠다.
- 손님당 식량 2는 "조금 나은 끼니"를 보통 끼니의 두 배로 본 값이다. 끼니와 식량의 환산(13.7 식사)을 단계 1b에서 확인하고 맞춘다.
- 큰 식탁(`feast`, 24.5)은 단계 9에서 더한다.
- 은화 20·50은 금고 규모(시작 `economy.json` `startTreasury`)와 하루 급여에 견줘 단계 3에서 다시 본다(24.15 손볼 손잡이).
- 둘러보기(`inspection`)는 24.10 단계에서 더한다.
- **단계 1a의 파일**(2026-12-05): 1a가 실제로 읽는 필드만 둔다. `dinner` 하나에 `id`·`labelKey`·`participants`·`attention`·`dailyPerPerson`·`unavailableCategories`·`gather`(`when`·`hour`·`place`·`furniture`·`furnitureCount`·`perDay`)·`cost.foodPerGuest`. `gather.action`·`timeoutMinutes`·`durationMinutes`·`talkEveryMinutes`·`baseEffects`·`options`는 그 필드를 읽는 단계(1b·2)가 더한다. 정의에 갈래가 없으면 빈 값이 아닌 `option`은 `err.unknown_option`이다. 결정(PM 2026-12-05, 사용자 승인 전).
- **단계 2a의 파일**(2026-12-05): `dinner`에 `options: [{ "id": "drink", "drinkPerGuest": 1, "baseEffects": [] }]`를 더했다. 갈래 필드는 `id`·`drinkPerGuest`(손님당 술, 기본 0)·`baseEffects`(기본 빈 목록)만 읽는다. `optionRequired`·은화·인용·되풀이 필드는 부름 단계(3)가 더한다. 갈래 이름은 문자열 `occasion.{kind}.{option}`이다. 결정(PM 2026-12-05, 사용자 승인 전).

검증기가 확인할 것: 인원 범위(1 ≤ 최소 ≤ 최대 ≤ 막는 가구들의 자리 수 합), `gather.place`가 시설 ID, `gather.furniture`가 그 시설 Lv1 가구에 `gather.furnitureCount`개 이상 있음, `gather.talkEveryMinutes` ≥ 1(있으면), `gather.action`이 `actions.json`의 `scene` 범주이고 그 `exec.place`가 `occasion`(2026-12-05 검토 반영), `gather.slots`가 `schedule.json`의 칸 이름, `unavailableCategories`가 `actions.json`의 범주, 효과식 파싱(배역 `guest`·`victim`만, 갈래의 바탕 효과도), 갈래의 `drinkPerGuest` ≥ 0과 문자열 `occasion.{kind}.{option}`(단계 2a), `citeKinds`가 비지 않고 알려진 `SubType`(24.6), 같은 `citeGroup` 안의 `citeKinds`가 같음, 갈래 ID 중복, 문자열 키.

### `promises.json` (새 파일)

정의 클래스 `PromiseDef`(`Talehold.Data`).

| 종류 | `days` | `onMade` | `onMadeDistrusted` | `onKept` | `onBroken` | 인자 |
|------|--------|----------|--------------------|----------|------------|------|
| `job_request` | 3 | `holder.mood += 5 (3d)` | `holder.mood += 1 (3d)` | `holder.loyalty += 6` · `addMemory(holder, 'PromiseKept')` | `holder.loyalty -= 8` · `addMemory(holder, 'PromiseBroken')` | 직무(건 때의 `RequestedJob`) |
| `pay_arrears` | 3 | 같다 | 같다 | 같다 | 같다 | — |
| `build_facility` | 7 | 같다 | 같다 | 같다 | 같다 | `facility` |
| `stock_food` | 3 | 같다 | 같다 | 같다 | 같다 | `item: food`, `amount: 30` |
| `separate_from` | 2 | 같다 | 같다 | 같다 | 같다 | `subject` |

- 기한·효과·수량은 모두 결정(PM 2026-12-05, 사용자 승인 전)이다. 기대 기분 요인의 기간은 기한과 같게 둔다.
- 1차 종류는 다섯이다. `stock_drink`는 근거 필드가 없어 뺐다(24.7). 결정(PM 2026-12-05, 사용자 승인 전).
- 필드: `id`, `labelKey`, `days`, `grounds`(판정 종류와 인자의 목록, 받는 사람 기준, 하나는 참), `available`(판정 종류와 인자, 없어도 된다), `judge`(판정 종류와 인자), `onMade`·`onMadeDistrusted`·`onKept`·`onBroken`(효과식, 배역 `holder`).
- `grounds`의 처음 값(24.7 표): `job_request` `[{ "kind": "hasRequestedJob" }]` · `pay_arrears` `[{ "kind": "hasArrears" }]` · `build_facility` `[{ "kind": "workplaceIs" }]` · `stock_food` `[{ "kind": "hasMoodFactor", "factors": ["hunger_critical", "rough_meal", "missed_meal"] }]` · `separate_from` `[{ "kind": "dislikesSubject", "labels": ["hostile", "nemesis"], "maxAffinity": -10 }]`. 결정(PM 2026-12-05, 사용자 승인 전).
- 검증기: `grounds`가 비지 않음, 판정 종류가 아는 것인지, 인자(직무·시설·품목·기분 요인·관계 라벨 ID)가 데이터에 있는지, 효과식, 문자열 `promise.{id}`.

### `levers.json` (새 파일)

정의 클래스 `LeverDef`·`LeverLinkDef`(`Talehold.Data`).

```json
{
  "levers": [
    { "id": "dinner", "command": "HoldOccasion", "occasion": "dinner", "personMatch": "notice", "leadMinutes": 600, "labelKey": "lever.dinner", "couldKey": "lever.dinner.could" },
    { "id": "audience_listen", "command": "HoldOccasion", "occasion": "audience", "option": "listen", "personMatch": "notice", "leadMinutes": 60 },
    { "id": "promise_arrears", "command": "HoldOccasion", "occasion": "audience", "option": "promise", "promise": "pay_arrears", "personMatch": "notice", "leadMinutes": 60 },
    { "id": "promise_job", "command": "HoldOccasion", "occasion": "audience", "option": "promise", "promise": "job_request", "personMatch": "notice", "leadMinutes": 60 },
    { "id": "promise_separate", "command": "HoldOccasion", "occasion": "audience", "option": "promise", "promise": "separate_from", "personMatch": "notice", "leadMinutes": 60 },
    { "id": "herb_search", "command": "OrderHerbSearch", "personMatch": "any", "leadMinutes": 180 },
    { "id": "assign_healer", "command": "AssignJob", "job": "healer", "personMatch": "any", "pick": "bestSkill", "leadMinutes": 30 },
    { "id": "assign_farmer", "command": "AssignJob", "job": "farmer", "personMatch": "any", "pick": "bestSkill", "leadMinutes": 1440 },
    { "id": "build_infirmary", "command": "OrderBuild", "facility": "infirmary", "personMatch": "any", "leadMinutes": 2880 },
    { "id": "stock_food", "command": "OrderStockpile", "item": "food", "quantity": 20, "personMatch": "any", "leadMinutes": 0 },
    { "id": "ration_policy", "command": "SetPolicy", "policy": "ration", "value": "all", "personMatch": "any", "leadMinutes": 0 }
  ],
  "links": [
    { "from": "notice:injury_severe", "levers": ["herb_search", "assign_healer", "build_infirmary"] },
    { "from": "notice:injury_dying", "levers": ["herb_search", "assign_healer", "build_infirmary"] },
    { "from": "notice:hunger", "levers": ["stock_food", "assign_farmer", "ration_policy"] },
    { "from": "notice:arrears", "levers": ["promise_arrears"] },
    { "from": "notice:desertion_risk", "levers": ["audience_listen", "dinner"] },
    { "from": "notice:friendless", "levers": ["dinner", "audience_listen"] },
    { "from": "notice:cold_pair", "levers": ["dinner", "promise_separate"] },
    { "from": "notice:rival_coworkers", "levers": ["promise_separate", "dinner"] },
    { "from": "notice:stress_high", "levers": ["audience_listen", "dinner"] },
    { "from": "notice:job_wish", "levers": ["promise_job"] },
    { "from": "fact:Stress70", "levers": ["audience_listen", "dinner"] }
  ],
  "losses": ["Death", "DiedOfWounds", "ScoutMissing", "Deserted", "X1_Binge", "X2_Withdraw", "X3_Outburst"]
}
```

- 필드: `command`(7.11의 이름), 고정 인자(`occasion`·`option`·`promise`·`job`·`facility`·`item`·`quantity`·`policy`·`value`), `personMatch`(`notice`|`any`), `pick`(사람을 고르는 규칙, 처음은 `bestSkill` 하나), `leadMinutes`, `labelKey`·`couldKey`(없으면 `lever.{id}`·`lever.{id}.could`).
- `links.from`은 `notice:{징후 종류}` 또는 `fact:{사실 SubType}`이다. 되짚기와 징후판이 같은 표를 쓴다(원안).
- 위 손잡이·잇기·상실 목록과 `leadMinutes`·`quantity`·`value`는 결정(PM 2026-12-05, 사용자 승인 전)이다. `leadMinutes`는 걸음과 작업 시간을 어림한 값이고, 단계 4에서 데모 시드로 재서 고친다. 잇기 줄은 징후·자리 사건 묶음과 함께 는다.
- 검증기: `command`가 7.11에 있는 이름, 고정 인자 ID가 데이터에 있음(정책 값은 `policies.json`의 `options`), `personMatch`·`pick`이 아는 값, 징후 종류가 어떤 스토리렛의 `notice.kind`에 있음, 문자열 키.

### 스토리렛 정의에 더하는 필드 (05 5.7)

| 필드 | 뜻 | 근거 |
|------|----|------|
| `trigger.type: "onOccasion"`, `trigger.occasion`, `trigger.option`(선택) | 그 종류(·갈래)의 자리가 차려지면 후보. 처리 규칙은 24.4 "자리 사건 엔진의 규칙". 구현 2026-12-05(단계 2a) | 원안 |
| 배역의 `from` | `participants`(기본, `onOccasion`일 때) = 지금 그 자리에 앉은 사람(명단에서 빠진 사람과 자리를 뜬 사람을 뺀다). `all` = `Active` 주민 전부(참석자도 든다. 빼려면 filter로 뺀다). `onOccasion` 밖에서 쓰면 검증기 오류. 구현 2026-12-05(단계 2a) | 결정(PM 2026-12-05, 사용자 승인 전). 맞수의 시샘처럼 참석하지 않은 사람도 배역이 된다 |
| `replacesBase` | 참이면 그 자리의 바탕 효과를 건너뛴다. `onOccasion` 밖에서 쓰면 검증기 오류. 구현 2026-12-05(단계 2a) | 결정(PM 2026-12-05, 사용자 승인 전) |
| `notice.kind` | 이 스토리렛의 사실은 징후다. `kind`는 `levers.json` `links`의 열쇠 | 원안(스토리렛으로 쓴다) / 필드 모양은 결정 |
| `notice.openDays` | 열려 있는 최대 날 수 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `notice.closeWhen` | 닫힘 조건식(24.8) | 결정(PM 2026-12-05, 사용자 승인 전) |
| `notice.deadline` | 남은 시간(시간 단위)을 내는 식. 없으면 늦는 손잡이 판정을 하지 않는다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `notice.maxOpen` | 같은 징후 종류의 열린 징후 상한. 없으면 제한 없음(24.8) | 결정(PM 2026-12-05, 사용자 승인 전) |

검증기: `notice`가 있으면 중요도 ≥ `log.permanentImportance`, 사람 징후는 `cooldownScope: perRole:{첫 배역}`, `openDays` ≥ 1, `maxOpen` ≥ 1(있으면), 같은 `kind`의 스토리렛끼리 `maxOpen`이 같음, `closeWhen`·`deadline` 파싱.

### 조건·효과 어휘에 더하는 것 (05 5.7)

| 어휘 | 뜻 | 원인(경로 E) | 근거 |
|------|----|--------------|------|
| `attended(a, '종류', 일수, '갈래'?)` | a가 최근 n일 참석해 차려진 그 자리 수(자리 기록에서). 셈: 상태가 `Held`·`Done`이고, 차려진 날(차려진 틱의 날)이 오늘을 넣어 최근 `일수`일 안이고(오늘 − 일수 < 그 날 ≤ 오늘), a가 명단에 있는(모이는 동안 빠지지 않은) 자리. 자리를 뜬 사람도 앉았던 것으로 센다. **지금 처리 중인 자리도 센다**(이미 차려졌다). 갈래를 주면 그 갈래의 자리만. 구현 2026-12-05(단계 2a) | 가장 최근 센 자리의 `OccasionHeld`(큼을 요구할 때. 센 자리가 없으면 출처 없음) | 원안(최근 초대 횟수) / 셈의 세부는 결정(PM 2026-12-05, 사용자 승인 전) |
| `othersAttended(a, '종류', 일수)` | 같은 범위의 자리마다 a를 뺀 앉은 사람 수의 합. 구현 2026-12-05(단계 2a) | 가장 최근 센 자리의 `OccasionHeld`(큼을 요구할 때) | 결정(PM 2026-12-05, 사용자 승인 전) |
| `.recognition` | 가진 특성 정의의 `recognition` 합(`traits.json`, 아래 그 밖의 데이터). 모든 계기의 스토리렛에서 쓴다. 구현 2026-12-05(단계 2a) | 없음(타고난 특성) | 원안(특성 정의의 필드) |
| `occasion.kind` · `.option` · `.size` · `.drink` · `.silver` · `.facility` · `.patients` | 지금 자리의 값(`onOccasion`에서만. 밖에서 쓰면 검증기 오류). 단계 2a는 넷만 만들었다: `.kind`(종류 ID), `.option`(갈래 ID, 없으면 `''`), `.size`(지금 앉은 사람 수 = 명단 − 자리를 뜬 사람), `.drink`(술을 냈으면 참 = 자리 기록의 `DrinkPaid` > 0). `.silver`·`.facility`·`.patients`는 부름·둘러보기 단계에서 더한다 | 자리 사실이 계기(`Trigger`) | 결정(PM 2026-12-05, 사용자 승인 전) |
| `inCited(a)` | a가 지금 자리의 인용 사실 관련자인가 | 인용 사실 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `lord.promisesKept` · `lord.promisesBroken` | 이 런에서 지킨·어긴 약속 수 | 가장 최근 그 사실 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `friends(a)` | a의 친구 이상 라벨(`friend`·`best_friend`) 수 | 큼을 요구할 때 그 라벨 변화 사실 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `sameWorkplace(a, b)` | 둘 다 직무가 있고 직무의 `workplace`가 같다 | 없음(지금의 배치). 계기는 직무 변경 사실 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `daysSinceBetween(a, b, '사실 종류')` | a·b가 둘 다 관련 캐릭터인 가장 최근 그 종류 사실 뒤의 날 수(없으면 9999). 모든 계기의 스토리렛에서 쓴다. 단계 4의 어휘 가운데 이것 하나만 단계 2a에서 당겨 만들었다(2b가 시작 사연 `Backstory`를 읽는 저녁 사건에 쓴다). 구현 2026-12-05(단계 2a) | 최근임을 요구할 때 그 사실(`daysSince`와 같은 규칙) | 결정(PM 2026-12-05, 사용자 승인 전) |
| 효과 `leaveOccasion(role)` | 그 배역이 자리를 뜬다(뜨는 길은 24.4 자리 사건 엔진의 규칙). `onOccasion` 스토리렛의 `from: participants` 배역에만 쓴다(아니면 검증기 오류). 구현 2026-12-05(단계 2a) | — | 결정(PM 2026-12-05, 사용자 승인 전) |
| `.injuryHoursLeft` | 위독이면 시한까지 남은 시간, 아니면 9999 | 부상 사실 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `.treated` | 지금 부상이 치료받았는가(`Character.InjuryTreated`. 행동 gate 어휘에는 있고 스토리렛 어휘에는 없다) | 치료 사실(`Treated`) | 결정(PM 2026-12-05, 사용자 승인 전) |
| `market('품목')` | 시장 위탁 재고의 그 품목 수(`resource`는 창고만 본다) | 없음 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 효과 `revealConcerns(role, n)` | 24.6 근심 고르기. 둘째 인자는 정수 | 사실 `ConcernHeard` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 효과 `addMotive(role, '동기', 강도, role?)` | 05 5.7에 미구현(계획)으로 있다. 꾸짖음의 "고친다(수치 동기)"에 필요하다 | — | 원안의 반응을 쓰려면 필요 |

- 지금 효과식 함수 부르기(`DslEffects.Call`)는 둘째 인자를 문자열로 읽는다. `revealConcerns`의 정수 인자를 읽는 길은 단계 3에서 확인하고 맞춘다.

### 그 밖의 데이터

| 파일 | 더하는 것 | 근거 |
|------|-----------|------|
| `traits.json` | 필드 `recognition`(기본 0, 검증기: 0 이상). 처음 값: `proud` 1, `honorable` 0.5. 구현 2026-12-05(단계 2a) | 결정(PM 2026-12-05, 사용자 승인 전) |
| `memories.json` | `Overlooked`("불리지 못함", 감정 −20, 강도 40. `dinner_overlooked`가 남기고 `dinner_first_call`이 읽는다. 구현 2026-12-05, 단계 2a) | 결정(PM 2026-12-05, 사용자 승인 전) |
| `memories.json` | `LordListened`(감정 +15, 강도 30) · `LordRewarded`(+25, 50) · `LordReprimanded`(−30, 60) · `LordSidedWithMe`(+15, 40) · `PromiseKept`(+30, 60) · `PromiseBroken`(−40, 70) | 결정(PM 2026-12-05, 사용자 승인 전) |
| `actions.json` | `S18_SceneDine`(장면, 길이는 자리가 정한다, 장소는 자리의 막힌 가구, 활동 `Eating`, 배고픔 채움) · `S19_SceneAudience`(장면, 길이는 자리가 정한다, 장소 `keep`, 활동 `Socializing`). 끝에 더한다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `storylets/notices.json` | 징후 스토리렛(위기 묶음·일상 묶음·첫 런 안내) | 원안 |
| `storylets/occasions.json` | 자리 사건 | 원안 |
| `interactions.json` | 정의 필드 `occasionOnly`(기본 거짓, 참이면 차려진 자리의 판정에서만 후보, 24.5). 식탁 전용 종류 `table_talk` 하나(아래). 끝에 더한다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `moodFactors.json` | 정의 필드 `concern`(기본 거짓, 참이면 "듣는다"의 근심 후보, 24.6). 처음 표시: `no_friends`·`social_low`·`social_critical`·`rough_meal`·`missed_meal` | 결정(PM 2026-12-05, 사용자 승인 전) |

`table_talk` (`interactions.json`에 더한다):

```json
{
  "occasionOnly": true,
  "id": "table_talk", "motion": "talk", "targetMotion": "talk", "name": "밥상 이야기", "importance": 2, "durationMinutes": 10, "cooldownHours": 12,
  "tendency": { "base": 12 },
  "successChance": 0.8,
  "success": [ { "who": "both", "axis": "affinity", "delta": 6 }, { "who": "both", "axis": "trust", "delta": 3 } ],
  "failure": [ { "who": "both", "axis": "affinity", "delta": -2 } ]
}
```

- 시도 경향·성공·효과·쿨다운은 PM 결정 값이다. 결정(PM 2026-12-05, 사용자 승인 전). 실패의 화면 이름은 "서먹한 침묵"(문구 키 `log.interaction.table_talk.fail`).
- 중요도는 2다. 피드는 중요도 2부터 보인다(`balance.json` `feed.minImportance`, 잡담은 1이라 보이지 않는다). 성주가 차린 자리의 결과는 피드에 보여야 한다(24.13 자리 뒤의 결과). 쿨다운 12시간이라 한 식탁에서 쌍마다 많아야 한 줄이다. 결정(PM 2026-12-05, 사용자 승인 전).
- 길이 10분·동작 `talk`는 잡담(`chat`)과 같다. 길이는 묶지 않으므로(24.5) 손님의 행동을 늘이지 않는다. 쌍의 쿨다운·오늘 횟수 기록은 다른 종류와 같다.
- 성공 판정의 보정(매력·호감·기분, 05 5.3)은 그대로 받는다(`fixedChance` 없음).
- 새 상호작용이라 사건 엑셀(`docs/design/talehold-events.xlsx`)을 먼저 고친다(단계 1b). 문자열 키 `log.interaction.table_talk`·`.fail`과 대사 키도 함께 더한다.

## 24.12 인과 기록

| 사실 | `LogType` / `SubType` | 중요도 | 관련 캐릭터 | 원인이 가리키는 것 | 문구 키 | 근거 |
|------|----------------------|--------|-------------|--------------------|---------|------|
| 자리를 엶 | `Command` / `HoldOccasion` | 3 | 참석자(둘러보기는 없음) | 없음(경로 A 뿌리). 열린 징후를 보고 썼으면 그 징후 사실(`Trigger`) | `log.command.HoldOccasion.{kind}` | 원안 / 중요도는 결정 |
| 모자란 식량·술을 삼 | `Economy` / `StockpileBought` | 지금과 같다 | 없음 | 명령 사실(`Command`) | 지금과 같다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 차려짐 | `Outcome` / `OccasionHeld` | 3 | 참석자(`CharacterId` 순) | 명령 사실(`Command`). 인용 사실(`Trigger`, 상·꾸짖음) | `log.occasion.{kind}.held` | 원안(사실·참석자) / 종류·중요도는 결정(PM 2026-12-05, 사용자 승인 전) |
| 접힘 | `Outcome` / `OccasionCancelled` | 2 | 참석자 | 명령 사실(`Command`) + 접은 계기(경보면 `Phase` 사실, 빠진 사람이면 그 상태 사실, 장소면 그 시설 사실)(`Trigger`) | `log.occasion.Cancelled` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 자리 사건 | `Storylet` / 스토리렛 ID | 데이터 | 배역 | `OccasionHeld`(`Trigger`) + 조건 출처(`Condition`, 경로 E) | `story.{id}` | 원안 |
| 근심을 털어놓음 | `Outcome` / `ConcernHeard` | 3 | 손님 | `OccasionHeld`(`Trigger`) + 근심의 출처 사실(`Condition`). 근심이 기분 요인이면 출처 사실이 없어 `OccasionHeld`뿐이고, 문구 인자에 요인 ID를 담는다(24.6) | `log.occasion.Concern` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 식탁의 대화 | `Interaction` / 상호작용 ID(`table_talk` 포함) | 지금과 같다(종류의 `importance`) | 쌍(건 쪽 먼저) | 05 5.3 규칙(조건의 출처) + 만남의 계기 `OccasionHeld`(경로 D2, `Trigger`) | 지금과 같다(`log.interaction.{id}`) | 원안(계기) / 판정의 길은 결정(PM 2026-12-05, 사용자 승인 전) |
| 짬이 참 | `Outcome` / `AttentionRefilled` | 1 | 없음 | 없음(시계가 만든 뿌리 사실) | `log.lord.AttentionRefilled` "짬이 {0} 찼다." | 결정(PM 2026-12-05, 사용자 승인 전). 06:00에 찬 양이 있을 때만. 피드에 띄우지 않는다 |
| 약속을 지킴 | `Outcome` / `PromiseKept` | 3 | 받은 사람 | 약속을 건 `OccasionHeld`(`Trigger`) + 지킨 조건을 만든 건 뒤의 사실(`Condition`: 직무 변경 명령·`ArrearsPaid`·`FacilityBuilt`·`StockpileBought`) | `log.promise.Kept` | 원안 |
| 약속을 어김 | `Outcome` / `PromiseBroken` | 3 | 받은 사람 | 약속을 건 `OccasionHeld`(`Trigger`) | `log.promise.Broken` | 원안 |
| 약속이 사라짐 | `Outcome` / `PromiseVoid` | 2 | 받은 사람 | 건 사실 + 그 사람의 떠남·죽음 사실(`Trigger`) | `log.promise.Void` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 징후 | `Storylet` / 스토리렛 ID | 데이터(`log.permanentImportance` 이상. 위기는 한 단계 높게) | 배역 | 경로 E 그대로 | `story.{id}` | 원안 / 중요도 하한은 결정(PM 2026-12-05, 사용자 승인 전) |
| 징후가 닫힘 | `Outcome` / `NoticeClosed` | 3 | 징후의 관련 캐릭터 | 징후 사실(`Trigger`) + 풀린 계기 사실(`Condition`, 있으면) | `log.notice.Closed` | 결정(PM 2026-12-05, 사용자 승인 전). 피드에는 띄우지 않는다 |

- 짬의 변화마다 원인 사실이 있다(24.3): 쓰기 = `HoldOccasion` 명령 사실, 돌려받기 = `OccasionCancelled`, 06:00 차기 = `AttentionRefilled`, 전투 뒤 = 단계 전환 사실(`LogType.Phase` / `Life`, `Sim/Run/RunState.cs:105`). 전투 뒤 짬은 새 사실을 남기지 않는다. 결정(PM 2026-12-05, 사용자 승인 전).
- 바탕 효과·약속 효과의 장부 변화(충성·기분·관계)는 그 사실 ID를 원인으로 쓴다(12.6). 효과 자체는 사실을 남기지 않는다(05 5.7).
- 상의 은화는 금고 장부에 −, 받은 사람의 지갑 범주 집계(13.11)에 +로 적는다. 원인은 `OccasionHeld`. 지갑 집계의 범주는 "성주의 상"을 새로 둔다(13.11에 더한다).
- 식탁의 식량·술 차감과 돌려받기는 `OccasionHeld`가 아니라 명령 사실·`OccasionCancelled`를 원인으로 한다. 지금 창고(`Stockpile`)에는 원인 사실을 받는 변화 API가 없다(지형 작업 전용 `ChangeForTerrainWork`뿐). 12.6은 창고에 장부가 붙는다고 적었으므로, 원인 사실을 받는 창고 변화 API를 단계 1a에서 먼저 만든다.
- 큰 상실의 되짚기와 열린 징후 목록은 사실이 아니라 계산이다(24.8·24.9).

**[왜?]에서 읽히는 모습** (한국어 예문):

```
미라가 가론에게 술잔을 내밀었다 (술김의 화해)
├─ [계기] 가론·미라·브론이 성주의 식탁에 둘러앉았다 (12일 18:14)
│   └─ [성주의 결정] 저녁 식탁에 가론·미라·브론을 부름 · 짬 −1, 식량 −6, 술 3 (은화 −4) (12일 09:02)
│        └─ [계기] 미라와 가론이 사흘째 말을 섞지 않는다 (11일 20:00)
└─ [배경] 가론이 미라를 모욕함 (8일)
```

- 근심: "가론이 털어놓았다: 미라에게 모욕당한 일이 아직 마음에 걸린다." ← [계기] 가론을 성으로 불러 이야기를 들음 · [배경] 미라가 가론을 모욕함(8일)
- 약속: "성주가 하넬에게 한 약속을 지켰다: 의무실을 지었다." ← [계기] 하넬을 불러 의무실을 짓겠다고 약속함(5일) · [배경] 의무실 완공(9일)
- 접힘: "경보가 울려 저녁 식탁을 접었다. 짬과 식량을 돌려받았다." ← [성주의 결정] 저녁 식탁에 부름 · [계기] 웨이브 경보

## 24.13 입력과 화면

### Command (07 7.11 표 끝에 한 줄)

| Command | 인자 | 가능한 상태 | 거절 키 | 남기는 사실 |
|---------|------|-------------|---------|-------------|
| `HoldOccasion` | `kind`, `participants`, `facility`?, `option`?, `cite`?, `promise`?, `subject`? (24.4) | `Life` | 24.4의 순서: `err.wrong_phase` → `err.unknown_occasion` → `err.unknown_option` → `err.occasion_size` → `err.occasion_unavailable` → `err.occasion_daily_limit` → `err.occasion_place` → `err.occasion_time` → `err.no_facility` → `err.no_cite` → `err.no_promise_slot` → `err.promise_unavailable` → `err.no_attention` → `err.no_food` → `err.no_drink` → `err.no_silver` | `HoldOccasion` 명령 사실, 모자란 식량·술을 샀으면 `StockpileBought`, 그 뒤 `OccasionHeld` 또는 `OccasionCancelled` |

- 명령 사실에는 문구 인자(종류, 참석자 이름, 낸 짬·식량·술, 시장에서 산 몫의 은화, 상의 은화)가 필요하다. 지금 `World.CommandFact`는 문구 키를 `"log.command." + 세부 종류`로 고정하고 문구 인자와 원인을 받지 않는다. 문구 키·인자·원인을 받는 오버로드를 단계 1a에서 더한다(같은 Command는 사실 하나라는 규칙은 그대로).

### 화면 (07에 절을 더한다. 여기에는 무엇이 보여야 하는지만)

| 화면 | 보여야 하는 것 | 근거 |
|------|----------------|------|
| **성주의 하루 띠**(늘 보인다) | 짬(●●○○○○, 점 수 = `lord.attentionMax`), 오늘 잡힌 자리(손님 초상), 열린 약속과 남은 날(진행 막대). 웨이브까지 남은 날은 넣지 않는다(11 Q78). 요소는 처음 쓰일 때 드러난다(24.8 첫 런의 안내). 모양은 07 7.17. **구현 2026-12-05**: 짬 점·오늘의 자리·[식탁](단계 1b). 약속(단계 5)과 드러나는 차례(단계 7)는 미구현(계획) | 원안 / 드러나는 차례는 결정(PM 2026-12-05, 사용자 승인 전) |
| **징후판** | 문장 + [왜?] + [할 수 있는 일] 펼치기. 많아야 `notices.boardMax`개. 냉혹이면 없다. 늦는 손잡이는 회색 | 원안 |
| 주민 카드 | [부르기 ▾](갈래 목록. 잠긴 갈래는 까닭 한 줄: "인용할 공적이 없습니다") | 원안 |
| 시설 카드 | [둘러보기](되면) | 원안 |
| 띠 | [식탁] → 초상으로 손님 고르기 → 고른 사람 사이 관계 라벨(사실) → 드는 것(짬·식량·술·은화) → [차린다] | 원안. **구현 2026-12-05**(단계 1b, 07 7.17): 술은 단계 2 |
| 미리보기 | 사실(누가, 관계 라벨, 드는 것, 언제 차려지는지)과 예상(반응, 앙숙 쌍이면 "다툼이 날 수 있다", 직무의 일터가 자리의 장소 시설인 손님(식탁이면 요리사)이 있으면 "그 시각 요리사가 일터를 비운다". 문구는 07 7.17이 정본이다. 직무 ID로 가르지 않는다)을 나눈다(07 7.5 표, 정보 난이도) | 원안 / 요리사 줄은 결정(PM 2026-12-05, 사용자 승인 전). **구현 2026-12-05**(단계 1b, 07 7.17): 시작 사연 줄을 더했다. 정보 난이도 값이 없어(11 Q88) 예상은 늘 보인다 |
| 자리 뒤의 결과 | 차려진 동안 손님 머리 위 말풍선(상호작용), 주민 정보창에 "성주의 식탁에 불렸다" 기분 요인 줄, 관계 라벨이 바뀌면 피드 줄 | 결정(PM 2026-12-05, 사용자 승인 전). 손잡이를 당긴 뒤 무엇이 달라졌는지 보이게 |
| 자리 사건 | 말풍선과 장면(17.13)으로 화면에서 일어난다 | 원안 |
| 큰 상실의 [왜?]·함락 화면 | 되짚기 줄(많아야 `recall.maxLines`) | 원안 |

- 화면은 `Occasions.Check`·`Notices.Open`·`Recall.For`를 읽기만 한다. 상태는 `HoldOccasion`과 잇는 손잡이의 Command로만 바꾼다.
- 품질의 잣대(1080p 최소 글자 크기, 명조·고딕의 쓰임, 굵은 글꼴, 색 대비)는 07에 절을 더할 때 적는다(방향서 3.10).

### 문자열

새 키는 생활 쪽 파일에 둔다. 문자열 여러 파일 읽기(방향서 3.4)가 들어왔으면 `strings/ko/lord.json`, 아니면 `strings/ko.json`의 끝에 더한다. 결정(PM 2026-12-05, 사용자 승인 전). 문구는 처음 안이다.

| 키 | 문구 |
|----|------|
| `hud.lord.attention` | "짬" |
| `log.lord.AttentionRefilled` | "짬이 {0} 찼다." (피드에는 띄우지 않는다) |
| `log.interaction.table_talk` · `.fail` | "{0:이/가} {1}와(과) 밥상 이야기를 나눴다." · "{0:이/가} {1}에게 말을 붙였지만 서먹한 침묵만 흘렀다." |
| `occasion.{kind}` · `occasion.{kind}.{option}` | "식탁" · "부름" · "듣는다" · "상을 준다" · "후한 상을 준다" · "꾸짖는다" · "약속한다" · "술을 곁들인다" |
| `mood.event.occasion.{kind}` · `mood.event.occasion.{kind}.{option}` | "성주의 식탁에 불렸다" · "성주가 이야기를 들어 주었다" · "성주에게 상을 받았다" · "성주에게 꾸중을 들었다" · "성주의 약속을 기다린다" |
| `log.command.HoldOccasion.dinner` | "성주가 {0:을/를} 저녁 식탁에 불렀다. (짬 −{1}, 식량 −{2})" (이름 뒤 조사는 `{0:을/를}`, 07 7.12. 구현 2026-12-05) |
| `log.command.HoldOccasion.audience` | "성주가 {0}을(를) 성으로 불렀다. (짬 −{1})" |
| `log.occasion.{kind}.held` | "{0}이(가) 성주의 식탁에 둘러앉았다." · "{0}이(가) 성에 들어 성주 앞에 섰다." |
| `log.occasion.Cancelled` | "{0} 자리를 접었다. 짬과 식량을 돌려받았다." |
| `action.scene.dine` | "성주의 식탁에서 먹기" (`S18_SceneDine`의 행동 이름, 04 4.6. 구현 2026-12-05) |
| `occasion.why.not_active` | "지금 마을에 없다" (사람별로 올 수 없는 까닭 `Occasions.UnavailableReason`. 이 줄부터 여섯 줄이 24.4 "올 수 없는 사람"의 여섯 갈래를 차례대로 맡는다. 구현 2026-12-05) |
| `occasion.why.injured` | "다쳐서 누워 있다" |
| `occasion.why.asleep` | "자고 있다" |
| `occasion.why.outside` | "성 밖 일을 하고 있다" |
| `occasion.why.category` | "지금은 자리에 올 상태가 아니다" (`unavailableCategories`) |
| `occasion.why.other_occasion` | "다른 자리에 가 있다" |
| `log.occasion.Concern` | "{0}이(가) 털어놓았다: {1}" |
| `log.promise.Kept` · `.Broken` · `.Void` | "성주가 {0}에게 한 약속을 지켰다: {1}" · "성주가 {0}에게 한 약속을 어겼다: {1}" · "{0}이(가) 떠나 약속이 사라졌다: {1}" |
| `log.notice.Closed` | "{0}" (징후 문장, 피드에는 띄우지 않는다) |
| `promise.{id}` | "바라는 일로 옮겨 준다" 등 24.7 표의 이름 |
| `lever.{id}` · `lever.{id}.could` | "식탁" · "식탁에 부를 수도 있었다" |
| `lever.late` | "늦다" |
| `recall.line` | "{0}일째, {1}. {2}" |
| `cause.notice` | "징후를 보고" |
| `err.unknown_occasion` | "알 수 없는 자리입니다." |
| `err.unknown_option` | (있음, `ko.json` "그런 선택지가 없습니다." 그대로 쓴다. 2026-12-05 단계 1a 확인) |
| `err.occasion_size` | "부를 수 있는 인원이 아닙니다." |
| `err.occasion_unavailable` | "지금 올 수 없는 사람이 있습니다." |
| `err.occasion_daily_limit` | "오늘은 이미 불린 사람입니다." |
| `err.occasion_place` | "그날 그 자리는 쓸 수 없습니다." |
| `err.occasion_time` | "지금은 부를 수 없는 때입니다." |
| `err.no_cite` | "인용할 일이 없습니다." |
| `err.no_promise_slot` | "더는 약속을 걸 수 없습니다." |
| `err.promise_unavailable` | "지금 걸 수 없는 약속입니다." |
| `err.no_attention` | "짬이 모자랍니다." |
| `err.no_food` | "식량이 모자랍니다." |
| `err.no_drink` | "술이 모자랍니다." |
| `err.no_facility` | "아직 지어지지 않은 시설입니다." |
| `occasion.why.daily_limit` | "오늘은 이미 불렸다" (사람별 까닭, `Occasions.AtDailyLimit`. 결정(PM 2026-12-05, 사용자 승인 전)) |
| `hud.lord.*` · `lord.pick.*` | 띠와 손님 고르기판의 화면 문구(07 7.17). `strings/ko/lord_view.json`에 둔다(`hud.lord.attention`만 `lord.json`). 결정(PM 2026-12-05, 사용자 승인 전) |
| `story.{id}` · `bubble.story.{id}` · `mood.event.{id}` (자리 사건), `occasion.dinner.drink`, `memory.Overlooked` | 자리 사건의 피드 문장·말풍선 대사·기분 요인 이름(05 5.7·5.9의 스토리렛 키와 같은 꼴), 술 갈래 이름 "술을 곁들인다", 기억 이름 "불리지 못함". 단계 2a부터 `strings/ko/occasion_events.json`에 둔다(`hud.lord.attention`의 `lord.json`과 나눈다). 결정(PM 2026-12-05, 사용자 승인 전) |
| `why.situation.occasion.{kind}` · `.go` | 자리 행동 중인 손님의 상황 문장(12.10 상황 표): "성주의 식탁에 불려 함께 저녁을 먹는다." · "성주의 식탁에 불려 식당으로 간다." 결정(PM 2026-12-05, 사용자 승인 전) |

## 24.14 결정론·저장·해시 (공용 뼈대에 닿는 곳)

공용 뼈대에는 덧붙이기만 한다(11 Q73 규약). 닿는 곳을 한 표에 모은다.

| 뼈대 | 닿는 것 | 덧붙이는 방식 | 단계 |
|------|---------|---------------|------|
| 07 7.11 Command 목록 | `HoldOccasion` 한 줄 | 표 끝에 더한다. 있던 줄은 그대로(`ILeverCommand`는 코드 인터페이스일 뿐 줄을 바꾸지 않는다) | 1a |
| 08 8.4 틱 순서 | 새 단계 없음. 2단계 `Daily`에 06:00 짬 차기와 `AttentionRefilled`(열림 판정 뒤), 식탁의 `gather.hour` 모이기 시작과 자리 막기(18:00 처리에 붙는다) · 4단계 끝에 자리 진행(도착·차려짐·식탁의 대화·기다림 한도·끝) · 7단계에 징후 판정(스토리렛 `hourly` 판정 뒤)·징후 닫힘·약속 판정 · 9단계에서 `OccasionHeld`를 받아 자리 사건과 바탕 효과 · 10단계 `WaveAlert` 전환 때 자리 접기, `BattleResult` → `Life` 전환 때 전투 뒤 짬(둘 다 `RunState.TransitionTo`의 기존 걸이 자리, 성 밖 의뢰 끊기 옆, 11 Q89. `BattleResult` → `Life`는 확인 Command를 처리하는 1단계에서 일어난다, `Sim/Run/RunState.cs:132-133`) | 표의 각 줄 끝에 한 구절 | 1a·1b·2·4·5 |
| 08 8.5 Rng | 자리 사건의 고르기는 `Events`(후보가 있을 때만 한 번). 배역 묶기는 무작위를 쓰지 않는다(24.4 자리 사건 엔진의 규칙, 단계 2a 결정(PM 2026-12-05, 사용자 승인 전)). 식탁의 대화(종류 추첨·성공 판정·악화)는 지금 상호작용처럼 `Social`. 징후 판정은 확률 굴림이 없고 배역 묶기만 `Events`(징후 스토리렛이 없으면 소비 없음, 24.8). 근심 고르기·되짚기·봇·손잡이의 사람 고르기는 무작위를 쓰지 않는다 | 새 스트림 없음 | 1b·2·4 |
| 순서 | 참석자는 `CharacterId` 순으로 저장·처리. 자리는 `OccasionId` 순, 약속은 `PromiseId` 순. 징후 후보는 데이터 순서, 징후 닫힘은 징후 사실 ID 순, 판은 중요도 → 닫히는 때 → 사실 ID. 되짚기는 24.9 순서. 손잡이 사람 고르기는 기술 → ID | — | 1a~6 |
| ID 타입 | 런 안 개체 `OccasionId`·`PromiseId`(1부터, 재사용하지 않음, 08 8.6) | `IdSequences`에 두 줄 | 1a |
| 08 8.8 저장 | 입력 한 줄 `HoldOccasion`. `args`는 평평한 문자열 목록이고 순서를 고정한다: 종류, 참석자 수 n, 참석자 n개, 시설, 갈래, 인용 사실 ID, 약속 종류, 다른 주민. 없는 인자는 빈 문자열. 정의는 문자열 ID. DTO 형식(`SaveInput { at, kind, args }`)은 그대로 | `SaveBuilder`의 Command ↔ 입력 변환에 한 종류 | 1a |
| 저장 판 번호 | **저장의 형식**(DTO, 입력 종류, `args` 순서)이 바뀌는 PR이 판 번호를 올려 이전 저장을 "이전 버전" 문구로 거절한다(11 Q73 ② "저장 형식이 바뀌면 판 번호를 올린다"). 단계 1a는 입력 종류 `HoldOccasion`을 더하므로 올린다. 상태 해시 덤프에 줄만 더하는 PR("스토리렛 장부를 `World`로")은 올리지 않는다: 저장 DTO가 그대로이고, 규칙이 바뀐 판의 옛 저장은 해시 불일치로 이미 막힌다(08 8.5·8.8). 결정(PM 2026-12-05, 사용자 승인 전) | `version` +1 | 1a |
| 상태 해시 | 덤프 끝에 차례로 머리줄과 함께: `lord`(짬, 다음 `OccasionId`, 다음 `PromiseId`), 자리 기록(24.4의 항목 전부), 막힌 자리(가구·자리 번호·`OccasionId`), 약속 장부(ID·종류·받은 사람·인자·건 틱·기한 틱·건 사실·상태)와 지킨·어긴 수. 약속 장부의 머리줄은 단계 1a에서 빈 채로 미리 쓴다. 그래서 단계 5는 덤프 형식을 바꾸지 않는다. 징후 목록(캐시)·되짚기는 계산이라 넣지 않는다 | `StateHasher` 끝에 덧붙인다. 자리·약속이 없는 런도 머리줄은 쓴다 | 1a |
| 맵 뼈대 | 닿지 않는다. 성주의 식탁은 식당의 기존 가구다 | — | — |

- 골든 해시: 단계 1a는 상태 해시 머리줄이 늘고 짬이 찬 날마다 `AttentionRefilled` 사실이 생겨(짬을 쓰지 않는 `basic`도 상한에 닿기 전 며칠은 생긴다) 모든 골든 값이 바뀐다. 그 뒤 단계는 기본 봇(`basic`)이 짬을 쓰지 않고 약속을 걸지 않으므로 골든 값을 바꾸지 않아야 한다. 단, `notices.json`이 들어오는 단계 4는 징후 사실과 `Events` 소비가 생겨 바뀐다. 바뀌는 PR은 작업 브랜치에서 표를 고치지 않고 새 값과 이유를 보고한다(방향서 3.11).
- 같은 시드 + 같은 입력 → 같은 해시. 정보 난이도가 달라도 같다.

## 24.15 헤드리스: 봇과 지표

### 봇

지금 봇은 `Bots.Create(name, data)`의 `switch`가 만든다(`idle`·`basic`·`builder`). `builder`처럼 `BasicBot`을 안에 두고 그 뒤에 더하는 봇 둘을 더한다. `basic`의 뜻은 바꾸지 않는다(전투 담당의 측정 기준).

| 봇 이름 | 원안 이름 | 규칙 | 근거 |
|---------|-----------|------|------|
| `basic` | 가만 | 지금 그대로. 짬을 쓰지 않는다 | 결정(PM 2026-12-05, 사용자 승인 전). 원안은 `idle`이다. `idle`은 직무 배치·짓기도 하지 않아 손잡이의 차이와 섞이므로 하한선으로만 남긴다 |
| `lever_all` | 늘 다 씀 | `basic` 규칙 뒤 06:00에, 짬이 있는 동안 식탁 → 부름(`listen`) 차례로 연다. 손님은 **목표 없이 돌아가며** 고른다: 올 수 있는 `Active` 주민을 `CharacterId` 순으로 늘어놓고, 지난번 고른 마지막 사람 다음부터 최대 인원. 부름도 같은 돌림으로 한 사람. 창고 식량이 비용보다 적으면 `Check`가 받는 한 시장에서 사는 길(24.5)을 쓴다. 술 갈래는 `Check`가 받을 때만 쓴다(먼저 술 갈래로 묻고, 거절이면 갈래 없이 묻는다). `Occasions.Check`가 거절하면 그 종류는 그날 다시 묻지 않고 다음 차례. 최소 인원에 못 미치면 그 종류는 건너뛴다. **구현 2026-12-05**(1c): 여는 시각은 짬이 찬 뒤 1분(`lord.attentionHour`:01). 그때 손님이 최소 인원에 못 미치면(대개 자고 있다) 그날 차릴 수 있는 동안 매 정시 :01에 다시 본다(결정(PM 2026-12-05, 사용자 승인 전, 구현자 기본안). 06:01 한 번만 보면 7일 가운데 4~5일을 건너뛰었다), 차례 목록은 `balance.json` `headless.leverAll.occasions`, 한 종류는 하루 한 번만 묻는다. 올 수 있는 사람 = `UnavailableReason`이 없고 그날 하루 상한(`AtDailyLimit`)에 닿지 않은 사람. 돌림의 자리(지난번 마지막 사람)는 봇 안에 두고 상태 해시에 들지 않는다 | 원안(정해진 차례) / 돌림과 고르는 법은 결정(PM 2026-12-05, 사용자 승인 전). 누구를 고르느냐가 아니라 짬을 쓰는 것만의 값을 재려고. 술 갈래를 받을 때 쓰는 것은 결정(PM 2026-12-05, 사용자 승인 전): 단계 2a가 술 갈래 사건을 넣었으니 술이 생기면 그 사건도 잰다. 시작 마을에는 술이 없어 초반에는 늘 갈래 없이 열린다 |
| `lever_notice` | 징후를 보고 씀 | `basic` 규칙 뒤, 생활 단계의 매 정시에 열린 징후를 판 순서로 본다. 아직 다룬 적 없는 징후마다 잇는 손잡이 가운데 판정 함수가 받고 늦지 않은 첫 것을 보낸다. 사람은 24.8 `personMatch`·`pick`대로. 식탁은 징후의 관련 캐릭터로 채우고, 최소 인원에 모자라면 첫 관련 캐릭터와 호감이 가장 높은 사람(같으면 ID)으로 채운다. 다룬 징후는 다시 보지 않는다 | 원안 / 세부는 결정(PM 2026-12-05, 사용자 승인 전) |

- 봇은 `World.Enqueue`로만 넣는다. 무작위를 쓰지 않는다.

### 지표 (`RunMetrics`에 더한다)

단계 1c(2026-12-05)에서 `AttentionSpentPerDay`·`OccasionsByKind`·`OccasionEventKinds`·`OccasionEventRepeat`·`FriendlessDay10`·`FriendlessEnd`(있던 `friend_share_d*`로 읽는다)·`DinnersToFriend`·`TableTalkByKind`·`HostileDinnerSplit`·`CanteenGrowDay`를 구현했다. `runs.csv` 칸 이름과 세는 법은 08 8.9 "성주의 손잡이 지표". 나머지 줄은 그 시스템의 단계에서 더한다.

| 지표 | 뜻 | 근거 |
|------|----|------|
| `AttentionSpentPerDay` | 하루에 쓴 짬 | 원안 |
| `OccasionsByKind` | 자리 종류별 차려진·접힌 수 | 원안 |
| `OccasionEventKinds` · `OccasionEventRepeat` | 자리 사건의 가짓수, 같은 사건이 되풀이된 비율 | 원안 |
| `PromisesMade` · `Kept` · `Broken` | 약속 | 원안 |
| `NoticesPerDay` · `NoticeZeroDays` | 하루에 뜬 징후, 징후가 하나도 없던 날의 비율 | 원안 / 0인 날은 결정(PM 2026-12-05, 사용자 승인 전) |
| `NoticeCitedRatio` | 징후를 보고 쓴 명령 사실 / 손잡이 명령 사실 | 원안 |
| `MeritOpenResidents` | 날마다 상 갈래가 열려 있는(인용할 공적이 있는) `Active` 주민 수의 평균 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `CrisisSaved` | 위독 징후가 뜬 사람 가운데 살아남은 수, 그 가운데 잇는 손잡이가 쓰인 수 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `RecallCoverage` | 큰 상실(종류별) 가운데 되짚기가 한 줄이라도 나온 비율 | 원안 |
| `FriendlessDay10` · `FriendlessEnd` | 친구 이상 라벨이 없는 `Active` 주민 비율 | 원안(방향서) |
| `PlayerCausedBigEvents` | 중요도 4 이상 사실 가운데 원인 사슬(깊이 3)에 성주의 명령이 있는 비율 | 원안(방향서) |
| `DinnersToFriend` | 같은 식탁에 앉은 쌍이 친구 문턱에 닿기까지 함께 앉은 식탁 수(쌍마다, 한쪽 방향이라도 `friend` 이상이 된 때). 처음 식탁에서 서로 호감이 0 근처(호감의 절댓값 < 10)였던 쌍만 센다. 중앙값을 낸다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `TableTalkByKind` | 식탁의 대화에서 난 상호작용의 종류별 수(성공·실패 따로) | 결정(PM 2026-12-05, 사용자 승인 전) |
| `HostileDinnerSplit` | 앙숙 쌍(어느 한 방향이라도 `hostile`·`nemesis`)을 앉힌 식탁 가운데, 차려질 때와 끝날 때(`Done`)를 견줘 두 방향 호감 합이 오른 비율과 내린 비율 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `CanteenGrowDay` | 식당(`canteen`)의 레벨이 처음 오른 날 | 결정(PM 2026-12-05, 사용자 승인 전). 식탁이 막은 자리의 `turnedAway`가 식당 증축을 앞당기는지 본다(24.5 맞교환) |

### 판정 기준

헤드리스 판정에 쓰는 목표 값이다. 코드가 읽는 값이 아니라 측정을 판정하는 기준이라 명세 표에 둔다. 결정(PM 2026-12-05, 사용자 승인 전). 방향서 5절에서 온 값은 근거에 적는다.

| 기준 | 값 | 조건 | 근거 |
|------|----|------|------|
| 자리 사건 반복 | `OccasionEventRepeat` ≤ 15% | 20시드 × 20일 `lever_all` | 방향서 5절 |
| 친구 없음 | `FriendlessDay10` ≤ 20% | 20시드 × 20일, 손잡이 봇 | 방향서 5절. 견줄 기준선: 기본 봇 24시드에서 10일째 친구 없는 주민 57%(2026-12-05 임시 진단, `v2` `d7014ae`, 캠페인 `first_winter` × 30일). 함께 먹는 자리(05 5.4, 2026-12-05) 뒤로는 기본 봇의 10일째 값이 달라졌다. 비교할 때는 05 5.4 "목표와 잰 값"의 최신 값을 쓴다 |
| 식탁이 친구를 만든다 | `DinnersToFriend` 중앙값 3~5 | 20시드 × 20일 `lever_all` | 결정(PM 2026-12-05, 사용자 승인 전). 서로 낯선 두 사람(호감 0 근처)이 같은 식탁에 3~5번 앉으면 친구 문턱에 닿는다(24.5 식탁의 대화) |
| 앙숙 식탁은 한쪽으로 쏠리지 않는다 | `HostileDinnerSplit`: 오른 경우 ≥ 15%, 내린 경우 ≥ 15% | 20시드 × 20일 `lever_all` | 결정(PM 2026-12-05, 사용자 승인 전). 앙숙을 앉히는 위험과 화해의 기회가 둘 다 있어야 한다 |
| 성주가 만든 큰 일 | `PlayerCausedBigEvents` ≥ 30% | 손잡이 봇 | 방향서 5절 |
| 징후 수 | `NoticesPerDay` 평균 1~3, `NoticeZeroDays` ≤ 30% | 20시드 × 20일 | 결정 |
| 상의 열림 | `MeritOpenResidents` ≥ 1 | 20시드 × 20일 `basic` | 결정 |
| 되짚기 | 죽음(`Death`·`DiedOfWounds`)의 `RecallCoverage` ≥ 80% | 20시드 × 30일 | 결정. 방향서 5절 "죽음마다 되짚기" |
| 손잡이가 결과를 바꾼다 | 손잡이 봇 둘 가운데 하나라도 `basic`과 친구 없음 비율이 짝 평균 5%p 이상 다르다 | 같은 시드 짝 | 결정 |
| 기본 봇이 나빠지지 않는다 | 단계마다 `basic` 20시드 × 30일의 함락 수 증가 ≤ 2/20, 런당 사망 증가 ≤ 0.5 | 단계 전 `v2`와 견줌 | 결정 |
| 사람 시험의 끼어듦 | 하루 3~6번 | 사람이 마우스로 한 하루 | 원안(24.1) |

### 손잡이가 결과를 바꾸는지

- 같은 시드에서 `basic` · `lever_all` · `lever_notice`를 돌려 짝으로 견준다: 친구 없는 주민 비율, 평균 스트레스, 떠남·죽음.
- 판정: 위 표의 "손잡이가 결과를 바꾼다" 줄. `lever_all`이 세 지표 모두에서 가장 좋으면 지배 전략이 있는 것이다(실패).
- **지배 전략이 나오면 손볼 손잡이**(데이터): 바탕 효과의 크기(`occasions.json` `baseEffects`), 자리의 짬(`attention`), 손님 상한(`participants`), 손님당 식량(`cost.foodPerGuest`), 상의 은화(`silver`), 짬의 차기와 상한(`lord.*`). 이 장의 규칙은 바꾸지 않고 수치부터 본다. 수치로 안 되면 PM에게 올린다. 짬 자체는 다른 결핍과 다투지 않고 자리의 대가가 다툰다(24.3)는 결정을 그때 다시 본다.
- 조건: 20시드 × 20일(데모 캠페인)과 20시드 × 30일(`first_winter`). 먼저 4시드 × 7일로 짧게 잰다.

## 24.16 다른 장에 더할 것

이 PR은 24장만 바꾼다. 아래는 각 단계의 PR이 그 장을 고친다.

| 장·절 | 더하는 것 | 공용 뼈대 | 단계 |
|-------|-----------|-----------|------|
| 07 7.11 | `HoldOccasion` 한 줄(24.13) | 예 | 1a |
| 08 8.4 | 틱 순서 표의 2·4·7·9·10단계 줄에 한 구절씩(24.14). 4단계의 "옛 장면 진행(폐기)"과 자리 진행의 관계 한 줄 | 예 | 1a·1b·2·4·5 |
| 08 8.5 | 스트림 표의 `Events` 쓰는 곳에 자리 사건·징후 배역. 상태 해시 담는 것에 짬·자리 기록·막힌 자리·약속 | 예 | 1a·2·4 |
| 08 8.6 | ID 표: `OccasionId`·`PromiseId`, 자리·갈래·약속·손잡이 종류 ID, 기억 타입 여섯, 행동 `S18_SceneDine`·`S19_SceneAudience` | 예(ID 타입) | 1a·1b·3·5 |
| 08 8.8 | 입력 종류 `HoldOccasion`과 `args` 순서, 판 번호 | 예 | 1a |
| 08 8.9 | 봇 `lever_all`·`lever_notice`, 지표(24.15) | 아니오 | 1c·4 |
| 02 2.4 | 하루의 고정 처리 순서에 06:00 짬, 18:00 식탁 모이기와 자리 막기 | 아니오 | 1a·1b |
| 04 4.2 | 자리 행동 중인 참석자는 재평가를 받지 않는다(결정 시점의 예외) | 아니오 | 1b |
| 04 4.6 S 표 | `S18_SceneDine`·`S19_SceneAudience`(길이는 자리가 정한다) | 아니오 | 1b·3 |
| 04 4.15 | 효과 `addMotive` 구현(꾸짖음 반응) | 아니오 | 3 |
| 05 5.0 | 손잡이 표에 식탁·부름·둘러보기 줄 | 아니오 | 1b·3·8 |
| 05 5.3 | 차려진 자리의 손님 쌍에서 부르는 상호작용 판정(대화 가능 조건의 예외, 묶지 않음, 계기 `OccasionHeld`, 건 쪽 규칙, 24.5 식탁의 대화), 정의 필드 `occasionOnly`, 식탁 전용 종류 `table_talk`(상호작용 표에 한 줄) | 아니오 | 1b |
| 05 5.4 | 성주의 식탁은 정시 수동 판정에 들지 않는다는 한 줄(손님 쌍은 5.3의 판정을 쓴다, 24.5). 보통 주민의 식탁 대화는 5.4 "함께 먹는 자리"로 정했다(2026-12-05, 손님 쌍이 그 판정을 받지 않는다는 문장 포함). 남은 것은 정시 수동 판정 한 줄과 막힌 자리의 손님을 건너뛰는 구현이다 | 아니오 | 1b |
| 05 5.7 | 트리거 `onOccasion`, 배역 `from`, `replacesBase`, `notice` 필드 다섯(`maxOpen` 포함), 어휘와 효과(24.11), 징후의 스토리텔러 예외, 징후의 중요도 하한, 같은 종류 상한 | 아니오 | 2·3·4 |
| 07 새 절 | 성주의 하루 띠, 징후판, 식탁·부름 고르기, 미리보기, 자리 뒤의 결과(24.13), 품질 잣대 | 아니오 | 1b·7 |
| 07 7.8 | 성주의 지시 영역에 [부르기 ▾] | 아니오 | 3·7 |
| 07 7.13 | 부관 쪽지와 징후판의 관계(징후는 쪽지에 띄우지 않는다), 생활 쪽 안내 징후 | 아니오 | 4 |
| 07 7.10 · 22.10 | 함락·연대기 화면에 되짚기 | 아니오 | 6 |
| 12 12.3·12.7 | 새 사실(24.12), 경로 A의 예외(징후 `Trigger`), 경로 D2 표에 "성주의 식탁 → `OccasionHeld`" | 아니오 | 1a·1b·4 |
| 12 12.5 | 징후 사실은 중요도 하한으로 처음부터 영구 | 아니오 | 4 |
| 12 12.6 | 짬은 장부가 붙지 않는 값이고, 바뀔 때마다 사실 ID를 받는다(쓰기·돌려받기·06:00 차기 `AttentionRefilled`·전투 뒤 단계 전환 사실, 까닭 24.3). 창고 장부의 원인 사실 API | 아니오 | 1a |
| 12 12.3 | 사실 `AttentionRefilled`(중요도 1, 피드에 띄우지 않는다) | 아니오 | 1a |
| 03 3.9 | 기분 요인 정의 필드 `concern`("듣는다"의 근심 후보, 24.6). `moodFactors.json` | 아니오 | 3 |
| 13.7 | 손님당 식량 환산, `S18_SceneDine`의 끼니 질 | 아니오 | 1b |
| 13.9 | 비축 구매 품목: 코드(`StockpileOrders.Check`)는 가격이 있는 품목을 모두 받는데 13.9 본문은 "식량·자재"다. 술을 넣어 본문을 코드에 맞춘다. 식탁의 모자란 식량·술 사기 | 아니오 | 1b·2 |
| 13.10 · 13.11 | 지출 표에 상(은화)·식탁의 식량·술 구매. 지갑 범주 "성주의 상" | 아니오 | 1b·3 |
| 15 15.3 | 자리 사용 규칙에 자리 막기(`ReservedFor`) | 아니오 | 1b |
| 16 16.7 | 성주의 식탁이 막은 자리 때문에 돌려보낸 수도 `turnedAway`에 넣는다(24.5 맞교환) | 아니오 | 1b |
| 17.5 · 17.6 | 범주 "자리"·"징후", 손잡이 × 조건 표에 `HoldOccasion` 줄 | 아니오 | 2·4 |
| 17.2 N1 | 근거 어휘 검사에 `friends`·`sameWorkplace`(단계 4). `daysSinceBetween`은 2a에서 끝(17.4 F1·근거 항) | 아니오 | 2a·4 |
| 03 | 특성 필드 `recognition`, 새 기억 타입 | 아니오 | 2·3 |
| 사건 엑셀 | 자리 사건·부름 사건·징후 묶음 줄(이 장은 틀이라 고치지 않는다) | 아니오 | 2·3·4 |

## 24.17 열린 질문

PM 검토(2026-12-05)에서 답이 난 물음은 본문에 녹였다(식탁의 자리, 기준 봇, `HoldOccasion` 인자 일곱, `replacesBase`, "쉬게 해 준다", 위기 징후의 의무실 짓기, 손님당 식량, 징후의 확률 굴림, 짬과 불변 규칙 5, 짬과 다른 결핍, 근심 후보의 기분 요인, 약속의 근거, 식탁의 손님 쌍, `turnedAway`, 식탁 시각). 남은 것은 아래뿐이다. 본문은 각 줄의 기본안대로 썼다.

| 받는 사람 | 물음 | 기본안 | 11장 |
|-----------|------|--------|------|
| 사용자 | 이 장의 `결정(PM 2026-12-05, 사용자 승인 전)` 전부 | 11 Q81의 방식대로 `main`으로 가는 PR에서 한꺼번에 승인하거나 고친다 | Q81 |
| 전투 담당(PM이 전한다) | 정보 난이도(06 6.5)가 아직 런 설정에 없다(07 7.2 "준비 중"). 냉혹이면 징후판을 숨기는 규칙은 그 값을 읽는다 | 값이 생기기 전까지 징후판은 늘 보인다. 생활 쪽은 값을 읽기만 한다 | Q88 |
| 전투 담당(PM이 전한다) | 웨이브 경보 때 자리 접기와 웨이브 뒤 짬 +1을 `RunState.TransitionTo`의 기존 걸이 자리(성 밖 의뢰 끊기 옆)에 건다 | 건다. 전투 상태·명령에는 닿지 않는다. 알림이고 반대가 있으면 뺀다 | Q89 |
| 전투 담당(PM이 전한다) | 상의 인용 목록과 위기 징후가 전투 사실의 이름과 첫 관련 캐릭터를 읽는다: `Rescue`·`HeroicMoment`·부상 등급 사실(`InjurySevere`·`InjuryDying`)·덧남 사실(`WoundFestering`) | 읽기만 한다. 이름이나 관련 캐릭터 순서를 바꿀 때 알려 달라고 한다 | Q90 |
| 캠페인 담당 | 징후 문장의 화자 | 11 Q80 기본안대로 화자 없음. 새로 묻지 않는다 | Q80 |

## 24.18 구현 순서와 완료 기준

한 단계 = 한 PR. 원안의 단계 1은 크기가 커서 1a·1b·1c 세 PR로 나눈다(결정(PM 2026-12-05, 사용자 승인 전)). 단계를 마치면 그 칸에 `**구현 YYYY-MM-DD**: 실제로 한 것, 측정값, 미룬 것`을 덧붙인다. 테스트 이름은 `시스템_조건_기대`이고 수치를 이름에 넣지 않는다. 헤드리스 판정 값은 24.15 판정 기준 표를 따른다.

| 단계 | 무엇이 생기나 | 닿는 파일·시스템 | 완료 기준 (화면 · 헤드리스) | 최소 테스트 |
|------|---------------|------------------|-----------------------------|-------------|
| 1a | 짬(06:00 차기와 `AttentionRefilled`, 전투 뒤 짬 `attentionAfterWave`, 상한 6, 모든 변화에 사실 ID) + `HoldOccasion` 뼈대(종류·거절·자리 기록·접기) + 저장·해시(약속 머리줄 포함) + 앞서야 할 것: `World.CommandFact` 오버로드(문구 키·인자·원인), 원인 사실을 받는 창고 변화 API, `OutsideWork.IsOut`. 자리는 아직 모이지 않는다(`Booked`에서 접기만 시험) | `balance.json` `lord`, `occasions.json`(식탁 뼈대), `strings`, `Sim/Lord/`(새 폴더: `LordState`·`Occasions`), `World`, `Stockpile`, `RunState.TransitionTo`, `SaveBuilder`, `StateHasher`, `IdSequences`, `Validator`, `Talehold.Data`(`OccasionDef`). 명세 07 7.11·08 8.4·8.5·8.6·8.8·02 2.4·12 12.3·12.6 | 화면 없음: Sim만 바뀐다. 임시 띠와 손님 고르기는 1b에서 한꺼번에 붙인다(View 코드는 Unity에서만 컴파일된다. 결정(PM 2026-12-05, 사용자 승인 전)). 테스트에서 식탁을 한 번 열어 명령 사실의 문장과 짬·식량이 줄어든 값을 본다. 헤드리스 4시드 × 7일 `basic`: 결과가 단계 전과 같다(해시 형식과 `AttentionRefilled` 사실만 다름). **구현 2026-12-05**: 짬은 `World.Lord`와 `LordSystem`(시작값, 06:00 시설 열림 판정 뒤 차기와 `AttentionRefilled`, 전투 뒤 짬은 `RunState.OnTransition` 걸이). `HoldOccasion`은 `Occasions.Check`의 16칸이다. 지금 정의로 판정할 것이 없는 8~12·15칸은 지나가고, 갈래가 없는 종류에 갈래를 넣으면 `err.unknown_option`이다. 자리 기록 `World.Occasions`(`Booked`와 접힘만). 모자란 식량은 비축 구매와 같은 `EconomyState.Buy`로 산다. 경보 때 접기, 저장 판 6, 상태 해시 끝의 `lord`·`occasions`·`reserved-seats`·`promises` 머리줄, `World.CommandFact` 오버로드, `Stockpile.Change`, `OutsideWork.IsOut`(성 밖 채집의 가용 판정도 이것을 부른다). `balance.json` `lord`에 사실 중요도 두 키를 더했다(24.11). 시험 21개(`LordOccasionTests`) 통과. 빠른 고리 767/774(실패는 골든 3건뿐, 건너뜀 4). 헤드리스 4시드 × 7일 `basic`(2026-12-05에 잰 값): 결과 표가 해시와 `facts_Outcome`(1 → 3, 2·3일 06:00의 `AttentionRefilled` 둘)만 다르다. 미룬 것: 모이기와 그 뒤 전부(1b), 막힌 자리·약속 장부는 머리줄만, 화면 없음 | `Attention_DailyRefill_CapsAtMax` · `Attention_DailyRefill_RecordsRefilledFact` · `Attention_AtMax_NoRefilledFact` · `Attention_AfterWave_AddsCausedByPhaseFact` · `Attention_PrologueToLife_NoAfterWaveBonus` · `Attention_Start_FromBalance` · `Attention_Spend_RequiresFactId` · `HoldOccasion_NotLife_RejectsWrongPhase` · `HoldOccasion_SizeOutOfRange_RejectsOccasionSize` · `HoldOccasion_SevereInjuredGuest_RejectsUnavailable` · `HoldOccasion_SleepingGuest_RejectsUnavailable` · `HoldOccasion_SameGuestTwiceADay_RejectsDailyLimit` · `HoldOccasion_SecondDinnerSameDay_RejectsPlace` · `HoldOccasion_PlaceBlockedAndNoAttention_RejectsPlaceFirst` · `HoldOccasion_NoAttention_RejectsNoAttention` · `HoldOccasion_NoFood_RejectsNoFood` · `Dinner_Accepted_SpendsAttentionAndFood` · `Dinner_StockpileShort_BuysFromMarket` · `WaveAlert_BookedDinner_FoldsAndRefunds` · `Occasion_SaveLoad_SameHash`(선택 인자가 모두 있는 경우와 모두 없는 경우) · `Occasion_SameSeedSameInputs_SameHash` |
| 1b | 식탁 모이기: 자리 막기(`Seat.ReservedFor`, `gather.furnitureCount`), `S18_SceneDine`, 자리 행동에 묶이기, 차려짐·끝, 바탕 효과, **식탁의 대화**(`talkEveryMinutes`, 05 5.3 판정, `table_talk`·`occasionOnly`), 끼니 질, 막힌 자리의 `turnedAway` + 성주의 하루 띠(짬 점·오늘 자리)와 손님 고르기판(끝까지 쓸 화면, 07 7.17). **앞서야 할 것**: ① 상호작용 판정을 행동 밖에서 부르는 진입점(같은 추첨·판정·효과·기록, 묶지 않음, 계기 사실을 원인에 더함, `occasionOnly` 후보. 24.5 "확인한 사실") ② 식당 안이 화면에 보인다(지금 실내의 주민은 가까이 당기면 지붕만 보인다. 지붕 처리는 따로 고친다, 15.2) ③ `table_talk`을 사건 엑셀에 먼저 넣는다 | `actions.json` `S18_SceneDine`, `interactions.json`(`table_talk`), `InteractionDef`(`occasionOnly`), `InteractionSystem`(진입점, L7 후보에서 `occasionOnly` 빼기), `Seats`, `DecisionSystem`(재평가 면제), `FacilityLevels`(`turnedAway`), `Occasions`, 사건 엑셀, 문자열, `View/Lord/`(띠·고르기판). 명세 04 4.2·4.6·05 5.0·5.3·5.4·12 12.7·13.7·13.9·15 15.3·16 16.7·07 7.17 | 화면: 띠에서 손님을 골라 식탁을 열면 피드에 명령 문장이 뜨고 띠의 짬 점이 준다(캡처). 18시에 손님이 식당 첫 식탁에 앉고(식당 안이 보이는 캡처), 밥상 이야기 말풍선과 정보창의 "성주의 식탁에 불렸다" 줄, 피드의 차려짐 문장이 보인다(캡처). 헤드리스 4시드 × 7일: 식탁이 차려지고 접힘이 기다림 한도 안에서만 난다. 식탁마다 쌍의 판정 수가 `talkEveryMinutes`와 길이에 맞다. **구현 2026-12-05(Sim)**: 앞서야 할 것 ①은 `InteractionSystem.InteractAtOccasion`(묶지 않음, 계기 사실을 `Trigger` 원인으로, `occasionOnly` 후보), ③ `table_talk`은 엑셀 '대화 효과' 23·24줄과 데이터가 같다. 자리 막기 `Seat.ReservedFor`(15.3), 진행은 `OccasionProgress`(4단계 끝: 18:00 `Daily`에서 모이기 시작, 도착·차려짐·식탁의 대화·기다림 한도·끝, 9단계에서 바탕 효과). `S18_SceneDine`은 `stay`·`minCommitMinutes` 없음으로 재평가를 받지 않는다(04 4.2). 끝에 배고픔 +40과 `good_meal`(13.7). 막힌 자리 때문에 빠진 후보는 기존 `SeatBlocked` → `NoteTurnedAway`로 센다. 읽기 질의 `Occasions.UnavailableReason`(이유 키 `occasion.why.*`)·`Occasions.HostilePair`(`lord.hostileLabels`). 구현자 기본안 셋(24.4 모이는 동안): 잠깐 못 오는 손님은 기다림, 길이 막혀 저절로 끝난 자리 행동은 다시 시도, 사람이 선 칸의 자리는 뒤로. 시험: 완료 기준 20개와 진입점 4개, 이유·적대 짝·기다림·자리 고르기·가구가 사라진 접힘(계기 = 시설 사실)·저장(모이는 중·차려진 중) 6개. 빠른 고리 1012/1019(실패는 골든 3건뿐, 값은 단계 전과 같음, 건너뜀 4). 헤드리스 4시드 × 7일 `basic`(2026-12-05에 잰 값): 결과 표가 해시까지 단계 전과 같다(기본 봇은 식탁을 열지 않는다). 실제 데이터 진단(기본 봇 + 매일 06:00 식탁, 4시드 × 7일, 2026-12-05): 보냄 28 · 수락 12 · 차려짐 7 · 접힘 5(기다림 한도 2, 최소 인원 미만 2, 경보 1). 최소 인원 미만과 경보 접힘은 기다림 한도와 상관없는 접기 규칙(24.4 "모이는 동안 빠지는 사람"·"웨이브 경보")이다. 완료 기준의 "접힘은 기다림 한도 안에서만"은 모이기가 한도를 넘겨 늘어지지 않는다는 뜻으로 읽었다(문구 손질은 PM에게 올림). 끝까지 앉은 쌍의 식탁 대화 사실은 4(2번)·3(3번), 종류는 chat 9 · table_talk 6 · argue 5. 손님 쌍의 7일 호감 합은 식탁 없는 같은 시드보다 높다(11.5 대 3.8, 53.4 대 52.0, 12.0 대 −4.0). 친구가 된 쌍은 없다. 미룬 것: View 띠·손님 고르기·캡처(다음 작업), 식당 안이 보이는 것(②). **구현 2026-12-05(화면)**: `View/Lord/`에 성주의 하루 띠(짬 점, 오늘의 자리 두 줄, [식탁]과 못 여는 까닭)와 손님 고르기판(초상 격자와 못 오는 까닭, 사실 = 누가·언제·드는 것·사이 라벨·옛 사연, 예상, [차린다]와 까닭)을 붙였다(07 7.17). `T`로 판을 연다. 자리 줄을 누르면 식당으로 가서 첫 손님을 고른다. 화면과 판정이 같은 셈을 쓰게 Sim 읽기 질의 `Occasions.Quote`·`AtDailyLimit`·`CheckOpen`을 더했다(판정 순서와 결과는 그대로). 자리 행동의 상황 문장(12.10 상황 표 4). 자동 캡처 `-main3dShotLord` 일곱 장을 1920×1080에서 봤다: 띠, 셋 고른 판, 하나만 고른 판과 까닭, 잡힌 띠, 18시 식당에 앉은 손님과 상황 문장, 손님 정보창, 밤의 판(자는 사람의 까닭). 캡처에서 사건·자리가 붙인 기분 요인 이름이 ID로 보이던 것을 고쳤다. 보지 못한 것: 에디터에서 손으로 누르는 흐름, Sim이 명령을 거절해 판이 다시 열리는 경우와 앙숙 쌍의 다툼 예상 줄(시작 마을에 앙숙이 없다, 둘 다 모델 시험만). 미룬 것: 요소가 처음 쓰일 때 드러나기(단계 7), 판을 열고 닫는 연출. 검토 반영(2026-12-05): 띠를 판과 같은 폭(860)·명령 메달 판과 같은 높이(112)로 맞추고 두 머리글을 한 줄에 세웠다. 열 수 있는 [식탁] 아래에 잡을 날·시각을 보인다. 판의 사실 칸은 이름표를 굵게 가르고 사이 줄을 묶었다. 고른 초상은 금색 바탕으로 채운다. 까닭은 판에 맞춘 짧은 평서체 화면 문구(`lord.pick.{Sim 키}`)를 먼저 쓴다 | `Dinner_AtHour_GuestsSitAtLordsTable` · `Dinner_ReservedSeat_NotTakenByOthers` · `Dinner_EarlyGuest_WaitsWithoutReeval` · `Dinner_Held_FactCausedByCommand` · `Dinner_Held_BaseMoodOnEveryGuest` · `Dinner_Held_NoRoughMeal` · `Dinner_Held_GuestPairsTalk` · `Dinner_TableTalk_CitesOccasion` · `Dinner_TableTalk_RespectsDailyPairCap` · `Dinner_TableTalk_KeepsGuestsEating` · `Dinner_TableTalk_LowerSocialInitiates` · `Dinner_HostilePair_ArgueIsCandidate` · `Dinner_TableTalk_OnlyAtOccasion` · `Dinner_GuestPair_NoTeachingOrWorkedNear` · `Dinner_TableTalk_SameSeed_SameKinds` · `Dinner_Brawl_BothLeaveTable` · `Dinner_GuestDropsBelowMin_CancelsAndRefunds` · `Dinner_CanteenRebuilt_RepicksTable` · `Dinner_BlockedSeat_CountsTurnedAway` · `Dinner_Done_ReleasesSeats` · (화면) `Occasions_Quote_MatchesAcceptedCommand` · `Occasions_DailyLimitQuery_MatchesCheck` · `Occasions_CheckOpen_PersonlessStepsInCheckOrder` · `LordStripModel_*` 6개 · `DinnerPickerModel_*` 10개 · `WhySentence_OccasionScene_SituationByKind` · `WhyContext_DinnerGuest_ReadsOccasionKind` · `ResidentInfo_EventMoodFactor_NameFromStringKey` · `HudLordValidator_UnknownOccasion_Error` · `Validator_HostileLabelUnknown_Error` · `LordViewStrings_RequiredKeys_Present` |
| 1c | 봇 `lever_all` + 지표(24.15 가운데 자리·짬·친구 없음·기본 봇 비교, `DinnersToFriend`·`TableTalkByKind`·`HostileDinnerSplit`·`CanteenGrowDay`) | `Bots`, `HeadlessRun`, `RunMetrics`. 명세 08 8.9 | 헤드리스 4시드 × 7일 `lever_all`: 식탁이 날마다 열린다(짬은 식탁 값만큼). 결정(PM 2026-12-05, 사용자 승인 전): "하루 짬 2"는 부름(단계 3)이 생긴 뒤의 값이다. 지금 열 수 있는 자리는 식탁뿐이라 하루 짬 1이다. 20시드 × 20일 `lever_all`: 24.15 "식탁이 친구를 만든다"·"앙숙 식탁은 한쪽으로 쏠리지 않는다". `lever_all`과 `basic`의 `CanteenGrowDay`를 견준다(24.5 맞교환). 20시드 × 30일 `basic`: 24.15 "기본 봇이 나빠지지 않는다". **구현 2026-12-05**: 봇 `LeverAllBot`(06:01부터, 손님이 모자라면 그날 차릴 수 있는 동안 매 정시 :01에 다시, 술 갈래는 `Check`가 받을 때만)과 읽기 전용 지표 `LeverMetrics`(칸 이름과 세는 법은 08 8.9). 지금은 식탁뿐이라 하루 짬 1이다. 진단 칸을 더 넣었다: 접힘 까닭, 빠지거나 못 온 손님의 까닭, 자리 사건 ID별 수, 식탁의 대화를 사이 나쁜 쌍과 나눈 수, 자리를 뜬 손님이 하던 행동. 시험 13개(`LeverAllBotTests`), 빠른 고리 1136/1140(실패 0, 건너뜀 4, 골든 3건 통과). 헤드리스 4시드 × 7일 `basic`은 `runs.csv`의 있던 칸과 해시가 단계 전(`7d4e4fe`)과 같다. 잰 값(2026-12-05, 빠른 고리, 같은 시드 짝): 4시드 × 7일 `lever_all`은 날마다 보냈고(7/7, 모두 받음) 차려짐 4.75·접힘 2.25(기다림 한도 1, 최소 인원 미만 0.25, 경보 1). 20시드 × 20일 `demo`: 보냄 19.6·차려짐 15.65·접힘 3.95(경보 2, 기다림 한도 1.45, 최소 인원 미만 0.5)/런, 빠진 손님의 까닭은 자리 행동을 시작하지 못함 107·성 밖 일 82·가는 길에 끊김 61(런 합). `DinnersToFriend`는 닿은 쌍 20개의 중앙값 2.5지만 낯선 쌍 159개 가운데 139개가 닿지 못했다. `HostileDinnerSplit` 오름 4·내림 8·그대로 2(앙숙 식탁 14개, 표본이 모자라다). 자리를 뜬 손님 8.7/런은 주먹다짐이 아니라(악화 0) 자리 행동이 다른 행동으로 바뀐 것이다: 쉬기(`L5_Rest`) 74·곱씹기 장면(`S13_SceneBrood`) 50·나르기 14(런 합 174). 식탁의 대화에서 언쟁(`argue`) 596·모욕(`insult`) 83이 났고 그 가운데 사이 나쁜 쌍의 것은 5·6뿐이다(언쟁 조건 `valueGap`, 모욕 조건 `sharp_tongue`). 10일째 친구 없음 `basic` 38%·`lever_all` 43%(짝 차 +3.8%p). 평균 스트레스 13.5 → 11.9, 사망 1.25 → 1.45, 함락 2 → 1, `meals_starve` 0.8 → 0.35. 식당은 두 봇 모두 커지지 않았다. 20시드 × 30일 `first_winter`: `basic` 함락 7·사망 2.0, `lever_all` 함락 6·사망 2.35, 10일째 친구 없음 43% 대 44%, `DinnersToFriend` 닿은 25·못 닿은 150(중앙값 2), 앙숙 식탁 19개 오름 6·내림 12·그대로 1. 판정: "식탁이 친구를 만든다"는 닿은 쌍만 보면 3 아래, 닿지 못한 쌍이 대부분이라 미달. "앙숙 식탁은 한쪽으로 쏠리지 않는다"는 둘 다 15% 이상이지만 표본이 모자라다. "손잡이가 결과를 바꾼다"(친구 없음 짝 평균 5%p) 미달. 지배 전략은 아니다(친구·사망은 `basic`이 낫다). 미룬 것: 부름(단계 3)의 차례, `lever_notice`(단계 4) | `LeverAllBot_SpendsAttentionEveryDay` · `LeverAllBot_RotatesGuestsById` · `LeverAllBot_UsesNoRng` · `Metrics_DinnersToFriend_CountsSharedDinners` · `Metrics_TableTalkByKind_CountsOnlyOccasionTalk` |
| 2a | 자리 사건 엔진: `onOccasion` 트리거, 배역 `from`, `replacesBase`, 효과 `leaveOccasion`, 어휘 `attended`·`othersAttended`·`daysSinceBetween`·`occasion.*`·`.recognition` + 식탁 사건 첫 묶음 넷(24.5 ★표, 엑셀 먼저, "나는 불리지 않는다" 포함) + 식탁의 술 갈래. **앞서야 할 것**: "스토리렛 장부를 `World`로" PR(방향서 3.4) | `StoryletSystem`, `OccasionStorylets`(새), `OccasionProgress`, `StoryletContext`·`DslVocabulary`·`DslEffects`·`DslEffectCheck`·`StoryletLint`, `Validator`, `Occasions`, `traits.json` `recognition`, `memories.json` `Overlooked`, `storylets/occasions.json`, `occasions.json` `drink`, `strings/ko/occasion_events.json`, `balance.json` `bubbles.facts`, 사건 엑셀·`build_event_dictionary.py`, 명세 03 3.12·05 5.7·08 8.5·13.9·17.4·17.5·17.6 | 화면: 없음(Sim만). 테스트에서 자리 사건의 피드 문장·원인 사실을 본다. 헤드리스 4시드 × 7일 `basic`: 결과가 단계 전과 같다(기본 봇은 식탁을 열지 않는다). **구현 2026-12-05**: 자리 하나마다 9단계에서 `OccasionStorylets.Process` 한 번(24.4): 후보 고르기(종류·갈래 → 날짜·튜토리얼·once·전체 쿨다운 → 배역 되짚기, 무작위 없음) → 후보가 있을 때만 Events 스트림 한 번으로 가중치 고르기 → 바탕 효과(`replacesBase`면 건너뜀) → 발생. 배역 후보는 priority 내림차순, 같으면 CharacterId 순. `perRole` 쿨다운은 그 배역 후보에서 뺀다. 술 갈래: `HoldOccasion`의 `option: "drink"`, 시장 술이 모자라면 `err.no_drink`, 은화 판정은 식량·술 구매를 합친다, 접으면 술도 돌려준다. 사건 넷(`dinner_overlooked`·`dinner_overturned_table`·`dinner_drink_peace`·`dinner_drink_sharp_words`)과 기억 `Overlooked`, 문자열·말풍선 아이콘. 고리 검사(`build_event_dictionary.py --check`) 새 문제 0, 기준 줄 둘을 더했다(`dinner_overlooked`의 뒤, `memory.Overlooked` 열쇠: 2b의 `dinner_first_call`이 읽는다). 시험 35개 통과(`LordOccasionStoryletTests` 33, `StoryletPlausibilityTests` 2). 빠른 고리 1123/1127(실패 0, 건너뜀 4, 골든 3건 통과 = 해시 그대로). 둘 다 2026-12-05, 이 브랜치에서 잰 값. 헤드리스 4시드 × 7일 `basic`(2026-12-05에 잰 값): `runs.csv`·`summary.md`가 해시까지 단계 전(3fa17b1)과 같다. 실제 데이터 표본(2026-12-05, `first_winter`, 진단 시험): 술 식탁에서 `dinner_drink_peace`, 셋째 식탁에서 `dinner_overlooked`가 원인과 함께 났다. 앙숙 식탁은 한쪽이 성 밖 일에서 오지 못해 접혀 엎어진 식탁 표본은 시험으로만 봤다. 미룬 것: 화면 캡처 둘(View 작업), `lever_all` 20시드 × 20일의 가짓수·반복률, 사람 시험, 남은 사건 열(2b) | `OccasionStorylet_BindsOnlyParticipants` · `OccasionStorylet_FromAll_BindsNonParticipant` · `OccasionStorylet_Bind_BacktracksToFindPair` · `OccasionStorylet_Bind_UsesNoRng` · `OccasionStorylet_Cooldown_PerRoleHolds` · `OccasionStorylet_NoMatch_BaseEffectsOnly` · `OccasionStorylet_ReplacesBase_SkipsBaseEffects` · `OccasionStorylet_Cause_PointsToHeldFact` · `OccasionStorylet_SameSeed_SameEvent` · `OccasionStorylet_DifferentTraits_DifferentEvents` · `OccasionStorylet_OptionMismatch_NotCandidate` · `OccasionStorylet_LeaveOccasion_GuestLeavesTable` · `OccasionStorylet_NotInvited_RecognitionSeeker` · `Dsl_Attended_CountsCurrentOccasion` · `Dsl_OthersAttended_CountsRecentOccasions` · `Dsl_Recognition_SumsTraitField` · `Dsl_DaysSinceBetween_FindsPairFact` · `Dsl_DaysSinceBetween_NoFact_Returns9999` · `Dinner_Drink_NoTavern_RejectsNoDrink` · `Dinner_Drink_Accepted_PaysDrink` · `Dinner_Drink_Cancelled_RefundsDrink` · `Validator_OnOccasionUnknownKind_Error` · `Validator_LeaveOccasionOutsideOccasion_Error` · `Validator_OnOccasionWithScene_Error` · `Validator_OccasionPathOutsideOccasion_Error` · `Validator_AttendedArgs_UnknownOptionOrNonPositiveDays_Error` · `Dinner_Drink_SilverExactlyEnough_Accepts` · `Dinner_Drink_SilverOneShort_RejectsNoSilver` · `Dinner_Drink_PartlyInStockpile_BuysOnlyTheRest` · `Dinner_Drink_FoodAndDrinkBought_FactOrderAndSpentSum` · `Occasions_Quote_DrinkOption_Fields` · `OccasionStorylet_TwoHeldSameTick_ProcessedInOccasionIdOrder` · `OccasionStorylet_HeldFactMissing_BaseOnlyNoDraw` · `OccasionStorylets_RealData_LintCleanWithStringsAndBubbles` · `StoryletLint_OnOccasion_PassesN1AndCountsRecognitionForP1` |
| 2b | 식탁 사건 나머지 열(24.5 표의 ★ 아닌 줄): 엑셀 먼저, 데이터만(`storylets/occasions.json`·문자열·말풍선). 2a의 어휘로 모두 쓸 수 있다(`daysSince`·`label`·`occasion.size`·`memory`). 결정(PM 2026-12-05, 사용자 승인 전) | `storylets/occasions.json`, `strings/ko/occasion_events.json`, `balance.json` `bubbles.facts`, 사건 엑셀 | 화면: 같은 식탁에 앙숙 둘을 앉히면 엎어진 식탁(`dinner_overturned_table`)·술 오른 말(`dinner_drink_sharp_words`) 같은 첫 묶음 사건이 말풍선으로 보인다(캡처 둘). 헤드리스 20시드 × 20일 `lever_all`: 자리 사건 가짓수와 반복률(24.15). 사람 시험: 식탁만으로 하루를 해 보고 기록을 남긴다(방향서 5절의 기록 항목) | 실제 데이터 고리 검사·린트 시험(2a의 것을 그대로), 사건마다 성격 갈래 시험 하나 이상 |
| 3 | **시작할 때**: 성에서 주민이 서는 곳이 화면에 보이는지 확인한다. 보이지 않으면 성 앞 칸에서 차린다(24.6). 부름: `listen`(근심 고르기, `ConcernHeard`, 근심 요인 `concern`·`listen.factorWeight`) → `reward`·`reward_generous`·`reprimand`(인용 사실, `citeGroup`, 은화, `victim`), 되풀이 효과, 부를 수 있는 칸, 효과 `revealConcerns`·`addMotive`, 기억 넷 + 부름 사건 첫 묶음(엑셀 먼저): 상→맞수의 시샘(`from: all`), 꾸짖음→특성 필드별 셋(고침·앙금·움츠러듦), 듣기→말수 적음·낮은 충성 | `occasions.json`(부름), `actions.json` `S19_SceneAudience`, `memories.json`, `moodFactors.json`(`concern`), `MoodFactorDef`, `balance.json` `listen.factorWeight`, `storylets/occasions.json`, 사건 엑셀, `DslEffects`, `Occasions`, 알려진 `SubType` 상수 표, 명세 03 3.9·04 4.15·05 5.0·07 7.8·13.10·13.11 | 화면: 주민 카드 [부르기]로 부르면 그 주민이 성으로 걷고, 근심 두 줄이 출처와 함께 피드에 뜬다(캡처). 공적이 없는 주민의 [상] 갈래가 까닭과 함께 잠겨 있다. 헤드리스: 은화 흐름 보존 위반 0, `MeritOpenResidents`(24.15) | `Audience_Accepted_GuestWalksToKeep` · `Audience_OutsideSlots_RejectsTime` · `Audience_Listen_RecordsConcernsWithSourceCause` · `Audience_Listen_ConcernFactor_CausedOnlyByHeldFact` · `Audience_Listen_ConcernFactor_UsesWhyText` · `Audience_Listen_FactorWithoutConcernFlag_NotCandidate` · `Audience_Listen_LowLoyaltyEvent_ReplacesBase` · `Audience_RewardWithoutMerit_RejectsNoCite` · `Audience_Reward_CitesHelpInteraction` · `Audience_Reward_MovesSilverTreasuryToWallet` · `Audience_RewardSilverFlow_Conserved` · `Audience_CiteAlreadyUsedInGroup_RejectsNoCite` · `Audience_Reprimand_VictimGetsSidedMemory` · `Audience_Reprimand_DifferentTraits_DifferentEvents` · `Audience_Reward_RivalEnvies` · `Audience_RepeatWithinWindow_UsesRepeatEffects` · `Audience_Timeout_CancelsAndRefunds` · `Validator_CiteKindUnknownSubType_Error` |
| 4 | 징후: 스토리렛 `notice` 필드 다섯(`kind`·`openDays`·`closeWhen`·`deadline`·`maxOpen`), `Notices.Open`(캐시), 정시 판정(확률 없음, 하루 상한, 같은 종류 상한), 닫힘과 `NoticeClosed`, 중요도 하한, `levers.json`(`personMatch`·`pick`·`leadMinutes`), 명령 사실의 징후 원인, 위기 징후 묶음·일상 징후 첫 묶음·첫 런 안내(엑셀 먼저), 어휘 다섯(24.8, `daysSinceBetween`은 단계 2a에서 만들었다), 봇 `lever_notice`. `StoryletSystem.Hourly`에서 징후 후보를 확률 굴림 밖으로 뺀다 | `StoryletSystem`, `DslVocabulary`, `World.CommandFact`, `ILeverCommand`(해당 Command 클래스), `levers.json`, `storylets/notices.json`, `HeadlessRun`, 명세 05 5.7·07 7.13·12 12.5·12.7·17.2·17.6 | 화면: 중상자가 생기면 판에 위기 징후가 뜨고 [할 수 있는 일]에 지금 쓸 수 있는 손잡이만 보이며 늦는 손잡이는 회색이다(캡처). 일상 징후 하나의 캡처. 헤드리스 20시드 × 20일: `basic`·`lever_all`·`lever_notice` 견주기, `NoticesPerDay`·`NoticeZeroDays`, 징후를 보고 쓴 비율, `CrisisSaved`(데모 시드에서 위독 → 손잡이 → 생존이 한 번이라도 되는지) | `Notice_Board_CapsAtBoardMaxSorted` · `Notice_AfterOpenDays_Closes` · `Notice_ConditionResolved_ClosesWithFact` · `Notice_SubjectDies_Closes` · `Notice_TwoSevereSameBattle_BothOpen` · `Notice_NotRolledByStoryteller_FiresWhenEligible` · `Notice_DailyCap_Holds` · `Notice_MaxOpenReached_NotRaised` · `Notice_NoMaxOpen_Unlimited` · `Notice_Fact_IsPermanent` · `Notice_LeverPulledWhileOpen_CommandFactCitesNotice` · `Notice_LeverPulledAfterClose_NoCite` · `Notice_Levers_OnlyAvailableListed` · `Notice_LeverSlowerThanDeadline_MarkedLate` · `Notice_AssignHealer_PicksBestSkill` · `CrisisNotice_SevereInjury_LinksHerbSearchOrHealer` · `DailyNotice_Friendless_FiresAndLinksDinner` · `TutorialNotice_TutorialOn_FirstDayPointsAudience` · `NoticeBot_PullsFirstAvailableLever` · `Validator_NoticeLowImportance_Error` |
| 5 | 약속 장부: `promise` 갈래, `promises.json` 다섯 종류(`stock_drink`는 뺐다), 공통 규칙(근거 `grounds`, 이미 지켜진 약속 거절, 건 뒤의 원인), 정시 판정, 지킴·어김·사라짐 사실, 덜 먹히는 약속 | `promises.json`, `Sim/Lord/Promises`, `StateHasher`(1a의 머리줄을 채운다), `DslVocabulary`(`lord.promises*`), 명세 08 8.5·8.6 | 화면: 띠에 약속과 남은 날 막대(임시 표시 가능). 지키면 피드에 "약속을 지켰다"와 [왜?]가 완공 사실까지 닿는다(캡처). 헤드리스: 약속 건·지킨·어긴 수 | 종류마다 `Promise_{종류}_KeptWhenJudgeTrue` 하나(다섯) · 종류마다 `Promise_{종류}_NoGrounds_RejectsUnavailable` 하나(다섯) · `Promise_BuildFacility_RequestedJobWorkplace_IsGrounds` · `Promise_SeparateFrom_HostileLabel_IsGrounds` · `Promise_StockFood_AlreadyStocked_RejectsUnavailable` · `Promise_JudgeTrueWithoutNewFact_NotKept` · `Promise_Deadline_RecordsBroken` · `Promise_KeptAndDueSameHour_KeptFirst` · `Promise_HolderDeserts_Void` · `Promise_AtMaxOpen_RejectsNoPromiseSlot` · `Promise_NotAvailable_RejectsPromiseUnavailable` · `Promise_AfterDistrustAfterBroken_UsesDistrustedEffects` · `Promise_SaveLoad_SameHash` |
| 6 | 되짚기: `Recall.For`(재료 ②는 상실 틱 이전의 기여, 재료 ③은 닫힌 때·명령 없음·닿을 수 있던 손잡이), `levers.json` `losses`·`links`, [왜?]와 함락 화면 연결 | `Sim/Lord/Recall`, View [왜?] 패널·연대기 함락 쪽, 명세 07 7.10·12.10·22.10 | 화면: 죽음의 [왜?]에 되짚기 줄이 많아야 셋, 함락 화면에도 보인다(캡처). 헤드리스: `RecallCoverage`(24.15) | `Recall_Death_AtMostMaxLines` · `Recall_OnlyFromChainLedgerOrPassedNotices` · `Recall_Breakdown_UsesLedgerBeforeLoss` · `Recall_NoticeCitedByLever_NotUsed` · `Recall_OtherCommandOnSubject_NoticeNotUsed` · `Recall_LateLever_NotSuggested` · `Recall_NoLeverLink_NoLine` · `Recall_SameLever_OneLine` · `Recall_FriendlessNoticePassed_SuggestsDinner` · `Recall_Call_DoesNotChangeStateHash` |
| 7 | 화면: 성주의 하루 띠(요소가 처음 쓰일 때 드러남), 식탁·부름 고르기, 미리보기(사실/예상), 징후판 다듬기, 품질 잣대 | View(`GameHud` 계열 새 패널), `view3d.json`, 문자열, 명세 07 새 절 | 화면: 띠·고르기·미리보기·징후판의 1080p 기준 캡처. 사람이 마우스로 20일을 해 보고 하루 끼어듦이 24.15 기준(하루 3~6번) 안인지 센다. View 읽기 전용(변경은 Command로만) | `LordStripModel_ShowsAttentionOccasionsPromises` · `LordStripModel_RevealsOnFirstUse` · `DinnerPickerModel_ShowsRelationLabelsAsFacts` · `OccasionPreviewModel_SeparatesFactsAndExpectations` · `NoticeBoardModel_HarshDifficulty_Hidden`(정보 난이도 값이 런 설정에 생긴 뒤) · `ResidentCardModel_Summon_EnqueuesHoldOccasionOnly` |
| 8 | (되면) 둘러보기: 참석자 = 그 공간의 사람, 막힌 곳 문장(`BlockageSeen`), 시설 상태 조건(병문안), 위기 징후에 병문안 잇기. **시작 조건**: 단계 1~7이 머지됐고, 13.5 생산의 막힌 곳(재료 없음·도구 없음)을 지금 상태에서 판정할 수 있다 | `occasions.json`(둘러보기), `Occasions`, 막힌 곳 판정, 공간 판정 공개 함수, `levers.json`, 명세 24.10 보완·05 5.0 | 화면: 시설 카드 [둘러보기]로 깃발이 서고 막힌 곳 한 줄이 뜬다. 진료소에 중상자가 있으면 병문안 사건(캡처). 헤드리스: 둘러보기 횟수 | `Inspection_Participants_ArePeopleInFacilitySpace` · `Inspection_NoFacility_RejectsNoFacility` · `Inspection_Blockage_CitesSourceFact` · `Inspection_InfirmaryWithPatient_VisitEvent` |
| 9 | (되면) 큰 식탁 `feast`(24.5): 손님 5~8명, 짬 2, 식당의 `table` 전부 막기, 식량은 손님 수대로. **시작 조건**: 단계 2가 머지됐고 사람 시험 기록을 보고 PM이 세부(가구 전부의 데이터 표현, 대화 간격, 바탕 효과)를 정했다. 결정(PM 2026-12-05, 사용자 승인 전) | `occasions.json`(`feast`), `Occasions`, `Seats`, 문자열, 명세 24.5 보완·05 5.0 | 화면: 큰 식탁을 열면 그 저녁 식당의 식탁이 모두 손님으로 찬다(캡처). 헤드리스: 큰 식탁이 막은 자리의 `turnedAway`, `CanteenGrowDay` | `Feast_BlocksAllCanteenTables` · `Feast_AttentionShort_RejectsNoAttention` · `Feast_OtherResidentsTurnedAway` · `Feast_GuestPairsTalk` |
