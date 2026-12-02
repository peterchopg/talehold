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
        public void InsideWallsAndBuildingsFromMapData()
        {
            var layout = MapScenery.Analyze(Map, _data.Balance.PlaceholderArt);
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
            Assert.IsFalse(layout.Props.Any(p => p.Kind == "fence" && layout.Path.Contains(p.Tile)), "길 위에는 울타리를 세우지 않는다");
        }

        [Test]
        public void PathsConnectGatePlazaAndWorkplaces()
        {
            var layout = MapScenery.Analyze(Map, _data.Balance.PlaceholderArt);
            Assert.IsTrue(layout.Path.Contains(SimTile.From(Map.Spawn)));
            foreach (var kv in Map.Workplaces.Where(kv => kv.Key != "farm" && kv.Key != "training_ground" ||
                Map.OutdoorFacilityPlots.ContainsKey(kv.Key)))
                Assert.IsTrue(layout.Path.Contains(SimTile.From(kv.Value[0])), kv.Key);
            Assert.IsTrue(Map.GatePassage.Any(g => layout.Path.Contains(SimTile.From(g))), "성문에서 시작");

            var route = MapScenery.Route(new SimTile(0, 0), new SimTile(3, 2), t => t.X >= 0 && t.Y >= 0 && t.X < 5 && t.Y < 5);
            Assert.AreEqual(6, route.Count, "4방향 최단 거리 5칸 + 시작");
            for (int i = 1; i < route.Count; i++)
                Assert.AreEqual(1, Mathf.Abs(route[i].X - route[i - 1].X) + Mathf.Abs(route[i].Y - route[i - 1].Y));
            Assert.IsEmpty(MapScenery.Route(new SimTile(0, 0), new SimTile(9, 9), t => t.X >= 0 && t.Y >= 0 && t.X < 3 && t.Y < 10), "길이 없으면 빈 목록");
        }

        [Test]
        public void NoiseIsDeterministicAndBounded()
        {
            for (int y = 0; y < 20; y++)
                for (int x = 0; x < 20; x++)
                {
                    float n = MapScenery.Noise(x, y);
                    Assert.AreEqual(n, MapScenery.Noise(x, y));
                    Assert.That(n, Is.InRange(0f, 1f));
                }
            Assert.AreNotEqual(MapScenery.Noise(1, 2), MapScenery.Noise(2, 1));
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
        public void MapIconsUseDrawnPictures()
        {
            var art = _data.Balance.PlaceholderArt;
            foreach (var spec in art.ActivityIcons.Values.Concat(art.InteractionEmotes.Values))
            {
                var id = PlaceholderArt.IconId(spec);
                Assert.IsNotNull(id, "그림 아이콘 ID가 있다: " + spec);
                CollectionAssert.Contains(Talehold.View.Ui.UiIcons.Known, id, spec);
                Assert.IsNotNull(Talehold.View.Ui.UiIcons.Get(id), id);
            }
            Assert.AreEqual(("♥", PlaceholderArt.Hex("D95C7A")), PlaceholderArt.Icon("♥|D95C7A|feed_relation").Value, "세 칸이어도 글자·색은 같다");
            Assert.AreEqual("feed_relation", PlaceholderArt.IconId("♥|D95C7A|feed_relation"));
            Assert.IsNull(PlaceholderArt.IconId("♥|D95C7A"), "그림 ID가 없으면 글자로");
            Assert.IsNull(PlaceholderArt.IconId(null));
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

        [Test]
        public void HudIconsAreDrawnForEveryKnownId()
        {
            foreach (var id in Talehold.View.Ui.UiIcons.Known)
            {
                var sprite = Talehold.View.Ui.UiIcons.Get(id);
                Assert.IsNotNull(sprite, "그림 아이콘 " + id);
                Assert.AreSame(sprite, Talehold.View.Ui.UiIcons.Get(id), "다시 쓴다");
                var px = sprite.texture.GetPixels32();
                Assert.Greater(px.Count(p => p.a > 200), px.Length / 25, "흰 그림이 비어 있지 않다 " + id); // 가장 가는 i도 넘는 기준
            }
            foreach (Talehold.View.Ui.FeedCategory c in System.Enum.GetValues(typeof(Talehold.View.Ui.FeedCategory)))
                CollectionAssert.Contains(Talehold.View.Ui.UiIcons.Known, Talehold.View.Ui.UiIcons.Feed(c), "소식 종류마다 아이콘");
            Assert.IsNull(Talehold.View.Ui.UiIcons.Get("no_such_icon"), "모르는 ID는 글자로 대신한다");
            Assert.IsNull(Talehold.View.Ui.UiIcons.Get(null));
        }

        [Test]
        public void PortraitExpressionsCoverEveryEmotion()
        {
            var art = _data.Balance.PlaceholderArt;
            foreach (var emotion in EmotionIds.All)
            {
                Assert.IsTrue(art.Expressions.ContainsKey(emotion), "표정 " + emotion);
                var e = art.Expressions[emotion];
                Assert.That(e.Mouth, Is.InRange(-1f, 1f));
                Assert.That(e.Open, Is.InRange(0f, 1f));
                Assert.That(e.Brow, Is.InRange(-1f, 1f));
                Assert.That(e.Eyes, Is.InRange(0.3f, 1.5f));
            }
            foreach (var key in art.Expressions.Keys) CollectionAssert.Contains(EmotionIds.All, key, "감정 ID");
            Assert.Greater(art.Expressions[EmotionIds.Joy].Mouth, art.Expressions[EmotionIds.Sorrow].Mouth, "기쁨은 웃고 슬픔은 처진다");
            Assert.AreSame(art.Expressions[EmotionIds.Calm], Talehold.View.Portraits.PlaceholderPortrait.Expression(art, "unknown"), "없는 감정은 평온");

            var calm = Talehold.View.Portraits.PlaceholderPortrait.Get(art, "garon", "human", "smith", EmotionIds.Calm);
            Assert.IsNotNull(calm);
            Assert.AreSame(calm, Talehold.View.Portraits.PlaceholderPortrait.Get(art, "garon", "human", "smith", EmotionIds.Calm), "같은 얼굴은 다시 쓴다");
            Assert.AreNotSame(calm, Talehold.View.Portraits.PlaceholderPortrait.Get(art, "garon", "human", "smith", EmotionIds.Anger), "감정마다 다른 얼굴");
        }

        [Test]
        public void RaceLooksDistinguishRacesInPortraitsAndMap()
        {
            var art = _data.Balance.PlaceholderArt;
            foreach (var race in _data.Races) Assert.IsTrue(art.Races.ContainsKey(race.Id), "종족 얼굴 " + race.Id);
            Assert.IsTrue(art.Races.Values.Any(l => l.EarPoint > 0f), "뾰족 귀 종족이 있다");
            Assert.IsTrue(art.Races.Values.Any(l => l.Beard), "수염 종족이 있다");
            Assert.IsTrue(art.Races.Values.Any(l => l.Tusks), "엄니 종족이 있다");

            var fallback = Talehold.View.Portraits.PlaceholderPortrait.Look(art, "unknown");
            Assert.AreEqual(0f, fallback.EarPoint);
            Assert.IsFalse(fallback.Beard || fallback.Tusks, "없는 종족은 기본 얼굴");

            // 같은 원형·직무·감정이어도 종족마다 얼굴 픽셀이 다르다
            var pixels = _data.Races.Select(r => Talehold.View.Portraits.PlaceholderPortrait.Get(art, "garon", r.Id, "smith", EmotionIds.Calm).texture.GetPixels32()).ToList();
            for (int i = 0; i < pixels.Count; i++)
                for (int j = i + 1; j < pixels.Count; j++)
                    Assert.IsFalse(pixels[i].SequenceEqual(pixels[j]), _data.Races[i].Id + " / " + _data.Races[j].Id);

            foreach (var sprite in new[] { PlaceholderArt.Ears, PlaceholderArt.Beard, PlaceholderArt.Tusks })
                Assert.IsTrue(sprite.texture.GetPixels32().Any(px => px.a > 0), "맵 종족 부위가 비어 있지 않다");
        }

    }
}
