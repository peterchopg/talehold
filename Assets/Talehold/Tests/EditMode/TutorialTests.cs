using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.View.Feed;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>부관 튜토리얼 가이드 사건 (07 7.13 구현 규칙, 14.5).</summary>
    public class TutorialTests
    {
        static GameData _data;
        static string DataDir => Path.Combine(Application.streamingAssetsPath, "Data");

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(DataDir);
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld(bool tutorial) =>
            NewRun.Create(_data, 91UL, "first_winter", RunPhase.Life, null, new RunOptions { Tutorial = tutorial });

        static IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile);
        static List<LogEntry> Guides(World w) => Facts(w).Where(e => e.Type == LogType.Storylet && e.SubType.StartsWith("guide_")).OrderBy(e => e.Id.Value).ToList();

        static void RunUntil(World w, int day, int hour)
        {
            long target = (long)(day - 1) * SimClock.MinutesPerDay + hour * SimClock.MinutesPerHour;
            while (w.Clock.Tick < target) w.Tick();
        }

        [Test]
        public void GuideStoryletsAreTutorialAdjutantLinesWithText()
        {
            var guides = _data.Storylets.Where(s => s.Tutorial).ToList();
            Assert.GreaterOrEqual(guides.Count, 7, "1~7일 가이드 순서 + 첫 웨이브 + 관계 설명");
            foreach (var s in guides)
            {
                Assert.AreEqual("adjutant", s.Speaker, s.Id);
                Assert.AreEqual("adjutant." + s.Id, s.TextKey);
                Assert.IsTrue(_data.Strings.Has(s.TextKey), s.TextKey);
                Assert.AreEqual(2, s.Log.Importance, "중요도 2: 스토리텔러·밀도에 들어가지 않는다");
                Assert.IsEmpty(s.ParsedEffects, "가이드는 상태를 바꾸지 않는다");
                Assert.IsNull(s.Decision);
            }
            Assert.AreEqual("부관", _data.Strings.Get("speaker.adjutant"));
            Assert.AreEqual("story.hero_birth", _data.Storylets.First(s => s.Id == "hero_birth").TextKey, "화자가 없으면 story.*");
        }

        [Test]
        public void OffByDefaultInSim()
        {
            var w = NewRun.Create(_data, 91UL, "first_winter", RunPhase.Life);
            Assert.IsFalse(w.Options.Tutorial);
            RunUntil(w, 2, 12);
            Assert.IsEmpty(Guides(w), "헤드리스·골든 시드에는 나오지 않는다");
        }

        [Test]
        public void ScheduledGuidesFireInOrderWhenOn()
        {
            var w = NewWorld(true);
            RunUntil(w, 1, 8);
            var first = Guides(w);
            Assert.AreEqual(2, first.Count, "환영, 그리고 07:00 첫 짓기 안내 (22.7)");
            Assert.AreEqual("guide_welcome", first[0].SubType);
            Assert.AreEqual("guide_first_build", first[1].SubType);
            Assert.AreEqual((long)_data.Balance.StartHour * SimClock.MinutesPerHour + 1, first[0].Tick, "시작 직후 첫 틱 (1일 06:01)");
            Assert.AreEqual("adjutant.guide_welcome", first[0].TextKey);

            RunUntil(w, 2, 10);
            // 관계 안내(guide_relation)는 첫 모욕 사실에 따라 뜨므로 시각이 정해져 있지 않다. 시간표 안내만 순서를 본다.
            CollectionAssert.AreEqual(new[] { "guide_welcome", "guide_first_build", "guide_why", "guide_inbox" }, Guides(w).Select(e => e.SubType).Where(id => id != "guide_relation").ToArray());
        }

        [Test]
        public void FeedPrefixesSpeakerName()
        {
            var w = NewWorld(true);
            RunUntil(w, 1, 8);
            var fact = FeedFact.From(Guides(w)[0], _data);
            StringAssert.StartsWith("부관: ", fact.Text);
            StringAssert.Contains("스트롱홀드", fact.Text);
        }

        [Test]
        public void FirstInsultExplainsRelationsOnce()
        {
            var w = NewWorld(true);
            RunUntil(w, 1, 8);
            var actor = w.Characters.All.OrderBy(c => c.Id.Value).First();
            w.Log.Record(w.Clock.Tick, LogType.Interaction, "insult", 3, new[] { actor.Id });
            w.Tick();
            var relation = Guides(w).Where(e => e.SubType == "guide_relation").ToList();
            Assert.AreEqual(1, relation.Count);
            StringAssert.Contains(actor.Name, _data.Strings.Get(relation[0].TextKey, relation[0].TextArgs));
            w.Log.Record(w.Clock.Tick, LogType.Interaction, "insult", 3, new[] { actor.Id });
            w.Tick();
            Assert.AreEqual(1, Guides(w).Count(e => e.SubType == "guide_relation"), "once");
        }

        [Test]
        public void ValidatorRequiresSpeakerStrings()
        {
            var data = DataLoader.LoadAll(DataDir).Data;
            data.Storylets.Add(new StoryletDef
            {
                Id = "guide_missing", Speaker = "herald", Tutorial = true,
                Trigger = new StoryletTriggerDef { Type = StoryletTriggers.Scheduled, Day = 3, Hour = 9 },
                Log = new StoryletLogDef { Importance = 2 },
            });
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            var text = string.Join("\n", errors.Select(e => e.ToString()));
            StringAssert.Contains("herald.guide_missing", text);
            StringAssert.Contains("speaker.herald", text);
        }
    }
}
