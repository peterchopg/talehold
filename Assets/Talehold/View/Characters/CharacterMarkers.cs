using System.Collections.Generic;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.View.Map;
using UnityEngine;

namespace Talehold.View.Characters
{
    /// <summary>
    /// 주민 표식(2등신 도형 + 활동 몸짓·아이콘, 09 9.8 W6 일상 표현). Sim의 연속 좌표를 틱 사이에서 보간한다 (08 8.4).
    /// Sim 상태를 읽기만 한다.
    /// </summary>
    public sealed class CharacterMarkers : MonoBehaviour
    {
        sealed class Marker
        {
            public Character Character;
            public Transform Root;
            /// <summary>몸·얼굴·머리카락·눈을 묶어 자세(기울기·앉기·눕기)를 한 번에 준다 (09 9.8 W6 일상 표현).</summary>
            public Transform Figure;
            public SpriteRenderer Body;
            /// <summary>도형 아트의 얼굴·머리카락·눈·그림자·선택 고리. 아트 에셋이 있으면 얼굴·머리카락·눈은 없다.</summary>
            public SpriteRenderer Head, Hair, Eyes, Shadow, Ring, Arrow;
            /// <summary>종족 얼굴(09 9.8 W6 종족 얼굴). 그 종족에 없는 특징은 null.</summary>
            public SpriteRenderer Ears, Beard, Tusks;
            /// <summary>머리 위 아이콘(활동 또는 상호작용 감정).</summary>
            public Transform Icon;
            public SpriteRenderer IconBack;
            public TextMesh IconGlyph;
            /// <summary>머리 위 그림 아이콘 (09 9.8 W6 그림 아이콘). 그림이 없으면 글자.</summary>
            public SpriteRenderer IconPicture;
            public bool HasArt;
            public bool FacingLeft;
            public TextMesh Name;
            public Vector2 From;
            public Vector2 To;
            /// <summary>상호작용 감정 아이콘: 글자·색·시작 시각(실시간).</summary>
            public string EmoteGlyph;
            public string EmoteIconId;
            public Color EmoteColor;
            public float EmoteAt = -100f;
        }

        readonly List<Marker> _markers = new List<Marker>();
        const float IconPictureSize = 0.4f; // 머리 위 흰 원(약 0.57) 안의 그림 너비
        Grid _grid;
        Talehold.Data.PlaceholderArtBalance _art;
        long _lastTick = -1;

        public CharacterId? Selected { get; set; }

        /// <summary>말풍선이 떠 있는 주민인가 (그동안은 아이콘을 숨기고 이름을 보인다). 부트스트랩이 정한다.</summary>
        public System.Func<CharacterId, bool> HasBubble { get; set; }

        public void Build(World world, Grid grid, Talehold.Data.PlaceholderArtBalance art = null)
        {
            _grid = grid;
            _art = art ?? new Talehold.Data.PlaceholderArtBalance();
            foreach (var c in world.Characters.All)
            {
                var root = new GameObject($"Character {c.Id.Value} {c.Name}").transform;
                root.SetParent(transform, false);

                var shadow = Part(root, "Shadow", PlaceholderArt.Shadow, Color.white);
                var ring = Part(root, "Ring", PlaceholderArt.Ring, Ui.UiTheme.GoldLight);
                var figure = new GameObject("Figure").transform;
                figure.SetParent(root, false);
                var body = Part(figure, "Body", null, Color.white);
                var asset = Art.ArtRegistry.Current.Character(c.ArchetypeId); // 같은 이름의 에셋이 있으면 그것 (09 9.7)
                SpriteRenderer head = null, hair = null, eyes = null, ears = null, beard = null, tusks = null;
                if (asset != null) body.sprite = asset;
                else
                {
                    body.sprite = PlaceholderArt.Body; // 2등신: 몸 + 얼굴 + 머리카락 + 눈 (09 9.8 W6 일상 표현)
                    head = Part(figure, "Head", PlaceholderArt.Head, Skin(c.RaceId));
                    hair = Part(figure, "Hair", PlaceholderArt.Hair, PlaceholderArt.HairColor(_art, c.ArchetypeId));
                    eyes = Part(figure, "Eyes", PlaceholderArt.Eyes, Color.white);
                    var look = Portraits.PlaceholderPortrait.Look(_art, c.RaceId); // 종족 얼굴은 데이터 수치로 (종족 ID로 분기하지 않는다)
                    if (look.EarPoint > 0f) ears = Part(figure, "Ears", PlaceholderArt.Ears, Skin(c.RaceId));
                    if (look.Beard) beard = Part(figure, "Beard", PlaceholderArt.Beard, PlaceholderArt.HairColor(_art, c.ArchetypeId));
                    if (look.Tusks) tusks = Part(figure, "Tusks", PlaceholderArt.Tusks, new Color(0.97f, 0.95f, 0.86f));
                }

                var arrow = Part(root, "Arrow", PlaceholderArt.Arrow, Ui.UiTheme.Gold);
                var icon = new GameObject("Icon").transform;
                icon.SetParent(root, false);
                var iconBack = Part(icon, "Back", PlaceholderArt.IconBubble, Color.white);
                var glyph = WhiteboxSprites.Label(icon, "", new Vector3(0f, -0.02f, 0f), Color.white, SortingOrders.CharacterLabels + 2, 0.09f);
                glyph.anchor = TextAnchor.MiddleCenter;
                glyph.fontStyle = FontStyle.Bold;
                var picture = Part(icon, "Picture", null, Color.white);

                var name = WhiteboxSprites.Label(root, c.Name, new Vector3(0f, 1.35f, 0f), Color.white, SortingOrders.CharacterLabels, 0.1f);
                var p = Position(c);
                _markers.Add(new Marker
                {
                    Character = c, Root = root, Figure = figure, Body = body, Head = head, Hair = hair, Eyes = eyes, Ears = ears, Beard = beard, Tusks = tusks, Shadow = shadow, Ring = ring,
                    Arrow = arrow, Icon = icon, IconBack = iconBack, IconGlyph = glyph, IconPicture = picture, HasArt = asset != null, Name = name, From = p, To = p,
                });
            }
            world.Events.Subscribe(OnBatch);
        }

        /// <summary>상호작용 사실 → 두 사람 머리 위 감정 아이콘 (09 9.8 W6 일상 표현).</summary>
        void OnBatch(IReadOnlyList<SimEvent> batch)
        {
            foreach (var e in batch)
            {
                if (!(e is Talehold.Sim.Log.FactRecorded f) || f.Entry.Type != Talehold.Sim.Log.LogType.Interaction) continue;
                if (!_art.InteractionEmotes.TryGetValue(f.Entry.SubType, out var spec)) continue;
                var icon = PlaceholderArt.Icon(spec);
                if (!icon.HasValue) continue;
                foreach (var id in f.Entry.Actors)
                    foreach (var m in _markers)
                        if (m.Character.Id == id)
                        {
                            m.EmoteGlyph = icon.Value.glyph;
                            m.EmoteIconId = PlaceholderArt.IconId(spec);
                            m.EmoteColor = icon.Value.color;
                            m.EmoteAt = Time.unscaledTime;
                        }
            }
        }

        static SpriteRenderer Part(Transform root, string name, Sprite sprite, Color color)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(root, false);
            sr.sprite = sprite;
            sr.color = color;
            return sr;
        }

        Color Skin(string race) => PlaceholderArt.Hex(_art.Skin.TryGetValue(race ?? "", out var hex) ? hex : _art.JobDefault);
        Color JobColor(string job) => PlaceholderArt.Hex(_art.Jobs.TryGetValue(job ?? "none", out var hex) ? hex : _art.JobDefault);

        Marker MarkerOf(CharacterId id)
        {
            foreach (var m in _markers) if (m.Character.Id == id) return m;
            return null;
        }

        /// <summary>새 틱이 지났으면 보간 구간을 갱신하고, alpha(0~1)만큼 보간해 그린다.</summary>
        public void Refresh(World world, float alpha)
        {
            var battle = world.Run.Phase == Talehold.Sim.Run.RunPhase.Battle ? world.Battle : null;
            long key = battle != null ? -1 - battle.StepCount : world.Clock.Tick; // 전투 중에는 스텝마다 보간 구간을 바꾼다
            bool newTick = key != _lastTick;
            _lastTick = key;
            float now = Time.unscaledTime;

            foreach (var m in _markers)
            {
                var c = m.Character;
                bool present = c.Status == CharacterStatus.Active;
                m.Root.gameObject.SetActive(present);
                if (!present) continue;

                if (newTick)
                {
                    // 직전 구간의 끝점에서 이번 틱의 Sim 위치까지 보간한다.
                    m.From = m.To;
                    var unit = battle?.Unit(Talehold.Sim.Combat.UnitKey.Resident(c.Id));
                    m.To = unit != null ? new Vector2(unit.Position.X, unit.Position.Y) : Position(c);
                }
                var u2 = battle?.Unit(Talehold.Sim.Combat.UnitKey.Resident(c.Id));
                bool down = u2 != null && u2.Down;
                var tint = m.HasArt ? Color.white : JobColor(c.JobId); // 몸은 직무 색 (09 9.8 W6)
                m.Body.color = down ? tint * 0.4f : tint;
                if (m.Head != null) m.Head.color = down ? Skin(c.RaceId) * 0.5f : Skin(c.RaceId);
                var p = Vector2.Lerp(m.From, m.To, alpha);
                var world3 = IsoMapping.ToWorld(_grid, p.x, p.y);
                m.Root.position = world3;

                // 보는 방향: 상호작용 중이면 상대 쪽, 아니면 움직이는 쪽 (화면 x)
                var moveScreen = IsoMapping.ToWorld(_grid, m.To.x, m.To.y) - IsoMapping.ToWorld(_grid, m.From.x, m.From.y);
                var partner = c.Action != null && !c.Action.Completed && c.Action.Target.HasValue ? MarkerOf(c.Action.Target.Value) : null;
                if (partner != null && partner.Root.gameObject.activeSelf) m.FacingLeft = partner.Root.position.x < world3.x;
                else if (Mathf.Abs(moveScreen.x) > 1e-4f) m.FacingLeft = moveScreen.x < 0f;
                foreach (var sr in new[] { m.Body, m.Head, m.Hair, m.Eyes, m.Ears, m.Beard, m.Tusks })
                    if (sr != null) sr.flipX = m.FacingLeft;

                // 활동 몸짓 (View 시간만 쓴다, Sim과 무관)
                bool walking = (m.To - m.From).sqrMagnitude > 1e-6f && !down;
                var activity = battle != null ? Activity.Battle : c.Activity;
                float t = now + c.Id.Value * 0.37f;
                float y = 0f, angle = 0f;
                if (down || activity == Activity.Sleeping) angle = m.FacingLeft ? -85f : 85f;          // 눕기
                else if (walking) y = Mathf.Abs(Mathf.Sin(t * 12f)) * 0.07f;                            // 걷기 흔들림
                else if (activity == Activity.Working || activity == Activity.Training)
                    angle = Mathf.Sin(t * 7f) * 11f * (m.FacingLeft ? -1f : 1f);                        // 일하는 반복 동작
                else if (activity == Activity.Eating || activity == Activity.Resting || activity == Activity.Socializing)
                    y = -0.09f;                                                                         // 앉은 자세
                m.Figure.localPosition = new Vector3(0f, y, 0f);
                m.Figure.localRotation = Quaternion.Euler(0, 0, angle);

                int order = SortingOrders.Characters - Mathf.RoundToInt(world3.y * 100f);
                m.Shadow.sortingOrder = order - 3;
                m.Ring.sortingOrder = order - 2;
                m.Body.sortingOrder = order;
                if (m.Head != null) m.Head.sortingOrder = order + 1;
                if (m.Eyes != null) m.Eyes.sortingOrder = order + 2;
                if (m.Hair != null) m.Hair.sortingOrder = order + 3;
                if (m.Ears != null) m.Ears.sortingOrder = order;      // 머리 뒤
                if (m.Beard != null) m.Beard.sortingOrder = order + 2; // 얼굴 위, 눈과 겹치지 않는다
                if (m.Tusks != null) m.Tusks.sortingOrder = order + 3;

                bool selected = Selected.HasValue && Selected.Value == c.Id;
                bool bubble = HasBubble != null && HasBubble(c.Id);
                m.Ring.enabled = selected; // 선택: 발밑 금색 고리 + 머리 위 화살표
                m.Arrow.enabled = selected;
                float scale = LabelScale.Value;
                m.Arrow.transform.localPosition = new Vector3(0f, 1.42f + Mathf.Sin(now * 3f) * 0.06f, 0f);
                m.Arrow.transform.localScale = Vector3.one * scale;
                m.Arrow.sortingOrder = SortingOrders.CharacterLabels + 3;

                // 이름: 고른 주민만 (말풍선에는 이름이 들어 있다, 05 5.9 W6 말풍선 정리)
                m.Name.gameObject.SetActive(selected);
                m.Name.color = selected ? new Color(1f, 0.9f, 0.4f) : Color.white;
                m.Name.transform.localScale = Vector3.one * scale;
                m.Name.transform.localPosition = new Vector3(0f, selected ? 1.68f : 1.35f, 0f);

                // 머리 위 아이콘: 상호작용 감정(떠오르며 사라짐) > 활동. 말풍선이 있으면 숨긴다.
                string glyph = null, iconId = null;
                Color color = Color.white;
                float rise = 0f;
                float age = now - m.EmoteAt;
                if (age >= 0f && age < _art.EmoteSeconds && m.EmoteGlyph != null)
                {
                    glyph = m.EmoteGlyph;
                    iconId = m.EmoteIconId;
                    color = m.EmoteColor;
                    rise = age / _art.EmoteSeconds * 0.18f;
                }
                else if (!walking && !down && _art.ActivityIcons.TryGetValue(activity.ToString(), out var spec))
                {
                    var icon = PlaceholderArt.Icon(spec);
                    if (icon.HasValue) { glyph = icon.Value.glyph; color = icon.Value.color; iconId = PlaceholderArt.IconId(spec); }
                }
                bool showIcon = glyph != null && !bubble;
                m.Icon.gameObject.SetActive(showIcon);
                if (showIcon)
                {
                    var picture = Ui.UiIcons.Get(iconId); // 흰 그림을 데이터 색으로 물들인다, 없으면 글자
                    m.IconPicture.sprite = picture;
                    m.IconPicture.enabled = picture != null;
                    m.IconPicture.color = color;
                    m.IconPicture.sortingOrder = SortingOrders.CharacterLabels + 2;
                    if (picture != null) m.IconPicture.transform.localScale = Vector3.one * (IconPictureSize / Mathf.Max(0.0001f, picture.bounds.size.x));
                    m.IconGlyph.text = picture != null ? "" : glyph;
                    m.IconGlyph.color = color;
                    m.Icon.localPosition = new Vector3(0.38f, 1.25f + rise, 0f);
                    m.Icon.localScale = Vector3.one * scale;
                    m.IconBack.sortingOrder = SortingOrders.CharacterLabels + 1;
                }
            }
        }

        /// <summary>있으면 Focus가 2D 카메라 대신 이것을 부른다 (도트 3D 화면, 09 9.17).</summary>
        public System.Action<CharacterId> Focused;

        /// <summary>화면에 보이는 캐릭터의 지금(보간된) 월드 위치. 안 보이면 null.</summary>
        public Vector3? PositionOf(CharacterId id)
        {
            foreach (var m in _markers)
                if (m.Character.Id == id) return m.Root.gameObject.activeSelf ? m.Root.position : (Vector3?)null;
            return null;
        }

        /// <summary>그 주민을 선택하고 카메라를 그 위치로 옮긴다(07 7.3 피드·초상화 클릭). 화면에 없으면 false.</summary>
        public bool Focus(CharacterId id, Camera camera)
        {
            var at = PositionOf(id);
            if (!at.HasValue) return false;
            Selected = id;
            if (Focused != null) { Focused(id); return true; } // 도트 3D 화면이 카메라를 옮긴다 (09 9.17 2단계)
            if (camera != null) camera.transform.position = new Vector3(at.Value.x, at.Value.y, camera.transform.position.z);
            return true;
        }

        /// <summary>월드 좌표에서 가장 가까운 캐릭터(반경 안).</summary>
        public CharacterId? Pick(Vector3 world, float radius = 0.4f)
        {
            CharacterId? best = null;
            float bestDist = radius;
            foreach (var m in _markers)
            {
                if (!m.Root.gameObject.activeSelf) continue;
                var center = m.Root.position + new Vector3(0f, 0.15f, 0f);
                float d = Vector2.Distance(world, center);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = m.Character.Id;
                }
            }
            return best;
        }

        static Vector2 Position(Character c)
        {
            var (x, y) = MovementSystem.ContinuousPosition(c);
            return new Vector2(x, y);
        }

    }
}
