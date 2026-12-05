# 주민 초상 다시 만들기 (v2)

> 2026-12-05 시작. 근거: 11 Q83의 사용자 답(다시 만든다, 지금 그림은 AI 티가 나고 어색하다, 수집형 게임의 스탠딩 일러스트 수준을 바란다). 도구는 사용자의 ChatGPT 유료 플랜 계정이다. 추가 비용은 없다.
> 상태: **14명 전신과 평온 얼굴을 지금 3D 아바타에 맞춰 다시 그려 게임에 넣었다**(2026-12-06, 사용자 지시 "지금 아바타에 맞춰줘"). 남은 것은 표정(기쁨·슬픔부터)이다.
> **화풍 결정(사용자 2026-12-05)**: 미라 첫 장(차분하게 선 자세, 수수한 마감)이 기준 그림이다. 표정과 자세를 더 크게 준 둘째 장은 쓰지 않는다. 사용자가 14명을 승인했고(2026-12-06), 내려받아 후처리한 뒤 `Assets/Art/Portraits`의 28장을 바꿨다.

## 지킬 것

- 생성 문구에 게임·작가·작품·회사 이름을 넣지 않는다(09 9.0.4). 화풍은 요소로 적는다.
- 참고 그림으로는 이 작업에서 승인된 Talehold 그림만 붙인다. 남의 그림을 붙이지 않는다.
- **머리·피부색·옷은 지금 3D 아바타와 같게 그린다**(사용자 2026-12-06). 아바타가 갑옷·활·바구니를 갖춘 인물은 초상도 같다. 손에는 아무것도 들지 않는다. (처음 규칙 "직무 소품을 그리지 않는다, 옷은 평상복"은 이 지시로 바뀌었다.)
- 만든 그림마다 `docs/art/asset-sources.csv`에 도구·날짜·문구 위치를 적는다.
- 한 번에 만드는 장수를 사용자에게 먼저 알린다.

## 지금 그림이 어색한 까닭과 고치는 법

| 까닭 | 고치는 법 |
|---|---|
| 인물마다 화풍이 조금씩 다르다 | 화풍 문단을 한 글자도 바꾸지 않고 모든 문구 앞에 붙인다. 첫 승인 그림을 기준 그림으로 삼아 다음 인물을 만들 때 함께 붙인다 |
| 자세가 모두 비슷한 정면이다 | 인물마다 성격에서 나온 자세와 실루엣을 따로 적는다(무게 중심, 손의 위치, 고개 각도) |
| 손·장식·옷 주름이 뭉개진다 | 세부를 줄인다. 장식은 인물마다 눈에 띄는 것 하나만. 손이 보이는 자세는 단순한 모양으로 적는다. 어색한 장은 버리고 다시 뽑는다 |
| 피부와 천이 매끈한 플라스틱 같다 | 질감을 재료별로 적는다(거친 리넨, 낡은 가죽, 무딘 쇠). 광택은 금속과 눈에만 |
| 빛이 어디서 오는지 모호하다 | 빛을 하나로 정한다(왼쪽 위의 따뜻한 주광, 오른쪽 뒤의 옅은 차가운 테두리 빛) |

## 화풍 문단 (모든 문구의 앞에 그대로 붙인다)

```
Full-body standing character illustration for a fantasy colony game, 2D anime-influenced game art with a polished commercial finish.
Clean confident line art with varied line weight: thicker on the outer silhouette, thinner for inner folds and facial features.
Cel shading with two clear shadow steps plus soft gradient blending only on skin and hair; no painterly smearing, no airbrushed plastic look.
Lighting: one warm key light from the upper left, a faint cool rim light from the back right. Highlights only on metal, eyes and hair.
Materials read clearly: rough linen and wool, worn leather, dull iron, unpolished wood.
Proportions: realistic 7 to 7.5 heads tall for adults (not chibi), expressive face with clearly drawn eyes, natural hands with five fingers in a simple pose.
Muted earthy medieval frontier palette with one saturated personal accent color on one garment.
Composition: the whole figure from the top of the head to the soles of the shoes, centered, slight three-quarter view, feet on the same ground line, generous margin around the figure.
Plain flat light-gray background, no scenery, no text, no logo, no watermark, no frame, no cast shadow on the background.
Late-medieval commoner clothing of a small frontier fortress village. No modern items, no armor unless stated, no weapons, no tools of a trade.
```

## 인물 문단

### 미라 (`mira`) — 사람, 청년, 여성. 다정함. 개인 색: 따뜻한 주황빛 붉은색

```
Character: Mira, a kind young human woman in her early twenties, a villager of a frontier fortress.
Face: soft round face, warm hazel eyes, a small genuine closed-mouth smile, light freckles across the nose.
Hair: auburn hair gathered in a loose low bun under a cream linen headscarf, a few strands escaping at the temples.
Build: average height, slightly sturdy working build, relaxed shoulders.
Clothing: a cream ankle-length linen dress with sleeves rolled to the forearm, a laced warm rust-orange wool bodice (the personal accent color), a plain cloth belt with a small leather pouch, worn brown ankle boots.
Pose: weight on one leg, one hand resting lightly on the opposite forearm in front of her waist, head tilted slightly toward the viewer as if listening. Open, approachable silhouette.
Mood: calm and attentive.
```

### 오스왈드 (`oswald`) — 드워프, 노인, 남성. 독설. 개인 색: 짙은 적갈색

```
Character: Oswald, an old sharp-tongued dwarf man, a villager of a frontier fortress.
Face: deeply lined face, heavy bushy white eyebrows drawn low, small shrewd dark eyes looking sideways at the viewer, a skeptical flat mouth.
Hair: bald head, a long white beard braided once near the end and tucked into his belt.
Build: dwarf proportions, about 4.5 heads tall, very broad shoulders and chest, short thick legs, large hands.
Clothing: a deep maroon wool vest (the personal accent color) over a cream linen shirt with sleeves pushed up over thick forearms, dark brown trousers, a wide worn leather belt with a plain iron buckle, heavy boots.
Pose: arms crossed over his chest, chin slightly raised, feet planted wide. Compact, immovable silhouette.
Mood: unimpressed, but not hostile.
```

### 나머지 12명 (초안, 2026-12-06. 아직 만들지 않았다)

만들 때는 문구 앞에 "in exactly the same art style as the first image"를 붙이고 같은 대화에서 잇는다. 병사·기사도 평상복이다(갑옷·무기 없음). 개인 색은 서로 겹치지 않게 골랐다. **기록: 이 절의 인물 문단과 개인 색은 첫 판(2026-12-05~06 새벽)에 쓴 것이다. 지금 그림은 아래 "아바타에 맞춰 다시 그리기"의 방법으로 만들었고, 옷과 색은 아바타 원안을 따른다.** 종족 키는 넣을 때 맞춘다(그림은 각자 화면을 채운다).

| ID | 종족·나이·성별 | 핵심 성격 | 개인 색 |
|---|---|---|---|
| `garon` | 오크·성인·남 | 겁쟁이 | 해바라기 노랑 |
| `bron` | 드워프·성인·남 | 자존심 | 짙은 호박색 |
| `riel` | 엘프·청년·남 | 편견 | 청록 |
| `thor` | 사람·성인·남 | 용감 | 진홍 |
| `hanel` | 사람·성인·여 | 겸손 | 연보라 |
| `albert` | 사람·성인·남 | 명예 | 솔잎 초록 |
| `pia` | 사람·아이·여 | 열린 마음 | 산호 분홍 |
| `cedric` | 사람·성인·남 | 충직 | 선명한 파랑 |
| `gruk` | 오크·청년·남 | 광전사 | 보라 |
| `ella` | 엘프·성인·여 | 일벌레 | 봄 연두 |
| `ian` | 반엘프·청년·여 | 열린 마음 | 장밋빛 자주 |
| `naru` | 트롤·성인·남 | 다정함 | 터키옥 |

```
Character: Garon, a big gentle timid orc man, a villager of a frontier fortress.
Face: broad green-skinned face, small blunt tusks, worried upturned brows, small nervous eyes glancing to the side, a hesitant closed mouth.
Hair: short dark hair under a wide worn straw hat.
Build: very tall and heavy, 7 heads tall, thick arms, but shoulders hunched forward to look smaller.
Clothing: a patched olive linen tunic, a sunflower-yellow neckerchief (the personal accent color), a rope belt, loose brown trousers, heavy worn boots.
Pose: both large hands clasped together in front of his belly, head slightly lowered, knees a little bent. A big rounded silhouette that tries to shrink.
Mood: shy and apologetic, harmless.
```

```
Character: Bron, a proud stocky dwarf man in his prime, a villager of a frontier fortress.
Face: square face, strong nose, confident level gaze straight at the viewer, a slight self-satisfied smile.
Hair: thick copper-red hair tied back, a full copper-red beard in two neat short braids.
Build: dwarf proportions, about 4.5 heads tall, barrel chest pushed out, thick forearms.
Clothing: a dark gray wool tunic with sleeves rolled above the elbow, a deep amber sash tied at the waist (the personal accent color), a wide leather belt, dark trousers, sturdy boots.
Pose: fists on his hips, chest out, feet apart, chin level. A wide proud triangular silhouette.
Mood: proud and sure of himself.
```

```
Character: Riel, a slim haughty young elf man, a villager of a frontier fortress.
Face: narrow fine-boned face, pointed ears, pale gray eyes looking down his nose at the viewer, one eyebrow slightly raised, thin closed lips.
Hair: long straight silver-blond hair, loose, tucked behind one ear.
Build: tall and slender, 7.5 heads tall, narrow shoulders, long neck.
Clothing: a neat teal wool tunic with a high collar (the personal accent color), a narrow leather belt, pale gray fitted trousers, soft tall boots, a short light-gray shoulder cape.
Pose: standing very straight, one hand holding the opposite elbow, the other hand loosely at his chin, weight on the back foot. A tall narrow closed silhouette.
Mood: aloof and judging.
```

```
Character: Thor, a brave broad-shouldered human man in his thirties, a villager of a frontier fortress.
Face: weathered face, short stubble, a small old scar through one eyebrow, steady dark eyes, a calm closed-mouth half smile.
Hair: short black hair.
Build: tall, strong shoulders and arms, 7.5 heads tall.
Clothing: a plain off-white linen shirt open at the collar, a worn brown leather jerkin (not armor), a crimson scarf loosely around the neck (the personal accent color), dark trousers, tall worn boots.
Pose: feet shoulder-width apart, thumbs hooked in his belt, shoulders open, facing the viewer squarely. A solid upright silhouette.
Mood: steady and dependable.
```

```
Character: Hanel, a calm humble human woman in her thirties, a villager of a frontier fortress.
Face: gentle oval face, soft gray-green eyes lowered slightly, a faint modest smile.
Hair: light brown hair in a low ponytail over one shoulder.
Build: average height, slender, shoulders slightly drawn in.
Clothing: a long off-white linen dress, a lavender wool overdress with simple side lacing (the personal accent color), a plain cloth belt, soft brown shoes.
Pose: both hands folded loosely in front of her waist, head bowed just a little, feet together. A quiet narrow silhouette.
Mood: modest and serene.
```

```
Character: Albert, an upright honorable human man in his forties, a villager of a frontier fortress.
Face: lean face, a neat trimmed mustache, clear direct eyes, composed serious mouth.
Hair: short neat brown hair graying at the temples.
Build: tall and lean, very straight back, 7.5 heads tall.
Clothing: a pine-green wool cloak with the hood down, fastened at one shoulder with a plain iron pin (the personal accent color), a tan linen shirt, a brown leather belt, gray trousers, well-kept boots.
Pose: standing at ease with one hand flat on his chest and the other at his side, head high. A clean vertical silhouette.
Mood: dignified and principled.
```

```
Character: Pia, a curious small human girl about eight years old, a villager of a frontier fortress.
Face: round face, freckles, big bright brown eyes looking up, an open delighted smile showing a gap in her teeth.
Hair: two short uneven brown pigtails tied with coral-pink ribbons (the personal accent color).
Build: child proportions, about 5 heads tall, thin arms and legs.
Clothing: an oversized beige linen tunic with rolled sleeves worn as a dress, a cord belt, simple sandals, a scraped knee.
Pose: standing on tiptoe leaning slightly forward, hands clasped behind her back, head tilted up. A small springy silhouette.
Mood: curious and unafraid.
```

```
Character: Cedric, a loyal earnest human man in his late twenties, a villager of a frontier fortress.
Face: open honest face, strong jaw, attentive blue eyes, a serious but gentle closed mouth.
Hair: short tidy blond hair.
Build: tall, athletic, upright, 7.5 heads tall.
Clothing: a bright blue quilted cloth doublet, clean and carefully buttoned (the personal accent color), a white linen collar showing, a leather belt, gray trousers, polished plain boots.
Pose: standing at attention, heels together, right fist held over his heart, left arm straight at his side. A formal symmetrical silhouette.
Mood: devoted and sincere.
```

```
Character: Gruk, a hot-blooded muscular young orc man, a villager of a frontier fortress.
Face: green-skinned angular face, short sharp tusks, fierce amber eyes, a wide challenging grin.
Hair: a black mohawk, shaved sides.
Build: tall, lean and very muscular, bare arms, 7.5 heads tall.
Clothing: a torn sleeveless dark gray shirt, a violet cloth sash knotted at the hip (the personal accent color), cloth wraps on both forearms, rough brown trousers, worn boots.
Pose: leaning forward on the front foot, one fist pressed into the other open palm at chest height, shoulders rolled forward. A forward-tilted aggressive silhouette.
Mood: restless and eager, not cruel.
```

```
Character: Ella, a hard-working brisk elf woman, a villager of a frontier fortress.
Face: slim tanned face, pointed ears, focused green eyes, a small tired but determined smile, a smudge of dirt on one cheek.
Hair: a long brown braid over one shoulder, a few loose hairs.
Build: tall and wiry, 7.5 heads tall, sleeves pushed up over lean forearms.
Clothing: a brown linen work dress hitched up at one side over dark leggings, a spring-green wool vest (the personal accent color), a belt with two small pouches, scuffed soft boots.
Pose: mid-motion, pushing one sleeve higher up her arm with the other hand, weight forward as if about to walk off. A lean active silhouette.
Mood: busy and purposeful.
```

```
Character: Ian, an open-minded friendly young half-elf woman, a villager of a frontier fortress.
Face: heart-shaped face, slightly pointed ears, bright violet-gray eyes, an easy open smile.
Hair: shoulder-length wavy dark hair with one thin braid at the side.
Build: average height, light build, 7 heads tall.
Clothing: a cream linen blouse with loose sleeves, a rose-magenta wool wrap skirt over dark leggings (the personal accent color), a wide cloth belt, a small leather satchel at the hip, ankle boots.
Pose: one hand raised in a small relaxed wave, the other holding the satchel strap, weight on one hip. An open welcoming silhouette.
Mood: warm and curious about others.
```

```
Character: Naru, a kind gentle troll man, a villager of a frontier fortress.
Face: long face with mossy gray-green skin, a large rounded nose, big leaf-shaped ears, small lower tusks, soft sleepy dark eyes, a slow friendly smile.
Hair: short tufted dark-green hair.
Build: very tall and lanky, 8 heads tall, long arms reaching past the knees, large gentle hands, slightly stooped.
Clothing: a long undyed linen tunic to the knee, a turquoise woven shawl over the shoulders (the personal accent color), a braided cord belt with a few dried herbs tucked in, bare shins, simple leather sandals.
Pose: stooping a little toward the viewer, one large hand held out palm up as if offering help, the other resting at his side. A tall bending silhouette.
Mood: patient and caring.
```

## 차례

1. 미라를 두세 장 만든다 → 가장 나은 장을 고른다.
2. 그 장을 기준 그림으로 붙이고 오스왈드를 만든다 → 둘을 나란히 놓고 화풍이 같은지 본다.
3. 지금 그림과 나란히 사용자에게 보인다. 승인되면 나머지 12명의 인물 문단을 쓰고 넓힌다.
4. 승인된 전신에서 얼굴을 잘라 `Portraits/{id}_calm.png`를, 전신은 `Portraits/{id}_full.png`를 바꾼다. 표정(기쁨·슬픔부터)은 같은 얼굴을 기준으로 따로 만든다.

## 기록

| 날짜 | 인물 | 만든 장수 | 고른 장 | 비고 |
|---|---|---|---|---|
| 2026-12-05 | 미라 | 2 | 첫 장 | 첫 장: 위 문단 그대로. 둘째 장: 표정·자세를 더 크게 준 비교용. 사용자가 첫 장을 골랐다 |
| 2026-12-05 | 오스왈드 | 1 | (확인 대기) | 미라 첫 장을 기준으로 같은 대화에서 만들었다. 화면을 꽉 채워 그려져 키가 미라와 비슷하다. 넣을 때 종족 높이로 줄인다. 수염 끝이 허리띠 아래로 나왔다 |
| 2026-12-06 | 가론·브론·리엘·토르·알버트·피아·세드릭·그룩·엘라·이안·나루 | 각 1 | (확인 대기) | 사용자가 넓히기를 승인했다. 인물 문단 그대로, 앞에 "앞 그림들과 같은 화풍·규칙" 문장을 붙였다. 알버트부터는 "눈을 뜨고 또렷하게"를 더했다 |
| 2026-12-06 | 하넬 | 2 | 둘째 장 (확인 대기) | 첫 장은 눈이 감겨 보여 얼굴을 잘라 쓰기 어렵다. 눈을 뜬 모습으로 다시 뽑았다 |

지금까지 만든 장수는 16장이다(미라 2, 오스왈드 1, 하넬 2, 나머지 11명 각 1). 고른 14장을 내려받아 `docs/art/concepts/portraits-v2/{id}.png`에 두었다. 그 뒤 아바타에 맞춰 15장을 더 만들었고(이안 2, 나머지 13명 각 1) 같은 자리의 14장을 바꿨다. 모두 31장이다.

그림은 사용자의 ChatGPT 계정의 한 대화에 모여 있다. 출처는 `asset-sources.csv`에 적었다.

## 아바타에 맞춰 다시 그리기 (2026-12-06)

첫 판은 글로만 인물을 적어 만들어서 머리·옷이 3D 아바타와 달랐다(가론의 옷 색과 상투, 브론의 가죽 앞치마, 세드릭의 갑옷, 이안의 붉은 머리와 보라 옷, 나루의 조끼 등 14명 모두). 사용자가 "지금 아바타에 맞춰줘"라고 했다.

- **참고 그림**: 인물마다 3D 모델을 만들 때 쓴 원안 그림 한 장을 붙였다. `docs/art/concepts/trial2/char_{mira,garon,bron}.png`, `docs/art/concepts/main3d/char_{id}.png`(9명), `docs/art/resident-concepts/{ian,naru}.png`. 모두 Talehold에서 만든 그림이다. 1024px로 줄여 붙였다.
- **대화**: 첫 판과 같은 대화에서 이었다(기준 그림인 미라 첫 장이 그 대화의 첫 그림이다).
- **문구**(14명 공통, 인물 이름·다른 게임·작가·작품 이름 없음):

```
Next character. Redraw the character in the attached reference image as a full-body standing illustration in exactly the same art style as the first image of this conversation (same line quality, same soft colouring and modest finish, same plain flat light warm-grey background). Take from the reference only who the character is: the same hair style and hair colour, the same skin tone, the same face features and age, the same build, and the same outfit with the same colours and details. Do not copy the reference's rendering or its big-head proportions: use the natural illustrated proportions of the first image. Change the pose: a calm, natural standing pose in a slight three-quarter front view with relaxed arms, not the stiff arms-out pose. Eyes open and clearly visible, calm gentle expression. The whole figure is visible from head to toe with some margin, nothing cropped, nothing held in the hands. No text. Portrait 1024x1536.
```

- 이안의 첫 장은 "Do not copy … proportions" 문장 없이 만들어 머리가 크게 나왔다. 그 문장을 넣은 둘째 장을 골랐다.
- 자세는 14명 모두 차분하게 선 자세다. 첫 판의 성격별 자세는 쓰지 않았다(아바타와 같은 사람으로 읽히는 것을 먼저 했다).
- 알려진 한계: 마감이 첫 판보다 조금 더 촘촘하다(참고 그림의 질감이 따라왔다). 표정은 아직 평온 하나다.

## 후처리

```
python -I -B docs/art/tools/portrait_process.py docs/art/concepts/portraits-v2 Assets/Art/Portraits
python -I -B docs/art/tools/portrait_check.py Assets/Art/Portraits <확인판.jpg>
```

- **배경**: 줄마다 양 끝의 회색을 바탕색으로 잡고, 가장자리에서 이어진 회색과 팔·다리 사이에 갇힌 회색을 지운다. 선이 닫혀 있어 회색 옷은 지워지지 않는다. 가장자리는 한 픽셀 안으로 당긴다.
- **키**: 720×1536 투명 캔버스에 발을 같은 줄에 맞춘다. 배율은 완만하다(트롤·오크 1.0, 사람·엘프 0.92~0.98, 드워프 0.8, 아이 0.74). 정보창에는 한 사람씩 뜨므로 작은 종족도 읽을 크기를 지킨다. 값은 도구의 `CFG`에 있다.
- **얼굴**: 배경을 지운 원본에서 머리 높이의 1.55배 정사각을 잘라 512×512 원형 알파로 만든다. 자동 자리가 어긋난 인물(등에 활·방패가 있는 알베르트·세드릭)은 `portrait_faces.txt`에 원본 좌표를 적었다.
- **알려진 한계**: 테두리 빛을 그린 곳(리엘의 머리카락, 토르의 소매)에 옅은 밝은 선이 남는다. 머리·옷은 3D 아바타 원안에 맞췄다(위 절).
