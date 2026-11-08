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
            /// <summary>아트 에셋이 있으면 원래 색, 없으면 화이트박스 원판에 주민 색 (09 9.8).</summary>
            public Color Tint;
            public TextMesh Name;
            public Vector2 From;
            public Vector2 To;
        }

        readonly List<Marker> _markers = new List<Marker>();
        Grid _grid;
        long _lastTick = -1;

        public CharacterId? Selected { get; set; }

        public void Build(World world, Grid grid)
        {
            _grid = grid;
            var sprite = WhiteboxSprites.Disc();
            foreach (var c in world.Characters.All)
            {
                var root = new GameObject($"Character {c.Id.Value} {c.Name}").transform;
                root.SetParent(transform, false);

                var body = new GameObject("Body").AddComponent<SpriteRenderer>();
                body.transform.SetParent(root, false);
                var art = Art.ArtRegistry.Current.Character(c.ArchetypeId); // 같은 이름의 에셋이 있으면 그것 (09 9.7)
                body.sprite = art != null ? art : sprite;
                var tint = art != null ? Color.white : ColorOf(c.Id);
                body.color = tint;

                var name = WhiteboxSprites.Label(root, c.Name, new Vector3(0f, 0.45f, 0f), Color.white, SortingOrders.CharacterLabels, 0.1f);
                var p = Position(c);
                _markers.Add(new Marker { Character = c, Root = root, Body = body, Tint = tint, Name = name, From = p, To = p });
            }
        }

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
                m.Body.color = u2 != null && u2.Down ? m.Tint * 0.35f : m.Tint;
                var p = Vector2.Lerp(m.From, m.To, alpha);
                var world3 = IsoMapping.ToWorld(_grid, p.x, p.y);
                m.Root.position = world3;

                int order = SortingOrders.Characters - Mathf.RoundToInt(world3.y * 100f);
                m.Body.sortingOrder = order;
                bool selected = Selected.HasValue && Selected.Value == m.Character.Id;
                m.Root.localScale = selected ? Vector3.one * 1.35f : Vector3.one;
                m.Name.color = selected ? new Color(1f, 0.9f, 0.4f) : Color.white;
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

        /// <summary>ID로 정해지는 색. 화이트박스에서 사람을 구분하는 용도.</summary>
        static Color ColorOf(CharacterId id) => Color.HSVToRGB((id.Value * 0.137f) % 1f, 0.55f, 0.95f);
    }
}
