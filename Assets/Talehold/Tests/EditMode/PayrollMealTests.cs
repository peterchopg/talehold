using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class PayrollMealTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static (World world, List<Character> people) EconWorld(int n, int wallet, int treasury, string job = "none")
        {
            var world = new World(1UL, 0, RunPhase.Life, _data.Balance.Log);
            world.AttachEconomy(new EconomyState(_data.Economy, _data.Balance.Log));
            Silver.Mint(world.Economy.Treasury, treasury);
            JobAssignment.RegisterCommands(world, _data);
            var people = new List<Character>();
            for (int i = 0; i < n; i++)
            {
                var c = new Character(world.Ids.NextCharacter(), "t", "T" + i, "human", "adult", _data.Balance.Log) { JobId = job };
                for (int s = 0; s < StatBlock.Count; s++) c.Stats[(StatId)s] = 10;
                Silver.Mint(c.Wallet, wallet);
                world.Characters.Add(c);
                people.Add(c);
            }
            return (world, people);
        }

        // ---------- 단계 4: 식사 순서 ----------

        [Test]
        public void Meal_FallsBackFromCanteenToRawFoodToStarving()
        {
            var (world, p) = EconWorld(2, wallet: 10, treasury: 0);
            var econ = world.Economy;
            var eater = p[0];
            econ.Canteen.Deposit(world, p[1].Id, ItemIds.Meal, 1);
            econ.Market.Deposit(world, p[1].Id, ItemIds.Food, 1);

            Assert.IsTrue(econ.Eat(world, eater, _data.MoodFactors));
            Assert.IsTrue(eater.MoodFactors.Has("good_meal"), "식당 식사");
            Assert.AreEqual(6, eater.Wallet.Balance, "식사 4");

            Assert.IsTrue(econ.Eat(world, eater, _data.MoodFactors));
            Assert.IsTrue(eater.MoodFactors.Has("rough_meal"), "식당 재고가 없으면 날식량");

            Assert.IsFalse(econ.CanEat(world, eater));
            Assert.IsFalse(econ.Eat(world, eater, _data.MoodFactors), "아무것도 없으면 굶는다");
            Assert.IsTrue(eater.MoodFactors.Has("missed_meal"));
            CollectionAssert.AreEquivalent(new[] { "canteen", "raw", "starve" }, econ.MealsByMethod.Keys);
        }

        [Test]
        public void UnemployedResidentSavesLastMealMoneyByEatingCheaperFruit()
        {
            var (w, p) = EconWorld(2, wallet: 4, treasury: 0);
            var e = w.Economy;
            e.Canteen.Deposit(w, p[1].Id, ItemIds.Meal, 1);
            e.Market.Deposit(w, p[1].Id, ItemIds.Fruit, 1);
            Assert.AreEqual(MealMethods.Raw, e.MealMethodFor(w, p[0]));
            Assert.IsTrue(e.Eat(w, p[0], _data.MoodFactors));
            Assert.AreEqual(2, p[0].Wallet.Balance);
            Assert.AreEqual(1, e.Canteen.Stock(ItemIds.Meal));
        }

        [Test]
        public void RawFruitUsesOwnLotThenBuysFromSeller()
        {
            var (w, p) = EconWorld(2, wallet: 10, treasury: 0);
            var e = w.Economy;
            e.Market.Deposit(w, p[1].Id, ItemIds.Fruit, 1);
            e.Market.Deposit(w, p[0].Id, ItemIds.Fruit, 1);
            Assert.AreEqual(MealMethods.Own, e.MealMethodFor(w, p[0]));
            Assert.IsTrue(e.Eat(w, p[0], _data.MoodFactors));
            Assert.AreEqual(10, p[0].Wallet.Balance);
            Assert.AreEqual(MealMethods.Raw, e.MealMethodFor(w, p[0]));
            Assert.IsTrue(e.Eat(w, p[0], _data.MoodFactors));
            Assert.Less(p[0].Wallet.Balance, 10);
            Assert.AreEqual(0, e.Market.Stock(ItemIds.Fruit));
        }

        [Test]
        public void HungryResidentRequestsFoodWorkAndCanAcceptOrRecover()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var c = w.Characters.Present().First();
            c.JobId = JobKinds.None;
            Silver.Burn(c.Wallet, c.Wallet.Balance);
            Silver.Mint(w.Economy.Treasury, 1000);
            c.Needs[0] = 100;
            JobAssignment.ReviewRequest(w, _data, c);
            Assert.Greater(_data.Job(c.RequestedJob).Wage, 0);
            Assert.IsFalse(c.RequestsFoodAccess);
            c.Needs[0] = 0;
            JobAssignment.ReviewRequest(w, _data, c);
            Assert.IsTrue(c.RequestsFoodAccess);
            string requested = c.RequestedJob;
            Assert.AreEqual(JobKinds.None, c.JobId);
            Silver.Mint(c.Wallet, 100);
            w.Economy.Market.Deposit(w, c.Id, ItemIds.Food, 1);
            JobAssignment.ReviewRequest(w, _data, c);
            Assert.IsNull(c.RequestedJob);
            Silver.Burn(c.Wallet, c.Wallet.Balance);
            JobAssignment.ReviewRequest(w, _data, c);
            w.Enqueue(new AssignJobCommand(c.Id, requested));
            w.Tick();
            Assert.AreEqual(requested, c.JobId);
            Assert.IsNull(c.RequestedJob);
        }

        [Test]
        public void Meal_NoMoneyMeansStarving()
        {
            var (world, p) = EconWorld(2, wallet: 1, treasury: 0);
            world.Economy.Canteen.Deposit(world, p[1].Id, ItemIds.Meal, 5);
            Assert.IsFalse(world.Economy.CanEat(world, p[0]), "돈이 없으면 식사 방법 1~3이 모두 불가 (13.12)");
            Assert.IsFalse(world.Economy.Eat(world, p[0], _data.MoodFactors));
        }

        [Test]
        public void Meal_StarvingEatActionDoesNotRestoreHunger()
        {
            var world = NewRun.Create(_data, 5UL, "first_winter", RunPhase.Life);
            var c = world.Characters.All[0];
            foreach (var o in world.Characters.All.Skip(1)) o.Status = CharacterStatus.Away;
            c.Needs[0] = 40f;
            // 은화·자기 식량을 먼저 없앤다. 그러지 않으면 날식량을 사러 노점(13.6 rawMealPlace)으로 가고,
            // 멀리 걷는 동안 최소 유지 시간이 지나 다른 행동으로 바뀐다(시작 주민 구성에 따라 달라진다).
            Silver.Burn(c.Wallet, c.Wallet.Balance);
            while (world.Economy.Market.TakeOwn(c.Id, ItemIds.Food)) { } // 시작 재고를 맡은 농부라도 자기 몫이 없게 (13.7 자기 식량)
            c.InputCredit = 0f;
            var canteen = world.Map.Def.Buildings.First(b => b.Place == "canteen");
            c.Position = new Tile(canteen.Rect[0] + canteen.Rect[2] / 2, canteen.Rect[1] + canteen.Rect[3] / 2);
            var eat = _data.Actions.Single(a => a.Id == "L3_Eat");
            Talehold.Sim.AI.LifeActionSystem.Start(world, c, eat, _data);
            int guard = 0;
            var meal = c.Action; // 끝나는 틱에 다음 행동이 바로 골라지므로 시작한 식사 행동을 잡아 둔다
            while (!meal.Completed && guard++ < 400) world.Tick();
            Assert.IsTrue(meal.Completed, "식사 행동이 끝난다");
            Assert.Less(c.Need(NeedIds.Hunger), 40f, "굶으면 배고픔 회복이 없다");
            Assert.IsTrue(c.MoodFactors.Has("missed_meal"));
        }

        // ---------- 단계 5: 급여 ----------

        [Test]
        public void Payroll_PaysWagesAndLogsDailyTotal()
        {
            var (world, p) = EconWorld(2, 0, 100, "soldier");
            new Payroll(_data).Run(world);
            Assert.IsTrue(p.All(c => c.Wallet.Balance == 12));
            Assert.AreEqual(76, world.Economy.Treasury.Balance);
            var fact = world.Log.Volatile.Single(e => e.SubType == "DailyPayroll");
            Assert.AreEqual(-24f, world.Economy.Treasury.Ledger.Items.Single(x => x.Entry == fact.Id).Delta, "지출은 금고 장부에 −");
            Assert.IsEmpty(world.Economy.Arrears);
        }

        [Test]
        public void Payroll_ShortTreasuryPaysProRataAndRecordsArrearsWithCauses()
        {
            var (world, p) = EconWorld(3, 0, 50, "soldier"); // 오늘 합 36
            var payroll = new Payroll(_data);
            payroll.Run(world); // 50 → 14
            for (int i = 0; i < SimClock.MinutesPerDay; i++) world.Clock.Advance();
            payroll.Run(world); // 14 < 36: 각자 floor(12 × 14/36) = 4

            Assert.IsTrue(p.All(c => c.Wallet.Balance == 16), "비율 분배, floor");
            Assert.AreEqual(2, world.Economy.Treasury.Balance, "남는 은화는 금고에");
            Assert.AreEqual(3, world.Economy.Arrears.Count);
            Assert.IsTrue(world.Economy.Arrears.All(a => a.Amount == 8));

            var low = world.Log.Permanent.Single(e => e.SubType == "TreasuryLow");
            var payrollFact = world.Log.Get(low.Causes[0].Entry);
            Assert.AreEqual("DailyPayroll", payrollFact.SubType, "금고 부족의 원인 = 지출 기여자");
            Assert.AreEqual(Tier.Permanent, payrollFact.Tier, "인용되면 승격");

            var started = world.Log.Permanent.Where(e => e.SubType == "WageArrearsStarted").ToList();
            Assert.AreEqual(3, started.Count);
            Assert.IsTrue(started.All(e => e.Causes.Single().Entry == low.Id), "체불의 원인 = 금고 부족");
            Assert.AreEqual(2, world.Economy.FirstArrearsDay);
        }

        [Test]
        public void Payroll_RepaysOldestArrearsFirstAndClosesRecord()
        {
            var (world, p) = EconWorld(2, 0, 0, "soldier");
            var payroll = new Payroll(_data);
            payroll.Run(world); // 0원: 둘 다 12씩 밀림
            Assert.AreEqual(2, world.Economy.Arrears.Count);

            for (int i = 0; i < SimClock.MinutesPerDay; i++) world.Clock.Advance();
            Silver.Mint(world.Economy.Treasury, 30); // 밀린 24 + 오늘 6만큼
            payroll.Run(world);

            Assert.AreEqual(12 + 3, p[0].Wallet.Balance, "밀린 급여를 먼저 갚고 남은 6을 오늘 급여 비율로");
            Assert.IsTrue(world.Economy.Arrears.All(a => a.Amount == 9), "오늘 못 준 9가 새로 밀린다");
            Assert.AreEqual(2, world.Log.Permanent.Count(e => e.SubType == "ArrearsPaid"));
            Assert.IsTrue(p[0].MoodFactors.Has("arrears_paid"));
        }

        [Test]
        public void Payroll_LongArrearsHurtLoyaltyWithStartFactAsCause()
        {
            var (world, p) = EconWorld(1, 0, 0, "soldier");
            var c = p[0];
            c.LoyaltyTrack.SetInitial(50f);
            var payroll = new Payroll(_data);
            for (int day = 1; day <= 4; day++)
            {
                payroll.Run(world);
                for (int i = 0; i < SimClock.MinutesPerDay; i++) world.Clock.Advance();
            }
            var rec = world.Economy.Arrears.Single();
            Assert.AreEqual(48, rec.Amount);
            Assert.IsTrue(c.MoodFactors.Has("wage_arrears"), "3~6일 단계");
            Assert.IsFalse(c.MoodFactors.Has("wage_arrears_short"));
            Assert.AreEqual(48f, c.Loyalty, 1e-4, "3·4일째 매일 −1");
            Assert.AreEqual(rec.StartFact, c.LoyaltyTrack.Ledger.TopContributors(1, -1, world.Clock.Tick).Single().entry,
                "충성 장부의 원인 = 급여가 밀리기 시작함");
            Assert.AreEqual(rec.StartFact, c.MoodFactors.Items.Single(f => f.DefId == "wage_arrears").Source);
        }

        // ---------- 직무 배치 ----------

        [Test]
        public void AssignJob_ChangesJobWithCommandFactAndRejections()
        {
            var (world, p) = EconWorld(1, 0, 0, "farmer");
            var c = p[0];
            world.Enqueue(new AssignJobCommand(c.Id, "soldier"));
            world.Enqueue(new AssignJobCommand(c.Id, "soldier"));
            world.Enqueue(new AssignJobCommand(c.Id, "pirate"));
            world.Enqueue(new AssignJobCommand(new CharacterId(99), "farmer"));
            world.Tick();

            Assert.AreEqual("soldier", c.JobId);
            var h = world.Commands.History;
            Assert.IsTrue(h[0].Result.Accepted);
            Assert.AreEqual("err.same_job", h[1].Result.ErrorKey);
            Assert.AreEqual("err.unknown_job", h[2].Result.ErrorKey);
            Assert.AreEqual("err.no_character", h[3].Result.ErrorKey);
            Assert.AreEqual("AssignJob", world.Log.Get(((AssignJobCommand)h[0].Command).Fact).SubType);

            world.Enqueue(new AssignJobCommand(c.Id, "farmer")); // 3일 안에 다시
            world.Tick();
            var churn = c.MoodFactors.Items.Single(f => f.DefId == "job_churn");
            Assert.AreEqual(((AssignJobCommand)world.Commands.History[4].Command).Fact, churn.Source, "기분 요인의 출처 = 명령 사실");
        }

        [Test]
        public void AssignJob_NewJobProducesLessWhileAdapting()
        {
            var (world, p) = EconWorld(1, 0, 0, "none");
            var c = p[0];
            c.Skills.Add(new SkillState("farming", 5));
            var prod = new ProductionSystem(_data);
            world.Enqueue(new AssignJobCommand(c.Id, "farmer"));
            world.Tick();
            float baseRate = _data.Job("farmer").Output.PerHour;
            Assert.AreEqual(baseRate * 0.7f, prod.RatePerHour(world, c, _data.Job("farmer")), 1e-4, "적응 중 ×0.7");
            for (int i = 0; i < 24 * 60; i++) world.Clock.Advance();
            Assert.AreEqual(baseRate, prod.RatePerHour(world, c, _data.Job("farmer")), 1e-4);
        }

        // ---------- 봇과 헤드리스 ----------

        [Test]
        public void BasicBot_StaffsFarmsAndKeepsTwoSoldiers()
        {
            var world = HeadlessRun.Create(_data, 3UL);
            var bot = Bots.Create("basic", _data);
            // 23.4: 밭·훈련소는 지어야 한다. 봇이 규칙 0으로 짓고(08 8.9), 다 지어진 다음 날 아침에 사람을 둔다.
            for (int i = 0; i < 6 * SimClock.MinutesPerDay; i++)
            {
                bot.BeforeTick(world);
                world.Tick();
            }
            Assert.AreEqual(1, world.Map.Facilities.Find("farm").Level, "봇이 밭을 지었다");
            Assert.AreEqual(1, world.Map.Facilities.Find("training_ground").Level, "봇이 훈련소를 지었다");
            var people = world.Characters.All;
            int need = (int)System.Math.Ceiling(people.Count * 3 / (_data.Job("farmer").Output.PerHour * 9f));
            Assert.GreaterOrEqual(people.Count(c => c.JobId == "farmer"), need, string.Join(", ", people.Select(c => c.JobId)));
            Assert.GreaterOrEqual(people.Count(c => c.JobId == "soldier"), 2);
        }

        [Test]
        public void Headless_EconomyMetricsAndConservation()
        {
            var m = HeadlessRun.Run(_data, 2UL, 5, Bots.Create("basic", _data));
            Assert.AreEqual(0, m.ConservationViolationDays, "은화 보존 위반 0 (13.13)");
            Assert.Greater(m.MealsByMethod.Values.Sum(), 0);
            string csv = HeadlessRun.Csv(new[] { m });
            StringAssert.Contains("first_arrears_day", csv);
            StringAssert.Contains("broke_avg", csv);
        }
    }
}
