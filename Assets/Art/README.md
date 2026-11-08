# Assets/Art

그림은 파일 이름으로 게임 데이터와 연결된다. 규칙은 `docs/spec/09-art-audio.md` 9.7과 그 구현 규칙을 따른다.

| 넣을 곳 | 이름 | 예 |
|---|---|---|
| `Characters/{원형 ID}/` | `{원형 ID}_front.png` (또는 `.psb`), `_back` | `Characters/garon/garon_front.png` |
| `Enemies/{적 ID}/` | `{적 ID}_front.png` | `Enemies/raider/raider_front.png` |
| `Portraits/` | `{원형 ID}_{감정}.png` (감정: calm·joy·anxiety·anger·sorrow·fear) | `Portraits/garon_calm.png` |
| `Portraits/` | `adjutant_{분위기}.png` | `Portraits/adjutant_calm.png` |

- 파일을 넣으면 에디터가 규격(PPU 128, 발 중앙 피벗 등)으로 임포트하고 `Assets/Resources/ArtRegistry.asset`을 다시 만든다. 수동: 메뉴 `Talehold/Art/Rebuild Registry`.
- 그림이 없는 ID는 화이트박스 도형을 쓴다. 같은 이름으로 덮어쓰기만 하면 바뀐다.
- 원형 ID는 `Assets/StreamingAssets/Data/archetypes.json`, 적 ID는 `enemies.json`의 `id`.
- 출처 기록(9.10)을 함께 남긴다.
