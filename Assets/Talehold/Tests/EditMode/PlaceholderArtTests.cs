using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.Map;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.Tests
{
    /// <summary>그림 에셋 전의 도형 아트: 맵 해석 (09 9.8 구현 규칙 W6 프로그래머 아트).</summary>
    public class PlaceholderArtTests
    {
        static GameData _data;
        static MapDef Map => _data.Map("first_winter");

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [Test]
        public void InsideWallsAndBuildingsFromMapData()
        {
            var layout = PlaceholderArt.Analyze(Map, _data.Balance.PlaceholderArt);
            Assert.IsTrue(layout.Inside.Contains(SimTile.From(Map.Workplaces["keep"][0])));
            Assert.IsTrue(layout.Inside.Contains(SimTile.From(Map.Spawn)), "광장은 성 안");
            foreach (var g in Map.GatePassage) Assert.IsFalse(layout.Inside.Contains(SimTile.From(g)), "성문 통로는 막고 나눈다");
            foreach (var a in Map.Approaches.Values.Select(v => v.Last()))
            {
                var t = SimTile.From(a);
                if (Map.Grid.IsWalkable(t)) Assert.IsFalse(layout.Inside.Contains(t), "접근로 끝은 성 밖");
            }
            Assert.Greater(layout.Walls.Count, 40, "성벽 고리");
            Assert.IsFalse(layout.Walls.Any(t => Map.Grid.IsWalkable(t)));

            var places = layout.Buildings.Where(b => b.place != null).Select(b => b.place).ToList();
            foreach (var p in new[] { "smithy", "tavern", "canteen", "infirmary", "quarters" })
                CollectionAssert.Contains(places, p, "막힌 칸 덩어리 → 가장 가까운 작업장");
            Assert.IsTrue(layout.Buildings.All(b => b.tiles.All(t => !Map.Grid.IsWalkable(t))));
            Assert.IsNotEmpty(layout.Field, "농장 밭");
            Assert.IsFalse(layout.Field.Overlaps(layout.Path), "길은 밭이 아니다");
        }

        [Test]
        public void PathsConnectGatePlazaAndWorkplaces()
        {
            var layout = PlaceholderArt.Analyze(Map, _data.Balance.PlaceholderArt);
            Assert.IsTrue(layout.Path.Contains(SimTile.From(Map.Spawn)));
            foreach (var kv in Map.Workplaces)
                Assert.IsTrue(layout.Path.Contains(SimTile.From(kv.Value[0])), kv.Key);
            Assert.IsTrue(Map.GatePassage.Any(g => layout.Path.Contains(SimTile.From(g))), "성문에서 시작");

            var route = PlaceholderArt.Route(new SimTile(0, 0), new SimTile(3, 2), t => t.X >= 0 && t.Y >= 0 && t.X < 5 && t.Y < 5);
            Assert.AreEqual(6, route.Count, "4방향 최단 거리 5칸 + 시작");
            for (int i = 1; i < route.Count; i++)
                Assert.AreEqual(1, Mathf.Abs(route[i].X - route[i - 1].X) + Mathf.Abs(route[i].Y - route[i - 1].Y));
            Assert.IsEmpty(PlaceholderArt.Route(new SimTile(0, 0), new SimTile(9, 9), t => t.X >= 0 && t.Y >= 0 && t.X < 3 && t.Y < 10), "길이 없으면 빈 목록");
        }

        [Test]
        public void NoiseIsDeterministicAndBounded()
        {
            for (int y = 0; y < 20; y++)
                for (int x = 0; x < 20; x++)
                {
                    float n = PlaceholderArt.Noise(x, y);
                    Assert.AreEqual(n, PlaceholderArt.Noise(x, y));
                    Assert.That(n, Is.InRange(0f, 1f));
                }
            Assert.AreNotEqual(PlaceholderArt.Noise(1, 2), PlaceholderArt.Noise(2, 1));
        }

        [Test]
        public void ColorsAreData()
        {
            var art = _data.Balance.PlaceholderArt;
            foreach (var race in _data.Races) Assert.IsTrue(art.Skin.ContainsKey(race.Id), "피부색 " + race.Id);
            foreach (var job in _data.Jobs) Assert.IsTrue(art.Jobs.ContainsKey(job.Id), "직무 색 " + job.Id);
            Assert.IsTrue(ColorUtility.TryParseHtmlString("#" + art.Grass, out _));
        }

        [Test]
        public void DailyLifeIconsAreValidData()
        {
            var art = _data.Balance.PlaceholderArt;
            var activities = System.Enum.GetNames(typeof(Talehold.Sim.Characters.Activity));
            foreach (var kv in art.ActivityIcons)
            {
                CollectionAssert.Contains(activities, kv.Key, "활동 이름");
                Assert.IsTrue(PlaceholderArt.Icon(kv.Value).HasValue, kv.Value);
            }
            foreach (var kv in art.InteractionEmotes)
            {
                Assert.IsNotNull(_data.Interaction(kv.Key), "상호작용 ID " + kv.Key);
                Assert.IsTrue(PlaceholderArt.Icon(kv.Value).HasValue, kv.Value);
            }
            foreach (var x in _data.Interactions) Assert.IsTrue(art.InteractionEmotes.ContainsKey(x.Id), "모든 상호작용에 감정 아이콘 " + x.Id);
            Assert.AreEqual(("♥", PlaceholderArt.Hex("D95C7A")), PlaceholderArt.Icon("♥|D95C7A").Value);
            Assert.IsFalse(PlaceholderArt.Icon("bad").HasValue);
            Assert.Greater(art.Hair.Count, 3, "JSON 목록이 기본값에 덧붙지 않는다");
            Assert.AreEqual(PlaceholderArt.HairColor(art, "garon"), PlaceholderArt.HairColor(art, "garon"), "같은 원형은 같은 머리색");
            Assert.Greater(art.CameraStartZoom, 0f);
        }
    }
}
