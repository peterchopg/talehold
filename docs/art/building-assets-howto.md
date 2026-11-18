# 건물 부품을 직접 교체하고 확인하는 법

현재 게임에 연결된 예시는 **식당 Lv1의 앞쪽 기단**이다. 그림 교체와 작은 위치 조정은 코드 수정 없이 할 수 있다. Unity의 `Main` 장면은 실행할 때 맵과 건물을 다시 만들므로, Scene 창에서 부품을 손으로 옮긴 위치는 다음 실행에 남지 않는다.

## 파일 위치

| 목적 | 위치 | 사용 여부 |
|---|---|---|
| 실제 게임에서 읽는 기단 PNG | `Assets/Resources/Pixel2D/Blocks/foundation_x.png`, `foundation_y.png`, `foundation_corner_front.png`, `foundation_threshold_south.png` | 사용 |
| 그림 이름·좌표·적용 시설 설정 | `Assets/StreamingAssets/Data/balance.json` → `world3d.pixel2d.foundationPreviews` | 사용 |
| 건물 크기·문·가구 자리 | `Assets/StreamingAssets/Data/facilities.json` | 사용 |
| 원본 후보와 기준점 표 | `docs/art/candidates/foundation_v1/` | 보관·비교용, 게임은 읽지 않음 |
| 기존 바닥·가구·건물 통짜 그림 | `Assets/Resources/Pixel2D/{Floors,Props,Buildings}/` | 각 용도로 사용 |

## 가장 쉬운 작업: 같은 부품 그림만 바꾸기

1. 기존 ChatGPT 그림 대화에 **개별 투명 PNG**를 요청한다. 한 칸 직선의 양 끝 차이는 x방향 `(32,-16)`, y방향 `(32,+16)` 픽셀이어야 한다. 큰 완성 건물 그림이나 바닥판을 PNG 안에 넣지 않는다.
2. 새 그림이 마음에 들면 복사본을 보관하고, 위 `Blocks` 폴더의 같은 이름 PNG를 교체한다. **이름과 확장자를 유지하면** 현재 `balance.json` 설정을 그대로 쓸 수 있다. 같은 크기·같은 기준점이라면 JSON이나 C#을 고칠 필요가 없다. `.meta` 파일은 지우지 않는다.
3. PNG 크기나 기준점이 바뀌었다면 `balance.json`의 해당 `anchorX`·`anchorY`를 새 그림의 **왼쪽 위에서 센 픽셀 좌표**로 바꾼다. 기준점은 그림에서 벽이 바닥 격자에 붙는 접합점이다. Unity의 Sprite Pivot 설정과 혼동하지 않는다. 게임 코드는 실제 Sprite Pivot을 읽어 이 접합점을 맞춘다.
4. Unity가 그림을 가져온 뒤 `Assets/Scenes/Main.unity`를 열고 Play한다. 식당으로 카메라를 옮겨 기본 줌과 확대 줌에서 두 방향의 경사, 모서리, 문턱, 바닥 사이 틈을 본다.

새 이름의 PNG를 추가했다면 해당 파일을 Unity Project 창에서 선택해 Inspector의 **Texture Type = Sprite (2D and UI)**, **Sprite Mode = Single**, **Pixels Per Unit = 32**, **Filter Mode = Point**, **Compression = None**, **Generate Mip Maps = Off**로 맞춘다. 같은 이름의 기존 파일을 교체할 때는 현재 `.meta` 설정이 유지된다. Unity의 Pivot은 가운데/아래 가운데 어느 쪽이어도 배치 코드가 실제 값을 읽지만, 팀에서 한 방식으로 통일하면 편하다.

## 배치 설정 바꾸기

`balance.json`의 `world3d.pixel2d.foundationPreviews.canteen`이 현재 식당 설정이다.

```json
"canteen": {
  "rectWidth": 8, "rectHeight": 9,
  "underFloor": "ground_grass", "anchorDrop": 0.171875,
  "x": { "sprite": "foundation_x", "anchorX": 7, "anchorY": 32 },
  "y": { "sprite": "foundation_y", "anchorX": 7, "anchorY": 16 },
  "corner": { "sprite": "foundation_corner_front", "anchorX": 39, "anchorY": 32 },
  "threshold": { "sprite": "foundation_threshold_south", "anchorX": 7, "anchorY": 29 }
}
```

- `sprite`: `Blocks` 폴더의 PNG 파일 이름에서 `.png`를 뺀 값이다. 철자가 다르거나 그림이 없으면 시험 배치는 켜지지 않고 기존 낮은 벽을 그린다.
- `anchorX/Y`: PNG 내부의 접합점이다. **조각 하나만** 어긋나면 해당 조각의 이 값을 먼저 본다.
- `anchorDrop`: 건물 앞쪽 기단 **전체**를 위아래로 조정한다. 숫자를 줄이면 화면에서 올라가고, 늘리면 내려간다. 1/32만큼 바꾸면 원본 화면에서 1픽셀 움직인다. 옆으로 어긋나는 문제나 기울기 오류는 이 값으로 해결하지 않는다.
- `rectWidth/Height`: 이 크기의 건물에서만 시험 부품을 쓴다. 지금 식당 Lv1은 8×9이고 Lv2·3은 다른 크기라 기존 벽으로 돌아간다.
- `underFloor`: 기단 바깥에 보이는 바닥 타일 ID다. `world3d.pixel2d.floors`에 등록된 ID를 적는다.

다른 시설에도 **같은 형태의 앞쪽 두 변과 남쪽 문**을 시험하려면 `foundationPreviews`에 시설 ID를 키로 같은 설정을 하나 더 넣고, 그 시설의 현재 건물 크기를 적는다. 시설 ID와 크기·문 좌표는 `facilities.json`에서 확인한다. 문이 다른 방향에 있거나, 여러 모서리·지붕·높은 벽까지 조립하려면 새 부품과 배치 규칙이 필요하므로 지금 설정만 복사해서 완성 건물로 취급하지 않는다.

## 화면에서 확인할 것

- 바닥 타일과 기단의 두 사선이 평행한가.
- 같은 직선을 반복한 곳에 틈, 겹친 검은 선, 늘어난 도트가 없는가.
- 모서리와 남쪽 문턱이 바닥에 붙고 주민의 출입을 가리지 않는가.
- 기존 뒤벽·가구·캐릭터와 색, 그림자 방향, 외곽선 두께가 어울리는가.

현재 비교 화면은 `docs/art/previews/canteen_foundation_comparison.png`에 있다. 이 화면과 자신의 Play 화면을 나란히 보면 변경한 부분을 찾기 쉽다. 수정이 끝나면 Unity의 변경 파일 목록에서 자신이 바꾼 PNG와 설정만 골라 보관한다.
