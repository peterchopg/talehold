# 주역 캐릭터 외형 설정 (도트 시트용)

> 아래 원형의 이름·직무·개인색을 3D 원화에 계승한다. 신체 비례·리그·동작 납품 기준은 09 §9.0.4~5 및 §9.0.9를 따른다.

원형 12명의 겉모습입니다. 종족·나이·기본 직무·대표 특성·기본 장비의 기준은 `archetypes.json`입니다. 성별도 같은 데이터의 `gender`를 따릅니다([캐릭터 명세 3.4](../spec/03-characters.md)). 머리·옷 등 외형 제안을 바꿀 때는 이 표를 고치고 시트를 다시 만듭니다.

- 시트 규격과 프롬프트 틀: `docs/spec/09-art-audio.md` 9.14
- 피부색 기준(`placeholderArt.skin`): 사람 F0C9A0, 엘프 F7E1C8, 오크 8FAE6A, 드워프 D9A07E
- 우선순위: **M**(중간발표 전) 8명 먼저, **F** 4명은 그다음

| 우선 | ID | 이름 | 데이터 (종족·나이·직무·특성·장비) | 겉모습 (프롬프트에 넣는 문장) |
|------|----|------|----------------------------------|-------------------------------|
| M | `garon` | 가론 | 오크·성인·농부·겁쟁이·쇠스랑 | a big gentle green-skinned orc farmer with small tusks, timid hunched posture and nervous eyes, wide straw hat, patched olive tunic, rope belt, holding a pitchfork |
| M | `bron` | 브론 | 드워프·성인·대장장이·자존심·도끼 | a stocky proud dwarf blacksmith with a braided copper-red beard, chest puffed out, rolled sleeves, thick leather smith apron, a hammer at the belt and an axe on the back |
| M | `riel` | 리엘 | 엘프·청년·병사·편견·지팡이 | a slim young elf with long silver-blonde hair and pointed ears, haughty expression, teal militia tunic with a light cape, holding a wooden staff |
| M | `thor` | 토르 | 사람·성인·병사·용감·창·가죽 갑옷 | a broad-shouldered brave human soldier with short black hair and stubble, brown leather armor, red scarf, holding a spear |
| M | `mira` | 미라 | 사람·청년·요리사·다정·부엌칼 | a kind young human woman cook with auburn hair in a bun under a headscarf, cream dress with a white apron, warm smile, a ladle at the belt |
| M | `hanel` | 하넬 | 사람·성인·치유사·겸손 | a calm humble human healer woman with light brown hair in a low ponytail, lavender and white robe, herb satchel across the body |
| M | `albert` | 알버트 | 사람·성인·정찰병·명예·활·가죽 갑옷 | an upright honorable human scout man with a neat mustache, dark green hooded cloak over leather armor, quiver and bow on the back |
| M | `cedric` | 세드릭 | 사람·성인·기사·충직·검·사슬 갑옷 | a loyal human knight with short blond hair, chainmail with a blue tabard showing a white tower emblem, sword at the hip, small round shield |
| F | `pia` | 피아 | 사람·아이·직무 없음·열린 마음 | a curious small human girl with two pigtails and freckles, oversized beige tunic with rolled sleeves, bare feet in simple sandals |
| F | `oswald` | 오스왈드 | 드워프·노인·여관 주인·독설 | an old grumpy dwarf innkeeper, bald head, long white beard tucked into his belt, bushy eyebrows, maroon vest over a white shirt, a towel on the shoulder |
| F | `gruk` | 그룩 | 오크·청년·인부·광전사·도끼 | a young muscular green orc laborer with a black mohawk, bare arms with red war paint stripes, torn sleeveless shirt, rope belt, a big axe |
| F | `ella` | 엘라 | 엘프·성인·채집꾼·일벌레·활 | a busy elf gatherer woman with a long brown braid and pointed ears, green and brown forager clothes, a basket on the back, a short bow |

## 진행 (2026-11-17)

- **12명 완료**: M 8명(가론·브론·리엘·토르·미라·하넬·알버트·세드릭) + F 4명(피아·오스왈드·그룩·엘라). `Assets/Art/Characters/{id}/{id}_sheet.png`(정리본)과 `{id}_raw.png`(원본).
- 정리 키: 성인 44 px, 드워프 노인 오스왈드 40 px(`--height 40`), 아이 피아 34 px(`--height 34`). 브론·그룩 같은 체형 차이는 생성 그림 그대로 둔다.
- 한눈에 보기: `docs/art/cast/sheets_all12.png`. 선술집·식당 장면: `docs/art/cast/cast_*.png`.
- F 4명부터는 눕기를 "웅크려 좁게"로 요청했다. 그래도 오스왈드·엘라의 눕기는 조금 잘린다.

![주역 12명 시트](cast/sheets_all12.png)
![두 건물 ×2](cast/cast_wide_x2.png)
![선술집 ×4](cast/cast_close_x4.png)

### 알려진 문제 (다음에 고칠 것)
- **눕기 칸이 잘린다**: 누운 인물이 32 px보다 넓어 양옆이 잘린다. 눕기만 따로 줄이거나 칸을 넓힌다.
- **가론에 땀방울·Z 표시가 남았다**: 첫 요청에 "효과 없이"를 넣지 않았다. 다시 생성하거나 지운다.
- **하넬 옷이 라벤더가 아니라 베이지**, 리엘 옷이 청록보다 갈색에 가깝다: 색 지시가 기준 그림의 따뜻한 팔레트에 묻혔다. 필요하면 "옷 색만 바꿔 줘"로 고친다.
- 앉기 그림은 무릎 꿇은 자세에 가깝다(의자에 앉은 모습과 다름). 의자 높이 보정으로 쓰는지 확인이 필요하다.
- 피아는 "두 갈래 머리"가 아니라 한 갈래로 나왔다.

## 브론 life 시험 (2026-11-17)

생활 동작 32칸을 생성하고 괭이 준비 칸을 교체했다. [시험 기록](bron-life-trial.md)에 생성 조건·재현 명령·시각 확인과 남은 문제를 둔다.

## 미라 life 시트 (2026-11-17)

생활 동작 32칸을 만들고 괭이 준비 칸 하나를 수정본에서 교체했다. [생성·정리 기록](mira-life-trial.md)에 원본과 재현 명령을 둔다.

## 하넬 life 시트 (2026-11-17)

생활 동작 32칸을 만들고 괭이 준비 칸 하나를 수정본에서 교체했다. [생성·정리 기록](hanel-life-trial.md)에 원본과 재현 명령을 둔다.

## 가론 life 시트 (2026-11-17)

생활 동작 32칸을 만들었다. [생성·정리 기록](garon-life-trial.md)에 원본과 재현 명령을 둔다.

## 리엘 life 시트 (2026-11-17)

생활 동작 32칸을 만들었다. [생성·정리 기록](riel-life-trial.md)에 원본과 재현 명령을 둔다.

## 토르 life 시트 (2026-11-17)

생활 동작 32칸을 만들었다. [생성·정리 기록](thor-life-trial.md)에 원본과 재현 명령을 둔다.

## 알버트 life 시트 (2026-11-17)

생활 동작 32칸을 만들었다. [생성·정리 기록](albert-life-trial.md)에 시안 선택과 재현 명령을 둔다.

## 세드릭 life 시트 (2026-11-17)

생활 동작 32칸을 만들었다. [생성·정리 기록](cedric-life-trial.md)에 원본과 재현 명령을 둔다.

## 피아 life 시트 (2026-11-17)

아이 키에 맞춘 생활 동작 32칸을 만들었다. [생성·정리 기록](pia-life-trial.md)에 원본과 재현 명령을 둔다.

## 오스왈드 life 시트 (2026-11-17)

드워프 노인 키에 맞춘 생활 동작 32칸을 만들었다. [생성·정리 기록](oswald-life-trial.md)에 원본과 재현 명령을 둔다.

## 그룩 life 시트 (2026-11-17)

생활 동작 32칸을 만들었다. [생성·정리 기록](gruk-life-trial.md)에 원본과 재현 명령을 둔다.

## 엘라 life 시트 (2026-11-17)

생활 동작 32칸을 만들었다. [생성·정리 기록](ella-life-trial.md)에 원본과 재현 명령을 둔다.

## 생활 동작 전체 (2026-11-17)

**12명 모두 life 32칸 시트가 준비됐다.** [전체 재생과 검사 기록](life-all12.md)을 본다. 실제 게임에서 자연스럽게 선택된 장면은 브론의 대장간 작업만 확인했다.
