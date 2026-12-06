---
paths:
  - "Assets/Talehold/View/**/*.cs"
  - "Assets/Talehold/Proto/**/*.cs"
---

# View 규칙 (`Talehold.View`)

화면은 Sim을 **보여 줄 뿐**이다. 근거는 명세 07, 08 8.2, 09 9.0.

## 경계

- View는 Sim 상태를 읽기만 한다. 바꾸려면 `Command`를 보낸다. Sim 객체의 필드를 직접 고치지 않는다.
- 게임 규칙을 View에서 다시 계산하지 않는다. 필요한 값이 Sim에 없으면 Sim 쪽에 읽기용 질의를 더한다. 화면용 계산은 순수 클래스(모델)로 빼서 EditMode에서 시험한다(`HudModels`, `FacilityBoardModel`처럼).
- 모델 파일은 `using UnityEngine` 없이, Unity에 기대는 클래스(MonoBehaviour·`GameHud`·`Main3DConfig` 등)를 참조하지 않게 자기 파일에 쓴다. 그러면 빠른 고리(`fast.py test`)가 저절로 그 모델과 테스트를 돌린다(`Tools/fastloop/README.md` "View 모델").
- 화면에 맞추려고 Sim 규칙이나 타이밍을 바꾸지 않는다. 실제 직무와 무관한 반복 동작을 "일하는 중"으로 보이게 하지 않는다.
- 무작위 연출이 필요하면 View 안에서만 쓰고 Sim 결과에 영향을 주지 않게 한다. Sim의 `Rng`를 View에서 뽑지 않는다(결정론이 깨진다).

## 매 프레임 코드 (`Update`, `LateUpdate`, `Refresh`)

GC 끊김의 원인이었다. 아래를 쓰지 않는다.
- LINQ, 값을 붙잡는 람다, `ToList`/`ToArray`, 인터페이스를 통한 `foreach`, 문자열 이어 붙이기.
- 대신 미리 만든 리스트를 재사용하고, 값이 바뀔 때만 텍스트를 다시 만든다.

## 표시

- 화면 글자는 전부 문자열 키로(`strings/ko.json`, 또는 나눠 둔 `strings/ko/*.json`). 코드에 한글 문장을 박지 않는다. 조사는 조사 처리기를 쓴다(07 7.12).
- 상태는 라벨 + 막대로 보이고, 정확한 수치는 툴팁과 "[왜?]"에 둔다.
- 사실은 늘 보이고, 예상은 정보 난이도만큼만 보인다(06 6.5, 07 7.5).
- 3D 보기 규칙(클립 대응, 모델 보정, 조립 건물 양식)은 `view3d.json`에 둔다. 코드에 모델별 예외를 쌓지 않는다.
- UI는 uGUI다. 관리 창을 열면 자동 일시정지한다.

## 영역

- `View/Battle`, `View/BattleProto`는 전투 담당 영역이다. 생활 화면을 가리는 등 문제가 있으면 고치지 말고 11에 제안한다.
- `Assets/Scenes/Main3D.unity`는 한 번에 한 사람만 고친다. 기능은 코드·프리팹으로 만들고 장면에는 끼우기만 한다.
- `Proto/`는 실험이다. 실험 코드가 `Main3D` 경로를 바꾸지 않게 한다.

## 확인

- View를 바꿨으면 눈으로 본다: 에디터에서 `Main3D` 새 판, 또는 배치 캡처(`docs/process/testing.md` 5절). 캡처 전 세이브 백업을 잊지 않는다.
- PR에 본 것과 보지 못한 것을 나눠 적는다.
