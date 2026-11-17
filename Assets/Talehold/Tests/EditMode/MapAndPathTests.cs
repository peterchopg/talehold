using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Fortress;
using UnityEngine;

namespace Talehold.Tests
{
    public class MapAndPathTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>문자열 그림으로 격자를 만든다. '#'은 막힌 칸, 나머지는 걸을 수 있는 칸.</summary>
        static WalkableGrid Grid(params string[] rows)
        {
            int w = rows[0].Length, h = rows.Length;
            var cells = new bool[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    cells[y * w + x] = rows[y][x] != '#';
            return new WalkableGrid(w, h, cells);
        }

        static Tile T(int x, int y) => new Tile(x, y);

        /// <summary>작은 맵 정의. 7×7, 가운데 세로 벽(x = 3)에 y = 6에서만 틈.</summary>
        static MapDef SmallMap()
        {
            var grid = Grid(
                "...#...",
                "...#...",
                "...#...",
                "...#...",
                "...#...",
                "...#...",
                ".......");
            return new MapDef
            {
                Id = "small",
                Size = new[] { 7, 7 },
                Walkable = grid.Encode(),
                Grid = grid,
                Zones = new List<ZoneDef>
                {
                    new ZoneDef { Id = "gate", Kind = "gate", Slots = new List<int[]> { new[] { 3, 6 } }, GateHp = 100 },
                    new ZoneDef { Id = "west_wall", Kind = "wall", Slots = new List<int[]> { new[] { 0, 0 } }, Fallback = new[] { 1, 1 } },
                },
                Approaches = new Dictionary<string, List<int[]>> { ["east"] = new List<int[]> { new[] { 10, 3 }, new[] { 6, 3 } } },
                Keep = new KeepDef { Area = new List<int[]> { new[] { 0, 4 }, new[] { 1, 5 } }, Hp = 50 },
                Spawn = new[] { 1, 3 },
                GatePassage = new List<int[]> { new[] { 3, 6 } },
            };
        }

        static List<DataError> Validate(MapDef map)
        {
            var errors = new List<DataError>();
            Validator.ValidateMap(map, errors);
            return errors;
        }

        // ---------- 맵 데이터 ----------

        [Test]
        public void Map_FirstWinterLoadsWithSpecZones()
        {
            var map = _data.Map("first_winter");
            Assert.IsNotNull(map);
            Assert.AreEqual(64, map.Grid.Width, "맵 v3 (16.3)");
            Assert.AreEqual(64, map.Grid.Height);
            CollectionAssert.AreEquivalent(
                new[] { "north_wall", "west_wall", "east_wall", "gate", "keep_front" },
                map.Zones.Select(z => z.Id));
            Assert.AreEqual(new[] { 4, 3, 3, 4, 4 }, map.Zones.Select(z => z.Slots.Count).ToArray(), "06 6.2 방어 구역 슬롯 수");
            Assert.AreEqual(400, map.Zones.Single(z => z.Kind == ZoneKinds.Gate).GateHp);
            Assert.AreEqual(4, map.Towers.Count);
        }

        [Test]
        public void Map_OutsideReachesInsideOnlyThroughGate()
        {
            var map = _data.Map("first_winter");
            var outside = T(32, 1);
            var inside = T(32, 18);
            var path = new Pathfinder(map.Grid).FindPath(outside, inside);
            Assert.IsNotNull(path);
            Assert.IsTrue(path.Any(t => t.Y == 60 && t.X >= 31 && t.X <= 33), "성문 틈을 지나야 한다 (맵 v3, 16.3)");
        }

        [Test]
        public void WalkableGrid_EncodeDecodeRoundTrips()
        {
            var grid = Grid("#..", ".#.", "..#");
            var back = WalkableGrid.Decode(3, 3, grid.Encode());
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++)
                    Assert.AreEqual(grid.IsWalkable(T(x, y)), back.IsWalkable(T(x, y)));
            Assert.Throws<InvalidDataException>(() => WalkableGrid.Decode(5, 5, grid.Encode()), "바이트 수가 다르면 오류 (2바이트 ≠ 4바이트)");
            Assert.Throws<InvalidDataException>(() => WalkableGrid.Decode(3, 3, "not base64!"));
        }

        [Test]
        public void MapValidator_AcceptsValidSmallMap()
        {
            var errors = Validate(SmallMap());
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }

        [Test]
        public void MapValidator_CatchesBlockedAndOutOfBoundsPoints()
        {
            var map = SmallMap();
            map.Zones[1].Slots.Add(new[] { 3, 2 });   // 벽 칸
            map.Zones[1].Slots.Add(new[] { 9, 9 });   // 맵 밖
            map.Workplaces["farm"] = new List<int[]> { new[] { -1, 0 } };
            var errors = Validate(map);
            Assert.IsTrue(errors.Any(e => e.Message.Contains("[3,2]") && e.Message.Contains("걸을 수 없는")), string.Join("\n", errors));
            Assert.IsTrue(errors.Any(e => e.Message.Contains("[9,9]") && e.Message.Contains("맵 밖")), string.Join("\n", errors));
            Assert.IsTrue(errors.Any(e => e.Message.Contains("작업장 farm")), string.Join("\n", errors));
        }

        [Test]
        public void MapValidator_CatchesUnreachableSlotAndBlockedApproach()
        {
            var map = SmallMap();
            // 틈을 막으면 오른쪽 절반이 끊긴다: 성문 슬롯이 사라지므로 오른쪽에 슬롯을 하나 둔다.
            var grid = Grid(
                "...#...",
                "...#...",
                "...#...",
                "...#...",
                "...#...",
                "...#...",
                "...#...");
            map.Grid = grid;
            map.Walkable = grid.Encode();
            map.Zones[0].Slots = new List<int[]> { new[] { 2, 6 } };
            map.Zones[1].Slots.Add(new[] { 5, 1 });
            var errors = Validate(map);
            Assert.IsTrue(errors.Any(e => e.Message.Contains("[5,1]") && e.Message.Contains("닿지 않습니다")), string.Join("\n", errors));
            Assert.IsTrue(errors.Any(e => e.Message.Contains("접근로 east") && e.Message.Contains("성문")), string.Join("\n", errors));
        }

        [Test]
        public void MapValidator_CatchesSecondOpeningBesidesGate()
        {
            var map = SmallMap();
            // 벽 위쪽에 틈을 하나 더 내면 성문 통로를 막아도 바깥과 이어진다.
            var grid = Grid(
                ".......",
                "...#...",
                "...#...",
                "...#...",
                "...#...",
                "...#...",
                ".......");
            map.Grid = grid;
            map.Walkable = grid.Encode();
            var errors = Validate(map);
            Assert.IsTrue(errors.Any(e => e.Message.Contains("다른 틈")), string.Join("\n", errors));
        }

        [Test]
        public void Map_InsideExcludesOutsideAndPassage()
        {
            var fortress = new Talehold.Sim.Fortress.FortressMap(_data.Map("first_winter"));
            Assert.IsTrue(fortress.IsInside(T(32, 41)), "광장은 성 안");
            Assert.IsTrue(fortress.IsInside(T(32, 59)), "성벽 위 통로는 성 안");
            Assert.IsFalse(fortress.IsInside(T(32, 60)), "성문 통로");
            Assert.IsFalse(fortress.IsInside(T(40, 62)), "성 밖");
            Assert.IsFalse(fortress.IsInside(T(32, 1)), "북쪽 성 밖");
        }

        [Test]
        public void MapValidator_CatchesBadZoneDefinitions()
        {
            var map = SmallMap();
            map.Zones.Add(new ZoneDef { Id = "gate", Kind = "moat", Slots = new List<int[]> { new[] { 0, 1 } } });
            map.LadderPoints["keep_front"] = new List<int[]> { new[] { 6, 0 } };
            map.Zones[0].GateHp = null;
            var errors = Validate(map);
            Assert.IsTrue(errors.Any(e => e.Message.Contains("중복")), string.Join("\n", errors));
            Assert.IsTrue(errors.Any(e => e.Message.Contains("moat")), string.Join("\n", errors));
            Assert.IsTrue(errors.Any(e => e.Message.Contains("ladderPoints 'keep_front'")), string.Join("\n", errors));
            Assert.IsTrue(errors.Any(e => e.Message.Contains("gateHp")), string.Join("\n", errors));
        }

        // ---------- A* ----------

        [Test]
        public void Path_OpenGridGoesDiagonal()
        {
            var pf = new Pathfinder(Grid(".....", ".....", ".....", ".....", "....."));
            var path = pf.FindPath(T(0, 0), T(4, 4));
            CollectionAssert.AreEqual(new[] { T(1, 1), T(2, 2), T(3, 3), T(4, 4) }, path);
            Assert.AreEqual(4 * Pathfinder.DiagonalCost, Pathfinder.Cost(T(0, 0), path));
        }

        [Test]
        public void Path_EqualCostTieIsBrokenTheSameWay()
        {
            // (0,0) → (2,1): "동 다음 남동"과 "남동 다음 동" 비용이 같다. 명세 규칙(h가 작은 것 먼저)이면 남동이 먼저.
            var pf = new Pathfinder(Grid("....", "....", "...."));
            var first = pf.FindPath(T(0, 0), T(2, 1));
            CollectionAssert.AreEqual(new[] { T(1, 1), T(2, 1) }, first);
            for (int i = 0; i < 5; i++)
                CollectionAssert.AreEqual(first, pf.FindPath(T(0, 0), T(2, 1)), "작업 배열을 재사용해도 같은 경로");
        }

        [Test]
        public void Path_DoesNotCutCorners()
        {
            // (0,0) → (1,1): (1,0)이 막혀 있으면 대각선으로 바로 갈 수 없다.
            var pf = new Pathfinder(Grid(".#", ".."));
            var path = pf.FindPath(T(0, 0), T(1, 1));
            CollectionAssert.AreEqual(new[] { T(0, 1), T(1, 1) }, path);
        }

        [Test]
        public void Path_GoesAroundWallAndIsOptimal()
        {
            var pf = new Pathfinder(Grid(
                "...#...",
                "...#...",
                "...#...",
                "......."));
            var path = pf.FindPath(T(0, 0), T(6, 0));
            Assert.IsNotNull(path);
            Assert.AreEqual(T(6, 0), path.Last());
            Assert.IsTrue(path.All(t => pf.Grid.IsWalkable(t)));
            // 모서리를 자를 수 없으므로 (2,3) → (3,3) → (4,3)은 직선으로 지나야 한다.
            // 최단: (0,0)→(2,3) 38 + 직선 2칸 20 + (4,3)→(6,0) 38 = 96.
            Assert.AreEqual(96, Pathfinder.Cost(T(0, 0), path));
            CollectionAssert.IsSubsetOf(new[] { T(2, 3), T(3, 3), T(4, 3) }, path);
        }

        [Test]
        public void Path_UnreachableOrBlockedReturnsNull()
        {
            var pf = new Pathfinder(Grid("..#..", "..#..", "..#.."));
            Assert.IsNull(pf.FindPath(T(0, 0), T(4, 0)), "닿지 않음");
            Assert.IsNull(pf.FindPath(T(0, 0), T(2, 0)), "도착 칸이 막힘");
            Assert.IsNull(pf.FindPath(T(-1, 0), T(1, 0)), "출발 칸이 맵 밖");
            CollectionAssert.IsEmpty(pf.FindPath(T(1, 1), T(1, 1)), "출발 = 도착");
        }

        [Test]
        public void Path_StepsAreAdjacentOnRealMap()
        {
            var map = _data.Map("first_winter");
            var pf = new Pathfinder(map.Grid);
            var start = Tile.From(map.Zones.Single(z => z.Id == "north_wall").Slots[0]);
            var goal = Tile.From(map.Zones.Single(z => z.Id == "gate").Slots[0]);
            var path = pf.FindPath(start, goal);
            Assert.IsNotNull(path);

            var prev = start;
            foreach (var t in path)
            {
                int dir = Enumerable.Range(0, 8).Single(d =>
                    WalkableGrid.Directions[d].X == t.X - prev.X && WalkableGrid.Directions[d].Y == t.Y - prev.Y);
                Assert.IsTrue(map.Grid.CanStep(prev, dir), $"{prev} → {t}");
                prev = t;
            }
            Assert.AreEqual(Pathfinder.Heuristic(start, goal), Pathfinder.Cost(start, path), "건물이 없는 길이면 옥타일 거리와 같다");
        }
    }
}
