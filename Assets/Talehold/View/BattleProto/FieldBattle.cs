using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Main3D;
using Talehold.View.Ui;
using Talehold.View.World3D;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.BattleProto
{
    /// <summary>
    /// 전투 프로토타입 2: 스트롱홀드식 실시간 전장. 요새 맵 위에서 그대로 싸움을 보여 준다.
    /// 적 3D 인물(주민 모델을 물들여 씀) · 머리 위 체력 막대 · 피해 숫자 · 원거리 공격 화살 · 성문/성채 체력 · 전황판.
    /// 주민 인물은 Main3DResidents가 그리고, 공격 동작 여부는 Attacking으로 알려 준다.
    /// B: 다음 전선으로 카메라 옮기기. View는 Sim을 읽기만 한다.
    /// </summary>
    public sealed class FieldBattle : MonoBehaviour
    {
        const float AttackShow = 0.45f, ArrowSeconds = 0.32f, ArrowArc = 1.4f, RangedFrom = 2f;
        static readonly Color AllyBar = new Color(0.45f, 0.8f, 0.4f), EnemyBar = new Color(0.9f, 0.32f, 0.28f);
        static readonly Color GateBar = new Color(0.85f, 0.65f, 0.3f), KeepBar = new Color(0.55f, 0.65f, 0.95f);

        sealed class Arrow
        {
            public Transform T;
            public Vector3 From, To;
            public float Born;
        }

        SimRunner _runner;
        GameData _data;
        BattleFigures _figures;
        Main3DCamera _cam;
        Main3DResidents _residents;
        Transform _root;
        BattleOverlay _overlay;
        RectTransform _board;
        Text _boardText;
        Material _arrowMat;

        BattleSim _battle;
        List<FrontDef> _fronts = new List<FrontDef>();
        Vec2 _center;
        int _focus = -1;
        long _lastStep = long.MinValue;
        Vector3 _gate, _keep;
        float _gateMax = 1f, _keepMax = 1f;
        readonly Dictionary<UnitKey, BattleFigure> _enemies = new Dictionary<UnitKey, BattleFigure>();
        readonly Dictionary<UnitKey, float> _attackUntil = new Dictionary<UnitKey, float>();
        readonly List<Arrow> _arrows = new List<Arrow>();

        /// <summary>프로토 1(교전 화면)이 떠 있는 동안 등은 끈다.</summary>
        public bool Suppressed { get; set; }
        public bool Showing { get; private set; }

        public void Build(SimRunner runner, BattleFigures figures, Main3DCamera cam, Main3DResidents residents)
        {
            _runner = runner;
            _data = runner.Data;
            _figures = figures;
            _cam = cam;
            _residents = residents;
            _root = new GameObject("FieldBattle Units").transform;
            _root.SetParent(transform, false);
            _arrowMat = figures.Solid(new Color(0.25f, 0.18f, 0.1f));

            _overlay = new GameObject("FieldBattle Overlay").AddComponent<BattleOverlay>();
            _overlay.transform.SetParent(transform, false);
            _overlay.Build(31990); // HUD(32000) 아래
            _overlay.Camera = cam.Camera;

            _board = UiKit.Panel(_overlay.Root, "Board");
            _board.Place(new Vector2(0.5f, 1f), new Vector2(0f, -112f), new Vector2(720f, 46f));
            _boardText = UiKit.Text(UiKit.Inner(_board), "Text", 20, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            _boardText.rectTransform.Fill(10, 2, 10, 2);
            _overlay.Visible = false;

            residents.Attacking = key => _attackUntil.TryGetValue(key, out var until) && Time.unscaledTime < until;
        }

        public void Tick(World world, float alpha)
        {
            var battle = world != null && world.Run.Phase == RunPhase.Battle ? world.Battle : null;
            if (battle != _battle) ResetFor(world, battle);
            bool show = battle != null && !Suppressed;
            if (show != Showing)
            {
                Showing = show;
                _overlay.Visible = show;
                _root.gameObject.SetActive(show);
                if (!show) _overlay.Clear();
            }
            if (battle == null) return;

            bool newStep = battle.StepCount != _lastStep;
            bool first = _lastStep == long.MinValue;
            _lastStep = battle.StepCount;
            float now = Time.unscaledTime;
            if (newStep)
                foreach (var a in battle.LastAttacks) _attackUntil[a.Attacker] = now + AttackShow;
            if (!show) return;

            UpdateEnemies(battle, alpha, newStep, first, now);
            if (newStep) SpawnEffects(battle, now);
            UpdateArrows(now);
            UpdateBars(battle);
            UpdateBoard(battle);
        }

        void ResetFor(World world, BattleSim battle)
        {
            _battle = battle;
            foreach (var f in _enemies.Values) if (f.Root != null) Destroy(f.Root.gameObject);
            _enemies.Clear();
            _attackUntil.Clear();
            foreach (var a in _arrows) if (a.T != null) Destroy(a.T.gameObject);
            _arrows.Clear();
            _overlay.Clear();
            _lastStep = long.MinValue;
            _focus = -1;
            if (battle == null) return;
            var def = world.Map.Def;
            _fronts = BattleFronts.Build(def);
            _center = BattleFronts.KeepCenter(def);
            var gate = def.Zones.FirstOrDefault(z => z.Kind == ZoneKinds.Gate);
            var g = gate != null && gate.Slots.Count > 0 ? new Vector2((float)gate.Slots.Average(s => s[0]), (float)gate.Slots.Average(s => s[1])) : new Vector2(_center.X, _center.Y);
            _gate = World3dPlan.ToWorld(g.x, g.y, 3.2f);
            _keep = World3dPlan.ToWorld(_center.X, _center.Y, 7f);
            _gateMax = Mathf.Max(1f, battle.GateHp);
            _keepMax = Mathf.Max(1f, battle.KeepHp);
            // 처음 붙는 방향(웨이브 주 접근로)으로 카메라를 옮긴다
            string main = battle.Wave?.Approaches.FirstOrDefault();
            int idx = _fronts.FindIndex(f => f.Approach == main);
            if (idx >= 0) Focus(idx);
        }

        /// <summary>B: 적이 남은 다음 전선으로 카메라를 옮긴다.</summary>
        public void NextFront(World world)
        {
            var battle = world?.Battle;
            if (battle == null || _fronts.Count == 0) return;
            var status = BattleFronts.Status(battle, _fronts, _center);
            for (int k = 1; k <= _fronts.Count; k++)
            {
                int i = (_focus + k + _fronts.Count) % _fronts.Count;
                if (status[i].EnemiesUp > 0 || k == _fronts.Count) { Focus(i); return; }
            }
        }

        void Focus(int i)
        {
            _focus = i;
            var f = _fronts[i];
            var p = f.Wall + f.Out * 4f;
            _cam.Target = World3dPlan.ToWorld(p.X, p.Y);
            _cam.SetZoom01(Mathf.Min(_cam.Zoom01, 0.35f));
        }

        void UpdateEnemies(BattleSim battle, float alpha, bool newStep, bool first, float now)
        {
            var seen = new HashSet<UnitKey>();
            foreach (var u in battle.Units)
            {
                if (u.Key.Side != BattleSide.Enemy || u.Escaped) continue;
                seen.Add(u.Key);
                bool created = false;
                if (!_enemies.TryGetValue(u.Key, out var f))
                {
                    f = _figures.Create(_root, u);
                    _enemies[u.Key] = f;
                    created = true;
                }
                var target = World3dPlan.ToWorld(u.Position.X, u.Position.Y);
                if (newStep || created)
                {
                    f.From = created || first ? target : f.To;
                    f.To = target;
                }
                f.Root.position = Vector3.Lerp(f.From, f.To, alpha);
                var move = f.To - f.From;
                bool walking = move.sqrMagnitude > 1e-6f && !u.Down;
                Vector3 facing = walking ? move : Vector3.zero;
                if (!walking && u.Target.HasValue)
                {
                    var tu = battle.Unit(u.Target.Value);
                    if (tu != null) facing = World3dPlan.ToWorld(tu.Position.X, tu.Position.Y) - f.Root.position;
                }
                facing.y = 0f;
                if (facing.sqrMagnitude > 1e-6f)
                    f.Root.rotation = Quaternion.Slerp(f.Root.rotation, Quaternion.LookRotation(facing.normalized, Vector3.up), 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
                bool attacking = _attackUntil.TryGetValue(u.Key, out var until) && now < until;
                _figures.Play(f, BattleMotion.Choose(battle, u, walking, attacking));
            }
            foreach (var key in _enemies.Keys.Where(k => !seen.Contains(k)).ToList())
            {
                if (_enemies[key].Root != null) Destroy(_enemies[key].Root.gameObject);
                _enemies.Remove(key);
            }
        }

        Vector3 HeadOf(BattleSim battle, UnitKey key)
        {
            if (key.Side == BattleSide.Enemy && _enemies.TryGetValue(key, out var f) && f.Root != null) return f.Root.position + Vector3.up * (f.Height + 0.2f);
            var u = battle.Unit(key);
            if (u == null) return Vector3.zero;
            if (u.Character != null)
            {
                var at = _residents.PositionOf(u.Character.Id);
                if (at.HasValue) return at.Value + Vector3.up * 2f;
            }
            return World3dPlan.ToWorld(u.Position.X, u.Position.Y, 2f);
        }

        void SpawnEffects(BattleSim battle, float now)
        {
            foreach (var a in battle.LastAttacks)
            {
                var attacker = battle.Unit(a.Attacker);
                var head = HeadOf(battle, a.Target);
                if (a.Hit) _overlay.Popup(head, Mathf.CeilToInt(a.Damage).ToString(), a.Target.Side == BattleSide.Resident ? new Color(1f, 0.45f, 0.4f) : Color.white);
                if (attacker != null && attacker.Profile.Weapon != null && attacker.Profile.Weapon.Range > RangedFrom)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(go.GetComponent<Collider>());
                    go.transform.SetParent(_root, false);
                    go.transform.localScale = new Vector3(0.05f, 0.05f, 0.7f);
                    go.GetComponent<Renderer>().sharedMaterial = _arrowMat;
                    var from = HeadOf(battle, a.Attacker) - Vector3.up * 0.4f;
                    _arrows.Add(new Arrow { T = go.transform, From = from, To = head - Vector3.up * 0.5f, Born = now });
                }
            }
        }

        void UpdateArrows(float now)
        {
            for (int i = _arrows.Count - 1; i >= 0; i--)
            {
                var a = _arrows[i];
                float k = (now - a.Born) / ArrowSeconds;
                if (k >= 1f || a.T == null)
                {
                    if (a.T != null) Destroy(a.T.gameObject);
                    _arrows.RemoveAt(i);
                    continue;
                }
                var p = Vector3.Lerp(a.From, a.To, k) + Vector3.up * (ArrowArc * 4f * k * (1f - k));
                var next = Vector3.Lerp(a.From, a.To, Mathf.Min(1f, k + 0.05f)) + Vector3.up * (ArrowArc * 4f * (k + 0.05f) * (1f - k - 0.05f));
                a.T.position = p;
                if ((next - p).sqrMagnitude > 1e-6f) a.T.rotation = Quaternion.LookRotation(next - p, Vector3.up);
            }
        }

        void UpdateBars(BattleSim battle)
        {
            _overlay.BeginFrame();
            foreach (var u in battle.Units)
            {
                if (u.Down || u.Escaped) continue;
                if (u.Key.Side == BattleSide.Resident && u.Zone == null) continue;
                var head = HeadOf(battle, u.Key);
                _overlay.Bar(u.Key.ToString(), head, u.HpRatio, u.Key.Side == BattleSide.Resident ? AllyBar : EnemyBar, null);
            }
            if (!battle.GateOpen) _overlay.Bar("gate", _gate, battle.GateHp / _gateMax, GateBar, _data.Strings.Get("place.gate"));
            _overlay.Bar("keep", _keep, battle.KeepHp / _keepMax, KeepBar, "성채");
            _overlay.EndFrame();
        }

        void UpdateBoard(BattleSim battle)
        {
            int allies = 0, alliesUp = 0, enemies = 0, enemiesUp = 0;
            foreach (var u in battle.Units)
            {
                if (u.Key.Side == BattleSide.Resident) { if (u.Zone == null) continue; allies++; if (!u.Down) alliesUp++; }
                else { if (u.Escaped) continue; enemies++; if (!u.Down) enemiesUp++; }
            }
            enemies += battle.PendingSpawns;
            _boardText.text = "아군 " + alliesUp + "/" + allies + "   ·   적 " + enemiesUp + "/" + enemies
                              + "   ·   적 사기 " + Mathf.RoundToInt(battle.Morale) + "   ·   " + Mathf.FloorToInt(battle.Time) + "초   (B: 다음 전선)";
        }
    }
}
