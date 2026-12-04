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
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            foreach (var look in cfg.buildingLooks)
                if (!string.IsNullOrEmpty(look.chimneyOver))
                    Assert.IsTrue(data.Furniture.Any(f => f.Id == look.chimneyOver), "furniture.json에 없는 굴뚝 가구: " + look.chimneyOver);
            Assert.Less(cfg.modular.waistHeight, cfg.modular.wallHeight - cfg.modular.annexDrop);
            Assert.AreEqual(cfg.interiorWallHeight, cfg.modular.waistHeight, 1e-4, "허리 높이 = 열린 단면 벽 높이");
            Assert.Greater(cfg.modular.postSize, cfg.modular.wallThickness, "기둥이 벽 밖으로 드러나야 목골조가 보인다");
            Assert.AreEqual(cfg.modular.postEvery, cfg.modular.windowEvery, "창이 기둥과 겹치지 않게 같은 간격");
        }

        // ───────── 시설별 양식 (09 9.0.6, 2026-11-25) ─────────

        [Test]
        public void Config_EveryWalledFacilityIsModular_WithKnownMaterials()
        {
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            var walled = data.Facilities.Values.SelectMany(l => l)
                .Where(f => f.Levels.Any(lv => lv.Building != null && lv.Building.Valid)).Select(f => f.Id).Distinct().ToList();
            Assert.Greater(walled.Count, 5);
            var mats = new HashSet<string>(cfg.modularMaterials.Select(m => m.id));
            foreach (var id in walled)
            {
                Assert.IsTrue(cfg.IsModular(id), "벽이 있는 시설은 조립 건물: " + id);
                var look = cfg.LookOf(id);
                foreach (var m in new[] { look.wallLow, look.wallHigh, look.roof, look.timber, look.foundation })
                    if (!string.IsNullOrEmpty(m)) Assert.IsTrue(mats.Contains(m), $"{id}: modularMaterials에 없는 재질 {m}");
                Assert.IsTrue(string.IsNullOrEmpty(look.roofShape) || look.roofShape == "gable" || look.roofShape == "flat", id + ": 지붕 모양");
            }
            foreach (var m in cfg.modularMaterials)
            {
                Assert.IsTrue(File.Exists("docs/art/concepts/main3d/" + m.texture), "원안 질감 없음: " + m.texture);
                Assert.AreEqual(3, m.tint.Length);
            }
            foreach (var l in cfg.buildingLooks.Where(l => !string.IsNullOrEmpty(l.sign)))
                Assert.IsTrue(l.sign == "piece_sign_" + l.place || (l.place == "canteen" && l.sign == "piece_sign"),
                    $"{l.place}: 간판은 그 시설 것만(남의 간판을 빌리면 거짓 정보) — {l.sign}");
        }

        [Test]
        public void Decor_EveryWalledFacilityHasRules_WithKnownFurnitureAndModels()
        {
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            var kinds = new HashSet<string>(data.Furniture.Select(f => f.Id));
            foreach (var place in new[] { "canteen", "tavern", "quarters", "infirmary", "smithy", "storehouse", "keep" })
            {
                var rule = data.Decor.FirstOrDefault(r => r.Place == place);
                Assert.IsNotNull(rule, "꾸밈 규칙 없음: " + place);
                var types = rule.Near.Select(n => n.Type).Concat(rule.Corner).Concat(rule.Wall).ToList();
                foreach (var n in rule.Near) Assert.IsTrue(kinds.Contains(n.Furniture), $"{place}: 곁 기준 가구 {n.Furniture}");
                foreach (var t in types)
                {
                    Assert.IsTrue(kinds.Contains(t), $"{place}: furniture.json에 없는 꾸밈 {t}");
                    Assert.IsTrue(cfg.FurnitureModels.ContainsKey(t), $"{place}: 3D 모델 표에 없는 꾸밈 {t}");
                }
            }
        }

        [Test]
        public void WithLook_OverridesOnlyWhatTheLookSets()
        {
            var baseCfg = new Main3DConfig.ModularConfig();
            var same = baseCfg.WithLook(new Main3DConfig.BuildingLook());
            Assert.AreEqual(baseCfg.wallHeight, same.wallHeight);
            Assert.AreEqual(baseCfg.windowEvery, same.windowEvery);
            var keep = baseCfg.WithLook(new Main3DConfig.BuildingLook { wallHeight = 4.2f, noTimber = true, noWindows = true, roofPitch = 1.2f });
            Assert.AreEqual(4.2f, keep.wallHeight);
            Assert.AreEqual(1.2f, keep.roofPitch);
            Assert.AreEqual(0, keep.postEvery, "목골조 없음");
            Assert.AreEqual(0, keep.windowEvery, "창 없음");
            Assert.AreEqual(2.9f, baseCfg.wallHeight, 1e-4, "원본은 그대로");
        }

        [Test]
        public void FlatRoof_SlabAtEave_ParapetAndMerlonsAbove()
        {
            var block = new RectInt(27, 25, 11, 11);
            var (slab, parapet) = ModularBuilding.FlatRoofMesh(block, 4.2f, 0.32f, 0.2f, 0.55f, 0.4f, 2);
            Assert.AreEqual(4.2f, slab.bounds.max.y, 1e-3, "판 윗면 = 처마");
            Assert.AreEqual(4.2f + 0.55f + 0.4f, parapet.bounds.max.y, 1e-3, "난간 + 솟은 돌");
            Assert.AreEqual(27 - 0.16f, slab.bounds.min.x, 1e-3, "판은 벽 바깥면까지");
            var merlons = ModularBuilding.MerlonTiles(block, 2);
            Assert.IsTrue(merlons.Contains((27, 25)) && merlons.Contains((37, 35)), "모서리");
            Assert.IsFalse(merlons.Contains((28, 25)), "2칸 간격 사이");
            Assert.IsTrue(merlons.All(m => m.x == 27 || m.x == 37 || m.y == 25 || m.y == 35), "둘레에만");
            Assert.AreEqual(0, ModularBuilding.MerlonTiles(block, 0).Count);
        }

        [Test]
        public void DoorSurround_FillsAboveAndBesideTheDoor()
        {
            var def = CanteenL1(); // 남쪽 벽(y 29)의 문 (9, 29)
            var (low, high, lintel) = ModularBuilding.DoorSurroundMesh(def, (x, y) => 2.9f, (x, y) => 2.1f, 0.1f, 0.55f, 0.32f, 0.46f, 0.16f);
            Assert.AreEqual(2.9f, high.bounds.max.y, 1e-3, "문 위 벽은 처마까지");
            Assert.AreEqual(0.55f, low.bounds.max.y, 1e-3, "아래 토막은 허리까지");
            Assert.AreEqual(0.1f, low.bounds.min.y, 1e-3);
            Assert.AreEqual(9 - 0.84f, high.bounds.min.x, 1e-3, "이웃 벽 면에서");
            Assert.AreEqual(9 + 0.84f, high.bounds.max.x, 1e-3, "이웃 벽 면까지");
            Assert.AreEqual(-29f, high.bounds.center.z, 1e-3, "벽 줄 위");
            Assert.AreEqual(2.1f, lintel.bounds.center.y, 1e-3, "인방은 문 꼭대기");
            // 문 구멍(가운데 ±0.46, 문 꼭대기 아래)에는 아무것도 없다
            var v = high.vertices.Concat(low.vertices);
            Assert.IsFalse(v.Any(p => p.x > 9 - 0.45f && p.x < 9 + 0.45f && p.y < 2.09f), "문 구멍은 비운다");
        }

        [Test]
        public void DoorSurround_SideWallRunsAlongZ()
        {
            var def = new BuildingDef { Place = "infirmary", Rect = new[] { 18, 48, 8, 7 }, Doors = new List<int[]> { new[] { 18, 51 } } };
            var (_, high, _) = ModularBuilding.DoorSurroundMesh(def, (x, y) => 2.9f, (x, y) => 2.1f, 0.1f, 0.55f, 0.32f, 0.46f, 0.16f);
            Assert.AreEqual(18f, high.bounds.center.x, 1e-3, "서쪽 벽 줄 위");
            Assert.AreEqual(1.68f, high.bounds.size.z, 1e-3, "벽을 따라 z로 뻗는다");
        }

        [Test]
        public void BannerCorners_OnTheDoorSide()
        {
            var keep = new BuildingDef { Place = "keep", Rect = new[] { 27, 25, 11, 11 }, Doors = new List<int[]> { new[] { 32, 35 } } };
            var c = ModularBuilding.BannerCorners(keep);
            CollectionAssert.AreEquivalent(new[] { new Tile(27, 35), new Tile(37, 35) }, c.Select(x => x.tile).ToArray(), "남쪽 문 → 남쪽 두 모퉁이");
            Assert.IsTrue(c.All(x => x.yaw == 0f));
        }

        [Test]
        public void Construction_StageFollowsProgressThresholds()
        {
            var stages = new[] { 0.35f, 0.75f };
            Assert.AreEqual(0, Main3DPlan.ConstructionStage(0f, stages), "기단·허리 벽");
            Assert.AreEqual(0, Main3DPlan.ConstructionStage(0.34f, stages));
            Assert.AreEqual(1, Main3DPlan.ConstructionStage(0.35f, stages), "위 벽");
            Assert.AreEqual(2, Main3DPlan.ConstructionStage(0.9f, stages), "지붕");
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            Assert.AreEqual(2, cfg.construction.stages.Length);
            Assert.Less(cfg.construction.stages[0], cfg.construction.stages[1]);
        }

        [Test]
        public void Construction_ScaffoldAroundBorderFacingOut()
        {
            var spots = Main3DPlan.ScaffoldSpots(new[] { 35, 8, 7, 5 }, 2);
            Assert.IsTrue(spots.Any(s => s.tile == new Tile(35, 8)) && spots.Any(s => s.tile == new Tile(41, 12)), "모서리");
            Assert.IsTrue(spots.All(s => s.tile.X == 35 || s.tile.X == 41 || s.tile.Y == 8 || s.tile.Y == 12), "둘레에만");
            Assert.AreEqual(0f, spots.First(s => s.tile == new Tile(37, 12)).yaw, "남쪽 변은 남쪽을 본다");
            Assert.AreEqual(90f, spots.First(s => s.tile == new Tile(35, 10)).yaw, "서쪽 변");
            Assert.IsFalse(spots.Any(s => s.tile == new Tile(36, 12)), "2칸 간격 사이");
        }

        [Test]
        public void HeldItems_KnownMotionsAndGrips()
        {
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            Assert.Greater(cfg.heldItems.Length, 5);
            foreach (var h in cfg.heldItems)
            {
                string key = h.item ?? h.motion;
                if (h.item != null) Assert.AreSame(h, cfg.HeldOfItem(h.item), "든 도구 규칙(20.3 1b단계)");
                else
                {
                    // table_spoon은 동작이 아니라 식탁 식사 중 View(Main3DResidents)가 직접 찾는 손 소품 키다(09 9.18.2).
                    // 식사 동작은 eat 클립이 따로 재생한다. 그 밖의 키는 동작 표(clips)에 있어야 한다.
                    Assert.IsTrue(h.motion == "table_spoon" || cfg.Clips.ContainsKey(h.motion), "동작 표에 없는 동작: " + h.motion);
                    Assert.AreSame(h, cfg.HeldOf(h.motion));
                }
                CollectionAssert.Contains(new[] { "right", "left", "both", "shoulder" }, h.grip, key);
                Assert.Greater(h.height, 0f, key);
            }
            Assert.IsNull(cfg.HeldOf("idle"), "서 있을 때는 빈손");
            Assert.IsNull(cfg.HeldOf("practice"), "연습의 검은 동작이 아니라 걸이에서 꺼낸 도구로 든다");
            var rack = cfg.RackOf("sword");
            Assert.IsNotNull(rack, "검 걸이 보기");
            Assert.IsNotNull(cfg.HeldOfItem(rack.item), "걸이 도구는 손에도 붙는다");
            Assert.AreEqual(UnityEngine.HumanBodyBones.LeftHand, HeldItems.BoneOf("left"));
            Assert.AreEqual(UnityEngine.HumanBodyBones.Chest, HeldItems.BoneOf("both"));
        }

        [Test]
        public void CornerTowers_FourCornersRiseAboveParapet()
        {
            var keep = new BuildingDef { Place = "keep", Rect = new[] { 27, 25, 11, 11 }, Doors = new List<int[]> { new[] { 32, 35 } } };
            var m = ModularBuilding.CornerTowerMesh(keep, 6.0f, 1.7f, 0.4f);
            Assert.AreEqual(6.4f, m.bounds.max.y, 1e-3, "탑 꼭대기 + 솟은 돌");
            Assert.AreEqual(27 - 0.85f, m.bounds.min.x, 1e-3);
            Assert.AreEqual(37 + 0.85f, m.bounds.max.x, 1e-3);
            Assert.AreEqual(0, ModularBuilding.CornerTowerMesh(keep, 6f, 0f, 0.4f).vertexCount, "크기 0이면 없음");
        }
    }
}
