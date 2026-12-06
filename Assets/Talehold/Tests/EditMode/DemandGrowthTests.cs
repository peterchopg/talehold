using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>수요 성장 (16.7 구현 규칙 단계 7, 16.14 단계 7).</summary>
    public class DemandGrowthTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld() => NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
        static IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile);

        /// <summary>그날 식당 자리가 없어 n명이 빠졌다.</summary>
        static void Crowd(World w, string place, int n)
        {
            foreach (var c in w.Characters.Present().OrderBy(c => c.Id.Value).Take(n)) w.Map.Facilities.NoteTurnedAway(place, c.Id);
        }

        /// <summary>시장에서 하루에 은화 amount 정도를 거래한다.</summary>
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

        [Test]
        public void CrowdedCanteenGrowsAfterStreakWithCauses()
        {
            var w = NewWorld();
            var demand = new FacilityDemandSystem(_data);
            var canteen = w.Map.Facilities.Find("canteen");
            int grow = (int)canteen.Def.Demand.Grow[0];

            Crowd(w, "canteen", grow); demand.Run(w);
            Crowd(w, "canteen", grow - 1); demand.Run(w);
            Assert.AreEqual(0, canteen.BusyDays, "기준 아래인 날이 끼면 연속이 끊긴다");

            for (int day = 0; day < canteen.Def.Demand.GrowDays; day++) { Crowd(w, "canteen", grow); demand.Run(w); }
            Assert.AreEqual(2, canteen.Level, "붐빈 날이 이어지면 한 단계 커진다");
            Assert.AreEqual(0, canteen.BusyDays);
            CollectionAssert.AreEqual(canteen.Def.Level(2).Building.Rect, w.Map.Def.Buildings.First(b => b.Place == "canteen").Rect, "맵도 Lv2");

            var grew = Facts(w).Last(e => e.SubType == "FacilityGrew");
            var busy = Facts(w).Where(e => e.SubType == "FacilityBusy").Select(e => e.Id).ToList();
            Assert.AreEqual(canteen.Def.Demand.GrowDays, grew.Causes.Count, "원인 = 연속된 붐빈 날 사실");
            Assert.IsTrue(grew.Causes.All(x => busy.Contains(x.Entry)));
            Assert.AreEqual(grew.Id, canteen.LastChangeFact, "커진 사실이 그 시설의 마지막 변화 (05 5.4 함께 먹는 자리의 원인)");
        }

        [Test]
        public void MarketGrowsWithTradeAndShrinksWhenTradeStops()
        {
            var w = NewWorld();
            var demand = new FacilityDemandSystem(_data);
            var market = w.Map.Facilities.Find("market");
            int grow = (int)market.Def.Demand.Grow[0];

            // 풍작: 하루 거래가 넉넉하면 7일 합이 기준을 넘는다.
            for (int day = 0; day < 10 && market.Level == 1; day++) { Trade(w, grow / 2); demand.Run(w); }
            Assert.AreEqual(2, market.Level, "거래가 기준을 넘는 날이 이어지면 시장이 커진다");

            // 체불: 지갑이 비어 거래가 끊기면 7일 합이 줄고, 한산한 날이 이어지면 작아진다.
            // (거래를 멈춘 직후에는 7일 창에 거래가 남아 한 번 더 커질 수 있다.)
            for (int day = 0; day < 40 && market.Level > 1; day++) demand.Run(w);
            Assert.AreEqual(1, market.Level, "거래가 끊기면 시장이 작아진다");
            var shrank = Facts(w).Last(e => e.SubType == "FacilityShrank");
            var quiet = Facts(w).Where(e => e.SubType == "FacilityQuiet").Select(e => e.Id).ToList();
            Assert.AreEqual(System.Math.Min(market.Def.Demand.ShrinkDays, _data.Balance.Log.MaxCausesStored), shrank.Causes.Count, "최근 한산한 날부터 저장 한도만큼");
            Assert.IsTrue(shrank.Causes.All(x => quiet.Contains(x.Entry)), "원인 = 연속된 한산한 날 사실");

            for (int day = 0; day < 10; day++) demand.Run(w);
            Assert.AreEqual(1, market.Level, "Lv1 아래로는 줄지 않는다");
        }

        [Test]
        public void GrowthWaitsWhileUnderConstruction()
        {
            var w = NewWorld();
            var demand = new FacilityDemandSystem(_data);
            w.Enqueue(new OrderUpgradeCommand("canteen"));
            w.Tick();
            Assert.IsNotNull(w.Map.Facilities.Pending("canteen"));
            var canteen = w.Map.Facilities.Find("canteen");
            for (int day = 0; day < canteen.Def.Demand.GrowDays; day++) { Crowd(w, "canteen", 10); demand.Run(w); }
            Assert.AreEqual(1, canteen.Level, "공사 중에는 커지지 않는다");
            Assert.IsTrue(Facts(w).Any(e => e.SubType == "FacilityGrowthBlocked"));
            Assert.AreEqual(canteen.Def.Demand.GrowDays, canteen.BusyDays, "연속 일수는 그대로");
        }

        [Test]
        public void TurnedAwayCountsEachResidentOncePerDay()
        {
            var w = NewWorld();
            var c = w.Characters.Present().First();
            w.Map.Facilities.NoteTurnedAway("tavern", c.Id);
            w.Map.Facilities.NoteTurnedAway("tavern", c.Id);
            w.Map.Facilities.NoteTurnedAway("nowhere", c.Id);
            Assert.AreEqual(1, w.Map.Facilities.Find("tavern").TurnedAwayCount);
            new FacilityDemandSystem(_data).Run(w);
            Assert.AreEqual(0, w.Map.Facilities.Find("tavern").TurnedAwayCount, "하루가 지나면 다시 센다");
        }

        [Test]
        public void ValidatorRequiresDemandForDemandGrowth()
        {
            var good = _data.FacilitiesOf("first_winter").First(f => f.Id == "tavern");
            var bad = new FacilityDef { Id = good.Id, Zone = good.Zone, Kind = good.Kind, Growth = good.Growth, Plot = good.Plot, Levels = good.Levels,
                Demand = new FacilityDemandDef { Metric = "vibes", Grow = { 1f } } };
            var none = new FacilityDef { Id = "canteen", Zone = "food", Kind = "optional", Growth = "both", Plot = new[] { 1, 1, 2, 2 },
                Levels = { new FacilityLevelDef(), new FacilityLevelDef() } };
            var data = new GameData { Balance = new BalanceDef(), Furniture = _data.Furniture, Jobs = _data.Jobs };
            data.Maps.Add(_data.Map("first_winter"));
            data.Facilities["first_winter"] = new List<FacilityDef> { bad, none };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors.Where(e => e.ToString().Contains("facilities.json")));
            StringAssert.Contains("demand.metric 'vibes'", all);
            StringAssert.Contains("demand.grow는 레벨 수 − 1", all);
            StringAssert.Contains("demand가 있어야 합니다", all);
        }
    }
}
