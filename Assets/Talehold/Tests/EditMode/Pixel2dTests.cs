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
            var pieces = BuildingKit2D.Place(d).ToList();
            var door = SimTile.From(d.Doors.Single());
            Assert.AreEqual(2, pieces.Count(p => p.id == "foundation_threshold_south"));
            Assert.IsTrue(pieces.Where(p => p.at == door || p.end == door)
                .All(p => p.id == "foundation_threshold_south"));
            Assert.IsTrue(pieces.Any(p => p.id == "entry_sign" && p.at == new SimTile(door.X + 1, door.Y)));
            foreach (var id in pieces.Select(p => p.id).Distinct())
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
                Assert.AreEqual(pieces.Count, host.transform.Cast<Transform>().Count(t => t.name.StartsWith("Building kit ")));
                Assert.AreEqual(0, map.MissingCount);
            }
            finally { Object.DestroyImmediate(host); }
        }
    }
}
