using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Run;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>배치 편집기 (09 9.0.12): 가구 출처 표시, 데이터 고쳐 쓰기.</summary>
    public class PlacementEditsTests
    {
        [Test]
        public void ParseFacilitySource()
        {
            Assert.IsTrue(PlacementEdits.ParseFacility("facility:training_ground:2:5", out var f, out var lv, out var i));
            Assert.AreEqual(("training_ground", 2, 5), (f, lv, i));
            Assert.IsFalse(PlacementEdits.ParseFacility("decor:keep", out _, out _, out _));
            Assert.IsFalse(PlacementEdits.ParseFacility(null, out _, out _, out _));
        }

        [Test]
        public void MovesSameFurnitureInEveryLevelOfThatFacilityOnly()
        {
            string json = "{\n  \"m\": [\n" +
                "    {\"id\": \"yard\", \"levels\": [{\"furniture\": [{\"type\": \"rack\", \"pos\": [3, 4]}, {\"type\": \"dummy\", \"pos\": [3, 4]}]}, {\"furniture\": [{\"type\": \"rack\", \"pos\": [3,4]}]}]},\n" +
                "    {\"id\": \"other\", \"levels\": [{\"furniture\": [{\"type\": \"rack\", \"pos\": [3, 4]}]}]}\n  ]\n}";
            int n = PlacementEdits.MoveFacilityFurniture(ref json, "yard", "rack", 3, 4, 5, 6);
            Assert.AreEqual(2, n, "두 레벨");
            StringAssert.Contains("{\"type\": \"rack\", \"pos\": [5, 6]}, {\"type\": \"dummy\", \"pos\": [3, 4]}", json, "다른 종류는 그대로");
            StringAssert.Contains("{\"id\": \"other\", \"levels\": [{\"furniture\": [{\"type\": \"rack\", \"pos\": [3, 4]}]}]}", json, "다른 시설은 그대로");
            Assert.AreEqual(0, PlacementEdits.MoveFacilityFurniture(ref json, "yard", "rack", 9, 9, 1, 1), "없으면 0");
        }

        [Test]
        public void SetsOrInsertsKeyValueInsideTheNamedListOnly()
        {
            string json = "{\n  \"a\": [\n    {\n      \"key\": \"rack\",\n      \"value\": 1.6\n    }\n  ],\n  \"b\": [\n    {\n      \"key\": \"rack\",\n      \"value\": 9\n    }\n  ]\n}";
            Assert.IsTrue(PlacementEdits.SetKeyValue(ref json, "a", "rack", 1.25f));
            Assert.AreEqual(1.25f, PlacementEdits.GetKeyValue(json, "a", "rack", 0f), 1e-4f);
            Assert.AreEqual(9f, PlacementEdits.GetKeyValue(json, "b", "rack", 0f), 1e-4f, "다른 목록은 그대로");
            Assert.IsTrue(PlacementEdits.SetKeyValue(ref json, "b", "stool", 90f));
            Assert.AreEqual(90f, PlacementEdits.GetKeyValue(json, "b", "stool", 0f), 1e-4f, "없으면 넣는다");
            Assert.AreEqual(-1f, PlacementEdits.GetKeyValue(json, "a", "stool", -1f));
            Assert.IsFalse(PlacementEdits.SetKeyValue(ref json, "none", "x", 1f), "목록이 없으면 false");
            Assert.AreEqual(json.Count(c => c == '{'), json.Count(c => c == '}'), "괄호 짝이 맞는다");
        }

        [Test]
        public void RealFilesRoundTripUnchanged()
        {
            string dir = Path.Combine(Application.streamingAssetsPath, "Data");
            string fac = File.ReadAllText(Path.Combine(dir, "facilities.json")), copy = fac;
            var origin = DataLoader.LoadAll(dir).Data.FacilitiesOf("first_winter").First(f => f.Id == "training_ground")
                .Levels[0].Furniture.First(f => f.Type == "weapon_rack").Pos;
            int x = origin[0], y = origin[1];
            Assert.Greater(PlacementEdits.MoveFacilityFurniture(ref copy, "training_ground", "weapon_rack", x, y, x + 1, y), 0);
            Assert.AreNotEqual(fac, copy);
            PlacementEdits.MoveFacilityFurniture(ref copy, "training_ground", "weapon_rack", x + 1, y, x, y);
            Assert.AreEqual(fac, copy, "옮겼다 되돌리면 파일이 그대로");

            string view = File.ReadAllText(Path.Combine(dir, "view3d.json")), v2 = view;
            float h = PlacementEdits.GetKeyValue(view, "furnitureHeights", "weapon_rack", -1f);
            Assert.Greater(h, 0f);
            PlacementEdits.SetKeyValue(ref v2, "furnitureHeights", "weapon_rack", h);
            Assert.AreEqual(view, v2, "같은 값을 쓰면 파일이 그대로");
        }

        [TestCase(-3, 2, false, true)]  // (1,3), 막힘·우회 없음
        [TestCase(-1, 3, false, false)] // (3,4), 길은 열려 있지만 두 칸 우회
        [TestCase(-1, 1, false, false)] // (3,2), 자리와 겹침
        [TestCase(2, 0, false, false)]  // (6,1), 외벽과 겹침
        [TestCase(0, 0, true, true)]
        public void DecorOverridesValidateFinalPaths(int dx, int dy, bool removed, bool valid)
        {
            var room = new BuildingDef { Place = "room", Rect = new[] { 0, 0, 7, 7 }, Doors = { new[] { 3, 6 } } };
            var furniture = new[] { new FurniturePlacementDef { Type = "table", Pos = new[] { 3, 1 } } };
            var types = new[]
            {
                new FurnitureDef { Id = "table", Seats = { new SeatDef { Offset = new[] { 0, 1 } } } },
                new FurnitureDef { Id = "barrel" }
            };
            var rule = new DecorRuleDef { Place = "room", MaxDetour = 0, Near = { new DecorNearDef { Furniture = "table", Type = "barrel" } } };
            var automatic = DecorPlanner.Plan(room, furniture, types, rule).Single();
            Assert.AreEqual(new Tile(4, 1), Tile.From(automatic.Pos));
            var edits = new Dictionary<string, PlacementOverride> { [automatic.Source] = new PlacementOverride { Dx = dx, Dy = dy, Removed = removed } };
            var errors = new List<string>();
            var result = DecorPlanner.Plan(room, furniture, types, rule, edits, errors.Add);
            Assert.AreEqual(valid, errors.Count == 0);
            if (valid && removed) Assert.IsEmpty(result);
            else
            {
                var entry = result.Single();
                Assert.AreEqual(automatic.Source, entry.Source);
                Assert.AreEqual(new Tile(4, 1), entry.AutomaticTile);
                Assert.AreEqual(valid ? new Tile(4 + dx, 1 + dy) : new Tile(4, 1), Tile.From(entry.Pos));
            }

            var translation = new Tile(10, 20);
            var movedRoom = MapComposer.Translate(room, room.Place, translation);
            var movedFurniture = new[] { new FurniturePlacementDef { Type = "table", Pos = new[] { 13, 21 } } };
            Assert.AreEqual(automatic.Source, DecorPlanner.Plan(movedRoom, movedFurniture, types, rule).Single().Source);
        }

        [Test]
        public void FixedHandleKeepsItsAnchorAcrossEditsAndSave()
        {
            var go = new GameObject("고정 배치 시험");
            try
            {
                go.transform.position = new Vector3(2, 0, -3);
                var handle = go.AddComponent<PlacementHandle>();
                handle.tileX = 2;
                handle.tileY = 3;
                handle.originalScale = Vector3.one;
                handle.InitFixed(go.transform.position, new PlacementOverride { Dx = 1, Yaw = 90, Scale = 1.2f }, t => t.X < 5);
                Assert.AreEqual(new Vector3(3, 0, -3), go.transform.position);
                Assert.AreEqual(1.2f * Vector3.one, go.transform.localScale);
                Assert.IsFalse(handle.FixedChanged);
                handle.MoveFixed(new Vector2Int(3, 1));
                Assert.IsFalse(handle.TargetAllowed);
                handle.MoveFixed(new Vector2Int(2, 1));
                handle.CommitFixed();
                handle.FixedEdit.Removed = true;
                handle.ApplyFixed();
                Assert.IsFalse(go.activeSelf);
                handle.RestoreFixed();
                Assert.IsTrue(go.activeSelf);
                Assert.AreEqual(new Vector3(4, 0, -4), go.transform.position);
                Assert.IsFalse(handle.FixedChanged);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void ComposedFurnitureKnowsItsSource()
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            var world = ClassicRun.Create(data, 1UL, "first_winter", RunPhase.Life);
            var furniture = world.Map.Def.Furniture;
            Assert.IsTrue(furniture.All(f => f.Source != null), "모든 가구에 출처");
            var rack = furniture.First(f => f.Type == "weapon_rack" && f.Place == "training_ground");
            Assert.IsTrue(PlacementEdits.ParseFacility(rack.Source, out var fac, out var lv, out var i));
            Assert.AreEqual("training_ground", fac);
            var def = data.FacilitiesOf("first_winter").First(x => x.Id == fac).Level(lv).Furniture[i];
            Assert.AreEqual("weapon_rack", def.Type);
            CollectionAssert.AreEqual(rack.Pos, def.Pos, "출처의 정의 좌표 = 놓인 칸(옮기지 않은 시설)");
            Assert.IsTrue(furniture.Any(f => f.Source.StartsWith("decor:")), "자동 꾸밈은 decor 출처");
        }
    }
}
