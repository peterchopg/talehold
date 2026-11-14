using System.Collections.Generic;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.View.Map;
using UnityEngine;

namespace Talehold.View.Characters
{
    /// <summary>
    /// 캐릭터 화이트박스 표식(원 + 이름). Sim의 연속 좌표를 틱 사이에서 보간한다 (08 8.4).
    /// Sim 상태를 읽기만 한다.
    /// </summary>
    public sealed class CharacterMarkers : MonoBehaviour
    {
        sealed class Marker
        {
            public Character Character;
            public Transform Root;
            public SpriteRenderer Body;
            /// <summary>도형 아트의 머리·그림자·선택 고리 (09 9.8 W6). 아트 에셋이 있으면 머리는 없다.</summary>
            public SpriteRenderer Head, Shadow, Ring;
            public bool HasArt;
            public TextMesh Name;
            public Vector2 From;
            public Vector2 To;
        }

        readonly List<Marker> _markers = new List<Marker>();
        Grid _grid;
        Talehold.Data.PlaceholderArtBalance _art;
        long _lastTick = -1;

        public CharacterId? Selected { get; set; }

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
                var body = Part(root, "Body", null, Color.white);
                var asset = Art.ArtRegistry.Current.Character(c.ArchetypeId); // 같은 이름의 에셋이 있으면 그것 (09 9.7)
                SpriteRenderer head = null;
                if (asset != null) body.sprite = asset;
                else
                {
                    body.sprite = PlaceholderArt.Body; // 머리 + 몸 실루엣 (09 9.8 W6)
                    head = Part(root, "Head", PlaceholderArt.Head, Skin(c.RaceId));
                }

                var name = WhiteboxSprites.Label(root, c.Name, new Vector3(0f, 0.85f, 0f), Color.white, SortingOrders.CharacterLabels, 0.1f);
                var p = Position(c);
                _markers.Add(new Marker { Character = c, Root = root, Body = body, Head = head, Shadow = shadow, Ring = ring, HasArt = asset != null, Name = name, From = p, To = p });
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

        /// <summary>새 틱이 지났으면 보간 구간을 갱신하고, alpha(0~1)만큼 보간해 그린다.</summary>
        public void Refresh(World world, float alpha)
        {
            var battle = world.Run.Phase == Talehold.Sim.Run.RunPhase.Battle ? world.Battle : null;
            long key = battle != null ? -1 - battle.StepCount : world.Clock.Tick; // 전투 중에는 스텝마다 보간 구간을 바꾼다
            bool newTick = key != _lastTick;
            _lastTick = key;

            foreach (var m in _markers)
            {
                bool present = m.Character.Status == CharacterStatus.Active;
                m.Root.gameObject.SetActive(present);
                if (!present) continue;

                if (newTick)
                {
                    // 직전 구간의 끝점에서 이번 틱의 Sim 위치까지 보간한다.
                    m.From = m.To;
                    var unit = battle?.Unit(Talehold.Sim.Combat.UnitKey.Resident(m.Character.Id));
                    m.To = unit != null ? new Vector2(unit.Position.X, unit.Position.Y) : Position(m.Character);
                }
                var u2 = battle?.Unit(Talehold.Sim.Combat.UnitKey.Resident(m.Character.Id));
                bool down = u2 != null && u2.Down;
                var tint = m.HasArt ? Color.white : JobColor(m.Character.JobId); // 몸은 직무 색 (09 9.8 W6)
                m.Body.color = down ? tint * 0.4f : tint;
                if (m.Head != null) m.Head.color = down ? Skin(m.Character.RaceId) * 0.5f : Skin(m.Character.RaceId);
                var p = Vector2.Lerp(m.From, m.To, alpha);
                var world3 = IsoMapping.ToWorld(_grid, p.x, p.y);
                m.Root.position = world3;

                // 걷는 동안 위아래로 살짝 흔들린다(View 시간만 쓴다, Sim과 무관). 쓰러지면 눕는다.
                bool walking = (m.To - m.From).sqrMagnitude > 1e-6f && !down;
                float bob = walking ? Mathf.Abs(Mathf.Sin(Time.unscaledTime * 12f + m.Character.Id.Value)) * 0.05f : 0f;
                var pose = Quaternion.Euler(0, 0, down ? 80f : 0f);
                m.Body.transform.localPosition = new Vector3(0f, bob, 0f);
                m.Body.transform.localRotation = pose;
                if (m.Head != null)
                {
                    m.Head.transform.localPosition = new Vector3(0f, bob, 0f);
                    m.Head.transform.localRotation = pose;
                }

                int order = SortingOrders.Characters - Mathf.RoundToInt(world3.y * 100f);
                m.Shadow.sortingOrder = order - 3;
                m.Ring.sortingOrder = order - 2;
                m.Body.sortingOrder = order;
                if (m.Head != null) m.Head.sortingOrder = order + 1;
                bool selected = Selected.HasValue && Selected.Value == m.Character.Id;
                m.Ring.enabled = selected; // 선택하면 발밑에 금색 고리
                m.Name.color = selected ? new Color(1f, 0.9f, 0.4f) : Color.white;
                m.Name.transform.localScale = Vector3.one * LabelScale.Value;
            }
        }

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
