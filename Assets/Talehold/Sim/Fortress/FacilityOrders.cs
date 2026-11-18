using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Fortress
{
    /// <summary>빈 부지에 시설을 짓는다: 레벨 0 → 1 (16.6 구현 규칙 단계 5).</summary>
    public sealed class OrderBuildCommand : Command
    {
        public string Facility { get; }
        public OrderBuildCommand(string facility) => Facility = facility;
    }

    /// <summary>시설을 한 단계 강화한다 (16.6 구현 규칙 단계 5).</summary>
    public sealed class OrderUpgradeCommand : Command
    {
        public string Facility { get; }
        public OrderUpgradeCommand(string facility) => Facility = facility;
    }

    /// <summary>시설 건설·강화 명령: 검사, 선불, 공사 줄 (16.6).</summary>
    public static class FacilityOrders
    {
        public static void RegisterCommands(World world, GameData data)
        {
            world.Commands.Register<OrderBuildCommand>((w, cmd) => Order(w, data, cmd.Facility, true, cmd));
            world.Commands.Register<OrderUpgradeCommand>((w, cmd) => Order(w, data, cmd.Facility, false, cmd));
        }

        /// <summary>명령을 받을 수 있는지: 거절 키, 받을 수 있으면 null. 화면이 미리 볼 때도 쓴다.</summary>
        public static string Check(World w, string facilityId, bool build)
        {
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            var facilities = w.Map?.Facilities;
            var entry = facilities?.Find(facilityId);
            if (entry == null) return "err.unknown_facility";
            if (build && entry.Level > 0) return "err.facility_built";
            if (!build && entry.Level == 0) return "err.facility_missing";
            var level = entry.Def.Level(entry.Level + 1);
            if (level == null) return "err.max_level";
            if (entry.Def.Growth == FacilityGrowths.Demand) return "err.demand_only";
            if (facilities.Pending(facilityId) != null) return "err.under_construction";
            foreach (var r in level.Requires)
            {
                int colon = r.IndexOf(':');
                var other = facilities.Find(colon < 0 ? r : r.Substring(0, colon));
                int need = colon < 0 ? 1 : int.Parse(r.Substring(colon + 1), System.Globalization.CultureInfo.InvariantCulture);
                if (other == null || other.Level < need) return "err.requires";
            }
            var eco = w.Economy;
            if (level.Cost.Silver > 0 && (eco == null || eco.Treasury.Balance < level.Cost.Silver)) return "err.no_silver";
            if (level.Cost.Material > 0 && (eco == null || eco.Stockpile.Material < level.Cost.Material)) return "err.no_material";
            if (ConstructionSite.Obstructed(w.Map, entry, entry.Level + 1)) return ConstructionSite.PlacementError;
            return null;
        }

        static CommandResult Order(World w, GameData data, string facilityId, bool build, Command cmd)
        {
            string error = Check(w, facilityId, build);
            if (error != null) return CommandResult.Reject(error);

            var facilities = w.Map.Facilities;
            var entry = facilities.Find(facilityId);
            int target = entry.Level + 1;
            var cost = entry.Def.Level(target).Cost;
            long now = w.Clock.Tick;
            var fact = w.Log.Record(now, LogType.Economy, "FacilityOrdered", 2, null,
                new[] { new CauseCandidate(w.CommandFact(cmd), CauseKind.Command, 1f) },
                textKey: "log.facility.Ordered", textArgs: new[] { PlaceName(data, facilityId), target.ToString() });

            var eco = w.Economy;
            if (cost.Silver > 0 && eco.Burn(eco.Treasury, cost.Silver)) eco.Treasury.Ledger.Add(fact.Id, -cost.Silver, now); // 바깥(일꾼·상인)으로 나간 은화 (13.3)
            if (cost.Material > 0) eco.Stockpile.Material -= cost.Material;

            facilities.Enqueue(entry.Def, target, cost.Work * SimClock.MinutesPerHour, fact.Id);
            FacilityChange.Apply(w, data); // 공사 칸을 막고 건설 직무 주민을 현장으로 (단계 9b)
            return CommandResult.Ok();
        }

        public static string PlaceName(GameData data, string id)
        {
            string key = "place." + id;
            return data.Strings != null && data.Strings.Has(key) ? data.Strings.Get(key) : id;
        }
    }

    /// <summary>
    /// 틱 4단계(행동 진행) 끝: 공사 작업량을 쌓고, 다 차면 완공하고 맵을 바꾼다 (16.6·16.9 구현 규칙 단계 5).
    /// 생활 단계에서만 돈다(전투 중에는 완공하지 않는다).
    /// </summary>
    public sealed class FacilityConstructionSystem : ITickSystem
    {
        readonly GameData _data;
        readonly HashSet<string> _builderJobs = new HashSet<string>(StringComparer.Ordinal);

        public FacilityConstructionSystem(GameData data)
        {
            _data = data;
            foreach (var j in data.Jobs) if (j.Builds) _builderJobs.Add(j.Id);
        }

        public void Tick(World world)
        {
            if (world.Run.Phase != RunPhase.Life || world.Map == null) return;
            var facilities = world.Map.Facilities;
            if (facilities.Queue.Count == 0) return;

            var site = facilities.Queue[0];
            int workers = 0;
            foreach (var c in world.Characters.Present())
                if (c.Status == CharacterStatus.Active && c.Activity == Activity.Working && c.JobId != null && _builderJobs.Contains(c.JobId)
                    && ConstructionSite.AtSite(site, c.Position)) workers++; // 현장에서 일하는 사람만 (단계 9b)
            if (workers == 0) return;
            site.WorkMinutes += workers * facilities.EffectProduct(FacilityEffects.BuildSpeed); // 목공소 (16.5 단계 8b)
            if (site.WorkMinutes < site.RequiredMinutes) return;

            Complete(world, site);
        }

        void Complete(World world, FacilityLevels.Construction site)
        {
            world.Map.Facilities.Finish(site);
            FacilityChange.Apply(world, _data);
            world.Log.Record(world.Clock.Tick, LogType.Economy, "FacilityBuilt", 3, null,
                new[] { new CauseCandidate(site.OrderFact, CauseKind.Trigger, 1f) },
                textKey: "log.facility.Built", textArgs: new[] { FacilityOrders.PlaceName(_data, site.Def.Id), site.TargetLevel.ToString() });
        }
    }

    /// <summary>시설 레벨이 바뀌어 맵을 다시 합쳤다. View는 이것을 받고 맵을 다시 그린다 (16.11 단계 9a).</summary>
    public sealed class FacilitiesChanged : SimEvent { }

    /// <summary>시설 레벨이 바뀐 뒤 맵과 주민을 맞춘다 (16.9 ②~⑤). 완공과 수요 성장이 함께 쓴다.</summary>
    public static class FacilityChange
    {
        /// <summary>data가 있으면 일하는 건설 직무 주민의 행동도 끝내 공사 현장을 다시 고르게 한다 (단계 9b).</summary>
        public static void Apply(World world, GameData data = null)
        {
            var map = world.Map;
            var dropped = map.Recompose();
            world.Raise(new FacilitiesChanged());
            var occupied = new HashSet<Tile>();
            foreach (var resident in world.Characters.Present())
            {
                if (resident.Status != CharacterStatus.Active) continue;
                occupied.Add(resident.Position);
                if (resident.Move.Progress > 0f && resident.Move.NextTile is Tile reserved) occupied.Add(reserved);
            }

            // 쥔 자리가 없어졌거나, 막힌 칸에 섰거나, 경로가 막힌 칸을 지나면 행동을 끝내 다시 고르게 한다 (16.9 ⑤).
            foreach (var c in world.Characters.Present())
            {
                bool interrupt = dropped.Contains(c.Id)
                    || (data != null && c.JobId != null && data.Job(c.JobId)?.Builds == true
                        && c.Action != null && !c.Action.Completed && c.Action.Def.Exec?.Place == ExecPlaces.Workplace);
                if (!map.Grid.IsWalkable(c.Position))
                {
                    var to = map.NearestWalkable(c.Position, tile => !occupied.Contains(tile));
                    if (to.HasValue)
                    {
                        c.Position = to.Value;
                        occupied.Add(to.Value);
                    }
                    interrupt = true;
                }
                if (!interrupt && c.Move.Moving)
                    for (int i = c.Move.Next; i < c.Move.Path.Count; i++)
                        if (!map.Grid.IsWalkable(c.Move.Path[i])) { interrupt = true; break; }
                if (!interrupt) continue;
                if (c.Action != null && !c.Action.Completed) c.Action.Completed = true;
                c.Activity = Activity.Idle;
                c.Move.Clear();
            }
        }
    }
}
