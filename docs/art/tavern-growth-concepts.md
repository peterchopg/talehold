# 선술집 성장 장면 시안 (2026-11-18)

기존 [ChatGPT 그림 대화](https://chatgpt.com/c/6afb2f77-1e84-83ec-b8c8-236f457cc576)에서 제작한 건축 방향 검토용 완성 장면이다. 이 장면 자체는 게임 스프라이트가 아니며, 이후 만든 방향별 벽 부품을 게임에 연결했다. 기준 설계는 `docs/spec/09-art-audio.md`의 「선술집 외관·확장 파일럿」이다.

| 단계 | 그림 | 현재 판정 |
|---|---|---|
| Lv1 | [본채](gen/chatgpt/buildings/tavern_growth_lv1.png) | 한 건물의 형태, 남쪽 입구, 바와 두 식탁이 읽힌다. |
| Lv2 | [서쪽 별채](gen/chatgpt/buildings/tavern_growth_lv2.png) | 양조·저장 공간이 본채에 붙어 있다. 본채의 화덕과 가구 세부는 Lv1에서 다시 그려졌다. |
| Lv3 | [남쪽 증축](gen/chatgpt/buildings/tavern_growth_lv3.png) | Lv2 구조가 대체로 이어지고, 새 식탁과 현관이 있는 남쪽 공간이 읽힌다. |

긴 회반죽·목재 벽면과 낮은 석재 기단을 이어 한 채로 읽히게 한다. 기둥은 모서리·문·별채 접합부에 둔다. 뒷벽의 얕은 처마와 굴뚝은 실내를 덮지 않고, 낮은 앞벽 너머로 주민·바·좌석이 보인다.

지붕을 덮은 외관과 기존 열린 실내를 같은 건물의 두 표현으로 만드는 후속 작업은 [선술집 지붕·외벽 그림 요청서](tavern-roof-brief.md)를 따른다.

세 그림은 독립 생성 이미지라 벽 길이와 가구 배치가 완전히 같지 않다. 부품화 시 `facilities.json`의 기존 카운터·두 식탁 좌표를 유지한다. 픽셀 격자, 2:1 방향별 벽 두께, 투명 가장자리, 문과 칸막이 통행 폭은 게임 기본 줌에서 따로 검사한다.

## 게임 내 모듈 조립

`Assets/Resources/Pixel2D/Buildings/tavern/kit.json`이 방향별 목골조 벽, 따뜻한 창문, 앞난간, 맥주잔 간판과 지붕을 조립한다. 석재 기단은 기존 공용 부품을 사용한다. Lv2에는 본채 서쪽에 낮은 술 저장고가 붙고, Lv3에는 남쪽에 돌바닥 테라스가 추가된다. 카메라가 안으로 들어가면 지붕과 앞벽이 숨고 카운터와 좌석이 드러난다. 건물을 옮겨도 현재 시설 좌표에서 조립한다.

```powershell
python docs/art/tools/art_factory.py register tavern
```

## 이전 Unity 적용 화면

| 단계 | 건물 전체 | 기본 확대율 |
|---|---|---|
| Lv1 | [화면](previews/tavern_facade_lv1.png) | [화면](previews/tavern_facade_lv1_default.png) |
| Lv2 | [화면](previews/tavern_facade_lv2.png) | [화면](previews/tavern_facade_lv2_default.png) |
| Lv3 | [화면](previews/tavern_facade_lv3.png) | [화면](previews/tavern_facade_lv3_default.png) |

원본 부품 시트의 그림자 영역을 투명 처리하고 2D 격자 크기로 축소했다. 위 세 화면은 `MapView2D`가 실제 시설 데이터와 가구 위치를 그린 정적 캡처다. [Main 게임 화면의 Lv1 캡처](previews/tavern_main_lv1.png)에서도 같은 외벽과 입구가 HUD와 함께 표시된다. 주민 가림은 `drink` 동작의 임시 확인 장면에서 가론을 선술집 안에 두고 검사했다. 이는 실제 AI가 선술집을 찾아간 증거는 아니다.

Lv3은 기존 목재 홀의 남쪽 끝에 이음 기둥을 세우고, 새 두 행의 현관에 석재 바닥과 낮은 외벽을 둔다. Lv2의 서쪽 별채와 본채 가구는 같은 자리에 남는다. [Lv3 전체 화면](previews/tavern_facade_lv3.png)과 [기본 확대율](previews/tavern_facade_lv3_default.png)에서 새 부분을 비교할 수 있다.
