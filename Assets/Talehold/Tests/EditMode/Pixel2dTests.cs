using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Battle;
using Talehold.View.World3D;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.Tests
{
    /// <summary>등각 도트 2D 비교 시험 (09 9.19): 좌표와 앞뒤 순서.</summary>
    public class Pixel2dTests
    {
        [Test]
        public void DefaultGameViewUsesPixel2d()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid);
            Assert.IsTrue(result.Data.Balance.World3d.Enabled);
            Assert.IsTrue(result.Data.Balance.World3d.Pixel2d.Enabled);
        }

        [Test]
        public void BattleEnemyAppearsOnPixel2dMap()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid);
            var data = result.Data;
            var world = NewRun.Create(data, 1UL, "first_winter", RunPhase.Life);
            var battle = new BattleSim(world.Map, data, world.Rng[RngStream.Combat]);
            var def = data.Enemies[0];
            var tile = Tile.From(world.Map.Def.Zones[0].Slots[0]);
            var enemy = battle.AddEnemy(tile, CombatProfile.ForEnemy(def, data));
            enemy.Enemy = new EnemyBrain(def);
            world.Battle = battle;
            world.Run.TransitionTo(world, RunPhase.WaveAlert);
            world.Run.TransitionTo(world, RunPhase.Muster);
            world.Run.TransitionTo(world, RunPhase.Battle);

            var host = new GameObject("2D enemy test");
            Material material = null;
            try
            {
                var markers = host.AddComponent<EnemyMarkers>();
                markers.Build(null, data, true);
                markers.Refresh(world, 1f);
                Assert.AreEqual(1, host.transform.childCount);
                var root = host.transform.GetChild(0);
                var expected = World2dPlan.ToWorld(tile.X, tile.Y);
                Assert.AreEqual(expected.x, root.position.x, 1e-5f);
                Assert.AreEqual(expected.y, root.position.y, 1e-5f);
                Assert.AreEqual(expected.y * data.Balance.World3d.Pixel2d.ZPerY - 0.002f, root.position.z, 1e-5f);
                var body = root.GetComponentInChildren<SpriteRenderer>();
                Assert.IsNotNull(body);
                material = body.sharedMaterial;
                Assert.AreEqual("Universal Render Pipeline/2D/Sprite-Unlit-Default", material.shader.name);
            }
            finally
            {
                Object.DestroyImmediate(host);
                if (material != null) Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void TileAndScreenRoundTrip()
        {
            for (int y = 0; y < 6; y++)
                for (int x = 0; x < 6; x++)
                    Assert.AreEqual(new SimTile(x, y), World2dPlan.ToTile(World2dPlan.ToWorld(x, y)));
        }

        [Test]
        public void SameOrientationAs3dCamera()
        {
            var o = World2dPlan.ToWorld(10, 10);
            var east = World2dPlan.ToWorld(11, 10) - o;
            var south = World2dPlan.ToWorld(10, 11) - o;
            Assert.Greater(east.x, 0f); Assert.Greater(east.y, 0f); // +x: 오른쪽 위
            Assert.Greater(south.x, 0f); Assert.Less(south.y, 0f);   // +y(남쪽): 오른쪽 아래 → 남쪽 벽이 화면 앞
            Assert.AreEqual(2f, (World2dPlan.ToWorld(1, 1) - World2dPlan.ToWorld(0, 0)).x, 1e-5f, "화면 가로로 이웃한 칸 사이 = 64 px = 2 유닛");
        }

        [Test]
        public void LowerOnScreenDrawsInFront()
        {
            Assert.Greater(World2dPlan.Order(-3f), World2dPlan.Order(2f));
        }

        [Test]
        public void DirectionalWallEdgesMeetAtCornersAndStopAtDoors()
        {
            var building = new BuildingDef { Rect = new[] { 0, 0, 5, 5 }, Doors = new List<int[]> { new[] { 2, 4 } } };
            var edges = World2dPlan.WallEdges(building).ToList();
            Assert.AreEqual(14, edges.Count, "문 칸 양쪽에서 벽이 끊긴다");
            Assert.IsFalse(edges.Any(e => e.a == new SimTile(2, 4) || e.b == new SimTile(2, 4)));
            Assert.AreEqual(2, edges.Count(e => e.a == new SimTile(0, 0) || e.b == new SimTile(0, 0)), "모서리에서 두 방향이 만난다");
            Assert.IsTrue(edges.Any(e => e.a.Y == e.b.Y));
            Assert.IsTrue(edges.Any(e => e.a.X == e.b.X));
        }

        [Test]
        public void WallRunsPreserveDoorGapsAndPartitionPassage()
        {
            var building = new BuildingDef
            {
                Rect = new[] { 46, 26, 12, 9 },
                Doors = new List<int[]> { new[] { 54, 34 }, new[] { 50, 30 } },
                Partitions = new List<int[]> { new[] { 50, 27, 50, 33 } }
            };
            var runs = World2dPlan.WallRuns(building).ToList();
            Assert.IsTrue(runs.Any(r => r.AlongX && r.Start == new SimTile(46, 26) && r.End == new SimTile(57, 26)));
            Assert.IsTrue(runs.Any(r => r.AlongX && r.Start == new SimTile(46, 34) && r.End == new SimTile(53, 34)));
            Assert.IsTrue(runs.Any(r => !r.AlongX && r.Start == new SimTile(50, 27) && r.End == new SimTile(50, 29)));
            Assert.IsFalse(runs.Any(r => r.Start == new SimTile(50, 29) && r.End == new SimTile(50, 31)));
            Assert.AreEqual(World2dPlan.WallEdges(building).Count(), runs.Sum(r => r.Length));
        }

        [Test]
        public void DirectionalWallSpritesExist()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid);
            var blocks = result.Data.Balance.World3d.Pixel2d.Blocks;
            Assert.IsTrue(blocks.DirectionalWalls);
            foreach (var stem in new[] { blocks.High, blocks.HighWindow, blocks.Low, blocks.Inner })
                foreach (var direction in new[] { "x", "y" })
                    Assert.IsNotNull(Resources.Load<Sprite>($"Pixel2D/Blocks/{stem}_{direction}"));
        }

        [Test]
        public void TavernLevelOneSwitchesExteriorAndInteriorWithoutChangingBuilding()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid);
            var data = result.Data;
            string resource = "Pixel2D/Buildings/" + data.Balance.World3d.Pixel2d.BuildingKits["tavern"] + "/";
            var manifest = Resources.Load<TextAsset>(resource + "kit");
            var kit = JsonUtility.FromJson<BuildingKit2D.Kit>(manifest.text);
            foreach (var piece in kit.pieces)
            {
                var sprite = Resources.Load<Sprite>(string.IsNullOrEmpty(piece.sprite) ? resource + piece.id : "Pixel2D/" + piece.sprite);
                Assert.IsNotNull(sprite, piece.id);
                Assert.AreEqual(32f, sprite.pixelsPerUnit, piece.id);
                Assert.AreEqual(FilterMode.Point, sprite.texture.filterMode, piece.id);
            }

            var world = NewRun.Create(data, 41UL, "first_winter", RunPhase.Life);
            var host = new GameObject("Tavern facade test");
            try
            {
                var view = host.AddComponent<MapView2D>();
                view.Build(world.Map.Def, data.Balance.World3d, data.Balance.PlaceholderArt, data.Furniture);
                var building = world.Map.Def.Buildings.Single(b => b.Place == "tavern");
                var sprites = host.GetComponentsInChildren<SpriteRenderer>();
                var blocks = data.Balance.World3d.Pixel2d.Blocks;
                foreach (var id in new[] { blocks.CastleWall, blocks.Tower })
                {
                    var perimeter = sprites.Where(s => s.name == "Block " + id).ToArray();
                    Assert.Greater(perimeter.Select(s => s.transform.position.z).Distinct().Count(), 1, id);
                    foreach (var sprite in perimeter)
                    {
                        var position = sprite.transform.position;
                        Assert.AreEqual((position.y + 0.5f) * data.Balance.World3d.Pixel2d.ZPerY,
                            position.z, 0.00001f, id);
                    }
                }
                var closed = sprites.Single(s => s.name == "Building roof tavern");
                var open = sprites.Where(s => s.name.StartsWith("Building open tavern rail_")).ToArray();
                var shared = sprites.Single(s => s.name == "Building kit tavern entry_sign");
                Assert.IsNotEmpty(open);
                Assert.IsFalse(sprites.Any(s => s.name == "Building closed tavern" || s.name == "Building open tavern"));
                Assert.IsTrue(closed.enabled && shared.enabled);
                Assert.IsFalse(open.Any(s => s.enabled));
                view.SetCutawayTarget(World2dPlan.ToWorld(building.Rect[0] + 2, building.Rect[1] + 2));
                Assert.IsFalse(closed.enabled);
                Assert.IsTrue(shared.enabled && open.All(s => s.enabled));
                view.SetCutawayTarget(World2dPlan.ToWorld(building.Rect[0] - 2, building.Rect[1] - 2));
                Assert.IsTrue(closed.enabled);
                Assert.IsFalse(open.Any(s => s.enabled));
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void TavernPorchAppearsOnlyAtThirdLevel()
        {
            var loaded = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(loaded.IsValid);
            var data = loaded.Data;
            var world = NewRun.Create(data, 41UL, "first_winter", RunPhase.Life);
            var host = new GameObject("Tavern growth test");
            try
            {
                var view = host.AddComponent<MapView2D>();
                var offset = new SimTile(-3, 2);
                for (int level = 2; level <= 3; level++)
                {
                    int shownLevel = level;
                    MapComposer.Compose(world.Map.Def, world.Map.Facilities.Defs,
                        f => f.Id == "tavern" ? shownLevel : world.Map.Facilities.Find(f.Id)?.Level ?? 0,
                        f => f.Id == "tavern" ? offset : default);
                    var building = world.Map.Def.Buildings.Single(b => b.Place == "tavern");
                    view.Rebuild(world.Map.Def, data.Balance.World3d, data.Balance.PlaceholderArt, data.Furniture);
                    var hall = host.transform.Find("Building roof tavern").GetComponent<SpriteRenderer>();
                    var cellar = host.transform.Find("Building roof tavern annex").GetComponent<SpriteRenderer>();
                    Assert.IsTrue(cellar.transform.position.x < hall.transform.position.x, "cellar is west of the hall");
                    Assert.AreEqual(0, view.MissingCount);
                    Assert.AreEqual(level == 3, host.transform.Find("Clipped floor flagstone") != null);
                    Assert.AreEqual(level == 3, host.transform.Cast<Transform>().Any(t => t.name == "Building kit tavern rail_x"));
                    view.SetCutawayTarget(World2dPlan.ToWorld(building.Rect[0] + 5, building.Rect[1] + 3));
                    Assert.IsFalse(hall.enabled || cellar.enabled);
                }
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void CanteenKitUsesTheRealDoorAndLeavesOtherLayoutsToTheDefaultRenderer()
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            var world = NewRun.Create(data, 1UL, "first_winter", RunPhase.Life);
            var d = world.Map.Def.Buildings.Single(b => b.Place == "canteen");
            var pixel = data.Balance.World3d.Pixel2d;
            string root = $"Pixel2D/Buildings/{pixel.BuildingKits[d.Place]}/";
            var manifest = Resources.Load<TextAsset>(root + "kit");
            Assert.IsNotNull(manifest);
            var kit = JsonUtility.FromJson<BuildingKit2D.Kit>(manifest.text);
            Assert.IsTrue(BuildingKit2D.Fits(d, kit));
            Assert.IsFalse(BuildingKit2D.Fits(new BuildingDef
            {
                Rect = new[] { 6, 21, 13, 9 }, Doors = new List<int[]> { new[] { 9, 29 }, new[] { 13, 26 } }
            }, kit));
            var pieces = BuildingKit2D.Place(d, kit).ToList();
            var door = SimTile.From(d.Doors.Single());
            Assert.AreEqual(2, pieces.Count(p => p.id == "foundation_threshold_south"));
            Assert.IsTrue(pieces.Where(p => p.at == door || p.end == door)
                .All(p => p.id == "foundation_threshold_south"));
            Assert.IsTrue(pieces.Any(p => p.id == "entry_sign" && p.at == new SimTile(door.X + 1, door.Y)));
            foreach (var id in pieces.Select(p => p.id).Concat(new[] { "roof", "doorway" }).Distinct())
            {
                var sprite = Resources.Load<Sprite>(root + id);
                Assert.IsNotNull(sprite, id);
                Assert.AreEqual(32f, sprite.pixelsPerUnit);
                Assert.AreEqual(FilterMode.Point, sprite.texture.filterMode);
                Assert.AreEqual(1, sprite.texture.mipmapCount);
            }

            var host = new GameObject("Canteen kit test");
            try
            {
                var map = host.AddComponent<MapView2D>();
                map.Build(world.Map.Def, data.Balance.World3d, data.Balance.PlaceholderArt, data.Furniture);
                Assert.IsNotNull(host.transform.Find("Clipped floor wood"));
                Assert.AreEqual(pieces.Count, host.transform.Cast<Transform>().Count(t => t.name.StartsWith("Building kit canteen ")));
                Assert.AreEqual(0, map.MissingCount);

                var roof = host.transform.Find("Building roof canteen").GetComponent<SpriteRenderer>();
                var entry = host.transform.Find("Building exterior canteen doorway").GetComponent<SpriteRenderer>();
                var tavern = world.Map.Def.Buildings.Single(b => b.Place == "tavern");
                var tavernRoof = host.transform.Find("Building roof tavern").GetComponent<SpriteRenderer>();
                Assert.IsTrue(roof.enabled);
                Assert.IsTrue(entry.enabled);

                map.SetCutawayTarget(World2dPlan.ToWorld(door.X, door.Y - 1));
                Assert.IsFalse(roof.enabled);
                Assert.IsFalse(entry.enabled);
                Assert.IsTrue(tavernRoof.enabled);
                map.SetCutawayTarget(World2dPlan.ToWorld(door.X, door.Y));
                Assert.IsFalse(roof.enabled);

                map.SetCutawayTarget(World2dPlan.ToWorld(tavern.Rect[0] + 2, tavern.Rect[1] + 2));
                Assert.IsTrue(roof.enabled);
                Assert.IsTrue(entry.enabled);
                Assert.IsFalse(tavernRoof.enabled);

                pixel.BuildingKits.Remove(d.Place);
                map.Rebuild(world.Map.Def, data.Balance.World3d, data.Balance.PlaceholderArt, data.Furniture);
                Assert.IsNotNull(host.transform.Find("Clipped floor wood"));
                Assert.IsNull(host.transform.Find("Building roof canteen"));
                Assert.IsTrue(host.transform.Cast<Transform>().Any(t => t.name.StartsWith("Foundation ")));
                Assert.IsFalse(host.transform.Cast<Transform>().Any(t => t.name.StartsWith("Building kit canteen ")));
                Assert.AreEqual(0, map.MissingCount);
            }
            finally { Object.DestroyImmediate(host); }
        }

        [TestCase(2, 29, "roof", "roof_annex")]
        [TestCase(3, 32, "roof_extended", "roof_annex_extended")]
        public void CanteenExpansionUsesBothRoofsAndClearsThePartitionAtLevelThree(
            int level, int doorY, string hallSprite, string kitchenSprite)
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            var world = NewRun.Create(data, 1UL, "first_winter", RunPhase.Life);
            var host = new GameObject("Canteen expansion test");
            try
            {
                var map = host.AddComponent<MapView2D>();
                MapComposer.Compose(world.Map.Def, world.Map.Facilities.Defs, f => f.Id == "canteen" ? level : f.StartLevel);
                var building = world.Map.Def.Buildings.Single(b => b.Place == "canteen");
                var manifest = Resources.Load<TextAsset>("Pixel2D/Buildings/canteen_lv1/kit");
                var kit = JsonUtility.FromJson<BuildingKit2D.Kit>(manifest.text);
                Assert.IsTrue(BuildingKit2D.Fits(building, kit));
                var passage = new SimTile(13, 26);
                var placements = BuildingKit2D.Place(building, kit).ToList();
                var partition = placements.Where(p => p.id == "partition_y").ToList();
                Assert.AreEqual(level == 2 ? 4 : 0, partition.Count);
                Assert.IsFalse(partition.Any(p => p.at == passage || p.end == passage));
                for (int y = 22; y <= 28; y++)
                {
                    var tile = new SimTile(13, y);
                    Assert.AreEqual(level == 3 || tile == passage, world.Map.Def.Grid.IsWalkable(tile));
                }
                Assert.AreEqual(new SimTile(8, doorY), BuildingKit2D.Exterior(building, kit)
                    .Single(p => p.id == "doorway").at);
                Assert.IsTrue(placements.Where(p => p.id == "foundation_threshold_south").All(p => p.at.Y == doorY));

                map.Build(world.Map.Def, data.Balance.World3d, data.Balance.PlaceholderArt, data.Furniture);
                Assert.AreEqual(partition.Count, host.transform.Cast<Transform>()
                    .Count(t => t.name == "Building kit canteen partition_y"));
                var hallRoof = host.transform.Find("Building roof canteen").GetComponent<SpriteRenderer>();
                var kitchenRoof = host.transform.Find("Building roof canteen annex").GetComponent<SpriteRenderer>();
                Assert.AreEqual(hallSprite, hallRoof.sprite.name);
                Assert.AreEqual(kitchenSprite, kitchenRoof.sprite.name);
                Assert.IsTrue(hallRoof.enabled && kitchenRoof.enabled);
                map.SetCutawayTarget(World2dPlan.ToWorld(16, 23));
                Assert.IsFalse(hallRoof.enabled || kitchenRoof.enabled);
                map.SetCutawayTarget(World2dPlan.ToWorld(9, doorY - 1));
                Assert.IsFalse(hallRoof.enabled || kitchenRoof.enabled);
                map.SetCutawayTarget(World2dPlan.ToWorld(9, doorY + 1));
                Assert.IsTrue(hallRoof.enabled && kitchenRoof.enabled);
                Assert.AreEqual(0, map.MissingCount);
            }
            finally { Object.DestroyImmediate(host); }
        }
    }
}
