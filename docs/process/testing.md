# 검증: 테스트·측정·캡처

무엇을 언제 돌리는지는 `pipeline.md` 4단계 표에 있다. 이 문서는 **어떻게** 돌리는지와 함정을 적는다. 지금의 통과 수와 골든 해시는 `docs/status/STATUS.md`에 있다.

## 0. 먼저 알 것

- **Unity 에디터가 프로젝트 폴더를 열고 있으면 그 폴더에서 배치모드는 실패한다**(프로젝트 잠금). `Tools/agent/unity.py`가 `Temp/UnityLockfile`을 보고 미리 알려 준다.
  - 사용자에게 에디터를 닫아 달라고 하거나, 다른 워크트리에서 돌린다(워크트리는 폴더가 달라 잠기지 않는다. 다만 처음에는 에셋 임포트로 오래 걸린다).
  - `tasklist`에 보이는 `Unity.exe`가 모두 에디터는 아니다. Unity Hub 도우미도 같은 이름이다.
- Unity Hub는 unity.com 일반 설치판이어야 한다. Microsoft Store·winget(MSIX) 판은 배치모드가 라이선스를 찾지 못한다.
- Unity 실행 파일이 기본 위치가 아니면 환경 변수 `TALEHOLD_UNITY`에 경로를 넣는다.
- 결과 파일은 저장소 밖 임시 폴더에 둔다. 저장소 루트에 `TestResults*.xml`·로그를 남기지 않는다.

## 0.5 빠른 고리 (Unity 에디터 없이, 수십 초~3분)

```bash
python Tools/agent/fast.py test [--filter 이름]                  # Sim·View 모델 테스트 909개, 약 4분 (필터 하나 약 35초)
python Tools/agent/fast.py headless --seeds 4 --days 7           # 약 20초
python Tools/agent/fast.py excluded [--view]                     # Unity에서만 도는 테스트 파일(과 View 파일)과 이유
```

- Data·Sim, Unity에 기대지 않는 View 파일(View 모델), Unity에 기대지 않는 테스트를 dotnet SDK로 컴파일하고 Unity 에디터가 쓰는 64비트 Mono 런타임으로 돌린다. 에디터가 열려 있어도 된다.
- 무엇이 드는지는 `fast.py`가 파일마다 규칙으로 정한다. View 파일 133개 가운데 29개, 테스트 파일 160개 가운데 116개가 든다(2026-12-05).
- View 모델을 빠른 고리에 태우려면: 모델을 자기 파일에 두고, `using UnityEngine`(·`TMPro`·`UnityEngine.UI`) 없이, Unity에 기대는 클래스(MonoBehaviour, `GameHud`, `Main3DConfig` 등)를 참조하지 않게 쓴다. 테스트도 그 모델만 쓰면 저절로 든다. 규칙은 `Tools/fastloop/README.md` "View 모델".
- 한계: Unity 전용 View·에디터 도구·Unity 직렬화·장면은 보지 않는다(테스트 파일 44개 제외). **최종 판정은 2절 EditMode다.** PR에는 "Fast N/M"과 "EditMode N/M"을 나눠 적는다.
- `--runtime core`(dotnet)는 더 빠르지만 실수 끝자리가 Unity와 달라 골든 해시가 맞지 않는다. 자세한 것은 `Tools/fastloop/README.md`.

## 1. 규칙 검사 (몇 초)

```bash
python Tools/agent/check_rules.py            # 브랜치에서 바꾼 파일
python Tools/agent/check_rules.py --staged   # 커밋 전: 스테이징한 것 + 브랜치·금지 경로
python Tools/agent/check_rules.py --all      # 저장소 전체
```

잡는 것: Sim·Data의 금지 API(UnityEngine, Newtonsoft, `System.Random`, `DateTime.Now`, `Guid.NewGuid`, 스레드, 실제 시간), 데이터 JSON 문법, 짝 없는 `.meta`, 커밋 금지 경로, `main` 직접 커밋.

잡지 못하는 것: 매직 넘버, ID 분기, 순회 순서 의존, 원인 없는 상태 변경, 문자열 키 누락. 이것들은 테스트와 리뷰가 맡는다. 통과했다고 EditMode를 건너뛰지 않는다.

Claude Code에서는 훅이 편집 직후와 커밋 직전에 같은 검사를 자동으로 돌린다(`.claude/settings.json`).

사건 데이터(스토리렛·상호작용·동기·기억)를 바꿨으면 사건 고리 검사도 돌린다(몇 초, 엑셀을 건드리지 않는다. 17.7):

```bash
python docs/design/tools/build_event_dictionary.py --check [--json 경로] [--measure docs/design/event-measure.json]
```

끝 코드 1이면 새 문제가 있거나 기준 목록(`docs/design/tools/event-loop-baseline.json`)의 줄이 낡았다. 문제를 고치거나, 알고 남기는 문제면 기준 목록에 한 줄 더한다. 도구를 고쳤으면 `--selftest`도 돌린다.

## 2. EditMode 테스트

```bash
python Tools/agent/unity.py test                      # 전체, 6~8분
python Tools/agent/unity.py test --filter GoldenSeed  # 이름으로 거르기
python Tools/agent/unity.py summary 경로/TestResults.xml
```

- 전체는 백그라운드로 돌리고, 그동안 다른 일을 한다.
- 끝나면 "EditMode N/M 통과 (실패 x, 건너뜀 y)" 한 줄이 나온다. PR에 그대로 적는다.
- 결과 XML이 생기지 않으면 컴파일 오류다. 도우미가 로그에서 `error CS` 줄을 뽑아 준다.
- 로그가 오래 멈추면 에셋 인덱싱 중일 수 있다. 10분 넘게 변화가 없으면 프로세스를 끄고 다시 돌린다.
- 에디터에서 볼 때: Window → General → Test Runner → EditMode → Run All.

### 테스트 쓰는 법 (08 8.12)

- 이름은 `시스템_조건_기대` (예: `Payroll_TreasuryShort_PaysProRata`).
- 필요한 정의만 인라인 JSON으로 만들어 쓴다. 같은 시스템의 기존 테스트가 세계를 만드는 방식을 먼저 보고 따른다. 실제 `StreamingAssets` 데이터에 기대는 테스트는 되도록 늘리지 않는다(데이터를 조정할 때마다 깨진다).
- 버그 수정은 버그를 재현하는 테스트를 먼저 쓴다.
- 같은 시드 두 번, 저장 → 불러오기 뒤 이어 돌리기가 같은 해시인지 보는 결정론 테스트를 깨지 않는다.

### 짧은 진단

로직이 왜 그렇게 도는지 볼 때는 임시 EditMode 테스트(`TempXxxDiagTests.cs`)를 쓰고 결과를 `Assert.Fail` 메시지로 낸다. **커밋하지 않고 지운다**(커밋 전 검사가 이름으로 막는다).

## 3. 골든 시드

고정 시드 3개로 10일을 돌린 상태 해시가 `Assets/Talehold/Tests/EditMode/GoldenSeedTests.cs`의 표에 있다. Sim 결과가 조금이라도 바뀌면 실패하고, 실패 메시지가 새 해시를 알려 준다.

해시가 바뀌었을 때:
1. **의도한 변화인가?** 규칙·수치·처리 순서를 바꿨다면 바뀌는 것이 정상이다. View·문서·도구만 바꿨는데 바뀌었다면 결정론을 깬 것이다. 원인을 찾는다(순회 순서, `Rng` 스트림을 건너뜀, 정적 상태).
2. 의도했으면 표의 해시와 그 위 주석(바뀐 이유 한 줄)을 고친다.
3. PR 본문에 시드별 옛 값 → 새 값과 이유를 적는다.
4. `docs/status/STATUS.md`의 해시를 갱신한다.

## 4. 헤드리스 측정 (08 8.9)

화면 없이 봇이 성주 대신 Command를 보내며 여러 시드를 돌린다. "재미있는 일이 실제로 일어나는가"를 재는 도구다.

```bash
python Tools/agent/unity.py headless --seeds 4 --days 7              # 진단, 30초 안팎
python Tools/agent/unity.py headless --seeds 20 --days 30 --bot basic  # 균형, 수 분
python Tools/agent/unity.py headless --seeds 20 --days 90 --campaign first_winter
```

- 결과 폴더에 `summary.md`(지표별 평균·중앙·최소·최대)와 `runs.csv`(시드별 한 줄)가 생긴다.
- 봇: `idle`(아무것도 안 함, 하한선) · `basic`(모든 균형 목표의 기준) · `builder`(공사 측정) · `lever_all`(`basic` + 날마다 성주의 식탁, 24.15). 봇 규칙은 08 8.9. 빠른 고리에서는 `python Tools/agent/fast.py headless --bot lever_all --campaign demo --seeds 20 --days 20 --jobs 4`.
- **작게 먼저, 크게는 백그라운드로.** 진단은 4시드 × 7일로 방향을 본 뒤 20시드 × 30일로 확인한다.
- 균형에 닿는 변경은 **바꾸기 전과 후를 같은 조건으로** 돌려 나란히 적는다. 표로 PR에 넣는다.
- 목표 값은 명세에 있다(예: 사망 2~4명/런 03 3.9, 첫 체불 25~45일 13.13). 목표를 벗어나면 숨기지 않고 11에 질문으로 올린다.
- 새 손잡이(Command)를 만들었는데 봇이 쓰지 않으면 측정에 드러나지 않는다. 봇 규칙을 함께 본다.

## 5. 화면 확인

View·UI·3D를 바꿨으면 눈으로 본다. 두 가지 방법이 있다.

**에디터에서 직접**: `Assets/Scenes/Main3D.unity`를 열고 새 판을 시작한다. 무엇을 봤고 무엇을 보지 못했는지 적는다.

**배치모드 캡처**:
```bash
"<Unity>" -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.SnapshotMain3D -protoOut <폴더> [-noBuild] [-ticks N] [-stageMind] [-stageInjury] -logFile <로그>
```
- **캡처 전에 세이브를 잠시 뺀다.** `%USERPROFILE%/AppData/LocalLow/Talehold/Talehold/Saves/run.json`을 임시 폴더로 복사 → 지움 → 캡처 → 되돌림 → `cmp`로 같은지 확인. 빼지 않으면 사용자의 진행 중인 판이 찍히거나 덮인다. **되돌리기까지가 캡처 작업이다.**
- 배치 캡처에는 프레임 시간이 없다. 방향·클립 전환이 실제 플레이와 다를 수 있고 말풍선이 오래 남아 보일 수 있다. 캡처로 확인한 범위를 적는다.
- 연출 옵션(`-stageInjury` 등)으로 만든 장면은 "연출한 장면"이라고 밝힌다. 자연스럽게 일어난 것처럼 쓰지 않는다.

에디터 메뉴의 도구는 `Talehold/` 아래에 있다(Headless Run, Main3D/스냅샷·리그 점검·장면 만들기, Art/Reimport Art·Anchor Picker 등).

## 5.5 빌드와 실행 확인

제출물은 실행 파일이다(10.5). 빌드가 되는지와 그 빌드가 켜지는지를 따로 본다.

```bash
python Tools/agent/unity.py build                  # Builds/Talehold/Talehold.exe (처음 약 3분, 약 1GB)
python Tools/agent/unity.py build --out 폴더 [--dev]
python Tools/agent/unity.py smoke                  # 그 실행 파일을 띄워 시작 화면과 새 판을 찍는다 (약 40초)
python Tools/agent/unity.py smoke --exe 폴더/Talehold.exe --out 결과폴더
python Tools/agent/unity.py smoke --size 1920x1080   # 발표 화면 크기로 찍는다
```

- `build`는 빌드 설정에 켜 둔 장면을 그 순서로 담는다(0번이 `Main3D`). 결과 폴더의 `build-report.txt`에 결과·크기·장면·커밋이 남는다. `Builds/`는 git이 무시한다. `*_DoNotShip` 폴더는 제출물에 넣지 않는다.
- `smoke`는 게임을 두 번 띄운다. 한 번은 시작 화면(`front_menu.png`), 한 번은 새 판(`build_default`·`smoke_village`·`smoke_resident`·`smoke_info`·`smoke_resident_inside`·`smoke_resident_deselect`·`smoke_night`)이다. `smoke_resident_inside`는 건물 안 주민을 고르기만 한 장면(지붕이 걷혀야 한다), `smoke_resident_deselect`는 선택을 푼 직후(닫혀야 한다)다. 주민의 칸·건물·열림은 로그의 `[SmokeShot]` 줄에 남는다. 그림은 `Main3DAutoShot`이 찍고 게임이 스스로 꺼진다. 그림이 빠졌거나, 로그에 예외가 있거나, 240초 안에 끝나지 않으면 실패다(끝 코드 1).
- **`smoke`는 사용자의 저장을 지킨다.** 띄우기 전에 `Saves`·`profile.json`·`settings.json`·`chronicles`를 복사하고 이름을 바꿔 떼어 둔다(`*.before-smoke`). 끝나면 실행이 만든 것을 결과 폴더로 옮기고, 이름을 되돌리고, 해시로 견준다. 화면 크기 같은 레지스트리 값도 되돌린다. 그래서 게임은 처음 켠 컴퓨터와 같은 상태로 뜬다. `[되돌리지 못함]`이 나오면 아무것도 지우지 말고 사용자에게 알린다.
- 빌드한 게임을 손으로 띄울 때는 이 보호가 없다(`Talehold.exe -main3dShot 폴더`도 그렇다). 5절처럼 세이브를 먼저 뺀다.
- 게임이나 Unity 에디터(`Unity.exe`)가 떠 있으면 `smoke`는 돌지 않는다. 같은 저장 폴더를 쓰기 때문이다. 에디터에서 게임을 돌리는 중이 아닌 것을 확인했으면 `--editor-ok`를 붙인다. 창이 화면에 40초쯤 뜬다(1280×720). 사용자가 컴퓨터를 쓰는 중이면 먼저 알린다.
- 그림 크기는 `--size 가로x세로`로 정한다(기본 `1280x720`). 발표 화면은 1920×1080이다. 글자 크기와 농도는 그 크기의 그림으로 판정한다(작은 그림에서는 보통 굵기 글자가 실제보다 옅게 찍힌다). 기본이 아닌 크기는 테두리 없는 창으로 뜬다(테두리 있는 창은 모니터의 작업 영역보다 커지지 못한다). 그림 크기가 `--size`와 다르면 실패다. `--fullscreen`과 함께 쓰지 않는다. 모니터보다 큰 크기는 쓰지 않는다.
- 긴 캡처 묶음은 `--mode full`, 다른 묶음은 `--mode full --flag=-main3dShotWhy`처럼 넘긴다(묶음 목록은 `Main3DAutoShot.cs`). 긴 묶음은 23장 뒤로 다시 맞추지 않아서 그림이 빠질 수 있다.
- 꼭 나와야 하는 그림을 정해 둔 묶음은 `--mode`로 고른다(`unity.py`의 `SHOT_MODES`). 빠진 그림이 있으면 실패다.

| `--mode` | 넘기는 인자 | 꼭 나와야 하는 그림 |
|---|---|---|
| `front` | `-main3dShotFront` | `front_menu` |
| `smoke` | `-main3dShotSmoke` | `build_default` · `smoke_village` · `smoke_night` |
| `full` | (없음) | `build_default` · `build_night` |
| `lord` | `-main3dShotLord` | `lord_strip` · `lord_picker` · `lord_picker_reject` · `lord_picker_unavailable` · `lord_strip_booked` · `lord_dinner_seated` · `lord_dinner_info` (성주의 하루 띠와 식탁, 07 7.17) |
- 캡처로 본 것은 "켜진다, 그려진다"까지다. 조작, 소리, 오래 돌렸을 때는 사람이 본다.

## 6. 보고하는 법

- 돌린 것: 명령, 조건(시드·일수·봇), 결과 숫자.
- 본 것: 화면에서 직접 확인한 항목.
- **보지 못한 것**: 돌리지 못한 검증과 이유, 테스트로만 확인하고 화면에서는 보지 않은 것.

"아마 될 것이다"는 확인이 아니다. 확인하지 않았으면 그렇게 적는다.
