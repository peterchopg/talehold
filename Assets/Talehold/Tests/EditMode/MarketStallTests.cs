using System.Collections.Generic;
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
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>장터 1: 노점 자리·좌판 주인·저녁 장·장보기 (13.6 장터·장보기, 13.15 단계 15).</summary>
    public class MarketStallTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld(ulong seed = 7UL) => ClassicRun.Create(_data, seed, "first_winter", RunPhase.Life);
        static string Place => _data.Economy.Stalls.Place;
        static IEnumerable<Seat> SeatsOn(World w, int stall, string activity) =>
            w.Map.Seats.All.Where(s => s.FurnitureIndex == stall && s.Serves(Place, activity));

        /// <summary>시장에서 하루에 은화 amount 정도를 거래해 시장을 키운다 (DemandGrowthTests와 같은 방법).</summary>
        static void Trade(World w, int amount)
        {
            var eco = w.Economy;
            var seller = w.Characters.Present().OrderBy(c => c.Id.Value).First();
            var buyer = w.Characters.Present().OrderBy(c => c.Id.Value).Last();
            eco.Market.Deposit(w, seller.Id, ItemIds.Food, amount);
            eco.Mint(buyer.Wallet, amount * 10);
            long before = eco.SalesTotal;
            while (eco.SalesTotal - before < amount) if (eco.Buy(w, buyer.Wallet, ItemIds.Food, 1).Quantity == 0) break;
        }

        static void TickUntil(World w, int day, int hour)
        {
            long target = (day - 1) * (long)SimClock.MinutesPerDay + hour * 60;
            while (w.Clock.Tick < target) w.Tick();
        }

        [Test]
        public void EveryStallHasOneVendorBehindAndThreeCustomersInFrontAtEachLevel()
        {
            var w = NewWorld();
            var market = w.Map.Facilities.Find(Place);
            var demand = new FacilityDemandSystem(_data);
            int[] expected = { 3, 6, 8 }; // 넓은 광장 장터 (13.6 단계 16b)
            for (int level = 1; level <= 3; level++)
            {
                for (int day = 0; day < 40 && market.Level < level; day++) { Trade(w, (int)market.Def.Demand.Grow[level - 2]); demand.Run(w); }
                Assert.AreEqual(level, market.Level, "시장 Lv" + level);
                var stalls = w.Economy.Stalls.Stalls(w);
                Assert.AreEqual(expected[level - 1], stalls.Count, $"Lv{level} 노점 수(16 표)");
                var taken = new HashSet<Tile>();
                var from = HaulSystem.DropoffOf(w).Value.tile;
                foreach (int stall in stalls)
                {
                    var body = Tile.From(w.Map.Def.Furniture[stall].Pos);
                    var vendor = SeatsOn(w, stall, nameof(Activity.Vending)).ToList();
                    var customers = SeatsOn(w, stall, nameof(Activity.Shopping)).ToList();
                    Assert.AreEqual(1, vendor.Count, $"Lv{level} 노점 {body} 상인 자리 1");
                    Assert.AreEqual(2, customers.Count, $"Lv{level} 노점 {body} 손님 자리 2");
                    Assert.IsFalse(vendor[0].Serves(Place, nameof(Activity.Shopping)), "상인 자리에서는 사지 않는다");
                    foreach (var cs in customers)
                    {
                        Assert.Less((vendor[0].Tile.X - body.X) * (cs.Tile.X - body.X), 0, "상인과 손님은 노점 양옆에 마주 선다(단계 16: 차양에 가리지 않게)");
                        Assert.AreEqual(System.Math.Sign(body.X - cs.Tile.X), cs.Facing.X, "손님은 노점을 본다");
                        Assert.IsTrue(cs.Serves(Place, nameof(Activity.Eating)), "날식량은 손님 자리에서 먹는다");
                    }
                    foreach (var s in vendor.Concat(customers))
                    {
                        Assert.IsTrue(w.Map.Grid.IsWalkable(s.Tile), $"Lv{level} 자리 {s.Tile} 걸을 수 있다");
                        Assert.IsNotNull(w.Map.Pathfinder.FindPath(from, s.Tile), $"Lv{level} 자리 {s.Tile}에 갈 수 있다");
                        Assert.IsTrue(taken.Add(s.Tile), $"Lv{level} 자리 {s.Tile}가 겹치지 않는다");
                    }
                }
                var merchant = w.Economy.Stalls.MerchantSpot(w);
                Assert.IsTrue(merchant.HasValue, $"Lv{level} 상인 마차 자리");
                Assert.IsTrue(w.Map.Grid.IsWalkable(merchant.Value), "마차 자리는 걸을 수 있다");
                Assert.IsNotNull(w.Map.Pathfinder.FindPath(from, merchant.Value), "마차 자리에 갈 수 있다");
                Assert.IsFalse(taken.Contains(merchant.Value), "마차 자리는 노점 자리와 겹치지 않는다");
                Assert.AreEqual(1, w.Map.Def.Furniture.Count(f => f.Type == "price_board" && f.Place == Place), $"Lv{level} 가격판 1개");
            }
        }

        [Test]
        public void LordCanOrderTheMarketBiggerAndThePlazaKeepsTheStartAndAislesOpen()
        {
            var w = NewWorld();
            var market = w.Map.Facilities.Find(Place);
            Assert.AreEqual(FacilityGrowths.Both, market.Def.Growth, "거래로 자라고 성주도 앞당긴다");
            Assert.Greater(market.Def.Level(2).Cost.Silver, 0, "강화 비용이 있다");
            Assert.IsNull(FacilityOrders.Check(w, Place, false), "성주 강화 주문이 받아들여진다");
            var start = Tile.From(w.Map.Def.Spawn);
            Assert.IsTrue(w.Map.Grid.IsWalkable(start), "성 앞 시작점은 노점에 막히지 않는다");
            var plot = market.Def.Plot;
            foreach (var f in w.Map.Def.Furniture.Where(f => f.Place == Place))
                Assert.IsTrue(f.Pos[0] >= plot[0] && f.Pos[0] < plot[0] + plot[2] && f.Pos[1] >= plot[1] && f.Pos[1] < plot[1] + plot[3], $"{f.Type} {f.Pos[0]},{f.Pos[1]}는 광장 안");
        }

        [Test]
        public void OwnersAreChosenAtFourPmByConsignedStockThenIdLivelihoodOnly()
        {
            var w = NewWorld();
            Assert.AreEqual(3, w.Economy.Stalls.Stalls(w).Count, "Lv1 노점 3개 (13.6 단계 16b)");
            foreach (var item in w.Economy.Market.Lots.Select(l => l.Item).Distinct().ToList())
                w.Economy.Market.Remove(item, int.MaxValue); // 맡긴 물건을 비우고 새로 맡긴다

            var people = w.Characters.Present().OrderBy(c => c.Id.Value).ToList();
            var (a, b, c, d, e, f) = (people[0], people[1], people[2], people[3], people[4], people[5]);
            foreach (var p in new[] { a, b, c, d }) p.JobId = "farmer";
            e.JobId = "soldier"; // 고용 직무는 좌판 주인이 아니다
            f.JobId = "innkeeper"; // 술은 선술집에서 판다: 노점 품목이 아니다
            w.Economy.Market.Deposit(w, a.Id, ItemIds.Food, 5);
            w.Economy.Market.Deposit(w, b.Id, ItemIds.Food, 9);
            w.Economy.Market.Deposit(w, c.Id, ItemIds.Food, 5);
            w.Economy.Market.Deposit(w, d.Id, ItemIds.Food, 2);
            w.Economy.Market.Deposit(w, e.Id, ItemIds.Food, 50);
            w.Economy.Market.Deposit(w, f.Id, ItemIds.Drink, 40);

            w.Economy.Stalls.Choose(w);
            var stalls = w.Economy.Stalls.Stalls(w);
            CollectionAssert.AreEqual(new[] { b.Id, a.Id, c.Id }, w.Economy.Stalls.Owners.Select(o => o.Owner).ToArray(),
                "맡겨 둔 노점 품목 많은 순, 같으면 ID 순, 노점 수만큼(고용 직무·가게 품목 제외)");
            CollectionAssert.AreEqual(stalls, w.Economy.Stalls.Owners.Select(o => o.Furniture).ToArray(), "노점은 맵 가구 순서");
            Assert.AreEqual(9, w.Economy.Stalls.Owners[0].Stock);
            var fact = w.Log.Get(w.Economy.Stalls.Owners[0].Fact);
            Assert.IsNotNull(fact, "좌판 주인 사실");
            Assert.AreEqual("StallOwner", fact.SubType);
            Assert.IsNull(w.Economy.Stalls.StallOf(d.Id), "순위 밖은 좌판이 없다");
        }

        [Test]
        public void DailyScheduleChoosesOwnersAtChooseHourAndEveningWindowGatesVending()
        {
            var w = NewWorld();
            var def = _data.Economy.Stalls;
            TickUntil(w, 1, def.ChooseHour - 1);
            var farmer = w.Characters.Present().OrderBy(c => c.Id.Value).First(c => _data.Job(c.JobId ?? JobKinds.None)?.Kind == JobKinds.Livelihood);
            w.Economy.Market.Deposit(w, farmer.Id, ItemIds.Food, 500); // 저녁 전까지 다 팔리지 않을 만큼
            TickUntil(w, 1, def.ChooseHour);
            Assert.AreEqual(w.Clock.Tick, w.Economy.Stalls.ChosenTick, "16시에 정한다");
            Assert.Greater(w.Economy.Stalls.Owners.Count, 0, "시작 농부가 맡긴 식량이 있어 좌판 주인이 있다");
            var owner = w.Characters.Get(w.Economy.Stalls.Owners[0].Owner);
            Assert.IsTrue(w.Economy.Stalls.Vending(w, owner.Id), "저녁 장 시간");
            TickUntil(w, 1, def.EveningTo);
            Assert.IsFalse(w.Economy.Stalls.Vending(w, owner.Id), "저녁 장이 끝나면 서지 않는다");
            TickUntil(w, 2, def.ChooseHour - 1);
            Assert.IsFalse(w.Economy.Stalls.Vending(w, owner.Id), "다음 날 낮에는 서지 않는다");
        }

        [Test]
        public void OwnersStandAtTheirOwnVendorSeatDuringEveningFreeTime()
        {
            // 농부가 있는 시드(식량을 맡기는 생업 주민이 있어야 좌판 주인이 생긴다)
            World w = null;
            for (ulong seed = 1; seed < 40 && w == null; seed++)
            {
                var t = NewWorld(seed);
                if (t.Characters.Present().Any(x => x.JobId == "farmer")) w = t;
            }
            Assert.IsNotNull(w, "농부가 있는 시드");
            var def = _data.Economy.Stalls;
            int seen = 0;
            long end = 4L * SimClock.MinutesPerDay;
            while (w.Clock.Tick < end)
            {
                w.Tick();
                foreach (var c in w.Characters.Present())
                {
                    if (c.Activity != Activity.Vending) continue;
                    Assert.IsTrue(w.Economy.Stalls.Vending(w, c.Id), $"{c.Name}: 좌판 주인이고 저녁 장일 때만 선다(장이 끝나면 접는다) — {w.Clock.Day}일 {w.Clock.Hour}:{w.Clock.Minute:00}, 좌판 {w.Economy.Stalls.StallOf(c.Id)?.ToString() ?? "없음"}, 정한 틱 {w.Economy.Stalls.ChosenTick}, 행동 시작 {c.Action?.StartTick}");
                    Assert.IsTrue(w.Economy.Stalls.StallOf(c.Id).HasValue, "좌판 주인");
                    Assert.AreNotEqual("innkeeper", c.JobId, "가게 직무는 좌판에 서지 않는다");
                    Assert.AreNotEqual("cook", c.JobId);
                    var seat = w.Map.Seats.Of(c.Id);
                    Assert.IsNotNull(seat, "상인 자리를 쥐었다");
                    Assert.AreEqual(w.Economy.Stalls.StallOf(c.Id).Value, seat.FurnitureIndex, "자기 노점");
                    Assert.IsTrue(seat.Serves(def.Place, nameof(Activity.Vending)));
                    Assert.AreEqual(seat.Tile, c.Position, "상인 자리 칸에 선다");
                    seen++;
                }
            }
            Assert.Greater(seen, 0, "나흘 안에 좌판에 선 저녁이 있다");
            Assert.IsTrue(w.Economy.Conserved(w), "은화 보존");
        }

        [Test]
        public void CookShopsInputAtAStallCustomerSeatAndSilverIsConserved()
        {
            var w = NewWorld();
            var cook = w.Characters.Present().OrderBy(c => c.Id.Value).First(c => c.JobId != "farmer");
            cook.JobId = "cook";
            cook.InputCredit = 0f;
            w.Economy.Mint(cook.Wallet, 200);
            w.Economy.Market.Deposit(w, Market.Fortress, ItemIds.Food, 300); // 노점까지 걷는 사이 식량이 바닥나지 않게
            var job = _data.Job("cook").Output;
            Assert.IsTrue(ProductionSystem.NeedsInput(w, _data, cook) || w.Economy.Market.Stock(job.Input) == 0, "재료 몫이 없으면 장보기 대상");

            bool shopped = false;
            for (int i = 0; i < 2 * SimClock.MinutesPerDay && !shopped; i++)
            {
                w.Tick();
                if (cook.Activity != Activity.Shopping) continue;
                var seat = w.Map.Seats.Of(cook.Id);
                Assert.IsNotNull(seat);
                Assert.IsTrue(seat.Serves(Place, nameof(Activity.Shopping)), "노점 손님 자리");
                Assert.AreEqual(seat.Tile, cook.Position);
                float before = cook.InputCredit;
                while (cook.Activity == Activity.Shopping) w.Tick();
                Assert.Greater(cook.InputCredit, before, "노점에서 재료를 샀다");
                Assert.LessOrEqual(cook.InputCredit, job.PerHour * _data.Economy.Stalls.ShopInputHours * job.InputPerOutput + 1e-3f, "shopInputHours시간치까지");
                shopped = true;
            }
            Assert.IsTrue(shopped, "요리사가 근무 시간에 노점에 들렀다");
            Assert.IsTrue(w.Economy.Conserved(w), "은화 보존");

            // 팔 자리만큼만 산다: 식사 재고가 상한 2개 앞이면 재료도 2개치까지
            int room = 2;
            int meals = w.Economy.SalesCounter(job.Item).Stock(job.Item);
            if (meals < job.StockCap - room) w.Economy.SalesCounter(job.Item).Deposit(w, Market.Fortress, job.Item, job.StockCap - room - meals);
            w.Economy.Market.Deposit(w, Market.Fortress, job.Input, 50);
            cook.InputCredit = 0f;
            int bought = ProductionSystem.ShopInput(w, _data, cook);
            Assert.LessOrEqual(bought, System.Math.Max(0, job.StockCap - w.Economy.SalesCounter(job.Item).Stock(job.Item)) * job.InputPerOutput + 1e-3f, "재고 상한까지 남은 자리만큼");
            Assert.Greater(bought, 0);
        }

        [Test]
        public void RawMealIsEatenAtAStallOnlyWhenACustomerSeatIsFree()
        {
            var w = NewWorld();
            var eat = _data.Actions.Find(a => a.Id == "L3_Eat");
            var c = w.Characters.Present().OrderBy(x => x.Id.Value).First(x => w.Economy.Market.StockOf(x.Id, ItemIds.Food) == 0 && x.InputCredit < 1f);
            int food = w.Economy.Price(w, ItemIds.Food);
            Silver.Transfer(c.Wallet, w.Economy.Treasury, c.Wallet.Balance - food); // 날식량 값만 남긴다
            Assert.AreEqual(MealMethods.Raw, w.Economy.MealMethodFor(w, c), "전제: 쓸 방법이 날식량");
            Assert.AreEqual(Place, LifeActionSystem.PlaceOf(w, eat.Exec, c, _data), "노점에서 사 먹는다");

            // 손님 자리를 모두 남이 쥐면 원래 장소에서 먹는다(자리 때문에 굶지 않는다)
            var others = w.Characters.Present().Where(x => x.Id != c.Id).OrderBy(x => x.Id.Value).ToList();
            int k = 0;
            foreach (var s in w.Map.Seats.All.Where(s => s.Serves(Place, nameof(Activity.Eating))).ToList())
                s.Occupant = others[k++].Id;
            Assert.AreEqual(eat.Exec.Place, LifeActionSystem.PlaceOf(w, eat.Exec, c, _data));

            // 식당에서 먹을 수 있으면(돈이 넉넉하고 식사 재고) 노점에 가지 않는다
            foreach (var s in w.Map.Seats.All) if (s.Serves(Place, nameof(Activity.Eating))) s.Occupant = null;
            w.Economy.Mint(c.Wallet, 50);
            w.Economy.Canteen.Deposit(w, Market.Fortress, ItemIds.Meal, 3);
            Assert.AreNotEqual(MealMethods.Raw, w.Economy.MealMethodFor(w, c));
            Assert.AreEqual(eat.Exec.Place, LifeActionSystem.PlaceOf(w, eat.Exec, c, _data));
        }
    }
}
