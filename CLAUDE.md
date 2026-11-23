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
6. 상태를 바꾸는 의미 있는 일은 원인(`causes`)과 함께 `EventLog`에 남긴다. 관계·충성·스트레스·자원 같은 추적 값은 사실 ID를 받는 API로만 바꾼다(`docs/spec/12-causality.md`).
7. AI 행동을 추가·수정할 때는 `docs/spec/04-ai-behavior.md`의 행동 표와 `actions.json`을 함께 고친다. 선택 로직은 데이터, 실행 로직은 코드.
8. 틱 처리 순서(`docs/spec/08-tech-architecture.md` 8.4)나 Command 목록(`docs/spec/07-ui-ux.md` 7.11)을 바꾸면 명세 표를 먼저 고친다.
9. Sim 안에서 `DateTime.Now`, `Guid`, `GetHashCode()` 기반 정렬, 스레드, 정적 가변 상태를 쓰지 않는다(8.5).
10. Sim 기능을 추가하면 EditMode 테스트를 함께 추가한다. 각 명세 문서의 "구현 순서와 완료 기준" 표가 최소 테스트 목록이다.
11. 한 번의 작업은 한 시스템, 한두 파일 범위로 쪼갠다.
12. 특성·직무·행동 ID로 분기하는 코드(`if (trait == "coward")`)를 쓰지 않는다. 효과는 데이터 필드로 표현한다.

## Git

- `main`에 직접 커밋하지 않는다. 브랜치 접두어 `feat/` `fix/` `docs/` `art/` `data/`.
- 작업 브랜치에서 확인한 변경을 `main`에 반영해 사용자가 Main 씬에서 확인할 수 있게 한다. 로컬 반영과 GitHub 반영 여부를 함께 기록한다.
- PR에는 바꾼 이유, 고친 명세 절, EditMode 테스트 결과(통과 수/전체)를 적는다.
- 골든 시드 해시가 바뀌면 PR에 이유를 적고 해시를 갱신한다(8.12).

## 프로젝트

- Unity 6.3 LTS 6000.3.28f1, URP(3D 디오라마 + 옛 2D 비교 경로). 시작 씬 `Assets/Scenes/Main3D.unity`(빌드 0번), 옛 등각 도트 화면은 `Assets/Scenes/Main.unity`(빌드 1번).
- `ProjectSettings/`는 커밋하지 않는다. 예외: `EditorBuildSettings.asset`(빌드 장면 목록)은 장면 목록을 바꿀 때만 커밋한다(2026-11-24 사용자 결정).
- 어셈블리: `Talehold.Sim`(순수 C#)이 `Talehold.Data`(정의·JSON·저장 DTO, Newtonsoft)를 참조하고, `Talehold.View`(MonoBehaviour)가 둘 다 참조한다. Sim은 Newtonsoft를 모른다. 테스트는 `Talehold.Tests.EditMode`.
- 게임 데이터: `Assets/StreamingAssets/Data/*.json`
- 목표 폴더 구조: `docs/spec/08-tech-architecture.md` 8.3
- Unity 에디터가 열려 있으면 배치모드 실행이 프로젝트 잠금 때문에 실패한다. 테스트 전에 에디터를 닫는다.

## 이어받기·팀 분담

- 새 대화·다른 에이전트는 `docs/handoff/codex-handoff.md`(지금 상태·다음 할 일·도구·에셋 만드는 법)를 먼저 읽는다. 3D 화면 작업 기록은 `docs/art/main3d.md`.
- 팀은 2명이다. 전투(스킬·조작·전투 중 상호작용·전투 표시)와 14 캠페인 시나리오는 다른 팀원 몫이라 직접 고치지 않고 `docs/spec/11-open-questions.md`에 제안으로 남긴다.

## 테스트 실행

```bash
"C:/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Unity.exe" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults TestResults.xml -logFile -
```

결과는 `TestResults.xml`(NUnit 형식). 새 `.cs`/`.asmdef`를 추가하면 Unity가 `.meta`를 만들므로 함께 커밋한다.
