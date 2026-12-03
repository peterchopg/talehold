using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Economy
{
    public enum FarmWork { Till, Plant, Water, Harvest }
    public enum FarmSoil { Fallow, Tilled, Planted, Stubble, Withered }

    public readonly struct FarmTask
    {
        public readonly FarmWork Work;
        public readonly Tile Plot;
        public readonly Tile Stand;
        public readonly string Crop;

        public FarmTask(FarmWork work, Tile plot, Tile stand, string crop)
        {
            Work = work;
            Plot = plot;
            Stand = stand;
            Crop = crop;
        }
    }

    public sealed class FarmPlot
    {
        public FarmSoil Soil { get; internal set; }
        public string Crop { get; internal set; }
        public int Growth { get; internal set; }
        public int Moisture { get; internal set; }
        public EntryId LastFact { get; internal set; }
    }

    public sealed class FarmWorked : SimEvent
    {
        public FarmTask Task { get; }
        public FarmWorked(FarmTask task) => Task = task;
    }

    public sealed class SetFarmPreferenceCommand : Command
    {
        public string Crop { get; }
        public SetFarmPreferenceCommand(string crop) => Crop = crop ?? "";
    }

    /// <summary>
    /// 밭과 농부의 결정 (13.5.1). 밭 상태와 씨앗 재고는 요새가 갖고, 작업은 그 칸에서 끝까지 마쳤을 때만 밭을 바꾼다.
    /// 수치는 economy.json farm, 밭 칸은 furniture.json의 plot 가구.
    /// </summary>
    public sealed class FarmSystem : ITickSystem
    {
        const string ActivityId = nameof(Activity.Working);
        const string WitheredKind = "Withered";
        readonly GameData _data;
        readonly FarmBalance _b;
        /// <summary>농장 시설 ID (economy.json farm.facility).</summary>
        public string Place => _b.Facility;
        readonly SortedDictionary<string, CropDef> _crops = new SortedDictionary<string, CropDef>(StringComparer.Ordinal);
        readonly SortedDictionary<string, int> _seeds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<Tile, FarmPlot> _plots = new Dictionary<Tile, FarmPlot>();
        public IReadOnlyDictionary<Tile, FarmPlot> Plots => _plots;
        public IReadOnlyDictionary<string, int> Seeds => _seeds;
        public string PreferredCrop { get; private set; } = "";
        public EntryId PreferenceFact { get; private set; }

        public FarmSystem(GameData data)
        {
            _data = data;
            _b = data.Economy.Farm;
            foreach (var crop in data.Economy.Crops)
            {
                _crops.Add(crop.Id, crop);
                _seeds.Add(crop.Id, crop.StartSeeds);
            }
        }

        internal void Register(World world) => world.Commands.Register<SetFarmPreferenceCommand>((w, cmd) =>
        {
            if (w.Run.Phase != RunPhase.Life) return CommandResult.Reject("err.wrong_phase");
            if (cmd.Crop != "" && !_crops.ContainsKey(cmd.Crop)) return CommandResult.Reject("err.farm_crop");
            PreferredCrop = cmd.Crop;
            PreferenceFact = w.CommandFact(cmd);
            return CommandResult.Ok();
        });

        internal bool IsFarmer(Character c) => _data.Job(c.JobId ?? JobKinds.None)?.Workplace == Place;
        bool IsPlotSeat(Seat s) => s.Serves(Place, ActivityId) && (_data.FurnitureType(s.Furniture)?.Plot ?? false);
        Tile Offset(World w) => w.Map.Facilities.Find(Place).Offset;
        /// <summary>밭 키의 지금 지도 칸(시설 이동 반영). 보기용 (21.5 묶음 2).</summary>
        public Tile PlotTile(World w, Tile key) { var o = Offset(w); return new Tile(key.X + o.X, key.Y + o.Y); }
        /// <summary>밭 키: 자리가 바라보는 칸(밭고랑)을 시설 기준 좌표로. 시설이 옮겨도 밭이 이어진다.</summary>
        static Tile Key(Seat s, Tile offset) =>
            new Tile(s.Tile.X + s.Facing.X - offset.X, s.Tile.Y + s.Facing.Y - offset.Y);
        bool Open(World w) =>
            !w.DamagedFacilities.Contains(Place) && w.Map.Facilities.IsOperating(Place);

        public FarmPlot PlotAt(World world, Tile cropTile)
        {
            var shift = Offset(world);
            _plots.TryGetValue(new Tile(cropTile.X - shift.X, cropTile.Y - shift.Y), out var plot);
            return plot;
        }

        /// <summary>빠른 시험 장면(RunOptions.TestWorkTicks)에서는 생장·수분 시간을 testClockDivisor로 나눈다.</summary>
        int ClockMinutes(World w, int normal) => w.Options.TestWorkTicks > 0 ? Math.Max(1, normal / Math.Max(1, _b.TestClockDivisor)) : normal;
        /// <summary>협업 계수를 주는 수동 상호작용 시스템 (05 5.4). NewRun이 만든 뒤 넣는다. 없으면 1.</summary>
        public Social.PassiveInteractionSystem Collaboration { get; set; }

        public int WorkMinutes(World w, Character worker, int normal)
        {
            if (w.Options.TestWorkTicks > 0) return w.Options.TestWorkTicks;
            var (skill, facility, collab, fatigue) = WorkFactors(w, worker);
            float efficiency = Math.Max(_b.MinEfficiency, skill * facility * collab * fatigue);
            return Math.Max(1, (int)Math.Ceiling(normal / efficiency));
        }

        public (float Skill, float Facility, float Collaboration, float Fatigue) WorkFactors(World w, Character worker)
        {
            var production = _data.Economy.Production;
            var job = _data.Job(worker.JobId);
            float skill = production.SkillFactorBase + (worker.Skill(job.Skill)?.Level ?? 0) * production.SkillFactorPerLevel;
            float collab = Collaboration?.CollaborationFactor(w, worker) ?? 1f; // 밭도 함께 일하는 사람의 관계와 피로가 닿는다 (13.5 2026-12-01)
            return (skill, ProductionSystem.FacilityFactor(w, job), collab, ProductionSystem.FatigueFactor(production, worker));
        }

        public int GrowthMinutes(World w, FarmPlot plot) => ClockMinutes(w, _crops[plot.Crop].GrowthMinutes);

        public float GrowthFraction(World w, FarmPlot plot) =>
            plot?.Crop != null ? Math.Min(1f, (float)plot.Growth / GrowthMinutes(w, plot)) : 0f;

        public void Tick(World w)
        {
            if (w.Economy == null) return;
            var offset = Offset(w);
            foreach (var seat in w.Map.Seats.All)
                if (IsPlotSeat(seat) && !_plots.ContainsKey(Key(seat, offset)))
                    _plots.Add(Key(seat, offset), new FarmPlot());

            // 밭은 시설 배치에 붙는다. 시설이 옮겨도 지워지지 않는다. 처리 순서는 칸 y, x (08 8.5)
            foreach (var kv in _plots.OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X))
            {
                var plot = kv.Value;
                if (plot.Soil != FarmSoil.Planted) continue;
                var crop = _crops[plot.Crop];
                if (w.Clock.Day > crop.LastGrowingDay)
                {
                    plot.Soil = FarmSoil.Withered;
                    Record(w, null, kv.Key, plot, WitheredKind, crop.Id, "farm.cause.season");
                }
                else if (plot.Moisture > 0 && GrowthFraction(w, plot) < 1f)
                {
                    plot.Moisture--;
                    plot.Growth++;
                }
            }
        }

        bool CanPlant(World w, CropDef crop) => _seeds[crop.Id] > 0 &&
            w.Clock.Day >= crop.PlantFromDay && w.Clock.Day <= crop.PlantThroughDay &&
            ((long)crop.LastGrowingDay * SimClock.MinutesPerDay - w.Clock.Tick) > ClockMinutes(w, crop.GrowthMinutes);

        bool Allows(World w, FarmPlot plot, FarmTask task) => task.Work switch
        {
            FarmWork.Till => plot.Soil == FarmSoil.Fallow || plot.Soil == FarmSoil.Stubble || plot.Soil == FarmSoil.Withered,
            FarmWork.Plant => plot.Soil == FarmSoil.Tilled && CanPlant(w, _crops[task.Crop]),
            FarmWork.Water => plot.Soil == FarmSoil.Planted && GrowthFraction(w, plot) < 1f &&
                plot.Moisture <= ClockMinutes(w, _crops[plot.Crop].MoistMinutes) * _b.WaterBelowFraction,
            FarmWork.Harvest => plot.Soil == FarmSoil.Planted && GrowthFraction(w, plot) >= 1f,
            _ => false,
        };

        internal (FarmTask? task, List<ScoreFactor> factors) Plan(World w, Character worker, FarmWork work)
        {
            if (!IsFarmer(worker) || !Open(w)) return (null, null);
            if (work == FarmWork.Harvest && w.Haul != null && w.Haul.Full(w, Place)) return (null, null); // 더미가 차면 수확하지 않는다 (20.4)
            int residentCount = w.Characters.All.Count(c => c.Status == CharacterStatus.Active);
            int food = w.Economy.Stockpile.Food + w.Economy.Market.Stock(ItemIds.Food);
            bool lowFood = food < Math.Max(1, residentCount * _data.Economy.MealsPerDay);
            FarmTask? best = null;
            List<ScoreFactor> bestFactors = null;
            float bestScore = float.MinValue;
            var offset = Offset(w);
            // 걷는 비용 지도를 한 번만 만든다 (15.3 자리 고르기와 같은 방식). 걸어서 닿지 않는 밭은 후보가 아니다.
            int[] field = w.Map.Pathfinder.CostField(worker.Position);
            var grid = w.Map.Grid;
            foreach (var seat in w.Map.Seats.All)
            {
                if (!IsPlotSeat(seat) || (seat.Occupant.HasValue && seat.Occupant != worker.Id) ||
                    !_plots.TryGetValue(Key(seat, offset), out var plot)) continue;
                if (work == FarmWork.Plant)
                {
                    foreach (var crop in _crops.Values) Consider(crop.Id);
                }
                else Consider(plot.Crop);

                void Consider(string cropId)
                {
                    var task = new FarmTask(work, Key(seat, offset), seat.Tile, cropId);
                    if (!Allows(w, plot, task)) return;
                    if (!grid.InBounds(seat.Tile)) return;
                    int cost = field[grid.Index(seat.Tile)];
                    if (cost < 0) return;
                    float steps = cost / (float)Pathfinder.StraightCost;
                    float proximity = -Math.Min(_b.ProximityCapTiles, steps) * _b.ProximityWeight;
                    string label = "farm.cause.preparation";
                    float priority = 0;
                    switch (work)
                    {
                        case FarmWork.Till:
                            // 빈 밭도 개간해 전체 부지를 활용한다. 가까운 수확 뒤 고랑만 반복하지 않는다.
                            if (plot.Soil == FarmSoil.Fallow)
                            {
                                label = "farm.cause.fallow";
                                priority = _b.TillFallowBonus;
                            }
                            break;
                        case FarmWork.Plant:
                            var crop = _crops[cropId];
                            label = lowFood ? "farm.cause.quick" : "farm.cause.yield";
                            priority = lowFood ? _b.PlantQuickBase - crop.GrowthMinutes / _b.PlantQuickGrowthMinutesPerPoint : crop.Yield * _b.PlantYieldWeight;
                            break;
                        case FarmWork.Water:
                            label = "farm.cause.dry";
                            priority = plot.Moisture == 0 ? _b.WaterDry : _b.WaterLow;
                            break;
                        case FarmWork.Harvest:
                            label = lowFood ? "farm.cause.needFood" : "farm.cause.ready";
                            priority = lowFood ? _b.HarvestNeedFood : _b.HarvestReady;
                            if (w.Clock.Day == _crops[cropId].LastGrowingDay) priority += _b.HarvestLastDayBonus;
                            break;
                    }
                    float preference = work == FarmWork.Plant && cropId == PreferredCrop ? _b.PreferenceBonus : 0f;
                    float score = priority + proximity + preference;
                    if (score <= bestScore) return;
                    best = task;
                    bestScore = score;
                    bestFactors = new List<ScoreFactor>
                    {
                        new ScoreFactor(FactorKind.Consideration, label, priority, cropId),
                        new ScoreFactor(FactorKind.Consideration, "farm.cause.distance", proximity, seat.Tile.ToString())
                    };
                    if (preference > 0f)
                        bestFactors.Add(new ScoreFactor(FactorKind.Order, "farm.cause.preference", preference, cropId,
                            new SourceRef(SourceType.Command, worker.Id.Value, PreferenceFact.Value)));
                }
            }
            return (best, bestFactors);
        }

        internal bool CanContinue(World w, Character worker, FarmTask task)
        {
            var seat = w.Map.Seats.Of(worker.Id);
            return IsFarmer(worker) && Open(w) && seat != null && seat.Tile == task.Stand &&
                IsPlotSeat(seat) && Key(seat, Offset(w)) == task.Plot &&
                _plots.TryGetValue(task.Plot, out var plot) && Allows(w, plot, task);
        }

        internal void Complete(World w, Character worker, FarmTask task)
        {
            if (worker.Position != task.Stand || !CanContinue(w, worker, task)) return;
            var plot = _plots[task.Plot];
            string cropId = task.Crop;
            int yield = 0;
            switch (task.Work)
            {
                case FarmWork.Till:
                    plot.Soil = FarmSoil.Tilled;
                    plot.Crop = null;
                    plot.Growth = plot.Moisture = 0;
                    break;
                case FarmWork.Plant:
                    _seeds[cropId]--;
                    plot.Soil = FarmSoil.Planted;
                    plot.Crop = cropId;
                    break;
                case FarmWork.Water:
                    plot.Moisture = ClockMinutes(w, _crops[plot.Crop].MoistMinutes);
                    break;
                case FarmWork.Harvest:
                    var crop = _crops[plot.Crop];
                    yield = crop.Yield;
                    // 더미가 있으면 기록 뒤 더미에 쌓는다(20.4 2단계), 없으면 곧장 시장 입고
                    if (w.Haul == null || !HaulSystem.PileOf(w, Place).HasValue) w.Economy.Market.Deposit(w, worker.Id, ItemIds.Food, yield);
                    _seeds[plot.Crop] += crop.ReturnSeeds;
                    plot.Soil = FarmSoil.Stubble;
                    plot.Growth = plot.Moisture = 0;
                    w.Raise(new ProductionDeposited(worker.Id, Place, ItemIds.Food, task.Stand));
                    break;
            }
            var factors = worker.Traces?.Latest?.Chosen.Factors;
            string reason = factors?.FirstOrDefault(f => f.LabelKey?.StartsWith("farm.cause.", StringComparison.Ordinal) == true).LabelKey;
            var policy = factors?.FirstOrDefault(f => f.Ref.Type == SourceType.Command).Ref;
            Record(w, worker, task.Plot, plot, task.Work.ToString(), cropId, reason, yield, policy);
            if (task.Work == FarmWork.Harvest && yield > 0) w.Haul?.Add(w, Place, worker.Id, yield, plot.LastFact); // 원인 = 수확 사실
            w.Raise(new FarmWorked(task));
        }

        void Record(World w, Character worker, Tile key, FarmPlot plot, string work, string crop, string reason,
            int yield = 0, SourceRef? policy = null)
        {
            var causes = new List<CauseCandidate>();
            if (plot.LastFact.Value != 0) causes.Add(new CauseCandidate(plot.LastFact, CauseKind.Condition, _b.PreviousCauseWeight, "farm.cause.previous"));
            if (policy is SourceRef order && order.Type == SourceType.Command)
                causes.Add(new CauseCandidate(new EntryId(order.Key), CauseKind.Command, _b.PreferenceCauseWeight, "farm.cause.preference"));
            var shift = Offset(w);
            var at = new Tile(key.X + shift.X, key.Y + shift.Y);
            var entry = w.Log.Record(w.Clock.Tick, LogType.Economy, "Farm" + work, work == nameof(FarmWork.Harvest) || work == WitheredKind ? _b.HarvestImportance : _b.WorkImportance,
                worker == null ? Array.Empty<CharacterId>() : new[] { worker.Id }, causes,
                textKey: "log.farm." + work, textArgs: new[] { worker?.Name ?? "", at.ToString(),
                    crop == null ? "" : _data.Strings.Get("farm.crop." + crop),
                    reason == null ? "" : _data.Strings.Get(reason), yield.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            plot.LastFact = entry.Id;
        }
    }
}
