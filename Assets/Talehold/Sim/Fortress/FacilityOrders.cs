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
        public Tile? Anchor { get; }
        public OrderBuildCommand(string facility, Tile? anchor = null) { Facility = facility; Anchor = anchor; }
    }

    public sealed class OrderMoveFacilityCommand : Command
    {
        public string Facility { get; }
        public Tile Anchor { get; }
        public OrderMoveFacilityCommand(string facility, Tile anchor) { Facility = facility; Anchor = anchor; }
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
            world.Commands.Register<OrderBuildCommand>((w, cmd) => Order(w, data, cmd.Facility, true, cmd, cmd.Anchor));
            world.Commands.Register<OrderUpgradeCommand>((w, cmd) => Order(w, data, cmd.Facility, false, cmd));
            world.Commands.Register<OrderMoveFacilityCommand>((w, cmd) => Move(w, data, cmd));
        }

        /// <summary>명령을 받을 수 있는지: 거절 키, 받을 수 있으면 null. 화면이 미리 볼 때도 쓴다.</summary>
        public static string Check(World w, string facilityId, bool build, Tile? anchor = null)
        {
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            var facilities = w.Map?.Facilities;
            var entry = facilities?.Find(facilityId);
            if (entry == null) return "err.unknown_facility";
            if (!entry.Unlocked) return "err.facility_locked"; // 23.5: 열린 뒤에만
            if (entry.Def.Fixed) anchor = null; // 고정 자리 시설은 견본 자리 (16.6 자리 고르기)
            if (build && entry.Level > 0) return "err.facility_built";
            if (!build && entry.Level == 0) return "err.facility_missing";
            var level = entry.Def.Level(entry.Level + 1);
            if (level == null) return "err.max_level";
            if (entry.Def.Growth == FacilityGrowths.Demand) return "err.demand_only";
            if (facilities.Pending(facilityId) != null) return "err.under_construction";
            if (anchor.HasValue && (!build || !AnchorFits(w.Map, ConstructionSite.ShapeRect(entry.Def, entry.Level + 1), anchor.Value)))
                return ConstructionSite.PlacementError;
            foreach (var r in level.Requires)
            {
                int colon = r.IndexOf(':');
                var other = facilities.Find(colon < 0 ? r : r.Substring(0, colon));
                int need = colon < 0 ? 1 : int.Parse(r.Substring(colon + 1), System.Globalization.CultureInfo.InvariantCulture);
                if (other == null || other.Level < need) return "err.requires";
            }
            if (anchor.HasValue && ConstructionSite.Obstructed(w.Map, entry, entry.Level + 1, anchor))
                return ConstructionSite.PlacementError;
            if (anchor.HasValue) // 짓는 땅·다른 시설의 다 키운 모양·길 이어짐 (16.6 자리 고르기, 23.10 단계 4)
            {
                string placement = ConstructionSite.CheckPlacement(w.Map, entry, entry.Level + 1,
                    ConstructionSite.OffsetFor(ConstructionSite.ShapeRect(entry.Def, entry.Level + 1), anchor.Value));
                if (placement != null) return placement;
            }
            var eco = w.Economy;
            if (level.Cost.Silver > 0 && (eco == null || eco.Treasury.Balance < level.Cost.Silver)) return "err.no_silver";
            if (level.Cost.Material > 0 && (eco == null || eco.Stockpile.Material < level.Cost.Material)) return "err.no_material";
            if (!anchor.HasValue && ConstructionSite.Obstructed(w.Map, entry, entry.Level + 1))
                return ConstructionSite.PlacementError;
            return null;
        }

        static bool AnchorFits(FortressMap map, BuildingDef building, Tile anchor) =>
            building?.Valid == true && AnchorFits(map, building.Rect, anchor);

        static bool AnchorFits(FortressMap map, int[] shape, Tile anchor) =>
            shape != null && shape.Length == 4 && map.Grid.InBounds(anchor) &&
            anchor.X <= map.Grid.Width - shape[2] && anchor.Y <= map.Grid.Height - shape[3];

        /// <summary>옮기기 비용 (16.6 자리 고르기, Q49): 그 시설 Lv1 비용의 절반(내림).</summary>
        public static (int silver, int material) MoveCost(FacilityDef def)
        {
            var c = def.Level(1)?.Cost;
            return c == null ? (0, 0) : (c.Silver / 2, c.Material / 2);
        }

        public static string CheckMove(World w, string facilityId, Tile anchor)
        {
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            var map = w.Map;
            var entry = map?.Facilities.Find(facilityId);
            if (entry == null) return "err.unknown_facility";
            if (entry.Def.Fixed || !ConstructionSite.CanRelocate(map, entry)) return "err.facility_fixed";
            if (map.Facilities.Pending(facilityId) != null) return "err.under_construction";
            var template = ConstructionSite.ShapeRect(entry.Def, entry.Level); // 건물이 없으면 부지 견본
            if (AnchorFits(map, template, anchor) && ConstructionSite.OffsetFor(template, anchor) == entry.Offset)
                return "err.same_location";
            if (!AnchorFits(map, template, anchor) || ConstructionSite.Obstructed(map, entry, entry.Level, anchor))
                return ConstructionSite.PlacementError;
            string placement = ConstructionSite.CheckPlacement(map, entry, entry.Level, ConstructionSite.OffsetFor(template, anchor));
            if (placement != null) return placement;
            var (silver, material) = MoveCost(entry.Def);
            var eco = w.Economy;
            if (silver > 0 && (eco == null || eco.Treasury.Balance < silver)) return "err.no_silver";
            if (material > 0 && (eco == null || eco.Stockpile.Material < material)) return "err.no_material";
            return null;
        }

        static CommandResult Move(World world, GameData data, OrderMoveFacilityCommand cmd)
        {
            var error = CheckMove(world, cmd.Facility, cmd.Anchor);
            if (error != null) return CommandResult.Reject(error);
            var facilities = world.Map.Facilities;
            var entry = facilities.Find(cmd.Facility);
            var template = ConstructionSite.ShapeRect(entry.Def, entry.Level);
            var origin = MapComposer.ShiftRect(template, entry.Offset);
            var offset = ConstructionSite.OffsetFor(template, cmd.Anchor);
            var fact = world.Log.Record(world.Clock.Tick, LogType.Economy, "FacilityMoveOrdered", 2, null,
                new[] { new CauseCandidate(world.CommandFact(cmd), CauseKind.Command, 1f) },
                textKey: "log.facility.MoveOrdered", textArgs: new[] { PlaceName(data, cmd.Facility) });
            var (silver, material) = MoveCost(entry.Def);
            var eco = world.Economy;
            if (silver > 0 && eco.Burn(eco.Treasury, silver)) eco.Treasury.Ledger.Add(fact.Id, -silver, world.Clock.Tick); // 바깥으로 나간 은화 (13.3)
            if (material > 0) eco.Stockpile.Material -= material;
            ClearSite(world, data, entry.Def, entry.Level, offset, fact.Id); // 새 자리의 나무·바위
            int minutes = world.Options.TestWorkTicks > 0 ? world.Options.TestWorkTicks :
                Math.Max(1, (origin[2] * origin[3] + 3) / 4) * SimClock.MinutesPerHour;
            facilities.Enqueue(entry.Def, entry.Level, minutes, fact.Id, offset, origin);
            FacilityChange.Apply(world, data);
            return CommandResult.Ok();
        }

        static CommandResult Order(World w, GameData data, string facilityId, bool build, Command cmd, Tile? anchor = null)
        {
            string error = Check(w, facilityId, build, anchor);
            if (error != null) return CommandResult.Reject(error);
            if (w.Map.Facilities.Find(facilityId).Def.Fixed) anchor = null;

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

            int minutes = w.Options.TestWorkTicks > 0 ? w.Options.TestWorkTicks : cost.Work * SimClock.MinutesPerHour;
            var offset = anchor.HasValue ? ConstructionSite.OffsetFor(ConstructionSite.ShapeRect(entry.Def, target), anchor.Value) : (Tile?)null;
            ClearSite(w, data, entry.Def, target, offset ?? entry.Offset, fact.Id); // 짓는 자리의 나무·바위는 베어 자재로 (16.6 자리 고르기)
            facilities.Enqueue(entry.Def, target, minutes, fact.Id, offset);
            // 자재는 창고에서 사람이 현장으로 나른다 (20.4 3단계). 창고 칸이 없으면 예전처럼 곧장 진행.
            if (cost.Material > 0 && Economy.HaulSystem.StoreOf(w).HasValue) facilities.Queue[facilities.Queue.Count - 1].MaterialNeeded = cost.Material;
            FacilityChange.Apply(w, data); // 공사 칸을 막고 건설 직무 주민을 현장으로 (단계 9b)
            return CommandResult.Ok();
        }

        /// <summary>
        /// 짓는 자리 (16.6 자리 고르기, 2026-12-01): 목표 레벨 건물 사각형(건물이 없으면 부지 견본)을 offset만큼 옮긴 칸의 나무·바위를
        /// 베어 창고 자재로 넣는다. 칸마다 SceneryCleared 사실(원인 = 주문 사실). 칸 순서는 y·x.
        /// </summary>
        internal static void ClearSite(World w, GameData data, FacilityDef def, int targetLevel, Tile offset, EntryId cause)
        {
            var building = def.Level(targetLevel)?.Building;
            var rect = building != null && building.Valid ? building.Rect : def.Plot;
            if (rect == null || rect.Length != 4) return;
            var shifted = MapComposer.ShiftRect(rect, offset);
            var ring = new[] { shifted[0] - 1, shifted[1] - 1, shifted[2] + 2, shifted[3] + 2 }; // 둘레 한 칸(문 앞)까지: 나중에 지은 건물의 문을 나무가 막지 않게
            foreach (var t in ConstructionSite.Tiles(ring))
            {
                string kind = w.Map.ResourceAt(t);
                if (kind == null) continue;
                int amount = data.Economy.ClearingMaterial(kind);
                w.Map.ClearResource(t);
                if (w.Economy != null) w.Economy.Stockpile.Material += amount;
                w.Log.Record(w.Clock.Tick, LogType.Economy, "SceneryCleared", 2, null,
                    cause.IsValid ? new[] { new CauseCandidate(cause, CauseKind.Trigger, 1f) } : null,
                    textKey: "log.scenery." + kind, textArgs: new[] { amount.ToString() });
                w.Raise(new SceneryCleared(t));
            }
        }

        /// <summary>
        /// 시험용 시작 시설 (RunOptions.PrebuiltFacilities): 맵은 NewRun이 이미 그 레벨로 합쳤다. 레벨만 맞추고,
        /// 23장 이전처럼 모든 시설을 지을 수 있게 연다. 사실 없음.
        /// </summary>
        internal static void Prebuild(World w, IEnumerable<string> ids)
        {
            foreach (var all in w.Map.Facilities.All) all.Unlocked = true;
            foreach (var id in ids)
            {
                var e = w.Map.Facilities.Find(id);
                if (e == null || e.Level > 0) continue;
                w.Map.Facilities.SetLevel(e, 1);
                e.Unlocked = true;
            }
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

        public FacilityConstructionSystem(GameData data)
        {
            _data = data;
        }

        /// <summary>현재 현장에서 한 게임 분에 쌓을 수 있는 작업량. 자재 상한은 별도로 적용한다.</summary>
        public static (int Workers, float Rate) WorkRate(World world, GameData data, FacilityLevels.Construction site)
        {
            var facilities = world.Map?.Facilities;
            if (facilities == null || facilities.Queue.Count == 0 || facilities.Queue[0] != site)
                return (0, 0f);

            int workers = 0;
            var entry = facilities.Find(site.Def.Id);
            foreach (var c in world.Characters.Present())
                if (c.Status == CharacterStatus.Active && c.Activity == Activity.Working && c.JobId != null &&
                    data.Job(c.JobId)?.Builds == true && ConstructionSite.AtSite(site, c.Position, entry))
                    workers++;

            if (world.Run.Phase != RunPhase.Life) return (workers, 0f);
            if (world.Options.TestWorkTicks > 0) return (workers, 1f);
            return (workers, workers * facilities.EffectProduct(FacilityEffects.BuildSpeed));
        }

        public void Tick(World world)
        {
            if (world.Run.Phase != RunPhase.Life || world.Map == null) return;
            var facilities = world.Map.Facilities;
            if (facilities.Queue.Count == 0) return;

            var site = facilities.Queue[0];
            if (world.Options.TestWorkTicks > 0)
            {
                site.WorkMinutes++;
                if (site.WorkMinutes >= site.RequiredMinutes) Complete(world, site);
                return;
            }

            var (_, rate) = WorkRate(world, _data, site);
            if (rate <= 0f) return;
            // 받은 자재 비율만큼만 쌓인다 (20.4 3단계)
            site.WorkMinutes = Math.Min(site.WorkCap, site.WorkMinutes + rate);
            if (site.WorkMinutes < site.RequiredMinutes) return;

            Complete(world, site);
        }

        void Complete(World world, FacilityLevels.Construction site)
        {
            world.Map.Facilities.Finish(site);
            FacilityChange.Apply(world, _data);
            var fact = world.Log.Record(world.Clock.Tick, LogType.Economy, site.IsMove ? "FacilityMoved" : "FacilityBuilt", 3, null,
                new[] { new CauseCandidate(site.OrderFact, CauseKind.Trigger, 1f) },
                textKey: site.IsMove ? "log.facility.Moved" : "log.facility.Built",
                textArgs: new[] { FacilityOrders.PlaceName(_data, site.Def.Id), site.TargetLevel.ToString() });
            var entry = world.Map.Facilities.Find(site.Def.Id);
            if (entry != null) entry.LastChangeFact = fact.Id; // 함께 먹는 자리의 원인 (05 5.4)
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
