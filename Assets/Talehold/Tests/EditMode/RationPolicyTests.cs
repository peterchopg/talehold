using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Run;
using Talehold.Sim.Save;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>배급 정책·요새 위탁 (13 시작 재고, 13.9 배급 구현 규칙).</summary>
    public class RationPolicyTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static bool HasFarmer(World w) => w.Characters.All.Any(c => _data.Job(c.JobId ?? JobKinds.None)?.Output?.Item == ItemIds.Food);

        /// <summary>농부가 없는 런(기본 SimRunner 시드 12345가 그렇다). 아니면 다음 시드.</summary>
        static World NoFarmerRun()
        {
            for (ulong seed = 12345; seed < 12445; seed++)
            {
                var w = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
                if (!HasFarmer(w)) return w;
            }
            Assert.Fail("농부 없는 시드를 찾지 못했다");
            return null;
        }

        static bool Exec(World w, Command cmd)
        {
            w.Enqueue(cmd);
            w.Commands.ProcessAll(w);
            return w.Commands.History.Last().Result.Accepted;
        }

        [Test]
        public void NoFarmer_FortressConsignsStartingFood()
        {
            var w = NoFarmerRun();
            var eco = w.Economy;
            Assert.AreEqual(_data.Economy.StartMarketFood, eco.Market.Stock(ItemIds.Food), "시작 시장 식량은 시장에");
            Assert.IsTrue(eco.Market.Lots.Where(l => l.Item == ItemIds.Food).All(l => l.Owner.Equals(Market.Fortress)), "위탁 주인 = 요새");
            Assert.AreEqual(_data.Economy.StartStockpile.Food, eco.Stockpile.Food, "창고는 startStockpile만");
            var c = w.Characters.Present().First();
            Assert.IsTrue(eco.CanEat(w, c), "첫날부터 사 먹을 수 있다");
        }

        [Test]
        public void FortressSales_GoToTreasuryAndCloseAsFact()
        {
            var w = NoFarmerRun();
            var eco = w.Economy;
            var c = w.Characters.Present().First();
            int treasury = eco.Treasury.Balance, wallet = c.Wallet.Balance;
            int price = eco.Price(w, ItemIds.Food);
            Assert.IsTrue(eco.Eat(w, c, _data.MoodFactors), "날식량으로 먹는다");
            Assert.AreEqual(wallet - price, c.Wallet.Balance);
            Assert.AreEqual(treasury + price, eco.Treasury.Balance, "세금과 값이 모두 금고로");
            Assert.Greater(eco.StockSalesToday, 0);
            eco.CloseDay(w);
            Assert.AreEqual(0, eco.StockSalesToday);
            Assert.IsTrue(w.Log.Volatile.Concat(w.Log.Permanent).Any(e => e.SubType == "DailyStockSales"));
        }

        [Test]
        public void SetPolicy_ValidatesAndRecordsCommandFact()
        {
            var w = NoFarmerRun();
            Assert.AreEqual(RationOptions.None, w.Policies.Get(PolicyIds.Ration), "기본값 없음");
            Assert.IsFalse(Exec(w, new SetPolicyCommand("nope", "all")));
            Assert.IsFalse(Exec(w, new SetPolicyCommand(PolicyIds.Ration, "lots")));
            Assert.IsFalse(Exec(w, new SetPolicyCommand(PolicyIds.Ration, RationOptions.None)), "같은 선택지");
            Assert.IsTrue(Exec(w, new SetPolicyCommand(PolicyIds.Ration, RationOptions.All)));
            Assert.AreEqual(RationOptions.All, w.Policies.Get(PolicyIds.Ration));
            Assert.IsTrue(w.Policies.FactOf(PolicyIds.Ration).IsValid, "명령 사실");
        }

        [Test]
        public void Ration_FeedsFromStockpileWhenMarketEmpty()
        {
            var w = NoFarmerRun();
            var eco = w.Economy;
            var c = w.Characters.Present().First();
            eco.Market.Remove(ItemIds.Food, eco.Market.Stock(ItemIds.Food));
            Assert.IsFalse(eco.CanEat(w, c), "시장이 비고 배급이 없으면 못 먹는다");
            Exec(w, new SetPolicyCommand(PolicyIds.Ration, RationOptions.All));
            Assert.IsTrue(eco.CanEat(w, c));
            int stock = eco.Stockpile.Food, wallet = c.Wallet.Balance;
            Assert.IsTrue(eco.Eat(w, c, _data.MoodFactors));
            Assert.AreEqual(stock - 1, eco.Stockpile.Food, "창고 식량 1");
            Assert.AreEqual(wallet, c.Wallet.Balance, "무료");
            Assert.AreEqual(1, eco.MealsByMethod[MealMethods.Ration]);
        }

        [Test]
        public void Ration_EmployedOnlyFeedsEmployedJobs()
        {
            var w = NoFarmerRun();
            var eco = w.Economy;
            eco.Market.Remove(ItemIds.Food, eco.Market.Stock(ItemIds.Food));
            Exec(w, new SetPolicyCommand(PolicyIds.Ration, RationOptions.Employed));
            var employed = w.Characters.Present().First();
            var other = w.Characters.Present().Skip(1).First();
            employed.JobId = _data.Jobs.First(j => j.Kind == JobKinds.Employed).Id;
            other.JobId = _data.Jobs.First(j => j.Kind == JobKinds.Livelihood).Id;
            Assert.IsTrue(eco.CanEat(w, employed));
            Assert.IsFalse(eco.CanEat(w, other), "생업 직무는 배급 대상이 아니다");
        }

        [Test]
        public void Ration_CanteenComesFirst()
        {
            var w = NoFarmerRun();
            var eco = w.Economy;
            Exec(w, new SetPolicyCommand(PolicyIds.Ration, RationOptions.All));
            var c = w.Characters.Present().First();
            eco.Canteen.Deposit(w, Market.Fortress, ItemIds.Meal, 1);
            int stock = eco.Stockpile.Food;
            eco.Eat(w, c, _data.MoodFactors);
            Assert.AreEqual(1, eco.MealsByMethod[MealMethods.Canteen], "식당이 먼저");
            Assert.AreEqual(stock, eco.Stockpile.Food);
        }

        [Test]
        public void NoFarmerRun_ResidentsEatOnFirstDay()
        {
            var w = NoFarmerRun();
            for (int i = 0; i < 24 * 60; i++) w.Tick();
            int meals = w.Economy.MealsByMethod.Where(kv => kv.Key != MealMethods.Starve).Sum(kv => kv.Value);
            Assert.Greater(meals, 0, "농부가 없어도 첫날 끼니가 있다");
        }

        [Test]
        public void SetPolicy_SurvivesSaveInput()
        {
            var i = SaveBuilder.ToInput(new SetPolicyCommand(PolicyIds.Ration, RationOptions.Employed), 10);
            var back = (SetPolicyCommand)SaveBuilder.ToCommand(i);
            Assert.AreEqual(PolicyIds.Ration, back.Policy);
            Assert.AreEqual(RationOptions.Employed, back.Option);
        }
    }
}
