using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>공사 자재 나르기 (20.4 3단계): 자재가 현장에 닿은 만큼만 공사가 진행된다.</summary>
    public class MaterialHaulTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld() => ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life);

        static CommandResult Send(World w, Command cmd)
        {
            w.Enqueue(cmd);
            w.Tick();
            return w.Commands.History.Last().Result;
        }

        [Test]
        public void StoreTileIsWalkableAndReachable()
        {
            var w = NewWorld();
            var store = HaulSystem.StoreOf(w);
            Assert.IsTrue(store.HasValue, "창고 칸이 있다");
            Assert.AreEqual("storehouse", store.Value.facility);
            Assert.IsTrue(w.Map.Grid.IsWalkable(store.Value.tile), "창고 칸은 걸을 수 있다");
            Assert.IsTrue(w.Map.Grid.Reachable(w.Map.Spawn)[w.Map.Grid.Index(store.Value.tile)], "시작점에서 닿는다");
        }

        [Test]
        public void WorkStopsAtTheShareOfDeliveredMaterial()
        {
            var w = NewWorld();
            int material = w.Economy.Stockpile.Material;
            Assert.IsTrue(Send(w, new OrderUpgradeCommand("smithy")).Accepted);
            var site = w.Map.Facilities.Queue[0];
            Assert.AreEqual(25, site.MaterialNeeded, "선불로 뺀 자재가 필요 자재가 된다");
            Assert.AreEqual(0, site.MaterialDelivered);
            Assert.AreEqual(material - 25, w.Economy.Stockpile.Material, "창고 자재는 선불로 빠진다");

            var builder = w.Characters.Present().OrderBy(c => c.Id.Value).First();
            builder.JobId = "laborer";
            builder.Activity = Activity.Working;
            builder.Position = ConstructionSite.SpotFor(w.Map, builder.Id).Value;
            var system = new FacilityConstructionSystem(_data);
            for (int i = 0; i < 30; i++) system.Tick(w);
            Assert.AreEqual(0f, site.WorkMinutes, "자재가 없으면 작업분이 쌓이지 않는다");
            Assert.IsTrue(site.WaitingMaterial);

            site.MaterialDelivered = 10;
            for (int i = 0; i < site.RequiredMinutes; i++) system.Tick(w);
            Assert.AreEqual(site.RequiredMinutes * 10f / 25f, site.WorkMinutes, 0.01f, "받은 비율까지만 쌓인다");
            Assert.AreEqual(1, w.Map.Facilities.Find("smithy").Level, "다 받기 전에는 완공하지 않는다");

            site.MaterialDelivered = 25;
            for (int i = 0; i < site.RequiredMinutes; i++) system.Tick(w);
            Assert.AreEqual(2, w.Map.Facilities.Find("smithy").Level, "다 받으면 완공한다");
        }

        [Test]
        public void LaborersCarryMaterialFromStoreToSiteAndBuildingFinishes()
        {
            var w = NewWorld();
            foreach (var c in w.Characters.Present().OrderBy(c => c.Id.Value).Take(2)) w.Enqueue(new AssignJobCommand(c.Id, "laborer"));
            w.Tick();
            Assert.IsTrue(Send(w, new OrderUpgradeCommand("smithy")).Accepted);
            var site = w.Map.Facilities.Queue[0];
            bool sawCarry = false;
            for (int i = 0; i < 6 * 24 * 60 && w.Map.Facilities.Find("smithy").Level < 2; i++)
            {
                w.Tick();
                sawCarry |= w.Characters.Present().Any(c => c.Carrying?.Item == ItemIds.Material && c.Move.Moving);
                Assert.LessOrEqual(site.WorkMinutes, site.WorkCap + 0.001f, "작업분은 받은 자재 상한을 넘지 않는다");
            }
            Assert.IsTrue(sawCarry, "자재를 들고 걷는 주민이 있다");
            Assert.AreEqual(2, w.Map.Facilities.Find("smithy").Level, "자재가 다 닿아 완공한다");
            var all = w.Log.Permanent.Concat(w.Log.Volatile).ToList();
            var hauled = all.Where(e => e.SubType == "Hauled" && e.TextKey == "log.haul.HauledMaterial").ToList();
            Assert.IsNotEmpty(hauled, "자재 나르기 사실");
            var orderFact = all.First(e => e.SubType == "FacilityOrdered").Id;
            Assert.IsTrue(hauled.All(e => e.Causes.Any(x => x.Entry == orderFact)), "원인 = 공사 주문 사실");
        }

        [Test]
        public void MaterialWithNowhereToGoReturnsToTheStore()
        {
            var w = NewWorld();
            int material = w.Economy.Stockpile.Material;
            var c = w.Characters.Present().First();
            var load = new Cargo(ItemIds.Material);
            load.Lots.Add(new PileLot(Market.Fortress, 7, default, 0));
            c.Carrying = load;
            w.Haul.Deliver(w, c);
            Assert.IsNull(c.Carrying);
            Assert.AreEqual(material + 7, w.Economy.Stockpile.Material, "공사가 없으면 창고 자재로 돌아간다");
        }
    }
}
