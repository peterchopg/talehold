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
    /// <summary>시설 건설·강화·공사·완공 (16.6·16.9 구현 규칙 단계 5, 16.14 단계 5).</summary>
    public class FacilityUpgradeTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static System.Collections.Generic.IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile);

        static World NewWorld() => ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life);

        static CommandResult Send(World w, Command cmd)
        {
            w.Enqueue(cmd);
            w.Tick();
            return w.Commands.History.Last().Result;
        }

        /// <summary>인부 두 명을 둔다 (성의 인부는 정원이 없다).</summary>
        static void HireLaborers(World w)
        {
            foreach (var c in w.Characters.Present().Where(c => c.JobId != "laborer" && c.JobId != "smith").OrderBy(c => c.Id.Value).Take(2))
                Send(w, new AssignJobCommand(c.Id, "laborer"));
        }

        /// <summary>완공 사실이 날 때까지 (최대 days일). 완공 틱, 없으면 −1.</summary>
        static long RunUntilBuilt(World w, int days)
        {
            long limit = w.Clock.Tick + (long)days * SimClock.MinutesPerDay;
            while (w.Clock.Tick < limit && w.Run.Phase == RunPhase.Life)
            {
                w.Tick();
                if (w.Map.Facilities.Queue.Count == 0) return w.Clock.Tick;
            }
            return -1;
        }

        [Test]
        public void OrdersAreCheckedInSpecOrder()
        {
            var w = NewWorld();
            Assert.AreEqual("err.unknown_facility", Send(w, new OrderUpgradeCommand("moon_tower")).ErrorKey);
            Assert.AreEqual("err.facility_built", Send(w, new OrderBuildCommand("smithy")).ErrorKey);
            Assert.AreEqual("err.facility_missing", Send(w, new OrderUpgradeCommand("workshop")).ErrorKey);
            var market = w.Map.Facilities.Find("market").Def; // 수요로만 자라는 시설은 이제 없어 잠시 바꿔 시험한다 (13.6 단계 16b: 시장 both)
            string growth = market.Growth;
            market.Growth = FacilityGrowths.Demand;
            try { Assert.AreEqual("err.demand_only", FacilityOrders.Check(w, "market", false), "수요로만 자라는 시설은 성주가 강화하지 못한다"); }
            finally { market.Growth = growth; }
            Assert.AreEqual("err.requires", Send(w, new OrderBuildCommand("armory")).ErrorKey, "무기고는 대장간 Lv2가 먼저");

            Assert.IsTrue(Send(w, new OrderUpgradeCommand("smithy")).Accepted);
            Assert.AreEqual("err.under_construction", Send(w, new OrderUpgradeCommand("smithy")).ErrorKey);

            w.Economy.Burn(w.Economy.Treasury, w.Economy.Treasury.Balance);
            Assert.AreEqual("err.no_silver", Send(w, new OrderBuildCommand("workshop")).ErrorKey);
        }

        [Test]
        public void AcceptedOrderPrepaysAndRecordsCause()
        {
            var w = NewWorld();
            int silver = w.Economy.Treasury.Balance, material = w.Economy.Stockpile.Material;
            var cost = _data.FacilitiesOf("first_winter").First(f => f.Id == "smithy").Level(2).Cost;
            var cmd = new OrderUpgradeCommand("smithy");
            Assert.IsTrue(Send(w, cmd).Accepted);

            Assert.AreEqual(silver - cost.Silver, w.Economy.Treasury.Balance, "은화 선불");
            Assert.AreEqual(material - cost.Material, w.Economy.Stockpile.Material, "자재 선불");
            Assert.IsTrue(w.Economy.Conserved(w), "나간 은화는 Burn으로 센다");
            var site = w.Map.Facilities.Pending("smithy");
            Assert.AreEqual(2, site.TargetLevel);
            Assert.AreEqual(cost.Work * SimClock.MinutesPerHour, site.RequiredMinutes);
            Assert.AreEqual(1, w.Map.Facilities.Find("smithy").Level, "공사 중에는 이전 레벨");

            var ordered = Facts(w).Last(e => e.SubType == "FacilityOrdered");
            Assert.AreEqual(site.OrderFact, ordered.Id);
            Assert.IsTrue(ordered.Causes.Any(x => x.Entry == cmd.Fact), "원인 = 명령 사실");
        }

        [Test]
        public void SameSeedSameOrdersCompleteOnSameTickWithSameMap()
        {
            long builtA = 0, builtB = 0;
            string hashA = null, hashB = null;
            for (int run = 0; run < 2; run++)
            {
                var w = NewWorld();
                HireLaborers(w);
                Send(w, new OrderUpgradeCommand("smithy"));
                long built = RunUntilBuilt(w, 6);
                Assert.Greater(built, 0, "인부가 일해 완공한다");
                if (run == 0) { builtA = built; hashA = StateHasher.HashText(w); } else { builtB = built; hashB = StateHasher.HashText(w); }
            }
            Assert.AreEqual(builtA, builtB, "같은 틱에 완공");
            Assert.AreEqual(hashA, hashB, "같은 상태 (맵·자리·시설 레벨 포함)");
        }

        [Test]
        public void CompletionRecomposesRunMapAndNewSeatIsUsed()
        {
            var w = NewWorld();
            HireLaborers(w);
            Send(w, new OrderUpgradeCommand("smithy"));
            Assert.Greater(RunUntilBuilt(w, 6), 0);

            var lv2 = _data.FacilitiesOf("first_winter").First(f => f.Id == "smithy").Level(2);
            Assert.AreEqual(2, w.Map.Facilities.Find("smithy").Level);
            Assert.IsNull(w.Map.Facilities.Pending("smithy"));
            CollectionAssert.AreEqual(lv2.Building.Rect, w.Map.Def.Buildings.First(b => b.Place == "smithy").Rect, "런 맵은 Lv2 건물");
            Assert.IsFalse(_data.Map("first_winter").Buildings.Any(b => b.Place == "smithy"), "데이터의 맵은 그대로 (대장간은 지어야 하는 시설, 23.4)");
            var anvils = w.Map.Seats.All.Where(s => s.Serves("smithy", "Working")).ToList();
            Assert.AreEqual(2, anvils.Count, "Lv2 모루 2");
            foreach (var c in w.Characters.Present()) Assert.IsTrue(w.Map.Grid.IsWalkable(c.Position), "막힌 칸에 선 주민은 없다");

            var built = Facts(w).Last(e => e.SubType == "FacilityBuilt");
            Assert.AreEqual(Facts(w).Last(e => e.SubType == "FacilityOrdered").Id, built.Causes[0].Entry, "완공의 원인 = 주문 사실");
            Assert.AreEqual(built.Id, w.Map.Facilities.Find("smithy").LastChangeFact, "완공 사실이 그 시설의 마지막 변화 (05 5.4 함께 먹는 자리의 원인)");

            // 정원이 2로 늘어 두 번째 대장장이를 받고, 둘이 모루 두 개를 함께 쓴다 (새 자리).
            Assert.AreEqual(2, w.Map.Facilities.JobCapacity(_data, "smith"));
            while (FacilityLevels.JobCount(w, "smith") < 2)
            {
                var c = w.Characters.Present().Where(x => x.JobId != "smith" && x.JobId != "laborer").OrderBy(x => x.Id.Value).First();
                Assert.IsTrue(Send(w, new AssignJobCommand(c.Id, "smith")).Accepted);
            }
            bool both = false;
            for (int i = 0; i < 2 * SimClock.MinutesPerDay && !both && w.Run.Phase == RunPhase.Life; i++)
            {
                w.Tick();
                both = anvils.All(s => s.Occupant.HasValue) || w.Map.Seats.All.Where(s => s.Serves("smithy", "Working")).All(s => s.Occupant.HasValue);
            }
            Assert.IsTrue(both, "완공 뒤 늘어난 모루 자리를 쓴다");
        }
    }
}
