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

        // ---------- 카드의 이유 한 줄 (07 7.3, 12.10 첫 문장) ----------

        [Test]
        public void HudCard_Why_ShowsFirstSentenceOnly()
        {
            var main = new Talehold.View.Info.WhyResult { Kind = Talehold.View.Info.WhyKind.Main, Main = "배가 고파서 밥을 먹는다.", Also = "식사 시간이기도 하다." };
            main.Text = main.Main + " " + main.Also;
            Assert.AreEqual("배가 고파서 밥을 먹는다.", ResidentCard.WhyLine(main), "덧붙임은 넣지 않는다");
            var torn = new Talehold.View.Info.WhyResult { Kind = Talehold.View.Info.WhyKind.Main, Main = "밥을 먹는다.", Also = "쉬고 싶은 마음도 없지 않다." };
            Assert.AreEqual("밥을 먹는다.", ResidentCard.WhyLine(torn), "망설임도 넣지 않는다");
            var listen = new Talehold.View.Info.WhyResult { Kind = Talehold.View.Info.WhyKind.Situation, Main = "브론의 말을 듣고 있다." };
            listen.Text = listen.Main;
            Assert.AreEqual("브론의 말을 듣고 있다.", ResidentCard.WhyLine(listen), "상황 문장도 한 줄");
        }

        [Test]
        public void HudCard_Why_HiddenWhenNoSentence()
        {
            Assert.IsNull(ResidentCard.WhyLine(null));
            Assert.IsNull(ResidentCard.WhyLine(new Talehold.View.Info.WhyResult { Kind = Talehold.View.Info.WhyKind.None }), "하는 일 없음");
            Assert.IsNull(ResidentCard.WhyLine(new Talehold.View.Info.WhyResult { Kind = Talehold.View.Info.WhyKind.Battle }), "전투 결정 (11 Q92)");

            // 빈사: 쓰러져 결정하지 않는다 (04 단계 9b)
            var w = NewRun.Create(_data, 7UL, "first_winter", RunPhase.Life);
            var c = w.Characters.All.OrderBy(x => x.Id.Value).First();
            Talehold.Sim.Combat.Aftermath.Injure(w, _data, c, Talehold.Sim.Characters.InjuryLevel.Dying);
            Assert.IsNull(new ResidentCard.WhyCache().Get(w, _data, c), "빈사는 줄을 비운다");
        }

        [Test]
        public void HudCard_Why_RebuildsOnlyWhenKeyChanges()
        {
            var cache = new ResidentCard.WhyCache();
            var id = new CharacterId(3);
            ResidentCard.WhyKey Key(CharacterId who, long trace = 100, string act = "L3_Eat", long start = 90, bool moving = false, long bound = -1,
                Talehold.Sim.AI.OutsideWork outside = Talehold.Sim.AI.OutsideWork.None, bool dying = false) =>
                new ResidentCard.WhyKey(who, trace, act, start, moving, bound, outside, dying);
            Assert.IsTrue(cache.NeedsBuild(Key(id)), "처음은 만든다");
            Assert.IsFalse(cache.NeedsBuild(Key(id)), "같은 열쇠면 만들지 않는다");
            Assert.IsFalse(cache.NeedsBuild(Key(id, act: new string("L3_Eat".ToCharArray()))), "행동 ID는 값으로 견준다");
            Assert.IsTrue(cache.NeedsBuild(Key(new CharacterId(4))), "다른 주민");
            Assert.IsTrue(cache.NeedsBuild(Key(id)), "다시 그 주민");
            Assert.IsTrue(cache.NeedsBuild(Key(id, trace: 101)), "결정 기록 시각");
            Assert.IsTrue(cache.NeedsBuild(Key(id, trace: 101, moving: true)), "가는 중");
            Assert.IsTrue(cache.NeedsBuild(Key(id, trace: 101, moving: true, bound: 150)), "상호작용에 묶임");
            Assert.IsTrue(cache.NeedsBuild(Key(id, trace: 101, moving: true, bound: 150, outside: Talehold.Sim.AI.OutsideWork.OutdoorTask)), "결정 밖의 일");
            Assert.IsTrue(cache.NeedsBuild(Key(id, trace: 101, moving: true, bound: 150, outside: Talehold.Sim.AI.OutsideWork.OutdoorTask, act: "S4_SceneToast", start: 120)), "새 행동(장면)");

            // 실제 세계: 같은 상태면 0.2초마다 불러도 한 번만 만들고 같은 문자열 객체를 준다
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            for (int i = 0; i < 600; i++) w.Tick();
            var c = w.Characters.All.OrderBy(x => x.Id.Value).First(x => x.Action != null);
            var live = new ResidentCard.WhyCache();
            string first = live.Get(w, _data, c);
            Assert.AreSame(first, live.Get(w, _data, c));
            Assert.AreEqual(1, live.Builds);

            // 새 판(같은 시드라 열쇠가 같다)이나 불러온 세계로 바뀌면 다시 만든다
            var again = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            for (int i = 0; i < 600; i++) again.Tick();
            live.Get(again, _data, again.Characters.Get(c.Id));
            Assert.AreEqual(2, live.Builds, "세계가 바뀌면 열쇠가 같아도 다시 만든다");
        }
    }
}
