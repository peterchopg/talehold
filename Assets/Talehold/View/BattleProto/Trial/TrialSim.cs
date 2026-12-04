using System;
using System.Collections.Generic;
using System.Linq;

namespace Talehold.View.BattleProto.Trial
{
    public sealed class TrialSquad
    {
        public int Id;
        public int Side;
        public float AnchorX;
        public float LaneZ;
        public bool Engaged;
        /// <summary>전투 전에 고른 전략 ID (A). 상대는 Opponent 분대.</summary>
        public string Strategy;
        public int Opponent = -1;
        public float LastDownTime = -9f;
    }

    /// <summary>
    /// 방법 A "시험의 장": 분대가 대열을 지어 행군하다 적 분대와 붙으면 각자 직업 AI로 싸운다(공통 규칙은 TrialCombat).
    /// </summary>
    public sealed partial class TrialSim : TrialCombat
    {
        public readonly List<TrialSquad> Squads = new List<TrialSquad>();
        float _ballistaTimer;

        public TrialSim(TrialConfig cfg, ulong seed, int trialLevel, int fortressLevel, IEnumerable<string> defenses)
            : base(cfg, seed, trialLevel, fortressLevel, defenses) { }

        protected override bool InCombat(TrialUnit u) => Squads[u.Squad].Engaged;
        protected override void OnUnitDown(TrialUnit u) => Squads[u.Squad].LastDownTime = Time;
        protected override float LastAllyDown(TrialUnit u) => Squads[u.Squad].LastDownTime;
        protected override float ClampZ(float z) => Clamp(z, -Cfg.ArenaDepth * 0.5f - 0.5f, Cfg.ArenaDepth * 0.5f + 0.5f);

        public TrialSquad AddSquad(int side)
        {
            var s = new TrialSquad { Id = Squads.Count, Side = side };
            Squads.Add(s);
            return s;
        }

        /// <summary>유닛을 분대에 넣는다. statHp·statAtk는 육성(능력치)에서 온 배율.</summary>
        public TrialUnit AddUnit(TrialSquad squad, TrialClassDef def, string name, int level, string variant, IEnumerable<string> traits,
            float statHp = 1f, float statAtk = 1f, int residentId = 0, string model = null)
        {
            return CreateUnit(squad.Side, squad.Id, def, name, level, variant, traits, statHp, statAtk, residentId, model);
        }

        /// <summary>적 분대를 시험 레벨에 맞춰 만든다 (분대마다 전열 2 + 후열·공중 1~2).</summary>
        public void GenerateEnemies()
        {
            int squads = Math.Min(4, Cfg.EnemySquadsBase + (TrialLevel + 1) / Math.Max(1, Cfg.EnemySquadsDivisor));
            var fronts = Cfg.Enemies.Where(e => Cfg.Class(e.Class)?.Row == "front").ToList();
            var others = Cfg.Enemies.Where(e => Cfg.Class(e.Class)?.Row != "front").ToList();
            for (int s = 0; s < squads; s++)
            {
                var sq = AddSquad(1);
                int back = 1 + (TrialLevel >= 3 && _rng.Chance(0.5) ? 1 : 0);
                var picks = new List<TrialEnemyDef> { fronts[_rng.NextInt(fronts.Count)], fronts[_rng.NextInt(fronts.Count)] };
                for (int i = 0; i < back; i++) picks.Add(others[_rng.NextInt(others.Count)]);
                foreach (var e in picks)
                {
                    var def = Cfg.Class(e.Class);
                    string variant = def.Id == "ranged" ? (_rng.Chance(0.5) ? "archer" : "mage") : def.Id == "lancer" ? (_rng.Chance(0.3) ? "dragon" : "lance") : null;
                    var traits = new List<string>();
                    if (_rng.Chance(0.12)) traits.Add("berserk");
                    if (_rng.Chance(0.08)) traits.Add("coward");
                    if (_rng.Chance(0.08)) traits.Add("rod");
                    AddUnit(sq, def, e.Name, TrialLevel, variant, traits);
                }
            }
        }

        /// <summary>대열을 세우고 시작 대사·날씨를 정한다. 분대·유닛을 다 넣은 뒤 한 번.</summary>
        public void Begin()
        {
            foreach (var side in new[] { 0, 1 })
            {
                var squads = Squads.Where(q => q.Side == side).ToList();
                for (int i = 0; i < squads.Count; i++)
                {
                    var q = squads[i];
                    q.LaneZ = Cfg.ArenaDepth * ((i + 0.5f) / squads.Count - 0.5f);
                    q.AnchorX = side == 0 ? 6f : Cfg.ArenaLength - 6f;
                    var members = Units.Where(u => u.Squad == q.Id).ToList();
                    for (int k = 0; k < members.Count; k++)
                    {
                        var u = members[k];
                        var (ox, oz) = FormationOffset(u, k, members.Count);
                        u.X = u.PrevX = q.AnchorX + ox;
                        u.Z = u.PrevZ = q.LaneZ + oz;
                        u.Y = u.Class.Row == "air" ? 2f : 0f;
                        u.AttackTimer = (float)_rng.NextDouble() * u.Cooldown;
                        u.AbilityTimer = u.Class.AbilityCooldown * (0.4f + 0.4f * (float)_rng.NextDouble());
                    }
                }
            }
            foreach (var u in Units.Where(u => u.Side == 0))
                u.Morale += Cfg.MoralePerFriend * Units.Count(o => o.Side == 0 && o.Squad == u.Squad && o != u && u.Friends.Contains(o.ResidentId));
            if (Defenses.Contains("traps"))
                for (int i = 0; i < 4; i++) Traps.Add(new TrialTrap { X = 13f, Z = Cfg.ArenaDepth * ((i + 0.5f) / 4f - 0.5f), OwnerSide = 0, Damage = 25f, Root = 2f });
            var w = StartWeather();
            AddLog($"시험의 장 개막 · 시험 {TrialLevel}단계 · 날씨 {w.Name}");
            foreach (var u in Units.Where(u => u.Side == 0).OrderBy(_ => _flavor.NextUInt()).Take(3)) Say(u, "start");
            PlanTactics();
        }

        (float, float) FormationOffset(TrialUnit u, int index, int count)
        {
            float dir = u.Side == 0 ? 1f : -1f;
            float x = u.Class.Row == "front" ? 1.2f : u.Class.Row == "air" ? -0.5f : -1.6f;
            float z = (index - (count - 1) * 0.5f) * 0.75f;
            return (x * dir, z);
        }

        public void Step()
        {
            if (Over) return;
            if (!Committed) Commit();
            if (PendingIncident != null)
            {
                if (AutoResolveIncidents) AutoResolve();
                else if (Cfg.IncidentPausesBattle) return; // 옛 방식: 화면이 판정할 때까지 전투가 멈춘다
                // 아니면 판정 창은 옆에 떠 있고 전투는 계속된다(결과 굴림은 사건이 날 때 미리 뽑아 두어 누르는 때와 무관하다)
            }
            float dt = Cfg.StepSeconds;
            BeginStep(dt);
            Fortress(dt);
            MoveSquads(dt);
            foreach (var u in Units.ToList())
                if (u.Alive) Act(u, dt);
            EndStep();
            CheckEnd();
            if (!Over) IncidentTimer(dt);
        }

        void Fortress(float dt)
        {
            if (Defenses.Contains("shrine"))
                foreach (var u in Units) if (u.Side == 0 && u.Alive) u.Hp = Math.Min(u.MaxHp, u.Hp + 2f * dt);
            if (Defenses.Contains("ballista"))
            {
                _ballistaTimer += dt;
                if (_ballistaTimer >= 6f)
                {
                    _ballistaTimer = 0f;
                    var t = Units.Where(u => u.Side == 1 && u.Alive && !u.Summoned).OrderByDescending(u => u.Hp).ThenBy(u => u.Id).FirstOrDefault();
                    if (t != null)
                    {
                        Fx.Add(new TrialFx { Kind = "arrow", X = 0.5f, Z = 0f, X2 = t.X, Z2 = t.Z, Time = Time });
                        Damage(null, t, 35f, "노포");
                    }
                }
            }
        }

        void MoveSquads(float dt)
        {
            foreach (var q in Squads)
            {
                var members = Units.Where(u => u.Squad == q.Id && u.Alive && !u.Fleeing).ToList();
                if (members.Count == 0) continue;
                if (q.Engaged) continue;
                TrialSquad foe = null;
                float best = float.MaxValue;
                foreach (var o in Squads)
                {
                    if (o.Side == q.Side || !Units.Any(u => u.Squad == o.Id && u.Alive)) continue;
                    float d = Math.Abs(o.AnchorX - q.AnchorX) + Math.Abs(o.LaneZ - q.LaneZ) * 0.5f;
                    if (d < best) { best = d; foe = o; }
                }
                if (foe == null) continue;
                bool contact = Math.Abs(foe.AnchorX - q.AnchorX) <= Cfg.EngageDistance
                               || members.Any(m => Units.Any(e => e.Side != q.Side && e.Alive && Dist(m, e) <= Math.Max(m.Range, 2f) + 1f));
                if (contact) { q.Engaged = true; foe.Engaged = true; continue; }
                float speed = members.Min(m => EffSpeed(m)) * 0.9f;
                q.AnchorX += Math.Sign(foe.AnchorX - q.AnchorX) * speed * dt;
                q.LaneZ += Math.Sign(foe.LaneZ - q.LaneZ) * Math.Min(Math.Abs(foe.LaneZ - q.LaneZ), 0.3f * dt);
            }
        }

        void Act(TrialUnit u, float dt)
        {
            if (Time < u.StunUntil) return;
            float dir = u.Side == 0 ? 1f : -1f;
            if (u.Fleeing)
            {
                MoveToward(u, u.Side == 0 ? -1f : Cfg.ArenaLength + 1f, u.Z, EffSpeed(u) * 1.2f, dt);
                if (u.X < 0f || u.X > Cfg.ArenaLength)
                {
                    u.Fled = true;
                    u.Fleeing = false;
                    AddLog($"{u.Name}이(가) 전장을 이탈했다.");
                }
                return;
            }
            if (u.Stealth && Time > 6f) u.Stealth = false; // 은신은 6초까지
            var squad = Squads[u.Squad];
            bool free = squad.Engaged || u.Class.Row == "air" || u.Class.Ability == "ambush" || u.Summoned;

            Ability(u, dt);

            if (!free)
            {
                var (ox, oz) = FormationOffset(u, Units.Where(m => m.Squad == u.Squad).ToList().IndexOf(u), Units.Count(m => m.Squad == u.Squad));
                MoveToward(u, squad.AnchorX + ox, squad.LaneZ + oz, EffSpeed(u), dt);
                return;
            }

            u.RetargetTimer -= dt;
            if (u.Target == null || !u.Target.Alive || u.Target.Stealth || u.RetargetTimer <= 0f)
            {
                u.Target = ChooseTarget(u);
                u.RetargetTimer = 1f;
            }
            var t = u.Target;
            if (t == null)
            {
                MoveToward(u, u.X + dir * 2f, u.Z, EffSpeed(u), dt);
                return;
            }
            Fight(u, t, dt);
        }

        TrialUnit ChooseTarget(TrialUnit u)
        {
            var foes = Units.Where(e => e.Side != u.Side && e.Alive && !e.Stealth).ToList();
            if (Time < u.ConfuseUntil) // 혼란: 가장 가까운 누구든
            {
                var any = Units.Where(e => e != u && e.Alive && !e.Stealth).OrderBy(e => Dist(u, e)).ThenBy(e => e.Id).FirstOrDefault();
                return any;
            }
            if (foes.Count == 0) return null;
            bool melee = u.Class.Range < 2.5f;
            if (melee)
            {
                var tank = foes.Where(e => e.Class.Ability == "taunt" && Dist(u, e) <= e.Class.AbilityPower).OrderBy(e => Dist(u, e)).ThenBy(e => e.Id).FirstOrDefault();
                if (tank != null && u.Class.Targeting == "nearest") return tank;
            }
            switch (u.Class.Targeting)
            {
                case "backline":
                    var back = foes.Where(e => e.Class.Row == "back").OrderBy(e => e.Hp).ThenBy(e => e.Id).FirstOrDefault();
                    if (back != null) return back;
                    break;
                case "weakest":
                    return foes.OrderBy(e => Dist(u, e) > EffRange(u) ? 1 : 0).ThenBy(e => e.Hp).ThenBy(e => e.Id).First();
                case "cluster":
                    return foes.OrderByDescending(e => foes.Count(o => Dist(o, e) <= 1.5f)).ThenBy(e => Dist(u, e)).ThenBy(e => e.Id).First();
            }
            return foes.OrderBy(e => Dist(u, e) + (e.Class.Row == "air" && melee ? 3f : 0f)).ThenBy(e => e.Id).First();
        }

        protected override void SpawnSummon(TrialUnit owner, float x, float z)
        {
            var sq = Squads[owner.Squad];
            var def = new TrialClassDef { Id = "skeleton", Name = "해골병", Row = "front", Hp = 45, Atk = 7, Def = 2, Range = 1.1f, Speed = 1.6f, Cooldown = 1.1f, Targeting = "nearest", Ability = "", Model = owner.Model };
            var s = AddUnit(sq, def, "해골병", owner.Level, null, null);
            s.Summoned = true;
            s.X = s.PrevX = x;
            s.Z = s.PrevZ = z;
            s.Model = owner.Side == 0 ? "oswald" : owner.Model;
            Fx.Add(new TrialFx { Kind = "summon", X = x, Z = z, Time = Time });
        }

        protected override void Sinkhole()
        {
            var ground = Units.Where(u => u.Alive && u.Class.Row != "air").ToList();
            if (ground.Count == 0) return;
            var center = ground.OrderByDescending(u => ground.Count(o => Dist(o, u) <= Cfg.SinkholeRadius)).ThenBy(_ => _rng.NextUInt()).First();
            float cx = center.X, cz = center.Z;
            Fx.Add(new TrialFx { Kind = "hole", X = cx, Z = cz, Radius = Cfg.SinkholeRadius, Time = Time });
            var j = Card($"지반 침하 · {Math.Round(cx)}m 지점", "event");
            int fell = 0;
            foreach (var u in ground.Where(u => (u.X - cx) * (u.X - cx) + (u.Z - cz) * (u.Z - cz) <= Cfg.SinkholeRadius * Cfg.SinkholeRadius).ToList())
            {
                float p = Cfg.SinkholeFallChance * (u.Class.Heavy ? Cfg.HeavyFallMultiplier : 1f);
                int need = Pct(p), roll = D100();
                bool fall = roll <= need;
                if (fall && u.Has("lucky")) { roll = D100(); fall = roll <= need; }
                j.Lines.Add((u.Name + (u.Class.Heavy ? " (무거움)" : ""), $"d100 {roll} / {need} → {(fall ? "추락" : "버팀")}"));
                if (!fall) continue;
                fell++;
                u.StunUntil = Time + 3f;
                Damage(null, u, u.MaxHp * 0.2f, "싱크홀");
                Say(u, "fall", null, 0.7f);
            }
            j.Result = fell > 0 ? $"{fell}명 추락" : "모두 버팀";
        }

        protected override void Siege()
        {
            var sq = AddSquad(1);
            sq.AnchorX = Cfg.ArenaLength + 1f;
            sq.LaneZ = 0f;
            var tank = Cfg.Class("tank");
            var ram = AddUnit(sq, tank, "공성추", TrialLevel, null, null, 2.2f, 1.3f);
            ram.Model = "bron";
            var warrior = Cfg.Class("warrior");
            var w1 = AddUnit(sq, warrior, "공성 돌격병", TrialLevel, null, null);
            var w2 = AddUnit(sq, warrior, "공성 돌격병", TrialLevel, null, null);
            int k = 0;
            foreach (var u in new[] { ram, w1, w2 }) { u.X = u.PrevX = Cfg.ArenaLength + 1f + k * 0.8f; u.Z = u.PrevZ = (k - 1) * 0.8f; k++; }
            var j = Card("공성 돌격", "event");
            j.Lines.Add(("증원", "공성추 1 · 돌격병 2"));
            foreach (var e in Units.Where(e => e.Side == 0 && e.Alive && e.Class.Ability == "bomb").ToList())
            {
                int need = Pct(Cfg.SiegeTrapChance), roll = D100();
                bool trap = roll <= need;
                j.Lines.Add(($"{e.Name} 함정", $"d100 {roll}/{need} → {(trap ? "명중" : "실패")}"));
                if (trap) Damage(e, ram, 40f, "급조 함정");
            }
            j.Result = "적 증원!";
            var s = Units.Where(a => a.Side == 0 && a.Alive && !a.Summoned).OrderBy(_ => _flavor.NextUInt()).FirstOrDefault();
            if (s != null) Say(s, "siege", null, 1f, true);
        }

        void CheckEnd()
        {
            int allies = Units.Count(u => u.Side == 0 && u.Alive && !u.Summoned);
            int enemies = Units.Count(u => u.Side == 1 && u.Alive && !u.Summoned);
            if (allies > 0 && enemies > 0 && Time < Cfg.TimeLimit) return;
            Over = true;
            if (enemies == 0 && allies > 0) { Winner = 0; EndReason = "적 전멸"; }
            else if (allies == 0) { Winner = 1; EndReason = "아군 전멸"; }
            else
            {
                float a = Units.Where(u => u.Side == 0 && u.Alive && !u.Summoned).Sum(u => u.HpRatio);
                float e = Units.Where(u => u.Side == 1 && u.Alive && !u.Summoned).Sum(u => u.HpRatio);
                Winner = a >= e ? 0 : 1;
                EndReason = "시간 종료 · 남은 전력 비교";
            }
            AddLog(Winner == 0 ? $"승리! ({EndReason})" : $"패배… ({EndReason})");
            foreach (var u in Units.Where(u => u.Side == 0 && u.Alive && !u.Summoned).Take(2)) Say(u, Winner == 0 ? "victory" : "defeat", null, 1f, true);
        }
    }
}
