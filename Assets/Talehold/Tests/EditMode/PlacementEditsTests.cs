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
            Assert.Greater(PlacementEdits.MoveFacilityFurniture(ref copy, "training_ground", "weapon_rack", 39, 53, 40, 54), 0);
            Assert.AreNotEqual(fac, copy);
            PlacementEdits.MoveFacilityFurniture(ref copy, "training_ground", "weapon_rack", 40, 54, 39, 53);
            Assert.AreEqual(fac, copy, "옮겼다 되돌리면 파일이 그대로");

            string view = File.ReadAllText(Path.Combine(dir, "view3d.json")), v2 = view;
            float h = PlacementEdits.GetKeyValue(view, "furnitureHeights", "weapon_rack", -1f);
            Assert.Greater(h, 0f);
            PlacementEdits.SetKeyValue(ref v2, "furnitureHeights", "weapon_rack", h);
            Assert.AreEqual(view, v2, "같은 값을 쓰면 파일이 그대로");
        }

        [Test]
        public void ComposedFurnitureKnowsItsSource()
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            var world = NewRun.Create(data, 1UL, "first_winter", RunPhase.Life);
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
