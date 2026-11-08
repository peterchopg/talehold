using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;

namespace Talehold.Sim.Combat
{
    /// <summary>
    /// 주민 전투 결정 (04 4.7 구현 규칙, ResidentDecisions 단계). 0.5초마다 또는 인터럽트 다음 스텝에
    /// 생활과 같은 UtilityScorer로 B 행동을 고르고, 실행은 battleExec 종류로 매 스텝 이어 간다.
    /// </summary>
    public sealed class ResidentBattleAI : IBattleSystem
    {
        readonly GameData _data;
        readonly UtilityScorer _scorer;
        readonly List<ActionDef> _candidates;

        public ResidentBattleAI(GameData data)
        {
            _data = data;
            _scorer = new UtilityScorer(data);
            _candidates = data.Actions.Where(a => a.Category == ActionCategories.Battle && a.BattleExec != null).ToList();
        }

        public void Step(BattleSim battle)
        {
            long now = battle.StepCount;
            long interval = battle.StepsFor(battle.Balance.Decisions.DecisionSeconds);
            foreach (var u in battle.Units)
            {
                if (u.Key.Side != BattleSide.Resident || u.Down || u.Character == null || u.Zone == null) continue; // 배치된 주민만 (대피자는 6.5)
                if (u.Emergency != null && now >= u.EmergencyUntil)
                {
                    u.Emergency = null; // 긴급 명령이 끝나면 구역 방어로
                    u.EmergencyTarget = null;
                    u.Interrupt = true;
                }
                if (u.Interrupt || now >= u.NextDecisionStep)
                {
                    Decide(battle, u);
                    u.Interrupt = false;
                    u.NextDecisionStep = now + interval;
                }
                Execute(battle, u);
            }
        }

        /// <summary>후보 점수 → 선택 → 결정 기록. 고른 행동과 대상을 유닛에 둔다.</summary>
        public DecisionTrace Decide(BattleSim battle, BattleUnit u)
        {
            var c = u.Character;
            var ai = battle.World?.Rng[RngStream.AI] ?? battle.Rng;
            var scores = new List<ActionScore>();
            var targets = new Dictionary<ActionScore, UnitKey?>();
            var defs = new Dictionary<ActionScore, ActionDef>();

            foreach (var def in _candidates)
            {
                bool current = def.Id == u.ActionId;
                if (def.Target == "enemy")
                {
                    if (!DslEvaluator.AllTrue(def.ParsedGate, new BattleGateContext(battle, u, null))) continue;
                    var (enemy, score) = BattleSenses.EngageTarget(battle, u);
                    if (enemy == null) continue;
                    var s = _scorer.Score(def, c, new BattleInputs(battle, u, enemy, score), ai, current && u.ActionTarget == enemy.Key,
                        BattleOrderRules.Extras(battle, u, def, enemy.Key, null));
                    scores.Add(s);
                    targets[s] = enemy.Key;
                    defs[s] = def;
                }
                else if (def.Target == "ally")
                {
                    foreach (var ally in battle.Units)
                    {
                        if (ally == u || ally.Key.Side != BattleSide.Resident || ally.Character == null) continue;
                        if (!DslEvaluator.AllTrue(def.ParsedGate, new BattleGateContext(battle, u, ally))) continue;
                        if (def.BattleExec == BattleExecKinds.Approach && !BattleSenses.Injured(battle, ally)) continue;
                        var extras = battle.World == null ? new List<ScoreFactor>() : DecisionSystem.RelationBonus(battle.World, def, c, ally.Character);
                        extras.AddRange(DecisionSystem.MemoryBonus(_data, def, c, ally.Character)); // 기억 가산 (04 4.8)
                        var s = _scorer.Score(def, c, new BattleInputs(battle, u, ally, 0f), ai, current && u.ActionTarget == ally.Key,
                            BattleOrderRules.Extras(battle, u, def, ally.Key, extras), ally.Character.Id);
                        scores.Add(s);
                        targets[s] = ally.Key;
                        defs[s] = def;
                    }
                }
                else
                {
                    if (!DslEvaluator.AllTrue(def.ParsedGate, new BattleGateContext(battle, u, null))) continue;
                    var s = _scorer.Score(def, c, new BattleInputs(battle, u, null, 0f), ai, current, BattleOrderRules.Extras(battle, u, def, null, null));
                    scores.Add(s);
                    targets[s] = null;
                    defs[s] = def;
                }
            }
            if (scores.Count == 0) return null;

            var (chosen, runnerUp) = _scorer.Select(scores, ai);
            var trace = new DecisionTrace(battle.World?.Clock.Tick ?? 0, c.Id, chosen, runnerUp);
            if (c.Traces == null) c.Traces = new DecisionTraceBuffer(_data.Balance.Ai.TraceBufferSize);
            c.Traces.Add(trace);

            // 거부 판정 (04 4.9): 명령이 있는데 고른 행동이 준수 집합 밖이면 거부.
            var (set, emergency) = BattleOrderRules.Current(battle, u);
            if (set != null && !BattleOrderRules.Complies(battle, u, set, emergency, defs[chosen], targets[chosen]))
            {
                trace.BestCompliant = UtilityScorer.Sort(scores.Where(x => BattleOrderRules.Complies(battle, u, set, emergency, defs[x], targets[x]))).FirstOrDefault();
                trace.Flags |= DecisionFlags.Refusal;
                battle.AddRefusal(u.Key, chosen.ActionId);
            }

            // Heroic (12.9): 체력이 낮거나 겁에 질린 채 타인을 위한 행동(구원·치료)을 골랐다.
            var exec = defs[chosen].BattleExec;
            var hb = _data.Balance.Battle.Heroic;
            bool heroic = (exec == BattleExecKinds.Rescue || exec == BattleExecKinds.Approach) && (u.HpRatio < hb.HpRatio || u.Fear >= hb.Fear);
            if (heroic) trace.Flags |= DecisionFlags.Heroic;

            var target = targets[chosen];
            if (chosen.ActionId != u.ActionId || target != u.ActionTarget)
            {
                u.ActionHeroic = heroic;
                u.ActionId = chosen.ActionId;
                u.ActionTarget = target;
                u.Target = null;
                u.StopMoving();
            }
            return trace;
        }

        void Execute(BattleSim battle, BattleUnit u)
        {
            var def = u.ActionId == null ? null : _candidates.Find(a => a.Id == u.ActionId);
            if (def == null) return;
            var target = u.ActionTarget.HasValue ? battle.Unit(u.ActionTarget.Value) : null;
            var d = battle.Balance.Decisions;
            switch (def.BattleExec)
            {
                case BattleExecKinds.Hold:
                    var slot = u.Slot ?? Fallback(battle, u);
                    if (slot.HasValue) GoTo(battle, u, slot.Value);
                    u.Target = BattleSenses.NearestEnemy(battle, u.Position, u.Profile.Weapon.Range)?.Key;
                    break;
                case BattleExecKinds.Engage:
                    if (target == null || target.Down) { u.Interrupt = true; u.Target = null; break; }
                    Chase(battle, u, target);
                    break;
                case BattleExecKinds.Rescue:
                    if (target == null) { u.Interrupt = true; break; }
                    GoTo(battle, u, target.Tile);
                    u.Target = BattleSenses.NearestEnemy(battle, target.Position, d.RescueReach)?.Key;
                    break;
                case BattleExecKinds.Approach:
                    if (target == null) { u.Interrupt = true; break; }
                    GoTo(battle, u, target.Tile);
                    u.Target = null;
                    break;
                case BattleExecKinds.Retreat:
                    var back = Fallback(battle, u) ?? KeepTile(battle);
                    if (back.HasValue) GoTo(battle, u, back.Value);
                    u.Target = null;
                    break;
                case BattleExecKinds.Flee:
                    var keep = KeepTile(battle);
                    if (keep.HasValue) GoTo(battle, u, keep.Value);
                    u.Target = null;
                    break;
                case BattleExecKinds.Charge:
                    var foe = BattleSenses.NearZone(battle, u).FirstOrDefault() ?? BattleSenses.NearestEnemy(battle, u.Position, float.MaxValue);
                    if (foe == null) { u.Interrupt = true; break; }
                    Chase(battle, u, foe);
                    break;
                case BattleExecKinds.Freeze:
                    u.StopMoving();
                    u.Target = null;
                    break;
                case BattleExecKinds.MoveZone:
                    var to = u.Slot ?? Fallback(battle, u);
                    if (!to.HasValue || Vec2.Distance(u.Position, Vec2.Of(to.Value)) <= 0.5f)
                    {
                        u.MoveOrder = false; // 도착: 다시 구역 방어
                        u.Interrupt = true;
                        break;
                    }
                    GoTo(battle, u, to.Value);
                    u.Target = BattleSenses.NearestEnemy(battle, u.Position, u.Profile.Weapon.Range)?.Key;
                    break;
            }
        }

        /// <summary>목적지가 다르고 아직 닿지 않았으면 그리로 간다(같은 행동이면 목적지를 그대로 둔다).</summary>
        static void GoTo(BattleSim battle, BattleUnit u, Tile tile)
        {
            if (u.Destination == tile || Vec2.Distance(u.Position, Vec2.Of(tile)) <= 0.5f) return;
            battle.MoveTo(u.Key, tile);
        }

        static void Chase(BattleSim battle, BattleUnit u, BattleUnit t)
        {
            u.Target = t.Key;
            if (Vec2.Distance(u.Position, t.Position) <= u.Profile.Weapon.Range) { u.StopMoving(); return; }
            if (u.Destination != t.Tile) battle.MoveTo(u.Key, t.Tile);
        }

        static Tile? Fallback(BattleSim battle, BattleUnit u)
        {
            var zone = u.Zone == null ? null : battle.Map.Def.Zones.Find(z => z.Id == u.Zone);
            return zone?.Fallback != null ? Tile.From(zone.Fallback) : (Tile?)null;
        }

        static Tile? KeepTile(BattleSim battle) =>
            battle.Map.Def.Workplaces.TryGetValue("keep", out var k) && k.Count > 0 ? Tile.From(k[0]) : (Tile?)null;
    }

    /// <summary>전투 감각: 적·아군 세기, 위험도·부상도, 교전 대상 점수 (04 4.4·4.8 구현 규칙).</summary>
    public static class BattleSenses
    {
        public static BattleUnit NearestEnemy(BattleSim battle, Vec2 from, float range)
        {
            BattleUnit best = null;
            float bestD = float.MaxValue;
            foreach (var o in battle.Units)
            {
                if (o.Key.Side != BattleSide.Enemy || o.Down) continue;
                float dist = Vec2.Distance(from, o.Position);
                if (dist <= range && dist < bestD) { bestD = dist; best = o; }
            }
            return best;
        }

        /// <summary>무기 사거리 안 적 + 배치 구역 슬롯에서 zoneReach 안의 적 (유닛 순서).</summary>
        public static List<BattleUnit> InReach(BattleSim battle, BattleUnit u)
        {
            var zone = u.Zone == null ? null : battle.Map.Def.Zones.Find(z => z.Id == u.Zone);
            var list = new List<BattleUnit>();
            foreach (var o in battle.Units)
            {
                if (o.Key.Side != BattleSide.Enemy || o.Down) continue;
                if (Vec2.Distance(u.Position, o.Position) <= u.Profile.Weapon.Range || NearZone(battle, zone, o.Position)) list.Add(o);
            }
            return list;
        }

        /// <summary>배치 구역 밖에서 사거리 + nearZoneExtra 안의 적 (가까운 순).</summary>
        public static List<BattleUnit> NearZone(BattleSim battle, BattleUnit u)
        {
            var zone = u.Zone == null ? null : battle.Map.Def.Zones.Find(z => z.Id == u.Zone);
            float reach = u.Profile.Weapon.Range + battle.Balance.Decisions.NearZoneExtra;
            return battle.Units
                .Where(o => o.Key.Side == BattleSide.Enemy && !o.Down && !NearZone(battle, zone, o.Position)
                            && Vec2.Distance(u.Position, o.Position) <= reach && Vec2.Distance(u.Position, o.Position) > u.Profile.Weapon.Range)
                .OrderBy(o => Vec2.Distance(u.Position, o.Position)).ThenBy(o => o.Key)
                .ToList();
        }

        static bool NearZone(BattleSim battle, ZoneDef zone, Vec2 at)
        {
            if (zone == null) return false;
            foreach (var s in zone.Slots)
                if (Vec2.Distance(at, new Vec2(s[0], s[1])) <= battle.Balance.Decisions.ZoneReach) return true;
            return false;
        }

        public static bool Injured(BattleSim battle, BattleUnit a) => a.Down || a.HpRatio <= battle.Balance.Fear.InjuredHpRatio;

        /// <summary>target.danger: 빈사 1, 체력 30% 미만 0.7, 1.5타일 안 적 2명 이상 0.6, 그 외 0.</summary>
        public static float Danger(BattleSim battle, BattleUnit a)
        {
            if (a.Down) return 1f;
            if (a.HpRatio < 0.3f) return 0.7f;
            int around = 0;
            foreach (var o in battle.Units)
                if (o.Key.Side == BattleSide.Enemy && !o.Down && Vec2.Distance(a.Position, o.Position) <= battle.Balance.Decisions.SurroundRange) around++;
            return around >= 2 ? 0.6f : 0f;
        }

        /// <summary>target.injury: 빈사 1, 체력 30% 미만 0.8, 70% 이하 0.4, 그 외 0.</summary>
        public static float Injury(BattleSim battle, BattleUnit a)
        {
            if (a.Down) return 1f;
            if (a.HpRatio < 0.3f) return 0.8f;
            return a.HpRatio <= battle.Balance.Fear.InjuredHpRatio ? 0.4f : 0f;
        }

        public static float ZoneThreat(BattleSim battle, BattleUnit u)
        {
            var zone = u.Zone == null ? null : battle.Map.Def.Zones.Find(z => z.Id == u.Zone);
            if (zone == null) return 0f;
            int n = battle.Units.Count(o => o.Key.Side == BattleSide.Enemy && !o.Down && NearZone(battle, zone, o.Position));
            return Math.Clamp(n / battle.Balance.Decisions.ZoneThreatMax, 0f, 1f);
        }

        /// <summary>교전 대상 선택 (04 4.8): 후보는 InReach. 점수 동률이면 유닛 순서.</summary>
        public static (BattleUnit enemy, float score) EngageTarget(BattleSim battle, BattleUnit u)
        {
            var d = battle.Balance.Decisions;
            BattleUnit best = null;
            float bestScore = float.MinValue;
            foreach (var e in InReach(battle, u))
            {
                float dist = Vec2.Distance(u.Position, e.Position);
                float closeness = Math.Clamp(1f - dist / d.DistanceMax, 0f, 1f);
                float power = Math.Min(1f, e.Profile.Weapon.Damage / e.Profile.Weapon.Interval / d.ThreatPowerMax);
                bool attackingAlly = e.Target.HasValue && e.Target.Value.Side == BattleSide.Resident;
                float threat = Math.Min(1f, power * closeness + (attackingAlly ? 0.3f : 0f));
                float friend = 0f;
                if (attackingAlly && battle.World != null && u.Character != null)
                {
                    var victim = battle.Unit(e.Target.Value)?.Character;
                    var r = victim == null ? null : battle.World.Relations.Get(u.Character.Id, victim.Id);
                    if (r != null) friend = r.Affinity.Value / 100f;
                }
                float score = threat * 0.4f + closeness * 0.3f + (1f - e.HpRatio) * 0.15f + friend * 0.15f;
                if (battle.Squad(u.Zone)?.TargetEnemy == e.Key) score += battle.Balance.Orders.TargetBonus; // TargetEnemy (06 6.6)
                if (score > bestScore) { bestScore = score; best = e; }
            }
            return (best, Math.Clamp(bestScore, 0f, 1f));
        }
    }

    /// <summary>전투 입력 (04 4.4 구현 규칙).</summary>
    public sealed class BattleInputs : IInputSource
    {
        readonly BattleSim _battle;
        readonly BattleUnit _u;
        readonly BattleUnit _target;
        readonly float _targetScore;

        public BattleInputs(BattleSim battle, BattleUnit u, BattleUnit target, float targetScore)
        {
            _battle = battle;
            _u = u;
            _target = target;
            _targetScore = targetScore;
        }

        public float Get(ConsiderationDef cons)
        {
            switch (cons.Input)
            {
                case "self.fear": return Math.Clamp(_u.Fear / 100f, 0f, 1f);
                case "self.hpRatio": return Math.Clamp(_u.HpRatio, 0f, 1f);
                case "zone.threat": return BattleSenses.ZoneThreat(_battle, _u);
                case "battle.momentum": return _battle.Momentum();
                case "target.score": return _targetScore;
                case "target.danger": return _target == null ? 0f : BattleSenses.Danger(_battle, _target);
                case "target.injury": return _target == null ? 0f : BattleSenses.Injury(_battle, _target);
                case "distance":
                    if (_target == null) return 0f;
                    return Math.Clamp(1f - Vec2.Distance(_u.Position, _target.Position) / _battle.Balance.Decisions.DistanceMax, 0f, 1f);
                default:
                    throw new NotSupportedException($"전투 입력 '{cons.Input}'은 아직 제공하지 않습니다");
            }
        }
    }

    /// <summary>전투 행동 gate의 세계 (04 4.7 구현 규칙). ally는 대상 아군 후보(없으면 null).</summary>
    public sealed class BattleGateContext : IDslContext
    {
        readonly BattleSim _battle;
        readonly BattleUnit _u;
        readonly BattleUnit _ally;

        public BattleGateContext(BattleSim battle, BattleUnit u, BattleUnit ally)
        {
            _battle = battle;
            _u = u;
            _ally = ally;
        }

        public DslValue Resolve(IReadOnlyList<string> path, List<SourceRef> sources)
        {
            switch (path[0])
            {
                case "phase": return DslValue.Of("Battle");
                case "self": return Self(path);
                case "ally":
                    if (path.Count < 2) break;
                    if (path[1] == "inSight")
                        return DslValue.Of(_ally != null && Vec2.Distance(_u.Position, _ally.Position) <= _battle.Balance.Decisions.SightRange);
                    if (path[1] == "danger") return DslValue.Of(_ally == null ? 0 : BattleSenses.Danger(_battle, _ally));
                    break;
            }
            throw new NotSupportedException($"전투 gate에는 '{string.Join(".", path)}'가 없습니다");
        }

        DslValue Self(IReadOnlyList<string> path)
        {
            if (path.Count == 1) return DslValue.OfEntity(_u.Character?.Id.Value ?? 0);
            var c = _u.Character;
            switch (path[1])
            {
                case "zone": return DslValue.Of(_u.Zone ?? "");
                case "fear": return DslValue.Of(_u.Fear);
                case "skill": return DslValue.Of(_u.Profile.Skill(path[2]));
                case "abilityReady": return DslValue.Of(false);
                case "moveOrder": return DslValue.Of(_u.MoveOrder);
                case "stress": return DslValue.Of(c?.Stress ?? 0);
                case "loyalty": return DslValue.Of(c?.Loyalty ?? 0);
                case "need": return DslValue.Of(c?.Need(path[2]) ?? 0);
                case "job": return DslValue.Of(c?.JobId ?? "none");
                default: throw new NotSupportedException($"전투 gate에는 'self.{path[1]}'가 없습니다");
            }
        }

        public DslValue Call(string name, IReadOnlyList<DslValue> args, string member, List<SourceRef> sources)
        {
            if (name != "count") throw new NotSupportedException($"전투 gate에는 함수 '{name}'가 없습니다");
            switch (args[0].Text)
            {
                case "enemiesInReach": return DslValue.Of(BattleSenses.InReach(_battle, _u).Count);
                case "enemiesNearZone": return DslValue.Of(BattleSenses.NearZone(_battle, _u).Count);
                case "injuredAllies":
                    return DslValue.Of(_battle.Units.Count(o => o != _u && o.Key.Side == BattleSide.Resident && BattleSenses.Injured(_battle, o)));
                default: return DslValue.Of(0);
            }
        }
    }
}
