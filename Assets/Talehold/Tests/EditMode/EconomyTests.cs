using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.AI;
using Talehold.Sim.Save;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class EconomyTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>경제만 붙인 빈 세계 + 주민 n명(ID 1..n, 능력치 10, 기분 0).</summary>
        static (World world, List<Character> people) EconWorld(int n = 3, int wallet = 50, int treasury = 500)
        {
            var world = new World(1UL, 0, RunPhase.Life, _data.Balance.Log);
            world.AttachEconomy(new EconomyState(_data.Economy, _data.Balance.Log));
            Silver.Mint(world.Economy.Treasury, treasury);
            var people = new List<Character>();
            for (int i = 0; i < n; i++)
            {
                var c = new Character(world.Ids.NextCharacter(), "t", "T" + i, "human", "adult", _data.Balance.Log);
                for (int s = 0; s < StatBlock.Count; s++) c.Stats[(StatId)s] = 10;
                Silver.Mint(c.Wallet, wallet);
                world.Characters.Add(c);
                people.Add(c);
            }
            return (world, people);
        }

        // ---------- 단계 1: 은화 ----------

        [Test]
        public void Silver_TransferConservesAndNeverGoesNegative()
        {
            var (world, p) = EconWorld();
            long total = world.Economy.TotalSilver(world);
            Assert.IsTrue(Silver.Transfer(p[0].Wallet, p[1].Wallet, 30));
            Assert.IsFalse(Silver.Transfer(p[0].Wallet, p[1].Wallet, 21), "잔액 20 < 21");
            Assert.IsFalse(Silver.Transfer(p[0].Wallet, p[1].Wallet, -5));
            Assert.IsTrue(Silver.Transfer(world.Economy.Treasury, p[2].Wallet, 100));
            Assert.AreEqual(20, p[0].Wallet.Balance);
            Assert.AreEqual(total, world.Economy.TotalSilver(world), "내부 이동은 총량을 바꾸지 않는다 (13.3)");
            Assert.IsFalse(Silver.Burn(p[0].Wallet, 21));
        }

        // ---------- 단계 2: 시장 ----------

        [Test]
        public void Market_SellsOldestLotFirstAndWithholdsTax()
        {
            var (world, p) = EconWorld();
            var econ = world.Economy;
            econ.TaxRate = 0.1f;
            econ.Market.Deposit(world, p[1].Id, ItemIds.Material, 2);
            world.Clock.Advance();
            econ.Market.Deposit(world, p[2].Id, ItemIds.Material, 5);

            int price = econ.Price(world, ItemIds.Material); // 3
            var buy = econ.Buy(world, p[0].Wallet, ItemIds.Material, 3);
            Assert.AreEqual(3, buy.Quantity);
            // p1: 2개 = 6 → 세금 floor(0.6)=0, p2: 1개 = 3 → 세금 floor(0.3)=0
            Assert.AreEqual(50 + 2 * price, p[1].Wallet.Balance, "오래된 Lot 주인에게 먼저");
            Assert.AreEqual(50 + 1 * price, p[2].Wallet.Balance);
            Assert.AreEqual(4, econ.Market.Stock(ItemIds.Material));

            econ.Market.Deposit(world, p[1].Id, ItemIds.Drink, 10);
            int before = econ.Treasury.Balance;
            var big = econ.Buy(world, p[0].Wallet, ItemIds.Drink, 5); // 5 × 4 = 20 → 세금 2
            Assert.AreEqual(2, big.Tax);
            Assert.AreEqual(before + 2, econ.Treasury.Balance, "세금은 floor로 금고에");
            Assert.AreEqual(2, econ.TaxToday);
        }

        [Test]
        public void Market_BuyerBuysOnlyWhatTheyCanAfford()
        {
            var (world, p) = EconWorld(2, wallet: 10);
            world.Economy.Market.Deposit(world, p[1].Id, ItemIds.Drink, 10);
            var buy = world.Economy.Buy(world, p[0].Wallet, ItemIds.Drink, 5); // 술 4 → 10으로 2잔
            Assert.AreEqual(2, buy.Quantity);
            Assert.AreEqual(2, p[0].Wallet.Balance);
        }

        [Test]
        public void Market_FoodPriceRisesWhenShort()
        {
            var (world, p) = EconWorld(4);
            var econ = world.Economy;
            int target = 4 * _data.Economy.MealsPerDay * _data.Economy.TargetFoodStockDays; // 24
            Assert.AreEqual(4, econ.Price(world, ItemIds.Food), "재고 0 → 2배");
            econ.Market.Deposit(world, p[0].Id, ItemIds.Food, target / 2);
            Assert.AreEqual(3, econ.Price(world, ItemIds.Food), "절반 → ×1.5 내림");
            econ.Market.Deposit(world, p[0].Id, ItemIds.Food, target);
            Assert.AreEqual(2, econ.Price(world, ItemIds.Food), "목표 이상 → 기본가");
        }

        [Test]
        public void Tax_DailyTotalBecomesOneFactInTreasuryLedger()
        {
            var (world, p) = EconWorld();
            world.Economy.Market.Deposit(world, p[1].Id, ItemIds.Drink, 10);
            world.Economy.Buy(world, p[0].Wallet, ItemIds.Drink, 10); // 40 → 세금 4
            for (int i = 0; i < SimClock.MinutesPerDay; i++) world.Tick();

            var fact = world.Log.Volatile.Single(e => e.Type == LogType.Economy && e.SubType == "DailyTax");
            Assert.AreEqual(fact.Id, world.Economy.Treasury.Ledger.Items.Single().Entry);
            Assert.AreEqual(4f, world.Economy.Treasury.Ledger.Items.Single().Delta);
            Assert.AreEqual(0, world.Economy.TaxToday);
        }

        // ---------- 단계 3: 생산 ----------

        static ProductionSystem Production() => new ProductionSystem(_data);

        [Test]
        public void Production_RateFollowsFormula()
        {
            var (world, p) = EconWorld(1);
            var c = p[0];
            c.Skills.Add(new SkillState("farming", 5));
            var farmer = _data.Job("farmer");
            var prod = Production();
            float baseRate = farmer.Output.PerHour; // 튜닝값은 데이터에서
            Assert.AreEqual(baseRate * (0.5f + 0.5f), prod.RatePerHour(world, c, farmer), 1e-5, "기술 5 → 계수 1.0");

            c.Mood = -50; // 상태 시스템 없이 기분만 정한다
            Assert.AreEqual(baseRate * 1.0f * 0.9f, prod.RatePerHour(world, c, farmer), 1e-4, "기분 −50 → 효율 0.9");

            Assert.AreEqual(1f, prod.SeasonFactor(60));
            Assert.AreEqual(0.7f, prod.SeasonFactor(61));
            Assert.AreEqual(0.4f, prod.SeasonFactor(90));

            var gatherer = _data.Job("gatherer");
            c.Stats[StatId.Str] = 14;
            Assert.AreEqual(0.8f * (0.5f + 14 * 0.05f) * 0.9f, prod.RatePerHour(world, c, gatherer), 1e-4, "채집꾼은 근력 계수");
        }

        [Test]
        public void Production_DeliversWholeUnitsWhenShiftEnds()
        {
            var (world, p) = EconWorld(1);
            var c = p[0];
            c.JobId = "farmer";
            c.Skills.Add(new SkillState("farming", 5));
            var prod = Production();
            world.Pipeline.Register(TickStage.ActionProgress, prod);
            var deposits = new List<ProductionDeposited>();
            world.Events.Subscribe(batch => deposits.AddRange(batch.OfType<ProductionDeposited>()));

            c.Activity = Activity.Working;
            // 3.25시간치: 정수 경계에서 떨어지게 해 분 단위 누적의 부동소수점 오차에 걸리지 않게 한다.
            float expected = 3.25f * prod.RatePerHour(world, c, _data.Job("farmer"));
            for (int i = 0; i < 195; i++) world.Tick();
            Assert.IsEmpty(deposits, "The farm does not show a harvest before delivery.");
            Assert.AreEqual(0, world.Economy.Market.Stock(ItemIds.Food), "근무 중에는 확정하지 않는다");
            c.Activity = Activity.Idle;
            world.Tick();
            Assert.AreEqual((int)System.Math.Floor(expected), world.Economy.Market.Stock(ItemIds.Food), "정수만 확정해 시장에 위탁");
            Assert.AreEqual(expected - (float)System.Math.Floor(expected), c.ProductionProgress, 1e-3, "남은 진행도는 넘긴다");
            Assert.AreEqual(c.Id, world.Economy.Market.Lots.Single().Owner);
            var harvest = deposits.Single();
            Assert.AreEqual(c.Id, harvest.Worker);
            Assert.AreEqual(ItemIds.Food, harvest.Item);
            Assert.AreEqual("farm", harvest.Workplace);
            Assert.AreEqual(c.Position, harvest.At);
        }

        [Test]
        public void Production_FarmHarvestMatchesTheCropWorkTile()
        {
            var world = ClassicRun.Create(_data, 1, "first_winter", RunPhase.Life, "first_winter");
            var workers = world.Characters.All.OrderByDescending(c => c.Skill("farming")?.Level ?? 0).Take(2);
            foreach (var c in workers) world.Enqueue(new AssignJobCommand(c.Id, "farmer"));
            var cropWorkTiles = world.Map.Seats.All.Where(s => s.Furniture == "crop" && s.Serves("farm", "Working"))
                .Select(s => s.Tile).ToHashSet();
            var harvests = new List<ProductionDeposited>();
            world.Events.Subscribe(batch => harvests.AddRange(batch.OfType<ProductionDeposited>().Where(d => d.Workplace == "farm")));

            for (int i = 0; i < SimClock.MinutesPerDay * 3 && harvests.Count == 0; i++) world.Tick();

            Assert.IsNotEmpty(harvests);
            Assert.IsTrue(harvests.All(harvest => harvest.Item == ItemIds.Food && cropWorkTiles.Contains(harvest.At)));
        }

        [Test]
        public void Farm_PlantingChoiceRespondsToFoodAndSeason()
        {
            var world = ClassicRun.Create(_data, 1, "first_winter", RunPhase.Life);
            var farmer = world.Characters.All[0];
            farmer.JobId = "farmer";
            world.Farm.Tick(world);
            foreach (var plot in world.Farm.Plots.Values) plot.Soil = FarmSoil.Tilled;
            world.Economy.Stockpile.Food = 100;
            Assert.AreEqual("barley", world.Farm.Plan(world, farmer, FarmWork.Plant).task.Value.Crop);
            world.Economy.Stockpile.Food = 0;
            foreach (var lot in world.Economy.Market.Lots) lot.Quantity = 0; // 시장 위탁 식량(13 시작 재고)도 비워 식량이 모자라게
            Assert.AreEqual("turnip", world.Farm.Plan(world, farmer, FarmWork.Plant).task.Value.Crop);
            world.Economy.Stockpile.Food = 100;
            while (world.Clock.Day < 76) world.Clock.Advance();
            Assert.AreEqual("turnip", world.Farm.Plan(world, farmer, FarmWork.Plant).task.Value.Crop);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void Farm_AllRowsHaveReachableDistinctWorkSeats(int level)
        {
            var world = ClassicRun.Create(_data, 1, "first_winter", RunPhase.Life);
            var facility = world.Map.Facilities.Find("farm");
            world.Map.Facilities.SetLevel(facility, level);
            FacilityChange.Apply(world);
            world.Farm.Tick(world);

            var seats = world.Map.Seats.All.Where(s => s.Serves("farm", "Working")).ToArray();
            var cropTiles = world.Map.Def.Furniture.Where(p => p.Place == "farm" && _data.FurnitureType(p.Type).Plot)
                .Select(p => Tile.From(p.Pos)).ToHashSet();
            var bodies = world.Map.Def.Furniture.Where(p => p.Place == "farm").Select(p => Tile.From(p.Pos)).ToHashSet();
            var pile = Tile.From(facility.Def.Level(level).Pile.Pos);
            var reach = world.Map.Pathfinder.CostField(world.Map.Spawn);
            Assert.AreEqual(49, cropTiles.Count);
            Assert.AreEqual(cropTiles.Count, world.Farm.Plots.Count);
            Assert.AreEqual(cropTiles.Count, seats.Select(s => s.Tile).Distinct().Count());
            foreach (var seat in seats)
            {
                Assert.IsFalse(bodies.Contains(seat.Tile), "작업 칸은 고랑이나 장식과 겹치지 않는다");
                Assert.AreNotEqual(pile, seat.Tile, "수확 더미를 비워 둔다");
                Assert.GreaterOrEqual(reach[world.Map.Grid.Index(seat.Tile)], 0, $"작업 칸 {seat.Tile}에 걸어서 닿는다");
                Assert.IsTrue(cropTiles.Contains(new Tile(seat.Tile.X + seat.Facing.X, seat.Tile.Y + seat.Facing.Y)));
            }

            var worker = world.Characters.All[0];
            worker.JobId = "farmer";
            for (int i = 0; i < cropTiles.Count; i++)
            {
                var task = world.Farm.Plan(world, worker, FarmWork.Till).task;
                Assert.IsTrue(task.HasValue, $"아직 갈 수 있는 밭 {i}");
                worker.Position = task.Value.Stand;
                LifeActionSystem.Start(world, worker, _data.Actions.First(a => a.Id == "L1_FarmTill"), _data, farmTask: task.Value);
                world.Farm.Complete(world, worker, task.Value);
                world.Map.Seats.Release(worker.Id);
            }
            Assert.IsTrue(world.Farm.Plots.Values.All(p => p.Soil == FarmSoil.Tilled));
        }

        [Test]
        public void Farm_TillPrefersUnusedRowsOverNearbyStubble()
        {
            var world = ClassicRun.Create(_data, 1, "first_winter", RunPhase.Life);
            world.Farm.Tick(world);
            var worker = world.Characters.All[0];
            worker.JobId = "farmer";
            var seats = world.Map.Seats.All.Where(s => s.Serves("farm", "Working")).ToArray();
            var nearest = seats[0];
            var nearPlot = new Tile(nearest.Tile.X + nearest.Facing.X, nearest.Tile.Y + nearest.Facing.Y);
            var farPlot = new Tile(seats.Last().Tile.X + seats.Last().Facing.X, seats.Last().Tile.Y + seats.Last().Facing.Y);
            foreach (var plot in world.Farm.Plots.Values) plot.Soil = FarmSoil.Tilled;
            world.Farm.Plots[nearPlot].Soil = FarmSoil.Stubble;
            world.Farm.Plots[farPlot].Soil = FarmSoil.Fallow;
            worker.Position = nearest.Tile;
            Assert.AreEqual(farPlot, world.Farm.Plan(world, worker, FarmWork.Till).task.Value.Plot,
                "가까운 수확 뒤 고랑보다 개간하지 않은 고랑을 먼저 살핀다");
        }

        [Test]
        public void Farm_TenDaysFarmerTillsPlantsWatersHarvests()
        {
            // 농부 한 명이 있는 런: 10일 안에 갈기 → 파종 → 물주기 → 수확이 사실로 남는다 (13.5.1)
            var world = ClassicRun.Create(_data, 1, "first_winter", RunPhase.Life);
            world.Characters.All[0].JobId = "farmer";
            for (int i = 0; i < 10 * SimClock.MinutesPerDay; i++) world.Tick();
            var kinds = new HashSet<string>(world.Log.Permanent.Concat(world.Log.Volatile).Select(e => e.SubType));
            foreach (var kind in new[] { "FarmTill", "FarmPlant", "FarmWater", "FarmHarvest" })
                Assert.IsTrue(kinds.Contains(kind), $"10일 안에 {kind} 사실이 있어야 한다");
        }

        [Test]
        public void Farm_WorkersShareABedAndWaterGovernsGrowth()
        {
            var world = ClassicRun.Create(_data, 1, "first_winter", RunPhase.Life);
            var first = world.Characters.All[0];
            var second = world.Characters.All[1];
            first.JobId = second.JobId = "farmer";
            world.Farm.Tick(world);
            var till = world.Farm.Plan(world, first, FarmWork.Till).task.Value;
            Complete(first, till, "L1_FarmTill");
            var plant = world.Farm.Plan(world, second, FarmWork.Plant).task.Value;
            Assert.AreEqual(till.Plot, plant.Plot);
            int seeds = world.Farm.Seeds[plant.Crop];
            Complete(second, plant, "L1_FarmPlant");
            Assert.AreEqual(seeds - 1, world.Farm.Seeds[plant.Crop]);
            var plot = world.Farm.Plots[plant.Plot];
            int food = world.Economy.Market.Stock(ItemIds.Food);
            world.Clock.Advance();
            world.Farm.Tick(world);
            Assert.AreEqual(0, plot.Growth);
            Assert.IsFalse(world.Farm.Plan(world, second, FarmWork.Harvest).task.HasValue);

            var water = world.Farm.Plan(world, second, FarmWork.Water).task.Value;
            Complete(second, water, "L1_FarmWater");
            while (plot.Moisture > 0)
            {
                world.Clock.Advance();
                world.Farm.Tick(world);
            }
            int growth = plot.Growth;
            Assert.Greater(growth, 0);
            world.Clock.Advance();
            world.Farm.Tick(world);
            Assert.AreEqual(growth, plot.Growth);
            Assert.AreEqual(food, world.Economy.Market.Stock(ItemIds.Food));

            void Complete(Character worker, FarmTask task, string actionId)
            {
                worker.Position = task.Stand;
                LifeActionSystem.Start(world, worker, _data.Actions.First(a => a.Id == actionId), _data, farmTask: task);
                world.Farm.Complete(world, worker, task);
                world.Map.Seats.Release(worker.Id);
            }
        }

        [Test]
        public void Farm_ReplayRestoresPlantedBedsSeedsAndPolicy()
        {
            var world = ClassicRun.Create(_data, 1, "first_winter", RunPhase.Life);
            var farmer = world.Characters.All.OrderByDescending(c => c.Skill("farming")?.Level ?? 0).First();
            world.Enqueue(new AssignJobCommand(farmer.Id, "farmer"));
            world.Enqueue(new SetFarmPreferenceCommand("turnip"));
            for (int i = 0; i < SimClock.MinutesPerDay * 3 && !world.Farm.Plots.Values.Any(p => p.Growth > 0); i++)
                world.Tick();
            Assert.IsTrue(world.Farm.Plots.Values.Any(p => p.Growth > 0));
            var restored = SaveBuilder.Load(_data, SaveBuilder.Build(world, _data));
            Assert.AreEqual("turnip", restored.Farm.PreferredCrop);
            Assert.AreEqual(StateHasher.HashText(world), StateHasher.HashText(restored));
        }

        [Test]
        public void Production_ProcessorBuysInputAndRespectsCap()
        {
            var (world, p) = EconWorld(2, wallet: 100);
            var cook = p[0];
            var farmer = p[1];
            cook.JobId = "cook";
            cook.Skills.Add(new SkillState("cooking", 5));
            world.Economy.Market.Deposit(world, farmer.Id, ItemIds.Food, 20);
            world.Pipeline.Register(TickStage.ActionProgress, Production());

            cook.Activity = Activity.Working;
            for (int i = 0; i < 5 * 60; i++) world.Tick(); // 시간당 4 → 20개분, 상한 12
            cook.Activity = Activity.Idle;
            int walletBefore = cook.Wallet.Balance;
            world.Tick();

            Assert.AreEqual(12, world.Economy.Canteen.Stock(ItemIds.Meal), "식당 재고 상한 12");
            Assert.AreEqual(8, world.Economy.Market.Stock(ItemIds.Food), "식량 12개를 재료로 샀다");
            Assert.Less(cook.Wallet.Balance, walletBefore, "재료 대금은 요리사 지갑에서");
            Assert.AreEqual(8f, cook.ProductionProgress, 1e-3, "상한에 막힌 진행도는 남는다");
        }

        [Test]
        public void CookBuysFruitAndServesPaidMealsAtTheCanteen()
        {
            var (world, people) = EconWorld(3, wallet: 100);
            var cook = people[0];
            var gatherer = people[1];
            var diner = people[2];
            var economy = world.Economy;
            cook.JobId = "cook";
            economy.Market.Deposit(world, gatherer.Id, ItemIds.Fruit, 2);
            int received = 0, spent = 0;
            cook.Wallet.BalanceChanged += n => { if (n > 0) received += n; };
            diner.Wallet.BalanceChanged += n => { if (n < 0) spent -= n; };
            cook.ProductionProgress = 2;
            world.Pipeline.Register(TickStage.ActionProgress, Production());
            world.Tick();
            Assert.Zero(economy.Market.Stock(ItemIds.Fruit));
            Assert.Greater(gatherer.Wallet.Balance, 100);
            Assert.Zero(economy.Market.Stock(ItemIds.Meal));
            Assert.AreEqual(2, economy.Canteen.StockOf(cook.Id, ItemIds.Meal));
            long marketTurnover = economy.SalesTotal;
            Assert.IsTrue(economy.Eat(world, diner, _data.MoodFactors));
            Assert.AreEqual(1, economy.Canteen.StockOf(cook.Id, ItemIds.Meal));
            Assert.AreEqual(economy.Price(world, ItemIds.Meal), spent);
            Assert.AreEqual(spent - (int)System.Math.Floor(spent * (double)economy.TaxRate), received);
            Assert.AreEqual(marketTurnover, economy.SalesTotal);
        }

        [Test]
        public void Production_ProcessorKeepsLivingMoneyForMeals()
        {
            int reserve = (int)System.Math.Ceiling(_data.Economy.Production.InputReserveDays * _data.Economy.MealsPerDay * _data.Economy.Prices[ItemIds.Meal]);
            var (world, p) = EconWorld(2, wallet: 0);
            var keeper = p[0];
            keeper.JobId = "innkeeper";
            keeper.Skills.Add(new SkillState("cooking", 5));
            world.Economy.Market.Deposit(world, p[1].Id, ItemIds.Food, 20);
            Silver.Mint(keeper.Wallet, reserve + 2 * world.Economy.Price(world, ItemIds.Food));
            world.Pipeline.Register(TickStage.ActionProgress, Production());
            keeper.Activity = Activity.Working;
            for (int i = 0; i < 3 * 60; i++) world.Tick(); // 술 9잔분이면 식량 4.5가 필요하다
            keeper.Activity = Activity.Idle;
            world.Tick();
            Assert.GreaterOrEqual(keeper.Wallet.Balance, reserve, "재료를 사도 하루 생활비는 남긴다 (13.5)");
            Assert.AreEqual(4, world.Economy.Market.Stock(ItemIds.Drink), "생활비를 뺀 몫(식량 2)만큼만 만든다");
        }

        [Test]
        public void Meal_ProducerEatsOwnConsignedFoodForFree()
        {
            var (world, p) = EconWorld(2, wallet: 0);
            var farmer = p[0];
            world.Economy.Market.Deposit(world, farmer.Id, ItemIds.Food, 5);
            Assert.IsTrue(world.Economy.CanEat(world, farmer), "돈이 없어도 자기가 맡긴 식량은 먹을 수 있다 (13.7 방법 3)");
            Assert.IsTrue(world.Economy.Eat(world, farmer, _data.MoodFactors));
            Assert.AreEqual(4, world.Economy.Market.StockOf(farmer.Id, ItemIds.Food), "자기 Lot에서 1개");
            Assert.AreEqual(0, farmer.Wallet.Balance, "은화는 움직이지 않는다");
            Assert.AreEqual(1, world.Economy.MealsByMethod[MealMethods.Own]);
            Assert.IsFalse(world.Economy.CanEat(world, p[1]), "남의 Lot은 자기 식량이 아니다");
        }

        [Test]
        public void Meal_ProcessorEatsFromIngredientCredit()
        {
            var (world, p) = EconWorld(1, wallet: 0);
            var cook = p[0];
            cook.InputCredit = 1.5f;
            Assert.IsTrue(world.Economy.Eat(world, cook, _data.MoodFactors), "재료로 사 둔 식량도 자기 몫");
            Assert.AreEqual(0.5f, cook.InputCredit, 1e-4);
        }

        [Test]
        public void Price_FoodGetsCheaperWhenMarketOverflows()
        {
            var (world, p) = EconWorld(4);
            var e = _data.Economy;
            int target = 4 * e.MealsPerDay * e.TargetFoodStockDays;
            int start = (int)(target * e.FoodSurplusStartMultiple);
            world.Economy.Market.Deposit(world, p[0].Id, ItemIds.Food, start);
            Assert.AreEqual(e.Prices[ItemIds.Food], world.Economy.Price(world, ItemIds.Food), "남음 시작까지는 기본가");
            world.Economy.Market.Deposit(world, p[0].Id, ItemIds.Food, start);
            Assert.AreEqual(1, world.Economy.Price(world, ItemIds.Food), "남음 시작의 2배면 최대 할인 (13.6)");
        }

        [Test]
        public void Broke_HungryWithNoWayToEatRecordsFactOncePerDay()
        {
            var world = ClassicRun.Create(_data, 3UL, "first_winter", RunPhase.Life);
            var facts = new List<LogEntry>();
            world.Log.Recorded += e => { if (e.SubType == BrokeWatch.Kind) facts.Add(e); };
            var c = world.Characters.All.First();
            Silver.Transfer(c.Wallet, world.Economy.Treasury, c.Wallet.Balance);
            Assert.IsFalse(world.Economy.CanEat(world, c), "지갑이 비고 배급이 없으면 먹을 방법이 없다");
            for (int h = 0; h < 3; h++)
            {
                c.Needs[0] = 20f;
                for (int i = 0; i < SimClock.MinutesPerHour; i++) world.Tick();
            }
            var broke = facts.Where(e => e.Actors.Contains(c.Id)).ToList();
            Assert.AreEqual(1, broke.Count, "주민마다 하루 한 번 (13.11)");
            Assert.AreEqual("log.economy.Broke", broke[0].TextKey);
            Assert.IsFalse(facts.Any(e => !e.Actors.Contains(c.Id) && world.Characters.Get(e.Actors[0]).Wallet.Balance >= _data.Economy.Prices[ItemIds.Food]),
                "먹을 돈이 있는 주민은 빈털터리가 아니다");
        }

        [Test]
        public void Production_NoInputMeansNoOutput()
        {
            var (world, p) = EconWorld(1);
            var keeper = p[0];
            keeper.JobId = "innkeeper";
            keeper.Skills.Add(new SkillState("cooking", 5));
            world.Pipeline.Register(TickStage.ActionProgress, Production());
            keeper.Activity = Activity.Working;
            for (int i = 0; i < 120; i++) world.Tick();
            keeper.Activity = Activity.Idle;
            world.Tick();
            Assert.AreEqual(0, world.Economy.Market.Stock(ItemIds.Drink), "시장에 식량이 없으면 술을 못 만든다");
        }

        // ---------- 런 통합 ----------

        [Test]
        public void Run_SilverIsConservedAndEconomyIsDeterministic()
        {
            var a = ClassicRun.Create(_data, 4UL, "first_winter", RunPhase.Life);
            long start = a.Economy.TotalSilver(a);
            Assert.AreEqual(_data.Economy.StartTreasury, a.Economy.Treasury.Balance);
            Assert.IsTrue(a.Characters.All.All(c => c.Wallet.Balance >= _data.Economy.StartWallet.Min && c.Wallet.Balance <= _data.Economy.StartWallet.Max));

            for (int i = 0; i < 3 * SimClock.MinutesPerDay; i++) a.Tick();
            Assert.AreEqual(start, a.Economy.TotalSilver(a), "외부 거래가 없으면 은화 총량이 그대로 (13.13 보존 위반 0)");

            var b = ClassicRun.Create(_data, 4UL, "first_winter", RunPhase.Life);
            for (int i = 0; i < 3 * SimClock.MinutesPerDay; i++) b.Tick();
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(b));
        }

        [Test]
        public void Validator_CatchesBadEconomyData()
        {
            var economy = new EconomyDef
            {
                StartTreasury = -1,
                StartWallet = new IntRange { Min = 50, Max = 10 },
                Prices = new Dictionary<string, int> { ["food"] = 2 },
                DefaultTaxRate = 1.5f,
                Production = new ProductionDef { MoodDivisor = 500, EfficiencyMin = 0.5f, EfficiencyMax = 1.5f,
                    Seasons = new List<SeasonDef> { new SeasonDef { FromDay = 1, ToDay = 10, Factor = 1 }, new SeasonDef { FromDay = 12, ToDay = 20, Factor = 1 } } },
            };
            var jobs = new List<JobDef>
            {
                new JobDef { Id = "soldier", Kind = "employed", Workplace = "keep" },
                new JobDef { Id = "farmer", Kind = "livelihood", Workplace = "farm", Skill = "farming", Output = new JobOutputDef { Item = "gold", PerHour = 1 } },
            };
            var data = new GameData { Balance = _data.Balance, Skills = _data.Skills, Economy = economy, Jobs = jobs };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors);
            StringAssert.Contains("startTreasury", all);
            StringAssert.Contains("startWallet", all);
            StringAssert.Contains("prices에 'meal'", all);
            StringAssert.Contains("defaultTaxRate", all);
            StringAssert.Contains("12~20일", all);
            StringAssert.Contains("soldier: 고용 직무는 양수 wage", all);
            StringAssert.Contains("'gold'", all);
        }
    }
}
