# 빠른 고리 (fastloop)

Unity 에디터를 띄우지 않고 Sim 테스트와 헤드리스를 돌리는 검증 고리다. 여러 에이전트가 각자 워크트리에서 동시에 돌릴 수 있다.

- `Talehold.Data`·`Talehold.Sim`은 순수 C#이다. dotnet SDK로 그대로 컴파일한다(소스는 복사하지 않고 `Assets/` 아래를 링크로 읽는다).
- EditMode 테스트 가운데 Unity에 기대지 않는 파일만 골라 컴파일한다. 고르는 일은 스크립트가 규칙으로 한다.
- 실행은 **Unity에 딸린 Mono**(`Editor/Data/MonoBleedingEdge/bin/mono.exe`)로 한다. Unity 에디터와 같은 런타임이라 실수 계산이 같고, 골든 해시가 Unity 값과 맞는다(아래 "런타임").

## 돌리는 법

저장소 루트에서:

```bash
python Tools/agent/fast.py test                      # 빌드 + 테스트 전체
python Tools/agent/fast.py test --filter GoldenSeed  # 전체 이름 정규식으로 거르기
python Tools/agent/fast.py test --serial             # 테스트 클래스를 나란히 돌리지 않는다
python Tools/agent/fast.py test --runtime core       # dotnet(CoreCLR)으로. 더 빠르지만 Unity와 실수 끝자리가 다르다
python Tools/agent/fast.py excluded                  # Unity에서만 도는 테스트 파일과 이유 (--included: 포함 목록도)
python Tools/agent/fast.py headless --seeds 4 --days 7
python Tools/agent/fast.py headless --seeds 20 --days 30 --bot basic [--campaign 이름|none] [--facts] [--out 폴더] [--jobs N]
python Tools/agent/fast.py unity-types               # Unity 형식 이름 목록 다시 만들기 (Unity 버전을 올렸을 때)
```

출력은 `Fast N/M 통과 (실패 x, 건너뜀 y) · t초 · Mono` 한 줄과 실패 목록이다. 컴파일 오류면 `error CS` 줄을 보여 준다. 끝 코드는 0 통과, 1 실패 있음, 2 실행 못 함.

잰 시간(2026-12-05, 12코어 Windows 10, 테스트 727개):

| 일 | 시간 |
|---|---|
| 처음 빌드 포함 전체 테스트 (산출물 폴더를 지운 뒤, NuGet 캐시는 있음) | 약 125초 (빌드 5초) |
| 다시 돌릴 때 전체 | 약 118~125초 (빌드 2~3초) |
| `--filter GoldenSeed` | 약 27초 |
| `--runtime core` 전체 | 약 53초 |
| 헤드리스 4시드 × 7일 (나란히) | 약 15초 (차례로 돌리면 35초) |
| 헤드리스 20시드 × 30일 (나란히, 12개씩) | 약 111초 |

테스트 시간은 가장 느린 테스트 클래스(스토리렛 20일 런 등)가 정한다. 클래스 안의 테스트는 차례로 돈다.

## 구조

| 프로젝트 | 대상 | 하는 일 |
|---|---|---|
| `Talehold.Data` | netstandard2.1 | `Assets/Talehold/Data/**/*.cs`. Newtonsoft.Json 13.0.2(Unity 패키지 `com.unity.nuget.newtonsoft-json` 3.2.1과 같은 판). Newtonsoft는 `PrivateAssets=compile`이라 Sim·테스트 컴파일에 새지 않는다(Unity asmdef와 같다) |
| `Talehold.Sim` | netstandard2.1 | `Assets/Talehold/Sim/**/*.cs`. Data만 참조 |
| `UnityShim` | netstandard2.1 | UnityEngine 대역. 테스트만 참조한다 |
| `Talehold.Tests.EditMode` | netstandard2.1 + net10.0 | 테스트 링크. 어셈블리 이름이 asmdef와 같아 Sim의 `InternalsVisibleTo`가 그대로 통한다. `UNITY_INCLUDE_TESTS` 정의 |
| `MonoRunner` | netstandard2.1 실행 dll | NUnit 프레임워크 안의 `NUnitTestAssemblyRunner`로 테스트를 돌려 결과를 TSV로 쓴다. mono.exe가 돌린다 |
| `Headless` | netstandard2.1 + net10.0 실행 | Unity 껍데기 `HeadlessRunner.cs`를 다시 쓴 콘솔 |

공통 설정(`Directory.Build.props`)은 Unity 컴파일러에 맞춘다: C# 9.0, nullable 끔, unsafe 끔(asmdef `allowUnsafeCode: false`), 결정적 컴파일(ProjectSettings `useDeterministicCompilation: 1`), Unity가 끄는 경고(CS0169·CS0414·CS0649) 끔. asmdef의 `defineConstraints`·`versionDefines`는 Data·Sim에 없다. API 수준은 ProjectSettings `apiCompatibilityLevel: 6`(.NET Standard 2.1)에 맞춰 netstandard2.1이다.

빌드 산출물(bin·obj·결과)은 `%TEMP%\talehold-fastloop\<워크트리 경로 해시>\`에 둔다. 저장소 안에는 아무것도 생기지 않는다. 워크트리마다 폴더가 달라 동시에 돌려도 섞이지 않는다. 헤드리스 결과는 따로 `%TEMP%\talehold\fast-headless-<시각>\`(또는 `--out`)에 쓴다.

## 포함·제외 규칙

`fast.py`가 테스트 파일마다 주석과 문자열을 걷어 낸 코드를 보고 판정한다. 목록은 손으로 고치지 않는다. 새 테스트 파일도 저절로 판정된다.

1. `Talehold.View`·`Talehold.Tools`·`Talehold.Proto`·`UnityEditor`가 보이면 뺀다.
2. `UnityEngine.하위이름`을 쓰는데 대역에 없으면 뺀다(`UnityEngine.UI`, `UnityEngine.HumanBodyBones` 등).
3. `using UnityEngine;` 아래에서 Unity 형식 이름(`unity-engine-types.txt`, 719개)을 형식 자리에 쓰면 뺀다. 단 대역에 있는 형식, 게임·테스트 소스가 선언한 형식, 그 파일이 선언한 메서드·필드 이름(예: `Grid(...)` 도우미)은 형식으로 치지 않는다. `.Material`처럼 멤버 접근이나 `Rect = ...` 초기화는 형식이 아니다.
4. 대역 형식이라도 대역에 없는 멤버를 쓰면 뺀다(예: `Mathf.Clamp`).

판정이 틀려 Unity 형식을 쓴 파일이 들어오면 빌드가 `error CS0246` 등으로 멈춘다. 숨기지 않는다. 그때는 `unity-types`로 목록을 다시 만들거나 규칙을 고친다.

지금(2026-12-05): 158개 파일 가운데 86개 포함, 72개 제외. 제외된 72개는 모두 `Talehold.View` 참조 때문이다.

## 대역 (UnityShim)

`UnityShim/UnityEngineShim.cs` 한 파일이다. 여기 있는 public static 멤버만 "대역 있음"으로 친다(`fast.py`가 이 파일을 읽는다).

| 대역 | 동작 | 쓰는 곳 |
|---|---|---|
| `Application.streamingAssetsPath` | `<저장소>/Assets/StreamingAssets` ('/' 구분) | 테스트의 데이터 읽기 (대부분) |
| `Application.dataPath` | `<저장소>/Assets` | `DemoCampaignTests`의 Explicit 조사 테스트 4개 (평소에는 돌지 않는다) |
| `Debug.Log(object)` | 표준 출력 | 조사용 로그 |
| `Mathf.Abs·Ceil·CeilToInt·Exp·FloorToInt·Max·RoundToInt` | Unity 원본과 같은 식 | 전투·웨이브·곡선 테스트의 기대값 계산 |

저장소 루트는 환경 변수 `TALEHOLD_ROOT`(fast.py가 넣는다), 없으면 빌드 때 새긴 경로다.

## 런타임: 왜 Mono인가

같은 IL을 CoreCLR(dotnet)과 Mono에서 돌리면 float 계산의 끝자리가 갈린다. 시드 1의 첫 틱에서 한 주민의 이동 진행도가 Mono `0x3f666667`, CoreCLR `0x3f666666`이었다. 그 뒤로 런이 갈라져 10일 해시가 다르다.

| 시드 | GoldenSeedTests 표 (= Mono) | CoreCLR(.NET 10, .NET 6 같음) |
|---|---|---|
| 1 | `fc89ada7e81ac00d` | `b389307889c91890` |
| 2 | `e261b1cae821e4a7` | `1fcbe9f3a63d4bff` |
| 3 | `2b7abe3e616ed6c4` | `35e5a644343cbdfd` |

Unity 에디터는 같은 MonoBleedingEdge 런타임을 쓴다. Mono로 돌리면 골든 표와 그대로 맞는다. 그래서 기본은 Mono다. Mono를 찾지 못하면 경고를 내고 CoreCLR로 돈다. 위치가 다르면 `TALEHOLD_MONO`(mono.exe) 또는 `TALEHOLD_UNITY`(Unity.exe)를 넣는다.

`--runtime core`는 컴파일·논리 오류를 빨리 볼 때 쓴다. 골든 3개와 런 결과에 기대는 테스트가 Unity와 다르게 나올 수 있다.

## 헤드리스

`Headless/Program.cs`는 `HeadlessRunner.cs`(Unity 껍데기)의 인자 해석, 데이터 읽기, 시드 반복, `runs.csv`·`summary.md`·`facts.jsonl` 쓰기를 그대로 옮겼다. 시뮬레이션은 Sim의 `HeadlessRun.Run`·`HeadlessRun.Csv`·`HeadlessRun.Summary`를 그대로 부른다.

- 중복(껍데기 쪽 약 60줄): 인자 해석, 시드 반복, 결과 쓰기, `FactLine`·`Json`. `HeadlessRunner.cs`를 고치면 같이 고친다.
- 더한 것: `-data`(데이터 폴더), `-jobs N`(시드를 나란히. 일꾼마다 데이터를 따로 읽는다). 차례로 돌린 결과와 `runs.csv`·`summary.md`가 바이트 단위로 같은 것을 4시드 × 7일로 확인했다. `--facts`면 차례로 돈다.
- 기본값은 Unity 러너와 같다: 봇 `idle`, 캠페인 `first_winter`. 단 `fast.py headless`는 `unity.py headless`처럼 봇 기본값을 `basic`으로 넘긴다.

## 보장하는 것과 보장하지 않는 것

보장(이 고리에서 확인되는 것):
- Data·Sim이 .NET Standard 2.1, C# 9.0으로 컴파일되고, Sim이 Newtonsoft를 직접 쓰지 않는다.
- 포함된 테스트 파일이 .NET Standard 2.1 API만으로 컴파일된다.
- Mono에서 Sim 테스트 결과와 골든 해시. Unity와 같은 런타임이라 같은 결과일 가능성이 높다.

보장하지 않는 것:
- **View·에디터 도구·장면·Unity 직렬화·에셋**은 보지 않는다. 제외된 테스트 72개 파일은 Unity에서만 돈다.
- Unity 컴파일러(버전·분석기)와 똑같지는 않다. 여기서 컴파일되는데 Unity에서 안 되는 드문 경우가 있을 수 있다.
- 테스트를 클래스 단위로 나란히 돌린다(Unity는 차례로). 나란히 돌 때만 깨지는 것은 `--serial`로 가린다.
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
