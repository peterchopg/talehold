# CLAUDE.md — Talehold 작업 규칙

이 저장소는 Unity + C#으로 만드는 사회 시뮬레이션 디펜스 게임 Talehold다. 명세는 `docs/spec/`에 있다.

## 원칙

1. `docs/spec/`이 진실의 원천이다. 명세와 다르게 구현해야 하면 **명세를 먼저 고치고** 구현한다.
2. 설계 판단이 애매하면 `docs/spec/01-vision.md`의 디자인 필러(P1 설명 가능한 인과 > P2 창발 > P3 조건을 설계하는 성주 > P4 실패도 이야기) 순서로 결정한다.

## 코드 규칙

1. `Talehold.Sim` 어셈블리는 `UnityEngine`을 참조하지 않는다(asmdef `noEngineReferences: true`). 시뮬레이션은 순수 C#.
2. View는 Sim 상태를 읽기만 한다. 상태 변경은 반드시 `Command`를 통해 Sim에 전달한다.
3. 무작위는 반드시 `Rng`의 용도별 스트림(AI, Social, Events, Combat, Generation)을 거친다. `System.Random`, `UnityEngine.Random` 직접 사용 금지.
4. `Dictionary` 순회 순서에 의존하지 않는다. 처리 순서가 결과에 영향을 주면 ID 순으로 정렬한다.
5. 게임 규칙과 수치는 `StreamingAssets/Data/*.json`에 둔다. 코드에 매직 넘버를 두지 않는다.
6. 상태를 바꾸는 의미 있는 일은 원인(`causes`)과 함께 `EventLog`에 남긴다.
7. Sim 기능을 추가하면 EditMode 테스트를 함께 추가한다.
8. 한 번의 작업은 한 시스템, 한두 파일 범위로 쪼갠다.

## 폴더 구조 (예정)

`docs/spec/08-tech-architecture.md` 8.3 참조.
