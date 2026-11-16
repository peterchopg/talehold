# 3D 배경 에셋 (09 9.15)

## 선술집 가구 1차 (2026-11-17, VARCO 3D)

모두 같은 공통 문구(09 9.15 프롬프트 틀) 뒤에 물체 설명을 붙였다. 이미지 50 + 3D 200포인트씩, 8종 합계 2,000포인트(99,150 → 97,550).
설정: GPT Image 2.5, 3D 프롬프트 켬, 1장 → 3D 생성 폴리곤 10K·삼각형·텍스처 1K·PBR 끔 → FBX(피벗 바닥).

| 가구 ID | VARCO 에셋 이름 | 물체 설명 |
|---------|----------------|-----------|
| `round_table` | Stylized Wooden Table | A round wooden tavern table with a thick round top and a single sturdy central leg with cross feet. |
| `stool` | Brown Wooden Stool | A small round wooden stool with three short legs. |
| `barrel` | Wooden Barrel Spigot | A wooden ale barrel standing upright with dark iron hoops and a small tap on the front. |
| `bar_counter` | Wooden Bar Counter | A long straight wooden tavern bar counter section, thick plank top, front panel of simple vertical boards, about three times as long as it is deep. |
| `hearth` | Stylized Stone Fireplace | A stone hearth fireplace with an arched opening and a glowing fire inside, a short chimney breast and a wooden mantel. |
| `shelf` | Wooden Shelf Assortment | A tall wooden wall shelf with mugs, bottles and jars on it. |
| `long_table` | Stylized Wooden Bench | A long rectangular wooden dining table with a thick plank top and four sturdy legs, about four times as long as it is wide. |
| `bench` | Brown Wooden Bench | A long simple wooden bench without a backrest, about four times as long as it is wide. |

![선술집 ×4](props/cast_close_x4.png)
![두 건물 ×2](props/cast_wide_x2.png)

### 관찰
- 도형 가구를 모델로 바꾸자 장면이 바로 게임처럼 읽힌다. 화덕 불빛과 술통·선반의 소품이 분위기를 만든다.
- 여러 칸 가구(카운터·긴 탁자·긴 의자·화덕·선반)는 칸 묶음 하나에 모델 하나를 늘여 맞추니 끊기지 않는다.
- 크기 맞춤은 가로·세로·높이를 따로 늘이므로 높이를 잘못 주면 눌린다(처음 화덕 0.9 → 1.6, 선반 1.5 → 1.7로 고침).
- `long_table`은 기준 그림부터 의자처럼 나와 VARCO가 "Bench"라고 이름 붙였다. 탁자 상판이 얇다. 다시 만들 후보.
- 모델에는 외곽선이 없다(도형만 뒤집은 껍질 외곽선). 도트 렌더에서 크게 거슬리지 않는다.
- 남은 배경: 벽·바닥·지붕(지금은 단색 도형), 식당·숙소 가구, 마을 외부(나무·우물·길).
