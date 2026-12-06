using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Economy
{
    public sealed class OrderOutdoorGatherCommand : Command
    {
        public Tile Tile { get; }
        public string AreaId { get; }
        public OrderOutdoorGatherCommand(Tile tile) => Tile = tile;
        public OrderOutdoorGatherCommand(string areaId) => AreaId = areaId ?? throw new ArgumentNullException(nameof(areaId));
    }

    public readonly struct OutdoorGatherTrip
    {
        public string AreaId { get; }
        public int OutboundTiles { get; }
        public int InboundTiles { get; }
        public long Minutes { get; }
        public int Amount { get; }
        public string Item { get; }
        public long DeliveredAt { get; }

        internal OutdoorGatherTrip(string areaId, int outboundTiles, int inboundTiles, long departedAt, long deliveredAt, int amount, string item)
        {
            AreaId = areaId;
            OutboundTiles = outboundTiles;
            InboundTiles = inboundTiles;
            Minutes = deliveredAt - departedAt;
            Amount = amount;
            Item = item;
            DeliveredAt = deliveredAt;
        }
    }

    public sealed class PostTimberContractCommand : Command
    {
        public string AreaId { get; }
        public int Quantity { get; }
        public string Kind { get; }
        public int UnitPrice { get; }
        public PostTimberContractCommand(string areaId, int quantity, int unitPrice, string kind = MapScenery.TreeKind)
        { Kind = kind; AreaId = areaId; Quantity = quantity; UnitPrice = unitPrice; }
    }

    public sealed class CancelTimberContractCommand : Command { }

    public enum TimberContractStatus { Waiting, Accepted, Completed, Cancelled, Failed }

    public sealed class TimberDeliveryContract
    {
        internal readonly Account Deposit = new Account("timber_contract_escrow");
        public string AreaId { get; }
        public int Quantity { get; }
        public string Kind { get; }
        public int UnitPrice { get; }
        public int Delivered { get; internal set; }
        public CharacterId? Worker { get; internal set; }
        public EntryId Cause { get; internal set; }
        public TimberContractStatus Status { get; internal set; }
        public int Escrow => Deposit.Balance;
        public string FailureReason { get; internal set; }
        public int Remaining => Quantity - Delivered;
        public bool Active => Status == TimberContractStatus.Waiting || Status == TimberContractStatus.Accepted;
        // Cached path/price result from the most recent offer evaluation, never computed by the View.
        internal string WaitingTargetReason { get; set; }

        internal TimberDeliveryContract(string areaId, int quantity, int unitPrice, string kind = MapScenery.TreeKind)
        { Kind = kind; AreaId = areaId; Quantity = quantity; UnitPrice = unitPrice; }
    }

    public sealed class GatheringWork
    {
        public CharacterId Worker { get; internal set; }
        public Tile Resource { get; internal set; }
        public Tile Stand { get; internal set; }
        public string Kind { get; internal set; }
        public int Progress { get; internal set; }
        public int Load { get; internal set; }
        public string AreaId { get; internal set; }
        internal bool ContractTrip { get; set; }
        internal bool RoutineTrip { get; set; }
        internal bool Rallying { get; set; }
        internal bool RepeatArea { get; set; }
        /// <summary>성주의 자리에 불려 짐 없이 내려놓는 곳으로 돌아오는 중 (24.4 성 밖의 손님). 닿으면 일이 끝난다.</summary>
        internal bool Recalled { get; set; }
        internal long DepartedAt { get; set; }
        internal int OutboundTiles { get; set; }
        internal int InboundTiles { get; set; }
        public bool Returning => Load > 0;
        public bool IsWorking(Character c) => !Returning && !Rallying && c.Position == Stand && !c.Move.Moving;
        internal EntryId Cause { get; set; }
    }

    public sealed partial class OutdoorGathering : ITickSystem
    {
        readonly GameData _data;
        readonly SortedDictionary<int, GatheringWork> _active = new SortedDictionary<int, GatheringWork>();
        public IEnumerable<GatheringWork> Active => _active.Values;
        GatheringWork First => Active.FirstOrDefault(job => job.ContractTrip) ?? Active.FirstOrDefault();
        public GatheringWork WorkOf(CharacterId id) => _active.TryGetValue(id.Value, out var work) ? work : null;
        public GatheringWork WorkAt(Tile tile) => Active.FirstOrDefault(job => !job.Returning && job.Resource == tile);
        internal bool Reserved(Tile tile) => Active.Any(job => !job.Returning && !job.Recalled && (job.Resource == tile || job.Stand == tile));
        GatheringWork Begin(Character c)
        {
            var work = new GatheringWork { Worker = c.Id };
            _active.Add(c.Id.Value, work);
            return work;
        }
        readonly Dictionary<Tile, int> _leftAtStump = new Dictionary<Tile, int>();
        readonly HashSet<Tile> _treeNodes;
        readonly Dictionary<Tile, int> _fruit = new Dictionary<Tile, int>();
        public const string FruitKind = "fruit";
        readonly List<OutdoorGatherTrip> _trips = new List<OutdoorGatherTrip>();
        public CharacterId? Worker => First?.Worker ?? default;
        public Tile Resource => First?.Resource ?? default;
        public Tile Stand => First?.Stand ?? default;
        public string Kind => First?.Kind ?? default;
        public int Progress => First?.Progress ?? default;
        public int Load => First?.Load ?? default;
        public string AreaId => First?.AreaId ?? default;
        public IReadOnlyList<OldGrowthWorkAreaDef> Areas { get; }
        public string PreferredArea { get; private set; }
        public TimberDeliveryContract Contract { get; private set; }
        internal bool ContractTrip => First?.ContractTrip ?? default;
        internal bool RoutineTrip => First?.RoutineTrip ?? default;
        public IReadOnlyList<OutdoorGatherTrip> Trips => _trips;
        public int Required => RequiredFor(First);
        public int RequiredFor(GatheringWork work) => work?.Kind == FruitKind ? _data.Economy.OutdoorGathering.FruitMinutes
            : work?.Kind == MapScenery.TreeKind ? _data.Economy.OutdoorGathering.ChopMinutes : _data.Economy.OutdoorGathering.MineMinutes;
        internal bool HasFruitInWorkArea(World w) => Areas.Where(a => PreferredArea == null || a.Id == PreferredArea)
            .Any(a => a.Trees.Any(node => FruitAt(w, Tile.From(node)) > 0));

        public int FruitTreeCapacity => _data.Economy.OutdoorGathering.FruitYield;
        public bool IsFruitTree(Tile tile) => _fruit.ContainsKey(tile);
        public int FruitAt(World w, Tile tile) => w.Map.ResourceAt(tile) == MapScenery.TreeKind &&
            _fruit.TryGetValue(tile, out int amount) ? amount : 0;
        internal IEnumerable<KeyValuePair<Tile, int>> FruitTrees => _fruit.OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X);
        public bool Returning => Load > 0;
        internal EntryId Cause => First?.Cause ?? default;
        internal bool Rallying => First?.Rallying ?? default;
        internal bool RepeatArea => First?.RepeatArea ?? default;
        internal long DepartedAt => First?.DepartedAt ?? default;
        internal int OutboundTiles => First?.OutboundTiles ?? default;
        internal int InboundTiles => First?.InboundTiles ?? default;
        internal IEnumerable<KeyValuePair<Tile, int>> LeftAtStump => _leftAtStump.OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X);

        public OutdoorGathering(World world, GameData data)
        {
            _data = data;
            var map = world.Map;
            var areas = map.Def.OldGrowth?.Areas.ToList() ?? new List<OldGrowthWorkAreaDef>();
            var forestNodes = new HashSet<Tile>(areas.SelectMany(a => a.Trees).Select(Tile.From));
            _treeNodes = new HashSet<Tile>((map.Def.Trees ?? Array.Empty<MapScenery.Prop>()).Select(p => p.Tile));
            _treeNodes.UnionWith(forestNodes);
            var gate = map.Def.GatePassage.Select(Tile.From).FirstOrDefault();
            var nodes = (map.Def.Trees ?? Array.Empty<MapScenery.Prop>()).Select(p => p.Tile).Concat(map.Def.Rocks)
                .Distinct().Where(t => !forestNodes.Contains(t) && IsExterior(map, t)).OrderBy(t => t.Y).ThenBy(t => t.X);
            foreach (var group in nodes.GroupBy(t => map.Def.OldGrowth != null ? "fringe" : t.X < gate.X ? "west" : "east")
                         .OrderBy(g => g.Key, StringComparer.Ordinal))
                areas.Add(new OldGrowthWorkAreaDef { Id = group.Key, Access = new[] { gate.X, gate.Y },
                    Trees = group.Select(t => new[] { t.X, t.Y }).ToList() });
            Areas = areas;
            var fruit = _data.Economy.OutdoorGathering;
            if (fruit.FruitTreeEvery > 0 && fruit.FruitYield > 0 && fruit.FruitMinutes > 0)
            {
                var eligible = _treeNodes.Where(t => IsExterior(map, t) && map.ResourceAt(t) == MapScenery.TreeKind &&
                    Stands(map, t).Any()).OrderBy(t => t.Y).ThenBy(t => t.X);
                int i = 0;
                foreach (var tile in eligible)
                    if (i++ % fruit.FruitTreeEvery == 0) _fruit.Add(tile, fruit.FruitYield);
            }
            world.Commands.Register<OrderOutdoorGatherCommand>(Order);
            world.Commands.Register<PostTimberContractCommand>(PostContract);
            world.Commands.Register<CancelTimberContractCommand>(CancelContract);
            RegisterAreaPreference(world);
        }

        internal bool CanRedirect(CharacterId id) => WorkOf(id) is { RoutineTrip: true, Returning: false, Recalled: false, Progress: 0 };

        /// <summary>
        /// 평소 채집 길에서 불러들인다 (24.4 성 밖의 손님): 짐 없이 나가 있거나 일하던 길이면 일을 놓고(진행은 사라진다)
        /// 내려놓는 곳으로 걷는다. 사실 OutdoorGatherInterrupted(원인 = command, Command). 짐을 지고 돌아오는 길·이미 불린 길·
        /// 성주가 맡긴 길은 그대로 둔다. 불러들였으면 참.
        /// </summary>
        internal bool Recall(World w, Character c, EntryId command)
        {
            var work = c == null ? null : WorkOf(c.Id);
            if (work == null || !work.RoutineTrip || work.Returning || work.Recalled) return false;
            var home = Dropoff(w);
            if (!home.HasValue) return false;
            work.Recalled = true;
            work.Progress = 0;
            work.Cause = command;
            Record(w, work, c, "OutdoorGatherInterrupted", CauseKind.Command);
            if (!MovementSystem.StartMove(w, c, home.Value)) c.Move.Clear();
            return true;
        }
        internal void ReleaseForOrder(CharacterId id) => _active.Remove(id.Value);

        public bool IsReturning(CharacterId id) => WorkOf(id)?.Returning == true;
        /// <summary>성주의 자리에 불려 돌아오는 중 (24.4 성 밖의 손님). 막혀도 갈 곳을 놓지 않는다.</summary>
        internal bool IsRecalled(CharacterId id) => WorkOf(id)?.Recalled == true;
        public bool IsWorking(Character c) => WorkOf(c.Id)?.IsWorking(c) == true;
        public static bool IsExterior(FortressMap map, Tile t) => map.Grid.InBounds(t) && !map.IsInside(t) &&
            !map.Def.GatePassage.Any(g => Tile.From(g) == t);

        bool Eligible(Character c) => c != null && c.Status == CharacterStatus.Active && c.Injury != InjuryLevel.Dying &&
            _data.Job(c.JobId ?? JobKinds.None)?.SearchesTimber == true;

        bool Available(World w, Character c) => Eligible(c) && !OutsideWork.IsOut(w, c) && c.Carrying == null &&
            c.BusyUntilTick <= w.Clock.Tick;

        public const string MarketOrderArea = "market";

        public IEnumerable<string> OrderableGoods(World w) =>
            _data.Jobs.Where(j => j.Output != null && j.Output.Item != ItemIds.Meal).Select(j => j.Output.Item)
                .Concat(new[] { ItemIds.Fruit })
                .Concat(w.Economy.Market.Lots.Select(l => l.Item))
                .Concat(w.Economy.Stockpile.Goods.Keys.Where(item => item != ItemIds.Meal))
                .Where(id => w.Economy.Def.Prices.TryGetValue(id, out int price) && price > 0)
                .Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal);

        public int RemainingInArea(World w, string areaId) =>
            FindArea(w, areaId)?.Trees.Sum(p => TimberAt(w, Tile.From(p))) ?? 0;

        public int RemainingTimberInArea(World w, string areaId) =>
            FindArea(w, areaId)?.Trees.Sum(p => ContractYield(w, Tile.From(p), MapScenery.TreeKind)) ?? 0;

        public int AvailableForContract(World w, string area, string kind) =>
            FindArea(w, area)?.Trees.Sum(p => ContractYield(w, Tile.From(p), kind)) ?? 0;

        public int LooseTimberAt(Tile tile) => _leftAtStump.TryGetValue(tile, out int amount) ? amount : 0;

        public int HerbsAtRisk(World w, string areaId) =>
            FindArea(w, areaId)?.Trees.Select(Tile.From).Count(t => HerbAvailable(w, t) && w.Map.ResourceAt(t) == MapScenery.TreeKind) ?? 0;

        public static bool HerbAvailable(World w, Tile tile) => w.Map.Def.OldGrowth is { } layout &&
            layout.Herbs.Any(p => Tile.From(p) == tile) && !w.Map.ClearedResources.Contains(tile);

        OldGrowthWorkAreaDef FindArea(World w, string areaId) => Areas.FirstOrDefault(a => a.Id == areaId);

        int TimberAt(World w, Tile tile) => _leftAtStump.TryGetValue(tile, out int amount) ? amount
            : w.Map.ResourceAt(tile) is string kind && w.TerrainWork?.InGallery(tile) != true ? _data.Economy.ClearingMaterial(kind) : 0;

        int ContractYield(World w, Tile tile, string kind)
        {
            if (!IsExterior(w.Map, tile) || w.TerrainWork?.InGallery(tile) == true) return 0;
            string actual = w.Map.ResourceAt(tile) ?? (_treeNodes.Contains(tile) ? MapScenery.TreeKind : MapScenery.RockKind);
            return kind == "any" || kind == actual ? TimberAt(w, tile) : 0;
        }

        public string CheckContract(World w, string areaId, int quantity, int unitPrice, string kind = MapScenery.TreeKind)
        {
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            if (Contract?.Active == true) return "err.contract_active";
            if (quantity <= 0) return "err.bad_quantity";
            if (unitPrice <= 0) return "err.contract_price";
            if (areaId == MarketOrderArea)
            {
                if (!OrderableGoods(w).Contains(kind)) return "err.unknown_item";
            }
            else if (AvailableForContract(w, areaId, kind) <= 0) return "err.outdoor_empty";
            return (long)quantity * unitPrice > w.Economy.Treasury.Balance ? "err.no_silver" : null;
        }

        public string CheckCancelContract(World w) => w.Run.Phase != RunPhase.Life ? "err.wrong_phase"
            : Contract?.Active != true ? "err.contract_none" : null;

        public string ContractWaitingReason(World w)
        {
            if (Contract?.Active == true && Contract.AreaId == MarketOrderArea)
                return Contract.UnitPrice < w.Economy.Price(w, Contract.Kind) ? "board.below_price" : "board.waiting_goods";
            if (Contract?.Status == TimberContractStatus.Accepted && !ContractTrip) return "err.contract_waiting_shift";
            if (Contract?.Status != TimberContractStatus.Waiting) return null;
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            if (AvailableForContract(w, Contract.AreaId, Contract.Kind) <= 0) return "err.outdoor_empty";
            if (!ContractDropoff(w).HasValue) return "err.timber_store";
            if (Contract.WaitingTargetReason == "err.contract_price" || Contract.WaitingTargetReason == "err.outdoor_path")
                return Contract.WaitingTargetReason;

            if (!w.Characters.Present().Any(c => Available(w, c))) return "err.timber_worker";
            return "err.contract_waiting_shift";
        }

        // A contract specifically promises warehouse delivery, not the legacy keep fallback.
        static Tile? ContractDropoff(World w)
        {
            var store = HaulSystem.StoreOf(w);
            return store.HasValue && w.Map.Facilities.IsOperating(store.Value.facility) &&
                !w.DamagedFacilities.Contains(store.Value.facility) && w.Map.IsInside(store.Value.tile) &&
                w.Map.Grid.IsWalkable(store.Value.tile) ? store.Value.tile : (Tile?)null;
        }

        (Tile tree, Tile stand, int distance)? ContractTarget(World w, string areaId, Tile home, Tile origin)
        {
            var area = FindArea(w, areaId);
            if (area == null) return null;
            foreach (var tree in area.Trees.Select(Tile.From).Where(t => ContractYield(w, t, Contract.Kind) > 0 && t != w.Timber?.HerbPatch && !Reserved(t))
                .OrderBy(t => Math.Abs(home.X - t.X) + Math.Abs(home.Y - t.Y)).ThenBy(t => t.Y).ThenBy(t => t.X))
            {
                var target = (from stand in Stands(w.Map, tree)
                    where stand != w.Timber?.HerbSite && !Reserved(stand)
                              let path = w.Map.Pathfinder.FindPath(stand, home)
                              where path != null && w.Map.Pathfinder.FindPath(origin, stand) != null
                              orderby path.Count, stand.Y, stand.X
                              select ((Tile tree, Tile stand, int distance)?)(tree, stand, path.Count)).FirstOrDefault();
                if (target.HasValue) return target;
            }
            return null;
        }

        int MinimumContractPrice(World w, int distance) => w.Economy.Price(w, ItemIds.Material) +
            distance / Math.Max(1, _data.Economy.OutdoorGathering.ContractDistancePerSilver);

        (Tile tree, Tile stand, int distance)? EvaluateOffer(World w, Tile? home, Tile? from = null)
        {
            if (!home.HasValue) { Contract.WaitingTargetReason = "err.timber_store"; return null; }
            var target = ContractTarget(w, Contract.AreaId, home.Value, from ?? home.Value);
            Contract.WaitingTargetReason = !target.HasValue ? "err.outdoor_path"
                : Contract.UnitPrice < MinimumContractPrice(w, target.Value.distance) ? "err.contract_price" : null;
            return Contract.WaitingTargetReason == null ? target : null;
        }

        CommandResult PostContract(World w, PostTimberContractCommand command)
        {
            var error = CheckContract(w, command.AreaId, command.Quantity, command.UnitPrice, command.Kind);
            if (error != null) return CommandResult.Reject(error);
            var contract = new TimberDeliveryContract(command.AreaId, command.Quantity, command.UnitPrice, command.Kind);
            int total = command.Quantity * command.UnitPrice;
            if (!Silver.Transfer(w.Economy.Treasury, contract.Deposit, total)) return CommandResult.Reject("err.no_silver");
            Contract = contract;
            contract.Cause = w.CommandFact(command);
            ContractFact(w, "TimberContractPosted", CauseKind.Command, null, contract.AreaId,
                Number(contract.Quantity), Number(contract.UnitPrice), Number(total));
            w.Economy.Treasury.Ledger.Add(contract.Cause, -total, w.Clock.Tick);
            if (contract.AreaId != MarketOrderArea) EvaluateOffer(w, ContractDropoff(w));
            return CommandResult.Ok();
        }

        CommandResult CancelContract(World w, CancelTimberContractCommand command)
        {
            var error = CheckCancelContract(w);
            if (error != null) return CommandResult.Reject(error);
            EndContract(w, TimberContractStatus.Cancelled, w.CommandFact(command));
            if (ContractTrip) InterruptArea(w, First, w.Characters.Get(Worker.Value));
            return CommandResult.Ok();
        }

        bool TryStartContractTrip(World w, Character c)
        {
            if (Contract?.Active != true || Contract.AreaId == MarketOrderArea) return false;
            bool resuming = Contract.Status == TimberContractStatus.Accepted;
            if (resuming && Contract.Worker != c.Id) return false;
            var from = c.Move.Progress > 0 && c.Move.NextTile.HasValue ? c.Move.NextTile.Value : c.Position;
            var home = ContractDropoff(w);
            var target = resuming && home.HasValue ? ContractTarget(w, Contract.AreaId, home.Value, from)
                : EvaluateOffer(w, home, from);
            if (resuming && !target.HasValue && !Active.Any(job => !job.Returning && job.AreaId == Contract.AreaId)) EndContract(w, TimberContractStatus.Failed);
            if (!target.HasValue || !MovementSystem.StartMove(w, c, target.Value.stand)) return false;
            var work = Begin(c);
            work.Resource = target.Value.tree;
            work.Stand = target.Value.stand;
            work.AreaId = Contract.AreaId;
            work.Kind = ResourceKind(w, work);
            work.ContractTrip = true;
            work.DepartedAt = w.Clock.Tick;
            if (!resuming)
            {
                Contract.Worker = c.Id;
                Contract.Status = TimberContractStatus.Accepted;
                ContractFact(w, "TimberContractAccepted", CauseKind.Trigger, c, c.Name, Contract.AreaId);
            }
            work.Cause = Contract.Cause;
            return true;
        }

        void ContractFact(World w, string kind, CauseKind causeKind, Character worker, params string[] args) =>
            ContractFact(w, kind, causeKind, worker, default(EntryId), args);

        void ContractFact(World w, string kind, CauseKind causeKind, Character worker, EntryId otherCause, params string[] args)
        {
            var causes = new List<CauseCandidate> { new CauseCandidate(Contract.Cause, causeKind, 1f) };
            if (otherCause.IsValid && otherCause != Contract.Cause)
                causes.Add(new CauseCandidate(otherCause, kind == "TimberContractCancelled" ? CauseKind.Command : CauseKind.Trigger, 1f));
            Contract.Cause = w.Log.Record(w.Clock.Tick, LogType.Economy, kind, 2, worker == null ? null : new[] { worker.Id },
                causes, textKey: "log.economy." + kind, textArgs: args).Id;
        }

        static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        void EndContract(World w, TimberContractStatus status, EntryId cause = default)
        {
            if (Contract?.Active != true) return;
            if (status == TimberContractStatus.Failed)
            {
                if (w.Run.Phase != RunPhase.Life) Contract.FailureReason = "err.wrong_phase";
                else if (!ContractDropoff(w).HasValue) Contract.FailureReason = "err.timber_store";
                else if (Contract.Worker.HasValue && !Eligible(w.Characters.Get(Contract.Worker.Value))) Contract.FailureReason = "err.timber_worker";
                else Contract.FailureReason = AvailableForContract(w, Contract.AreaId, Contract.Kind) == 0 ? "err.outdoor_empty" : "err.outdoor_path";
            }
            int refund = Contract.Escrow;
            if (refund > 0) Silver.Transfer(Contract.Deposit, w.Economy.Treasury, refund);
            Contract.Status = status;
            Contract.WaitingTargetReason = null;
            ContractFact(w, "TimberContract" + status, CauseKind.Trigger,
                Contract.Worker.HasValue ? w.Characters.Get(Contract.Worker.Value) : null, cause,
                Contract.AreaId, Number(Contract.Delivered), Number(refund));
            if (refund > 0) w.Economy.Treasury.Ledger.Add(Contract.Cause, refund, w.Clock.Tick);
        }

        internal void InterruptContractOnPhaseChange(World w, EntryId phaseFact)
        {
            if (w.Run.Phase == RunPhase.Life || Contract?.Active != true) return;
            EndContract(w, TimberContractStatus.Failed, phaseFact);
            if (ContractTrip) InterruptArea(w, First, Worker.HasValue ? w.Characters.Get(Worker.Value) : null);
        }

        public string Check(World w, Tile tile)
        {
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            if (w.TerrainWork?.InGallery(tile) == true) return "err.terrain_gallery";
            if (!IsExterior(w.Map, tile) || w.Map.ResourceAt(tile) == null) return "err.no_scenery";
            if (Reserved(tile) || tile == w.Timber?.HerbPatch || tile == w.Timber?.HerbSite) return "err.outdoor_busy";
            if (!Dropoff(w).HasValue) return "err.outdoor_path";
            return w.Characters.Present().Any(c => Available(w, c)) ? null : "err.timber_worker";
        }

        public string Check(World w, string areaId)
        {
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";


            var area = FindArea(w, areaId);
            if (area == null || RemainingInArea(w, areaId) <= 0) return "err.outdoor_empty";
            if (!Dropoff(w).HasValue) return "err.timber_store";
            if (Worker.HasValue) return null;
            return w.Characters.Present().Any(c => Available(w, c)) ? null : "err.timber_worker";
        }

        internal static IEnumerable<Tile> Stands(FortressMap map, Tile tile) => WalkableGrid.Directions.Take(WalkableGrid.StraightDirections)
            .Select(d => new Tile(tile.X + d.X, tile.Y + d.Y)).Where(t => IsExterior(map, t) && map.Grid.IsWalkable(t));

        (Tile tree, Tile stand)? AreaTarget(World w, OldGrowthWorkAreaDef area, Tile dropoff, Tile? only = null)
        {
            var access = Tile.From(area.Access);
            if (w.Map.Def.OldGrowth?.Areas.Contains(area) != true)
                return NearestTarget(w, area.Trees.Select(Tile.From), dropoff, only);
            return (from tree in area.Trees.Select(Tile.From)
                    where (!only.HasValue || tree == only.Value) && TimberAt(w, tree) > 0 && tree != w.Timber?.HerbPatch && !Reserved(tree)
                    from stand in Stands(w.Map, tree)
                    where stand != w.Timber?.HerbSite && !Reserved(stand)
                    let path = w.Map.Pathfinder.FindPath(dropoff, stand)
                    where path != null
                    orderby stand != access, path.Count, tree.Y, tree.X, stand.Y, stand.X
                    select ((Tile tree, Tile stand)?)(tree, stand)).FirstOrDefault();
        }

        (Tile tree, Tile stand)? NearestTarget(World w, IEnumerable<Tile> nodes, Tile from, Tile? only = null, bool fruit = false, bool preferNonFruit = false)
        {
            foreach (var tile in nodes.Where(t => !only.HasValue || only.Value == t)
                .OrderBy(t => preferNonFruit && IsFruitTree(t))
                .ThenBy(t => Math.Abs(from.X - t.X) + Math.Abs(from.Y - t.Y)).ThenBy(t => t.Y).ThenBy(t => t.X))
            {
                if (tile == w.Timber?.HerbPatch || tile == w.Timber?.HerbSite || Reserved(tile) || (fruit ? FruitAt(w, tile) : TimberAt(w, tile)) <= 0 || w.TerrainWork?.InGallery(tile) == true) continue;
                foreach (var stand in Stands(w.Map, tile))
                    if (stand != w.Timber?.HerbSite && !Reserved(stand) && w.Map.Pathfinder.FindPath(from, stand) != null) return (tile, stand);
            }
            return null;
        }

        internal Tile? TimberStand(World w, Character c) => NearestTarget(w,
            w.Map.Def.Trees.Select(p => p.Tile).Where(t => IsExterior(w.Map, t)), c.Move.NextTile ?? c.Position)?.stand;

        internal void StartShift(World w, Character c)
        {
            if (!Available(w, c) || w.Run.Phase != RunPhase.Life || !Dropoff(w).HasValue) return;
            if (Lord.Occasions.HoldsOutside(w, c.Id)) return; // 성주의 자리에 잡힌 손님은 새로 나가지 않는다 (24.4 성 밖의 손님)
            if (TryStartContractTrip(w, c)) return;
            if (Contract?.Status == TimberContractStatus.Accepted && Contract.Worker == c.Id) return;
            if (w.Timber?.TryChooseHerbs(w, c) == true) return;
            var nodes = PreferredArea == null ? Areas.SelectMany(a => a.Trees) : FindArea(w, PreferredArea).Trees;
            var from = c.Move.Progress > 0 && c.Move.NextTile.HasValue ? c.Move.NextTile.Value : c.Position;
            int incoming = Active.Where(job => job.Kind == FruitKind).Sum(job =>
                job.Returning ? job.Load : Math.Min(FruitAt(w, job.Resource), w.Haul.Capacity(w, ItemIds.Fruit)));
            bool fruitDemand = w.Economy.Market.Stock(ItemIds.Fruit) + incoming <
                _data.Economy.OutdoorGathering.FruitMarketTarget;
            // A standing fruit order can also pull in more fruit than ordinary market demand.
            fruitDemand |= Contract?.Active == true && Contract.AreaId == MarketOrderArea && Contract.Kind == ItemIds.Fruit &&
                Contract.UnitPrice >= w.Economy.Price(w, ItemIds.Fruit) && Contract.Remaining > w.Economy.Market.Stock(ItemIds.Fruit) + incoming;
            var target = fruitDemand ? NearestTarget(w, nodes.Select(Tile.From), from, fruit: true) : null;
            bool fruit = target.HasValue;
            target ??= NearestTarget(w, nodes.Select(Tile.From), from, preferNonFruit: true);
            if (!target.HasValue || !MovementSystem.StartMove(w, c, target.Value.stand)) return;
            var work = Begin(c);
            (work.Resource, work.Stand) = target.Value;
            work.AreaId = Areas.First(a => a.Trees.Any(p => Tile.From(p) == work.Resource)).Id;
            work.Kind = fruit ? FruitKind : ResourceKind(w, work);

            work.DepartedAt = w.Clock.Tick;
            work.RoutineTrip = true;
            work.Cause = c.JobChangeFact;
            Record(w, work, c, "OutdoorGatherShiftStarted");
        }

        CommandResult Order(World w, OrderOutdoorGatherCommand command)
        {
            if (command.AreaId != null) return OrderArea(w, command);
            var tile = command.Tile;
            var error = Check(w, tile);
            if (error != null) return CommandResult.Reject(error);
            var map = w.Map;
            var area = Areas.FirstOrDefault(a => a.Trees.Any(p => Tile.From(p) == tile));
            if (area != null) return OrderArea(w, command, area.Id, tile);
            var stands = Stands(map, tile).Where(t => !Reserved(t));
            var dropoff = Dropoff(w).Value;
            var reachable = stands.Where(t => map.Pathfinder.FindPath(t, dropoff) != null).ToArray();
            var assignment = (from c in w.Characters.Present()
                              where Available(w, c)
                              from stand in reachable
                              let path = map.Pathfinder.FindPath(c.Move.NextTile ?? c.Position, stand)
                              where path != null
                              orderby path.Count, c.Id.Value, stand.Y, stand.X
                              select (character: c, stand)).FirstOrDefault();
            var worker = assignment.character;
            if (worker == null || !MovementSystem.StartMove(w, worker, assignment.stand)) return CommandResult.Reject("err.outdoor_path");
            var work = Begin(worker);
            work.Resource = tile;
            work.Stand = assignment.stand;
            work.Kind = map.ResourceAt(tile);
            StartWork(w, command, worker, work);
            return CommandResult.Ok();
        }

        CommandResult OrderArea(World w, OrderOutdoorGatherCommand command, string areaId = null, Tile? only = null)
        {
            areaId ??= command.AreaId;
            var error = Check(w, areaId);
            if (error != null) return CommandResult.Reject(error);
            if (Worker.HasValue && !only.HasValue)
            {
                PreferredArea = areaId;
                w.CommandFact(command);
                return CommandResult.Ok();
            }
            var dropoff = Dropoff(w).Value;
            var target = AreaTarget(w, FindArea(w, areaId), dropoff, only);
            if (!target.HasValue) return CommandResult.Reject("err.outdoor_path");
            var worker = (from c in w.Characters.Present()
                          where Available(w, c)
                          let path = w.Map.Pathfinder.FindPath(c.Move.NextTile ?? c.Position, dropoff)
                          where path != null
                          orderby path.Count, c.Id.Value
                          select c).FirstOrDefault();
            if (worker == null || !MovementSystem.StartMove(w, worker, dropoff)) return CommandResult.Reject("err.outdoor_path");
            var work = Begin(worker);
            work.AreaId = areaId;
            work.RepeatArea = !only.HasValue;
            work.Rallying = true;
            (work.Resource, work.Stand) = target.Value;
            work.Kind = ResourceKind(w, work);
            if (!only.HasValue) PreferredArea = areaId;
            StartWork(w, command, worker, work);
            return CommandResult.Ok();
        }

        void StartWork(World w, OrderOutdoorGatherCommand command, Character worker, GatheringWork work)
        {
            if (worker.Action != null) worker.Action.Completed = true;
            w.Map.Seats.Release(worker.Id);
            worker.Activity = Activity.Idle;
            work.Cause = w.CommandFact(command);
            Record(w, work, worker, "OutdoorGatherOrdered", CauseKind.Command);
        }

        void FillMarketOrder(World w)
        {
            var order = Contract;
            var economy = w.Economy;
            if (w.Run.Phase != RunPhase.Life || order.UnitPrice < economy.Price(w, order.Kind)) return;
            // Only a resident's actual consignment can fill a standing order.
            var lot = economy.Market.Lots.FirstOrDefault(l => l.Item == order.Kind && l.Owner != Market.Fortress &&
                w.Characters.Get(l.Owner)?.Status == CharacterStatus.Active);
            if (lot == null) return;
            var bought = economy.Buy(w, order.Deposit, order.Kind, order.Remaining, lot.Owner, order.UnitPrice);
            if (bought.Quantity <= 0) return;
            economy.Stockpile.Receive(order.Kind, bought.Quantity);
            order.Delivered += bought.Quantity;
            var seller = w.Characters.Get(lot.Owner);
            ContractFact(w, "TimberContractDelivered", CauseKind.Trigger, seller, seller.Name, Number(bought.Quantity),
                Number(bought.Paid - bought.Tax), Number(order.Delivered));
            if (order.Remaining == 0) EndContract(w, TimberContractStatus.Completed);
        }

        public void Tick(World w)
        {
            if (Contract?.Status == TimberContractStatus.Accepted && !ContractTrip &&
                (!Eligible(w.Characters.Get(Contract.Worker.Value)) || !ContractDropoff(w).HasValue))
                EndContract(w, TimberContractStatus.Failed);
            if (Contract?.Active == true && Contract.AreaId == MarketOrderArea) FillMarketOrder(w);
            else if (Contract?.Active == true && !ContractTrip && AvailableForContract(w, Contract.AreaId, Contract.Kind) <= 0)
                EndContract(w, TimberContractStatus.Failed);
            foreach (var work in Active.ToArray()) TickWorker(w, work);
        }

        void TickWorker(World w, GatheringWork work)
        {
            var c = w.Characters.Get(work.Worker);
            if (work.AreaId != null)
            {
                TickArea(w, work, c);
                return;
            }
            if (w.Run.Phase != RunPhase.Life || !Eligible(c) || (!work.Returning && w.Map.ResourceAt(work.Resource) != work.Kind))
            {
                Finish(w, work, c, "OutdoorGatherInterrupted");
                return;
            }
            if (work.Returning)
            {
                var home = Dropoff(w);
                if (!home.HasValue) return;
                if (AtDropoff(w, work, c, home.Value))
                {
                    w.Economy.Market.Deposit(w, c.Id, ItemIds.Material, work.Load);
                    w.Timber?.InspectGatheredLoad(w, c, work.Kind, work.Cause);
                    Finish(w, work, c, "OutdoorGatherConsigned");
                }
                else if (!c.Move.Moving || c.Move.Destination != home.Value)
                    MovementSystem.StartMove(w, c, home.Value);
                return;
            }
            if (c.Move.Moving) return;
            if (c.Position != work.Stand)
            {
                if (!MovementSystem.StartMove(w, c, work.Stand)) Finish(w, work, c, "OutdoorGatherInterrupted");
                return;
            }
            if (++work.Progress < RequiredFor(work)) return;
            work.Load = _data.Economy.ClearingMaterial(work.Kind);
            ClearResource(w, work);
            Record(w, work, c, "OutdoorGatherHarvested");
            if (!work.Returning) Finish(w, work, c, "OutdoorGatherConsigned");
        }

        void TickArea(World w, GatheringWork work, Character c)
        {
            if (w.Run.Phase != RunPhase.Life || !Eligible(c))
            {
                InterruptArea(w, work, c);
                return;
            }
            if (work.Rallying || work.Returning || work.Recalled)
            {
                var home = work.ContractTrip ? ContractDropoff(w) : Dropoff(w);
                if (!home.HasValue)
                {
                    InterruptArea(w, work, c);
                    return;
                }
                if (AtDropoff(w, work, c, home.Value))
                {
                    if (work.Returning) DeliverAreaLoad(w, work, c, home.Value);
                    else if (work.Recalled) _active.Remove(work.Worker.Value); // 불려 온 손님: 일을 놓았다는 사실은 불러들일 때 남겼다
                    else Depart(w, work, c);
                }
                else if ((!c.Move.Moving || c.Move.Destination != home.Value) && !MovementSystem.StartMove(w, c, home.Value))
                    InterruptArea(w, work, c);
                return;
            }
            if (c.Move.Moving) return;
            if (c.Position != work.Stand)
            {
                if (work.ContractTrip && c.Move.RetryLater(work.Stand, w.Clock.Tick))
                {
                    _active.Remove(work.Worker.Value);
                    return;
                }
                if (!MovementSystem.StartMove(w, c, work.Stand)) Finish(w, work, c, "OutdoorGatherInterrupted");
                return;
            }
            if (work.Kind == FruitKind)
            {
                int fruit = FruitAt(w, work.Resource);
                if (fruit <= 0) { Finish(w, work, c, "OutdoorGatherInterrupted"); return; }
                if (++work.Progress < RequiredFor(work)) return;
                work.Load = Math.Min(fruit, w.Haul.Capacity(w, ItemIds.Fruit));
                if (work.Load <= 0) { Finish(w, work, c, "OutdoorGatherInterrupted"); return; }
                _fruit[work.Resource] = fruit - work.Load;
                Record(w, work, c, "OutdoorGatherHarvested");
                return;
            }
            int remaining = work.ContractTrip ? ContractYield(w, work.Resource, Contract.Kind) : TimberAt(w, work.Resource);
            if (remaining <= 0)
            {
                Finish(w, work, c, "OutdoorGatherInterrupted");
                return;
            }
            bool needsCut = w.Map.ResourceAt(work.Resource) == work.Kind;
            if (needsCut && ++work.Progress < RequiredFor(work)) return;
            work.Load = Math.Min(remaining, w.Haul.Capacity(w, ItemIds.Material));
            if (work.ContractTrip) work.Load = Math.Min(work.Load, Contract.Remaining);
            if (work.Load <= 0)
            {
                Finish(w, work, c, "OutdoorGatherInterrupted");
                return;
            }
            bool losesHerbs = needsCut && HerbAvailable(w, work.Resource);
            PutAtStump(work.Resource, remaining - work.Load);
            if (needsCut) ClearResource(w, work);
            Record(w, work, c, needsCut ? "OutdoorGatherHarvested" : "OutdoorGatherCollected");
            if (losesHerbs)
                w.Log.Record(w.Clock.Tick, LogType.Economy, "OutdoorGatherHerbsLost", 2, new[] { c.Id },
                    new[] { new CauseCandidate(work.Cause, CauseKind.Trigger, 1f) }, textKey: "log.economy.OutdoorGatherHerbsLost", textArgs: c.Name);
        }

        string ResourceKind(World w, GatheringWork work) => w.Map.ResourceAt(work.Resource) ??
            (_treeNodes.Contains(work.Resource) ? MapScenery.TreeKind : MapScenery.RockKind);

        bool AtDropoff(World w, GatheringWork work, Character c, Tile home)
        {
            if (!c.Move.Moving && c.Position == home) return true;
            if ((work.Returning || work.Recalled) && c.Move.Progress == 0 && w.Map.IsInside(c.Position) &&
                Math.Abs(c.Position.X - home.X) + Math.Abs(c.Position.Y - home.Y) == 1 &&
                w.Map.Grid.CanMove(c.Position, home) && Active.Any(other => other != work && other.Returning))
            {
                c.Move.Clear();
                return true;
            }
            // Handover at the store entrance if the tile itself is in use. Never credit a load across a wall.
            if (!(work.Returning || work.Recalled) || c.Move.Destination != home || c.Move.NextTile != home ||
                c.Move.Waiting < _data.Balance.Movement.BlockedGiveUpTicks || !w.Map.IsInside(c.Position) ||
                Math.Abs(c.Position.X - home.X) + Math.Abs(c.Position.Y - home.Y) != 1 ||
                !w.Map.Grid.CanMove(c.Position, home)) return false;
            c.Move.Clear();
            return true;
        }

        void ClearResource(World w, GatheringWork work)
        {
            w.Map.ClearResource(work.Resource);
            w.Raise(new SceneryCleared(work.Resource));
        }

        void PutAtStump(Tile tree, int quantity)
        {
            if (quantity > 0) _leftAtStump[tree] = quantity;
            else _leftAtStump.Remove(tree);
        }

        void InterruptArea(World w, GatheringWork work, Character c)
        {
            if (work.Returning)
            {
                if (work.Kind == FruitKind)
                {
                    // A cancelled fruit delivery never becomes material at the stump.
                    // Recover the load at its source if the tree is still standing.
                    if (w.Map.ResourceAt(work.Resource) == MapScenery.TreeKind)
                        _fruit[work.Resource] = FruitAt(w, work.Resource) + work.Load;
                }
                else PutAtStump(work.Resource, work.Load + TimberAt(w, work.Resource));
            }
            Finish(w, work, c, "OutdoorGatherInterrupted");
        }

        void Depart(World w, GatheringWork work, Character c)
        {
            work.Rallying = false;
            work.DepartedAt = w.Clock.Tick;
            work.OutboundTiles = work.InboundTiles = 0;
            if (!MovementSystem.StartMove(w, c, work.Stand)) Finish(w, work, c, "OutdoorGatherInterrupted");
        }

        void DeliverAreaLoad(World w, GatheringWork work, Character c, Tile home)
        {
            if (work.ContractTrip)
            {
                int payment = work.Load * Contract.UnitPrice;
                if (!Silver.Transfer(Contract.Deposit, c.Wallet, payment))
                {
                    InterruptArea(w, work, c);
                    return;
                }
                w.Economy.Stockpile.Material += work.Load;
                Contract.Delivered += work.Load;
            }
            else w.Economy.Market.Deposit(w, c.Id, work.Kind == FruitKind ? ItemIds.Fruit : ItemIds.Material, work.Load);
            _trips.Add(new OutdoorGatherTrip(work.AreaId, work.OutboundTiles, work.InboundTiles, work.DepartedAt, w.Clock.Tick, work.Load,
                work.Kind == FruitKind ? ItemIds.Fruit : ItemIds.Material));
            Record(w, work, c, work.ContractTrip ? "OutdoorGatherDelivered" : "OutdoorGatherConsigned");
            if (work.ContractTrip) ContractFact(w, "TimberContractDelivered", CauseKind.Trigger, c, work.Cause,
                c.Name, Number(work.Load), Number(work.Load * Contract.UnitPrice), Number(Contract.Delivered));
            if (work.Kind != FruitKind && work.Progress >= RequiredFor(work)) w.Timber?.InspectGatheredLoad(w, c, work.Kind, work.Cause);
            if (work.ContractTrip)
            {
                if (Contract.Remaining == 0) EndContract(w, TimberContractStatus.Completed);
                _active.Remove(work.Worker.Value);
                return;
            }
            var area = FindArea(w, work.AreaId);
            int remaining = work.RepeatArea ? RemainingInArea(w, work.AreaId) : TimberAt(w, work.Resource);
            if (work.RoutineTrip || remaining == 0 || (work.RepeatArea && work.AreaId != PreferredArea))
            {
                _active.Remove(work.Worker.Value);
                return;
            }
            var next = AreaTarget(w, area, home, work.RepeatArea ? (Tile?)null : work.Resource);
            if (!next.HasValue)
            {
                Finish(w, work, c, "OutdoorGatherInterrupted");
                return;
            }
            work.Load = work.Progress = 0;
            (work.Resource, work.Stand) = next.Value;
            work.Kind = ResourceKind(w, work);
            Depart(w, work, c);
        }

        internal void StepTaken(CharacterId who)
        {
            var work = WorkOf(who);
            if (work?.AreaId == null || work.Rallying) return;
            if (work.Returning || work.Recalled) work.InboundTiles++;
            else work.OutboundTiles++;
        }

        public static Tile? Dropoff(World w)
        {
            var store = HaulSystem.StoreOf(w);
            if (store.HasValue && w.Map.Facilities.IsOperating(store.Value.facility) &&
                !w.DamagedFacilities.Contains(store.Value.facility) && w.Map.IsInside(store.Value.tile) &&
                w.Map.Grid.IsWalkable(store.Value.tile)) return store.Value.tile;
            if (w.Map.Def.OldGrowth != null) return null;
            var entrance = w.Map.Def.Workplaces.TryGetValue("keep", out var keep) && keep.Count > 0 ? Tile.From(keep[0]) : w.Map.Spawn;
            var fallback = w.Map.NearestWalkable(entrance);
            return fallback.HasValue && w.Map.IsInside(fallback.Value) ? fallback : null;
        }

        void Finish(World w, GatheringWork work, Character c, string kind)
        {
            if (c != null && (w.Run.Phase == RunPhase.Life || work.ContractTrip)) c.Move.Clear();
            Record(w, work, c, kind);
            if (work.ContractTrip && Contract?.Active == true) EndContract(w, TimberContractStatus.Failed, work.Cause);
            _active.Remove(work.Worker.Value);
        }

        void Record(World w, GatheringWork work, Character c, string kind, CauseKind causeKind = CauseKind.Trigger)
        {
            work.Cause = w.Log.Record(w.Clock.Tick, LogType.Economy, kind, 2, c == null ? null : new[] { c.Id },
                new[] { new CauseCandidate(work.Cause, causeKind, 1f) }, textKey: "log.economy." + kind,
                textArgs: new[] { c?.Name ?? "", _data.Strings.Get("scenery." + work.Kind), work.Load.ToString(CultureInfo.InvariantCulture) }).Id;
        }
    }
}
