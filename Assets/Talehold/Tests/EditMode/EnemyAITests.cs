using System.Collections.Generic;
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
    public class EnemyAITests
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
            var world = NewRun.Create(_data, 3UL, "first_winter", RunPhase.Life);
            return (world, new BattleSim(world.Map, _data, world.Rng[RngStream.Combat]));
        }

        static BattleUnit Resident(World world, BattleSim battle, int index, Tile at)
        {
            var c = world.Characters.All.OrderBy(x => x.Id.Value).ElementAt(index);
            c.Position = at;
            return battle.AddResident(c);
        }

        /// <summary>상태가 바뀐 스텝을 기록하며 돌린다.</summary>
        static List<(EnemyState state, long step)> Run(BattleSim battle, BattleUnit u, int maxSteps, System.Func<bool> until = null)
        {
            var log = new List<(EnemyState, long)> { (u.Enemy.State, battle.StepCount) };
            for (int i = 0; i < maxSteps; i++)
            {
                battle.Step();
                if (u.Enemy.State != log[log.Count - 1].Item1) log.Add((u.Enemy.State, battle.StepCount));
                if (until != null && until()) break;
            }
            return log;
        }

        static long At(List<(EnemyState state, long step)> log, EnemyState s) => log.First(x => x.state == s).step;

        [Test]
        public void LadderTakesSixPlusThreeSeconds()
        {
            var (_, battle) = Empty();
            var raider = battle.SpawnEnemy(_data.Enemy("raider"), "north");
            Assert.AreEqual("north_wall", raider.Enemy.Zone);
            var log = Run(battle, raider, 4000, () => raider.Enemy.State == EnemyState.OnWall);
            long perSecond = Mathf.RoundToInt(1f / battle.Balance.StepSeconds);
            Assert.AreEqual(6 * perSecond, At(log, EnemyState.Climb) - At(log, EnemyState.PlaceLadder), "사다리 6초 (6.14 단계 4)");
            Assert.AreEqual(3 * perSecond, At(log, EnemyState.OnWall) - At(log, EnemyState.Climb), "오르기 3초");
            Assert.IsTrue(battle.HasLadder(raider.Enemy.Entry));
            Assert.AreEqual(raider.Enemy.LadderTop, raider.Tile, "사다리 꼭대기 칸(성벽 슬롯)으로");
            CollectionAssert.Contains(battle.Map.Def.Zones.First(z => z.Id == "north_wall").Slots.Select(Tile.From).ToList(), raider.Tile);
        }

        [Test]
        public void ExistingLadderSkipsPlacingAndMultiplierStretchesTime()
        {
            var (_, battle) = Empty();
            battle.LadderTimeMultiplier = 1.5f;
            var first = battle.SpawnEnemy(_data.Enemy("raider"), "north");
            var log = Run(battle, first, 4000, () => first.Enemy.State == EnemyState.OnWall);
            long perSecond = Mathf.RoundToInt(1f / battle.Balance.StepSeconds);
            Assert.AreEqual(9 * perSecond, At(log, EnemyState.Climb) - At(log, EnemyState.PlaceLadder), "성벽 보강 ×1.5");

            var second = battle.SpawnEnemy(_data.Enemy("raider"), "north");
            var log2 = Run(battle, second, 4000, () => second.Enemy.State == EnemyState.Climb);
            Assert.IsFalse(log2.Any(x => x.state == EnemyState.PlaceLadder), "이미 있는 사다리는 놓지 않는다");
        }

        [Test]
        public void ClimbingTargetIsEasierToHitAndCannotAttack()
        {
            var h = _data.Balance.Battle.Hit;
            var a = CombatProfile.ForEnemy(_data.Enemy("raider"), _data);
            var t = CombatProfile.ForEnemy(_data.Enemy("raider"), _data);
            t.Skills["melee"] = 10; // 상한 0.95 아래에서 본다
            Assert.AreEqual(CombatMath.HitChance(_data, a, t, false, false) + h.Climbing, CombatMath.HitChance(_data, a, t, false, false, true), 1e-5);

            var (world, battle) = Empty();
            var raider = battle.SpawnEnemy(_data.Enemy("raider"), "north");
            Run(battle, raider, 4000, () => raider.Enemy.State == EnemyState.Climb);
            var guard = Resident(world, battle, 0, raider.Tile);
            raider.Target = guard.Key;
            battle.Step();
            Assert.IsFalse(battle.LastAttacks.Any(r => r.Attacker == raider.Key), "오르는 중에는 공격하지 못한다");
        }

        [Test]
        public void GateOpensThenPathChanges()
        {
            var (_, battle) = Empty();
            var siege = battle.SpawnEnemy(_data.Enemy("siege"), "south");
            Assert.AreEqual("gate", siege.Enemy.Zone);
            var keep = Tile.From(battle.Map.Def.Workplaces["keep"][0]);
            Assert.IsNull(battle.Pathfinder.FindPath(siege.Tile, keep), "성문이 닫혀 있으면 성 안으로 가는 길이 없다");

            var hits = new List<StructureHit>();
            float startHp = battle.GateHp;
            for (int i = 0; i < 20000 && !battle.GateOpen; i++)
            {
                battle.Step();
                hits.AddRange(battle.LastStructureHits);
            }
            Assert.IsTrue(battle.GateOpen);
            Assert.IsTrue(hits.All(x => x.Target == Structure.Gate && x.Damage == 25f), "공성병은 성문에 25");
            Assert.AreEqual(Mathf.CeilToInt(startHp / 25f), hits.Count);
            Assert.IsNotNull(battle.Pathfinder.FindPath(siege.Tile, keep), "성문 열림 후 경로가 생긴다 (6.14 단계 4)");
            battle.Step();
            Assert.AreEqual(EnemyState.Inside, siege.Enemy.State);
            Assert.AreEqual(keep, siege.Destination, "성 안 → 성채로");
        }

        [Test]
        public void NonSiegeAtGateDealsDefaultGateDamage()
        {
            var (_, battle) = Empty();
            var raider = battle.SpawnEnemy(_data.Enemy("raider"), "south");
            Assert.AreEqual("gate", raider.Enemy.Zone, "남쪽은 성문이 가장 가깝다");
            var hits = new List<StructureHit>();
            for (int i = 0; i < 2000 && hits.Count == 0; i++)
            {
                battle.Step();
                hits.AddRange(battle.LastStructureHits);
            }
            Assert.AreEqual(_data.Balance.Battle.Enemy.GateDamage, hits.Single().Damage);
        }

        [Test]
        public void PicksLeastDefendedZone()
        {
            var (world, battle) = Empty();
            var north = battle.Map.Def.Zones.First(z => z.Id == "north_wall");
            for (int i = 0; i < north.Slots.Count; i++) Resident(world, battle, i, Tile.From(north.Slots[i]));
            Assert.AreEqual(north.Slots.Count, battle.Deployed(north));
            var raider = battle.SpawnEnemy(_data.Enemy("raider"), "north");
            Assert.AreNotEqual("north_wall", raider.Enemy.Zone, "배치 인원이 가장 적은 구역");
        }

        [Test]
        public void OnWallDescendsAfterFourSecondsAndAttacksKeep()
        {
            var (_, battle) = Empty();
            var raider = battle.SpawnEnemy(_data.Enemy("raider"), "north");
            var log = Run(battle, raider, 20000, () => raider.Enemy.Structure == Structure.Keep);
            long perSecond = Mathf.RoundToInt(1f / battle.Balance.StepSeconds);
            Assert.AreEqual(4 * perSecond, At(log, EnemyState.Inside) - At(log, EnemyState.OnWall), "아군이 없으면 4초 뒤 내려간다");
            Assert.IsTrue(battle.InKeep(raider.Tile));
            float before = battle.KeepHp;
            for (int i = 0; i < 100; i++) battle.Step();
            Assert.Less(battle.KeepHp, before, "성채 구역 안에서 성채를 깎는다");
        }

        [Test]
        public void OnWallEngagesNearbyResident()
        {
            var (world, battle) = Empty();
            var raider = battle.SpawnEnemy(_data.Enemy("raider"), "north");
            var guard = Resident(world, battle, 0, raider.Enemy.LadderTop);
            Run(battle, raider, 4000, () => raider.Enemy.State == EnemyState.OnWall);
            battle.Step();
            Assert.AreEqual(guard.Key, raider.Target);
        }

        [Test]
        public void ArcherShootsFromOutsideAndNeverClimbs()
        {
            var (world, battle) = Empty();
            var archer = battle.SpawnEnemy(_data.Enemy("archer"), "north");
            var guard = Resident(world, battle, 0, archer.Enemy.LadderTop); // 진입 지점에서 사거리 안의 성벽 슬롯
            var shots = new List<AttackResult>();
            for (int i = 0; i < 1200; i++)
            {
                battle.Step();
                shots.AddRange(battle.LastAttacks.Where(r => r.Attacker == archer.Key));
                Assert.AreEqual(EnemyState.Approach, archer.Enemy.State, "궁수는 성벽을 넘지 않는다");
            }
            Assert.IsNotEmpty(shots);
            Assert.IsTrue(shots.All(r => r.Target == guard.Key));
            Assert.LessOrEqual(Vec2.Distance(archer.Position, guard.Position), archer.Profile.Weapon.Range + 0.01f);
        }

        [Test]
        public void GroupAtSameLadderDoesNotDeadlock()
        {
            var (_, battle) = Empty();
            var group = Enumerable.Range(0, 3).Select(_ => battle.SpawnEnemy(_data.Enemy("raider"), "north")).ToList();
            for (int i = 0; i < 4000 && !group.All(g => g.Enemy.State == EnemyState.OnWall || g.Enemy.State == EnemyState.Inside); i++) battle.Step();
            Assert.IsTrue(group.All(g => g.Enemy.State == EnemyState.OnWall || g.Enemy.State == EnemyState.Inside),
                "같은 사다리로 몰린 무리도 서로 밀어 멈추지 않고 오른다: " + string.Join(", ", group.Select(g => g.Enemy.State + " " + g.Position)));
        }

        static List<ulong> Mixed()
        {
            var (world, battle) = Empty();
            Resident(world, battle, 0, Tile.From(battle.Map.Def.Zones.First(z => z.Id == "north_wall").Slots[1]));
            battle.SpawnEnemy(_data.Enemy("raider"), "north");
            battle.SpawnEnemy(_data.Enemy("raider"), "north");
            battle.SpawnEnemy(_data.Enemy("archer"), "west");
            battle.SpawnEnemy(_data.Enemy("siege"), "south");
            var hashes = new List<ulong>();
            for (int i = 0; i < 3000; i++) { battle.Step(); hashes.Add(battle.Hash()); }
            return hashes;
        }

        [Test]
        public void SameInputSameBattle()
        {
            CollectionAssert.AreEqual(Mixed(), Mixed());
        }
    }
}
