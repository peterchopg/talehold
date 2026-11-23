# 3D 디오라마 시험 기록 (09 9.0.11, 2026-11-19)

> 2026-11-21에 3D 채택을 확정했다. 아래 평가는 기존 KayKit 시험 씬의 측정 기록이며, 신규 Main의 품질과 성능은 별도로 확인한다.

로우폴리 3D 디오라마(09 9.0)로 바꿀지 판단하려고, 식당 + 이웃 대장간 + 밭과 주민 3명을 실제 에셋으로 세웠다. KayKit 무료 에셋을 먼저 쓰고, 없는 것(모루·빵 바구니·화덕)은 원안 그림 → VARCO 3D로 만들었다. 기존 화면(`Main.unity`, 2D 도트 경로)과 Sim은 건드리지 않았다.

## 한눈에

| 합격 기준 (09 9.0.11) | 결과 | 근거 |
|---|---|---|
| (가) 2D와 나란히 보고 3D를 고른다 | **사용자 판단 대기** | 아래 비교 표 4쌍. 시험자 의견은 "실내·앉기·빛은 3D가 낫고, 바닥·풀 질감과 소품 밀도는 아직 2D가 풍성하다" |
| (나) 동작 하나 더하기 = 클립 하나 | **통과** | 동작 표가 `diorama.json`의 한 줄이다. `cheer`(환호)를 줄 하나로 더해 세 명 모두 같은 클립을 썼다(`motion_7_cheer.jpg`) |
| (다) KayKit과 VARCO가 한 작품으로 보인다 | **통과(시험자 판단)** | 화덕·빵 바구니·모루가 KayKit 가구 사이에서 따로 놀지 않는다(`varco_*.jpg`). 공통 색상표 밖 색: 재칠 뒤 모두 0% |
| (라) 주민 16 + 적 30에서 60fps | **통과** | 개발 빌드, 1920×1080, vSync 끔: 평균 **339 fps**, 1% 저점 **254 fps** |

**추천: 3D 전환을 진행한다.** 다만 바닥 질감, 풀·꽃 흩뿌리기, 종족별 몸(작음·큼)은 생활 화면 전환 첫 단계에서 더 보강해야 한다. 2D가 앞서는 지점이 바로 이 "땅의 풍성함"이다.

## 시험 씬 열기

- 씬: `Assets/Talehold/Proto/Diorama3D/Diorama3D.unity`. 열고 Play.
- 다시 만들기: 메뉴 `Talehold/디오라마 시험/장면 만들기`
  - 배치모드: `-executeMethod Talehold.Tools.Editor.DioramaTools.Build`
- 키 (F1로 화면에 표시):

| 키 | 동작 |
|---|---|
| Q/E, 가운데 버튼 끌기 | 회전 (45° 단위로 붙지 않음) |
| N | 북쪽 맞춤 |
| 휠 | 확대 (기본 줌에서 살짝 멈춤) |
| 왼쪽 끌기, WASD | 이동 |
| R | 지붕: 자동 → 열림 → 닫힘 |
| T/G, 오른쪽 아래 슬라이더 | 시각 ±1시간 (18시 이후 등불·창) |
| 1~8 | 동작: 걷기 · 앉아 먹기 · 망치질 · 걸으며 나르기 · 말하기 · 쓰러짐 · 환호 · 대기 |
| Tab + Shift+숫자 | 고른 주민만 동작 바꾸기 |
| X | 표정 (평온 · 기쁨 · 슬픔) |
| F | 생활 연출 처음부터 |
| P | 성능 측정 시작 |

- 생활 연출(자동):
  1. 가론이 밭에서 괭이질한다(배고픔 아이콘).
  2. 대장간 앞으로 가서 브론과 한마디 나눈다.
  3. 식당으로 들어가 앉아 먹는다.
  4. 미라가 빵 바구니를 들고 와서 건넨다(말풍선, 가론 기쁨 표정).

## 2D / 3D 비교

| | |
|---|---|
| 기본 줌 · 낮 | ![](diorama-3d/compare_default_day.jpg) |
| 기본 줌 · 밤 | ![](diorama-3d/compare_default_night.jpg) |
| 가까이 · 식당 실내 | ![](diorama-3d/compare_close_day.jpg) |
| 대장간 · 생활 장면 | ![](diorama-3d/compare_smithy_day.jpg) |

3D 줌 3단과 낮·밤 비교:

| | 낮 | 밤 (20:30) |
|---|---|---|
| 멀리 | ![](diorama-3d/zoom_far_day.jpg) | ![](diorama-3d/zoom_far_night.jpg) |
| 기본 (지붕 자동 = 덮임) | ![](diorama-3d/zoom_default_day.jpg) | ![](diorama-3d/zoom_default_night.jpg) |
| 기본 (지붕 걷음) | ![](diorama-3d/zoom_default_open_day.jpg) | ![](diorama-3d/zoom_default_open_night.jpg) |
| 가까이 (지붕 자동 = 걷힘) | ![](diorama-3d/zoom_close_day.jpg) | ![](diorama-3d/zoom_close_night.jpg) |

네 방향 회전. 카메라 쪽 벽만 허리 높이로 낮아진다(3번 끝):

| 25° | 115° | 205° | 295° |
|---|---|---|---|
| ![](diorama-3d/rotate_025.jpg) | ![](diorama-3d/rotate_115.jpg) | ![](diorama-3d/rotate_205.jpg) | ![](diorama-3d/rotate_295.jpg) |

생활 장면(말풍선 + 동기 아이콘, 6번):

| 기본 줌 | 가까이 |
|---|---|
| ![](diorama-3d/scene_serve_default.jpg) | ![](diorama-3d/scene_serve_close.jpg) |

### 비교 소견

| 항목 | 2D 도트 (지금) | 3D 디오라마 (시험) |
|---|---|---|
| 실내 생활 | 앉은 그림·뒷모습이 없어 의자 뒤에 머리만 보인다 | 앉아 먹기·나르기·망치질이 자세 그대로 읽힌다 |
| 빛 | 낮·밤 색 바꾸기 | 화덕·등불 점광원, 늦가을 그림자, 창이 밤에 켜진다 |
| 회전 | 불가 | 자유 회전, 벽·지붕 규칙이 그대로 성립 |
| 땅·풀 | 손그림 풀·돌길이 풍성하다 | 아직 단조롭다(생성 텍스처 + KayKit 덤불). **2D가 앞선다** |
| 캐릭터 읽힘 | 정면 그림이라 얼굴이 늘 보인다 | 50° 내려다보면 큰 머리의 정수리가 먼저 보인다. 모자·수건 실루엣으로 구분된다 |
| 에셋 비용 | 캐릭터 × 동작 × 방향 그림 | 동작 1 = 클립 1, 가구 1 = 모델 1 |

## 합격 기준별 근거

### (나) 동작 하나 = 클립 하나

- 동작 표는 `Assets/Talehold/Proto/Diorama3D/diorama.json`의 `motions` 한 줄이다.
  - 형식: `{ "id", "layer": "base"|"arms", "clip" }`
  - [장면 만들기]가 이 표로 공유 애니메이터(`Generated/Resident.controller`)를 만든다.
  - 상태 이름 = 동작 id이고, 코드는 id로 갈라지지 않는다.
- KayKit 캐릭터는 모두 `Rig_Medium` 한 뼈대라, 클립 하나가 가론·브론·미라와 적 더미에 함께 붙는다.
- **나르기·먹기·말하기는 상체만 겹치는 `arms` 층**이다(`ArmsMask`, 가슴 위 팔·머리). 걷기 + 나르기, 앉기 + 먹기가 조합으로 나온다.
- KayKit에 없는 "먹기"는 `Use_Item`을 상체에 겹쳐 대신했다. "말하기"는 `Interact`다.
- 확인 방법: 시험 도중 `cheer`(Cheering) 한 줄을 더했다. 장면을 다시 만들면 7번 키로 세 명이 함께 환호한다. 코드 수정은 없었다.

| 1 걷기 | 2 앉아 먹기 | 3 망치질 | 4 걸으며 나르기 |
|---|---|---|---|
| ![](diorama-3d/motion_1_walk.jpg) | ![](diorama-3d/motion_2_sit+eat.jpg) | ![](diorama-3d/motion_3_hammer.jpg) | ![](diorama-3d/motion_4_walk+carry.jpg) |
| **5 말하기** | **6 쓰러짐** | **7 환호(줄 하나로 추가)** | **표정: 평온 · 기쁨 · 슬픔** |
| ![](diorama-3d/motion_5_idle+talk.jpg) | ![](diorama-3d/motion_6_collapse.jpg) | ![](diorama-3d/motion_7_cheer.jpg) | ![](diorama-3d/face_happy.jpg) |

### (다) KayKit과 VARCO가 한 작품으로

| 화덕(VARCO) · 식탁 위 빵 바구니(VARCO) · 나머지 KayKit | 모루(VARCO) · 화로·작업대·통(KayKit·도형) |
|---|---|
| ![](diorama-3d/varco_hearth_basket.jpg) | ![](diorama-3d/varco_anvil.jpg) |

- 공통 색상표: `Assets/Art3D/Palette/talehold_palette.png`(32색, 늦가을 흙·벽돌·이끼·돌).
  - 모든 KayKit 아틀라스와 VARCO 텍스처를 `docs/art/tools/palette3d.py recolor`로 다시 칠했다.
  - 방식: 색(a·b)은 가장 가까운 색상표 색, 밝기는 원본 0.7 + 색상표 0.3.

| 텍스처 | 재칠 전 색상표 밖 | 재칠 뒤 |
|---|---|---|
| KayKit Restaurant 아틀라스 | 29.1% | 0.0% |
| VARCO 모루 · 빵 바구니 · 화덕 | 0.0% · 0.0% · 1.8% | 0.0% · 0.0% · 0.0% |

- **VARCO 결과물은 재칠 전부터 거의 색상표 안이었다.** 원안 그림에 KayKit 장면 캡처로 만든 스타일 기준판(`docs/art/style/reference_board.png`)을 넣은 효과다.
- 다시 만든 횟수: 원안 3장, 3D 3개 모두 한 번에 썼다(재생성 0회).
- 원안: `docs/art/concepts/`

| 모루 | 빵 바구니 | 화덕 |
|---|---|---|
| ![](concepts/anvil_concept.png) | ![](concepts/bread_basket_concept.png) | ![](concepts/hearth_concept.png) |

### (라) 성능

| 조건 | 값 |
|---|---|
| 빌드 | Windows 개발 빌드(`Builds/Diorama3D/Diorama3D.exe`, 190MB, 저장소 밖) |
| 해상도 | 1920×1080 창 모드 |
| 장면 | 주민 16명(세 명 복제, 옷에 옅은 색) + 적 더미 30명(KayKit 기사), 모두 걷기·망치질·괭이질·공격을 번갈아 함 |
| 화풍 | 부드러운 그림자, SSAO, 심도, 블룸, 비네트, LUT, SMAA 모두 켬 |
| 측정 | 3초 준비 뒤 10초, 프레임 시간 |
| 장비 | NVIDIA GeForce RTX 5060 · AMD Ryzen 5 7500F |
| **vSync 끔** | **평균 338.9 fps · 중앙값 359.6 · 1% 저점 253.7 · 최저 2.4 · 50ms 넘는 끊김 1회** (3,461프레임) |
| vSync 켬(참고) | 평균 166.9 fps, 모니터 주사율에 묶임 |
| 에디터 플레이 모드 | 재지 않았다(배치모드로만 작업). P 키로 같은 측정을 하면 `Logs/diorama_perf.txt`에 적힌다 |

- 측정 중 끊김 1회(약 0.4초)는 처음 쓰는 셰이더나 동작을 불러올 때 생기는 것으로 보인다(같은 빌드에서 두 번 다 1회).
- 셰이더 예열(ShaderVariantCollection)은 생활 화면 전환 때 넣는다.
- 측정 중 실행 화면: ![](diorama-3d/perf_build.jpg)

## 단계별 시간과 비용

| # | 단계 | 실제 시간(약) | 비고 |
|---|---|---|---|
| — | 문서 읽기, KayKit 라이선스 확인·내려받기 | 1시간 15분 | Chrome 다중 다운로드 차단을 사용자가 풀어 줌 |
| 1~3 | 장면·카메라·벽/지붕 걷기 | 40분 | 지붕을 판 두 장으로 만들었다가 메시 하나로 다시 만듦 |
| 4~6 | 주민·동작·연출 | 40분 | 에디트 모드 캡처는 Animator가 돌지 않아 클립을 직접 샘플링. 머리 부품 높이 계산 실수 1회 |
| 7 | 화풍 | 20분 | 8비트 캡처에서 점광원 둘레에 띠 → 카메라 HDR로 해결 |
| 9 | 성능(빌드·측정) | 15분 | 첫 측정은 vSync에 묶여 다시 잼 |
| 8 | VARCO 소품 3개 | 35분 | 로그인 대기 포함. 축 변환 1회 수정 |
| 10 | 비교 캡처·보고서 | 30분 | |
| | **합계** | **약 4시간 15분** | 이틀 시간 상자 안 |

**VARCO 사용량**: 2026-11-19에 **750포인트**(하루 상한 5,000의 15%). 시작 잔액 97,550 → 96,800.

| 생성 | 포인트 |
|---|---|
| 원안 3장 (이미지 편집, GPT Image 2.5) | 50 × 3 |
| 3D 3개 (2,000면, 1K) | 200 × 3 |

**내려받은 에셋**: 모두 `docs/art/asset-sources.csv`에 기록했다.

| 파일 | 출처 | 크기 | 라이선스 |
|---|---|---|---|
| KayKit Adventurers 2.0 FREE | kaylousberg.itch.io (공식 사이트 kaylousberg.com이 연결) | 13MB | CC0 1.0 (팩 License.txt 확인) |
| KayKit Character Animations 1.1 | 같음 | 15MB | CC0 1.0 |
| KayKit Restaurant Bits / Furniture Bits | 같음 | 11MB / 3.8MB | CC0 1.0 |
| KayKit Medieval Hexagon / Forest Nature | 같음 | 35MB / 6.4MB | CC0 1.0 |
| VARCO 모루·화덕·빵 바구니 FBX | 3d.varco.ai 내 에셋 | 3.1 / 3.6 / 3.9MB | 계정 요금제 **Creator**(NC AI 지원). 자산 표시는 "Private". 공개 요금표에는 Creator 조건이 없다 → 11 Q11에서 상업 이용·대회 제출 조건 확인 필요 |

- 프로젝트에 들인 것은 쓰는 모델만 골라 26MB(`Assets/Art3D/KayKit/`)다. 결제·개인정보 입력은 없었다.

## 막힌 점과 배운 것

1. **VARCO 로그인**: 인계 문서와 달리 Chrome에 로그인돼 있지 않았다. 사용자가 로그인했다.
2. **VARCO에는 별도 "VARCO Image"가 없다.** VARCO 3D 안의 이미지 스튜디오(GPT Image·Nano Banana 모델)가 그 역할이다.
   - 참조 그림 첨부는 이미지를 올린 뒤 [이미지 편집]으로 한다.
   - "이 그림은 화풍 기준으로만 쓰고 새 물건 하나" 문장이 잘 먹혔다.
3. **VARCO 3D 기본값은 50만 면·4K다.** 폴리곤 사용자 정의 2,000, 텍스처 1K로 줄여도 같은 200포인트다. 결과는 2,000~2,104면으로 예산에 거의 맞는다(빵 바구니가 소품 예산보다 5% 넘음).
4. **VARCO FBX는 Z가 위다.** 가져오기에서 축 변환을 구워야 선다(`DioramaImport`). Blender는 필요 없었다.
5. **KayKit 무료판에는 몸 종류가 하나(Rig_Medium)뿐이다.** "작음·보통·큼" 바탕 몸 3종(9.0.4)은 크기 비율로 흉내 냈다(브론 키 0.82, 가론 1.08).
   - KayKit 큰 몸(Rig_Large)은 괴물용이라 사람형 클립과 뼈가 다르다.
6. **얼굴 표정**: KayKit 머리는 눈이 형상이라 텍스처만 바꿔서는 표정이 안 된다. 시험에서는 볼·입·눈물 부품을 켜고 끄는 방식으로 2종을 만들었다. 9.0.4의 "얼굴 텍스처 교체"를 하려면 머리를 VARCO나 직접 만든 얼굴 판 머리로 바꿔야 한다.
7. **카메라 수치 충돌**:
   - 9.0.2는 기본 줌에서 "주민 키 80~100px"와 "핵심 마을 절반이 한 화면"을 함께 요구한다.
   - 50° 내려다보기에서는 몸이 줄어 보여, 두 건물 + 밭을 한 화면에 넣으려면 거리 23이 필요했다.
   - 이 거리에서 주민 화면 세로 크기는 99~132px(1080p, 자세·머리 포함 실측)로 기준 범위를 조금 넘는다. 바꿀지는 사용자 판단으로 남긴다.
8. 에디트 모드 배치 캡처에서는 Animator가 자세를 계산하지 않는다. `AnimationClip.SampleAnimation`으로 직접 세웠다. 플레이 모드·빌드에서는 Animator가 돈다(성능 측정 화면).
9. 50° 내려다보기에서 2.5등신 큰 머리는 **정수리가 먼저 보인다.** 모자·머릿수건이 실루엣 구분에 가장 효과적이었다. 얼굴을 읽히려면 가까이 줌(40°)이 필요하다.

## 09 9.0 안에서 고친 것

- 9.0.9 2번에 **실제 절차** 한 항목을 더했다. 원안은 VARCO 이미지 스튜디오의 [이미지 편집] + 기준판(50포인트)으로 만든다. 3D는 2,000면·1K(200포인트), FBX를 피벗 바닥으로 받는다. 축 변환은 Unity에서 굽고, 색상표 재칠 스크립트를 쓴다. Blender는 필요 없었다.

## 제안 (원래 세션으로 넘김: 09 9.0 밖)

1. **06·11 전투**: 적 더미 30명은 KayKit 기사 몸을 재칠해 썼다. 적 모델·전투 클립은 전투 담당과 정한다.
2. **11 Q11**: VARCO **Creator 요금제**의 상업 이용·대회 제출 조건 확인. 자산 페이지 라이선스 표시는 "Private"이다.
3. **08·16 데이터**: 시험 수치(`diorama.json`)를 합격 뒤 `balance.json` `view3d`(카메라·벽 걷기)와 `motions.json` 3D 열(동작 → 클립·층)로 옮긴다.
4. **09 9.0.4 바탕 몸**: KayKit 무료판으로는 몸 3종을 못 채운다. 선택지는 둘이다.
   - ① KayKit 유료·다른 CC0 팩의 작은 몸
   - ② VARCO로 몸 1종 + AI 리깅 시험(VARCO 3D에 AI 리깅·550종 애니메이션이 있다)
5. **07 7.3 카메라**: 기본 줌 주민 크기 기준을 "화면 세로 100~130px(자세 포함)"로 바꾸거나, 마을 배치(9.0.7, 16.3)를 더 촘촘하게 하는 쪽 중 하나로 정한다.
6. **바닥 질감**: 2D가 앞서는 유일한 큰 항목이다. 생활 화면 전환 첫 단계에서 풀·흙·돌 섞은 손그림 텍스처, 꽃·작은 풀 흩뿌리기, 길 가장자리 돌을 넣는다.

## EditMode 테스트

**643 통과 / 6 실패 / 4 건너뜀 (전체 653)**

- 실패 6개:
  - `GoldenSeedTests.Golden_TenDayHashesUnchanged`(시드 1·2·3)
  - `Pixel2dTests.CanteenKitUsesTheRealDoorAndLeavesOtherLayoutsToTheDefaultRenderer`
  - `Pixel2dTests.TavernPorchAppearsOnlyAtThirdLevel`
  - `PlaceholderArtTests.PropsArePlacedOnFreeTilesDeterministically`
- 이 브랜치의 커밋은 Sim·Data·View·Tests·StreamingAssets·Resources·Art를 바꾸지 않는다(`git diff 1699633 HEAD`가 이 경로에서 비어 있음). 그래서 이번 시험이 낸 실패가 아니다.
- 골든 해시는 기준 브랜치에 앞서 들어온 Sim 변경(예: 537b67a 나무·바위 치우기)의 값과 표가 맞지 않는 것으로 보인다. "rock" 소품 테스트도 같은 커밋과 관련이 있어 보인다. 다만 기준 브랜치를 따로 돌려 확인하지는 않았다.
- 첫 실행에서는 이 워크트리의 LFS 이미지가 포인터 파일이라 17개가 실패했다. `git lfs checkout` 뒤 다시 돌린 결과가 위 숫자다.

## 재현

```bash
# 1) 아틀라스 재칠 (KayKit · 주민별 · VARCO)
sh docs/art/tools/diorama_recolor.sh
# 2) VARCO 텍스처 꺼내기 → 장면 → 캡처 (Unity 에디터를 닫고)
Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.ExtractVarco -quit
Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.Snapshot -quit   # docs/art/diorama-3d/*.png
python -I docs/art/tools/diorama_compare.py                                                           # compare_*.png
# (이 문서의 이미지는 PNG를 JPG 품질 88로 바꿔 저장했다)
# 3) 성능
Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.BuildPlayer -quit
Builds/Diorama3D/Diorama3D.exe -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -dioramaPerf
```

- 코드:
  - `Assets/Talehold/Proto/Diorama3D/`(`Talehold.Proto` 어셈블리, asmref): 카메라 · 벽/지붕 걷기 · 주민 · HUD · 하늘 · 연출 · 성능
  - `Assets/Talehold/Tools/Editor/Diorama*.cs`: 가져오기 규칙 · 점검 · 장면 조립 · 캡처 · 빌드
- 바꾼 공용 설정:
  - `Assets/Settings/UniversalRP.asset`: 렌더러 목록에 `DioramaRenderer`(SSAO) 추가, 부드러운 그림자 켬. 게임 기본 2D 렌더러는 그림자를 쓰지 않아 영향이 없다.
  - `Talehold.Tools.Editor.asmdef`: InputSystem·UI 참조 추가
- 패키지(`Packages/manifest.json`)는 바꾸지 않았다(FBX로 받아 glTFast 불필요).
