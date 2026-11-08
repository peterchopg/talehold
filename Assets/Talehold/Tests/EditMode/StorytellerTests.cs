using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Events;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class StorytellerTests
    {
        static GameData _data;
        static StorytellerBalance B => _data.Balance.Storyteller;
        const long Day = SimClock.MinutesPerDay;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld() => NewRun.Create(_data, 101UL, "first_winter", RunPhase.Life);
        static LogEntry Record(World w, string sub, int importance) => w.Log.Record(w.Clock.Tick, LogType.Outcome, sub, importance, null);

        [Test]
        public void TensionRisesWithWaveAndBigFactsAndDecaysDaily()
        {
            var w = NewWorld();
            var t = w.Storyteller;
            Record(w, "WaveDefended", 4);
            Assert.AreEqual(B.WaveEnd, t.Tension, 1e-4, "웨이브 종료 +40 (중요도 4라도 +15를 겹치지 않는다)");
            Assert.AreEqual(w.Clock.Tick, t.LastWaveEnd);
            Record(w, "Death", 4);
            Assert.AreEqual(B.WaveEnd + B.BigFact, t.Tension, 1e-4, "중요도 4+ +15");
            for (int i = 0; i < 10; i++) Record(w, "Death", 4);
            Assert.AreEqual(100f, t.Tension, "100으로 자른다");
            float before = t.Tension;
            while (w.Clock.MinuteOfDay != 0) w.Tick();
            Assert.AreEqual(before - B.DailyDecay, t.Tension, 1e-4, "매일 00:00 −8");
        }

        [Test]
        public void ChanceMultiplierForTensionAndQuiet()
        {
            var w = NewWorld();
            var t = w.Storyteller;
            long now = w.Clock.Tick;
            Assert.AreEqual(1f, t.ChanceMultiplier(now, B));
            Assert.AreEqual(B.QuietMultiplier, t.ChanceMultiplier(now + (long)(B.QuietDays * Day), B), "3일 조용하면 ×2");
            for (int i = 0; i < 5; i++) Record(w, "Death", 4);
            Assert.Greater(t.Tension, B.CalmAbove);
            Assert.AreEqual(B.TenseMultiplier, t.ChanceMultiplier(w.Clock.Tick, B), 1e-5, "T > 60 → ×0.3");
            Record(w, "Something", 3);
            Assert.AreEqual(w.Clock.Tick, t.LastMeaningful);
        }

        [Test]
        public void BigStoryletsWaitAfterWave()
        {
            var w = NewWorld();
            var big = new StoryletDef { Id = "big", Log = new StoryletLogDef { Importance = 4 } };
            var small = new StoryletDef { Id = "small", Log = new StoryletLogDef { Importance = 3 } };
            Record(w, "WaveFallen", 4);
            long now = w.Clock.Tick;
            Assert.IsFalse(w.Storyteller.Allows(big, now + Day, B), "웨이브 뒤 2일 동안 중요도 4+ 제외");
            Assert.IsTrue(w.Storyteller.Allows(small, now + Day, B));
            Assert.IsTrue(w.Storyteller.Allows(big, now + (long)(B.AfterWaveDays * Day), B));
        }

        [Test]
        public void WeightsForDecisionsAndWaveEve()
        {
            var w = NewWorld();
            var t = w.Storyteller;
            var feast = _data.Storylets.First(s => s.Id == "feast_proposal");
            Assert.AreEqual(B.DecisionLateMultiplier, t.WeightMultiplier(feast, w, B), "결정이 없었으면 ×2");
            t.LastDecision = w.Clock.Tick;
            Assert.AreEqual(B.DecisionSoonMultiplier, t.WeightMultiplier(feast, w, B), 1e-5, "2일 미만 ×0.3");
            t.LastDecision = w.Clock.Tick - 3 * Day;
            Assert.AreEqual(1f, t.WeightMultiplier(feast, w, B), "2~4일 사이는 그대로");

            var personal = new StoryletDef { Id = "p", Category = "personal" };
            w.Run.NextWaveTick = Waves(w.Clock.Day + 1, 10);
            Assert.AreEqual(B.EveMultiplier, t.WeightMultiplier(personal, w, B), "웨이브 전날 personal ×2");
            w.Run.NextWaveTick = Waves(w.Clock.Day + 3, 10);
            Assert.AreEqual(1f, t.WeightMultiplier(personal, w, B));
        }

        static long Waves(int day, int hour) => Talehold.Sim.Combat.Waves.TickOf(day, hour);

        [Test]
        public void RunUpdatesStorytellerFromFacts()
        {
            var w = NewWorld();
            for (int i = 0; i < 10 * SimClock.MinutesPerHour; i++) w.Tick();
            var arrival = w.Log.Permanent.First(e => e.SubType == "lord_arrival");
            Assert.GreaterOrEqual(w.Storyteller.LastMeaningful, arrival.Tick, "중요도 3 사건이 마지막 의미 있는 사실");
            StringAssert.Contains("teller ", StateHasher.Dump(w));
        }
    }
}
