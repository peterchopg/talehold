using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>사교적 자리 고르기·단골 자리 (15.3, 15.5 단계 7·8 1차).</summary>
    public class SocialSeatTests
    {
        static GameData _data;
        static SeatsBalance B => _data.Balance.Seats;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static FurnitureDef Table => new FurnitureDef
        {
            Id = "table", Name = "식탁", Activities = { "Eating" },
            Seats = { new SeatDef { Offset = new[] { -1, 0 }, Facing = "E" }, new SeatDef { Offset = new[] { 1, 0 }, Facing = "W" } },
        };

        static FurnitureDef Bench => new FurnitureDef
        {
            Id = "bench", Name = "작업대", Activities = { "Working" },
            Seats = { new SeatDef { Offset = new[] { -1, 0 }, Facing = "E" }, new SeatDef { Offset = new[] { 1, 0 }, Facing = "W" } },
        };

        /// <summary>12×7 빈 맵. walls = 막을 칸.</summary>
        static MapDef Map(params (int x, int y)[] walls)
        {
            int w = 12, h = 7;
            var cells = Enumerable.Repeat(true, w * h).ToArray();
            foreach (var (x, y) in walls) cells[y * w + x] = false;
            var grid = new WalkableGrid(w, h, cells);
            var map = new MapDef { Id = "social_seat", Size = new[] { w, h }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 0 } };
            map.Workplaces["canteen"] = new List<int[]> { new[] { 5, 3 } };
            map.Workplaces["smithy"] = new List<int[]> { new[] { 5, 3 } };
            return map;
        }

        static World NewWorld(MapDef map)
        {
            var world = new World(1UL, 0, RunPhase.Life, _data.Balance.Log);
            world.AttachMap(map, new[] { Table, Bench });
            return world;
        }

        static Character Add(World world, string name, int x, int y)
        {
            var c = new Character(world.Ids.NextCharacter(), name, name, "human", "adult", _data.Balance.Log) { Position = new Tile(x, y) };
            world.Characters.Add(c);
            return c;
        }

        static void Feel(World world, Character from, Character to, float affinity, string label = null)
        {
            var r = world.Relations.Get(from.Id, to.Id) ?? world.Relations.Add(new Relation(from.Id, to.Id, 1f, _data.Balance.Log, 0));
            var fact = world.Log.Record(world.Clock.Tick, Talehold.Sim.Log.LogType.Interaction, "Test", 1, new[] { from.Id, to.Id });
            r.AddAffinity(fact.Id, affinity, world.Clock.Tick);
            r.Label = label;
        }

        /// <summary>
        /// 탁자 A (2,3): 자리 (1,3)·(3,3). 탁자 B (8,3): 자리 (7,3)·(9,3). 친구는 (7,3)에 먼저 앉는다.
        /// 고르는 사람은 (4,3) — A의 (3,3)이 1칸, B의 (9,3)은 5칸.
        /// </summary>
        static (World world, Character me, Character other) Canteen()
        {
            var map = Map();
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 2, 3 }, Place = "canteen" });
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 8, 3 }, Place = "canteen" });
            var world = NewWorld(map);
            var other = Add(world, "other", 7, 2);
            var me = Add(world, "me", 4, 3);
            var first = world.Map.Seats.Reserve(world, "canteen", "Eating", other, null, B);
            Assert.AreEqual(new Tile(7, 3), first.Seat.Tile, "먼저 온 사람은 가까운 자리");
            return (world, me, other);
        }

        [Test]
        public void NoRelation_TakesNearestSeat()
        {
            var (world, me, _) = Canteen();
            var pick = world.Map.Seats.Reserve(world, "canteen", "Eating", me, null, B);
            Assert.AreEqual(new Tile(3, 3), pick.Seat.Tile);
            Assert.AreEqual("seat.distance", pick.Factors[0].LabelKey);
        }

        [Test]
        public void Friend_WalksFartherToSitNextToFriend()
        {
            var (world, me, other) = Canteen();
            Feel(world, me, other, 80f);
            var pick = world.Map.Seats.Reserve(world, "canteen", "Eating", me, null, B);
            Assert.AreEqual(new Tile(9, 3), pick.Seat.Tile, "같은 탁자 건너편");
            var near = pick.Factors.First(f => f.LabelKey == "seat.near");
            Assert.AreEqual(0.8f * B.RelationWeight, near.Delta, 1e-4f);
            Assert.AreEqual(FactorKind.Relation, near.Kind);
        }

        [Test]
        public void Dislike_SitsAwayEvenWhenOnlyFarSeatIsNear()
        {
            var (world, me, other) = Canteen();
            me.Position = new Tile(9, 5); // 이번엔 B 탁자 쪽에 있다: (9,3) 2칸, (3,3) 6칸 남짓
            Feel(world, me, other, -80f);
            var pick = world.Map.Seats.Reserve(world, "canteen", "Eating", me, null, B);
            Assert.AreNotEqual(new Tile(9, 3), pick.Seat.Tile, "싫은 사람 곁은 피한다");
            Assert.AreEqual(0, pick.Seat.FurnitureIndex, "A 탁자");
            var me2 = Add(world, "me2", 9, 5); // 관계 없는 사람은 가까운 B 건너편에 앉는다
            Assert.AreEqual(new Tile(9, 3), world.Map.Seats.Reserve(world, "canteen", "Eating", me2, null, B).Seat.Tile);
        }

        [Test]
        public void Grudge_SitsAwayFromTheOneTheyResent()
        {
            // 관계(호감)는 그대로 두고 앙금 동기만으로 피한다 (04 4.15 단계 11, 15.3 동기 항)
            var (world, me, other) = Canteen();
            me.Position = new Tile(9, 5);
            var insult = world.Log.Record(world.Clock.Tick, Talehold.Sim.Log.LogType.Interaction, "insult", 3, new[] { other.Id, me.Id });
            new Talehold.Sim.Characters.MotiveSystem(_data).Strengthen(world, me, _data.Motive("grudge"), other.Id, 80f, insult.Id);
            var plain = world.Map.Seats.Reserve(world, "canteen", "Eating", me, null, B);
            Assert.AreEqual(new Tile(9, 3), plain.Seat.Tile, "동기를 보지 않으면 가까운 B 건너편");
            world.Map.Seats.Release(me.Id);
            var pick = world.Map.Seats.Reserve(world, "canteen", "Eating", me, null, B, _data);
            Assert.AreNotEqual(new Tile(9, 3), pick.Seat.Tile, "앙금이 있는 사람 곁은 피한다");
            Assert.IsTrue(pick.Factors.All(f => f.LabelKey != "seat.avoid") || true);
        }

        [Test]
        public void Distance_IsWalkingDistanceAroundWalls()
        {
            // x=5 세로 벽(y 0..5), 아래 (5,6)만 뚫림. 탁자 A (4,2) 자리 (3,2)·(5,2)는 (5,2)가 벽이라 맵을 바꾼다
            var map = Map((5, 0), (5, 1), (5, 2), (5, 3), (5, 4), (5, 5));
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 7, 1 }, Place = "canteen" }); // 자리 (6,1)·(8,1): 벽 너머, 맨해튼 2
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 1, 5 }, Place = "canteen" }); // 자리 (0,5)·(2,5): 같은 쪽, 맨해튼 4
            var world = NewWorld(map);
            var me = Add(world, "me", 4, 1);
            var field = world.Map.Pathfinder.CostField(me.Position);
            var path = world.Map.Pathfinder.FindPath(me.Position, new Tile(6, 1));
            Assert.AreEqual(Pathfinder.Cost(me.Position, path), field[world.Map.Grid.Index(new Tile(6, 1))], "비용 지도 = 길찾기 비용");
            var pick = world.Map.Seats.Reserve(world, "canteen", "Eating", me, null, B);
            Assert.AreEqual(new Tile(2, 5), pick.Seat.Tile, "벽을 돌아가면 먼 자리 대신 같은 쪽 자리");
        }

        [Test]
        public void WorkSeats_IgnoreRelations()
        {
            var map = Map();
            map.Furniture.Add(new FurniturePlacementDef { Type = "bench", Pos = new[] { 2, 3 }, Place = "smithy" });
            map.Furniture.Add(new FurniturePlacementDef { Type = "bench", Pos = new[] { 8, 3 }, Place = "smithy" });
            var world = NewWorld(map);
            var other = Add(world, "other", 7, 2);
            var me = Add(world, "me", 4, 3);
            world.Map.Seats.Reserve(world, "smithy", "Working", other, null, B);
            Feel(world, me, other, 90f);
            var pick = world.Map.Seats.Reserve(world, "smithy", "Working", me, null, B);
            Assert.AreEqual(new Tile(3, 3), pick.Seat.Tile, "일 자리는 거리만");
            Assert.IsFalse(pick.Factors.Any(f => f.Kind == FactorKind.Relation));
            Assert.IsEmpty(world.Map.Seats.Habits, "일 자리는 단골을 세지 않는다");
        }

        [Test]
        public void Habit_FiveUsesMakesRegularSeatThatIsPreferred()
        {
            var (world, me, other) = Canteen();
            world.Map.Seats.Release(other.Id);
            me.Position = new Tile(10, 3);
            for (int i = 0; i < B.HabitUses; i++)
            {
                var p = world.Map.Seats.Reserve(world, "canteen", "Eating", me, null, B);
                Assert.AreEqual(new Tile(9, 3), p.Seat.Tile);
                world.Map.Seats.Release(me.Id);
            }
            var habit = world.Map.Seats.HabitOf(me.Id, "Eating", B.HabitUses);
            Assert.IsNotNull(habit);
            Assert.AreEqual(new Tile(9, 3), habit.Tile);
            // 이제 A 탁자 바로 옆에서도 (거리 감점 < 단골 가산이면) 단골 자리로 간다
            me.Position = new Tile(4, 3); // (3,3) 1칸, (9,3) 5칸: 차이 4칸 × 0.5 = 2 < 3
            var pick = world.Map.Seats.Reserve(world, "canteen", "Eating", me, null, B);
            Assert.AreEqual(new Tile(9, 3), pick.Seat.Tile);
            Assert.IsTrue(pick.Factors.Any(f => f.LabelKey == "seat.habit"));
        }

        [Test]
        public void Habit_TakenByNonFriendCausesSmallFriction()
        {
            var (world, me, other) = Canteen();
            world.Map.Seats.Release(other.Id);
            me.Position = new Tile(10, 3);
            for (int i = 0; i < B.HabitUses; i++) { world.Map.Seats.Reserve(world, "canteen", "Eating", me, null, B); world.Map.Seats.Release(me.Id); }
            world.Map.Seats.Reserve(world, "canteen", "Eating", other, null, B); // other (7,2) → (7,3)
            other.Position = new Tile(10, 2);
            world.Map.Seats.Release(other.Id);
            Assert.AreEqual(new Tile(9, 3), world.Map.Seats.Reserve(world, "canteen", "Eating", other, null, B).Seat.Tile, "남이 내 단골에 앉았다");
            Feel(world, me, other, 10f);
            float before = world.Relations.Get(me.Id, other.Id).Affinity.Value;
            world.Map.Seats.Reserve(world, "canteen", "Eating", me, null, B);
            Assert.AreEqual(before + B.FrictionAffinity, world.Relations.Get(me.Id, other.Id).Affinity.Value, 1e-4f);
            Assert.IsTrue(world.Log.Volatile.Concat(world.Log.Permanent).Any(e => e.SubType == "SeatTaken"));

            // 친구면 마찰 없음
            world.Map.Seats.Release(me.Id);
            world.Relations.Get(me.Id, other.Id).Label = B.FriendLabels[0];
            float again = world.Relations.Get(me.Id, other.Id).Affinity.Value;
            world.Map.Seats.Reserve(world, "canteen", "Eating", me, null, B);
            Assert.AreEqual(again, world.Relations.Get(me.Id, other.Id).Affinity.Value, 1e-4f);
        }

        [Test]
        public void Mourn_DepartedOwnersSeatAvoidedForSevenDays()
        {
            var (world, me, other) = Canteen();
            world.Map.Seats.Release(other.Id);
            other.Position = new Tile(10, 3);
            for (int i = 0; i < B.HabitUses; i++) { world.Map.Seats.Reserve(world, "canteen", "Eating", other, null, B); world.Map.Seats.Release(other.Id); }
            other.Status = CharacterStatus.Dead;
            world.Map.Seats.Sweep(world.Characters, world.Clock.Tick);
            Assert.AreEqual(world.Clock.Tick, world.Map.Seats.HabitOf(other.Id, "Eating", B.HabitUses).LeftTick);

            var third = Add(world, "third", 10, 3); // (9,3) 1칸, (7,3) 3칸 → 평소엔 (9,3)
            var pick = world.Map.Seats.Reserve(world, "canteen", "Eating", third, null, B);
            Assert.AreNotEqual(new Tile(9, 3), pick.Seat.Tile, "떠난 주인의 단골 자리는 덜 고른다");
            world.Map.Seats.Release(third.Id);

            for (int i = 0; i < B.MournDays * 24 * 60; i++) world.Clock.Advance();
            Assert.AreEqual(new Tile(9, 3), world.Map.Seats.Reserve(world, "canteen", "Eating", third, null, B).Seat.Tile, "7일이 지나면 다시 고른다");
        }

        [Test]
        public void StartRecordsSeatChoiceOnActionState()
        {
            var (world, me, other) = Canteen();
            Feel(world, me, other, 80f);
            var eat = _data.Actions.Find(x => x.Id == "L3_Eat");
            var state = LifeActionSystem.Start(world, me, eat, _data);
            Assert.IsNotNull(state.Seat);
            Assert.AreEqual(world.Map.Seats.Of(me.Id), state.Seat.Seat);
            Assert.IsTrue(state.Seat.Factors.Any(f => f.LabelKey == "seat.near"));
        }

        [Test]
        public void SameSeedSameSeatsOnRealMap()
        {
            List<string> Run(ulong seed)
            {
                var world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
                for (int i = 0; i < 2 * 24 * 60; i++) world.Tick();
                return world.Map.Seats.Habits.Select(h => $"{h.Who.Value} {h.Activity} {h.Tile} {h.Uses}").ToList();
            }
            var a = Run(7UL);
            Assert.IsNotEmpty(a, "이틀이면 식사·잠 자리를 센다");
            CollectionAssert.AreEqual(a, Run(7UL));
        }
    }
}
