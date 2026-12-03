using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Economy
{
    public enum TerrainJob { BuildDock, ScoutCoast, SurveyCave, ReinforceCave, MineCave, HaulFord }
    public enum TerrainWorkStage { None, ToStore, ToSite, Working, Away, Returning }

    public sealed class OrderTerrainWorkCommand : Command
    {
        public TerrainJob Job { get; }
        public OrderTerrainWorkCommand(TerrainJob job) => Job = job;
    }

    /// <summary>근거리 지형 작업과 포구 원정. 실시간 격자와 창고 입고를 공유한다(19.5).</summary>
    public sealed class TerrainWork : ITickSystem
    {
        readonly GameData _data;
        readonly TerrainWorkDef _def;
        readonly Dictionary<TerrainJob, (TerrainWorkOrderDef def, Tile site)> _orders =
            new Dictionary<TerrainJob, (TerrainWorkOrderDef, Tile)>();
        readonly HashSet<Tile> _shallows;
        readonly HashSet<Tile> _galleryResources = new HashSet<Tile>();
        readonly Dictionary<CharacterId, Tile> _bankOfEntry = new Dictionary<CharacterId, Tile>();
        readonly Dictionary<TerrainJob, int> _materialOnSite = new Dictionary<TerrainJob, int>();
        readonly Dictionary<TerrainJob, EntryId> _materialFacts = new Dictionary<TerrainJob, EntryId>();

        readonly Dictionary<TerrainJob, (Tile tile, int amount, EntryId fact)> _waitingCargo =
            new Dictionary<TerrainJob, (Tile, int, EntryId)>();
        EntryId _command, _lastStep, _dockFact, _surveyFact, _reinforcedFact, _collapseFact, _windFact, _waterFact, _fordDiversion;
        bool _collecting;
        long _returnDue;
        bool _sailDelayed;
        int _caveMaterial;

        public IReadOnlyList<TerrainJob> Options { get; }
        public CharacterId? Worker { get; private set; }
        public TerrainJob? Current { get; private set; }
        public TerrainWorkStage Stage { get; private set; }
        public Tile Site { get; private set; }
        public int Progress { get; private set; }
        public int Load { get; private set; }
        public int Required => Current is TerrainJob job ? MinutesOf(job) : 0;
        public bool DockBuilt => _dockFact.IsValid;
        public bool AnchorageFound { get; private set; }
        public bool Surveyed => _surveyFact.IsValid;
        public bool Reinforced => _reinforcedFact.IsValid;
        public bool CaveClosed => _collapseFact.IsValid && !Reinforced;
        public int CaveMaterialRemaining => Surveyed ? _caveMaterial : 0;
        public int FordGoodsRemaining { get; private set; }
        public bool WaterHigh { get; private set; }
        public bool WindHigh { get; private set; }
        internal bool InGallery(Tile tile) => _galleryResources.Contains(tile);
        public int CostOf(TerrainJob job) => _orders.TryGetValue(job, out var option) ? option.def.Material : 0;
        public int MinutesOf(TerrainJob job) => _orders.TryGetValue(job, out var option) ? option.def.Minutes : 0;
        public int DeliveredMaterial(TerrainJob job) => _materialOnSite.TryGetValue(job, out int amount) ? amount : 0;
        public long? NextWindChange(World w) => _orders.ContainsKey(TerrainJob.ScoutCoast) ? NextChange(w.Clock, _def.Wind) : (long?)null;
        public long? NextWaterChange(World w) => _orders.ContainsKey(TerrainJob.HaulFord) ? NextChange(w.Clock, _def.Water) : (long?)null;

        public TerrainWork(World world, GameData data)
        {
            _data = data;
            _def = data.Terrains?.Work;
            var terrain = world.Map.Def.Terrain;
            foreach (var def in _def.Orders)
            {
                if (def.Terrain != terrain.Id || !Enum.TryParse(def.Job, out TerrainJob job)) continue;
                var site = terrain.Sites.FirstOrDefault(s => s.Id == def.Site);
                if (site == null) continue;
                _orders.Add(job, (def, Tile.From(site.Access)));
                if (job == TerrainJob.MineCave) _galleryResources.UnionWith(site.Resources.Select(Tile.From));
            }
            Options = _orders.Keys.OrderBy(j => j).ToArray();
            _shallows = new HashSet<Tile>(terrain.Cells(terrain.ClosureFeature));
            _caveMaterial = _orders.ContainsKey(TerrainJob.MineCave) ? _def.CaveMaterial : 0;
            FordGoodsRemaining = _orders.ContainsKey(TerrainJob.HaulFord) ? _def.FordFood : 0;
            WindHigh = _orders.ContainsKey(TerrainJob.ScoutCoast) && IsHigh(world.Clock, _def.Wind);
            WaterHigh = _orders.ContainsKey(TerrainJob.HaulFord) && IsHigh(world.Clock, _def.Water);
            if (WaterHigh) world.Map.SetWaterObstacles(_shallows);
            world.Commands.Register<OrderTerrainWorkCommand>(Order);
        }

        public string Check(World w, TerrainJob job)
        {
            if (!_orders.TryGetValue(job, out var order)) return "err.terrain_job";
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            if (Worker.HasValue) return "err.terrain_busy";
            if (job == TerrainJob.BuildDock && DockBuilt || job == TerrainJob.ScoutCoast && AnchorageFound ||
                job == TerrainJob.SurveyCave && Surveyed || job == TerrainJob.ReinforceCave && Reinforced)
                return "err.terrain_done";
            if (job == TerrainJob.ScoutCoast && !DockBuilt) return "err.terrain_dock";
            if ((job == TerrainJob.ReinforceCave || job == TerrainJob.MineCave) && !Surveyed) return "err.terrain_survey";
            if (job == TerrainJob.MineCave && CaveClosed) return "err.terrain_closed";
            bool recovering = _waitingCargo.TryGetValue(job, out var cargo);
            if (!recovering && (job == TerrainJob.MineCave && _caveMaterial <= 0 || job == TerrainJob.HaulFord && FordGoodsRemaining <= 0))
                return "err.terrain_empty";

            int needed = order.def.Material - DeliveredMaterial(job) - (ProducesCargo(job) ? 0 : cargo.amount);
            if (needed > w.Economy.Stockpile.Material) return "err.terrain_material";
            var store = Store(w);
            if ((needed > 0 || ProducesCargo(job)) && !store.HasValue) return "err.timber_store";
            if (!w.Map.Grid.IsWalkable(order.site)) return "err.terrain_path";
            return Candidate(w) == null ? "err.timber_worker" : null;
        }

        static bool ProducesCargo(TerrainJob job) => job == TerrainJob.MineCave || job == TerrainJob.HaulFord;

        Character Candidate(World w) => w.Characters.Present().Where(c =>
            Eligible(c) && c.Carrying == null && c.BusyUntilTick <= w.Clock.Tick && (w.Outdoor?.WorkOf(c.Id) == null || w.Outdoor.CanRedirect(c.Id)) &&
            w.Timber?.Worker != c.Id && _data.Job(c.JobId ?? JobKinds.None)?.SearchesTimber == true).OrderBy(c => w.Outdoor?.WorkOf(c.Id) != null).FirstOrDefault();

        static bool Eligible(Character c) => c != null && c.Status == CharacterStatus.Active && c.Injury != InjuryLevel.Dying;

        static Tile? Store(World w)
        {
            var store = HaulSystem.StoreOf(w);
            return store.HasValue && w.Map.Facilities.IsOperating(store.Value.facility) &&
                !w.DamagedFacilities.Contains(store.Value.facility) && w.Map.Grid.IsWalkable(store.Value.tile)
                ? store.Value.tile : (Tile?)null;
        }

        CommandResult Order(World w, OrderTerrainWorkCommand order)
        {
            var job = order.Job;
            string error = Check(w, job);
            if (error != null) return CommandResult.Reject(error);
            Tile site = _orders[job].site;
            bool recovering = _waitingCargo.TryGetValue(job, out var cargo);
            var stage = !recovering && CostOf(job) > DeliveredMaterial(job) ? TerrainWorkStage.ToStore : TerrainWorkStage.ToSite;
            var target = recovering ? w.Map.NearestWalkable(cargo.tile) ?? cargo.tile : stage == TerrainWorkStage.ToStore ? Store(w).Value : site;
            var worker = Candidate(w);
            if (!MovementSystem.StartMove(w, worker, target)) return CommandResult.Reject("err.terrain_path");
            w.Outdoor?.ReleaseForOrder(worker.Id);
            Current = job;
            Site = site;
            Worker = worker.Id;
            Stage = stage;
            _collecting = recovering;
            if (worker.Action != null) worker.Action.Completed = true;
            w.Map.Seats.Release(worker.Id);
            worker.Activity = Activity.Idle;
            worker.BusyUntilTick = long.MaxValue;
            _command = w.CommandFact(order);
            _lastStep = Record(w, worker, "TerrainWorkOrdered", 0, Prerequisite(job));
            return CommandResult.Ok();
        }

        EntryId Prerequisite(TerrainJob job) => job switch
        {
            TerrainJob.ScoutCoast => _dockFact,
            TerrainJob.ReinforceCave => CaveClosed ? _collapseFact : _surveyFact,
            TerrainJob.MineCave => Reinforced ? _reinforcedFact : _surveyFact,
            _ => default
        };

        public void Tick(World w)
        {
            RefreshConditions(w);
            if (!Worker.HasValue) return;
            var worker = w.Characters.Get(Worker.Value);
            if (Stage == TerrainWorkStage.Away)
            {
                if (worker.Status != CharacterStatus.Away) { Stop(w, worker, "TerrainWorkInterrupted"); return; }
                if (w.Run.Phase == RunPhase.Life) ReturnFromVoyage(w, worker);
                return;
            }
            if (!Eligible(worker))
            {
                SetDown(w, worker);
                Stop(w, worker, "TerrainWorkInterrupted");
                return;
            }
            if (w.Run.Phase != RunPhase.Life) return;
            if (_collecting)
            {
                Recover(w, worker);
                return;
            }

            switch (Stage)
            {
                case TerrainWorkStage.ToStore:
                    AtStore(w, worker, false);
                    break;
                case TerrainWorkStage.ToSite:
                    if (!Reach(w, worker, Site)) break;
                    if (Current == TerrainJob.ScoutCoast) CompleteWork(w, worker);
                    else DeliverBuildingSupplies(w, worker);
                    break;
                case TerrainWorkStage.Working:
                    if (!Reach(w, worker, Site)) break;
                    worker.Activity = Activity.Working;
                    if (++Progress >= Required) CompleteWork(w, worker);
                    break;
                case TerrainWorkStage.Returning:
                    AtStore(w, worker, true);
                    break;
            }
        }

        bool Reach(World w, Character c, Tile target)
        {
            if (!c.Move.Moving && c.Position == target) return true;
            if (c.Move.Destination != target && !MovementSystem.StartMove(w, c, target))
            {
                SetDown(w, c);
                Stop(w, c, "TerrainWorkInterrupted");
            }
            return false;
        }

        void AtStore(World w, Character c, bool returning)
        {
            var store = Store(w);
            if (!store.HasValue)
            {
                SetDown(w, c);
                Stop(w, c, "TerrainWorkInterrupted");
                return;
            }
            if (!Reach(w, c, store.Value)) return;
            if (returning)
            {
                bool food = Current == TerrainJob.HaulFord;
                int amountDelivered = Load;
                c.Carrying = null;
                var delivery = Stop(w, c, food ? "FordCargoDelivered" : "CaveOreDelivered", amount: amountDelivered);
                w.Economy.Stockpile.ChangeForTerrainWork(food ? ItemIds.Food : ItemIds.Material, amountDelivered, delivery);
                return;
            }

            int needed = CostOf(Current.Value) - DeliveredMaterial(Current.Value);
            int amount = Math.Min(needed, Math.Min(w.Economy.Stockpile.Material, w.Haul.Capacity(w, ItemIds.Material)));
            if (amount <= 0) { Stop(w, c, "TerrainWorkInterrupted"); return; }
            _lastStep = Record(w, c, "TerrainMaterialPickedUp", amount);
            w.Economy.Stockpile.ChangeForTerrainWork(ItemIds.Material, -amount, _lastStep);
            Carry(w, c, ItemIds.Material, amount);
            Stage = TerrainWorkStage.ToSite;
            Reach(w, c, Site);
        }

        void Carry(World w, Character c, string item, int amount)
        {
            Load = amount;
            c.Carrying = new Cargo(item);
            c.Carrying.Lots.Add(new PileLot(Market.Fortress, amount, _lastStep, w.Clock.Tick));
        }

        void SetDown(World w, Character c)
        {
            if (Load <= 0 || c == null) return;
            var tile = w.Map.NearestWalkable(c.Position) ?? c.Position;
            _lastStep = Record(w, c, "TerrainCargoSetDown", Load);
            _waitingCargo[Current.Value] = (tile, Load, _lastStep);
            c.Carrying = null;
        }

        void Recover(World w, Character c)
        {
            var job = Current.Value;
            var cargo = _waitingCargo[job];
            var location = w.Map.NearestWalkable(cargo.tile) ?? cargo.tile;
            if (!Reach(w, c, location)) return;
            _lastStep = Record(w, c, "TerrainCargoRecovered", cargo.amount, cargo.fact);
            string item = job == TerrainJob.HaulFord ? ItemIds.Food : ItemIds.Material;
            Carry(w, c, item, cargo.amount);
            _waitingCargo.Remove(job);
            _collecting = false;
            Stage = ProducesCargo(job) ? TerrainWorkStage.Returning : TerrainWorkStage.ToSite;
        }

        void DeliverBuildingSupplies(World w, Character c)
        {
            var job = Current.Value;
            if (Load > 0)
            {
                _materialOnSite[job] = DeliveredMaterial(job) + Load;
                c.Carrying = null;
                _lastStep = Record(w, c, "TerrainMaterialDelivered", Load, MaterialFact(job));
                _materialFacts[job] = _lastStep;
                Load = 0;
            }
            Stage = DeliveredMaterial(job) < CostOf(job) ? TerrainWorkStage.ToStore : TerrainWorkStage.Working;
        }

        void CompleteWork(World w, Character c)
        {
            switch (Current.Value)
            {
                case TerrainJob.BuildDock:
                    _dockFact = Stop(w, c, "CoastDockBuilt", MaterialFact(TerrainJob.BuildDock));
                    break;
                case TerrainJob.ScoutCoast:
                    _lastStep = Record(w, c, "CoastDeparted", 0, _dockFact);
                    _returnDue = w.Clock.Tick + Required;
                    Progress = 0;
                    c.Status = CharacterStatus.Away;
                    Stage = TerrainWorkStage.Away;
                    break;
                case TerrainJob.SurveyCave:
                    _surveyFact = Stop(w, c, "CaveCracksObserved", amount: _caveMaterial);
                    break;
                case TerrainJob.ReinforceCave:
                    _reinforcedFact = Stop(w, c, CaveClosed ? "CaveReopened" : "CaveReinforced",
                        CaveClosed ? _collapseFact : MaterialFact(TerrainJob.ReinforceCave));
                    break;
                case TerrainJob.MineCave:
                    Mine(w, c);
                    break;
                case TerrainJob.HaulFord:
                    LoadCargo(w, c, ItemIds.Food);
                    break;
            }
        }

        void Mine(World w, Character c)
        {
            if (Reinforced || !_def.UnreinforcedCollapse) { LoadCargo(w, c, ItemIds.Material); return; }
            _lastStep = Record(w, c, "CaveMiningShookGallery", 0, _surveyFact);
            _collapseFact = Stop(w, c, "CAVE_GALLERY_CLOSED", _surveyFact);
        }

        void LoadCargo(World w, Character c, string item)
        {
            bool food = item == ItemIds.Food;
            int amount = Math.Min(food ? FordGoodsRemaining : _caveMaterial, w.Haul.Capacity(w, item));
            if (amount <= 0) { Stop(w, c, "TerrainWorkInterrupted"); return; }
            if (food) FordGoodsRemaining -= amount;
            else _caveMaterial -= amount;
            _lastStep = Record(w, c, food ? "FordCargoPickedUp" : "CaveOreMined", amount, food ? default : _reinforcedFact);
            Carry(w, c, item, amount);
            Stage = TerrainWorkStage.Returning;
            c.Activity = Activity.Idle;
            var store = Store(w);
            if (store.HasValue) Reach(w, c, store.Value);
        }

        void ReturnFromVoyage(World w, Character c)
        {
            Progress = (int)Math.Max(0, Required - Math.Max(0, _returnDue - w.Clock.Tick));
            if (w.Clock.Tick < _returnDue) return;
            if (WindHigh)
            {
                if (!_sailDelayed)
                {
                    _lastStep = Record(w, c, "COAST_RETURN_LATE", 0, _windFact);
                    _sailDelayed = true;
                }
                return;
            }
            if (!w.Map.Grid.IsWalkable(Site)) return;
            c.Status = CharacterStatus.Active;
            c.Position = Site;
            _lastStep = Record(w, c, "CoastReturned");
            AnchorageFound = true;
            Stop(w, c, "CoastAnchorageFound");
        }

        EntryId MaterialFact(TerrainJob job) => _materialFacts.TryGetValue(job, out var fact) ? fact : default;

        EntryId Stop(World w, Character c, string result, EntryId condition = default, int? amount = null)
        {
            var fact = Record(w, c, result, amount ?? Load, condition);
            if (c != null)
            {
                if (w.Run.Phase == RunPhase.Life) c.Move.Clear();
                c.Activity = Activity.Idle;
                if (c.BusyUntilTick == long.MaxValue) c.BusyUntilTick = -1;
            }
            Worker = null;
            Current = null;
            Site = default;
            Stage = TerrainWorkStage.None;
            Load = Progress = 0;
            _returnDue = 0;
            _sailDelayed = false;
            _command = _lastStep = _fordDiversion = default;
            _collecting = false;
            return fact;
        }

        void RefreshConditions(World w)
        {
            if (_orders.ContainsKey(TerrainJob.ScoutCoast))
            {
                bool high = IsHigh(w.Clock, _def.Wind);
                if (high != WindHigh || high && !_windFact.IsValid)
                {
                    WindHigh = high;
                    _windFact = Environment(w, high ? "CoastStrongWind" : "CoastWindCalmed", _windFact);
                }
            }
            if (!_orders.ContainsKey(TerrainJob.HaulFord)) return;
            bool water = IsHigh(w.Clock, _def.Water);
            if (water == WaterHigh && (!water || _waterFact.IsValid)) return;
            WaterHigh = water;
            _waterFact = Environment(w, water ? "FordWaterRose" : "FordWaterFell", _waterFact);
            w.Map.SetWaterObstacles(water ? _shallows : null);
            if (water) Flood(w);
        }

        internal void StepTaken(CharacterId who, Tile from, Tile to)
        {
            if (_shallows.Contains(to))
            {
                if (!_shallows.Contains(from)) _bankOfEntry[who] = from;
            }
            else _bankOfEntry.Remove(who);
        }

        void Flood(World w)
        {
            foreach (var c in w.Characters.Present())
            {
                if (c.Status != CharacterStatus.Active) continue;
                bool onShallows = _shallows.Contains(c.Position);
                bool enteringShallows = c.Move.Progress > 0f && c.Move.NextTile is Tile entering && _shallows.Contains(entering);
                bool fordWorker = c.Id == Worker && Current == TerrainJob.HaulFord;
                if (onShallows || enteringShallows)
                {
                    var previousTarget = c.Move.Destination;
                    c.Move.Clear();
                    if (onShallows)
                    {
                        Tile bank = _bankOfEntry.TryGetValue(c.Id, out var entry) ? entry : c.Position;
                        if (w.Map.NearestWalkable(bank, t => !w.Characters.Present().Any(other =>
                            other != c && other.Status == CharacterStatus.Active && other.Position == t)) is Tile refuge)
                            c.Position = refuge;
                    }
                    if (fordWorker)
                    {
                        RecordFordDiversion(w, c);
                        if (previousTarget is Tile retreatTarget) Reach(w, c, retreatTarget);
                    }
                    else
                    {
                        w.Log.Record(w.Clock.Tick, LogType.StateChange, "FordRetreated", _def.Importance, new[] { c.Id },
                            new[] { new CauseCandidate(_waterFact, CauseKind.Condition, 1f) },
                            textKey: "log.terrain.FordRetreated", textArgs: c.Name);
                        if (previousTarget is Tile target && !MovementSystem.StartMove(w, c, target) && c.Action != null)
                        {
                            c.Action.Completed = true;
                            c.Activity = Activity.Idle;
                            w.Map.Seats.Release(c.Id);
                        }
                    }
                    continue;
                }
                if (!fordWorker || c.Move.Destination is not Tile destination || !PathClosed(w, c)) continue;
                c.Move.Clear();
                RecordFordDiversion(w, c);
                Reach(w, c, destination);
            }
            _bankOfEntry.Clear();
        }

        void RecordFordDiversion(World w, Character c)
        {
            if (Stage == TerrainWorkStage.Returning && Load > 0 && !_fordDiversion.IsValid)
                _lastStep = _fordDiversion = Record(w, c, "FORD_CARGO_STRANDED", Load, _waterFact);
            else if (!_fordDiversion.IsValid)
                _lastStep = Record(w, c, "FordDetour", Load, _waterFact);
        }

        static bool PathClosed(World w, Character c)
        {
            Tile from = c.Position;
            for (int i = c.Move.Next; i < c.Move.Path.Count; i++)
            {
                Tile to = c.Move.Path[i];
                if (!w.Map.Grid.CanMove(from, to)) return true;
                from = to;
            }
            return false;
        }

        static bool IsHigh(SimClock clock, TerrainConditionDef condition) =>
            (clock.MinuteOfDay + SimClock.MinutesPerDay - condition.FromMinute) % SimClock.MinutesPerDay < condition.Duration;

        static long NextChange(SimClock clock, TerrainConditionDef condition)
        {
            int elapsed = (clock.MinuteOfDay + SimClock.MinutesPerDay - condition.FromMinute) % SimClock.MinutesPerDay;
            return clock.Tick + (elapsed < condition.Duration ? condition.Duration - elapsed : SimClock.MinutesPerDay - elapsed);
        }

        EntryId Environment(World w, string kind, EntryId previous) =>
            w.Log.Record(w.Clock.Tick, LogType.StateChange, kind, _def.Importance, null,
                new[] { new CauseCandidate(previous, CauseKind.Condition, 1f) },
                textKey: "log.terrain." + kind).Id;

        EntryId Record(World w, Character c, string kind, int amount = 0, EntryId condition = default)
        {
            var causes = new[] { new CauseCandidate(_command, CauseKind.Command, 1f),
                new CauseCandidate(_lastStep, CauseKind.Trigger, 1f), new CauseCandidate(condition, CauseKind.Condition, 1f) };
            return w.Log.Record(w.Clock.Tick, LogType.Economy, kind, _def.Importance, c == null ? null : new[] { c.Id }, causes,
                textKey: "log.terrain." + kind, textArgs: new[] { c?.Name ?? "", amount.ToString(CultureInfo.InvariantCulture) }).Id;
        }

        internal void AppendHash(StringBuilder sb)
        {
            sb.Append("terrain work ").Append(Current).Append(' ').Append(Worker?.Value).Append(' ').Append(Stage).Append(' ')
                .Append(Site).Append(' ').Append(Progress).Append(' ').Append(Load).Append(' ').Append(_returnDue).Append(' ')
                .Append(_sailDelayed).Append(' ').Append(_command.Value).Append(' ').Append(_lastStep.Value).Append(' ')
                .Append(_dockFact.Value).Append(' ').Append(AnchorageFound).Append(' ').Append(_surveyFact.Value).Append(' ')
                .Append(_reinforcedFact.Value).Append(' ').Append(_collapseFact.Value).Append(' ').Append(_caveMaterial).Append(' ')
                .Append(FordGoodsRemaining).Append(' ').Append(WaterHigh).Append(' ').Append(_waterFact.Value).Append(' ')
                .Append(WindHigh).Append(' ').Append(_windFact.Value).Append(' ').Append(_fordDiversion.Value)
                .Append(' ').Append(_collecting).Append('\n');
            foreach (var pending in _waitingCargo.OrderBy(p => p.Key))
                sb.Append("terrain pending cargo ").Append(pending.Key).Append(' ').Append(pending.Value.tile)
                    .Append(' ').Append(pending.Value.amount).Append(' ').Append(pending.Value.fact.Value).Append('\n');
            foreach (var bank in _bankOfEntry.OrderBy(p => p.Key.Value))
                sb.Append("terrain ford bank ").Append(bank.Key.Value).Append(' ').Append(bank.Value).Append('\n');
            foreach (var job in Options)
                sb.Append("terrain supplies ").Append(job).Append(' ').Append(DeliveredMaterial(job)).Append(' ')
                    .Append(MaterialFact(job).Value).Append('\n');
        }
    }
}
