# 24. 성주의 손잡이 (초안)

> 상태: 초안 2026-12-05 · 규칙 확정 전. 원안은 PM 설계 결정 2판(2026-12-05)이고, 방향은 `docs/design/v2-direction.md` 3.1이다.
> - 이 장의 모든 규칙과 수치는 사용자 승인 전이다(11 Q81). 원안에서 온 규칙은 따로 표시하지 않는다. **초안이 원안의 빈칸을 채운 곳**에는 `결정(PM 2026-12-05, 사용자 승인 전)`을 붙인다. 표에서는 "근거" 열에 적는다.
> - 수치는 24.11의 표에만 둔다. 본문은 필드 이름으로 가리킨다.
> - 닿는 장: 02 2.4, 04 4.6·4.15, 05 5.0·5.4·5.7, 07 7.5·7.8·7.11·7.13, 08 8.4·8.5·8.8·8.9, 12 12.3·12.7, 13.10, 17.5·17.6. 고칠 곳은 24.16에 모았다. 실제로 고치는 것은 각 단계의 PR이다.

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
2. **관계에 직접 명령하지 않는다**(05 5.0). "화해해라", "친해져라" 같은 자리·갈래는 없다. 식탁은 같은 일터·옆 침상·훈련 짝과 같은 종류의 조건이다.
3. **근거 없는 일은 없다**(17.2). 상과 꾸짖음은 인용할 사실이 있어야 한다. 징후는 상황과 근거만 말한다. 되짚기는 지어내지 않는다.
4. **코드는 작고 내용은 데이터다.** 자리·갈래·약속·징후의 종류는 JSON이다. 코드는 종류 ID·특성 ID·직무 ID로 분기하지 않는다. 성격으로 갈리는 반응은 자리 사건(스토리렛)의 조건으로 쓴다.
5. **공용 뼈대에는 덧붙이기만 한다**(11 Q73). Command는 하나(`HoldOccasion`)를 7.11 표 끝에 더한다. 틱 순서에 새 단계를 넣지 않는다. Rng는 있는 스트림만 쓴다. 닿는 곳은 24.14에 모았다.
6. **전투에 닿지 않는다.** 전투 단계의 자리는 없다. 전투 명령·전투 능력·06·14 본문은 고치지 않는다.

## 24.3 짬

| 항목 | 규칙 | 근거 |
|------|------|------|
| 뜻 | 성주의 세 번째 자원(은·일손·짬). 코드 이름 `Attention`, 화면 이름 "짬" | 원안 |
| 상태 | `World.Lord.Attention`(정수). 시작값 `lord.attentionStart` | 원안 |
| 차기 | 매일 `lord.attentionHour`(06:00)에 `lord.attentionPerDay`만큼 찬다. 02 2.4의 06:00 처리(시설 열림 판정, 23.5) 뒤에 붙인다. 틱 순서에 새 단계를 넣지 않는다 | 원안 |
| 상한 | `lord.attentionMax`. 넘는 몫은 버린다. 돌려받은 짬(24.4 접기)도 상한에서 자른다 | 원안 / 돌려받기 자르기는 결정(PM 2026-12-05, 사용자 승인 전) |
| 쓰기 | 자리를 열 때 자리 종류의 `attention`만큼 준다(24.4) | 원안 |
| 벌 | 쓰지 않아도 벌이 없다. 며칠 모았다가 한꺼번에 쓸 수 있다 | 원안 |
| 사실 | 짬에는 장부가 없다(12.6 장부 목록에 넣지 않는다). 쓴 양은 `HoldOccasion` 명령 사실의 문구 인자에 담는다("짬 −1"). 차기는 사실을 남기지 않는다. 돌려받기는 `OccasionCancelled` 사실의 문구 인자에 담는다 | 결정(PM 2026-12-05, 사용자 승인 전) |

- 짬이 장부를 갖지 않는 까닭: 짬을 바꾸는 것은 성주의 명령과 시계뿐이다. [왜?]가 따라갈 원인이 명령 사실 하나로 이미 보인다.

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

- 원안의 인자 넷(`kind`·`participants`·`facility`·`option`)에 셋을 더했다. 부름의 상·꾸짖음·약속이 무엇을 가리키는지 입력 기록에 남아야 재현된다(08 8.8).
- 가능한 상태: `Life`.

### 거절 (판정 순서)

| 순서 | 조건 | 거절 키 | 근거 |
|------|------|---------|------|
| 1 | 생활 단계가 아니다 | `err.wrong_phase` (있음) | 원안 |
| 2 | 없는 자리 종류 | `err.unknown_occasion` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 3 | 없는 갈래, 또는 그 종류에 갈래가 필요한데 없다 | `err.unknown_option` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 4 | 인원이 `participants` 범위 밖이거나 같은 사람이 두 번 들었다 | `err.occasion_size` | 원안 |
| 5 | 그 사람이 올 수 없다(아래) | `err.occasion_unavailable` | 원안 |
| 6 | 같은 사람이 그 종류의 자리에 오늘 `dailyPerPerson`번 이상 들었다(열린 자리 포함) | `err.occasion_daily_limit` | 원안 |
| 7 | 짬이 모자란다 | `err.no_attention` | 원안 |
| 8 | 비용이 모자란다: 식량 `err.no_food`, 은화 `err.no_silver`(있음), 술 재고 `err.no_stock`(있음) | 각 키 | 원안 |
| 9 | 장소를 쓸 수 없다(공사·옮기는 중·파손, 식탁의 자리가 맵에 없다) | `err.occasion_place` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 10 | 갈래의 인용 사실이 없거나 맞지 않다 | `err.no_cite` | 원안 |
| 11 | 약속: 상한에 닿았다 `err.no_promise_slot` / 지금 걸 수 없다 `err.promise_unavailable` | 각 키 | 원안 |
| 12 | 둘러보기: 대상 시설이 지어지지 않았다 | `err.no_facility` | 결정(PM 2026-12-05, 사용자 승인 전) |

**올 수 없는 사람**(5번): 상태가 `Active`가 아니다(`Away`·사망·탈영 등) · 부상이 `Severe`·`Dying`이다(누워 있다) · 성 밖 근무 중이다(`OutdoorGathering`·`TimberSearch`·`TerrainWork`의 담당) · 지금 행동이 `breakdown` 범주다(붕괴 중) · 아직 끝나지 않은 다른 자리에 잡혀 있다.

- 판정은 `Occasions.Check(world, command)`(순수 함수)에 둔다. 화면의 미리보기와 봇이 같은 함수를 쓴다(23장의 `FacilityOrders.Check`와 같은 방식).

### 자리의 진행

자리마다 런 안 순번 `OccasionId`를 준다. 상태는 아래 넷이다. 결정(PM 2026-12-05, 사용자 승인 전).

| 상태 | 들어가는 때 | 하는 일 |
|------|-------------|---------|
| `Booked` (잡힘) | Command 수락 | 짬과 비용을 낸다. 손님 명단이 "성주의 하루" 띠에 걸린다 |
| `Gathering` (모이는 중) | 종류의 `gather.when`: `now`면 바로, `hour`면 `gather.hour` | 참석자마다 `gather.action`(장면 행동, 04 S 표)을 시작한다. 바쁜 사람(`BusyUntilTick`)은 매 틱 다시 시도한다 |
| `Held` (차려짐) | 모든 참석자가 장소에서 그 행동을 시작했다 | 사실 `OccasionHeld`. 바탕 효과와 자리 사건(아래) |
| `Done` (끝) | `gather.durationMinutes`가 지났다 | 식탁의 자리 예약을 푼다 |

- **모이는 동안 빠지는 사람**: 올 수 없게 된 참석자(위 5번 조건)는 명단에서 빠진다. 남은 인원이 최소 인원보다 적으면 자리를 접는다.
- **기다림 한도**: `gather.timeoutMinutes` 안에 다 모이지 못하면, 모인 사람이 최소 인원 이상이면 그대로 차린다. 아니면 접는다.
- **접기**: `Booked`·`Gathering` 자리를 접으면 짬과 식량을 돌려주고 사실 `OccasionCancelled`를 남긴다. 장면 행동 중인 참석자는 그 행동을 끝낸다. 열 때 산 술은 창고에 남는다(은화로 돌려주지 않는다). 결정(PM 2026-12-05, 사용자 승인 전).
- **웨이브 경보**: 런 단계가 `WaveAlert`로 바뀌면 `Booked`·`Gathering` 자리를 모두 접는다(원안). `Held`는 효과가 이미 적용됐으므로 그대로 둔다. 전투 단계의 자리는 없다.
- 자리는 `OccasionId` 순으로 처리한다.

### 바탕 효과와 자리 사건

- 자리 종류와 갈래마다 **바탕 효과**(`baseEffects`, 05 5.7 효과식)를 둔다. 자리 사건이 하나도 맞지 않아도 빈손이 아니다.
- 바탕 효과의 배역 이름: `guest`(참석자. 여럿이면 `CharacterId` 순으로 한 사람씩 적용), `victim`(꾸짖음의 인용 사실에서 참석자를 뺀 관련자, 24.6). 효과의 출처 ID는 `occasion.{kind}`(갈래가 있으면 `occasion.{kind}.{option}`)다. 결정(PM 2026-12-05, 사용자 승인 전).
- **자리 사건**: 트리거 `onOccasion`인 스토리렛(05 5.7에 더한다). 자리 사실이 계기이고 참석자가 배역이다. 성격·관계·기억·동기·그날의 상태가 조건이다.
- 자리 하나에 자리 사건은 많아야 하나다. 후보(종류·갈래가 맞고, 모든 배역이 묶이고, 조건이 참인 것) 가운데 `weight`로 하나를 고른다(`Events` 스트림). 결정(PM 2026-12-05, 사용자 승인 전).
- 적용 순서: 자리 사건 고르기 → 바탕 효과 → 자리 사건 효과. 자리 사건이 `replacesBase: true`이면 바탕 효과를 건너뛴다(말수가 적은 사람이 근심을 하나만 말하는 갈래 같은 것). 결정(PM 2026-12-05, 사용자 승인 전).
- 이 처리는 틱 9단계(`onFact` 처리)에서 `OccasionHeld` 사실을 받아 한다. 사실은 4단계 끝에 기록되므로 같은 틱에 처리된다.

### 대가 (맞교환)

| 손잡이 | 드는 것 |
|--------|---------|
| 모든 자리 | 짬 |
| 식탁 | 손님 수만큼 식량(+고르면 술). 손님의 저녁 시간. 저녁 식사 때 식당 식탁 하나를 막는다(24.5) |
| 부름 | 그 사람의 일 시간(걸어가는 시간 + 자리 시간) |
| 상 | 은화. 맞수가 시샘한다(자리 사건) |
| 꾸짖음 | 성격에 따라 고치기도 하고 앙금이 되기도 한다(자리 사건) |
| 같은 사람만 되풀이 | 인정을 바라는 다른 주민에게 "나는 불리지 않는다"가 쌓인다(아래) |

- **"나는 불리지 않는다"**: 스토리렛 조건으로 쓴다. 조건 어휘 `attended(a, '종류', 일수)`·`othersAttended(a, '종류', 일수)`와 특성 정의 필드 `recognition`(경로 `self.recognition` = 가진 특성의 `recognition` 합)을 더한다(24.11). 특성 ID로 분기하지 않는다.
- **부름에 응하지 않는 주민**(근거 있는 거부, 04 4.9와 같은 뿌리)은 뒤 단계다.

## 24.5 식탁 (`dinner`)

주민 2~4명을 저녁 식사 때 성주의 식탁에 부른다. 무슨 일이 날지는 그들이 정한다.

| 항목 | 규칙 | 근거 |
|------|------|------|
| 장소 | **식당(`canteen`)의 첫 `table` 가구**(맵 가구 순서로 가장 앞)를 성주의 식탁으로 쓴다. `table`의 자리는 넷이라 손님 상한과 맞는다. 성(`keep`)에는 식사 자리가 없다(가구는 `shelf`·`crate`·`war_table`이고 `war_table`은 자리가 없다) | 결정(PM 2026-12-05, 사용자 승인 전). 새 가구·시설 없이, 맵 뼈대에 닿지 않는 길 |
| 장소 데이터 | `gather.place`(시설 ID)와 `gather.furniture`(가구 종류). 코드는 그 시설의 그 종류 가운데 첫 가구를 고른다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 자리 예약 | `gather.hour` − `gather.reserveLeadMinutes`부터 그 가구의 자리를 손님 몫으로 막는다. 이미 앉은 사람은 내쫓지 않는다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 시각 | `gather.hour`(저녁 식사 칸 시작). 그 시각이 지난 뒤 열면 다음 날 저녁이다. 하루 상한은 차리는 날로 센다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 모이기 | 손님마다 장면 행동 `S18_SceneDine`(식당의 예약 자리에서 먹기, 활동 `Eating`, 배고픔을 채운다). 일하던 사람(요리사 등)은 일을 놓는다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 비용 | 식량 `cost.foodPerGuest` × 손님 수를 창고(`Stockpile.Food`)에서 연 순간 낸다 | 원안(값은 결정) |
| 술 (갈래 `drink`) | 손님 수 × `drinkPerGuest`. 창고에 술이 없으면 모자란 만큼 시장에서 금고로 산다(13.9 비축 구매와 같은 길, `StockpileBought` 사실). 창고와 시장을 합쳐도 모자라면 거절 | 원안(고를 수 있다) / 사는 길은 결정(PM 2026-12-05, 사용자 승인 전) |
| 바탕 효과 | "성주의 식탁에 불렸다" 기분 요인. 손님끼리 함께 먹는다: 05 5.4 "곁에 있기"가 그대로 돈다(같은 식당에서 먹기) | 원안 |
| 손님 쌍 상호작용 | 차려진 동안 손님 쌍은 정시 수동 상호작용 판정(05 5.4)에서 **같은 일터처럼** 묶인다. 확률에 `pairInteractionFactor`를 곱한다. 만남의 계기(12.7 D2)는 `OccasionHeld` 사실이다. 자리 시간(`gather.durationMinutes`)은 정시 판정에 한 번 이상 들도록 잡는다 | 원안(배수는 데이터) / 같은 일터처럼 묶기는 결정(PM 2026-12-05, 사용자 승인 전) |

- **손님 고르는 화면**은 고른 사람들 사이의 관계 라벨을 **사실로** 보인다("가론↔미라: 앙숙"). 예상(반응)은 사실과 나눠 보인다(07 7.5, 정보 난이도).
- **자리 사건의 예**(첫 묶음에서 쓴다. 이 장에는 틀만): 서먹한 침묵, 술김의 화해, 엎어진 식탁, 옛 이야기, 뜻밖의 고백. 조건은 손님 쌍의 관계·앙금·성격·그날의 상태, `occasion.drink`다. 사건을 실제로 더하는 단계는 엑셀(`docs/design/talehold-events.xlsx`)을 먼저 고친다(11 Q82의 답 전까지).
- **맞교환**: 저녁 식사 칸은 모두의 식사 시각이다. 식탁 하나를 막으면 식당에서 돌려보내지는 사람이 생길 수 있다(16.7 수요 성장의 `turnedAway`). 식당 Lv1은 식탁이 둘이다.

## 24.6 부름 (`audience`)

주민 1명을 성으로 부른다. 그 사람은 하던 일을 놓고 성으로 걷는다(장면 행동 `S19_SceneAudience`, 장소 `keep`. 성에는 자리 가구가 없으므로 맵 `workplaces.keep` 지점에 선다). 도착하면 차려진다.

부를 때 **갈래**를 고른다. 성주가 스스로 당기는 손잡이라서 "게임이 내민 선택지"가 아니다. 갈래도 데이터다. 잠긴 갈래는 잠긴 까닭을 보인다.

| 갈래 | 필요한 것 | 바탕 효과 | 성격으로 갈리는 것(자리 사건이 정한다) |
|------|-----------|-----------|----------------------------------------|
| **듣는다** `listen` | — | 그 사람의 가장 큰 근심 `listen.concerns`개가 **문장과 출처 사실**로 드러난다(아래). 기억 `LordListened`, 작은 기분 요인 | 말수가 적은 사람은 하나만 말한다. 충성이 낮으면 겉도는 말만 한다(`replacesBase` 자리 사건) |
| **상을 준다** `reward`·`reward_generous` | 인용할 **공적 사실** + 은화(갈래마다 `silver`, 단계 둘) | 은화가 금고에서 그 사람 지갑으로. 충성·기분이 오른다. 기억 `LordRewarded` | 맞수(앙금·경쟁 관계)는 시샘한다. 공정을 아끼는 사람은 공적이 클수록 좋게 본다(`occasion.silver`) |
| **꾸짖는다** `reprimand` | 인용할 **잘못 사실** | 충성·기분이 내린다. 기억 `LordReprimanded`. 그 잘못을 당한 사람(`victim`)에게 기억 `LordSidedWithMe` | 성실한 사람은 고친다(수치 동기). 자존심이 센 사람은 앙금을 품는다. 겁 많은 사람은 움츠러든다 |
| **약속한다** `promise` | 지금 걸 수 있는 약속(24.7) | 약속이 장부에 오른다. 기대(기분 요인) | 약속을 여러 번 어긴 성주의 약속은 덜 먹힌다(24.7) |

- **인용할 사실**(`cite`): 그 사람이 첫 관련 캐릭터인 사실 가운데, 갈래의 `citeKinds`(사실 `SubType` 목록)에 들고, `citeWindowDays` 안이며, 아직 같은 갈래로 인용되지 않은 것. 없으면 그 갈래는 잠겨 있다(17.2). 결정(PM 2026-12-05, 사용자 승인 전): "이미 인용된 사실은 다시 못 쓴다".
- **잘못을 당한 사람**(`victim`): 인용한 잘못 사실의 관련 캐릭터에서 참석자를 뺀 사람들. 없으면(태업처럼 대상이 없는 잘못) 그 효과는 건너뛴다.
- **되풀이**: 같은 사람에게 같은 갈래를 `repeatWindowDays` 안에 다시 하면 바탕 효과 대신 `repeatEffects`를 쓴다. 판정은 기록(`OccasionHeld` 사실)에서 한다. 결정(PM 2026-12-05, 사용자 승인 전).

### 듣는다: 근심 고르기

결정(PM 2026-12-05, 사용자 승인 전). 근심 후보와 점수:

| 후보 | 출처 사실 | 점수 |
|------|-----------|------|
| 스트레스를 올린 기여자 | 스트레스 장부 상위 기여자(+ 방향, 12.6 `TopContributors`) | 장부 무게(|delta| × 최신성) |
| 충성을 내린 기여자 | 충성 장부 상위 기여자(− 방향) | 장부 무게 |
| 동기(앙금·걱정·수치·슬픔) | 동기를 만든 사실(`CauseEntry`) | 강도 × `listen.motiveWeight` |
| 바라는 직무 | `JobRequested` 사실(`Character.RequestedJob`이 있을 때) | `listen.requestWeight` |

- 점수 내림차순, 같으면 사실 ID가 큰 것(최근)부터. 같은 출처 사실은 한 번만. 위에서 `listen.concerns`개.
- 근심마다 사실 `ConcernHeard`를 남긴다(24.12). 문장은 출처 사실의 문장을 인용한다. 효과식 함수 `revealConcerns(role, n)`이 이 일을 한다. 바탕 효과는 `revealConcerns(guest, listen.concerns)`이고, 성격 갈래의 자리 사건은 `n`을 바꿔 부른다.

### 인용 목록 (초기값)

| 갈래 | `citeKinds` | 근거 |
|------|-------------|------|
| 상 | `HeroicMoment` · `TreatedBy` · `B4_Rescue` · `HerbFound` · `TimberFound` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 꾸짖음 | `argue` · `insult` · `brawl` · `outburst` · `X3_Outburst` · `Shirked` | 결정(PM 2026-12-05, 사용자 승인 전) |

- 원안의 "훔침"은 지금 사실로 남지 않아 목록에서 뺐다. 훔침을 사실로 남기는 사건이 생기면 더한다.

## 24.7 약속

부름의 `promise` 갈래로 건다. **장부**(`World.Promises`, 저장·해시에 든다)에 오르고 기한이 진행 막대로 보인다. 플레이어가 스스로 만든 기한 있는 목표다.

### 장부 항목

`PromiseId`(런 안 순번) · 종류 · 받은 사람 · 인자(직무·시설·품목·다른 주민) · 건 틱 · 기한 틱 · 건 사실(그 부름의 `OccasionHeld`) · 상태(`Open`·`Kept`·`Broken`·`Void`).

### 판정

| 때 | 조건 | 결과 |
|----|------|------|
| 정시마다(틱 7단계) | `Open`이고 지킨 조건이 참 | `Kept`. 사실 `PromiseKept`, `onKept` 효과 |
| 정시마다 | `Open`이고 지금 ≥ 기한 | `Broken`. 사실 `PromiseBroken`, `onBroken` 효과 |
| 정시마다 | 받은 사람이 죽거나 떠났다(상태 `Dead`·`Deserted`·`Exiled`) | `Void`. 사실 `PromiseVoid`, 효과 없음 |

- 판정은 `PromiseId` 순. 지킨 조건과 기한을 같은 정시에 함께 만족하면 지킨 것이 먼저다. 결정(PM 2026-12-05, 사용자 승인 전).
- `Away`(성 밖)는 무효로 보지 않는다. 기한은 그대로 흐른다. 결정(PM 2026-12-05, 사용자 승인 전).
- **덜 먹히는 약속**: 이 런에서 어긴 약속 수가 `promises.distrustAfter` 이상이면 `onMade` 대신 `onMadeDistrusted`를 쓴다. 스토리렛 어휘 `lord.promisesKept`·`lord.promisesBroken`도 둔다.
- 한꺼번에 열린 약속 수의 상한은 `promises.maxOpen`이다.

### 1차 종류

원안의 후보를 코드에 있는 상태·사실로 판정할 수 있는지 확인했다(2026-12-05, `v2` `d7014ae`).

| 종류 ID | 걸 수 있는 조건(`available`) | 지킨 조건(`judge`) | 판정에 쓰는 상태 | 근거 |
|---------|-------------------------------|--------------------|------------------|------|
| `job_request` 바라는 일로 옮겨 준다 | `hasRequestedJob`: 그 사람의 `RequestedJob`이 있다. 건 때의 값을 인자로 적는다 | `jobIs`: 그 사람의 직무 = 인자 | `Character.RequestedJob`·`JobId` | 원안 |
| `pay_arrears` 밀린 급여를 준다 | `hasArrears`: 그 사람의 밀린 급여 기록(`WageArrears`)이 열려 있다 | `noArrears`: 그 기록이 닫혔다(`ArrearsPaid` 사실) | `EconomyState.Arrears` | 원안 |
| `build_facility` 그 시설을 짓는다 | `facilityBuildable`: 인자 `facility`가 열렸고(23.5) 레벨 0이다 | `facilityBuilt`: 레벨 ≥ 1(`FacilityBuilt`) | `Map.Facilities` | 원안 |
| `stock_food` 식량을 들여놓는다 | `always` | `stockAtLeast`: 창고의 `item` ≥ `amount` | `Stockpile.Count` | 원안 |
| `stock_drink` 술을 들여놓는다 | `always` | `stockAtLeast` | `Stockpile.Count` | 원안 |
| `separate_from` 그 사람과 다른 일터로 떼어 준다 | `sharesWorkplace`: `subject`와 직무의 일터(`jobs.json` `workplace`)가 같다 | `workplaceDiffers`: 일터가 다르다 | `JobId` → `workplace` | 원안 |

- **뺀 것**: "쉬게 해 준다". 쉬는 날을 주는 손잡이가 없다. 성주가 지킬 길이 직무를 없음으로 바꾸는 것뿐이고, 그것은 수입을 끊는다. 정책 "노동 시간"(13.9, 미구현)이 생기면 다시 본다. 결정(PM 2026-12-05, 사용자 승인 전).
- `available`·`judge`의 **판정 종류**는 코드가 안다(23.5 열림 조건 네 종류와 같은 방식). 무엇을 볼지는 데이터가 정한다. 종류 ID로 분기하지 않는다.

## 24.8 징후 (화면 이름: 눈에 띄는 일)

**징후**: 일이 터지기 전에 보이는 것(17.2 N5 "징후 먼저"). 사다리의 첫 단, 위기의 시작, 쌓이는 불만이 징후다.

### 길

- **스토리렛으로 쓴다.** 새 정의 파일 형식을 만들지 않는다. 스토리렛 정의에 필드 `notice`를 더한다.
- 지금 부관 쪽지(07 7.13)는 정의에 `speaker`가 있는 스토리렛의 사실을 View가 골라 띄운다. 효과도 사실 표시도 아니고 **정의의 필드**다. 징후도 같은 길로 간다: 정의에 `notice`가 있는 스토리렛의 사실이 징후다. 사실의 형식·`LogFlags`는 바꾸지 않는다. 결정(PM 2026-12-05, 사용자 승인 전): 원안이 열어 둔 둘(효과 더하기, 사실 표시) 대신 지금 구조에 맞는 셋째 길이다.
- 17.4의 설계 필드 `design.sign`(보이는 방식)과 이름이 겹치지 않게 `notice`라고 부른다.
- 생활 쪽 징후는 `storylets/notices.json`에 둔다. `storylets/tutorial.json`(캠페인 담당)은 고치지 않는다.
- 첫 런의 안내(새 손잡이를 처음 쓰는 법)도 생활 쪽 징후로 쓴다(`tutorial: true` + `notice`). 처음 20분의 순서는 방향서 5절(첫날 징후 하나 → 부름 → 식탁)을 따른다.

### 규칙

| 항목 | 규칙 | 근거 |
|------|------|------|
| 열림 | 징후 스토리렛이 발생한 순간부터 그 스토리렛의 `cooldownDays` 동안 열려 있다(다시 뜰 수 있게 되는 때와 같다) | 원안 |
| 일찍 닫힘 | 첫 관련 캐릭터(주어)가 `Active`가 아니게 되면 닫힌다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 판 | 열린 징후 가운데 많아야 `notices.boardMax`개. 정렬: 중요도 내림차순 → 닫히는 때가 가까운 순 → 사실 ID 오름차순 | 원안 / 마지막 동률 규칙은 결정 |
| 발생 | 징후 스토리렛(`notice`가 있는 `hourly`)은 **스토리텔러의 확률 굴림을 받지 않는다**. 정시마다 후보를 데이터 순서로 전부 보고, 쿨다운이 허락하는 것을 띄운다. 하루 상한 `notices.maxPerDay`. `onFact` 징후는 지금처럼 바로 난다 | 결정(PM 2026-12-05, 사용자 승인 전). 확률 0.06 아래서는 "징후 먼저"를 지킬 수 없다 |
| 문장 | **상황과 근거만** 말한다("미라와 가론이 사흘째 말을 섞지 않는다"). 무엇을 하라고 하지 않는다. 화자가 없다(11 Q80) | 원안 |
| 의무 | 따를 의무도, 보상도, 체크 표시도 없다(07 7.13). 일부 징후는 좋은 답이 없는 상황이다 | 원안 |
| 상태 | 열린 징후 목록은 **상태가 아니다.** 기록(사실)과 정의에서 그때그때 계산한다(`Notices.Open(world, data)`, 순수 함수) | 결정(PM 2026-12-05, 사용자 승인 전) |
| 정보 난이도 | 냉혹(06 6.5)이면 View가 징후판을 그리지 않는다. Sim은 난이도와 무관하게 같다(같은 시드·같은 입력이면 같은 해시, 06 6.5 단계 12) | 원안 |

### [할 수 있는 일]

- 플레이어가 징후를 펼치면 그 징후가 잇는 손잡이를 보인다. 잇는 표는 `levers.json`의 `links`다(징후 종류 → 손잡이 목록). **지금 쓸 수 있는 것만** 보인다: 손잡이마다 그 Command의 판정 함수(`Occasions.Check`·`FacilityOrders.Check`·`StockpileOrders.Check` 등)가 거절하지 않는 것.
- **징후를 보고 썼다**: 징후가 열려 있는 동안 그 징후가 잇는 손잡이의 Command가 수락되면, 그 명령 사실의 원인에 징후 사실을 `Trigger`로 붙인다(라벨 `cause.notice`). 맞는 징후가 여럿이면 사실 ID가 가장 큰 것 하나. 12.7 경로 A("원인 없음")의 예외로 더한다(결정 선택이 사건 사실을 `Trigger`로 붙이는 것과 같은 자리).
- **맞는다**의 뜻: 손잡이의 `command`가 명령 사실의 세부 종류와 같고, 손잡이에 적힌 인자(`occasion`·`option`·`job`·`facility`·`item`)가 Command의 인자와 같고, 그 Command가 사람을 가리키면 징후의 관련 캐릭터 가운데 하나가 그 사람이다. 사람을 가리키지 않는 Command(`OrderHerbSearch`·`OrderStockpile`)는 사람을 보지 않는다. 결정(PM 2026-12-05, 사용자 승인 전).
- 이 비교를 위해 해당 Command 클래스는 인자를 돌려주는 작은 인터페이스(`ILeverCommand`)를 갖는다. 비교는 데이터의 문자열과 하므로 ID 분기가 아니다.

### 위기 징후 묶음

죽음으로 가는 길마다 그 사이에 쓸 수 있는 손잡이가 하나는 화면에 보여야 한다. 아래 Command는 모두 7.11과 코드에 있다(2026-12-05 확인). 새 Command(치료 순서 등)는 이 장에 넣지 않는다.

| 위기 징후 | 계기 | 잇는 손잡이 | 근거 |
|-----------|------|-------------|------|
| 중상 | `onFact InjurySevere` | `OrderHerbSearch`(약초 탐색) · `AssignJob`(치유사 `healer`) · `OrderBuild`(의무실 `infirmary`) | 원안 / 의무실 짓기는 결정(PM 2026-12-05, 사용자 승인 전) |
| 위독 | `onFact InjuryDying` · `onFact WoundFestering` | 위와 같다 | 원안 |
| 굶주림 | `hourly`: 배고픔 위급 + 근거(`Broke`·`WageArrearsStarted`, 또는 창고·시장 식량이 하루치 미만) | `OrderStockpile`(식량) · `AssignJob`(농부 `farmer`) · `SetPolicy`(배급 `ration`) | 원안 |
| 체불 | `onFact WageArrearsStarted` | `HoldOccasion`(부름 `promise` · `pay_arrears`) · `AssignJob`(생업 직무) | 원안 |
| 탈영 조짐 | `onFact LoyaltyBelow20` | `HoldOccasion`(부름 `listen`) · `HoldOccasion`(식탁) | 원안 |

- 원안은 중상·위독에 비축 구매를 잇는다. 지금 치료에 닿는 품목이 없다(약초는 약초 탐색으로만 들어오고 `OrderStockpile` 품목이 아니다). 그래서 비축 구매는 굶주림에만 잇는다. 결정(PM 2026-12-05, 사용자 승인 전).
- 둘러보기(24.10)가 생기면 중상·위독에 "진료소 둘러보기(병문안)"를 더한다.

## 24.9 되짚기

큰 상실의 [왜?]에 "성주의 손이 닿을 수 있었던 곳"을 많아야 `recall.maxLines`줄 보인다. 함락 화면에도 붙는다.

| 항목 | 규칙 | 근거 |
|------|------|------|
| 큰 상실 | `levers.json` `losses`에 든 사실 `SubType`: `Death` · `DiedOfWounds` · `ScoutMissing` · `Deserted` · `X1_Binge` · `X2_Withdraw` · `X3_Outburst`(붕괴) | 원안(사실 종류에 데이터 표시) / 목록은 결정(PM 2026-12-05, 사용자 승인 전) |
| 재료 ① | 그 사실의 실제 원인 사슬(깊이 `recall.chainDepth`까지)에 있는 사실 | 원안 |
| 재료 ② | 그 사람의 스트레스(+)·충성(−) 장부 상위 기여자 `recall.ledgerTop`개. 떠나거나 죽은 사람의 장부는 더 바뀌지 않으므로 지금 장부가 곧 그때 장부다 | 원안 |
| 재료 ③ | 그 사람이 관련 캐릭터인 징후 가운데 **열려 있는 동안 아무 손잡이에도 인용되지 않고** 닫힌 것 | 원안 |
| 손잡이로 바꾸기 | 재료의 사실 `SubType`(징후는 징후 종류)을 `levers.json` `links`로 손잡이에 잇는다. 잇는 손잡이가 없는 재료는 버린다 | 원안 |
| 고르기 | 재료 ③ → ① → ② 순, 각 안에서 사실 ID 내림차순. 같은 손잡이는 한 줄만. 위에서 `recall.maxLines`줄 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 계산 | 상태를 더하지 않는다. Sim의 순수 함수 `Recall.For(world, data, lossFact)`가 기록에서 그때그때 계산한다. 테스트와 헤드리스가 같은 함수를 쓴다 | 원안 |
| 문장 | `recall.line` "{0}일째, {재료 사실의 문장}. {손잡이의 `couldKey` 문구}" | 결정(PM 2026-12-05, 사용자 승인 전) |

- 꾸짖지 않는다. 예: "12일째, 가론은 사흘째 혼자 밥을 먹었다. 식탁에 부를 수 있었다."
- 재료에서만 뽑으므로 재료가 없으면 줄도 없다. 줄이 없는 것은 실패가 아니다(24.15에서 비율만 잰다).

## 24.10 둘러보기 (`inspection`, 되면)

시설 1곳과 그때 거기 있는 사람들. 한 곳을 넓게 본다.

- 인자 `facility`. 참석자는 Command가 정하지 않는다. 차려지는 순간 그 시설의 공간(05 5.4 "곁"의 공간 판정)에 있는 `Active` 주민이 참석자다. 결정(PM 2026-12-05, 사용자 승인 전).
- 성주는 걷지 않는다. 연 순간 시설에 성주의 깃발이 서고(View), 바로 차려진다(`gather.when: now`, 모이기 없음).
- 바탕 효과: 그 시설의 **막힌 곳**이 문장으로 드러난다(사실 `BlockageSeen`). 막힌 곳의 종류는 판정 종류(재료 없음, 도구 없음, 멀다, 사이 나쁜 둘이 함께 일한다)이고 각각 근거 사실을 원인으로 단다. 거기 있던 사람들에게 "성주가 일터에 왔다" 기분 요인.
- 시설의 종류와 상태가 자리 사건의 조건이 된다(`occasion.facility`, `occasion.patients`). 진료소에 다친 사람이 누워 있으면 병문안이 된다. 따로 만든 자리 종류가 아니라 같은 둘러보기의 자리 사건이다.
- 막힌 곳 판정 종류의 정확한 조건은 이 단계를 시작할 때 이 절에 적는다(13.5 생산·20 운반의 지금 상태에 맞춘다).

## 24.11 데이터

모든 수치는 초기 튜닝값이다. 목표 지표는 24.15.

### `balance.json`

| 키 | 처음 값 | 왜 | 근거 |
|----|---------|----|------|
| `lord.attentionMax` | 4 | 이틀 치를 모을 수 있다 | 원안 |
| `lord.attentionStart` | 2 | 첫날 하루 치 | 원안 |
| `lord.attentionPerDay` | 2 | 하루 끼어듦 목표 3~6번 가운데 짬이 드는 것 둘 | 원안 |
| `lord.attentionHour` | 6 | 06:00 하루 처리에 붙인다 | 원안 |
| `notices.boardMax` | 5 | 판에 보이는 수 | 원안 |
| `notices.maxPerDay` | 6 | 확률 굴림이 없으니 도배를 막는다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `promises.maxOpen` | 5 | 한꺼번에 걸 수 있는 약속 | 원안 |
| `promises.distrustAfter` | 2 | 이 수 이상 어기면 약속이 덜 먹힌다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `listen.concerns` | 2 | 근심 둘 | 원안 |
| `listen.motiveWeight` | 0.2 | 동기 강도(0~100)를 장부 무게와 견줄 크기로 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `listen.requestWeight` | 8 | 바라는 직무 하나의 무게 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `recall.maxLines` | 3 | 되짚기 줄 수 | 원안 |
| `recall.chainDepth` | 3 | [왜?] 펼침 깊이(12.10)와 같다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `recall.ledgerTop` | 2 | 장부 상위 기여자 수 | 결정(PM 2026-12-05, 사용자 승인 전) |

### `occasions.json` (새 파일)

```json
[
  { "id": "dinner", "labelKey": "occasion.dinner", "participants": [2, 4], "attention": 1, "dailyPerPerson": 1,
    "gather": { "when": "hour", "hour": 18, "place": "canteen", "furniture": "table", "reserveLeadMinutes": 30,
                "action": "S18_SceneDine", "timeoutMinutes": 90, "durationMinutes": 70 },
    "cost": { "foodPerGuest": 2 },
    "pairInteractionFactor": 2.0,
    "baseEffects": [ "guest.mood += 6 (1d)" ],
    "options": [ { "id": "drink", "drinkPerGuest": 1, "baseEffects": [ "guest.mood += 4 (12h)" ] } ] },
  { "id": "audience", "labelKey": "occasion.audience", "participants": [1, 1], "attention": 1, "dailyPerPerson": 1,
    "gather": { "when": "now", "place": "keep", "action": "S19_SceneAudience", "timeoutMinutes": 120, "durationMinutes": 45 },
    "optionRequired": true,
    "options": [
      { "id": "listen", "repeatWindowDays": 3,
        "baseEffects": [ "addMemory(guest, 'LordListened')", "guest.mood += 4 (2d)", "revealConcerns(guest, 2)" ],
        "repeatEffects": [ "guest.mood += 1 (1d)", "revealConcerns(guest, 1)" ] },
      { "id": "reward", "silver": 20, "citeKinds": ["HeroicMoment", "TreatedBy", "B4_Rescue", "HerbFound", "TimberFound"], "citeWindowDays": 7, "repeatWindowDays": 5,
        "baseEffects": [ "guest.loyalty += 6", "guest.mood += 8 (3d)", "addMemory(guest, 'LordRewarded')" ],
        "repeatEffects": [ "guest.loyalty += 2", "guest.mood += 3 (2d)" ] },
      { "id": "reward_generous", "silver": 50, "citeKinds": ["HeroicMoment", "TreatedBy", "B4_Rescue", "HerbFound", "TimberFound"], "citeWindowDays": 7, "repeatWindowDays": 5,
        "baseEffects": [ "guest.loyalty += 10", "guest.mood += 12 (3d)", "addMemory(guest, 'LordRewarded')" ],
        "repeatEffects": [ "guest.loyalty += 4", "guest.mood += 5 (2d)" ] },
      { "id": "reprimand", "citeKinds": ["argue", "insult", "brawl", "outburst", "X3_Outburst", "Shirked"], "citeWindowDays": 3, "repeatWindowDays": 5,
        "baseEffects": [ "guest.loyalty -= 3", "guest.mood -= 6 (2d)", "addMemory(guest, 'LordReprimanded')",
                         "addMemory(victim, 'LordSidedWithMe', guest)", "victim.mood += 5 (2d)" ],
        "repeatEffects": [ "guest.loyalty -= 5", "guest.mood -= 8 (2d)" ] },
      { "id": "promise", "baseEffects": [] } ] }
]
```

- 위 값(손님당 식량 2, 은화 20·50, 기분·충성 크기, 기간, 창)은 모두 결정(PM 2026-12-05, 사용자 승인 전)이다. 원안이 정한 것은 인원 범위, 짬 1, 하루 1번, 은화가 단계 둘이라는 것이다.
- 손님당 식량 2는 "조금 나은 끼니"를 보통 끼니의 두 배로 본 값이다. 끼니와 식량의 환산(13.7 식사)을 단계 1에서 확인하고 맞춘다.
- 둘러보기(`inspection`)는 24.10 단계에서 더한다.

검증기가 확인할 것: 인원 범위(1 ≤ 최소 ≤ 최대 ≤ 그 가구의 자리 수), `gather.place`가 시설 ID, `gather.furniture`가 그 시설 Lv1 가구에 있음, `gather.action`이 `actions.json`의 `scene` 범주, 효과식 파싱(배역 `guest`·`victim`만), `citeKinds`가 비지 않음, 갈래 ID 중복, 문자열 키.

### `promises.json` (새 파일)

| 종류 | `days` | `onMade` | `onMadeDistrusted` | `onKept` | `onBroken` | 인자 |
|------|--------|----------|--------------------|----------|------------|------|
| `job_request` | 3 | `holder.mood += 5 (3d)` | `holder.mood += 1 (3d)` | `holder.loyalty += 6` · `addMemory(holder, 'PromiseKept')` | `holder.loyalty -= 8` · `addMemory(holder, 'PromiseBroken')` | 직무(건 때의 `RequestedJob`) |
| `pay_arrears` | 3 | 같다 | 같다 | 같다 | 같다 | — |
| `build_facility` | 7 | 같다 | 같다 | 같다 | 같다 | `facility` |
| `stock_food` | 3 | 같다 | 같다 | 같다 | 같다 | `item: food`, `amount: 30` |
| `stock_drink` | 3 | 같다 | 같다 | 같다 | 같다 | `item: drink`, `amount: 6` |
| `separate_from` | 2 | 같다 | 같다 | 같다 | 같다 | `subject` |

- 기한·효과·수량은 모두 결정(PM 2026-12-05, 사용자 승인 전)이다. 기대 기분 요인의 기간은 기한과 같게 둔다.
- 필드: `id`, `labelKey`, `days`, `available`(판정 종류와 인자), `judge`(판정 종류와 인자), `onMade`·`onMadeDistrusted`·`onKept`·`onBroken`(효과식, 배역 `holder`).
- 검증기: 판정 종류가 아는 것인지, 인자(직무·시설·품목 ID)가 데이터에 있는지, 효과식, 문자열 `promise.{id}`.

### `levers.json` (새 파일)

```json
{
  "levers": [
    { "id": "dinner", "command": "HoldOccasion", "occasion": "dinner", "labelKey": "lever.dinner", "couldKey": "lever.dinner.could" },
    { "id": "audience_listen", "command": "HoldOccasion", "occasion": "audience", "option": "listen", "labelKey": "lever.audience_listen", "couldKey": "lever.audience_listen.could" },
    { "id": "promise_arrears", "command": "HoldOccasion", "occasion": "audience", "option": "promise", "promise": "pay_arrears" },
    { "id": "herb_search", "command": "OrderHerbSearch" },
    { "id": "assign_healer", "command": "AssignJob", "job": "healer" },
    { "id": "assign_farmer", "command": "AssignJob", "job": "farmer" },
    { "id": "build_infirmary", "command": "OrderBuild", "facility": "infirmary" },
    { "id": "stock_food", "command": "OrderStockpile", "item": "food" },
    { "id": "ration_policy", "command": "SetPolicy", "policy": "ration" }
  ],
  "links": [
    { "from": "notice:injury_severe", "levers": ["herb_search", "assign_healer", "build_infirmary"] },
    { "from": "fact:Stress70", "levers": ["audience_listen", "dinner"] }
  ],
  "losses": ["Death", "DiedOfWounds", "ScoutMissing", "Deserted", "X1_Binge", "X2_Withdraw", "X3_Outburst"]
}
```

- `links.from`은 `notice:{징후 종류}` 또는 `fact:{사실 SubType}`이다. 되짚기와 징후판이 같은 표를 쓴다(원안).
- 위 손잡이·잇기·상실 목록은 결정(PM 2026-12-05, 사용자 승인 전)이다. 잇기 줄은 징후·자리 사건 묶음과 함께 는다.
- 검증기: `command`가 7.11에 있는 이름, 인자 ID가 데이터에 있음, 징후 종류가 어떤 스토리렛의 `notice.kind`에 있음, 문자열 키.

### 스토리렛 정의에 더하는 필드 (05 5.7)

| 필드 | 뜻 | 근거 |
|------|----|------|
| `trigger.type: "onOccasion"`, `trigger.occasion`, `trigger.option`(선택) | 그 종류(·갈래)의 자리가 차려지면 후보 | 원안 |
| 배역의 `from` | `participants`(기본, `onOccasion`일 때) 또는 `all` | 결정(PM 2026-12-05, 사용자 승인 전). 맞수의 시샘처럼 참석하지 않은 사람도 배역이 된다 |
| `replacesBase` | 참이면 그 자리의 바탕 효과를 건너뛴다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `notice: { "kind": "..." }` | 이 스토리렛의 사실은 징후다. `kind`는 `levers.json` `links`의 열쇠 | 원안(스토리렛으로 쓴다) / 필드 모양은 결정 |

### 조건·효과 어휘에 더하는 것 (05 5.7)

| 어휘 | 뜻 | 원인(경로 E) | 근거 |
|------|----|--------------|------|
| `attended(a, '종류', 일수, '갈래'?)` | a가 최근 n일 참석한 그 자리 수 | 가장 최근 `OccasionHeld`(큼을 요구할 때) | 원안(최근 초대 횟수) |
| `othersAttended(a, '종류', 일수)` | 같은 기간 a를 뺀 사람들이 그 자리에 참석한 횟수 합 | 가장 최근 그 `OccasionHeld` | 결정(PM 2026-12-05, 사용자 승인 전) |
| `.recognition` | 가진 특성 정의의 `recognition` 합 | 없음(타고난 특성) | 원안(특성 정의의 필드) |
| `occasion.kind` · `.option` · `.size` · `.drink` · `.silver` · `.facility` · `.patients` | 지금 자리의 값(`onOccasion`에서만) | 자리 사실이 계기(`Trigger`) | 결정(PM 2026-12-05, 사용자 승인 전) |
| `inCited(a)` | a가 지금 자리의 인용 사실 관련자인가 | 인용 사실 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `lord.promisesKept` · `lord.promisesBroken` | 이 런에서 지킨·어긴 약속 수 | 가장 최근 그 사실 | 결정(PM 2026-12-05, 사용자 승인 전) |
| 효과 `revealConcerns(role, n)` | 24.6 근심 고르기 | 사실 `ConcernHeard` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 효과 `addMotive(role, '동기', 강도, role?)` | 05 5.7에 미구현(계획)으로 있다. 꾸짖음의 "고친다(수치 동기)"에 필요하다 | — | 원안의 반응을 쓰려면 필요 |

### 그 밖의 데이터

| 파일 | 더하는 것 | 근거 |
|------|-----------|------|
| `traits.json` | 필드 `recognition`(기본 0). 처음 값: `proud` 1, `honorable` 0.5 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `memories.json` | `LordListened`(감정 +15, 강도 30) · `LordRewarded`(+25, 50) · `LordReprimanded`(−30, 60) · `LordSidedWithMe`(+15, 40) · `PromiseKept`(+30, 60) · `PromiseBroken`(−40, 70) | 결정(PM 2026-12-05, 사용자 승인 전) |
| `actions.json` | `S18_SceneDine`(장면, timed, 장소는 자리의 `gather.place`, 활동 `Eating`, 배고픔 채움) · `S19_SceneAudience`(장면, timed, 장소 `keep`, 활동 `Socializing`). 끝에 더한다 | 결정(PM 2026-12-05, 사용자 승인 전) |
| `storylets/notices.json` | 징후 스토리렛(위기 묶음 포함) | 원안 |
| `storylets/occasions.json` | 자리 사건 | 원안 |

## 24.12 인과 기록

| 사실 | `LogType` / `SubType` | 중요도 | 관련 캐릭터 | 원인이 가리키는 것 | 문구 키 | 근거 |
|------|----------------------|--------|-------------|--------------------|---------|------|
| 자리를 엶 | `Command` / `HoldOccasion` | 3 | 참석자(둘러보기는 없음) | 없음(경로 A 뿌리). 열린 징후를 보고 썼으면 그 징후 사실(`Trigger`) | `log.command.HoldOccasion.{kind}` | 원안 / 중요도는 결정 |
| 차려짐 | `Outcome` / `OccasionHeld` | 3 | 참석자(`CharacterId` 순) | 명령 사실(`Command`). 인용 사실(`Trigger`, 상·꾸짖음) | `log.occasion.{kind}.held` | 원안(사실·참석자) / 종류·중요도는 결정(PM 2026-12-05, 사용자 승인 전) |
| 접힘 | `Outcome` / `OccasionCancelled` | 2 | 참석자 | 명령 사실(`Command`) + 접은 계기(경보면 `Phase` 사실, 빠진 사람이면 그 상태 사실)(`Trigger`) | `log.occasion.Cancelled` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 자리 사건 | `Storylet` / 스토리렛 ID | 데이터 | 배역 | `OccasionHeld`(`Trigger`) + 조건 출처(`Condition`, 경로 E) | `story.{id}` | 원안 |
| 근심을 털어놓음 | `Outcome` / `ConcernHeard` | 3 | 손님 | `OccasionHeld`(`Trigger`) + 근심의 출처 사실(`Condition`) | `log.occasion.Concern` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 손님 쌍의 상호작용 | `Interaction` / 상호작용 ID | 지금과 같다 | 쌍 | 지금 규칙 + 만남의 계기 `OccasionHeld`(경로 D2) | 지금과 같다 | 원안 |
| 약속을 지킴 | `Outcome` / `PromiseKept` | 3 | 받은 사람 | 약속을 건 `OccasionHeld`(`Trigger`) + 지킨 조건을 만든 사실(`Condition`: `AssignJob` 명령·`ArrearsPaid`·`FacilityBuilt`·`StockpileBought` 등, 있으면) | `log.promise.Kept` | 원안 |
| 약속을 어김 | `Outcome` / `PromiseBroken` | 3 | 받은 사람 | 약속을 건 `OccasionHeld`(`Trigger`) | `log.promise.Broken` | 원안 |
| 약속이 사라짐 | `Outcome` / `PromiseVoid` | 2 | 받은 사람 | 건 사실 + 그 사람의 떠남·죽음 사실(`Trigger`) | `log.promise.Void` | 결정(PM 2026-12-05, 사용자 승인 전) |
| 징후 | `Storylet` / 스토리렛 ID | 데이터(보통 2, 위기 3) | 배역 | 경로 E 그대로 | `story.{id}` | 원안 |

- 바탕 효과·약속 효과의 장부 변화(충성·기분·관계)는 그 사실 ID를 원인으로 쓴다(12.6). 효과 자체는 사실을 남기지 않는다(05 5.7).
- 상의 은화는 금고 장부에 −, 받은 사람의 지갑 범주 집계(13.11)에 +로 적는다. 원인은 `OccasionHeld`.
- 식탁의 식량 차감·돌려받기는 `OccasionHeld`가 아니라 명령 사실·`OccasionCancelled`를 원인으로 한다(창고 변화 API는 원인 사실을 받는다).
- 큰 상실의 되짚기와 열린 징후 목록은 사실이 아니라 계산이다(24.8·24.9).

**[왜?]에서 읽히는 모습** (한국어 예문):

```
미라가 가론에게 술잔을 내밀었다 (술김의 화해)
├─ [계기] 가론·미라·브론이 성주의 식탁에 둘러앉았다 (12일 18:14)
│   └─ [성주의 결정] 저녁 식탁에 가론·미라·브론을 부름 · 짬 −1, 식량 −6, 술 3 (12일 09:02)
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
| `HoldOccasion` | `kind`, `participants`, `facility`?, `option`?, `cite`?, `promise`?, `subject`? (24.4) | `Life` | 24.4의 순서: `err.wrong_phase` → `err.unknown_occasion` → `err.unknown_option` → `err.occasion_size` → `err.occasion_unavailable` → `err.occasion_daily_limit` → `err.no_attention` → `err.no_food`·`err.no_silver`·`err.no_stock` → `err.occasion_place` → `err.no_cite` → `err.no_promise_slot`·`err.promise_unavailable` → `err.no_facility` | `HoldOccasion` 명령 사실, 술을 샀으면 `StockpileBought`, 그 뒤 `OccasionHeld` 또는 `OccasionCancelled` |

- 명령 사실에는 문구 인자(종류, 참석자 이름, 낸 짬·식량·술·은화)가 필요하다. 지금 `World.CommandFact`는 문구 인자와 원인을 받지 않는다. 인자와 원인을 받는 오버로드를 더한다(같은 Command는 사실 하나라는 규칙은 그대로).

### 화면 (07에 절을 더한다. 여기에는 무엇이 보여야 하는지만)

| 화면 | 보여야 하는 것 | 근거 |
|------|----------------|------|
| **성주의 하루 띠**(늘 보인다) | 짬(●●○○), 오늘 잡힌 자리(손님 초상), 열린 약속과 남은 날(진행 막대). 웨이브까지 남은 날은 넣지 않는다(11 Q78) | 원안 |
| **징후판** | 문장 + [왜?] + [할 수 있는 일] 펼치기. 많아야 `notices.boardMax`개. 냉혹이면 없다 | 원안 |
| 주민 카드 | [부르기 ▾](갈래 목록. 잠긴 갈래는 까닭 한 줄: "인용할 공적이 없습니다") | 원안 |
| 시설 카드 | [둘러보기](되면) | 원안 |
| 띠 | [식탁] → 초상으로 손님 고르기 → 고른 사람 사이 관계 라벨(사실) → 드는 것(짬·식량·술) → [차린다] | 원안 |
| 미리보기 | 사실(누가, 관계 라벨, 드는 것)과 예상(반응)을 나눈다(07 7.5 표, 정보 난이도) | 원안 |
| 자리 사건 | 말풍선과 장면(17.13)으로 화면에서 일어난다 | 원안 |
| 큰 상실의 [왜?]·함락 화면 | 되짚기 줄(많아야 `recall.maxLines`) | 원안 |

- 화면은 `Occasions.Check`·`Notices.Open`·`Recall.For`를 읽기만 한다. 상태는 `HoldOccasion`과 잇는 손잡이의 Command로만 바꾼다.
- 품질의 잣대(1080p 최소 글자 크기, 명조·고딕의 쓰임, 굵은 글꼴, 색 대비)는 07에 절을 더할 때 적는다(방향서 3.10).

### 문자열

새 키는 생활 쪽 파일에 둔다. 문자열 여러 파일 읽기(방향서 3.4)가 들어왔으면 `strings/ko/lord.json`, 아니면 `strings/ko.json`의 끝에 더한다. 결정(PM 2026-12-05, 사용자 승인 전).

| 키 | 예 |
|----|----|
| `hud.lord.attention` | "짬" |
| `occasion.{kind}` · `occasion.{kind}.{option}` | "식탁" · "듣는다" |
| `log.command.HoldOccasion.{kind}` | "성주가 {0}을(를) 저녁 식탁에 불렀다. (짬 −{1}, 식량 −{2})" |
| `log.occasion.{kind}.held` | "{0}이(가) 성주의 식탁에 둘러앉았다." |
| `log.occasion.Cancelled` · `log.occasion.Concern` | 24.12 예문 |
| `log.promise.Kept` · `.Broken` · `.Void` · `promise.{id}` | "성주가 {0}에게 한 약속을 지켰다: {1}" |
| `lever.{id}` · `lever.{id}.could` · `recall.line` · `cause.notice` | "식탁에 부를 수 있었다" · "징후를 보고" |
| `err.unknown_occasion` · `err.unknown_option` · `err.occasion_size` · `err.occasion_unavailable` · `err.occasion_daily_limit` · `err.no_attention` · `err.no_food` · `err.occasion_place` · `err.no_cite` · `err.no_promise_slot` · `err.promise_unavailable` · `err.no_facility` | "짬이 모자랍니다" |

## 24.14 결정론·저장·해시 (공용 뼈대에 닿는 곳)

공용 뼈대에는 덧붙이기만 한다(11 Q73 규약). 닿는 곳을 한 표에 모은다.

| 뼈대 | 닿는 것 | 덧붙이는 방식 | 단계 |
|------|---------|---------------|------|
| 07 7.11 Command 목록 | `HoldOccasion` 한 줄 | 표 끝에 더한다. 있던 줄은 그대로 | 1 |
| 08 8.4 틱 순서 | 새 단계 없음. 2단계 `Daily`에 06:00 짬 차기(열림 판정 뒤), 식탁의 `gather.hour − reserveLeadMinutes` 자리 예약과 `gather.hour` 모이기 시작 · 4단계 끝에 자리 진행(도착·차려짐·기다림 한도·끝) · 7단계에 징후 판정(스토리렛 `hourly` 판정 뒤)과 약속 판정 · 9단계에서 `OccasionHeld`를 받아 자리 사건과 바탕 효과 · 10단계 `WaveAlert` 전환 때 자리 접기(`RunState.TransitionTo`의 기존 걸이 자리, 성 밖 의뢰 끊기 옆) | 표의 각 줄 끝에 한 구절 | 1·2·4·5 |
| 08 8.5 Rng | 자리 사건의 배역 묶기와 고르기는 `Events`. 손님 쌍 상호작용은 지금처럼 `Social`. 징후 판정은 확률 굴림이 없고 배역 묶기만 `Events`. 근심 고르기·되짚기·봇은 무작위를 쓰지 않는다 | 새 스트림 없음 | 1·2·4 |
| 순서 | 참석자는 `CharacterId` 순으로 저장·처리. 자리는 `OccasionId` 순, 약속은 `PromiseId` 순. 징후 후보는 데이터 순서, 판은 중요도 → 닫히는 때 → 사실 ID. 되짚기는 24.9 순서 | — | 1~6 |
| ID 타입 | 런 안 개체 `OccasionId`·`PromiseId`(1부터, 재사용하지 않음, 08 8.6) | `IdSequences`에 두 줄 | 1·5 |
| 08 8.8 저장 | 입력 한 줄 `HoldOccasion`(`args`: 종류·참석자·시설·갈래·인용 사실 ID·약속 종류·다른 주민, 정의는 문자열 ID). DTO 형식(`SaveInput { at, kind, args }`)은 그대로 | `SaveBuilder`의 Command ↔ 입력 변환에 한 종류 | 1 |
| 저장 판 번호 | 상태 해시 덤프가 늘어 이전 저장은 해시 검사에서 걸린다. 판 번호를 올려 "이전 버전" 문구로 거절한다 | `version` +1 | 1 |
| 상태 해시 | 덤프 끝에 차례로: `lord`(짬, 다음 `OccasionId`), 자리 목록(ID·종류·상태·참석자·인자·잡힌 틱·낸 비용·예약 가구), 약속 장부(ID·종류·받은 사람·인자·건 틱·기한 틱·건 사실·상태), 어긴·지킨 수. 징후 목록·되짚기는 계산이라 넣지 않는다 | `StateHasher` 끝에 덧붙인다. 자리·약속이 없는 런도 머리줄은 쓴다 | 1·5 |
| 맵 뼈대 | 닿지 않는다. 성주의 식탁은 식당의 기존 가구다 | — | — |

- 골든 해시: 단계 1은 상태 해시 머리줄이 늘어 모든 골든 값이 바뀐다. 작업 브랜치에서는 표를 고치지 않고 새 값과 이유를 보고한다(방향서 3.11).
- 같은 시드 + 같은 입력 → 같은 해시. 정보 난이도가 달라도 같다.

## 24.15 헤드리스: 봇과 지표

### 봇

지금 봇은 `Bots.Create(name, data)`의 `switch`가 만든다(`idle`·`basic`·`builder`). `builder`처럼 `BasicBot`을 안에 두고 그 뒤에 더하는 봇 둘을 더한다. `basic`의 뜻은 바꾸지 않는다(전투 담당의 측정 기준).

| 봇 이름 | 원안 이름 | 규칙 | 근거 |
|---------|-----------|------|------|
| `basic` | 가만 | 지금 그대로. 짬을 쓰지 않는다 | 결정(PM 2026-12-05, 사용자 승인 전). 원안은 `idle`이다(24.17) |
| `lever_all` | 늘 다 씀 | `basic` 규칙 뒤 06:00에, 짬이 있는 동안 식탁 → 부름(`listen`) 차례로 연다. 식탁 손님: 올 수 있는 `Active` 주민을 (최근 7일 식탁 참석 수 오름차순, 친구 이상 라벨 수 오름차순, ID) 순으로 최대 인원. 술은 살 수 있으면 고른다. 부름: 올 수 있는 주민 가운데 스트레스가 가장 높은 사람(같으면 ID). `Occasions.Check`가 거절하면 다음 차례 | 원안(정해진 차례) / 차례·고르는 법은 결정 |
| `lever_notice` | 징후를 보고 씀 | `basic` 규칙 뒤, 생활 단계의 매 정시에 열린 징후를 판 순서로 본다. 아직 다룬 적 없는 징후마다 잇는 손잡이 가운데 판정 함수가 받는 첫 것을 보낸다. 식탁은 징후의 관련 캐릭터로 채우고, 최소 인원에 모자라면 첫 관련 캐릭터와 호감이 가장 높은 사람(같으면 ID)으로 채운다. 다룬 징후는 다시 보지 않는다 | 원안 / 세부는 결정(PM 2026-12-05, 사용자 승인 전) |

- 봇은 `World.Enqueue`로만 넣는다. 무작위를 쓰지 않는다.

### 지표 (`RunMetrics`에 더한다)

| 지표 | 뜻 | 목표 | 근거 |
|------|----|------|------|
| `AttentionSpentPerDay` | 하루에 쓴 짬 | 기록만 | 원안 |
| `OccasionsByKind` | 자리 종류별 차려진·접힌 수 | 기록만 | 원안 |
| `OccasionEventKinds` · `OccasionEventRepeat` | 자리 사건의 가짓수, 같은 사건이 되풀이된 비율 | 반복 15% 이하(방향서 5절의 사건 반복 목표를 따른다) | 원안 / 목표는 결정 |
| `PromisesMade` · `Kept` · `Broken` | 약속 | 기록만 | 원안 |
| `NoticesPerDay` | 하루에 뜬 징후 | 기록만 | 원안 |
| `NoticeCitedRatio` | 징후를 보고 쓴 명령 사실 / 손잡이 명령 사실 | 기록만(사람 시험의 "징후를 거치지 않고 당긴 손잡이 40% 이상"과 견준다) | 원안 |
| `RecallCoverage` | 큰 상실 가운데 되짚기가 한 줄이라도 나온 비율 | 기록만 | 원안 |
| `FriendlessDay10` · `FriendlessEnd` | 친구 이상 라벨이 없는 `Active` 주민 비율 | 10일째 20% 이하(방향서 5절) | 원안(방향서) |
| `PlayerCausedBigEvents` | 중요도 4 이상 사실 가운데 원인 사슬(깊이 3)에 성주의 명령이 있는 비율 | 30% 이상(방향서 5절) | 원안(방향서) |

### 손잡이가 결과를 바꾸는지

- 같은 시드에서 `basic` · `lever_all` · `lever_notice`를 돌려 짝으로 견준다: 친구 없는 주민 비율, 평균 스트레스, 떠남·죽음.
- 판정: 손잡이 봇 둘 가운데 하나라도 `basic`과 친구 없음 비율이 짝 평균 5%p 이상 다르면 "손잡이가 결과를 바꾼다". `lever_all`이 세 지표 모두에서 가장 좋으면 지배 전략이 있는 것이다(실패). 결정(PM 2026-12-05, 사용자 승인 전).
- 조건: 20시드 × 20일(데모 캠페인)과 20시드 × 30일(`first_winter`). 먼저 4시드 × 7일로 짧게 잰다.

## 24.16 다른 장에 더할 것

이 PR은 24장과 목차만 바꾼다. 아래는 각 단계의 PR이 그 장을 고친다.

| 장·절 | 더하는 것 | 공용 뼈대 | 단계 |
|-------|-----------|-----------|------|
| 07 7.11 | `HoldOccasion` 한 줄(24.13) | 예 | 1 |
| 08 8.4 | 틱 순서 표의 2·4·7·9·10단계 줄에 한 구절씩(24.14) | 예 | 1·2·4·5 |
| 08 8.5 | 스트림 표의 `Events` 쓰는 곳에 자리 사건·징후 배역. 상태 해시 담는 것에 짬·자리·약속 | 예 | 1·5 |
| 08 8.6 | ID 표: `OccasionId`·`PromiseId`, 자리·갈래·약속 종류 ID, 기억 타입 여섯, 행동 `S18_SceneDine`·`S19_SceneAudience` | 예(ID 타입) | 1·3·5 |
| 08 8.8 | 입력 종류 `HoldOccasion`, 판 번호 | 예 | 1 |
| 08 8.9 | 봇 `lever_all`·`lever_notice`, 지표(24.15) | 아니오 | 1·4 |
| 02 2.4 | 하루의 고정 처리 순서에 06:00 짬, 17:30 식탁 자리 예약, 18:00 식탁 모이기 | 아니오 | 1 |
| 04 4.6 S 표 | `S18_SceneDine`·`S19_SceneAudience` | 아니오 | 1·3 |
| 04 4.15 | 효과 `addMotive` 구현(꾸짖음 반응) | 아니오 | 3 |
| 05 5.0 | 손잡이 표에 식탁·부름·둘러보기 줄 | 아니오 | 1·3·8 |
| 05 5.4 | 성주의 식탁에서 손님 쌍을 같은 일터처럼 판정, 배수 | 아니오 | 1 |
| 05 5.7 | 트리거 `onOccasion`, 배역 `from`, `replacesBase`, `notice`, 어휘와 효과(24.11), 징후의 스토리텔러 예외 | 아니오 | 2·3·4 |
| 07 새 절 | 성주의 하루 띠, 징후판, 식탁·부름 고르기, 미리보기(24.13), 품질 잣대 | 아니오 | 7 |
| 07 7.8 | 성주의 지시 영역에 [부르기 ▾] | 아니오 | 3·7 |
| 07 7.13 | 부관 쪽지와 징후판의 관계(징후는 쪽지에 띄우지 않는다) | 아니오 | 4 |
| 07 7.10 · 22.10 | 함락·연대기 화면에 되짚기 | 아니오 | 6 |
| 12 12.3·12.7 | 새 사실(24.12), 경로 A의 예외(징후 `Trigger`), 경로 D2 표에 "성주의 식탁 → `OccasionHeld`" | 아니오 | 1·4 |
| 13.10 | 지출 표에 상(은화), 식탁의 술 구매. 13.7 식사와 손님당 식량 환산 | 아니오 | 1·3 |
| 17.5 · 17.6 | 범주 "자리"·"징후", 손잡이 × 조건 표에 `HoldOccasion` 줄 | 아니오 | 2·4 |
| 03 | 특성 필드 `recognition`, 새 기억 타입 | 아니오 | 2·3 |
| 사건 엑셀 | 자리 사건·징후 묶음 줄(이 장은 틀이라 고치지 않는다) | 아니오 | 2·4 |

## 24.17 PM에게 물을 것

11장에 Q 번호를 만들지 않았다. PM이 번호를 준다. 각 줄의 기본안대로 본문을 썼다.

| 받는 사람 | 물음 | 기본안 |
|-----------|------|--------|
| PM | 성주의 식탁을 어디에 둘까? 성에는 식사 자리가 없다 | 식당의 첫 식탁(24.5). 성 안 새 가구는 성(`keep`, 고정 시설·전투 거점)의 가구 목록을 바꾸므로 전투 담당 확인이 필요하다 |
| PM | "가만" 봇을 `idle`로 할까, `basic`으로 할까? `idle`은 직무 배치·짓기도 하지 않아 손잡이의 차이와 섞인다 | `basic`을 손잡이 없는 기준으로 쓰고 `idle`은 하한선으로 남긴다 |
| PM | `HoldOccasion` 인자를 원안의 넷에서 일곱(`cite`·`promise`·`subject`)으로 늘렸다 | 늘린다. Command는 여전히 하나다 |
| PM | 징후 스토리렛은 스토리텔러의 확률 굴림을 받지 않고, 하루 상한만 둔다 | 그렇게 한다 |
| PM | 자리 사건의 `replacesBase`(성격 갈래가 바탕 효과를 바꾼다) | 둔다 |
| PM | 약속 "쉬게 해 준다"를 뺐다 | 노동 시간 정책 뒤로 미룬다 |
| PM | 중상·위독 징후에 비축 구매를 잇지 않았다(치료 품목이 없다) | 의무실 짓기를 대신 잇는다 |
| PM | 손님당 식량 2가 끼니 환산과 맞는지 | 단계 1에서 13.7과 맞춘다 |
| 전투 담당(PM이 전한다) | 정보 난이도(06 6.5)가 아직 런 설정에 없다(07 7.2 "준비 중"). 냉혹이면 징후판을 숨기는 규칙은 그 값을 읽는다 | 값이 생기기 전까지 징후판은 늘 보인다. 생활 쪽은 값을 읽기만 한다 |
| 전투 담당(PM이 전한다) | 웨이브 경보 때 자리를 접는 일을 `RunState.TransitionTo`(성 밖 의뢰 끊기와 같은 걸이 자리)에 건다 | 전투 상태·명령에는 닿지 않는다. 알림만 한다 |
| 캠페인 담당 | 징후 문장의 화자 | 11 Q80 기본안대로 화자 없음. 새로 묻지 않는다 |

## 24.18 구현 순서와 완료 기준

한 단계 = 한 PR. 단계를 마치면 그 칸에 `**구현 YYYY-MM-DD**: 실제로 한 것, 측정값, 미룬 것`을 덧붙인다. 테스트 이름은 `시스템_조건_기대`다.

| 단계 | 무엇이 생기나 | 닿는 파일·시스템 | 완료 기준 (화면 · 헤드리스) | 최소 테스트 |
|------|---------------|------------------|-----------------------------|-------------|
| 1 | 짬 + `HoldOccasion` 뼈대 + 식탁(모이기, 자리 예약, 바탕 효과, 비용, 거절, 경보 때 접기) + 자리 사실 + 저장·해시 + 봇 `lever_all` + 지표 | `balance.json` `lord`, `occasions.json`(식탁), `actions.json` `S18_SceneDine`, `strings`, `Sim/Lord/`(새 폴더: `LordState`·`Occasions`), `World`, `Seats`, `PassiveInteractions`(같은 일터 묶기), `RunState.TransitionTo`, `SaveBuilder`, `StateHasher`, `IdSequences`, `HeadlessRun`, `Validator`. 명세 07 7.11·08 8.4·8.5·8.8·8.9·02 2.4·05 5.0·5.4·12 | 화면: 임시 단추로 식탁을 열면 18시에 손님이 식당 첫 식탁에 앉고 피드에 차려짐 문장이 뜬다(캡처). 헤드리스 4시드 × 7일 `lever_all`: 하루 짬 2를 쓰고 식탁이 날마다 차려진다. 20시드 × 30일 `basic`과 견줘 함락·사망·위급 배고픔이 크게 나빠지지 않는다 | `Attention_DailyRefill_CapsAtMax` · `Attention_Start_FromBalance` · `HoldOccasion_NotLife_RejectsWrongPhase` · `HoldOccasion_SizeOutOfRange_RejectsOccasionSize` · `HoldOccasion_SevereInjuredGuest_RejectsUnavailable` · `HoldOccasion_SameGuestTwiceADay_RejectsDailyLimit` · `HoldOccasion_NoAttention_RejectsNoAttention` · `HoldOccasion_NoFood_RejectsNoFood` · `Dinner_Accepted_SpendsAttentionAndFood` · `Dinner_AtHour_GuestsSitAtLordsTable` · `Dinner_Held_FactCausedByCommand` · `Dinner_Held_BaseMoodOnEveryGuest` · `Dinner_GuestPair_InteractionCitesOccasion` · `Dinner_GuestDropsBelowMin_CancelsAndRefunds` · `WaveAlert_BookedDinner_FoldsAndRefunds` · `Occasion_SaveLoad_SameHash` · `Occasion_SameSeedSameInputs_SameHash` · `LeverAllBot_SpendsAttentionEveryDay` |
| 2 | 자리 사건 엔진: `onOccasion` 트리거, 배역 `from`, `replacesBase`, 어휘 `attended`·`othersAttended`·`occasion.*`·`.recognition` + 식탁 사건 첫 묶음(엑셀 먼저). **앞서야 할 것**: "스토리렛 장부를 `World`로" PR(방향서 3.4) | `StoryletSystem`, `DslVocabulary`·`DslEvaluator`, `traits.json` `recognition`, `storylets/occasions.json`, 사건 엑셀, 명세 05 5.7·17.5·17.6 | 화면: 같은 식탁에 앙숙 둘을 앉히면 엎어진 식탁·서먹한 침묵 같은 사건이 말풍선으로 보인다(캡처 둘). 헤드리스 20시드 × 20일 `lever_all`: 자리 사건 가짓수와 반복률을 잰다(반복 15% 이하) | `OccasionStorylet_BindsOnlyParticipants` · `OccasionStorylet_FromAll_BindsNonParticipant` · `OccasionStorylet_NoMatch_BaseEffectsOnly` · `OccasionStorylet_ReplacesBase_SkipsBaseEffects` · `OccasionStorylet_Cause_PointsToHeldFact` · `OccasionStorylet_SameSeed_SameEvent` · `Dsl_OthersAttended_CountsRecentOccasions` · `Validator_OnOccasionUnknownKind_Error` |
| 3 | 부름: `listen`(근심 고르기, `ConcernHeard`) → `reward`·`reward_generous`·`reprimand`(인용 사실, 은화, `victim`), 되풀이 효과, 효과 `revealConcerns`·`addMotive`, 기억 넷 | `occasions.json`(부름), `actions.json` `S19_SceneAudience`, `memories.json`, `DslEffects`, `Occasions`, 명세 04 4.15·05 5.0·07 7.8·13.10 | 화면: 주민 카드 [부르기]로 부르면 그 주민이 성으로 걷고, 근심 두 줄이 출처와 함께 피드에 뜬다(캡처). 공적이 없는 주민의 [상] 갈래가 까닭과 함께 잠겨 있다. 헤드리스: 은화 흐름 보존 위반 0일 | `Audience_Accepted_GuestWalksToKeep` · `Audience_Listen_RecordsConcernsWithSourceCause` · `Audience_Listen_LowLoyaltyEvent_ReplacesBase` · `Audience_RewardWithoutMerit_RejectsNoCite` · `Audience_Reward_MovesSilverTreasuryToWallet` · `Audience_CiteAlreadyUsed_RejectsNoCite` · `Audience_Reprimand_VictimGetsSidedMemory` · `Audience_RepeatWithinWindow_UsesRepeatEffects` · `Audience_Timeout_CancelsAndRefunds` |
| 4 | 징후: 스토리렛 `notice` 필드, `Notices.Open`, 정시 판정(확률 없음, 하루 상한), `levers.json`, 명령 사실의 징후 원인, 위기 징후 묶음(엑셀 먼저), 봇 `lever_notice`, 첫 런 안내 징후 | `StoryletSystem`, `World.CommandFact`, `ILeverCommand`(해당 Command 클래스), `levers.json`, `storylets/notices.json`, `HeadlessRun`, 명세 05 5.7·07 7.13·12 12.7·17.6 | 화면: 중상자가 생기면 판에 위기 징후가 뜨고 [할 수 있는 일]에 지금 쓸 수 있는 손잡이만 보인다(캡처). 헤드리스 20시드 × 20일: `basic`·`lever_all`·`lever_notice` 견주기(24.15 판정), 하루 징후 수, 징후를 보고 쓴 비율 | `Notice_Board_MaxFiveSortedByImportanceThenClosing` · `Notice_AfterCooldown_Closes` · `Notice_SubjectDies_Closes` · `Notice_NotRolledByStoryteller_FiresWhenEligible` · `Notice_DailyCap_Holds` · `Notice_LeverPulledWhileOpen_CommandFactCitesNotice` · `Notice_LeverPulledAfterClose_NoCite` · `Notice_Levers_OnlyAvailableListed` · `CrisisNotice_SevereInjury_LinksHerbSearchOrHealer` · `NoticeBot_PullsFirstAvailableLever` · `Notice_InfoDifficultyIndependent_SameHash` |
| 5 | 약속 장부: `promise` 갈래, `promises.json` 여섯 종류, 정시 판정, 지킴·어김·사라짐 사실, 덜 먹히는 약속, 저장·해시 | `promises.json`, `Sim/Lord/Promises`, `StateHasher`, `IdSequences`, `DslVocabulary`(`lord.promises*`), 명세 08 8.5·8.6 | 화면: 띠에 약속과 남은 날 막대(임시 표시 가능). 지키면 피드에 "약속을 지켰다"와 [왜?]가 완공 사실까지 닿는다(캡처). 헤드리스: 약속 건·지킨·어긴 수 | 종류마다 `Promise_{종류}_KeptWhenJudgeTrue` 하나(여섯) · `Promise_Deadline_RecordsBroken` · `Promise_KeptAndDueSameHour_KeptFirst` · `Promise_HolderDeserts_Void` · `Promise_AtMaxOpen_RejectsNoPromiseSlot` · `Promise_NotAvailable_RejectsPromiseUnavailable` · `Promise_AfterDistrustAfterBroken_UsesDistrustedEffects` · `Promise_SaveLoad_SameHash` |
| 6 | 되짚기: `Recall.For`, `levers.json` `losses`·`links`, [왜?]와 함락 화면 연결 | `Sim/Lord/Recall`, View [왜?] 패널·연대기 함락 쪽, 명세 07 7.10·12.10·22.10 | 화면: 죽음의 [왜?]에 되짚기 줄이 많아야 셋, 함락 화면에도 보인다(캡처). 헤드리스: `RecallCoverage` | `Recall_Death_AtMostMaxLines` · `Recall_OnlyFromChainLedgerOrPassedNotices` · `Recall_NoticeCitedByLever_NotUsed` · `Recall_NoLeverLink_NoLine` · `Recall_SameLever_OneLine` · `Recall_Call_DoesNotChangeStateHash` |
| 7 | 화면: 성주의 하루 띠, 식탁·부름 고르기, 미리보기(사실/예상), 징후판 다듬기, 품질 잣대 | View(`GameHud` 계열 새 패널), `view3d.json`, 문자열, 명세 07 새 절 | 화면: 띠·고르기·미리보기·징후판의 1080p 기준 캡처. 사람이 마우스로 하루를 해 보고 끼어듦 수를 센다. View 읽기 전용(변경은 Command로만) | `LordStripModel_ShowsAttentionOccasionsPromises` · `DinnerPickerModel_ShowsRelationLabelsAsFacts` · `OccasionPreviewModel_SeparatesFactsAndExpectations` · `NoticeBoardModel_HarshDifficulty_Hidden` · `ResidentCardModel_Summon_EnqueuesHoldOccasionOnly` |
| 8 | (되면) 둘러보기: 참석자 = 그 공간의 사람, 막힌 곳 문장(`BlockageSeen`), 시설 상태 조건(병문안), 위기 징후에 병문안 잇기 | `occasions.json`(둘러보기), `Occasions`, 막힌 곳 판정, `levers.json`, 명세 24.10 보완·05 5.0 | 화면: 시설 카드 [둘러보기]로 깃발이 서고 막힌 곳 한 줄이 뜬다. 진료소에 중상자가 있으면 병문안 사건(캡처). 헤드리스: 둘러보기 횟수 | `Inspection_Participants_ArePeopleInFacilitySpace` · `Inspection_NoFacility_RejectsNoFacility` · `Inspection_Blockage_CitesSourceFact` · `Inspection_InfirmaryWithPatient_VisitEvent` |
