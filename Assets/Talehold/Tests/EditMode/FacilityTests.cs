using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Fortress;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>요새 시설 (16.4·16.5, 16.14 단계 3): facilities.json, 맵 합치기, 검증기.</summary>
    public class FacilityTests
    {
        static GameData _data;
        static IReadOnlyList<FacilityDef> Facilities => _data.FacilitiesOf("first_winter");

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static MapDef FreshMap()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            return result.Data.Map("first_winter");
        }

        [Test]
        public void BuiltFacilitiesStartAtLevelOneOthersAreEmptyPlots()
        {
            var map = _data.Map("first_winter");
            foreach (var f in Facilities)
            {
                var lv1 = f.Level(1);
                var built = map.Buildings.FirstOrDefault(b => b.Place == f.Id);
                if (f.Start == FacilityStarts.Built)
                {
                    if (lv1.Building != null) CollectionAssert.AreEqual(lv1.Building.Rect, built.Rect, $"{f.Id}: Lv1 건물로 시작");
                    var rule = _data.Decor.FirstOrDefault(r => r.Place == f.Id); // 자동 꾸밈(15.3)은 레벨 가구 뒤에 붙는다
                    int decor = rule == null || lv1.Building == null ? 0 : DecorPlanner.Plan(built, map.Furniture.Where(p => p.Place == f.Id).Take(lv1.Furniture.Count).ToList(), _data.Furniture, rule).Count;
                    Assert.AreEqual(lv1.Furniture.Count + decor, map.Furniture.Count(p => p.Place == f.Id), $"{f.Id}: Lv1 가구 + 꾸밈");
                }
                else Assert.IsNull(built, $"{f.Id}: 지어야 하는 시설은 시작에 없다(23.4)");
            }
            Assert.AreEqual(0, map.Furniture.Count(p => p.Type == "anvil"), "대장간은 지어야 한다 (23.4)");
        }

        [Test]
        public void ComposingAtHigherLevelRestampsGridAndSeats()
        {
            var map = FreshMap();
            var facilities = _data.FacilitiesOf("first_winter");
            MapComposer.Compose(map, facilities, f => f.Id == "smithy" ? 3 : f.StartLevel);
            var smithy = map.Buildings.First(b => b.Place == "smithy");
            CollectionAssert.AreEqual(facilities.First(f => f.Id == "smithy").Level(3).Building.Rect, smithy.Rect);
            Assert.AreEqual(3, map.Furniture.Count(p => p.Type == "anvil"), "Lv3 모루 3");
            Assert.IsFalse(map.Grid.IsWalkable(new Tile(52, 14)), "Lv3에서 넓어진 동쪽 벽은 막힘");
            Assert.IsTrue(map.Grid.IsWalkable(new Tile(52, 11)), "Lv3 문");
            Assert.AreEqual(3, new SeatMap(map, _data.Furniture).All.Count(s => s.Serves("smithy", "Working")));

            MapComposer.Compose(map, facilities, f => f.StartLevel);
            Assert.IsTrue(map.Grid.IsWalkable(new Tile(52, 14)), "다시 Lv1로 합치면 지형으로 돌아간다(BaseGrid)");
            Assert.AreEqual(0, map.Furniture.Count(p => p.Type == "anvil"), "시작 레벨로 합치면 대장간이 없다 (23.4)");
        }

        [Test]
        public void ValidatorCatchesBadFacilities()
        {
            var map = FreshMap();
            var good = _data.FacilitiesOf("first_winter").First(f => f.Id == "smithy");
            var bad = new List<FacilityDef>
            {
                new FacilityDef { Id = "a", Zone = "craft", Kind = "core", Growth = "command", Plot = new[] { 10, 10, 4, 4 },
                    Levels = { new FacilityLevelDef { Building = new BuildingDef { Rect = new[] { 9, 10, 4, 4 }, Doors = { new[] { 11, 13 } } }, Jobs = { ["wizard"] = 1 }, Requires = { "nope:2" } } } },
                new FacilityDef { Id = "b", Zone = "moon", Kind = "core", Growth = "command", Plot = new[] { 12, 12, 4, 4 },
                    Levels = { new FacilityLevelDef { Building = new BuildingDef { Rect = new[] { 12, 12, 4, 4 }, Doors = { new[] { 14, 15 } } } },
                               new FacilityLevelDef { Building = new BuildingDef { Rect = new[] { 12, 12, 3, 3 }, Doors = { new[] { 13, 14 } } } } } },
                new FacilityDef { Id = "c", Zone = "military", Kind = "optional", Growth = "command", Plot = new[] { 31, 7, 3, 3 }, Levels = { new FacilityLevelDef() } },
            };
            var data = new GameData { Balance = new BalanceDef(), Furniture = _data.Furniture, Jobs = _data.Jobs };
            data.Maps.Add(map);
            data.Facilities["first_winter"] = bad;
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors.Where(e => e.ToString().Contains("facilities.json")));
            StringAssert.Contains("'a': core 시설은 맵 workplaces", all);
            StringAssert.Contains("Lv1: 건물이 부지 밖", all);
            StringAssert.Contains("직무 'wizard'", all);
            StringAssert.Contains("requires 'nope:2'", all);
            StringAssert.Contains("'a' 부지와 겹칩니다", all);
            StringAssert.Contains("zone 'moon'", all);
            StringAssert.Contains("이전 레벨 건물을 덮지 않습니다", all);
            StringAssert.Contains("전투 지점 (32,8)", all);
            Assert.IsNotNull(good);
        }
    }
}
