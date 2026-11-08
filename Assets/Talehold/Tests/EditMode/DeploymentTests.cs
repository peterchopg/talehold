using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    public class DeploymentTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld() => NewRun.Create(_data, 21UL, "first_winter", RunPhase.Life);
        static Character C(World w, int i) => w.Characters.All.OrderBy(c => c.Id.Value).ElementAt(i);

        static string Save(World world, DeploymentPlan plan)
        {
            world.Enqueue(new SaveDeploymentCommand(plan));
            world.Tick();
            foreach (var r in world.Commands.LastRejections)
                if (r.Command is SaveDeploymentCommand) return r.Result.ErrorKey;
            return null;
        }

        [Test]
        public void SaveDeploymentValidatesPlan()
        {
            var world = NewWorld();
            var a = C(world, 0).Id;
            var b = C(world, 1).Id;
            Assert.AreEqual("err.unknown_zone", Save(world, new DeploymentPlan().Add(a, "moat", 0)));
            Assert.AreEqual("err.bad_slot", Save(world, new DeploymentPlan().Add(a, "north_wall", 9)));
            Assert.AreEqual("err.slot_taken", Save(world, new DeploymentPlan().Add(a, "north_wall", 0).Add(b, "north_wall", 0)));
            Assert.AreEqual("err.slot_taken", Save(world, new DeploymentPlan().Add(a, "north_wall", 0).Add(a, "gate", 1)));
            Assert.AreEqual("err.no_character", Save(world, new DeploymentPlan().Add(new CharacterId(999), "gate", 0)));
            var badLeader = new DeploymentPlan().Add(a, "north_wall", 0);
            badLeader.Leaders["north_wall"] = b;
            Assert.AreEqual("err.bad_leader", Save(world, badLeader));
            var badPolicy = new DeploymentPlan().Add(a, "north_wall", 0);
            badPolicy.Engagements["north_wall"] = "berserk";
            Assert.AreEqual("err.unknown_order", Save(world, badPolicy));
            Assert.IsNull(world.Deployment, "거절된 계획은 저장하지 않는다");

            var ok = new DeploymentPlan().Add(a, "north_wall", 0).Add(b, "north_wall", -1);
            Assert.IsNull(Save(world, ok));
            Assert.AreSame(ok, world.Deployment);
            Assert.IsTrue(world.Log.Permanent.Concat(world.Log.Volatile).Any(e => e.SubType == "SaveDeployment"), "명령 사실");
        }

        [Test]
        public void DefaultPlanPutsSoldiersOnTheirDefaultZone()
        {
            var world = NewWorld();
            var plan = DeploymentSystem.DefaultPlan(world, _data);
            var soldiers = world.Characters.All.Where(c => c.JobId != null && _data.Job(c.JobId)?.DefaultZone != null).OrderBy(c => c.Id.Value).ToList();
            Assert.AreEqual(world.Characters.All.Count, plan.Entries.Count, "슬롯이 넉넉하면 모두 배치");
            Assert.AreEqual(plan.Entries.Count, plan.Entries.Select(e => (e.Zone, e.Slot)).Distinct().Count(), "슬롯은 겹치지 않는다");
            for (int i = 0; i < soldiers.Count; i++)
            {
                Assert.AreEqual(soldiers[i].Id, plan.Entries[i].Resident);
                Assert.AreEqual(_data.Job(soldiers[i].JobId).DefaultZone, plan.Entries[i].Zone);
            }
        }

        [Test]
        public void WaveTimeDrivesAlertMusterAndBattle()
        {
            var world = NewWorld();
            int alert = _data.Balance.Battle.AlertMinutes;
            long wave = world.Clock.Tick + alert + 10;
            world.Run.NextWaveTick = wave;

            var deployed = C(world, 0);
            var leader = C(world, 1);
            var evacuee = C(world, 2);
            var plan = new DeploymentPlan().Add(deployed.Id, "gate", 0).Add(leader.Id, "gate", 1);
            plan.Leaders["gate"] = leader.Id;
            plan.Engagements["gate"] = "hold";
            world.Enqueue(new SaveDeploymentCommand(plan));

            for (int i = 0; i < 20 && world.Run.Phase == RunPhase.Life; i++) world.Tick();
            Assert.AreEqual(RunPhase.WaveAlert, world.Run.Phase, "웨이브 시각 − 120분에 경보");
            Assert.IsTrue(world.RequestsPause);

            world.Enqueue(new ConfirmDeploymentCommand());
            world.Tick();
            Assert.AreEqual(RunPhase.Muster, world.Run.Phase);
            world.Tick();
            var gate = world.Map.Def.Zones.First(z => z.Id == "gate");
            Assert.AreEqual(Tile.From(gate.Slots[0]), deployed.Move.Destination ?? deployed.Position, "배치된 주민은 슬롯으로");
            var keep = Tile.From(world.Map.Def.Workplaces["keep"][0]);
            Assert.AreEqual(keep, evacuee.Move.Destination ?? evacuee.Position, "대피자는 성채로");

            while (world.Run.Phase == RunPhase.Muster) world.Tick();
            Assert.AreEqual(RunPhase.Battle, world.Run.Phase);
            Assert.AreEqual(wave, world.Clock.Tick, "웨이브 시각에 전투");
            Assert.AreEqual(Tile.From(gate.Slots[0]), deployed.Position, "2시간이면 배치 위치에 닿는다");

            var battle = world.Battle;
            Assert.IsNotNull(battle);
            CollectionAssert.AreEquivalent(new[] { deployed.Id.Value, leader.Id.Value }, battle.Units.Select(u => u.Key.Id).ToArray(), "계획에 없는 주민(대피자)은 유닛이 아니다");
            Assert.AreEqual("hold", battle.Squad("gate").Engagement);
            Assert.AreEqual(UnitKey.Resident(leader.Id), battle.Leader("gate").Key);
        }

        [Test]
        public void ConfirmWithoutPlanUsesDefaultPlan()
        {
            var world = NewWorld();
            world.Run.NextWaveTick = world.Clock.Tick + _data.Balance.Battle.AlertMinutes;
            world.Tick();
            Assert.AreEqual(RunPhase.WaveAlert, world.Run.Phase);
            world.Enqueue(new ConfirmDeploymentCommand());
            world.Tick();
            Assert.IsNotNull(world.Deployment);
            Assert.AreEqual(DeploymentSystem.DefaultPlan(world, _data).Entries.Count, world.Deployment.Entries.Count);
        }

        [Test]
        public void BattleTickIsOneStepAndTwentyStepsAreOneMinute()
        {
            var world = NewWorld();
            world.Run.NextWaveTick = world.Clock.Tick + _data.Balance.Battle.AlertMinutes;
            world.Tick();
            world.Enqueue(new ConfirmDeploymentCommand());
            while (world.Run.Phase != RunPhase.Battle) world.Tick();

            long minute = world.Clock.Tick;
            float hunger = C(world, 0).Need(NeedIds.Hunger);
            long perMinute = world.Battle.StepsPerGameMinute;
            Assert.AreEqual(20, perMinute);
            for (int i = 0; i < perMinute - 1; i++) world.Tick();
            Assert.AreEqual(minute, world.Clock.Tick, "19스텝까지는 생활 시계가 그대로");
            Assert.AreEqual(perMinute - 1, world.Battle.StepCount);
            world.Tick();
            Assert.AreEqual(minute + 1, world.Clock.Tick, "20스텝 = 게임 1분");
            for (int i = 0; i < perMinute * 30; i++) world.Tick();
            Assert.AreEqual(hunger, C(world, 0).Need(NeedIds.Hunger), "전투 중에는 욕구가 줄지 않는다 (02 2.8)");
        }

        [Test]
        public void WrongPhaseIsRejected()
        {
            var world = NewWorld();
            world.Run.NextWaveTick = world.Clock.Tick + _data.Balance.Battle.AlertMinutes;
            world.Tick();
            world.Enqueue(new ConfirmDeploymentCommand());
            world.Tick();
            Assert.AreEqual(RunPhase.Muster, world.Run.Phase);
            Assert.AreEqual("err.wrong_phase", Save(world, new DeploymentPlan()));
        }
    }
}
