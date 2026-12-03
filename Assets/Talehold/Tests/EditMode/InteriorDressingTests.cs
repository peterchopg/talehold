using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests.EditMode
{
    /// <summary>실내 꾸밈(09 9.0.6, View 전용): 의자·깔개·곁 소품·모서리·벽 소품·징두리 판.</summary>
    public sealed class InteriorDressingTests
    {
        static Main3DConfig Config() => Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
        static GameData Data() => DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;

        static (BuildingDef def, List<(string, Tile)> furniture) CanteenLevel(GameData data, int level)
        {
            var fac = data.Facilities.Values.SelectMany(l => l).First(f => f.Id == "canteen");
            var lv = fac.Level(level);
            var def = lv.Building;
            def.Place = "canteen";
            return (def, lv.Furniture.Select(f => (f.Type, new Tile(f.Pos[0], f.Pos[1]))).ToList());
        }

        static Tile TileOf(InteriorDressing.Item it) => new Tile(Mathf.RoundToInt(it.Pos.x), Mathf.RoundToInt(-it.Pos.z));

        [Test]
        public void Seats_StoolsOnFreeSeatTilesFacingTable()
        {
            var data = Data();
            var (def, furn) = CanteenLevel(data, 2);
            var plan = InteriorDressing.Build(def, furn, data.Furniture, Config());
            var stools = plan.Items.Where(i => i.Kind == "seat").ToList();
            Assert.IsNotEmpty(stools);
            var furnTiles = new HashSet<Tile>(furn.Select(f => f.Item2));
            foreach (var s in stools)
            {
                var t = TileOf(s);
                Assert.IsTrue(InteriorDressing.IsFloor(def, t), "의자는 방 칸 위");
                Assert.IsFalse(furnTiles.Contains(t), "가구 칸에 겹치지 않는다");
                Assert.AreEqual("stool", s.Model);
            }
            // (7,24)는 (8,24) 탁자의 서쪽 자리 → 동쪽(탁자 쪽)을 본다
            var west = stools.First(s => TileOf(s).Equals(new Tile(7, 24)));
            Assert.AreEqual(270f, west.Yaw);
            Assert.AreEqual(stools.Count, stools.Select(TileOf).Distinct().Count(), "같은 칸에 의자 둘 없음");
        }

        [Test]
        public void Seats_SameInputSameResult()
        {
            var data = Data();
            var (def, furn) = CanteenLevel(data, 3);
            var a = InteriorDressing.Build(def, furn, data.Furniture, Config());
            furn.Reverse();
            var b = InteriorDressing.Build(def, furn, data.Furniture, Config());
            Assert.AreEqual(a.Items.Select(i => i.Model + i.Pos).ToArray(), b.Items.Select(i => i.Model + i.Pos).ToArray(), "가구 순서와 무관");
            Assert.AreEqual(a.Rug, b.Rug);
            Assert.IsTrue(a.Items.All(i => i.Kind == "seat"), "View는 의자만(막는 꾸밈은 Data DecorPlanner)");
        }

        [Test]
        public void Rug_CoversTablesInsideRoom()
        {
            var data = Data();
            var (def, furn) = CanteenLevel(data, 2);
            var plan = InteriorDressing.Build(def, furn, data.Furniture, Config());
            Assert.IsTrue(plan.Rug.HasValue);
            var r = plan.Rug.Value;
            foreach (var f in furn.Where(f => f.Item1 == "table"))
                Assert.IsTrue(r.Contains(new Vector2(f.Item2.X, -f.Item2.Y)), "탁자는 깔개 위");
            Assert.GreaterOrEqual(r.xMin, def.Rect[0] + 0.5f - 1e-4f, "벽 안쪽");
            Assert.LessOrEqual(r.yMax, -(def.Rect[1] + 0.5f) + 1e-4f);
        }

        [Test]
        public void Lining_OnRoomSideOfWallsOnly()
        {
            var def = new BuildingDef { Place = "t", Rect = new[] { 0, 0, 5, 4 }, Doors = new List<int[]> { new[] { 2, 3 } } };
            var m = ModularBuilding.LiningMesh(def, 0.32f, 0.05f, 0.55f);
            Assert.Greater(m.vertexCount, 0);
            Assert.AreEqual(0.55f, m.bounds.max.y, 1e-4);
            Assert.AreEqual(0.16f, m.bounds.min.x, 1e-4, "서쪽 벽 안면");
            Assert.AreEqual(4f - 0.16f, m.bounds.max.x, 1e-4, "동쪽 벽 안면");
        }

        [Test]
        public void DecorLean_FacesAwayFromWallAndLeansIn()
        {
            var def = new BuildingDef { Place = "t", Rect = new[] { 0, 0, 6, 5 }, Doors = new List<int[]> { new[] { 2, 4 } } };
            var west = Main3DPlan.DecorLean(def, new Tile(1, 2), 0.2f).Value;
            Assert.AreEqual(270f, west.yaw, "서쪽 벽을 등지면 동쪽을 본다");
            Assert.AreEqual(-0.2f, west.offset.x, 1e-4);
            Assert.IsNull(Main3DPlan.DecorLean(def, new Tile(3, 2), 0.2f), "벽에서 떨어진 칸");
        }

        [Test]
        public void ChairClip_ByMotionOnlyWhereSeatFurnitureHasChairModel()
        {
            var cfg = Config();
            Assert.AreEqual("SitChair", Main3DPlan.ChairClip("sit", "Sit", "table", cfg.SeatModels, cfg.ChairClips), "탁자 자리 = 걸상");
            Assert.AreEqual("hand_ladle", cfg.HeldOf("table_spoon").model);
            Assert.AreEqual("SitChair", Main3DPlan.ChairClip("eat", "Sit", "table", cfg.SeatModels, cfg.ChairClips), "걸상에서 먹기");
            Assert.AreEqual("Sit", Main3DPlan.ChairClip("eat", "Sit", "bedroll", cfg.SeatModels, cfg.ChairClips), "깔개는 바닥 앉기");
            Assert.AreEqual("Hammer", Main3DPlan.ChairClip("strike", "Hammer", "table", cfg.SeatModels, cfg.ChairClips), "다른 동작은 그대로");
            foreach (var c in cfg.ChairClips.Values) Assert.IsTrue(cfg.motionClips.Any(m => m.state == c), "동작 표에 있다: " + c);
        }

        [Test]
        public void Config_SeatModelsHaveHeightsAndFurniture()
        {
            var cfg = Config();
            var data = Data();
            foreach (var kv in cfg.SeatModels)
            {
                Assert.IsTrue(data.Furniture.Any(f => f.Id == kv.Key), "의자 표의 가구 종류: " + kv.Key);
                Assert.IsTrue(cfg.decorHeights.Any(h => h.key == kv.Value), "의자 높이 없음: " + kv.Value);
            }
            foreach (var r in data.Decor)
                foreach (var t in r.Corner.Concat(r.Wall).Concat(r.Near.Select(n => n.Type)))
                    Assert.IsTrue(cfg.FurnitureModels.ContainsKey(t), "꾸밈 가구 모델 없음: " + t);
        }
    }
}
