# Talehold Art Factory

> 이 도구는 기존 도트 자산을 재생성한다. 신규 3D 에셋의 원화·모델·리깅·클립·Unity 등록 절차는 09 §9.0.9를 따른다.

식당(`canteen`), 선술집(`tavern`), 바위 두 변형(`rocks`), 밭(`farm`)은 같은 명령으로 제작·검증·등록한다. 기반 규격은 [건축 모듈 계약](../spec/09-art-audio.md#9203-공통-아트-규격과-건축-모듈-계약)에 있다.

## 사용

프로젝트 루트에서 Python과 Pillow를 사용한다. 현재 산출물은 Python 3.10.11과 Pillow 12.3.0에서 확인했다.

```powershell
python -m pip install Pillow==12.3.0
python -B docs/art/tools/art_factory.py preview
python -B docs/art/tools/art_factory.py register
python -B docs/art/tools/art_factory.py check
```

| 명령 | 결과 |
|---|---|
| `preview [레시피 ...]` | 임시 위치에서 생성하고 정적 검증을 실행한다. `Temp/ArtFactory/`에 개별 PNG, 앵커 보고서, 부품 시트와 건축 접합 예시를 남긴다. |
| `register [레시피 ...]` | 요청한 레시피 전체가 검증을 통과하면 Unity `Resources/Pixel2D`에 등록한다. 건축은 `balance.json`의 시설 ID와 키트 폴더를 연결한다. 바위와 밭은 지도 렌더러에서 읽는 이름으로 등록한다. |
| `check [레시피 ...]` | 레시피를 다시 실행해 현재 프로젝트와 PNG 픽셀·매니페스트·임포트 설정·등록 경로를 대조한다. 차이가 있으면 종료 코드 1을 반환한다. |

레시피를 생략하면 네 가지를 모두 실행한다. 등록은 기존 `.meta`의 GUID를 유지하고, 없는 경우에만 새 `.meta`를 만든다. 이미 등록된 시설 ID에 다른 키트가 연결되어 있으면 등록을 중단한다. 같은 레시피를 다시 등록하면 동일한 픽셀과 매니페스트를 다시 쓰지 않는다.

## 앵커와 배치 계약

- 건축은 **1× RGBA PNG, 32 PPU, 64×32px 바닥**을 사용한다. 화면의 +x 한 칸은 `(32,-16)`, +y는 `(32,16)`이다. 정적 그림의 알파는 0과 255다.
- `candidates/foundation_v1/anchors.json`과 옆의 PNG가 식당·선술집 공용 기단 원본이다. 제작기는 이미지 왼쪽 위를 원점으로 한 앵커와 상대 접합점을 읽어 각 키트에 사용한다. PNG를 자를 때는 앵커에 크롭 시작점을 빼고 상대 접합점은 유지한다.
- 생성된 `kit.json`의 `anchorX`·`anchorY`는 Unity가 읽는 배치 좌표다. `size`·`ends`는 검증에 쓰며 `ends`는 앵커 기준 상대 좌표다. 문틀은 x 방향 2칸, 지붕은 해당 외곽의 세 모서리, 이웃 부품의 접합은 **0px 오차**를 요구한다. 직선 조각 끝은 다음 조각에 맞닿는 이미지 오른쪽 경계에 놓일 수 있다.
- `Temp/ArtFactory/<레시피>_anchors.json`에는 리소스 경로, 앵커, 절대·상대 접합점, 크기, RGBA 픽셀 SHA-256이 있다. 바위의 앵커는 Unity의 아래 가운데 피벗에 맞춰 이미지 하단 경계에 놓는다.

## 검수와 확장

자동 검증은 PNG·픽셀 규격, 부품 목록, 접합 좌표, 시설 레벨 치수, 남쪽 문과 별채 통로, Unity의 Point·32 PPU·무압축 임포트 설정을 확인한다. 화면 검수에서는 시트의 기단 꺾임과 문턱을 먼저 보고, Unity Main의 기본·근접 줌에서 출입구 가림과 지붕 전환, 확장 뒤 실루엣을 확인한다. 선술집의 레벨별 화면은 기존 Unity 메뉴 `Talehold → 선술집 성장 화면 캡처`를 사용한다.

- 같은 건물 유형을 추가할 때는 제작 함수를 `art_factory.py`의 `BUILDINGS`에 연결한다. 제작 함수는 지정된 임시 폴더에 PNG와 `kit.json`을 쓰고, 시설 ID는 `facilities.json`에 정의한다. 형태나 출입구 구조가 달라지면 Unity 조립 규칙과 검증을 함께 갱신한다.
- 다른 유형의 에셋은 대상 렌더러의 리소스 ID와 그 유형의 앵커·검증 규칙을 추가해 연결한다.
- 등록 회귀 검사 명령은 `python -B -m unittest discover -s docs/art/tools -p test_art_factory.py`다. 임시 프로젝트에서 리소스·등록 항목 추가, GUID 유지, 1px 오차 차단, 쓰기 실패 시 복구를 검사한다.
