# Talehold

쿼터뷰 요새에서 개성 있는 캐릭터들이 스스로 살아가는 모습을 지켜보며, 성주로서 그들이 살아갈 조건을 설계하고, 정해진 날마다 몰려오는 적을 막아내는 **사회 시뮬레이션 + 디펜스 전략 시뮬레이션 + 로그라이크** 게임.

> 플레이어는 세계를 통제하려 하지만, 세계는 플레이어의 뜻대로만 움직이지 않는다. 그럼에도 플레이어는 자신이 만든 세계에 책임을 진다.

## 문서

- [게임 명세서](docs/spec/README.md) — 비전, 게임 구조, 캐릭터, AI, 디펜스, UI, 기술, 아트, 로드맵
- [CLAUDE.md](CLAUDE.md) — 작업 헌법: 판단 기준, 불변 규칙, 무엇을 할 때 무엇을 읽는지 (사람과 AI 모두)
- [지금 상태](docs/status/STATUS.md) — 일정, 기준 값, 열린 PR, 다음 할 일
- [작업 파이프라인](docs/process/pipeline.md) — 착수 → 명세 → 계획 → 구현 → 검증 → PR → 머지 → 마무리
- [문서 지도](docs/README.md) — 어떤 문서가 무엇의 원천인지

## 개발 환경

| 항목 | 버전 |
|------|------|
| 엔진 | Unity 6.3 LTS **6000.3.28f1** (`ProjectSettings/ProjectVersion.txt`) |
| 렌더 | URP 2D |
| 언어 | C# |
| 버전 관리 | Git + Git LFS |

### 처음 받을 때

```bash
git lfs install
git clone https://github.com/peterchopg/talehold.git
```

Unity Hub에서 **Add → 이 저장소 폴더**를 열면 된다. 시작 씬은 `Assets/Scenes/Main3D.unity`(칠한 3D 디오라마)다. 옛 등각 도트 화면은 `Assets/Scenes/Main.unity`.

> Unity Hub는 unity.com의 일반 설치판을 권장한다. Microsoft Store/winget(MSIX) 버전은 라이선스 정보를 앱 전용 공간에 저장해서 명령줄(배치모드) 테스트가 라이선스를 찾지 못한다.

### 코드 구조

| 어셈블리 | 위치 | 역할 |
|----------|------|------|
| `Talehold.Sim` | `Assets/Talehold/Sim` | 시뮬레이션 (순수 C#, UnityEngine 참조 금지) |
| `Talehold.Data` | `Assets/Talehold/Data` | JSON 정의와 로더 |
| `Talehold.View` | `Assets/Talehold/View` | 화면, 입력, UI (MonoBehaviour) |
| `Talehold.Tests.EditMode` | `Assets/Talehold/Tests/EditMode` | EditMode 테스트 |

게임 데이터(JSON)는 `Assets/StreamingAssets/Data/`에 둔다.

### 테스트

Unity 에디터: **Window → General → Test Runner → EditMode → Run All**

명령줄:

```bash
"C:/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Unity.exe" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults TestResults.xml
```

## 일정

| 마일스톤 | 시기 |
|----------|------|
| 중간발표 | 2026년 12월 중순 |
| 최종발표 | 2027년 1월 중순 |

세부 일정은 [로드맵](docs/spec/10-roadmap.md) 참조.
