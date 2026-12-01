using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Run;
using Talehold.View.Map;
using Talehold.View.World3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>실내 맵 1차 (15.3·15.5 단계 6): 건물 정의·문·검증기, 실내에서 생활, 3D 블록.</summary>
    public class InteriorMapTests
    {
        static GameData _data;
        static MapDef _map;
        static MapDef Map => _map ??= ClassicRun.Map(_data, "first_winter");

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [Test]
        public void FiveBuildingsWithDoorsAndInteriorFurniture()
        {
            CollectionAssert.AreEquivalent(new[] { "keep", "smithy", "tavern", "canteen", "quarters", "infirmary", "storehouse" }, Map.Buildings.Select(b => b.Place));
            foreach (var b in Map.Buildings)
            {
                Assert.GreaterOrEqual(b.Doors.Count, 1, b.Place);
                Assert.IsTrue(b.Doors.All(d => Map.Grid.IsWalkable(Tile.From(d))), $"{b.Place}: 문은 걸을 수 있다");
                Assert.IsTrue(b.IsRoom(Tile.From(Map.Workplaces[b.Place][0])), $"{b.Place}: 작업장은 방 안");
                foreach (var f in Map.Furniture.Where(f => f.Place == b.Place))
                    Assert.IsTrue(b.IsRoom(Tile.From(f.Pos)), $"{b.Place}: 가구 {f.Type}는 방 안");
            }
            var tavern = Map.Buildings.First(b => b.Place == "tavern");
            Assert.AreEqual(0, tavern.Partitions.Count, "선술집 Lv1: 홀만 (16.5, 저장고는 Lv2)");
            Assert.AreEqual(2, Map.Buildings.First(b => b.Place == "quarters").Partitions.Count, "숙소: 방 3개");
            Assert.IsTrue(_data.Furniture.Any(f => f.Seats.Count == 0 && f.Activities.Count == 0), "장식 가구가 있다");
        }

        static MapDef Box(bool doorOnCorner = false)
        {
            int w = 9, h = 9;
            var cells = Enumerable.Repeat(true, w * h).ToArray();
            void Block(int x, int y) => cells[y * w + x] = false;
            for (int i = 2; i <= 6; i++) { Block(i, 2); Block(i, 6); Block(2, i); Block(6, i); }
            cells[6 * w + 4] = true; // 문 (4,6)
            var grid = new WalkableGrid(w, h, cells);
            var map = new MapDef { Id = "box", Size = new[] { w, h }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 0 } };
            map.Workplaces["hut"] = new List<int[]> { new[] { 4, 4 } };
            map.Buildings.Add(new BuildingDef { Place = "hut", Rect = new[] { 2, 2, 5, 5 }, Doors = { doorOnCorner ? new[] { 2, 2 } : new[] { 4, 6 } } });
            return map;
        }

        static string Errors(MapDef map)
        {
            var data = new GameData { Balance = new BalanceDef() };
            data.Maps.Add(map);
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            return string.Join("\n", errors.Where(e => e.ToString().Contains("건물")));
        }

        [Test]
        public void ValidatorAcceptsAGoodHutAndCatchesMistakes()
        {
            Assert.AreEqual("", Errors(Box()), "맞는 오두막");

            StringAssert.Contains("모서리가 아닌 테두리 칸", Errors(Box(doorOnCorner: true)));

            var wallGap = Box();
            var cells = Enumerable.Range(0, 81).Select(i => wallGap.Grid.IsWalkable(new Tile(i % 9, i / 9))).ToArray();
            cells[2 * 9 + 4] = true; // 북쪽 벽에 구멍 (4,2)
            wallGap.Grid = new WalkableGrid(9, 9, cells);
            StringAssert.Contains("(4,2)는 막혀 있어야", Errors(wallGap));

            var outsideWork = Box();
            outsideWork.Workplaces["hut"] = new List<int[]> { new[] { 0, 0 } };
            StringAssert.Contains("작업장 좌표 (0,0)가 실내가 아닙니다", Errors(outsideWork));

            var outsideFurniture = Box();
            outsideFurniture.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 7, 7 }, Place = "hut" });
            StringAssert.Contains("가구 'table' (7,7)가 실내가 아닙니다", Errors(outsideFurniture));

            var badPartition = Box();
            badPartition.Buildings[0].Partitions.Add(new[] { 3, 3, 5, 5 }); // 대각선
            StringAssert.Contains("칸막이는 실내 안의 곧은 선", Errors(badPartition));

            var overlap = Box();
            overlap.Buildings.Add(new BuildingDef { Place = "hut", Rect = new[] { 6, 6, 3, 3 }, Doors = { new[] { 7, 8 } } });
            StringAssert.Contains("겹칩니다", Errors(overlap));
        }

        [Test]
        public void SleepersSleepInsideTheQuarters()
        {
            var quarters = Map.Buildings.First(b => b.Place == "quarters");
            var world = NewRun.Create(_data, 7UL, "first_winter", RunPhase.Life);
            int seen = 0;
            for (int i = 0; i < 24 * 60; i++)
            {
                world.Tick();
                foreach (var c in world.Characters.Present().Where(c => c.Activity == Activity.Sleeping))
                {
                    Assert.IsTrue(quarters.IsInterior(c.Position), $"틱 {i} {c.Name}: 숙소 안에서 잔다 ({c.Position.X},{c.Position.Y})");
                    seen++;
                }
            }
            Assert.Greater(seen, 0, "하루 안에 누군가 잔다");
        }

        [Test]
        public void FurnitureModelsAreRegisteredAndPlaced()
        {
            var registry = Talehold.View.Art.ArtRegistry.Current;
            foreach (var f in _data.Furniture)
            {
                if (f.Look.Model != null) Assert.IsNotNull(registry.Model(f.Look.Model), $"{f.Id}: 모델 '{f.Look.Model}'이 레지스트리에 있다");
                if (f.Look.SeatModel != null) Assert.IsNotNull(registry.Model(f.Look.SeatModel), $"{f.Id}: 의자 모델 '{f.Look.SeatModel}'");
            }
            var host = new GameObject("Furniture Model Test");
            try
            {
                var view = host.AddComponent<MapView3D>();
                view.Build(Map, _data.Balance.World3d, _data.Balance.PlaceholderArt, _data.Furniture);
                int tables = Map.Furniture.Count(p => p.Type == "table");
                int expected = Map.Furniture.Count(p => _data.FurnitureType(p.Type).Look.Model != null) + tables * 4;
                Assert.AreEqual(expected, view.ModelCount, "모델이 있는 가구와 식탁 의자마다 모델 하나");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void World3dBuildsBlocksFromBuildingDefs()
        {
            var layout = MapScenery.Analyze(Map, _data.Balance.PlaceholderArt);
            var blocks = World3dPlan.Blocks(Map, layout, _data.Balance.World3d).Where(b => b.Building).ToList();
            Assert.AreEqual(7, blocks.Count, "성 + 시설 6 (16.3)");
            Assert.IsTrue(blocks.All(b => b.Def != null), "건물 정의로 짓는다");
            var tavern = blocks.First(b => b.Place == "tavern");
            Assert.AreEqual(new RectInt(50, 26, 8, 9), tavern.Area, "선술집 Lv1 건물 (16.5)");
        }
    }
}
