using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Map;
using Talehold.View.World3D;
using UnityEngine;

namespace Talehold.View.Battle
{
    /// <summary>
    /// 화이트박스 적 표식 (07 7.9 화이트박스 전투). 붉은 원 + 이름, 쓰러진 적은 어둡게, 퇴각해 빠진 적은 숨긴다.
    /// 전투 스텝 사이를 보간한다. Sim 상태는 읽기만 한다.
    /// </summary>
    public sealed class EnemyMarkers : MonoBehaviour
    {
        sealed class Marker
        {
            public Animator Rig;
            public string Stance;
            public Transform Root;
            public SpriteRenderer Body;
            public TextMesh Name;
            public Vector2 From;
            public Vector2 To;
        }

        static readonly Color Alive = new Color(0.9f, 0.25f, 0.2f);
        static readonly Color Dead = new Color(0.3f, 0.12f, 0.1f);

        readonly Dictionary<int, Marker> _markers = new Dictionary<int, Marker>();
        Grid _grid;
        GameData _data;
        Sprite _disc;
        BattleSim _battle;
        SettlementArt _art;
        bool _flat;
        Material _spriteMat;
        long _lastStep = -1;

        public void Build(Grid grid, GameData data, bool flat = false, SettlementArt art = null)
        {
            _grid = grid;
            _data = data;
            _art = art;
            _flat = flat;
            if (_flat) _spriteMat = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default"));
            _disc = WhiteboxSprites.Disc();
        }

        void OnDestroy()
        {
            if (_spriteMat == null) return;
            if (Application.isPlaying) Destroy(_spriteMat);
            else DestroyImmediate(_spriteMat);
        }

        public void Refresh(World world, float alpha, float animationSpeed = 1f)
        {
            var battle = world.Run.Phase == RunPhase.Battle ? world.Battle : null;
            if (battle != _battle) Clear();
            _battle = battle;
            if (battle == null) return;

            bool newStep = battle.StepCount != _lastStep;
            _lastStep = battle.StepCount;
            foreach (var u in battle.Units)
            {
                if (u.Enemy == null) continue;
                if (!_markers.TryGetValue(u.Key.Id, out var m))
                {
                    m = Create(u);
                    _markers[u.Key.Id] = m;
                }
                m.Root.gameObject.SetActive(!u.Escaped);
                if (u.Escaped) continue;
                if (newStep)
                {
                    m.From = m.To;
                    m.To = new Vector2(u.Position.X, u.Position.Y);
                }
                var p = Vector2.Lerp(m.From, m.To, alpha);
                if (m.Rig != null)
                {
                    m.Root.position = World3dPlan.ToWorld(p.x, p.y);
                    var direction = World3dPlan.ToWorld(m.To.x - m.From.x, m.To.y - m.From.y);
                    bool moving = direction.sqrMagnitude > 0.0001f;
                    if (moving) m.Root.rotation = Quaternion.LookRotation(direction);
                    string stance = u.Down ? "collapse" : moving ? "walk" : "idle";
                    if (stance != m.Stance) m.Rig.CrossFadeInFixedTime(stance, 0.12f, 0);
                    m.Rig.speed = animationSpeed;
                    m.Stance = stance;
                    continue;
                }
                var w = _flat ? World2dPlan.ToWorld(p.x, p.y) : IsoMapping.ToWorld(_grid, p.x, p.y);
                if (_flat) w.z = w.y * _data.Balance.World3d.Pixel2d.ZPerY - 0.002f;
                m.Root.position = w;
                m.Body.sortingOrder = _flat ? 0 : SortingOrders.Characters - Mathf.RoundToInt(w.y * 100f);
                m.Body.color = u.Down ? Dead : Alive;
                m.Body.transform.localRotation = Quaternion.Euler(0, 0, u.Down ? 80f : 0f);
                m.Name.text = u.Down ? "" : $"{u.Enemy.Def.Name} {Mathf.CeilToInt(u.Hp)}";
            }
        }

        Marker Create(BattleUnit u)
        {
            var root = new GameObject($"Enemy {u.Key.Id} {u.Enemy.Def.Id}").transform;
            root.SetParent(transform, false);
            if (_art != null)
            {
                var start = new Vector2(u.Position.X, u.Position.Y);
                return new Marker { Root = root, Rig = SettlementArt.Spawn(_art.enemy, root), From = start, To = start };
            }
            var body = new GameObject("Body").AddComponent<SpriteRenderer>();
            body.transform.SetParent(root, false);
            body.transform.localScale = Vector3.one * 0.85f;
            var art = Art.ArtRegistry.Current.Enemy(u.Enemy.Def.Id); // 같은 이름의 에셋이 있으면 그것 (09 9.7)
            body.sprite = art != null ? art : Map.PlaceholderArt.Body; // 같은 실루엣의 붉은 갑옷 (09 9.8 W6)
            if (_spriteMat != null) body.sharedMaterial = _spriteMat;
            var name = WhiteboxSprites.Label(root, u.Enemy.Def.Name, new Vector3(0f, 0.42f, 0f), new Color(1f, 0.7f, 0.65f), SortingOrders.CharacterLabels, 0.08f);
            var p = new Vector2(u.Position.X, u.Position.Y);
            return new Marker { Root = root, Body = body, Name = name, From = p, To = p };
        }

        void Clear()
        {
            foreach (var m in _markers.Values) Destroy(m.Root.gameObject);
            _markers.Clear();
            _lastStep = -1;
        }
    }
}
