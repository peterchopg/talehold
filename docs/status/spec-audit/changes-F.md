# 명세 점검 F — 처리한 것 (2026-12-04)

브랜치 `docs/spec-review-1`, 커밋하지 않음. 06·14 본문, 데이터 JSON·코드·`strings/ko.json`·CLAUDE.md는 손대지 않았다.
고친 파일: 02·03·04·07·08·13·16·21 (우리 쪽 장) + 11(Q67~Q72 새로, Q43·Q44·Q56·Q58 덧붙임).
확인한 구현: `BattleSim`(`KeepHp = map.Def.Keep.Hp`, `GateHp = gate.GateHp`, `CommandPoints = Balance.Orders.CommandPoints`, `MoveOrder`), `FacilityEffects`(`facility`·`buildSpeed`뿐), `keepHp`·`shelter`를 읽는 코드 없음(Grep), `facilities.json` `keep` 효과 300/450/600·12/16/20, `Deployment.DefaultPlan`(예비대 → 주공 → 나머지, 중상·빈사 제외), `HeadlessRun`(봇은 배치를 보내지 않음, 규칙 8 `MoveSquad`), `BattleAttacks`(쓰러진 대상은 공격하지 않음), `InjurySystem`·`Aftermath.Kill`(사망 = 빈사 시한·미치료 중상 판정뿐), `World.DamagedFacilities`(더하기만, 푸는 코드 없음), 수리(`repair`) 코드 없음, 바리케이드·함정·`DrilledTogether`·`squadDrillHours`·사제/전우/적대 전투 효과 없음, `ResidentBattleAI`(`abilityReady` 늘 거짓, `moveOrder`), `BattleFear`(`Agitated`), 전투 코드에 영웅·명성 항 없음, `heroes.json`(고정 필드), `balance.battle`(`fear.allyDownByLabel`·`aftermath.abandonRange` 4·`scouting` 5/3), `enemies.json` 3종, `campaigns/first_winter.json`(`fixed`: w4 siege 1, final siege 2), `BattleProtoController`(`Mode { Fronts, Field, Board }` 기본 `Board`, F5~F8·F10·Tab·B), `BattleStagePanel`(F9), `FacilityBoardPanel`(B), `PortraitPanel`(Tab), `Main3DBootstrap`(전투 프로토 붙임), `StreamingAssets/Proto/{trial,siege,campaign}.json` 실재·`View/BattleProto`가 읽음, `view3d.json` `practice`→`SwordDrill`, `Main3DResidents`(`outdoor_chop`·`outdoor_mine`·`outdoor_stone_load`), 코드에 `ISimQuery` 없음.

## 11장에 올린 것

| Q | 제목 | 묶은 점검 항목 |
|---|---|---|
| Q67 | 06의 낡은 서술(옛 맵 v2·옛 전제·단계 메모·닫힌 Q20 참조) | F-13, F-14(06 178줄), F-15 |
| Q68 | 06에 현행처럼 적힌 미구현 규칙(구조물·수리·피해 이월·상비 분대·공포 항·관계 효과·능력·`difficulty`) | F-11, F-12(06), F-16, F-9의 호감 −15 |
| Q69 | 06 안의 모순(적 진입 구역·늦은 대피자·버려짐·전투 길이) | F-3, F-6, F-9, F-22 |
| Q70 | 전투 표시 방식(6.15·6.16)과 용어 | F-2, F-17, F-24(06 부분) |
| Q71 | 성 레벨·지휘력·영웅·파손 시설이 전투에 닿지 않음 | F-1, F-19, F-16의 지휘력, F-10, F-5·F-18의 수리 |
| Q72 | 06의 깨진 참조·표기 | F-25, F-26(06 부분) |
| Q58 ⑥ 덧붙임 | 적 2종/3종, 웨이브 고정 포함 "지금 데이터" 줄, "주민 8명 고정" 낡은 전제 | F-7, F-8 |
| Q43 덧붙임 | Q69 ①을 가리킴 | F-3 |
| Q44 덧붙임 | 오타 "시험 의장" → "시험의 장", 관련 문서 6.15 → 6.16, Tab·B 겹침 | F-14(반대 방향), F-24, F-26 |
| Q56 ⑤ 덧붙임(캠페인) | 14.5 64줄 `ISimQuery`(코드에 없음) | G에서 넘어옴 |

## 우리 쪽에서 고친 곳

| 항목 | 장 | 무엇을 무엇으로 |
|---|---|---|
| F-1·F-19 | 16.5 표 성 행 | Lv1 칸에 "(체력·대피 정원은 데이터 `keepHp`·`shelter`에만 있다. 미구현(전투 연결 전, 11 Q71))". 수치는 데이터와 같아 그대로 |
| F-1·F-19 | 16.12 06 행 | "미구현(전투 연결 전, 11 Q71): 전투는 `keepHp`·`shelter`를 읽지 않고 맵 `keep.hp`(300)만 쓴다(`BattleSim`), 06은 아직 바뀌지 않았다" |
| F-4 | 08 8.9 `idle` 줄 | "배치는 기본값(군인만)" → "기본 계획(06 6.5 `ConfirmDeployment`, 아래 규칙 7과 같다)" |
| F-4 | 08 8.9 규칙 7 | 봇은 `SaveDeployment`를 보내지 않고 러너가 `Deployment.DefaultPlan`으로 확정. 남은 `Active` 주민(중상·빈사 제외)을 예비대 → 주공 방향 → 나머지 순으로 |
| F-5 | 16.13 F5 | 지금 구현(파손 = 닫힘, 06 6.10) + "수리는 미구현(계획): 파손을 푸는 코드가 없다(11 Q71)" + "(기록: 2026-11-17 기본안은 '수리 필요' 상태(효과 절반))" |
| F-10 | 03 3.13 | 명성 표 "이름난 … 공포 감소 +5" → "공포 감소(미구현(계획). 06 6.7 공포 공식에 이 항이 없다, 11 Q71)". 영웅 효과 "무용 … +10" → "(미구현(계획). 수치는 06 6.7을 따른다)", "지휘 … 지휘력 +1" 뒤 "(미구현(계획). 06 6.6 지휘력에 이 항이 없다, 11 Q71)" |
| F-12 | 03 3.16·04 4.7·08 8.3/8.6 | 이미 B·G에서 고쳐져 있어 건너뜀 |
| F-14 | 11 Q44 | 관련 문서 "06 6.15" → "06 6.16, 07 7.15" |
| F-15 | 04 4.7 gate 어휘 | "`self.abilityReady`(능력은 W6, 지금 거짓), `self.moveOrder`(06 단계 6, 지금 거짓)" → "`abilityReady`(능력은 미구현(계획), 늘 거짓), `moveOrder`(`MoveSquad`을 받아 새 슬롯으로 가는 중이면 참, 닿으면 거짓. 06 6.6 단계 6a)" |
| F-18 | 13.10 표 | 줄 이름 "성벽·성문 수리" → "성문·성채 수리"(06 6.3: 성벽은 부서지지 않음). 표 아래 한 줄: 구조물 4줄·수리 줄은 Command·데이터·코드가 없다(미구현(계획)), 망루는 맵 `towers` 엄폐 칸뿐, 파손 시설 수리 비용 줄은 표·데이터에 없다(11 Q71) |
| F-20 | 02 2.2 그림 | "(D-3, 06 6.4)" → "(D-3 전후, 출발 D-5, 06 6.4)" (데이터 `departDays` 5·`returnDays` 3) |
| F-21 | 03 3.9 표 사망 | "빈사 상태에서 다시 피해" 뒤 "(미구현(계획): 전투는 쓰러진 유닛을 공격하지 않는다, 06 6.6)" |
| F-23 | 03 3.13 | "`heroes.json`에 조건식(05 5.7 DSL)으로 둔다" → "`heroes.json`에 둔다. 지금은 조건식이 아니라 고정 필드 두 가지(`soloDefense`·`rescueField`, 아래 구현 규칙)다" |
| F-24 | 07 7.15 | 표 아래 한 줄: 전투 표시·프로토 키(F5~F10, 전투 중 Tab·B)는 06 6.16·6.15, 전투 중 Tab은 06 뜻으로도 쓰이고 실시간 전장 방식의 B는 다음 전선, 개발용 키 여부는 11 Q44 |
| F-2 | 07 7.9 | 절 머리 인용: 지금 Main3D 전투 화면은 06 6.16.4(전황판 + 교전 화면, `BattleProtoController` 기본값), 06은 "실험"이라 적음(11 Q70) |
| F-25 | 08 8.3 | `View/Battle`·`View/BattleProto`·`campaigns/proto_fronts.json`은 G가 이미 넣음. `StreamingAssets/Proto/`(trial·siege·campaign, `View/BattleProto`가 읽음, 06 6.16) 줄 추가 |
| F-26 | 11 Q44 | "F8 시험 의장" → "F8 시험의 장"(코드 문구). 16.5 "성 `castle`"은 이미 `keep`(E에서 고침) |
| 21.2 점검표 | 21.2 | `practice (SwordCombo)` → `practice (SwordDrill)`. "L1 일 — 채집·정찰 … 데모 밖(보이지 않음)"을 두 줄로: 채집 = `reach` + Main3D 성 밖 `outdoor_chop`·`outdoor_mine`·`outdoor_stone_load`, 성 밖 나무·바위, `Active`라 그려진다 / 정찰 = 동작 없음, `Away`라 그리지 않음(09 9.18.3) |
| 02 2.6 | 02 2.6 | 화공 줄 아래 "미구현(계획, 11 Q58): 웨이브 6 야습(돌격대)·웨이브 8 정예 지휘관은 그 적이 데이터에 없다 … 특징 문구만, 일반 웨이브. 야습의 늦게 일어난 대피자 규칙도 미구현(11 Q69)" |

세기: 고친 곳 21곳(02 2·03 5·04 1·07 2·08 3·13 2·16 3·21 2·11 Q44 1). 그 가운데 미구현·기록 표시가 붙은 곳 10곳(02 2.6, 03 사망·이름난·무용·지휘, 13.10 아래 줄, 16.5, 16.12, 16.13 F5(기록 포함), 04 `abilityReady`는 `moveOrder` 사실 고침과 한 줄). 나머지 11곳은 구현·데이터에 맞춘 사실 고침과 가리킴.

## 점검이 틀렸거나 바뀐 것

- F-1: 16.5 129줄 "성 `castle`"은 이미 `keep`이었다(E에서 고침, F-26 마지막 줄도 같음).
- F-4: 점검은 "08을 06 147줄에 맞춘다"였는데, 코드(`Deployment.DefaultPlan`)도 06 147줄과 같다. 봇은 배치를 보내지 않고 러너가 기본 계획으로 확정하므로 `idle` 봇의 배치도 "군인만"이 아니라 모든 주민이다(G가 "확인 못 함"으로 남긴 것을 풀었다).
- F-15: 04의 `self.moveOrder`는 "지금 거짓"이 아니라 구현돼 있다(`MoveSquad` 뒤 참).
- F-18: 점검은 줄 이름만 고치자고 했지만 수리 자체가 구현돼 있지 않다(코드·데이터에 `repair` 없음). 전투마다 성문·성채 체력을 맵 값으로 다시 세우므로 "피해가 다음 웨이브까지 남는다"(06 6.3·6.6)도 지금과 다르다 — Q68 ②에 넣었다.
- F-5: 점검의 기본안("수리 전까지 닫힘")은 반만 맞다. 닫히는 것은 맞고, 수리가 없어 런 끝까지 닫힌다.
- F-16 덧붙임: 망루를 "지어야 열림"(6.2 표)도 짓는 Command가 없어 맵 `towers`가 처음부터 엄폐 칸이다.
- 나머지 F 항목은 06 해당 줄과 데이터·코드를 다시 읽어 점검과 같았다(F-22의 440초 계산 포함).

## 안 고친 것

- 06·14 본문 전부(지시대로). 11 Q67~Q72·Q56 ⑤로 넘김.
- 08 8.9 규칙 8, 6.14 단계 표의 구현 날짜 — 전투 담당 영역(Q67 ③).
- 02 2.8 "대피소" ↔ 06 "성채로 대피" — 용어 결정이 06 쪽과 함께라 Q70 ③에만 적고 02는 안 고침.
- 03 3.12 표의 `DrilledTogether`(데이터·코드 없음) — 03 범위지만 06 6.5 상비 분대(단계 13)와 한 묶음이라 Q68 ③에만 적음.
- 07 7.9 아래 전투 HUD 설계 글머리의 현행/기록 표시 — G-22에서 넘긴 대로 확인 범위 밖(머리 인용만 걸었다).
- 06 6.2 74줄 "MVP 건설 없음(13.10)"이 가리키는 13.10은 이미 16장으로 옮겼다고 적혀 있어 13 쪽은 그대로.
