# 식당 Lv1 건축 부품과 제작 절차

식당 Lv1의 열린 형태를 1× 도트 부품으로 조립한다. 목재 마루 위에 재사용한 석재 기단과 새 회반죽 벽을 올리고, 남쪽 문에 그릇 간판을 단다. 낮은 앞쪽을 통해 식탁·의자·화덕과 주민이 보인다. [아트 명세 9.20](../spec/09-art-audio.md)과 [마을 명세 15.2](../spec/15-village.md)를 따른다.

![기존 바닥·가구·주민을 사용해 조립한 정적 식당 견본](pixel2d/canteen_lv1_assembly.png)

![기와 지붕과 앞벽을 얹은 닫힌 식당 견본](pixel2d/canteen_lv1_closed.png)

닫힌 외관은 황토색 기와 맞배지붕과 앞벽으로 구성한다. 카메라 중심이 식당 내부 칸으로 들어가면 지붕·앞벽을 숨기고 기존 기단·가구·주민을 보여 준다. 벽이나 문턱을 지나는 동안 열린 상태를 유지하며, 건물 범위를 벗어나면 다시 닫힌다. 선술집은 별도로 판정한다.

## 다음 건물에도 적용할 작업 방식

1. **게임의 장소 데이터부터 읽는다.** 식당 Lv1은 `[6,21,8,9]`, 남쪽 문 `(9,29)`, 식탁 `(8,24)·(11,24)`, 화덕 `(11,28)`이다. 문 양옆에 문턱과 기둥을 배치하고 간판은 통행의 오른쪽에 단다. 가구와 주민은 게임의 기존 위치 데이터를 쓴다.
2. **부품을 정수 격자에서 만든다.** PNG의 좌상단을 원점으로 앵커와 끝점을 적는다. `+x=(32,-16)`, `+y=(32,+16)`이며, 벽은 한 구간당 32px 폭이다. 끝점은 다음 조각의 시작점으로 사용하고 기둥은 벽 전체를 반복하는 대신 모서리와 필요한 구조점에 둔다.
3. **조립 장면에서 색과 역할을 본다.** 기존 바닥·식탁·화덕·캐릭터와 함께 비교한다. 이 식당의 밝은 회반죽과 낮은 채도의 창은 주변과 명암을 맞추고, 출입구 간판과 화덕이 식당의 용도를 드러낸다. 접합 규격을 통과한 후보도 기본 줌에서 역할이 읽힐 때까지 조정한다.
4. **실게임에 연결하고 확인한다.** `Main.unity`에서 식당으로 이동해 기본 3×와 근접 4×, 낮·밤을 본다. 입구 통과, 의자에 앉기, 화덕에서 요리하기를 확인한다. 식당을 강화했을 때 새 문과 가구가 기존 상위 레벨 렌더링에 맞는지도 본다.

## 출력과 적용

게임용 리소스를 갱신할 때는 `python docs/art/tools/art_factory.py register canteen`을 실행한다. 아래 레시피 명령은 정적 장면 미리보기를 만드는 데 사용한다.

- `Assets/Resources/Pixel2D/Buildings/canteen_lv1/`에 부품 PNG 17장과 엔진이 읽는 `kit.json`을 둔다. 기단 직선 x/y·앞 모서리·남쪽 문턱 4장을 기존 승인본에서 재사용했다. 벽/창 x/y와 구조 기둥·문기둥·간판 기둥 7장은 아래 레시피로 생성한다. 닫힌 외관용 roof.png와 2칸 폭의 doorway.png도 같은 레시피에서 생성한다.
- `balance.json`의 `world3d.pixel2d.buildingKits.canteen`이 폴더 ID를 가리킨다. 배치 코드가 직사각형, 치수, 남쪽 문과 필수 스프라이트를 확인해 Lv1 홀, Lv2 동쪽 주방, Lv3 남쪽 증축을 조립한다.
- 마루는 기존 나무 타일을 벽 중심선에서 자른다. 밖의 지면과 길은 기존 지면 경로에서 그린다. 시각적인 기단 내림은 5px이며 격자 접합점에는 영향을 주지 않는다. 지붕은 15.2의 열린 실내 표현을 따른다.

```powershell
python docs/art/tools/make_canteen_lv1.py --preview docs/art/pixel2d/canteen_lv1_assembly.png --closed-preview docs/art/pixel2d/canteen_lv1_closed.png
```

레시피는 PNG 크기·투명도·앵커와 끝점 범위를 검사한다. 재실행 결과의 파일 해시가 일치했다. 실제 맵 데이터 검사에서 38개 배치, 문 `(9,29)`에 문턱만 놓이는 규칙, Lv2의 기존 렌더링 선택을 확인했다. 미리보기는 기존 주민 그림을 고정 위치에 둔 정적 장면이다. Unity 배치 실행은 라이선스 연결에서 막혔으며, 가림과 주민의 실제 행동은 Main에서 확인한다.

## Lv2 동쪽 주방

Lv1의 식사 홀 지붕과 남쪽 출입구를 재사용한다. 동쪽 증축에는 낮은 기와지붕과 굴뚝을 붙인다. 열린 상태에서는 낮은 칸막이로 홀과 주방을 나누고, 기존 통로 (13,26) 양쪽 벽 조각을 비운다. 가구와 통행은 시설 데이터의 배치를 그대로 따른다.

- [열린 조립 견본](pixel2d/canteen_lv2_open.png)
- [닫힌 조립 견본](pixel2d/canteen_lv2_closed.png)

```powershell
python docs/art/tools/make_canteen_lv1.py --lv2-preview docs/art/pixel2d/canteen_lv2_open.png --lv2-closed-preview docs/art/pixel2d/canteen_lv2_closed.png
```

## Lv3 남쪽 식사 공간 증축

남쪽으로 3칸을 늘려 식탁 두 개와 식사 자리 8개를 더한다. 출입구와 문턱은 (9,32)에 맞추고, 주방과 식사 홀 사이의 칸막이를 모두 걷어 하나의 실내로 연결한다. 홀과 주방의 지붕을 남쪽으로 연장하고, 증축부의 창문과 기둥은 기존 벽 모듈을 사용한다.

- [열린 내부 조립](pixel2d/canteen_lv3_open.png)
- [닫힌 외관 조립](pixel2d/canteen_lv3_closed.png)

```powershell
python docs/art/tools/make_canteen_lv1.py --lv3-preview docs/art/pixel2d/canteen_lv3_open.png --lv3-closed-preview docs/art/pixel2d/canteen_lv3_closed.png
```
