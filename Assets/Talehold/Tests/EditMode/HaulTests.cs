using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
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
        }

        static World NewWorld() => ClassicRun.Create(_data, 7UL, "first_winter", RunPhase.Life);
        static ActionDef Haul => _data.Actions.Find(a => a.Id == "L16_Haul");
        static int MarketFood(World w) => w.Economy.Market.Stock(ItemIds.Food);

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
