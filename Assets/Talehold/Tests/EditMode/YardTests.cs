using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>야외 장소 마당 (09 9.0.6 야외 장소, 2026-11-25): 땅 종류·울타리·입구·소품 모델.</summary>
    public class YardTests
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
        public void TrainingGroundIsSand_MarketIsCobble_FarmStaysSoil()
        {
            var layout = MapScenery.Analyze(Map, _data.Balance.PlaceholderArt);
            var tg = Tile.From(Map.Workplaces["training_ground"][0]);
            var market = Tile.From(Map.Workplaces["market"][0]);
            Assert.AreEqual("sand", layout.Yards[tg]);
            Assert.AreEqual("cobble", layout.Yards[market]);
            Assert.IsFalse(layout.Yards.Keys.Any(t => layout.Field.Contains(t)), "밭 칸은 마당이 아니다");
            Assert.AreEqual(System.Array.IndexOf(Main3DPlan.GroundNames, "sand"), Main3DPlan.GroundOf(tg, layout, Map.Grid.Width, Map.Grid.Height));
            Assert.AreEqual(Main3DPlan.Soil, Main3DPlan.GroundOf(layout.Field.Where(f => !layout.Path.Contains(f)).OrderBy(f => f.Y).ThenBy(f => f.X).First(), layout, Map.Grid.Width, Map.Grid.Height), "밭은 그대로 밭흙");
        }

        [Test]
        public void TrainingGroundFence_SkipsPathEntrances()
        {
            var layout = MapScenery.Analyze(Map, _data.Balance.PlaceholderArt);
            var sand = layout.Yards.Where(kv => kv.Value == "sand").Select(kv => kv.Key).ToList();
            var fences = layout.Props.Where(p => p.Kind == "fence" && sand.Contains(p.Tile)).ToList();
            Assert.Greater(fences.Count, 10, "훈련장 둘레 울타리");
            Assert.IsFalse(fences.Any(f => layout.Path.Contains(f.Tile)), "길 칸에는 울타리를 두지 않는다(입구)");
            var market = layout.Yards.Where(kv => kv.Value == "cobble").Select(kv => kv.Key).ToList();
            Assert.IsFalse(layout.Props.Any(p => p.Kind == "fence" && market.Contains(p.Tile) && !layout.Field.Contains(p.Tile)), "시장은 울타리 없음");
            Assert.IsFalse(layout.Props.Any(p => p.Kind == MapScenery.TreeKind && layout.Yards.ContainsKey(p.Tile)), "마당에는 나무가 없다");
            Assert.IsTrue(layout.Props.Any(p => p.Kind == "archery_target" && sand.Contains(p.Tile)), "과녁은 훈련장 마당 안");
        }

        [Test]
        public void EmptyAndMovingFarmAndYardHaveNoGroundOrFencesUntilCompleted()
        {
            var map = Map.CloneForRun();
            var facilities = _data.FacilitiesOf(map.Id);
            var balance = _data.Balance.PlaceholderArt;
            var original = MapScenery.Analyze(map, balance);

            int Built(FacilityDef facility) => facility.Id == "farm" || facility.Id == "training_ground" ? 1 : facility.StartLevel;
            MapComposer.Compose(map, facilities, f => f.StartLevel);
            var empty = MapScenery.Analyze(map, balance);
            Assert.IsEmpty(empty.Field);
            Assert.IsFalse(empty.Yards.ContainsValue("sand"));
            Assert.IsFalse(empty.Props.Any(p => p.Kind == "fence"));

            MapComposer.Compose(map, facilities, Built, relocating: f => f.Id == "farm" || f.Id == "training_ground");
            var moving = MapScenery.Analyze(map, balance);
            Assert.IsEmpty(moving.Field);
            Assert.IsFalse(moving.Yards.ContainsValue("sand"));

            var shift = new Tile(0, 2);
            MapComposer.Compose(map, facilities, Built, f => f.Id == "farm" || f.Id == "training_ground" ? shift : default);
            var moved = MapScenery.Analyze(map, balance);
            Assert.IsNotEmpty(moved.Field.Except(original.Field));
            Assert.IsNotEmpty(original.Field.Except(moved.Field));
            Assert.IsNotEmpty(moved.Yards.Where(p => p.Value == "sand" && !original.Yards.ContainsKey(p.Key)));
            Assert.IsFalse(moved.Props.Any(p => p.Kind == "fence" && !moved.Field.Contains(p.Tile) && !moved.Yards.ContainsKey(p.Tile)));
        }

        [Test]
        public void NearProps_OnlyOutdoorPlaces_AndAllHave3DModels()
        {
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            var near = _data.Balance.PlaceholderArt.Props.Near;
            foreach (var place in near.Keys)
                Assert.IsFalse(_data.Facilities.Values.SelectMany(l => l).Any(f => f.Id == place && f.Levels.Any(lv => lv.Building != null && lv.Building.Valid)),
                    place + ": 건물 안 작업장 곁 소품은 실내 꾸밈(15.3)과 겹친다");
            foreach (var kind in near.Values.SelectMany(v => v).Distinct())
                Assert.IsNotNull(cfg.PropOf(kind), "3D 소품 표에 없는 종류: " + kind);
        }
    }
}
