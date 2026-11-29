using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.BattleProto;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>전투 화면 프로토타입의 전선 분류 (4방면 접근로 → 성벽·성문 구역, 횡 화면 투영).</summary>
    public class BattleFrontsTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [Test]
        public void FourApproachesMapToWallsAndGate()
        {
            var fronts = BattleFronts.Build(_data.Map("first_winter"));
            Assert.AreEqual(4, fronts.Count);
            string ZoneOf(string approach) => fronts.Single(f => f.Approach == approach).Zone;
            Assert.AreEqual("north_wall", ZoneOf("north"));
            Assert.AreEqual("gate", ZoneOf("south"));
            Assert.AreEqual("west_wall", ZoneOf("west"));
            Assert.AreEqual("east_wall", ZoneOf("east"));
            var north = fronts.Single(f => f.Approach == "north");
            Assert.Less(north.Out.Y, -0.9f, "북쪽 전선의 바깥은 y가 줄어드는 쪽");
        }

        [Test]
        public void OutsideIsPositiveAlongTheFront()
        {
            var def = _data.Map("first_winter");
            var north = BattleFronts.Build(def).Single(f => f.Approach == "north");
            Assert.Greater(BattleFronts.Project(north, new Vec2(32f, -2f)).along, 0f, "성 밖(북쪽)은 +");
            Assert.Less(BattleFronts.Project(north, BattleFronts.KeepCenter(def)).along, 0f, "성채는 −");
        }

        [Test]
        public void ProtoCampaignSendsEnemiesFromAllFourDirections()
        {
            var world = NewRun.Create(_data, 28UL, "first_winter", RunPhase.Life, "proto_fronts");
            var wave = world.Waves.First();
            Assert.AreEqual(4, wave.Approaches.Count);
            Assert.AreEqual(1, wave.Def.Day);
        }

        [Test]
        public void StatusCountsDeployedResidentsByZoneAndEnemiesByDirection()
        {
            var world = NewRun.Create(_data, 51UL, "first_winter", RunPhase.Life);
            var plan = new DeploymentPlan();
            var two = world.Characters.All.OrderBy(c => c.Id.Value).Take(2).ToList();
            plan.Add(two[0].Id, "north_wall", 0);
            plan.Add(two[1].Id, "gate", 0);
            world.Enqueue(new SaveDeploymentCommand(plan));
            world.Run.NextWaveTick = world.Clock.Tick + _data.Balance.Battle.AlertMinutes + 1;
            while (world.Run.Phase != RunPhase.WaveAlert) world.Tick();
            world.Enqueue(new ConfirmDeploymentCommand());
            while (world.Run.Phase != RunPhase.Battle) world.Tick();
            var battle = world.Battle;
            battle.SpawnEnemy(_data.Enemy("raider"), "north");

            var fronts = BattleFronts.Build(world.Map.Def);
            var status = BattleFronts.Status(battle, fronts, BattleFronts.KeepCenter(world.Map.Def));
            var n = status.Single(s => s.Front.Approach == "north");
            var s2 = status.Single(s => s.Front.Approach == "south");
            Assert.AreEqual(1, n.Allies);
            Assert.GreaterOrEqual(n.Enemies, 1);
            Assert.AreEqual(1, s2.Allies);
        }
    }
}
