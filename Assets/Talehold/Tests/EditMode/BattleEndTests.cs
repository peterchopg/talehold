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
    public class BattleEndTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static (World world, BattleSim battle) Empty()
        {
            var world = NewRun.Create(_data, 31UL, "first_winter", RunPhase.Life);
            return (world, new BattleSim(world.Map, _data, world.Rng[RngStream.Combat]));
        }

        /// <summary>움직이지 않는 적 (사기 계산용).</summary>
        static BattleUnit Idle(BattleSim battle, Tile at) =>
            battle.AddEnemy(at, new CombatProfile { MaxHp = 30f, BaseSpeed = 0.01f, Weapon = _data.Weapons.Weapon("sword") });

        static void Kill(BattleUnit u)
        {
            u.Hp = 0f;
            u.Down = true;
        }

        [Test]
        public void MoraleDropsHalfPerSecondAfterThreeHundredSeconds()
        {
            var (world, battle) = Empty();
            Idle(battle, world.Map.Spawn);
            var m = _data.Balance.Morale();
            long fatigue = battle.StepsFor(m.FatigueAfter);
            for (long i = 0; i < fatigue; i++) battle.Step();
            Assert.AreEqual(m.Base, battle.Morale, 1e-3, "300초까지는 그대로");
            for (int i = 0; i < battle.StepsFor(10f); i++) battle.Step();
            Assert.AreEqual(m.Base - 10f * m.PerSecond, battle.Morale, 0.05f, "300초 이후 초당 0.5 (6.14 단계 7)");
        }

        [Test]
        public void TimeOutMakesEnemiesRetreatBelowThirty()
        {
            var (world, battle) = Empty();
            var e = battle.SpawnEnemy(_data.Enemy("archer"), "north"); // 성채를 치지 않는 적(함락으로 먼저 끝나지 않게)
            var m = _data.Balance.Morale();
            float retreatAt = m.FatigueAfter + (m.Base - m.RetreatBelow) / m.PerSecond; // 440초
            long before = battle.StepsFor(retreatAt) - 2;
            for (long i = 0; i < before; i++) battle.Step();
            Assert.AreNotEqual(EnemyState.Retreat, e.Enemy.State, "사기 30 이상이면 싸운다");
            for (int i = 0; i < 6; i++) battle.Step();
            Assert.AreEqual(EnemyState.Retreat, e.Enemy.State, "사기 30 미만이면 퇴각");
            Assert.IsTrue(e.Enemy.Busy, "퇴각 중에는 공격하지 않는다");
        }

        [Test]
        public void DeathsBreakMoraleAndRetreatersEscapeForVictory()
        {
            var (world, battle) = Empty();
            var a = battle.SpawnEnemy(_data.Enemy("raider"), "west");
            var b = battle.SpawnEnemy(_data.Enemy("raider"), "west");
            var c = battle.SpawnEnemy(_data.Enemy("raider"), "west");
            Kill(a);
            Kill(b);
            battle.Step();
            var m = _data.Balance.Morale();
            Assert.AreEqual(m.Base - 2f / 3f * m.PerDeathRatio, battle.Morale, 1e-3);
            Assert.AreEqual(EnemyState.Retreat, c.Enemy.State);
            for (int i = 0; i < 2000 && !battle.Over; i++) battle.Step();
            Assert.IsTrue(c.Escaped, "접근로 끝에 닿으면 맵에서 빠진다");
            Assert.AreEqual(BattleOutcome.Defended, battle.Outcome, "남은 적 0 → 승리");
            Assert.AreEqual(m.Base - 2f / 3f * m.PerDeathRatio, BattleEnd.Morale(battle), 1e-3, "퇴각은 처치로 세지 않는다");
        }

        [Test]
        public void ClimberTrappedInsideRetreatsDownItsLadder()
        {
            var (world, battle) = Empty();
            var climber = battle.SpawnEnemy(_data.Enemy("raider"), "north");
            for (int i = 0; i < 4000 && climber.Enemy.State != EnemyState.OnWall; i++) battle.Step();
            Assert.AreEqual(EnemyState.OnWall, climber.Enemy.State);
            Assert.IsFalse(battle.GateOpen);
            Kill(battle.SpawnEnemy(_data.Enemy("raider"), "west"));
            Kill(battle.SpawnEnemy(_data.Enemy("raider"), "east")); // 사망 비율 2/3 → 사기 20
            battle.Step();
            Assert.AreEqual(EnemyState.Retreat, climber.Enemy.State);
            bool passedLadder = false;
            for (int i = 0; i < 4000 && !climber.Escaped; i++)
            {
                battle.Step();
                if (Vec2.Distance(climber.Position, Vec2.Of(climber.Enemy.Entry)) < 0.6f) passedLadder = true;
            }
            Assert.IsTrue(passedLadder, "성문이 닫혀 있으면 오른 사다리로 내려간다");
            Assert.IsTrue(climber.Escaped);
        }

        [Test]
        public void KeepAtZeroOrNoCapableResidentsMeansFallen()
        {
            var (world, battle) = Empty();
            Idle(battle, world.Map.Spawn);
            battle.DamageKeep(battle.KeepHp);
            battle.Step();
            Assert.AreEqual(BattleOutcome.Fallen, battle.Outcome, "성채 체력 0");

            var (world2, battle2) = Empty();
            var c = world2.Characters.All.First();
            var u = battle2.AddResident(c);
            Idle(battle2, world2.Map.Spawn);
            battle2.Step();
            Assert.IsFalse(battle2.Over);
            u.Hp = u.Profile.MaxHp * (_data.Balance.Morale().SevereHpRatio - 0.01f);
            battle2.Step();
            Assert.AreEqual(BattleOutcome.Fallen, battle2.Outcome, "전투 가능 주민 0 (중상 미만만 전투 가능)");
        }

        [Test]
        public void RunWithEvacueesIsNotFallenWhenDefendersDrop()
        {
            var world = NewRun.Create(_data, 32UL, "first_winter", RunPhase.Life);
            var battle = new BattleSim(world, _data);
            var defender = battle.AddResident(world.Characters.All.First());
            Idle(battle, world.Map.Spawn);
            Kill(defender);
            battle.Step();
            Assert.IsFalse(battle.Over, "대피한 주민도 전투 가능으로 센다 (02 2.7)");
            Assert.AreEqual(world.Characters.All.Count - 1, BattleEnd.CombatCapable(battle));
        }

        [Test]
        public void WorldMovesToBattleResultOrFallen()
        {
            foreach (bool fall in new[] { false, true })
            {
                var world = NewRun.Create(_data, 33UL, "first_winter", RunPhase.Life);
                world.Run.NextWaveTick = world.Clock.Tick + _data.Balance.Battle.AlertMinutes;
                world.Tick();
                world.Enqueue(new ConfirmDeploymentCommand());
                while (world.Run.Phase != RunPhase.Battle) world.Tick();
                var battle = world.Battle;
                var enemy = battle.SpawnEnemy(_data.Enemy("raider"), "north");
                world.Tick();
                if (fall) battle.DamageKeep(battle.KeepHp);
                else Kill(enemy);
                world.Tick();
                Assert.AreEqual(fall ? RunPhase.Chronicle : RunPhase.BattleResult, world.Run.Phase, "함락은 즉시 연대기 (02 2.3)");
                if (fall) Assert.IsTrue(world.Log.Permanent.Concat(world.Log.Volatile).Any(e => e.Type == Talehold.Sim.Log.LogType.Phase && e.SubType == "Fallen"), "함락 전환 사실도 남는다");
                Assert.IsTrue(world.RequestsPause, "전투 종료는 늘 멈춘다 (07 7.7)");
                Assert.AreSame(battle, world.Battle, "여파가 읽도록 남긴다");

                battle.Enqueue(new SetEngagementCommand("gate", "hold"));
                battle.Step();
                Assert.IsTrue(battle.LastCommandResults.All(r => r.ErrorKey == "err.wrong_phase"), "끝난 전투의 명령은 거절");
            }
        }

        [Test]
        public void EnteringTownIsRemembered()
        {
            var (world, battle) = Empty();
            var raider = battle.SpawnEnemy(_data.Enemy("raider"), "north");
            for (int i = 0; i < 6000 && raider.Enemy.State != EnemyState.Inside; i++) battle.Step();
            Assert.IsTrue(battle.EnemiesEnteredTown, "웨이브 피해 판정 (6.10)");
        }
    }

    static class BalanceExtensions
    {
        public static MoraleBalance Morale(this BalanceDef b) => b.Battle.Morale;
    }
}
