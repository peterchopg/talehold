using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.View.Feed;
using Talehold.View.Ui;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>시작 안내: 부관 쪽지와 식량 쪽지 (07 7.13 부관 쪽지, 7.3 식량이 줄어드는 이유).</summary>
    public class GuideModelTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld(bool tutorial = false) =>
            NewRun.Create(_data, 18UL, "first_winter", RunPhase.Life, "demo", new RunOptions { Tutorial = tutorial });

        static NotificationFeed FeedOf(World w)
        {
            var feed = new NotificationFeed(_data.Balance.Feed);
            foreach (var e in w.Log.Permanent.Concat(w.Log.Volatile).OrderBy(e => e.Id.Value)) feed.Add(FeedFact.From(e, _data));
            return feed;
        }

        [Test]
        public void GuideNoteIsTheLatestSpeakerLineWithoutTheNamePrefix()
        {
            var w = NewWorld(tutorial: true);
            for (int i = 0; i < 26 * 60; i++) w.Tick(); // 1일 07시 환영, 10시 [왜?], 2일 09시 알림함
            var guides = w.Log.Permanent.Concat(w.Log.Volatile)
                .Where(e => e.Type == LogType.Storylet && _data.Storylets.Find(s => s.Id == e.SubType)?.SpeakerKey != null)
                .OrderBy(e => e.Id.Value).ToList();
            Assert.GreaterOrEqual(guides.Count, 2, "가이드 사건이 둘 이상 나왔다");

            var note = GuideModel.Latest(FeedOf(w).Items, _data);
            Assert.IsNotNull(note);
            Assert.AreEqual(guides.Last().Id.Value, note.FactId, "가장 최근 가이드");
            Assert.AreEqual(_data.Strings.Get("speaker.adjutant"), note.Speaker);
            Assert.AreEqual(_data.Strings.Get(guides.Last().TextKey, guides.Last().TextArgs), note.Text, "화자 이름은 따로, 문구는 그대로");
        }

        [Test]
        public void NoGuideNoteWithoutTutorial()
        {
            var w = NewWorld();
            for (int i = 0; i < 12 * 60; i++) w.Tick();
            Assert.IsNull(GuideModel.Latest(FeedOf(w).Items, _data));
        }

        [Test]
        public void FoodWhyNamesTheMissingProducerJob()
        {
            var w = NewWorld();
            foreach (var c in w.Characters.Present().Where(c => c.JobId == "farmer").ToList()) c.JobId = null;
            string why = GuideModel.FoodWhy(w, _data, -5);
            StringAssert.Contains("농부", why);
            Assert.AreEqual(_data.Strings.Get("hud.food.why.none", "농부"), why);
            Assert.IsNull(GuideModel.FoodWhy(w, _data, 0), "줄지 않으면 쪽지가 없다");
            Assert.IsNull(GuideModel.FoodWhy(w, _data, 3));
        }

        [Test]
        public void FoodWhyCountsProducersWhenThereAreSome()
        {
            var w = NewWorld();
            var c = w.Characters.Present().OrderBy(x => x.Id.Value).First();
            c.JobId = "farmer";
            int farmers = w.Characters.Present().Count(x => x.JobId == "farmer");
            string why = GuideModel.FoodWhy(w, _data, -5);
            Assert.AreEqual(_data.Strings.Get("hud.food.why.short", "농부", farmers.ToString(), w.Characters.Present().Count().ToString()), why);
        }
    }
}
