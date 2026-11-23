using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests.EditMode
{
    /// <summary>조립 건물 시험(09 9.0.6): 지붕 덩어리·처마·창·문·메시 높이.</summary>
    public sealed class ModularBuildingTests
    {
        static BuildingDef CanteenL1() => new BuildingDef { Place = "canteen", Rect = new[] { 6, 21, 8, 9 }, Doors = new List<int[]> { new[] { 9, 29 } } };
        static BuildingDef CanteenL2() => new BuildingDef
        {
            Place = "canteen", Rect = new[] { 6, 21, 13, 9 },
            Doors = new List<int[]> { new[] { 9, 29 }, new[] { 13, 26 } },
            Partitions = new List<int[]> { new[] { 13, 22, 13, 28 } },
        };

        [Test]
        public void RoofBlocks_SingleWithoutFullPartition()
        {
            var blocks = ModularBuilding.RoofBlocks(CanteenL1());
            Assert.AreEqual(1, blocks.Count);
            Assert.IsFalse(blocks[0].Annex);
            Assert.AreEqual(new RectInt(6, 21, 8, 9), blocks[0].Area);
        }

        [Test]
        public void RoofBlocks_FullPartitionMakesMainAndAnnex()
        {
            var blocks = ModularBuilding.RoofBlocks(CanteenL2());
            Assert.AreEqual(2, blocks.Count);
            var main = blocks.Single(b => !b.Annex);
            var annex = blocks.Single(b => b.Annex);
            Assert.AreEqual(new RectInt(6, 21, 8, 9), main.Area, "칸막이 칸까지 본채");
            Assert.AreEqual(new RectInt(13, 21, 6, 9), annex.Area, "칸막이 칸은 양쪽이 나눠 가진다");
        }

        [Test]
        public void RoofBlocks_ShortPartitionKeepsOneRoof()
        {
            var def = CanteenL2();
            def.Partitions[0] = new[] { 13, 24, 13, 28 }; // 끝까지 가르지 않는 칸막이
            Assert.AreEqual(1, ModularBuilding.RoofBlocks(def).Count);
        }

        [Test]
        public void EaveAt_AnnexLowerPartitionTakesHigher()
        {
            var blocks = ModularBuilding.RoofBlocks(CanteenL2());
            Assert.AreEqual(2.6f, ModularBuilding.EaveAt(blocks, 6, 25, 2.6f, 0.6f), 1e-4);
            Assert.AreEqual(2.0f, ModularBuilding.EaveAt(blocks, 18, 25, 2.6f, 0.6f), 1e-4);
            Assert.AreEqual(2.6f, ModularBuilding.EaveAt(blocks, 13, 25, 2.6f, 0.6f), 1e-4, "칸막이 칸은 본채 처마");
        }

        [Test]
        public void RoofMesh_RidgeFollowsPitchAlongLongAxis()
        {
            var block = new RectInt(0, 0, 9, 5); // 가로가 길다 → 용마루는 x를 따른다, 반폭 2
            var (roof, gable, ridge) = ModularBuilding.RoofMesh(block, 2f, 0.75f, 0.5f, 0.5f);
            Assert.AreEqual(2f + 2f * 0.75f, ridge, 1e-4);
            Assert.AreEqual(ridge, roof.bounds.max.y, 1e-4);
            Assert.AreEqual(2f - 0.5f * 0.75f, roof.bounds.min.y, 1e-4, "처마를 내민 만큼 낮다");
            Assert.AreEqual(-0.5f, roof.bounds.min.x, 1e-4);
            Assert.AreEqual(8.5f, roof.bounds.max.x, 1e-4);
            Assert.AreEqual(ridge, gable.bounds.max.y, 1e-4, "박공 꼭대기 = 용마루");
            Assert.AreEqual(ridge, ModularBuilding.RoofHeightAt(block, 2f, 0.75f, 4f, -2f), 1e-4);
            Assert.AreEqual(2f, ModularBuilding.RoofHeightAt(block, 2f, 0.75f, 4f, 0f), 1e-4, "벽선 = 처마");
        }

        [Test]
        public void RoofTrim_CoversRidgeAndOverhang()
        {
            var block = new RectInt(0, 0, 9, 5);
            var trim = ModularBuilding.RoofTrimMesh(block, 2f, 0.75f, 0.5f, 0.2f, 0.4f);
            float ridge = 2f + 2f * 0.75f;
            Assert.Greater(trim.bounds.max.y, ridge, "용마루 덮개는 용마루 위로");
            Assert.Less(trim.bounds.min.x, -0.5f + 1e-3f, "박공 끝 판은 처마 끝까지");
            Assert.Greater(trim.bounds.max.x, 8.5f - 1e-3f);
            Assert.Greater(trim.vertexCount, 0);
        }

        [Test]
        public void StepMesh_OutsideOuterDoorOnly()
        {
            var def = CanteenL2();
            var steps = ModularBuilding.StepMesh(def, 0.44f, 0.18f, 0.6f, 1.1f);
            Assert.AreEqual(0.18f, steps.bounds.max.y, 1e-4);
            Assert.AreEqual(9f, steps.bounds.center.x, 1e-4, "바깥 문(9,29) 앞 하나만");
            Assert.Less(steps.bounds.max.z, -29f, "남쪽 벽 바깥(월드 z = −y보다 남)");
        }

        [Test]
        public void Windows_SkipCornersAndDoorNeighbours()
        {
            var def = CanteenL1();
            var wins = ModularBuilding.Windows(def, 3);
            Assert.IsNotEmpty(wins);
            foreach (var (t, _) in wins)
            {
                Assert.IsTrue(def.IsBorder(t) && def.IsWall(t));
                Assert.IsFalse((t.X == 6 || t.X == 13) && (t.Y == 21 || t.Y == 29), "모서리");
                Assert.IsFalse(System.Math.Abs(t.X - 9) + System.Math.Abs(t.Y - 29) <= 1, "문 옆");
            }
            Assert.IsTrue(wins.Any(w => w.yaw == 0f) && wins.Any(w => w.yaw == 180f) && wins.Any(w => w.yaw == 90f) && wins.Any(w => w.yaw == 270f), "네 변 모두 창");
        }

        [Test]
        public void OuterDoors_OnlyBorderDoorsFacingOut()
        {
            var doors = ModularBuilding.OuterDoors(CanteenL2());
            Assert.AreEqual(1, doors.Count, "칸막이 문(13,26)은 바깥 문이 아니다");
            Assert.AreEqual(new Tile(9, 29), doors[0].tile);
            Assert.AreEqual(0f, doors[0].yaw, "남쪽 벽");
        }

        [Test]
        public void WallMesh_SplitAtWaistAndAnnexLower()
        {
            var def = CanteenL2();
            var blocks = ModularBuilding.RoofBlocks(def);
            var low = ModularBuilding.WallMesh(def, 0.1f, 0.55f, 0.32f);
            Assert.AreEqual(0.55f, low.bounds.max.y, 1e-4);
            var high = ModularBuilding.WallMesh(def, 0.55f, (x, y) => ModularBuilding.EaveAt(blocks, x, y, 2.6f, 0.6f), 0.32f);
            Assert.AreEqual(0.55f, high.bounds.min.y, 1e-4);
            Assert.AreEqual(2.6f, high.bounds.max.y, 1e-4);
            var foundation = ModularBuilding.FoundationMesh(def, 0.25f, 0.44f);
            Assert.AreEqual(0.25f, foundation.bounds.max.y, 1e-4);
            Assert.AreEqual(6 - 0.22f, foundation.bounds.min.x, 1e-4);
        }

        [Test]
        public void Door_OpensWhenSomeoneNearAndClosesAfter()
        {
            float open = 0f;
            for (int i = 0; i < 10; i++) open = ModularBuilding.StepDoor(open, true, 100f, 240f, 0.1f);
            Assert.AreEqual(1f, open, 1e-4, "가까이 있으면 끝까지 연다");
            open = ModularBuilding.StepDoor(open, false, 100f, 240f, 0.1f);
            Assert.AreEqual(1f - 0.24f, open, 1e-4, "없으면 닫는 쪽으로");
            var closed = Quaternion.Euler(0, 90, 0);
            Assert.AreEqual(0f, Quaternion.Angle(closed, ModularBuilding.DoorRotation(closed, 0f, 100f)), 1e-3);
            Assert.AreEqual(100f, Quaternion.Angle(closed, ModularBuilding.DoorRotation(closed, 1f, 100f)), 1e-2);
        }

        [Test]
        public void Config_CanteenIsModularWithKnownChimneyFurniture()
        {
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            Assert.IsTrue(cfg.IsModular("canteen"));
            Assert.IsFalse(cfg.IsModular("smithy"));
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            foreach (var look in cfg.buildingLooks)
                if (!string.IsNullOrEmpty(look.chimneyOver))
                    Assert.IsTrue(data.Furniture.Any(f => f.Id == look.chimneyOver), "furniture.json에 없는 굴뚝 가구: " + look.chimneyOver);
            Assert.Less(cfg.modular.waistHeight, cfg.modular.wallHeight - cfg.modular.annexDrop);
            Assert.AreEqual(cfg.interiorWallHeight, cfg.modular.waistHeight, 1e-4, "허리 높이 = 열린 단면 벽 높이");
            Assert.Greater(cfg.modular.postSize, cfg.modular.wallThickness, "기둥이 벽 밖으로 드러나야 목골조가 보인다");
            Assert.AreEqual(cfg.modular.postEvery, cfg.modular.windowEvery, "창이 기둥과 겹치지 않게 같은 간격");
        }
    }
}
