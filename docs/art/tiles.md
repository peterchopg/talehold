# 바닥·벽·지붕 타일 (09 9.16)

## 1차 (2026-11-17, ChatGPT 이미지)

캐릭터 시트를 만든 ChatGPT 대화에서 이어서, 8가지 타일을 한 장(4×2 격자, 흰 띠로 구분)으로 받았다.
`docs/art/tools/slice_tiles.py`로 칸을 잘라 32×32로 줄였다(가장자리 6 px 잘라 흰 띠 제거). 원본은 `tiles_raw.png`.

> 프롬프트: Now environment textures in the same pixel art style and warm palette as these characters. Make one image with 8 square seamless tileable pixel art textures in a grid of 4 columns x 2 rows, with a clear gap of plain white between tiles. Each tile is a flat top-down orthographic texture (no perspective, no objects, no text, no outlines), about 32x32 pixels of detail, and must tile seamlessly on all four edges. Row 1: (1) wooden floor planks for a tavern interior, (2) warm cream plaster wall with a few subtle cracks, (3) grey rough stone wall blocks, (4) red-brown clay roof tiles in overlapping rows. Row 2: (5) dark blue-grey slate roof tiles in overlapping rows, (6) short grass, (7) packed brown dirt path, (8) grey cobblestone paving.

| 타일 ID | 쓰는 곳 |
|---------|---------|
| `floor_wood` | 선술집 바닥 |
| `wall_plaster` | 선술집 벽·박공 |
| `wall_stone` | 식당 벽·박공 |
| `roof_clay` | 선술집 지붕 |
| `roof_slate` | 식당 지붕 |
| `ground_grass` | 땅 (밝기 ×1.25, 대비 ×0.85로 손봄) |
| `ground_dirt` | 길 (밝기 ×1.12, 대비 ×0.9) |
| `ground_cobble` | 식당 바닥 |

3×3 이어 붙인 확인: ![](tiles/tiles_preview.png)

| 지붕 덮음 ×2 | 지붕 걷음 ×4 |
|---|---|
| ![](tiles/cast_roof_on_x2.png) | ![](tiles/cast_close_x4.png) |

![두 건물 ×2](tiles/cast_wide_x2.png)

### 관찰
- 이음매는 3×3으로 이어 붙여도 거의 보이지 않는다.
- 상자 면 UV를 실제 크기(유닛)로 주어 벽 높이·지붕 길이가 달라도 늘어나지 않는다. 낮춘 벽은 메시를 바꿔 끼워 텍스처가 눌리지 않는다.
- 쿼터뷰에서 바닥은 세로로 반쯤 눌려 보여 32 px 도트가 건너뛰며 깨졌다. 텍스처에 밉맵을 켜니(점 필터 유지) 많이 줄었다.
- 풀은 아직 조금 자글자글하다. 넓은 땅은 더 단순한 타일(큰 무늬, 적은 색)이 나을 수 있다.
- 남은 것: 창문·문틀, 지붕 처마 끝, 땅의 변화(풀 사이 흙·꽃), 성벽.
