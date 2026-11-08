using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    public class BattleSimTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static (World world, BattleSim battle) NewBattle()
        {
            var world = NewRun.Create(_data, 1UL, "first_winter", RunPhase.Life);
            var battle = new BattleSim(world.Map, _data, world.Rng[RngStream.Combat]);
            foreach (var c in world.Characters.All) battle.AddResident(c);
            return (world, battle);
        }

        internal static CombatProfile Enemy(float speed, string weapon = "sword", float hp = 30f) => new CombatProfile
        {
            MaxHp = hp, BaseSpeed = speed, Weapon = _data.Weapons.Weapon(weapon),
        };

        static Tile Slot(World world, string zone, int i) => Tile.From(world.Map.Def.Zones.First(z => z.Id == zone).Slots[i]);

        /// <summary>같은 명령을 주고 스텝마다 해시를 기록한다.</summary>
        static List<ulong> Record(string zone, int steps)
        {
            var (world, battle) = NewBattle();
            var residents = world.Characters.All.OrderBy(c => c.Id.Value).ToList();
            battle.AddEnemy(Slot(world, "gate", 0), Enemy(1.5f));
            battle.AddEnemy(Slot(world, "gate", 1), Enemy(1.5f));
            for (int i = 0; i < residents.Count; i++)
                battle.MoveTo(UnitKey.Resident(residents[i].Id), Slot(world, zone, i % 3));
            battle.MoveTo(UnitKey.Enemy(1), Tile.From(world.Map.Def.Spawn));
            battle.MoveTo(UnitKey.Enemy(2), Tile.From(world.Map.Def.Spawn));
            battle.Unit(UnitKey.Enemy(1)).Target = UnitKey.Resident(residents[0].Id);
            battle.Unit(UnitKey.Enemy(2)).Target = UnitKey.Resident(residents[1].Id);
            battle.Unit(UnitKey.Resident(residents[0].Id)).Target = UnitKey.Enemy(1);
            var hashes = new List<ulong>();
            for (int s = 0; s < steps; s++)
            {
                battle.Step();
                hashes.Add(battle.Hash());
            }
            return hashes;
        }

        [Test]
        public void StagesRunInSpecOrder()
        {
            var (_, battle) = NewBattle();
            var ran = new List<BattleStage>();
            battle.StageRan += ran.Add;
            battle.Step();
            CollectionAssert.AreEqual(new[]
            {
                BattleStage.Commands, BattleStage.ResidentDecisions, BattleStage.EnemyDecisions, BattleStage.Movement,
                BattleStage.Attacks, BattleStage.Damage, BattleStage.Fear, BattleStage.EndCheck,
            }, ran);
            Assert.AreEqual(1, battle.StepCount);
            Assert.AreEqual(_data.Balance.Battle.StepSeconds, battle.Time, 1e-6);
        }

        [Test]
        public void SameInputSamePositionRecord()
        {
            var a = Record("north_wall", 600);
            var b = Record("north_wall", 600);
            CollectionAssert.AreEqual(a, b, "같은 입력 → 같은 위치 기록 (6.14 단계 2)");
            var c = Record("east_wall", 600);
            CollectionAssert.AreNotEqual(a, c, "목적지가 다르면 기록도 다르다");
        }

        [Test]
        public void UnitsAreOrderedResidentsThenEnemies()
        {
            var world = NewRun.Create(_data, 1UL, "first_winter", RunPhase.Life);
            var battle = new BattleSim(world.Map, _data, world.Rng[RngStream.Combat]);
            battle.AddEnemy(Slot(world, "gate", 0), Enemy(1f));
            foreach (var c in world.Characters.All.OrderByDescending(c => c.Id.Value)) battle.AddResident(c);
            battle.AddEnemy(Slot(world, "gate", 1), Enemy(1f));
            var keys = battle.Units.Select(u => u.Key).ToList();
            CollectionAssert.AreEqual(keys.OrderBy(k => k).ToList(), keys);
            Assert.AreEqual(BattleSide.Enemy, keys[keys.Count - 2].Side);
            Assert.AreEqual(1, keys[keys.Count - 2].Id, "적 ID는 1부터");
        }

        [Test]
        public void ResidentSpeedFollowsAgility()
        {
            var (world, battle) = NewBattle();
            var b = _data.Balance.Battle;
            foreach (var c in world.Characters.All)
            {
                var unit = battle.Unit(UnitKey.Resident(c.Id));
                Assert.AreEqual((b.SpeedBase + c.Stats[StatId.Agi] * b.SpeedPerAgi) * (unit.Profile.Armor?.Speed ?? 1f), unit.Speed, 1e-5, "방어구 속도 배율");
            }
        }

        [Test]
        public void FollowsPathAndArrivesOnTime()
        {
            var world = NewRun.Create(_data, 1UL, "first_winter", RunPhase.Life);
            var battle = new BattleSim(world.Map, _data, world.Rng[RngStream.Combat]);
            var c = world.Characters.All.First();
            var unit = battle.AddResident(c);
            var goal = Slot(world, "north_wall", 0);
            var path = battle.Pathfinder.FindPath(c.Position, goal);
            Assert.IsTrue(battle.MoveTo(unit.Key, goal));

            float length = 0f;
            var prev = Vec2.Of(c.Position);
            foreach (var t in path) { length += Vec2.Distance(prev, Vec2.Of(t)); prev = Vec2.Of(t); }
            int expected = Mathf.CeilToInt(length / (unit.Speed * _data.Balance.Battle.StepSeconds));

            var visited = new List<Tile>();
            int steps = 0;
            while (unit.Moving && steps < 10000)
            {
                battle.Step();
                steps++;
                if (visited.Count == 0 || visited[visited.Count - 1] != unit.Tile) visited.Add(unit.Tile);
            }
            Assert.AreEqual(Vec2.Of(goal), unit.Position, "혼자면 목적지 칸 중심에 선다");
            Assert.That(steps, Is.InRange(expected - 1, expected + 1));
            Assert.IsNull(unit.Destination);
            foreach (var t in visited) CollectionAssert.Contains(path.Prepend(c.Position).ToList(), t, "A* 경로 칸만 지난다");
        }

        [Test]
        public void UnreachableGoalIsIgnored()
        {
            var (world, battle) = NewBattle();
            var grid = world.Map.Grid;
            Tile blocked = default;
            for (int i = 0; i < grid.Width * grid.Height; i++)
                if (!grid.IsWalkable(grid.At(i))) { blocked = grid.At(i); break; }
            var key = battle.Units[0].Key;
            Assert.IsFalse(battle.MoveTo(key, blocked));
            Assert.IsFalse(battle.Unit(key).Moving);
        }

        [Test]
        public void OverlappingUnitsAreSeparated()
        {
            var world = NewRun.Create(_data, 1UL, "first_winter", RunPhase.Life);
            var battle = new BattleSim(world.Map, _data, world.Rng[RngStream.Combat]);
            var at = Tile.From(world.Map.Def.Spawn);
            var a = battle.AddEnemy(at, Enemy(1f));
            var b = battle.AddEnemy(at, Enemy(1f));
            battle.Step();
            float min = _data.Balance.Battle.UnitRadius * 2f;
            Assert.AreEqual(min, Vec2.Distance(a.Position, b.Position), 1e-4, "같은 자리면 겹친 만큼 밀어낸다");
            Assert.Greater(b.Position.X, a.Position.X, "뒤 유닛을 +x로");
        }
    }
}
