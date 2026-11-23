using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.View.Ui;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>게임 화면 HUD 모델 (07 7.3 구현 규칙 W6 UI 2차).</summary>
    public class HudModelTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [Test]
        public void DailyChangeResetsAtNewDay()
        {
            var d = new DailyChange();
            Assert.AreEqual(0, d.Update(1, 100));
            Assert.AreEqual(-12, d.Update(1, 88));
            Assert.AreEqual(5, d.Update(1, 105));
            Assert.AreEqual(0, d.Update(2, 90), "날이 바뀌면 그때 값이 기준");
            Assert.AreEqual(10, d.Update(2, 100));
            Assert.AreEqual("+10", DailyChange.Format(10));
            Assert.AreEqual("−3", DailyChange.Format(-3));
        }

        [Test]
        public void BandsAndMoodLabels()
        {
            var hud = _data.Balance.Hud;
            Assert.AreEqual(4, hud.MoodBands.Count, "JSON 목록이 기본값에 덧붙지 않는다");
            Assert.AreEqual(0, Bands.Of(hud.MoodBands, -50f));
            Assert.AreEqual(2, Bands.Of(hud.MoodBands, 0f));
            Assert.AreEqual(4, Bands.Of(hud.MoodBands, 50f));
            for (int i = 0; i <= hud.MoodBands.Count; i++) Assert.IsTrue(_data.Strings.Has("hud.mood." + i));
            Assert.AreEqual(0, Bands.Of(hud.HeartAffinity, 5f));
            Assert.AreEqual(4, Bands.Of(hud.HeartAffinity, 90f));
        }

        [Test]
        public void FeedCategoriesHaveGlyphs()
        {
            Assert.AreEqual(FeedCategory.Relation, FeedCategories.Of(LogType.Interaction));
            Assert.AreEqual(FeedCategory.Event, FeedCategories.Of(LogType.Storylet));
            Assert.AreEqual(FeedCategory.Battle, FeedCategories.Of(LogType.Death));
            Assert.AreEqual(FeedCategory.Hero, FeedCategories.Of(LogType.Hero));
            Assert.AreEqual(FeedCategory.State, FeedCategories.Of(LogType.Threshold));
            foreach (FeedCategory c in System.Enum.GetValues(typeof(FeedCategory)))
                Assert.IsTrue(_data.Strings.Has(FeedCategories.GlyphKey(c)), c.ToString());
        }

        [Test]
        public void PlaceNamesForEveryMapPlace()
        {
            var keys = Validator.RequiredStringKeys(_data).ToList();
            foreach (var map in _data.Maps)
            {
                foreach (var w in map.Workplaces.Keys) CollectionAssert.Contains(keys, "place." + w);
                foreach (var z in map.Zones) CollectionAssert.Contains(keys, "place." + z.Id);
            }
            Assert.AreEqual("성", _data.Strings.Get("place.keep"), "가운데 성 (16.3)");
        }

        [Test]
        public void ResidentCardReadsCharacterState()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            for (int i = 0; i < 600; i++) w.Tick();
            var c = w.Characters.All.OrderBy(x => x.Id.Value).First();
            c.Traits.Add("overcomer");
            var card = ResidentCard.Build(w, _data, c.Id);
            Assert.AreEqual(c.Name, card.Name);
            StringAssert.Contains(_data.Races.Find(r => r.Id == c.RaceId).Name, card.Subtitle);
            StringAssert.Contains(_data.Strings.Get("gender." + c.GenderId), card.Subtitle);
            Assert.AreEqual(c.Traits.Count, card.Traits.Count);
            var earned = card.Traits.Last();
            Assert.IsTrue(earned.Earned, "런 중 생긴 특성은 금 테두리");
            Assert.AreEqual(_data.Balance.Hud.TraitTagColors["fear"], earned.ColorHex, "태그 색은 데이터");
            Assert.AreEqual(4, card.Needs.Count);
            Assert.LessOrEqual(card.Relations.Count, _data.Balance.Hud.CardRelations);
            Assert.IsTrue(card.Relations.All(r => r.Hearts >= 0 && r.Hearts <= 4));
            Assert.AreEqual(_data.Strings.Get("hud.card.fame.0"), card.Fame);
            Assert.IsNotNull(card.Action);
            Assert.IsNull(ResidentCard.Build(w, _data, new CharacterId(9999)));
        }
    }
}
