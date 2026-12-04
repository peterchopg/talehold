using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Main3D;
using Talehold.View.Portraits;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.BattleProto
{
    /// <summary>
    /// 실제 웨이브 전투의 표시 방식(기본): 마을 실시간 화면에서 전투를 보여 주지 않는다.
    /// 전투가 시작되면 별도 무대(작전판, BattleBoard)로 넘어가 주민·적을 부대 말로 간략히 보이고,
    /// 어느 전선에서 교전이 벌어지면 암전·대진 카드와 함께 그 전선의 횡스크롤 전투 화면(FrontStage)으로 바로 넘어간다.
    /// 그 전선이 잠잠해지면 다른 교전 전선으로 이어서 넘어가고, 없으면 작전판으로 돌아온다. 전투가 끝나면 마을 화면으로 돌아간다.
    /// View는 Sim을 읽기만 한다(전투 자체는 실제 BattleSim이 그대로 돈다).
    /// </summary>
    public sealed class WaveBoard : MonoBehaviour
    {
        const int AllyPerSquad = 3, EnemyPerSquad = 4;
        /// <summary>보고 있는 전선이 이만큼 잠잠하면 다음 교전으로 넘어간다. 잠잠한 전선은 RearmSeconds 뒤 다시 교전하면 또 자동으로 연다.</summary>
        const float CalmSeconds = 2.5f, RearmSeconds = 6f;
        static readonly Color AllyBar = new Color(0.45f, 0.8f, 0.4f), EnemyBar = new Color(0.9f, 0.32f, 0.28f), FightBar = new Color(1f, 0.6f, 0.2f);
        static readonly Color AllyCloth = new Color(0.25f, 0.42f, 0.78f), EnemyCloth = new Color(0.75f, 0.2f, 0.16f);

        sealed class Squad
        {
            public int Id;
            public bool Enemy;
            public string Front, Name, Zone;
            public readonly List<UnitKey> Members = new List<UnitKey>();
            public Transform Root, Flag;
            public BattleFigure Leader;
            public readonly List<BattleFigure> Followers = new List<BattleFigure>();
            public Vector3 Pos, Facing = Vector3.forward;
            public bool Placed;
        }

        SimRunner _runner;
        GameData _data;
        BattleFigures _figures;
        Main3DCamera _mainCam;
        FrontStage _stage;
        BattleBoard _board;
        BattleOverlay _overlay;
        SquadBadges _badges;
        Transform _pieces;
        Material _matAlly, _matEnemy, _matPole, _matFight;
        Text _hint;
        BoardMinimap _minimap, _stageMinimap;
        OffscreenArrows _arrows;

        BattleSim _battle;
        List<FrontDef> _fronts = new List<FrontDef>();
        Vec2 _center;
        readonly List<Squad> _squads = new List<Squad>();
        readonly Dictionary<UnitKey, Squad> _squadOf = new Dictionary<UnitKey, Squad>();
        readonly Dictionary<string, Transform> _markers = new Dictionary<string, Transform>();
        readonly HashSet<string> _shown = new HashSet<string>();
        readonly Dictionary<string, float> _calmSince = new Dictionary<string, float>();
        bool _transition, _stageByUs, _wasStage;
        float _watchCalm;

        /// <summary>작전판이나 그 전선 교전 화면을 보여 주는 중.</summary>
        public bool Active { get; private set; }

        public void Build(SimRunner runner, BattleFigures figures, Main3DCamera mainCam, FrontStage stage, BattleBoard board)
        {
            _runner = runner;
            _data = runner.Data;
            _figures = figures;
            _mainCam = mainCam;
            _stage = stage;
            _board = board;
            _pieces = new GameObject("Wave Pieces").transform;
            _pieces.SetParent(board.Root, false);
            _pieces.gameObject.SetActive(false);
            _overlay = new GameObject("Wave Overlay").AddComponent<BattleOverlay>();
            _overlay.transform.SetParent(transform, false);
            _overlay.Build(32050);
            _overlay.Camera = board.Camera;
            _overlay.Visible = false;
            _badges = new GameObject("Wave Badges").AddComponent<SquadBadges>();
            _badges.transform.SetParent(transform, false);
            _badges.Build(32060);
            _badges.Camera = board.Camera;
            _badges.Visible = false;
            _hint = UiKit.Text(_overlay.Root, "Hint", 17, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            _hint.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(1200f, 28f));
            _hint.horizontalOverflow = HorizontalWrapMode.Overflow;
            _hint.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
            _hint.text = "전황판 — 교전이 벌어지면 그 전선의 전투 화면으로 넘어간다 · Tab 전투 화면/전황판 · 휠·WASD 카메라 · 미니맵을 눌러 이동";
            // 오른쪽 아래 미니맵(전황판·전선 전투 화면 둘 다) + 전황판의 화면 밖 주변 적 화살표
            _minimap = BoardMinimap.Create(_overlay.Root, board, new Vector2(-20f, 20f), 280f);
            _minimap.Clicked = w => _board.Focus(w, _board.Zoom);
            _arrows = new OffscreenArrows(_overlay.Root);
            if (stage.UiRoot != null)
            {
                _stageMinimap = BoardMinimap.Create(stage.UiRoot, board, new Vector2(-20f, 80f), 230f);
                _stageMinimap.Clicked = w => // 누른 곳에서 가장 가까운 교전 전선으로
                {
                    if (_battle == null || _transition) return;
                    var status = BattleFronts.Status(_battle, _fronts, _center);
                    var best = status.Where(s => s.Engaged).OrderBy(s => (FrontPoint(s.Front) - w).sqrMagnitude).FirstOrDefault();
                    if (best != null && best.Front.Approach != _stage.Current?.Approach) StartCoroutine(GoFront(best));
                };
            }
            _matAlly = figures.Solid(AllyCloth);
            _matEnemy = figures.Solid(EnemyCloth);
            _matPole = figures.Solid(new Color(0.35f, 0.28f, 0.2f));
            _matFight = figures.Solid(new Color(1f, 0.55f, 0.15f));
        }

        Vector3 W(float x, float z, float y = 0f) => _board.W(x, z, y);

        /// <summary>매 프레임 (컨트롤러가 FrontStage.Tick보다 먼저 부른다). on이 거짓이면(다른 표시 방식) 아무것도 하지 않는다.</summary>
        public void Tick(World world, float alpha, bool on)
        {
            var battle = on && world != null && world.Run.Phase == RunPhase.Battle ? world.Battle : null;
            if (battle != _battle)
            {
                if (Active) Leave();
                _battle = battle;
                if (battle != null) Begin(world);
            }
            if (_battle == null) return;

            Assign();
            var status = BattleFronts.Status(_battle, _fronts, _center);
            UpdateCalm(status);

            if (_stage.Active)
            {
                if (_stageMinimap != null) { _stageMinimap.BeginFrame(); FillMinimap(_stageMinimap, null, status); }
                _board.Visible = false;
                _overlay.Visible = false;
                _badges.Visible = false;
                _wasStage = true;
                var cur = status.FirstOrDefault(s => s.Front.Approach == _stage.Current?.Approach);
                _watchCalm = cur != null && cur.Engaged ? 0f : _watchCalm + Time.unscaledDeltaTime;
                if (!_transition && _watchCalm >= CalmSeconds)
                {
                    var next = status.Where(s => s.Engaged && s.Front.Approach != _stage.Current?.Approach)
                        .OrderBy(s => _shown.Contains(s.Front.Approach) ? 1 : 0).ThenByDescending(s => s.EnemiesUp).FirstOrDefault();
                    if (next != null) StartCoroutine(GoFront(next));
                    else StartCoroutine(GoBoard());
                }
                return;
            }
            if (_wasStage)
            {
                _wasStage = false;
                if (!_stageByUs) foreach (var s in status.Where(s => s.Engaged)) _shown.Add(s.Front.Approach); // 스스로 나왔다: 지금 교전은 다시 끌고 가지 않는다
                _stageByUs = false;
            }
            _board.Visible = true;
            _overlay.Visible = true;
            _badges.Visible = true;
            _board.UpdateCamera();
            DrawSquads(alpha, status);
            _minimap.BeginFrame();
            FillMinimap(_minimap, _arrows, status);

            if (!_transition)
            {
                var fresh = status.Where(s => s.Engaged && !_shown.Contains(s.Front.Approach)).OrderByDescending(s => s.EnemiesUp).FirstOrDefault();
                if (fresh != null) StartCoroutine(GoFront(fresh));
            }
        }

        /// <summary>Tab: 전투 화면이면 전황판으로, 전황판이면 가장 붐비는 교전 전선으로.</summary>
        public void Toggle()
        {
            if (_battle == null || _transition) return;
            if (_stage.Active) { _stageByUs = false; _stage.Exit(); return; }
            var status = BattleFronts.Status(_battle, _fronts, _center);
            var pick = status.Where(s => s.Engaged).OrderByDescending(s => s.EnemiesUp + s.AlliesUp).FirstOrDefault()
                       ?? status.OrderByDescending(s => s.EnemiesUp).FirstOrDefault();
            if (pick != null) StartCoroutine(GoFront(pick));
        }

        void Begin(World world)
        {
            Active = true;
            _fronts = BattleFronts.Build(world.Map.Def);
            _center = BattleFronts.KeepCenter(world.Map.Def);
            ClearPieces();
            _shown.Clear();
            _calmSince.Clear();
            _watchCalm = 0f;
            _board.Enter(world.Map.Def, _mainCam.Camera);
            _pieces.gameObject.SetActive(true);
            _board.Focus(W(_center.X, _center.Y), 0.55f);
            string wave = _battle.Wave != null ? _battle.Wave.Def.Id : "";
            StartCoroutine(Intro(wave));
        }

        IEnumerator Intro(string wave)
        {
            _transition = true;
            _board.Card("전투 개시", string.IsNullOrEmpty(wave) ? "전황판으로" : $"웨이브 {wave} — 전황판으로");
            _board.SetFade(1f);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return _board.FadeTo(0f, 0.6f);
            _transition = false;
        }

        void Leave()
        {
            Active = false;
            StopAllCoroutines();
            _transition = false;
            _board.SetFade(0f);
            if (_stage.Active) _stage.Exit();
            _pieces.gameObject.SetActive(false);
            _overlay.Clear();
            _overlay.Visible = false;
            _badges.Clear();
            _badges.Visible = false;
            _board.Leave(_mainCam.Camera);
            ClearPieces();
        }

        string FrontTitle(FrontDef f)
        {
            string dir = f.Approach == "north" ? "북" : f.Approach == "south" ? "남" : f.Approach == "west" ? "서" : f.Approach == "east" ? "동" : f.Approach;
            bool gate = f.Zone != null && _runner.World.Map.Def.Zones.Find(z => z.Id == f.Zone)?.Kind == ZoneKinds.Gate;
            return dir + (gate ? "쪽 성문" : "벽");
        }

        IEnumerator GoFront(FrontStatus s)
        {
            _transition = true;
            string title = $"{FrontTitle(s.Front)} 교전!";
            string sub = $"아군 {s.AlliesUp}  vs  적 {s.EnemiesUp}";
            yield return _board.Transition(title, sub, () =>
            {
                _shown.Add(s.Front.Approach);
                _watchCalm = 0f;
                _stageByUs = true;
                if (!_stage.ShowApproach(s.Front.Approach, false)) _stageByUs = false;
            });
            _transition = false;
        }

        IEnumerator GoBoard()
        {
            _transition = true;
            yield return _board.Transition("", "전황판으로", () => { _stageByUs = true; _stage.Exit(); }, 0.1f);
            _transition = false;
        }

        void UpdateCalm(List<FrontStatus> status)
        {
            float now = Time.unscaledTime;
            foreach (var s in status)
            {
                string k = s.Front.Approach;
                if (s.Engaged) { _calmSince.Remove(k); continue; }
                if (!_calmSince.ContainsKey(k)) _calmSince[k] = now;
                else if (now - _calmSince[k] >= RearmSeconds) _shown.Remove(k); // 한동안 잠잠했다: 다시 붙으면 또 연다
            }
        }

        // ───────────────────────── 부대 묶기·그리기 ─────────────────────────

        /// <summary>새로 보인 유닛을 부대에 넣는다: 주민은 배치 구역마다 3명씩, 적은 전선마다 나타난 순서로 4명씩.</summary>
        void Assign()
        {
            foreach (var u in _battle.Units.OrderBy(u => u.Key))
            {
                if (_squadOf.ContainsKey(u.Key) || u.Escaped) continue;
                bool enemy = u.Key.Side == BattleSide.Enemy;
                if (!enemy && u.Zone == null) continue;
                var front = BattleFronts.FrontOf(_fronts, _center, u);
                string fk = front?.Approach ?? "";
                var squad = _squads.LastOrDefault(q => q.Enemy == enemy && (enemy ? q.Front == fk : q.Zone == u.Zone) && q.Members.Count < (enemy ? EnemyPerSquad : AllyPerSquad));
                if (squad == null)
                {
                    string name = enemy ? (u.Enemy?.Def?.Name ?? "적") : (u.Character?.Name ?? "주민");
                    squad = new Squad { Id = _squads.Count, Enemy = enemy, Front = fk, Zone = u.Zone, Name = name + " 부대" };
                    _squads.Add(squad);
                }
                squad.Members.Add(u.Key);
                _squadOf[u.Key] = squad;
            }
        }

        BattleUnit Unit(UnitKey k)
        {
            foreach (var u in _battle.Units) if (u.Key.Equals(k)) return u;
            return null;
        }

        void MakeToken(Squad q, List<BattleUnit> members)
        {
            q.Root = new GameObject("Squad " + q.Name).transform;
            q.Root.SetParent(_pieces, false);
            q.Root.localScale = Vector3.one * BattleBoard.PieceScale; // 요새보다 인물이 돋보이게
            q.Leader = _figures.Create(q.Root, members[0]);
            q.Leader.Root.localPosition = Vector3.zero;
            for (int i = 1; i < members.Count && i < 3; i++)
            {
                var f = _figures.Create(q.Root, members[i]);
                f.Root.localPosition = new Vector3(i == 1 ? -0.55f : 0.55f, 0f, -0.6f);
                f.Root.localScale = Vector3.one * 0.72f;
                q.Followers.Add(f);
            }
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var col = ring.GetComponent<Collider>();
            if (col != null) Destroy(col);
            ring.transform.SetParent(q.Root, false);
            ring.transform.localPosition = new Vector3(0f, 0.02f, -0.2f);
            ring.transform.localScale = new Vector3(1.9f, 0.015f, 1.9f);
            ring.GetComponent<Renderer>().sharedMaterial = q.Enemy ? _matEnemy : _matAlly;
            var pole = _figures.Block(q.Root, "Pole", Vector3.zero, new Vector3(0.06f, 2.6f, 0.06f), _matPole);
            pole.transform.localPosition = new Vector3(-0.35f, 1.3f, -0.15f);
            var flag = _figures.Block(q.Root, "Flag", Vector3.zero, new Vector3(0.05f, 0.45f, 0.7f), q.Enemy ? _matEnemy : _matAlly);
            flag.transform.localPosition = new Vector3(-0.35f, 2.35f, -0.5f);
            q.Flag = flag.transform;
        }

        /// <summary>전선 하나의 작전판 위치(그 전선의 적 평균, 없으면 성채 쪽).</summary>
        Vector3 FrontPoint(FrontDef f)
        {
            var near = _battle.Units.Where(u => !u.Down && !u.Escaped && u.Key.Side == BattleSide.Enemy && BattleFronts.FrontOf(_fronts, _center, u) == f).ToList();
            return near.Count == 0 ? W(_center.X, _center.Y) : W(near.Average(u => u.Position.X), near.Average(u => u.Position.Y));
        }

        /// <summary>미니맵에 부대(실제 전투 유닛 위치로)·교전 전선을 찍는다. arrows가 있으면 화면 밖 적 부대 화살표도.</summary>
        void FillMinimap(BoardMinimap mm, OffscreenArrows arrows, List<FrontStatus> status)
        {
            var cam = _board.Camera;
            var from = cam != null ? cam.transform.position : W(_center.X, _center.Y);
            arrows?.Begin();
            int allies = 0, enemies = 0;
            foreach (var q in _squads)
            {
                var up = q.Members.Select(Unit).Where(u => u != null && !u.Down && !u.Escaped).ToList();
                if (up.Count == 0) continue;
                var p = W(up.Average(u => u.Position.X), up.Average(u => u.Position.Y));
                if (q.Enemy) enemies++; else allies++;
                mm.Mark(p, q.Enemy ? BoardMinimap.Enemy : BoardMinimap.Ally, 9f);
                if (q.Enemy) arrows?.Enemy(p, q.Name, from);
            }
            foreach (var s in status.Where(s => s.Engaged))
            {
                bool current = _stage.Active && s.Front.Approach == _stage.Current?.Approach;
                mm.Glyph(FrontPoint(s.Front), "⚔", current ? Color.white : BoardMinimap.Fight, current ? 18 : 15);
            }
            mm.EndFrame(_stage.Active ? null : cam, allies, enemies);
            arrows?.End(cam);
        }

        void DrawSquads(float alpha, List<FrontStatus> status)
        {
            float now = Time.unscaledTime;
            _overlay.BeginFrame();
            _badges.BeginFrame();
            foreach (var q in _squads)
            {
                var members = q.Members.Select(Unit).Where(u => u != null).ToList();
                var up = members.Where(u => !u.Down && !u.Escaped).ToList();
                if (up.Count == 0)
                {
                    if (q.Root != null && q.Root.gameObject.activeSelf) q.Root.gameObject.SetActive(false);
                    continue;
                }
                if (q.Root == null) MakeToken(q, members);
                if (!q.Root.gameObject.activeSelf) q.Root.gameObject.SetActive(true);
                float x = up.Average(u => u.Position.X), z = up.Average(u => u.Position.Y);
                var target = W(x, z);
                var prev = q.Placed ? q.Pos : target;
                q.Pos = q.Placed ? Vector3.Lerp(q.Pos, target, 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime)) : target;
                q.Placed = true;
                var move = q.Pos - prev;
                move.y = 0f;
                bool walking = move.sqrMagnitude > 1e-6f;
                q.Root.position = q.Pos;
                var lead = up[0];
                bool fighting = lead.Target.HasValue;
                if (fighting)
                {
                    var t = Unit(lead.Target.Value);
                    if (t != null) q.Facing = W(t.Position.X, t.Position.Y) - q.Pos;
                }
                else if (walking) q.Facing = move;
                q.Facing.y = 0f;
                if (q.Facing.sqrMagnitude > 1e-6f)
                    q.Root.rotation = Quaternion.Slerp(q.Root.rotation, Quaternion.LookRotation(q.Facing.normalized, Vector3.up), 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime));
                string motion = fighting ? ((int)(now * 1.6f + q.Id) % 2 == 0 ? "attack" : "guard") : walking ? "walk" : "guard";
                _figures.Play(q.Leader, motion);
                for (int i = 0; i < q.Followers.Count; i++)
                {
                    bool alive = i + 1 < members.Count && !members[i + 1].Down && !members[i + 1].Escaped;
                    if (q.Followers[i].Root.gameObject.activeSelf != alive) q.Followers[i].Root.gameObject.SetActive(alive);
                    _figures.Play(q.Followers[i], motion);
                }
                q.Flag.localRotation = Quaternion.Euler(0f, Mathf.Sin(now * 5f + q.Id) * 8f, 0f);
                float hp = members.Sum(u => u.Down || u.Escaped ? 0f : u.HpRatio) / Mathf.Max(1, members.Count);
                var rest = members.Skip(1).Take(3).ToList();
                _badges.Badge("q" + q.Id, q.Pos + Vector3.up * (2.4f * BattleBoard.PieceScale), new BadgeInfo
                {
                    Enemy = q.Enemy, Name = q.Name, Leader = PortraitOf(members[0]), Hp = hp, Up = up.Count, Total = members.Count, Fighting = fighting,
                    Members = rest.Select(PortraitOf).ToArray(), MembersDown = rest.Select(u => u.Down || u.Escaped).ToArray(),
                    Doing = walking ? "이동" : "대기",
                });
            }

            // 교전 중인 전선: 바닥의 맥동 고리 + "⚔ 교전 중"
            var live = new HashSet<string>();
            foreach (var s in status.Where(s => s.Engaged))
            {
                var near = _battle.Units.Where(u => !u.Down && !u.Escaped && u.Key.Side == BattleSide.Enemy && BattleFronts.FrontOf(_fronts, _center, u) == s.Front).ToList();
                if (near.Count == 0) continue;
                string k = s.Front.Approach;
                live.Add(k);
                if (!_markers.TryGetValue(k, out var m))
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    var col = go.GetComponent<Collider>();
                    if (col != null) Destroy(col);
                    go.transform.SetParent(_pieces, false);
                    go.GetComponent<Renderer>().sharedMaterial = _matFight;
                    m = go.transform;
                    _markers[k] = m;
                }
                float mx = near.Average(u => u.Position.X), mz = near.Average(u => u.Position.Y);
                float pulse = (3f + Mathf.Sin(now * 6f) * 0.4f) * BattleBoard.PieceScale;
                m.position = W(mx, mz, 0.03f);
                m.localScale = new Vector3(pulse, 0.01f, pulse);
                _overlay.Bar("f" + k, W(mx, mz, 3.6f * BattleBoard.PieceScale), s.AlliesUp / Mathf.Max(1f, s.AlliesUp + s.EnemiesUp), FightBar, $"⚔ {FrontTitle(s.Front)} 교전 중 — 아군 {s.AlliesUp} vs 적 {s.EnemiesUp}");
            }
            foreach (var k in _markers.Keys.ToList())
            {
                if (live.Contains(k)) continue;
                if (_markers[k] != null) Destroy(_markers[k].gameObject);
                _markers.Remove(k);
            }
            _overlay.EndFrame();
            _badges.EndFrame();
        }

        /// <summary>주민 일러스트(초상화). 등록된 그림이 없으면 코드가 그린 얼굴, 적은 없음(이름 첫 글자 문장).</summary>
        Sprite PortraitOf(BattleUnit u)
        {
            var c = u?.Character;
            if (c == null) return null;
            return Art.ArtRegistry.Current?.Portrait(c.ArchetypeId, EmotionIds.Calm)
                   ?? PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, EmotionIds.Calm);
        }

        void ClearPieces()
        {
            foreach (var q in _squads) if (q.Root != null) Destroy(q.Root.gameObject);
            _squads.Clear();
            _squadOf.Clear();
            foreach (var m in _markers.Values) if (m != null) Destroy(m.gameObject);
            _markers.Clear();
            if (_badges != null) _badges.Clear();
        }
    }
}
