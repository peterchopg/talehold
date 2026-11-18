# 선술집 성장 장면 시안 (2026-11-18)

기존 [ChatGPT 그림 대화](https://chatgpt.com/c/6afb2f77-1e84-83ec-b8c8-236f457cc576)에서 제작한 건축 방향 검토용 완성 장면이다. 게임 스프라이트는 아직 아니다. 기준 설계는 `docs/spec/09-art-audio.md`의 「선술집 외관·확장 파일럿」이다.

| 단계 | 그림 | 현재 판정 |
|---|---|---|
| Lv1 | [본채](gen/chatgpt/buildings/tavern_growth_lv1.png) | 한 건물의 형태, 남쪽 입구, 바와 두 식탁이 읽힌다. |
| Lv2 | [서쪽 별채](gen/chatgpt/buildings/tavern_growth_lv2.png) | 양조·저장 공간이 본채에 붙어 있다. 본채의 화덕과 가구 세부는 Lv1에서 다시 그려졌다. |
| Lv3 | [남쪽 증축](gen/chatgpt/buildings/tavern_growth_lv3.png) | Lv2 구조가 대체로 이어지고, 새 식탁과 현관이 있는 남쪽 공간이 읽힌다. |

긴 회반죽·목재 벽면과 낮은 석재 기단을 이어 한 채로 읽히게 한다. 기둥은 모서리·문·별채 접합부에 둔다. 뒷벽의 얕은 처마와 굴뚝은 실내를 덮지 않고, 낮은 앞벽 너머로 주민·바·좌석이 보인다.

세 그림은 독립 생성 이미지라 벽 길이와 가구 배치가 완전히 같지 않다. 부품화 시 `facilities.json`의 기존 카운터·두 식탁 좌표를 유지한다. 픽셀 격자, 2:1 방향별 벽 두께, 투명 가장자리, 문과 칸막이 통행 폭은 게임 기본 줌에서 따로 검사한다.

## Unity 적용 화면

| 단계 | 건물 전체 | 기본 확대율 |
|---|---|---|
| Lv1 | [화면](previews/tavern_facade_lv1.png) | [화면](previews/tavern_facade_lv1_default.png) |
| Lv2 | [화면](previews/tavern_facade_lv2.png) | [화면](previews/tavern_facade_lv2_default.png) |
| Lv3 | [화면](previews/tavern_facade_lv3.png) | [화면](previews/tavern_facade_lv3_default.png) |

원본 부품 시트의 그림자 영역을 투명 처리하고 2D 격자 크기로 축소했다. 이 세 화면은 `MapView2D`가 실제 시설 데이터와 가구 위치를 그린 정적 캡처다. 움직이는 주민과 UI가 있는 `Main` 게임 화면은 이어서 확인해야 한다.
