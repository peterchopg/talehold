using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Run;
using Talehold.View.Map;
using Talehold.View.World3D;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.Tests
{
    /// <summary>도트 3D 게임 화면 1단계 (09 9.17): 좌표, 렌더 크기, 맵 블록, 타일 상자, 데이터 검증.</summary>
    public class World3dTests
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
        public void TileAndWorldRoundTrip()
        {
            var w = World3dPlan.ToWorld(12, 7, 1.5f);
            Assert.AreEqual(new Vector3(12, 1.5f, -7), w, "북쪽(y 감소)이 +Z");
            Assert.AreEqual(new SimTile(12, 7), World3dPlan.ToTile(w));
            Assert.AreEqual(new SimTile(3, 4), World3dPlan.ToTile(new Vector3(3.4f, 0f, -3.6f)), "칸 가운데에서 반 칸 안은 그 칸");
        }

        [Test]
        public void RenderSizeIsScreenOverScaleAndTexelSized()
        {
            var b = _data.Balance.World3d;
            var (w, h, ortho) = World3dPlan.RenderSize(1920, 1080, 3, b.UnitsPerTexel);
            Assert.AreEqual(640, w);
            Assert.AreEqual(360, h);
            Assert.AreEqual(360 * b.UnitsPerTexel / 2f, ortho, 1e-5f, "세로 칸 수 × 한 칸 크기 = 직교 높이 × 2");
            var scales = new List<int> { 4, 2, 3 };
            Assert.AreEqual(4, World3dPlan.StepScale(scales, 3, 1));
            Assert.AreEqual(4, World3dPlan.StepScale(scales, 4, 1), "목록 끝에서 멈춘다");
            Assert.AreEqual(2, World3dPlan.StepScale(scales, 2, -1));
        }

        [Test]
        public void BlocksCoverWallsTowersAndBuildings()
        {
            var world = NewRun.Create(_data, 12345UL, "first_winter", RunPhase.Life, "first_winter");
            var map = world.Map.Def;
            var layout = PlaceholderArt.Analyze(map, _data.Balance.PlaceholderArt);
            var b = _data.Balance.World3d;
            var blocks = World3dPlan.Blocks(map, layout, b);
            var towers = new HashSet<SimTile>(map.Towers.Select(t => SimTile.From(t.Pos)));

            Assert.AreEqual(layout.Walls.Count(t => !towers.Contains(t)), blocks.Count(x => x.Surface == "castleWall"), "성벽 칸마다 하나 (탑 칸 제외)");
            Assert.AreEqual(map.Towers.Count, blocks.Count(x => x.Surface == "tower"));
            var buildings = blocks.Where(x => x.Surface == "buildingWall").ToList();
            Assert.AreEqual(layout.Buildings.Count, buildings.Count);
            for (int i = 0; i < buildings.Count; i++)
            {
                Assert.IsTrue(buildings[i].Roof);
                Assert.IsTrue(layout.Buildings[i].tiles.All(t => buildings[i].Area.Contains(new Vector2Int(t.X, t.Y))), "건물 칸을 모두 감싼다");
                Assert.AreEqual(b.BuildingHeight, buildings[i].Height);
            }
            Assert.IsTrue(blocks.Where(x => x.Surface == "tower").All(x => x.Height == b.TowerHeight));

            Assert.AreEqual("roof_slate", World3dPlan.RoofTile(b, "quarters"), "장소별 지붕");
            Assert.AreEqual(b.Tiles["roof"], World3dPlan.RoofTile(b, "no_such_place"), "없으면 기본 지붕");
        }

        [Test]
        public void FlatsPickOneSurfacePerTile()
        {
            var layout = new PlaceholderArt.Layout();
            var t = new SimTile(2, 3);
            layout.Field.Add(t); layout.Path.Add(t); layout.Paving.Add(t);
            layout.Path.Add(new SimTile(5, 5));
            var flats = World3dPlan.Flats(layout);
            Assert.AreEqual(2, flats.Count);
            Assert.AreEqual("paving", flats.Single(f => f.Tile.Equals(t)).Surface, "돌바닥 > 길 > 밭");
        }

        [Test]
        public void BoxUvsAreFaceSizesInUnits()
        {
            var size = new Vector3(3f, 1.6f, 2f);
            var mesh = TileSurfaces.BuildBox(size);
            Assert.AreEqual(24, mesh.vertexCount);
            var uv = mesh.uv;
            var normals = mesh.normals;
            Vector2 Max(Vector3 n) => Enumerable.Range(0, uv.Length).Where(i => normals[i] == n).Select(i => uv[i]).Aggregate(Vector2.Max);
            Assert.AreEqual(new Vector2(3f, 2f), Max(Vector3.up), "윗면 = 가로 × 세로");
            Assert.AreEqual(new Vector2(3f, 1.6f), Max(Vector3.back), "남쪽 면 = 가로 × 높이");
            Assert.AreEqual(new Vector2(2f, 1.6f), Max(Vector3.right), "동쪽 면 = 세로 × 높이");
            Assert.AreEqual(size, mesh.bounds.size);
        }

        [Test]
        public void ValidatorChecksWorld3d()
        {
            Assert.IsFalse(_data.Balance.World3d.Enabled, "다 옮기기 전까지 꺼 둔다 (09 9.17)");
            var b = new BalanceDef { World3d = new World3dBalance { DefaultScale = 5 } };
            b.World3d.Scales.AddRange(new[] { 2, 3 });
            b.World3d.Tiles["ground"] = "ground_grass";
            b.World3d.Tints["sky"] = "FFFFFF";
            var data = new GameData { Balance = b };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors);
            StringAssert.Contains("world3d.defaultScale", all);
            StringAssert.Contains("'outside' 타일이 없습니다", all);
            StringAssert.Contains("알 수 없는 면 'sky'", all);
        }
    }
}
