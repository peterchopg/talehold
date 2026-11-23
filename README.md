# Talehold

쿼터뷰 요새에서 개성 있는 캐릭터들이 스스로 살아가는 모습을 지켜보며, 성주로서 그들이 살아갈 조건을 설계하고, 정해진 날마다 몰려오는 적을 막아내는 **사회 시뮬레이션 + 디펜스 전략 시뮬레이션 + 로그라이크** 게임.

> 플레이어는 세계를 통제하려 하지만, 세계는 플레이어의 뜻대로만 움직이지 않는다. 그럼에도 플레이어는 자신이 만든 세계에 책임을 진다.

## 문서

- [게임 명세서](docs/spec/README.md) — 비전, 게임 구조, 캐릭터, AI, 디펜스, UI, 기술, 아트, 로드맵
- [CLAUDE.md](CLAUDE.md) — AI 코딩 도구와 함께 작업할 때의 규칙

## 개발 환경

| 항목 | 버전 |
|------|------|
| 엔진 | Unity 6.3 LTS **6000.3.28f1** (`ProjectSettings/ProjectVersion.txt`) |
| 렌더 | URP 3D · 기존 도트 비교 화면 |
| 언어 | C# |
| 버전 관리 | Git + Git LFS |

### 처음 받을 때

```bash
git lfs install
git clone https://github.com/peterchopg/talehold.git
```

Unity Hub에서 **Add → 이 저장소 폴더**를 열면 된다. 시작 씬은 `Assets/Scenes/Main.unity`다. Play에서 WASD로 이동하고 Q/E로 회전하며 휠로 줌을 바꾼다. 주민을 클릭하면 실제 시뮬레이션의 정보를 볼 수 있다. `SettlementArt`가 주민 원형과 모델·재질·모션을 연결한다.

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
