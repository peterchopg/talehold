using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Combat
{
    /// <summary>분대: 같은 배치 구역의 주민 (06 6.6 구현 규칙).</summary>
    public sealed class Squad
    {
        public string Zone { get; }
        public string Engagement { get; internal set; }
        /// <summary>지정한 분대장. 없으면 지휘 기술 최고(Leader()).</summary>
        public UnitKey? AssignedLeader { get; internal set; }
        /// <summary>TargetEnemy로 지정한 적.</summary>
        public UnitKey? TargetEnemy { get; internal set; }

        internal Squad(string zone, string engagement)
        {
            Zone = zone;
            Engagement = engagement;
        }
    }

    /// <summary>전투 Command (07 7.11). BattleSim.Enqueue로 넣으면 다음 스텝 Commands 단계에서 적용된다.</summary>
    public abstract class BattleCommand
    {
        public int Sequence { get; internal set; }
        public virtual string Kind => GetType().Name.EndsWith("Command", StringComparison.Ordinal)
            ? GetType().Name.Substring(0, GetType().Name.Length - "Command".Length) : GetType().Name;
    }

    public sealed class SetEngagementCommand : BattleCommand
    {
        public readonly string Zone;
        public readonly string Engagement;
        public SetEngagementCommand(string zone, string engagement) { Zone = zone; Engagement = engagement; }
    }

    public sealed class TargetEnemyCommand : BattleCommand
    {
        public readonly string Zone;
        public readonly UnitKey Enemy;
        public TargetEnemyCommand(string zone, UnitKey enemy) { Zone = zone; Enemy = enemy; }
    }

    public sealed class MoveSquadCommand : BattleCommand
    {
        public readonly string Zone;
        public readonly string ToZone;
        public MoveSquadCommand(string zone, string toZone) { Zone = zone; ToZone = toZone; }
    }

    public sealed class EmergencyOrderCommand : BattleCommand
    {
        public readonly CharacterId Resident;
        public readonly string Order;
        public readonly CharacterId? Target;
        public EmergencyOrderCommand(CharacterId resident, string order, CharacterId? target = null) { Resident = resident; Order = order; Target = target; }
    }

    public readonly struct BattleCommandResult
    {
        public readonly BattleCommand Command;
        public readonly bool Accepted;
        public readonly string ErrorKey;

        public BattleCommandResult(BattleCommand command, bool accepted, string errorKey)
        {
            Command = command;
            Accepted = accepted;
            ErrorKey = errorKey;
        }
    }

    /// <summary>Commands 단계: 대기 중인 전투 Command를 넣은 순서대로 검증·적용한다.</summary>
    public sealed class BattleCommands : IBattleSystem
    {
        public void Step(BattleSim battle)
        {
            battle.CommandResults.Clear();
            var pending = battle.TakePendingCommands();
            foreach (var cmd in pending)
            {
                string error = Apply(battle, cmd, out var actors);
                battle.CommandResults.Add(new BattleCommandResult(cmd, error == null, error));
                if (error == null) RecordFact(battle, cmd, actors);
            }
        }

        static string Apply(BattleSim battle, BattleCommand cmd, out List<BattleUnit> actors)
        {
            actors = new List<BattleUnit>();
            if (battle.Over) return "err.wrong_phase";
            var orders = battle.Balance.Orders;
            switch (cmd)
            {
                case SetEngagementCommand c:
                {
                    var squad = battle.Squad(c.Zone);
                    if (squad == null) return "err.no_squad";
                    if (orders.Engagement(c.Engagement) == null) return "err.unknown_order";
                    squad.Engagement = c.Engagement;
                    actors.AddRange(battle.Members(c.Zone));
                    break;
                }
                case TargetEnemyCommand c:
                {
                    var squad = battle.Squad(c.Zone);
                    if (squad == null) return "err.no_squad";
                    var enemy = battle.Unit(c.Enemy);
                    if (enemy == null || enemy.Down || enemy.Key.Side != BattleSide.Enemy) return "err.no_target";
                    squad.TargetEnemy = c.Enemy;
                    actors.AddRange(battle.Members(c.Zone));
                    break;
                }
                case MoveSquadCommand c:
                {
                    if (battle.Squad(c.Zone) == null) return "err.no_squad";
                    if (battle.Map.Def.Zones.Find(z => z.Id == c.ToZone) == null || c.ToZone == c.Zone) return "err.unreachable";
                    var members = battle.Members(c.Zone).ToList();
                    battle.MoveSquad(c.Zone, c.ToZone, members);
                    actors.AddRange(members);
                    break;
                }
                case EmergencyOrderCommand c:
                {
                    var u = battle.Unit(UnitKey.Resident(c.Resident));
                    if (u == null || u.Down) return "err.no_character";
                    var set = orders.Emergency(c.Order);
                    if (set == null) return "err.unknown_order";
                    BattleUnit target = null;
                    if (set.NeedsTarget)
                    {
                        target = c.Target.HasValue ? battle.Unit(UnitKey.Resident(c.Target.Value)) : null;
                        if (target == null) return "err.no_target";
                    }
                    if (battle.CommandPoints <= 0) return "err.no_command_points";
                    battle.CommandPoints--;
                    u.Emergency = set.Id;
                    u.EmergencyTarget = target?.Key;
                    u.EmergencyUntil = battle.StepCount + battle.StepsFor(orders.EmergencySeconds);
                    actors.Add(u);
                    break;
                }
                default:
                    return "err.unknown_command";
            }
            foreach (var a in actors) a.Interrupt = true; // 새 명령 (04 4.2)
            return null;
        }

        /// <summary>런에 붙은 전투면 명령 사실 (12 경로 A).</summary>
        static void RecordFact(BattleSim battle, BattleCommand cmd, List<BattleUnit> actors)
        {
            var world = battle.World;
            if (world == null) return;
            var ids = actors.Where(a => a.Character != null).Select(a => a.Character.Id).ToArray();
            string arg = cmd is EmergencyOrderCommand && actors.Count > 0 ? actors[0].Character?.Name : null;
            var fact = world.Log.Record(world.Clock.Tick, LogType.Command, cmd.Kind, 3, ids, null, LogFlags.PlayerDecision,
                "log.command." + cmd.Kind, arg == null ? Array.Empty<string>() : new[] { arg });
            foreach (var a in actors) a.LastOrderFact = fact.Id;
        }
    }

    /// <summary>명령 압력·준수 집합 (04 4.9 구현 규칙).</summary>
    public static class BattleOrderRules
    {
        /// <summary>지금 이 주민에게 걸린 명령: 긴급 → 구역 이동 → 구역 방어(방침). 배치되지 않았으면 null.</summary>
        public static (OrderSetDef set, bool emergency) Current(BattleSim battle, BattleUnit u)
        {
            var orders = battle.Balance.Orders;
            if (u.Emergency != null && battle.StepCount < u.EmergencyUntil) return (orders.Emergency(u.Emergency), true);
            if (u.Zone == null) return (null, false);
            if (u.MoveOrder) return (new OrderSetDef { Id = "move", Compliant = orders.MoveCompliant }, false);
            var squad = battle.Squad(u.Zone);
            return (orders.Engagement(squad?.Engagement ?? orders.DefaultEngagement), false);
        }

        public static bool Complies(BattleSim battle, BattleUnit u, OrderSetDef set, bool emergency, ActionDef def, UnitKey? target)
        {
            if (set == null || def.BattleExec == null || !set.Compliant.Contains(def.BattleExec)) return false;
            if (def.Target != "ally") return true;
            if (emergency && set.NeedsTarget) return target == u.EmergencyTarget;
            var ally = target.HasValue ? battle.Unit(target.Value) : null;
            return ally != null && ally.Zone == u.Zone; // 구역 방어: 같은 구역 아군만
        }

        /// <summary>OrderPressure = Strength × Obedience.</summary>
        public static float Pressure(BattleSim battle, BattleUnit u, bool emergency)
        {
            var o = battle.Balance.Orders;
            var c = u.Character;
            float strength = emergency ? o.EmergencyStrength : o.GeneralStrength;
            var squad = u.Zone == null ? null : battle.Squad(u.Zone);
            var leader = squad == null ? null : battle.Leader(u.Zone);
            if (leader != null && leader != u)
                strength += Math.Min(o.LeaderMax, leader.Profile.Skill("command") * o.LeaderPerCommand);

            float traitFactor = 1f;
            foreach (var t in c.Traits) traitFactor *= battle.Data.Traits.Find(x => x.Id == t)?.OrderObedience ?? 1f;
            float state = Math.Max(o.StateFactorMin, 1f - o.StateFactorPer * Math.Max(u.Fear, c.Stress) / 100f);
            float obedience = (o.ObedienceBase + o.ObedienceLoyalty * c.Loyalty / 100f)
                              * traitFactor
                              * (1f + o.OrderValuePer * c.ValueOf("order"))
                              * state;
            return strength * obedience;
        }

        /// <summary>방침 점수 효과 (6.5): 그 행동의 scoreBonus.</summary>
        public static float EngagementBonus(BattleSim battle, BattleUnit u, ActionDef def)
        {
            if (u.Zone == null) return 0f;
            var o = battle.Balance.Orders;
            var set = o.Engagement(battle.Squad(u.Zone)?.Engagement ?? o.DefaultEngagement);
            return set != null && set.ScoreBonus.TryGetValue(def.Id, out var v) ? v : 0f;
        }

        public static List<ScoreFactor> Extras(BattleSim battle, BattleUnit u, ActionDef def, UnitKey? target, List<ScoreFactor> extras)
        {
            var list = extras == null ? new List<ScoreFactor>() : new List<ScoreFactor>(extras);
            var (set, emergency) = Current(battle, u);
            if (Complies(battle, u, set, emergency, def, target))
            {
                float p = Pressure(battle, u, emergency);
                if (p != 0f) list.Add(new ScoreFactor(FactorKind.Order, "ai.order", p, set.Id,
                    u.LastOrderFact.IsValid ? new SourceRef(SourceType.Command, u.Character.Id.Value, u.LastOrderFact.Value) : SourceRef.None));
            }
            float bonus = EngagementBonus(battle, u, def);
            if (bonus != 0f) list.Add(new ScoreFactor(FactorKind.Order, "ai.engagement", bonus, def.Id));
            return list;
        }
    }
}
