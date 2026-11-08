using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>W6 전투 밸런스: 성채 피해, 퇴각 시한, basic 봇 규칙 8 (06 6.3·6.9·6.13, 08 8.9).</summary>
    public class BattleBalanceTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static BattleSim Empty()
        {
            var world = NewRun.Create(_data, 31UL, "first_winter", RunPhase.Life);
            return new BattleSim(world.Map, _data, world.Rng[RngStream.Combat]);
        }

        [Test]
        public void KeepTakesSiegeDamageNotWeaponDamage()
        {
            var battle = Empty();
            var raider = battle.SpawnEnemy(_data.Enemy("raider"), "north");
            for (int i = 0; i < 20000 && raider.Enemy.Structure != Structure.Keep; i++) battle.Step();
            Assert.AreEqual(Structure.Keep, raider.Enemy.Structure);
            float before = battle.KeepHp;
            for (int i = 0; i < 2000 && battle.KeepHp == before; i++) battle.Step();
            Assert.AreEqual(_data.Balance.Battle.Enemy.KeepDamage, before - battle.KeepHp, 1e-4, "한 번에 keepDamage(2), 무기 피해 7이 아니다");
            Assert.Less(_data.Balance.Battle.Enemy.KeepDamage, raider.Profile.Weapon.Damage);
        }

        [Test]
        public void StuckRetreaterEscapesAfterTimeLimit()
        {
            var battle = Empty();
            var raider = battle.SpawnEnemy(_data.Enemy("raider"), "north");
            for (int i = 0; i < 20000 && raider.Enemy.State != EnemyState.Inside; i++) battle.Step();
            Assert.AreEqual(EnemyState.Inside, raider.Enemy.State);
            EnemyAI.StartRetreat(battle, raider);
            Assert.AreEqual(battle.StepCount + battle.StepsFor(_data.Balance.Battle.Morale.RetreatEscapeSeconds), raider.Enemy.StateUntil, "퇴각 시한 60초");
            raider.Enemy.StateUntil = battle.StepCount + 1; // 길이 막혀 끼인 상황을 줄여서 본다
            var exitDistance = battle.Exits().Min(t => Vec2.Distance(raider.Position, Vec2.Of(t)));
            Assert.Greater(exitDistance, 1f, "아직 출구에서 멀다");
            battle.Step();
            battle.Step();
            Assert.IsTrue(raider.Escaped, "시한이 지나면 빠진 것으로 본다");
            Assert.IsTrue(raider.Down);
        }

        [Test]
        public void BasicBotMovesUntargetedSquadsToReserveOnBreach()
        {
            var world = NewRun.Create(_data, 51UL, "first_winter", RunPhase.Life);
            var plan = new DeploymentPlan();
            var four = world.Characters.All.OrderBy(c => c.Id.Value).Take(4).ToList();
            plan.Add(four[0].Id, "north_wall", 0);
            plan.Add(four[1].Id, "north_wall", 1);
            plan.Add(four[2].Id, "east_wall", 0);
            plan.Add(four[3].Id, "east_wall", 1);
            world.Enqueue(new SaveDeploymentCommand(plan));
            world.Run.NextWaveTick = world.Clock.Tick + _data.Balance.Battle.AlertMinutes + 1;
            while (world.Run.Phase != RunPhase.WaveAlert) world.Tick();
            world.Enqueue(new ConfirmDeploymentCommand());
            while (world.Run.Phase != RunPhase.Battle) world.Tick();

            var battle = world.Battle;
            var raider = battle.SpawnEnemy(_data.Enemy("raider"), "west");
            Assert.AreNotEqual("north_wall", raider.Enemy.Zone);
            Assert.AreNotEqual("east_wall", raider.Enemy.Zone, "덜 지켜진 구역으로 간다");
            var bot = new BasicBot(_data);
            bool outside() => raider.Enemy.State == EnemyState.Approach || raider.Enemy.State == EnemyState.PlaceLadder
                              || raider.Enemy.State == EnemyState.Climb || raider.Enemy.State == EnemyState.AttackGate;
            for (int i = 0; i < 20000 && outside(); i++)
            {
                bot.BeforeTick(world);
                world.Tick();
                Assert.IsFalse(outside() && four.Any(c => battle.Unit(UnitKey.Resident(c.Id)).Zone == "keep_front"), "성벽을 넘기 전에는 옮기지 않는다");
            }
            Assert.IsFalse(outside(), "적이 성벽을 넘었다");
            for (int i = 0; i < 5; i++) { bot.BeforeTick(world); world.Tick(); }
            var reserve = world.Map.Def.Zones.First(z => z.Kind == ZoneKinds.Reserve).Id;
            foreach (var c in four)
                Assert.AreEqual(reserve, battle.Unit(UnitKey.Resident(c.Id)).Zone, c.Name + ": 노리는 적이 없는 분대는 예비대로");
        }
    }
}
