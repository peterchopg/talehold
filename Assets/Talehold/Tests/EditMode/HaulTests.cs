using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Save;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>수확 더미와 나르기 (20.4 2단계): 더미 쌓기·정원, 계획, 집기·입고, 실행, 하루 흐름.</summary>
    public class HaulTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
            // These tests isolate the original material-hauling rules.
            _data.Economy.OutdoorGathering.FruitTreeEvery = 0;
            _data.Economy.OutdoorGathering.FruitMarketTarget = 0;
        }

        static World NewWorld() => ClassicRun.Create(_data, 7UL, "first_winter", RunPhase.Life);
        static ActionDef Haul => _data.Actions.Find(a => a.Id == "L16_Haul");
        static int MarketFood(World w) => w.Economy.Market.Stock(ItemIds.Food);

        [TestCase(false)]
        [TestCase(true)]
        public void TimberContractPaysOnlyDeliveredWoodAndReplays(bool cancelSecondLoad)
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life,
                options: new RunOptions { PrebuiltFacilities = new[] { "storehouse" } });
            var area = w.Outdoor.Areas.First(a => w.Outdoor.RemainingTimberInArea(w, a.Id) >= 3);
            int stock = w.Economy.Stockpile.Material;
            const int quantity = 3, price = 10;
            w.Enqueue(new PostTimberContractCommand(area.Id, quantity, price));
            w.Tick();
            var contract = w.Outdoor.Contract;
            Assert.NotNull(contract);
            Assert.AreEqual(quantity * price, contract.Escrow);
            Assert.IsTrue(w.Economy.Conserved(w));
            for (int i = 0; i < SimClock.MinutesPerDay && !contract.Worker.HasValue; i++) w.Tick();
            Assert.IsTrue(contract.Worker.HasValue);
            var firstWorkAction = w.Characters.Get(contract.Worker.Value).Action;
            for (int i = 0; i < SimClock.MinutesPerDay && contract.Delivered == 0; i++) w.Tick();
            Assert.Greater(contract.Delivered, 0);
            Assert.AreEqual(TimberContractStatus.Accepted, contract.Status);
            if (w.Outdoor.ContractTrip)
                Assert.AreNotSame(firstWorkAction, w.Characters.Get(contract.Worker.Value).Action,
                    "Another trip requires a fresh work decision.");
            Assert.AreEqual(StateHasher.HashText(w), StateHasher.HashText(SaveBuilder.Load(_data, SaveBuilder.Build(w, _data))));
            for (int i = 0; i < 2 * SimClock.MinutesPerDay && !(w.Outdoor.ContractTrip && w.Outdoor.Returning && contract.Delivered > 0); i++)
                w.Tick();
            Assert.IsTrue(w.Outdoor.ContractTrip && w.Outdoor.Returning);
            Assert.AreEqual(MapScenery.TreeKind, w.Outdoor.Kind);
            Assert.AreEqual(stock + contract.Delivered, w.Economy.Stockpile.Material);
            Assert.AreEqual(contract.Remaining * price, contract.Escrow);
            Assert.AreEqual(StateHasher.HashText(w), StateHasher.HashText(SaveBuilder.Load(_data, SaveBuilder.Build(w, _data))));
            var worker = w.Characters.Get(contract.Worker.Value);
            int purse = worker.Wallet.Balance, balance = w.Economy.Treasury.Balance;
            int paid = contract.Delivered, escrow = contract.Escrow;
            if (cancelSecondLoad) w.Enqueue(new CancelTimberContractCommand());
            for (int i = 0; i < SimClock.MinutesPerDay && contract.Active; i++) w.Tick();
            Assert.AreEqual(cancelSecondLoad ? TimberContractStatus.Cancelled : TimberContractStatus.Completed, contract.Status);
            Assert.AreEqual(cancelSecondLoad ? paid : quantity, contract.Delivered);
            Assert.AreEqual(stock + contract.Delivered, w.Economy.Stockpile.Material);
            Assert.Zero(contract.Escrow);
            Assert.IsTrue(w.Economy.Conserved(w));
            if (cancelSecondLoad) Assert.AreEqual(balance + escrow, w.Economy.Treasury.Balance);
            else Assert.AreEqual(purse + escrow, worker.Wallet.Balance);
        }

        [Test]
        public void StoneCommissionMinesTheSelectedAreaAndPaysOnDelivery()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life,
                options: new RunOptions { PrebuiltFacilities = new[] { "storehouse" } });
            var area = w.Outdoor.Areas.First(a => w.Outdoor.AvailableForContract(w, a.Id, MapScenery.RockKind) > 0);
            w.Enqueue(new PostTimberContractCommand(area.Id, 1, 25, MapScenery.RockKind));
            w.Tick();
            var c = w.Outdoor.Contract;
            Assert.AreEqual(MapScenery.RockKind, c.Kind);
            bool mining = false;
            for (int i = 0; i < 2 * SimClock.MinutesPerDay && c.Active; i++)
            {
                if (w.Outdoor.ContractTrip && w.Outdoor.Kind == MapScenery.RockKind) mining = true;
                w.Tick();
            }
            Assert.IsTrue(mining);
            Assert.AreEqual(TimberContractStatus.Completed, c.Status);
            Assert.AreEqual(1, c.Delivered);
            Assert.Zero(c.Escrow);
            Assert.AreEqual(StateHasher.HashText(w), StateHasher.HashText(SaveBuilder.Load(_data, SaveBuilder.Build(w, _data))));
        }

        [Test]
        public void UnattractiveTimberOfferCanBeWithdrawnWithoutPhantomGoods()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life,
                options: new RunOptions { PrebuiltFacilities = new[] { "storehouse" } });
            var area = w.Outdoor.Areas.First(a => w.Outdoor.RemainingTimberInArea(w, a.Id) > 0);
            int balance = w.Economy.Treasury.Balance, stock = w.Economy.Stockpile.Material;
            w.Enqueue(new PostTimberContractCommand(area.Id, 1, 1));
            w.Tick();
            Assert.AreEqual(TimberContractStatus.Waiting, w.Outdoor.Contract.Status);
            Assert.AreEqual("err.contract_price", w.Outdoor.ContractWaitingReason(w));
            Assert.AreEqual(balance - 1, w.Economy.Treasury.Balance);
            w.Enqueue(new CancelTimberContractCommand());
            w.Enqueue(new CancelTimberContractCommand());
            w.Tick();
            Assert.AreEqual(balance, w.Economy.Treasury.Balance);
            Assert.AreEqual(stock, w.Economy.Stockpile.Material);
            Assert.IsTrue(w.Economy.Conserved(w));
        }

        [TestCase("tree", false)]
        [TestCase("tree", true)]
        [TestCase("rock", false)]
        [TestCase("rock", true)]
        public void OutdoorGatheringCrossesGateAndCreditsOnlyOnArrival(string kind, bool hasStore)
        {
            var facilities = hasStore ? new[] { "storehouse" } : new string[0];
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life,
                options: new RunOptions { PrebuiltFacilities = facilities });
            var target = kind == "rock" ? new Tile(36, 62) : new Tile(30, 63);
            int startingMaterial = w.Economy.Stockpile.Material;
            Assert.AreEqual(kind, w.Map.ResourceAt(target));
            w.Enqueue(new OrderOutdoorGatherCommand(target));
            w.Tick();
            Assert.IsTrue(w.Outdoor.Worker.HasValue);
            var worker = w.Characters.Get(w.Outdoor.Worker.Value);
            var gate = w.Map.Def.GatePassage.Select(Tile.From).ToArray();
            bool crossedGate = false, worked = false, returned = false, arrivedLoaded = false;
            var home = OutdoorGathering.Dropoff(w).Value;
            for (int ticks = 0; ticks < SimClock.MinutesPerDay && w.Outdoor.Trips.Count == 0; ticks++)
            {
                w.Tick();
                crossedGate |= gate.Contains(worker.Position);
                if (w.Outdoor.IsWorking(worker))
                {
                    worked = true;
                    Assert.IsTrue(OutdoorGathering.IsExterior(w.Map, worker.Position));
                }
                if (w.Outdoor.Trips.Count > 0) break;
                if (!w.Outdoor.Returning) continue;
                Assert.IsNull(w.Map.ResourceAt(target));
                Assert.AreEqual(startingMaterial, w.Economy.Stockpile.Material);
                arrivedLoaded |= worker.Position == home;
                if (!returned)
                {
                    var replay = SaveBuilder.Load(_data, SaveBuilder.Build(w, _data));
                    Assert.AreEqual(StateHasher.HashText(w), StateHasher.HashText(replay));
                }
                returned = true;
            }
            Assert.IsTrue(crossedGate && worked && returned);
            Assert.AreEqual(1, w.Outdoor.Trips.Count);
            Assert.AreEqual(startingMaterial, w.Economy.Stockpile.Material);
            Assert.AreEqual(_data.Economy.ClearingMaterial(kind), w.Economy.Market.Lots
                .Single(l => l.Owner == worker.Id && l.Item == ItemIds.Material && l.DepositTick == w.Outdoor.Trips[0].DeliveredAt).Quantity);
            Assert.IsTrue(arrivedLoaded, "the load physically reached its drop-off before delivery");
        }

        [Test]
        public void AutonomousFruitGathererKeepsTreeStandingAndConsignsOnlyActualLoad()
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            var w = NewRun.Create(data, 41UL, "first_winter", RunPhase.Life,
                options: new RunOptions { PrebuiltFacilities = new[] { "storehouse" } });
            Assert.Contains(ItemIds.Fruit, w.Outdoor.OrderableGoods(w).ToList());
            Assert.IsTrue(w.Map.Def.Trees.Any(p => w.Outdoor.FruitAt(w, p.Tile) > 0));
            GatheringWork trip = null;
            for (int i = 0; i < SimClock.MinutesPerDay && trip == null; i++)
            {
                w.Tick();
                trip = w.Outdoor.Active.FirstOrDefault(job => job.Kind == OutdoorGathering.FruitKind && job.Returning);
            }
            Assert.NotNull(trip, "a gatherer should choose fruit autonomously");
            int initialFruit = data.Economy.OutdoorGathering.FruitYield;
            Assert.Greater(trip.Load, 0);
            Assert.LessOrEqual(trip.Load, w.Haul.Capacity(w, ItemIds.Fruit));
            Assert.AreEqual(initialFruit - trip.Load, w.Outdoor.FruitAt(w, trip.Resource));
            Assert.AreEqual(MapScenery.TreeKind, w.Map.ResourceAt(trip.Resource));
            Assert.IsFalse(w.Map.ClearedResources.Contains(trip.Resource));
            Assert.IsFalse(w.Economy.Market.Lots.Any(l => l.Owner == trip.Worker && l.Item == ItemIds.Fruit));
            var replay = SaveBuilder.Load(data, SaveBuilder.Build(w, data));
            Assert.AreEqual(StateHasher.HashText(w), StateHasher.HashText(replay));
            bool deposited = false;
            w.Log.Recorded += fact =>
            {
                if (fact.SubType == "OutdoorGatherConsigned" && fact.Actors.Contains(trip.Worker))
                    deposited |= w.Economy.Market.Lots.Any(l => l.Item == ItemIds.Fruit && l.Owner == trip.Worker &&
                        l.DepositTick == w.Clock.Tick && l.Quantity == trip.Load);
            };
            for (int i = 0; i < SimClock.MinutesPerDay && !deposited; i++) { w.Tick(); replay.Tick(); }
            Assert.IsTrue(deposited, "fruit must physically arrive at the store before consignment");
            Assert.IsTrue(w.Outdoor.Trips.Any(t => t.Item == ItemIds.Fruit && t.Amount == trip.Load));
            Assert.AreEqual(MapScenery.TreeKind, w.Map.ResourceAt(trip.Resource));
            Assert.AreEqual(StateHasher.HashText(w), StateHasher.HashText(replay));
        }

        [Test]
        public void OrdinaryWorkGathersOutsideAndHonoursAnAreaChosenInTransit()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life,
                options: new RunOptions { PrebuiltFacilities = new[] { "storehouse" } });
            for (int i = 0; i < SimClock.MinutesPerDay && !w.Outdoor.Returning; i++) w.Tick();
            Assert.IsTrue(w.Outdoor.Returning, "ordinary work must produce an actual carried load");
            Assert.IsNull(w.Map.ResourceAt(w.Outdoor.Resource));
            var area = w.Outdoor.Areas.First(a => a.Id != w.Outdoor.AreaId && w.Outdoor.RemainingInArea(w, a.Id) > 0);
            var owner = w.Outdoor.Worker.Value;
            long changed = w.Clock.Tick;
            int load = w.Outdoor.WorkOf(owner).Load;
            int stockBefore = w.Economy.Stockpile.Material;
            Assert.Greater(w.Outdoor.Active.Count(), 1);
            var cutting = w.Outdoor.Active.Where(job => !job.Returning).ToArray();
            Assert.AreEqual(cutting.Length, cutting.Select(job => job.Resource).Distinct().Count());
            Assert.AreEqual(StateHasher.HashText(w), StateHasher.HashText(SaveBuilder.Load(_data, SaveBuilder.Build(w, _data))));
            w.Enqueue(new SetGatherAreaCommand(area.Id));
            w.Tick();
            Assert.AreEqual(area.Id, w.Outdoor.PreferredArea);
            for (int i = 0; i < 2 * SimClock.MinutesPerDay && !w.Outdoor.Trips.Any(t => t.DeliveredAt - t.Minutes > changed); i++) w.Tick();
            Assert.IsTrue(w.Economy.Market.Lots.Any(lot => lot.Owner == owner && lot.Item == ItemIds.Material &&
                lot.Quantity == load && lot.DepositTick >= changed));
            Assert.AreEqual(stockBefore, w.Economy.Stockpile.Material);
            var later = w.Outdoor.Trips.Where(t => t.DeliveredAt - t.Minutes > changed).ToArray();
            Assert.IsNotEmpty(later);
            Assert.IsTrue(later.All(t => t.AreaId == area.Id && t.InboundTiles > 0));
            Assert.AreEqual(StateHasher.HashText(w), StateHasher.HashText(SaveBuilder.Load(_data, SaveBuilder.Build(w, _data))));
        }

        [TestCase("tree", 30, 63)]
        [TestCase("rock", 36, 62)]
        public void FindsEnterUsableStockWithTheDelivery(string kind, int x, int y)
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            data.Economy.OutdoorGathering.FruitTreeEvery = 0;
            data.Economy.OutdoorGathering.FruitMarketTarget = 0;
            data.Economy.OutdoorGathering.SoundTimberChance = data.Economy.OutdoorGathering.RockHerbChance = 1;
            var w = NewRun.Create(data, 41UL, "first_winter", RunPhase.Life,
                options: new RunOptions { PrebuiltFacilities = new[] { "storehouse" } });
            w.Enqueue(new OrderOutdoorGatherCommand(new Tile(x, y)));
            for (int i = 0; i < SimClock.MinutesPerDay && !w.Outdoor.Returning; i++) w.Tick();
            Assert.IsTrue(w.Outdoor.Returning);
            Assert.AreEqual(0, w.Timber.Stock + w.Timber.HerbStock);
            for (int i = 0; i < SimClock.MinutesPerDay && w.Outdoor.Trips.Count == 0; i++) w.Tick();
            Assert.AreEqual(1, kind == MapScenery.TreeKind ? w.Timber.Stock : w.Timber.HerbStock);
        }

        [TestCase(0f)]
        [TestCase(1f)]
        public void TimberSearchReplaysAndOnlyDeliveredTimberImprovesHauling(float chance)
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            data.Economy.TimberSearch.Minutes = 4;
            data.Economy.TimberSearch.Chance = chance;
            var w = NewRun.Create(data, 41UL, "first_winter", RunPhase.Life,
                options: new RunOptions { PrebuiltFacilities = new[] { "farm", "storehouse" } });
            if (!w.Characters.Present().Any(c => c.JobId == "gatherer"))
            {
                w.Enqueue(new AssignJobCommand(w.Characters.All[0].Id, "gatherer"));
                w.Tick();
            }

            w.Enqueue(new OrderTimberSearchCommand());
            w.Tick();
            Assert.IsTrue(w.Timber.Worker.HasValue);
            int baseFood = w.Haul.Capacity(w, ItemIds.Food);
            int baseMaterial = w.Haul.Capacity(w, ItemIds.Material);
            bool inTransit = false;
            for (int i = 0; i < 3 * SimClock.MinutesPerDay && w.Timber.Worker.HasValue; i++)
            {
                w.Tick();
                if (!w.Timber.Returning) continue;
                inTransit = true;
                Assert.AreEqual(0, w.Timber.Stock, "운반 중인 목재는 창고 재고가 아니다");
            }
            Assert.IsFalse(w.Timber.Worker.HasValue, "탐색과 운반이 끝난다");
            Assert.AreEqual(chance > 0, inTransit);
            Assert.AreEqual((int)chance, w.Timber.Stock);
            w.Enqueue(new ImproveHaulToolsCommand());
            w.Tick();
            Assert.AreEqual(chance > 0, w.Timber.Improved);
            Assert.AreEqual(0, w.Timber.Stock);
            Assert.AreEqual(baseFood + (int)chance * data.Economy.TimberSearch.FoodBonus, w.Haul.Capacity(w, ItemIds.Food));
            Assert.AreEqual(baseMaterial + (int)chance * data.Economy.TimberSearch.MaterialBonus, w.Haul.Capacity(w, ItemIds.Material));
            var replay = SaveBuilder.Load(data, SaveBuilder.Build(w, data));
            Assert.AreEqual(StateHasher.HashText(w), StateHasher.HashText(replay));

            var hauler = w.Characters.Present().First(c => c.Carrying == null);
            w.Haul.Add(w, "farm", hauler.Id, baseFood + data.Economy.TimberSearch.FoodBonus, default);
            Assert.AreEqual(w.Haul.Capacity(w, ItemIds.Food), w.Haul.Take(w, hauler, "farm"));
        }

        [Test]
        public void HerbExpeditionUsesAnotherSiteAndOnlySpeedsTreatmentAtTheInfirmary()
        {
            var loaded = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(loaded.IsValid);
            var data = loaded.Data;
            data.Economy.OutdoorGathering.RockHerbChance = 0;
            data.Economy.OutdoorGathering.SoundTimberChance = 0;
            var herbs = data.Economy.TimberSearch.Herbs;
            herbs.Chance = 1f;
            var w = NewRun.Create(data, 41UL, "first_winter", RunPhase.Life,
                options: new RunOptions { PrebuiltFacilities = new[] { "storehouse", "infirmary" } });
            if (!w.Characters.Present().Any(c => c.JobId == "gatherer"))
            {
                w.Enqueue(new AssignJobCommand(w.Characters.All[0].Id, "gatherer"));
                w.Tick();
            }
            w.Enqueue(new OrderHerbSearchCommand());
            w.Tick();
            Assert.IsTrue(w.Timber.SearchingHerbs);
            var worker = w.Characters.Get(w.Timber.Worker.Value);
            var site = w.Timber.WorkDestination(worker.Id);
            Assert.IsTrue(site.HasValue);
            Assert.AreNotEqual(Tile.From(w.Map.Def.Workplaces["gather_site"][0]), site.Value);
            Assert.IsTrue(OutdoorGathering.IsExterior(w.Map, site.Value));
            Assert.AreEqual(herbs.Minutes, w.Timber.Required);

            int worked = 0;
            for (int i = 0; i < 3 * SimClock.MinutesPerDay && w.Timber.Worker.HasValue; i++)
            {
                int before = w.Timber.Progress;
                w.Tick();
                if (w.Timber.Progress > before)
                {
                    worked++;
                    Assert.AreEqual(site.Value, worker.Position);
                    Assert.AreEqual(0, w.Timber.HerbStock);
                }
            }
            Assert.AreEqual(herbs.Minutes, worked);
            Assert.AreEqual(1, w.Timber.HerbStock);
            Assert.AreEqual(0, w.Timber.Stock);
            Assert.AreEqual(StateHasher.HashText(w), StateHasher.HashText(SaveBuilder.Load(data, SaveBuilder.Build(w, data))));

            var patient = w.Characters.Present().First(c => c.Id != worker.Id);
            var healer = w.Characters.Present().First(c => c.Id != worker.Id && c.Id != patient.Id);
            Talehold.Sim.Combat.Aftermath.Injure(w, data, patient, InjuryLevel.Light);
            var treat = data.Actions.Find(a => a.Exec?.Kind == ExecKinds.Treat);
            patient.Move.Clear();
            healer.Move.Clear();
            healer.Position = patient.Position;
            var treatment = new ActionState(treat, w.Clock.Tick) { Target = patient.Id };
            healer.Action = treatment;
            var life = new LifeActionSystem(data);
            patient.Action = null;
            life.Tick(w);
            Assert.IsFalse(treatment.HerbTreatment, "야외 치료는 약초 재고를 소비하지 않는다");
            Assert.AreEqual(1, w.Timber.HerbStock);

            healer.Position = patient.Position = Tile.From(w.Map.Def.Workplaces[data.Balance.Treatment.Place][0]);
            var rest = data.Actions.Find(a => a.Exec?.Place == data.Balance.Treatment.Place);
            patient.Action = new ActionState(rest, w.Clock.Tick) { PerformStartTick = w.Clock.Tick };
            healer.Action = treatment = new ActionState(treat, w.Clock.Tick) { Target = patient.Id };
            life.Tick(w);
            Assert.IsTrue(treatment.HerbTreatment);
            Assert.AreEqual(0, w.Timber.HerbStock);
            int required = Treatment.Minutes(data, healer, patient, herb: true);
            Assert.AreEqual((int)System.Math.Ceiling(Treatment.Minutes(data, healer, patient) * herbs.TreatmentFactor), required);
            for (int i = 0; i < required - 1; i++) w.Clock.Advance();
            life.Tick(w);
            Assert.IsFalse(patient.InjuryTreated);
            w.Clock.Advance();
            life.Tick(w);
            Assert.IsTrue(patient.InjuryTreated);
        }

        [Test]
        public void DataHasFarmPileAndMarketDropoffOnWalkableTiles()
        {
            var w = NewWorld();
            var pile = HaulSystem.PileOf(w, "farm");
            var drop = HaulSystem.DropoffOf(w);
            Assert.IsTrue(pile.HasValue, "밭 더미");
            Assert.Greater(pile.Value.def.Capacity, 0);
            Assert.IsTrue(drop.HasValue, "시장 내려놓는 곳");
            Assert.AreEqual("market", drop.Value.facility);
            Assert.IsTrue(w.Map.Grid.IsWalkable(pile.Value.tile), "더미 칸은 걸을 수 있다");
            Assert.IsTrue(w.Map.Grid.IsWalkable(drop.Value.tile), "내려놓는 칸은 걸을 수 있다");
            Assert.AreEqual(ExecKinds.Haul, Haul.Exec.Kind);
        }

        [Test]
        public void PileHoldsFoodUntilDeliveredToMarketWithCause()
        {
            var w = NewWorld();
            var farmer = w.Characters.Present().OrderBy(c => c.Id.Value).First();
            var hauler = w.Characters.Present().OrderBy(c => c.Id.Value).Last();
            var fact = w.Log.Record(w.Clock.Tick, Talehold.Sim.Log.LogType.Economy, "FarmHarvest", 2, new[] { farmer.Id });
            int market = MarketFood(w);

            Assert.IsTrue(w.Haul.Add(w, "farm", farmer.Id, 12, fact.Id));
            Assert.AreEqual(12, w.Haul.Total("farm"));
            Assert.AreEqual(market, MarketFood(w), "더미는 아직 시장 재고가 아니다");

            var (task, factors) = w.Haul.Plan(w, hauler);
            Assert.IsTrue(task.HasValue);
            Assert.AreEqual("farm", task.Value.From);
            Assert.IsTrue(factors.Any(f => f.LabelKey == "haul.cause.pile"));

            int taken = w.Haul.Take(w, hauler, "farm");
            Assert.AreEqual(System.Math.Min(_data.Balance.Haul.CarryAmount, 12), taken, "한 번에 carryAmount까지");
            Assert.AreEqual(12 - taken, w.Haul.Total("farm"));
            Assert.AreEqual(taken, hauler.Carrying.Total);
            Assert.AreEqual(farmer.Id, hauler.Carrying.Lots[0].Owner, "짐은 수확한 사람 것");

            w.Haul.Deliver(w, hauler);
            Assert.IsNull(hauler.Carrying);
            Assert.AreEqual(market + taken, MarketFood(w), "내려놓으면 시장 재고");
            var hauled = w.Log.Permanent.Concat(w.Log.Volatile).Last(e => e.SubType == "Hauled");
            CollectionAssert.Contains(hauled.Actors.ToList(), hauler.Id);
            Assert.IsTrue(hauled.Causes.Any(c => c.Entry == fact.Id), "원인 = 수확 사실");
        }

        [Test]
        public void FullPileStopsHarvestPlanning()
        {
            var w = NewWorld();
            var farmer = w.Characters.All[0];
            farmer.JobId = "farmer";
            int cap = HaulSystem.PileOf(w, "farm").Value.def.Capacity;
            w.Haul.Add(w, "farm", farmer.Id, cap, default);
            Assert.IsTrue(w.Haul.Full(w, "farm"));
            Assert.IsFalse(w.Farm.Plan(w, farmer, FarmWork.Harvest).task.HasValue, "더미가 차면 수확하지 않는다");
        }

        [Test]
        public void HaulActionWalksPicksUpAndDelivers()
        {
            var w = NewWorld();
            var c = w.Characters.Present().OrderBy(x => x.Id.Value).First();
            w.Haul.Add(w, "farm", c.Id, 5, default);
            var life = new LifeActionSystem(_data);
            var s = LifeActionSystem.Start(w, c, Haul, _data);
            Assert.IsTrue(s.Haul.HasValue, "나르기 계획");
            Assert.AreEqual(0, s.HaulPhase);
            var pile = s.Haul.Value.Pile;
            var drop = s.Haul.Value.Dropoff;

            void HandleAt(Tile t)
            {
                c.Position = t; c.Move.Clear();
                life.Tick(w);
                Assert.GreaterOrEqual(s.HaulUntil, 0, $"닿으면 손을 뻗는다: done={s.Completed} same={ReferenceEquals(c.Action, s)} status={c.Status} pos={c.Position} pile={s.Haul.Value.Pile} phase={s.HaulPhase} moves={s.HaulMoves} moving={c.Move.Moving} phaseRun={w.Run.Phase} errand={s.Errand != null}");
                for (int i = 0; i < _data.Balance.Tools.HandleMinutes; i++) w.Clock.Advance();
                life.Tick(w);
            }
            int market = MarketFood(w);
            HandleAt(pile);
            Assert.AreEqual(5, c.Carrying?.Total, "더미를 집었다");
            Assert.AreEqual(1, s.HaulPhase);
            Assert.AreEqual(0, w.Haul.Total("farm"));
            HandleAt(drop);
            Assert.IsNull(c.Carrying);
            Assert.AreEqual(market + 5, MarketFood(w));
            Assert.IsTrue(s.Completed, "내려놓으면 완료");
        }

        [Test]
        public void FarmerHarvestsAndSomeoneHaulsWithinSixDays()
        {
            var w = NewWorld();
            w.Characters.All[0].JobId = "farmer"; // 농부 한 명 (13.5.1 밭 테스트와 같은 방식)
            int Held() => w.Characters.All.Where(c => c.Carrying != null).Sum(c => c.Carrying.Total);
            int startMarket = MarketFood(w);
            int hauledFacts = 0;
            // 정원은 수확을 시작할 때만 본다(20.4). 정원 직전에 농부마다 한 번씩 수확 중일 수 있다.
            int farmers = w.Characters.All.Count(c => c.JobId == "farmer");
            int limit = HaulSystem.PileOf(w, "farm").Value.def.Capacity - 1 + farmers * _data.Economy.Crops.Max(c => c.Yield);
            for (int i = 0; i < 6 * 24 * 60; i++)
            {
                w.Tick();
                Assert.LessOrEqual(w.Haul.Total("farm"), limit, "더미는 정원 근처에서 멈춘다");
            }
            hauledFacts = w.Log.Permanent.Concat(w.Log.Volatile).Count(e => e.SubType == "Hauled");
            Assert.IsTrue(w.Log.Permanent.Concat(w.Log.Volatile).Any(e => e.SubType == "FarmHarvest"), "엿새 안에 수확한다");
            Assert.Greater(hauledFacts, 0, "엿새 동안 누군가 시장으로 나른다");
            Assert.GreaterOrEqual(w.Haul.Total("farm") + Held(), 0);
        }
    }
}
