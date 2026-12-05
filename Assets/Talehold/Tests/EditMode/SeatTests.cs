using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>가구와 자리 (15.3, 15.5 단계 1·2): 데이터·검증기, 예약, 행동 연결.</summary>
    public class SeatTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static MapDef SmallMap(int w = 8, int h = 6)
        {
            var cells = Enumerable.Repeat(true, w * h).ToArray();
            cells[2 * w + 5] = false; // (5,2) 막힘
            var grid = new WalkableGrid(w, h, cells);
            var map = new MapDef { Id = "seat_test", Size = new[] { w, h }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 0 } };
            map.Workplaces["canteen"] = new List<int[]> { new[] { 3, 3 } };
            return map;
        }

        static FurnitureDef Table => new FurnitureDef
        {
            Id = "table", Name = "식탁", Activities = { "Eating" },
            Seats = { new SeatDef { Offset = new[] { -1, 0 }, Facing = "E" }, new SeatDef { Offset = new[] { 1, 0 }, Facing = "W" } },
        };

        // ---------- 단계 1: 데이터 ----------

        [Test]
        public void RealMapHasSeatsForLifePlaces()
        {
            var seats = new SeatMap(ClassicRun.Map(_data, "first_winter"), _data.Furniture);
            Assert.AreEqual(95, seats.All.Count, "시설 Lv1로 합친 맵 (16.4), 밭의 모든 고랑과 노점마다 상인 1·손님 2 (13.6 장보기)");
            Assert.AreEqual(3, seats.All.Count(s => s.Serves("market", "Vending")), "시장 Lv1 노점 3개 (13.6 단계 16b)");
            Assert.AreEqual(12, seats.All.Count(s => s.Serves("quarters", "Sleeping")), "침상 12개");
            Assert.AreEqual(8, seats.All.Count(s => s.Serves("canteen", "Eating")), "식당 Lv1 자리 8개 (16.5)");
            Assert.AreEqual(8, seats.All.Count(s => s.Serves("tavern", "Resting")), "선술집 자리 8개");
            Assert.AreEqual(5, seats.All.Count(s => s.Serves("training_ground", "Training")), "허수아비 5개");
            Assert.AreEqual(49, seats.All.Count(s => s.Serves("farm", "Working")), "밭 고랑 49개");
            Assert.IsTrue(seats.Covers("farm", "Working") && seats.Covers("smithy", "Working"));
            Assert.IsFalse(seats.Covers("keep", "Working"), "자리 없는 장소는 예전처럼 장소 좌표");
            CollectionAssert.AreEqual(Enumerable.Range(0, seats.All.Count), seats.All.Select(s => s.Index), "자리 번호는 맵 순서");
        }

        [Test]
        public void ValidatorCatchesBadFurniture()
        {
            var map = SmallMap();
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 4, 2 }, Place = "canteen" });   // 오른쪽 자리 (5,2)가 막힘
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 2, 4 }, Place = "canteen" });   // 자리 (1,4)·(3,4)
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 3, 4 }, Place = "canteen" });   // 가구 칸이 앞 자리 (3,4)와 겹침, 자리 (2,4)가 앞 가구 칸
            map.Furniture.Add(new FurniturePlacementDef { Type = "sofa", Pos = new[] { 1, 1 }, Place = "canteen" });
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 1, 1 }, Place = "attic" });
            var bad = new FurnitureDef { Id = "bad", Activities = { "Dancing" }, Seats = { new SeatDef { Offset = new[] { 0, 1 }, Facing = "Up" } } };
            var data = new GameData { Balance = new BalanceDef() };
            data.Maps.Add(map);
            data.Furniture.Add(Table);
            data.Furniture.Add(bad);
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors);
            StringAssert.Contains("자리 (5,2): 걸을 수 없는 칸", all);
            StringAssert.Contains("다른 가구 칸과 겹칩니다", all);
            StringAssert.Contains("'sofa': furniture.json에 없습니다", all);
            StringAssert.Contains("장소 'attic'", all);
            StringAssert.Contains("알 수 없는 활동 'Dancing'", all);
            StringAssert.Contains("facing 'Up'", all);
        }

        [Test]
        public void ValidatorCatchesUnreachableAndDuplicateSeats()
        {
            var map = SmallMap();
            var cells = Enumerable.Repeat(true, 8 * 6).ToArray();
            for (int y = 0; y < 6; y++) cells[y * 8 + 4] = false; // x=4 세로 벽: 오른쪽은 시작점에서 못 간다
            map.Grid = new WalkableGrid(8, 6, cells);
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 6, 3 }, Place = "canteen" });
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 1, 1 }, Place = "canteen" });
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 3, 1 }, Place = "canteen" }); // 왼쪽 자리 (2,1)이 앞 탁자의 오른쪽 자리와 겹침
            var data = new GameData { Balance = new BalanceDef() };
            data.Maps.Add(map);
            data.Furniture.Add(Table);
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors);
            StringAssert.Contains("시작점에서 가는 길이 없습니다", all);
            StringAssert.Contains("다른 자리와 겹칩니다", all);
        }

        // ---------- 단계 2: 예약 ----------

        static (World world, Character a, Character b) TwoResidents(MapDef map)
        {
            var world = new World(1UL, 0, RunPhase.Life, _data.Balance.Log);
            world.AttachMap(map, new[] { Table });
            var a = new Character(world.Ids.NextCharacter(), "a", "가", "human", "adult") { Position = new Tile(0, 3) };
            var b = new Character(world.Ids.NextCharacter(), "b", "나", "human", "adult") { Position = new Tile(7, 3) };
            world.Characters.Add(a);
            world.Characters.Add(b);
            return (world, a, b);
        }

        [Test]
        public void ReserveNearestFreeSeatAndBlockWhenFull()
        {
            var map = SmallMap();
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 3, 3 }, Place = "canteen" }); // 자리 (2,3) · (4,3)
            var (world, a, b) = TwoResidents(map);
            var seats = world.Map.Seats;
            var sa = seats.Reserve("canteen", "Eating", a, null);
            Assert.AreEqual(new Tile(2, 3), sa.Tile, "가까운 자리");
            Assert.AreEqual(Facings.Step("E"), sa.Facing);
            var sb = seats.Reserve("canteen", "Eating", b, null);
            Assert.AreEqual(new Tile(4, 3), sb.Tile, "남은 자리");
            Assert.IsFalse(seats.AnyFree("canteen", "Eating", new CharacterId(99)), "다 찼다");
            Assert.IsTrue(seats.AnyFree("canteen", "Eating", a.Id), "자기 자리는 빈 것으로 본다");
            Assert.IsNull(seats.Reserve("canteen", "Eating", new Character(new CharacterId(99), "c", "다", "human", "adult"), null));
            seats.Release(a.Id);
            Assert.IsNull(seats.Of(a.Id));
            Assert.IsTrue(seats.AnyFree("canteen", "Eating", new CharacterId(99)));
        }

        [Test]
        public void Seats_Blocked_OnlyGuestsHoldAndRebuildKeepsBlock()
        {
            // 자리 막기 (15.3, 24.5): 막힌 가구의 자리는 그 자리 참석자만 쥔다. Rebuild는 막기를 옮기고, Unblock이 푼다.
            var map = SmallMap();
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 3, 3 }, Place = "canteen" });
            var (world, a, b) = TwoResidents(map);
            var seats = world.Map.Seats;
            var occasion = new OccasionId(1);
            seats.Block(0, occasion, new[] { b.Id });
            Assert.AreEqual(2, seats.BlockedBy(occasion));
            Assert.IsFalse(seats.AnyFree("canteen", "Eating", a.Id), "손님이 아니면 빈 자리가 없다");
            Assert.IsNull(seats.Reserve("canteen", "Eating", a, null));
            Assert.IsNull(seats.FreeOn(0, "canteen", "Eating", a.Id));
            Assert.IsTrue(seats.AnyFree("canteen", "Eating", b.Id), "손님에게는 비었다");
            Assert.IsNotNull(seats.BlockedSeatFor(occasion, b.Id));
            Assert.IsNull(seats.BlockedSeatFor(occasion, a.Id));

            seats.Rebuild(world.Map.Def, new[] { Table });
            Assert.AreEqual(2, seats.BlockedBy(occasion), "같은 장소·칸·가구의 자리로 옮긴다");
            Assert.IsNull(seats.Reserve("canteen", "Eating", a, null));

            seats.Unblock(occasion);
            Assert.AreEqual(0, seats.BlockedBy(occasion));
            Assert.IsNotNull(seats.Reserve("canteen", "Eating", a, null), "풀리면 누구나 쥔다");
        }

        [Test]
        public void StartingActionTakesSeatAndSweepFreesIt()
        {
            var map = SmallMap();
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 3, 3 }, Place = "canteen" });
            var (world, a, b) = TwoResidents(map);
            var eat = _data.Actions.Find(x => x.Id == "L3_Eat");
            var wander = _data.Actions.Find(x => x.Id == "L11_Wander");
            var state = LifeActionSystem.Start(world, a, eat, _data);
            var seat = world.Map.Seats.Of(a.Id);
            Assert.IsNotNull(seat, "식사를 시작하면 식당 자리를 쥔다");
            Assert.AreEqual(seat.Tile, a.Move.Destination, "자리 칸으로 걷는다");

            LifeActionSystem.Start(world, b, eat, _data);
            Assert.IsTrue(LifeActionSystem.SeatBlocked(world, new Character(new CharacterId(99), "c", "다", "human", "adult"), eat, _data), "자리가 다 차면 후보가 아니다");
            Assert.IsFalse(LifeActionSystem.SeatBlocked(world, a, eat, _data), "자기 자리가 있으면 후보");

            LifeActionSystem.Start(world, a, wander, _data);
            Assert.IsNull(world.Map.Seats.Of(a.Id), "다른 행동을 시작하면 놓는다");

            b.Action.Completed = true;
            world.Map.Seats.Sweep(world.Characters);
            Assert.IsNull(world.Map.Seats.Of(b.Id), "끝난 행동의 자리는 훑을 때 놓는다");
        }

        [Test]
        public void SleepersSpreadOverBedsAndSameSeedSameBeds()
        {
            List<(int, int)> Run(ulong seed)
            {
                var world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
                var occupied = new List<(int, int)>();
                for (int i = 0; i < 24 * 60; i++)
                {
                    world.Tick();
                    var sleepers = world.Characters.Present().Where(c => c.Activity == Activity.Sleeping).ToList();
                    Assert.AreEqual(sleepers.Count, sleepers.Select(c => c.Position).Distinct().Count(), $"틱 {i}: 자는 주민은 한 칸에 한 명");
                    foreach (var c in sleepers)
                    {
                        var s = world.Map.Seats.Of(c.Id);
                        Assert.IsNotNull(s, $"{c.Name}: 침상을 쥐고 잔다");
                        Assert.AreEqual(s.Tile, c.Position, $"{c.Name}: 침상 칸에서 잔다");
                    }
                    if (i == 23 * 60) occupied = world.Map.Seats.All.Where(s => s.Occupant.HasValue).Select(s => (s.Index, s.Occupant.Value.Value)).ToList();
                }
                return occupied;
            }
            var first = Run(5UL);
            Assert.IsNotEmpty(first, "밤에는 누군가 자리를 쓴다");
            CollectionAssert.AreEqual(first, Run(5UL), "같은 시드 → 같은 자리 배정");
        }
    }
}
