# 빠른 고리 (fastloop)

Unity 에디터를 띄우지 않고 Sim 테스트와 헤드리스를 돌리는 검증 고리다. 여러 에이전트가 각자 워크트리에서 동시에 돌릴 수 있다.

- `Talehold.Data`·`Talehold.Sim`은 순수 C#이다. dotnet SDK로 그대로 컴파일한다(소스는 복사하지 않고 `Assets/` 아래를 링크로 읽는다).
- `Talehold.View` 가운데 Unity에 기대지 않는 파일(**View 모델**: 피드, 연대기 장, 주민 정보, 직무판 모델 등)만 골라 컴파일한다(아래 "View 모델").
- EditMode 테스트 가운데 Unity에 기대지 않는 파일만 골라 컴파일한다. 고르는 일은 스크립트가 규칙으로 한다.
- 실행은 **Unity 에디터가 쓰는 64비트 Mono 런타임**(`Editor/Data/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll`)으로 한다. 에디터와 실수 계산이 같아 골든 해시가 Unity 값과 맞는다(아래 "런타임").

## 돌리는 법

저장소 루트에서:

```bash
python Tools/agent/fast.py test                      # 빌드 + 테스트 전체
python Tools/agent/fast.py test --filter GoldenSeed  # 전체 이름 정규식으로 거르기
python Tools/agent/fast.py test --serial             # 테스트 클래스를 나란히 돌리지 않는다
python Tools/agent/fast.py test --runtime core       # dotnet(CoreCLR)으로. 더 빠르지만 Unity와 실수 끝자리가 다르다
python Tools/agent/fast.py excluded                  # Unity에서만 도는 테스트 파일과 이유 (--included: 포함 목록도, --view: Unity 전용 View 파일과 이유도)
python Tools/agent/fast.py headless --seeds 4 --days 7
python Tools/agent/fast.py headless --seeds 20 --days 30 --bot basic [--campaign 이름|none] [--facts] [--out 폴더] [--jobs N]
python Tools/agent/fast.py unity-types               # Unity 형식 이름 목록 다시 만들기 (Unity 버전을 올렸을 때)
```

출력은 `Fast N/M 통과 (실패 x, 건너뜀 y) · t초 · Mono 64비트` 한 줄과 실패 목록이다. 컴파일 오류면 `error CS` 줄을 보여 준다. 끝 코드는 0 통과, 1 실패 있음, 2 실행 못 함.

잰 시간(2026-12-05, 12코어 Windows 10, 테스트 727개, 64비트 Mono):

| 일 | 시간 |
|---|---|
| 전체 테스트 | 약 3분 (다른 일이 없을 때 177초, Unity EditMode가 같은 PC에서 함께 돌 때 180~202초. 빌드는 3~5초) |
| `--filter GoldenSeed` | 약 36초 |
| `--runtime core` 전체 | 약 53초 |
| 헤드리스 4시드 × 7일 (나란히) | 약 22초 (차례로 돌리면 49초) |

테스트 시간은 가장 느린 테스트 클래스(스토리렛 20일 런 등)가 정한다. 클래스 안의 테스트는 차례로 돈다.

View 모델을 넣은 뒤(2026-12-05, `v2` `795d6a3`, 같은 PC): 전체 테스트 753개 241초 → 909개 256초(+15초). 빌드 6초 → 8초.

## 구조

| 프로젝트 | 대상 | 하는 일 |
|---|---|---|
| `Talehold.Data` | netstandard2.1 | `Assets/Talehold/Data/**/*.cs`. Newtonsoft.Json 13.0.2(Unity 패키지 `com.unity.nuget.newtonsoft-json` 3.2.1과 같은 판). Newtonsoft는 `PrivateAssets=compile`이라 Sim·테스트 컴파일에 새지 않는다(Unity asmdef와 같다) |
| `Talehold.Sim` | netstandard2.1 | `Assets/Talehold/Sim/**/*.cs`. Data만 참조 |
| `Talehold.View` | netstandard2.1 | `Assets/Talehold/View` 가운데 View 모델만. 목록은 `fast.py`가 만든 `view-models.props`(산출물 폴더). Data·Sim만 참조하고 대역은 참조하지 않는다. 어셈블리 이름은 asmdef와 같다 |
| `UnityShim` | netstandard2.1 | UnityEngine 대역. 테스트만 참조한다 |
| `Talehold.Tests.EditMode` | netstandard2.1 + net10.0 | 테스트 링크. Data·Sim·View(모델)·대역을 참조. 어셈블리 이름이 asmdef와 같아 Sim의 `InternalsVisibleTo`가 그대로 통한다. `UNITY_INCLUDE_TESTS` 정의 |
| `MonoRunner` | netstandard2.1 실행 dll | NUnit 프레임워크 안의 `NUnitTestAssemblyRunner`로 테스트를 돌려 결과를 TSV로 쓴다. Unity의 Mono가 돌린다 |
| `Headless` | netstandard2.1 + net10.0 실행 | Unity 껍데기 `HeadlessRunner.cs`를 다시 쓴 콘솔 |
| `unity_mono_host.py` | 파이썬 스크립트 | Unity의 64비트 Mono 런타임 DLL을 불러 `mono_main`을 부른다. `mono` 명령과 같은 인자를 받는다. `fast.py`가 테스트와 헤드리스를 이것으로 돌린다 |

공통 설정(`Directory.Build.props`)은 Unity 컴파일러에 맞춘다: C# 9.0, nullable 끔, unsafe 끔(asmdef `allowUnsafeCode: false`), 결정적 컴파일(ProjectSettings `useDeterministicCompilation: 1`), Unity가 끄는 경고(CS0169·CS0414·CS0649) 끔. asmdef의 `defineConstraints`·`versionDefines`는 Data·Sim에 없다. API 수준은 ProjectSettings `apiCompatibilityLevel: 6`(.NET Standard 2.1)에 맞춰 netstandard2.1이다.

빌드 산출물(bin·obj·결과)은 `%TEMP%\talehold-fastloop\<워크트리 경로 해시>\`에 둔다. 저장소 안에는 아무것도 생기지 않는다. 워크트리마다 폴더가 달라 동시에 돌려도 섞이지 않는다. 헤드리스 결과는 따로 `%TEMP%\talehold\fast-headless-<시각>\`(또는 `--out`)에 쓴다.

## 포함·제외 규칙

`fast.py`가 테스트 파일마다 주석과 문자열을 걷어 낸 코드를 보고 판정한다. 목록은 손으로 고치지 않는다. 새 테스트 파일도 저절로 판정된다.

1. `Talehold.Tools`·`Talehold.Proto`·`UnityEditor`가 보이면 뺀다.
2. `Talehold.View`를 쓰면, Unity 전용 View 형식(아래 "View 모델"에서 빠진 파일이 namespace 바로 아래 선언한 형식) 이름이 보이거나 `using`한 `Talehold.View.*` 이름공간에 View 모델이 하나도 없으면 뺀다.
3. `UnityEngine.하위이름`을 쓰는데 대역에 없으면 뺀다(`UnityEngine.UI`, `UnityEngine.HumanBodyBones` 등).
4. `using UnityEngine;` 아래에서 Unity 형식 이름(`unity-engine-types.txt`, 719개)을 형식 자리에 쓰면 뺀다. 단 대역에 있는 형식, 게임(Data·Sim·View)·테스트 소스가 선언한 형식, 그 파일이 선언한 메서드·필드 이름(예: `Grid(...)` 도우미)은 형식으로 치지 않는다. `.Material`처럼 멤버 접근이나 `Rect = ...` 초기화는 형식이 아니다.
5. 대역 형식이라도 대역에 없는 멤버를 쓰면 뺀다(예: `Mathf.Clamp`).

판정이 틀려 Unity 형식을 쓴 파일이 들어오면 빌드가 `error CS0246` 등으로 멈춘다. 숨기지 않는다. 그때는 `unity-types`로 목록을 다시 만들거나 규칙을 고친다.

지금(2026-12-05, `v2` `795d6a3`): 160개 파일 가운데 116개 포함, 44개 제외. 제외된 44개는 모두 Unity 전용 View 형식을 쓴다(그 가운데 24개는 테스트 파일 자체도 Unity 형식을 쓰고, 20개는 View 형식만 걸린다).

## View 모델

`Assets/Talehold/View/**/*.cs`도 `fast.py`가 파일마다 판정한다. 목록은 손으로 고치지 않는다. 새 View 모델 파일은 저절로 들어오고, Unity에 기대게 되면 저절로 빠진다.

1. `UnityEngine`·`UnityEditor`·`TMPro`·`Unity.*`·`Newtonsoft`를 `using`하거나 이름으로 쓰면, 또는 `#if UNITY_…` 전처리 기호를 쓰면 Unity 전용이다.
2. Unity 전용 파일이 namespace 바로 아래 선언한 형식 이름을 쓰면 Unity 전용이다. 이름으로만 본다. 같은 이름의 다른 형식이어도 보수적으로 뺀다. 같은 형식의 `partial` 조각 하나라도 Unity 전용이면 모두 뺀다.
3. `using`한 `Talehold.View.*` 이름공간에 View 모델이 하나도 없으면 Unity 전용이다.
4. 2·3을 더 바뀌지 않을 때까지 되풀이한다.

`Talehold.View` 프로젝트는 대역을 참조하지 않는다. 판정이 틀려 Unity에 기대는 파일이 들어오면 컴파일 오류로 멈춘다. 판정 규칙이 놓치는 것: 이름을 쓰지 않고 부르는 확장 메서드. 이것도 컴파일 오류로 드러난다.

지금(2026-12-05, `v2` `795d6a3`): View 파일 133개 가운데 겉보기 순수(1번에 걸리지 않음) 31개, View 모델 29개, Unity 전용 104개. 겉보기 순수인데 빠진 둘은 `OpeningModel`(Unity 전용 `PlayerProfile`·`OpeningMap`을 씀)과 `TopBar`(`PhasePanel.ReportText`를 씀)다.

**View 모델을 빠른 고리에 태우려면** 파일을 이렇게 쓴다.
- `using UnityEngine`·`TMPro`·`UnityEngine.UI` 없이 쓴다. `Mathf` 대신 `System.Math`, `Color`·`Vector3` 대신 숫자나 자체 구조체로 낸다(Unity 형식으로 바꾸는 일은 화면 쪽 MonoBehaviour가 한다).
- Unity에 기대는 클래스(MonoBehaviour, `GameHud`, `PhasePanel`, `Main3DConfig` 등)를 참조하지 않는다. 그런 클래스의 정적 메서드에 판단을 두지 말고 모델 클래스로 뺀다.
- 모델은 자기 파일에 둔다. Unity 전용 파일 안에 함께 선언한 형식(예: `GameHud.Guide.cs`의 `GuideModel`)은 그 파일과 함께 빠진다.
- 확인: `python Tools/agent/fast.py excluded --view`.

## 대역 (UnityShim)

`UnityShim/UnityEngineShim.cs` 한 파일이다. 여기 있는 public static 멤버만 "대역 있음"으로 친다(`fast.py`가 이 파일을 읽는다).

| 대역 | 동작 | 쓰는 곳 |
|---|---|---|
| `Application.streamingAssetsPath` | `<저장소>/Assets/StreamingAssets` ('/' 구분) | 테스트의 데이터 읽기 (대부분) |
| `Application.dataPath` | `<저장소>/Assets` | `DemoCampaignTests`의 Explicit 조사 테스트 4개 (평소에는 돌지 않는다) |
| `Debug.Log(object)` | 표준 출력 | 조사용 로그 |
| `Mathf.Abs·Ceil·CeilToInt·Exp·FloorToInt·Max·RoundToInt` | Unity 원본과 같은 식 | 전투·웨이브·곡선 테스트의 기대값 계산 |

저장소 루트는 환경 변수 `TALEHOLD_ROOT`(fast.py가 넣는다), 없으면 빌드 때 새긴 경로다.

## 런타임: 왜 Unity의 64비트 Mono인가

float 계산의 끝자리는 런타임마다 다르다. 끝자리 하나가 달라도 그 뒤로 런이 갈라져 10일 해시가 달라진다. 골든 해시를 Unity를 띄우기 전에 보려면 에디터와 같은 런타임을 같은 JIT 옵션으로 돌려야 한다.

- Unity 에디터(64비트)가 쓰는 런타임은 `Editor/Data/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll`이다. 실행 파일이 따로 없다. `unity_mono_host.py`가 64비트 파이썬에서 이 DLL을 불러 `mono_main`을 부른다.
- JIT 옵션은 `--optimize=-float32`다(`fast.py`의 `UNITY_JIT_OPTIONS`). 이 옵션을 주지 않으면 64비트 Mono도 Unity와 다른 값을 낸다.
- 같은 설치에 있는 `bin/mono.exe`는 32비트(x86)다. `main`의 코드에서는 골든 표와 같았는데 다른 브랜치에서 갈렸다. 그래서 쓰지 않는다.

잰 값(2026-12-05, `GoldenSeedTests`와 같은 10일 런, 시드 1 · 2 · 3):

| 런타임 | `main` `47888c8` | `fix/baseline-tests` `56136a9` |
|---|---|---|
| Unity EditMode (기준) | `fc89ada7e81ac00d` · `e261b1cae821e4a7` · `2b7abe3e616ed6c4` | `0707cb82fd74bd5f` · `99fe1a6c077a44e6` · `e730160d81694c54` |
| 64비트 Mono, `-float32` (지금 방식) | 같다 | 같다 |
| 64비트 Mono, 기본 옵션 | `b389307889c91890` · `1fcbe9f3a63d4bff` · `35e5a644343cbdfd` | `2515a2e567daac48` · `c23306da8d0256c5` · `c359e5b1ce42b4ab` |
| 32비트 `bin/mono.exe` | 같다 | `257a2ce39fb774d9` · 같다 · `a5475ac4c88ba313` |
| CoreCLR (.NET 10) | `b389307889c91890` · `1fcbe9f3a63d4bff` · `35e5a644343cbdfd` | `2515a2e567daac48` · `c23306da8d0256c5` · `c359e5b1ce42b4ab` |

- 32비트와 64비트가 수정 브랜치에서 처음 갈린 곳은 시드 1의 틱 1899다. 한 주민의 스트레스 값이 끝자리 하나만큼 달랐다(`0x3b23d70b` / `0x3b23d70a`). 처음에는 `mono.exe`로 돌렸고 `main`에서 6/6이 맞아 같은 런타임이라고 믿었다. Unity EditMode를 돌리고서야 드러났다.
- 64비트 Mono의 기본 옵션과 CoreCLR은 두 브랜치 여섯 값이 모두 같다. Mono의 `float32` 최적화는 float 연산을 32비트 정밀도로 하게 하는 옵션이다. 끄면 연산을 64비트로 하고 저장할 때 깎는다. 그래서 끝자리가 달라진다. CoreCLR은 첫 틱부터 Unity와 다르다(시드 1에서 한 주민의 이동 진행도가 `0x3f666667` / `0x3f666666`).
- Unity 에디터가 실제로 `float32`를 끄고 도는지는 Unity 소스로 확인하지 않았다. 끄면 Unity와 같고 켜면 다르다는 것만 쟀다.

런타임을 쓸 수 없으면(Unity가 다른 곳에 깔렸다, 파이썬이 32비트다) 경고를 내고 CoreCLR로 돈다. 위치가 다르면 `TALEHOLD_UNITY`에 Unity.exe 경로를 넣는다. `--runtime mono`는 쓸 수 없을 때 멈춘다.

`--runtime core`는 컴파일·논리 오류를 빨리 볼 때 쓴다. 골든 3개와 런 결과에 기대는 테스트가 Unity와 다르게 나올 수 있다.

**골든 표는 Unity EditMode가 낸 값과 같을 때만 고친다.** 빠른 고리의 값은 미리 보는 값이다.
## 헤드리스

`Headless/Program.cs`는 `HeadlessRunner.cs`(Unity 껍데기)의 인자 해석, 데이터 읽기, 시드 반복, `runs.csv`·`summary.md`·`facts.jsonl` 쓰기를 그대로 옮겼다. 시뮬레이션은 Sim의 `HeadlessRun.Run`·`HeadlessRun.Csv`·`HeadlessRun.Summary`를 그대로 부른다.

- 중복(껍데기 쪽 약 60줄): 인자 해석, 시드 반복, 결과 쓰기, `FactLine`·`Json`. `HeadlessRunner.cs`를 고치면 같이 고친다.
- 더한 것: `-data`(데이터 폴더), `-jobs N`(시드를 나란히. 일꾼마다 데이터를 따로 읽는다). 차례로 돌린 결과와 `runs.csv`·`summary.md`가 바이트 단위로 같은 것을 4시드 × 7일로 확인했다. `--facts`면 차례로 돈다.
- 기본값은 Unity 러너와 같다: 봇 `idle`, 캠페인 `first_winter`. 단 `fast.py headless`는 `unity.py headless`처럼 봇 기본값을 `basic`으로 넘긴다.
- Unity 헤드리스와 견준 값(2026-12-05, `fix/baseline-tests` `56136a9`의 코드, 기본 봇 6시드 × 10일): `unity.py headless`와 `fast.py headless`가 쓴 `runs.csv`·`summary.md`가 바이트 단위로 같다(시드별 상태 해시와 지표 79칸).

## 보장하는 것과 보장하지 않는 것

보장(이 고리에서 확인되는 것):
- Data·Sim이 .NET Standard 2.1, C# 9.0으로 컴파일되고, Sim이 Newtonsoft를 직접 쓰지 않는다.
- 포함된 테스트 파일과 View 모델 파일이 .NET Standard 2.1 API만으로, Unity 없이 컴파일된다.
- View 모델 테스트 결과. 2026-12-05 `v2` `795d6a3`에서 새로 든 156개(파일 28개)가 Unity EditMode 결과(같은 코드)와 이름·결과가 모두 같았다. 빠른 고리 909개 전체도 같았다.
- Unity의 64비트 Mono에서 낸 Sim 테스트 결과와 골든 해시. 2026-12-05에 두 브랜치에서 Unity EditMode와 같은 해시를 냈고("런타임"의 표), 헤드리스 결과 파일도 Unity와 같았다("헤드리스"). 같다는 것은 잰 결과다. 컴파일러가 달라(dotnet SDK와 Unity에 든 Roslyn) IL이 다를 수 있어서 늘 같다는 보장은 아니다.

보장하지 않는 것:
- **Unity 전용 View·에디터 도구·장면·Unity 직렬화·에셋**은 보지 않는다. 제외된 테스트 44개 파일은 Unity에서만 돈다. View 파일은 133개 가운데 29개만 컴파일한다. 나머지 104개가 Unity에서 컴파일되는지는 보지 않는다.
- Unity 컴파일러(버전·분석기)와 똑같지는 않다. 여기서 컴파일되는데 Unity에서 안 되는 드문 경우가 있을 수 있다.
- 테스트를 클래스 단위로 나란히 돌린다(Unity는 차례로). 나란히 돌 때만 깨지는 것은 `--serial`로 가린다.
- Windows에서만 돌려 봤다. `unity_mono_host.py`는 Windows의 런타임 DLL 이름만 안다(macOS·Linux는 CoreCLR로 돈다).
- **최종 판정은 Unity EditMode다**(`python Tools/agent/unity.py test`). PR에는 Fast 결과와 EditMode 결과를 나눠 적는다.

## 쓴 NuGet 패키지

모두 nuget.org에서 받는 무료 공식 패키지다.

| 패키지 | 판 | 라이선스 | 출처 | 어디에 |
|---|---|---|---|---|
| Newtonsoft.Json | 13.0.2 | MIT | https://www.nuget.org/packages/Newtonsoft.Json/13.0.2 | Data |
| NUnit | 3.14.0 | MIT | https://www.nuget.org/packages/NUnit/3.14.0 | 테스트, MonoRunner |
| NUnit3TestAdapter | 4.6.0 | MIT | https://www.nuget.org/packages/NUnit3TestAdapter/4.6.0 | 테스트(net10.0, `--runtime core`) |
| Microsoft.NET.Test.Sdk | 17.12.0 | MIT | https://www.nuget.org/packages/Microsoft.NET.Test.Sdk/17.12.0 | 테스트(net10.0, `--runtime core`) |

위 패키지가 따라 받는 것: Microsoft.TestPlatform.TestHost·Microsoft.TestPlatform.ObjectModel·Microsoft.CodeCoverage 17.12.0(MIT), NETStandard.Library 2.0.0·Microsoft.NETCore.Platforms 1.1.0(MIT, Microsoft).

Unity Test Framework 1.6.0이 쓰는 NUnit은 3.5 계열이다. 3.14는 같은 3.x라 테스트 코드가 그대로 컴파일된다.
