using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Front;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>엔딩 판정 (02 2.7 구현 규칙).</summary>
    public class EndingJudgeTests
    {
        static GameData _data;
        static CampaignDef C => _data.Campaign("first_winter");

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World Run()
        {
            var w = NewRun.Create(_data, 4242, C.Map, RunPhase.Life, C.Id);
            w.Run.FinalBattleDone = true;
            return w;
        }

        static void Loyalty(World w, float v)
        {
            var fact = w.Log.Record(w.Clock.Tick, LogType.Interaction, "test", 1, new[] { w.Characters.All[0].Id });
            foreach (var c in w.Characters.All) c.LoyaltyTrack.Change(fact.Id, v - c.Loyalty, w.Clock.Tick);
        }

        static string Judge(World w) => EndingJudge.Judge(w, _data, C).Ending.Id;

        [Test]
        public void Steadfast_WhenMostSurviveAndTrust()
        {
            var w = Run();
            Loyalty(w, 70);
            Assert.AreEqual("steadfast", Judge(w));
        }

        [Test]
        public void Endured_IsTheDefault()
        {
            var w = Run();
            Loyalty(w, 50);
            Assert.AreEqual("endured", Judge(w));
            Assert.IsEmpty(EndingJudge.Judge(w, _data, C).Epilogues, "기본 엔딩 뒤에는 맞는 것이 없다");
        }

        [Test]
        public void Bloody_WhenFewSurvive_AndEarlierRulesWin()
        {
            var w = Run();
            Loyalty(w, 70);
            foreach (var c in w.Characters.All.Take(5)) c.Status = CharacterStatus.Dead; // 3/8 = 37.5%
            Assert.AreEqual("bloody", Judge(w));

            Loyalty(w, 10); // 남은 셋 모두 충성 30 미만 → 분열이 먼저
            var r = EndingJudge.Judge(w, _data, C);
            Assert.AreEqual("divided", r.Ending.Id);
            CollectionAssert.Contains(r.Epilogues.Select(e => e.Id).ToList(), "bloody", "맞는 나머지는 에필로그");
        }

        [Test]
        public void Legend_WhenALegendSurvives()
        {
            var w = Run();
            Loyalty(w, 50);
            var fact = w.Log.Record(w.Clock.Tick, LogType.Interaction, "test", 1, new[] { w.Characters.All[0].Id });
            w.Characters.All[0].FameTrack.Change(fact.Id, _data.Balance.Fame.Legend, w.Clock.Tick);
            Assert.AreEqual("legend", Judge(w));
            w.Characters.All[0].Status = CharacterStatus.Dead;
            Assert.AreNotEqual("legend", Judge(w), "전설이 죽으면 아니다");
        }

        [Test]
        public void Lordless_FromFactKindAfterDay()
        {
            var w = Run();
            Loyalty(w, 70);
            long day50 = 49L * SimClock.MinutesPerDay;
            w.Log.Record(day50, LogType.StateChange, "CollectiveRefusal", 3, new[] { w.Characters.All[0].Id });
            Assert.AreEqual("lordless", Judge(w), "45일 이후 집단 거부 사실");
        }

        [Test]
        public void Book_ShowsEndingNameTextAndEpilogue()
        {
            var w = Run();
            Loyalty(w, 70);
            w.Run.TransitionTo(w, RunPhase.WaveAlert);
            var pages = ChronicleBook.Build(w, _data);
            StringAssert.Contains("굳건한 요새", string.Join("\n", pages[0].Lines.Select(l => l.Text)));
            var last = pages.Last();
            Assert.IsTrue(last.Lines.Any(l => l.Text == _data.Strings.Get("ending.first_winter.steadfast.text")));
            Assert.IsTrue(last.Lines.Any(l => l.Text == _data.Strings.Get("ending.first_winter.endured.epilogue")), "기본 엔딩의 에필로그도 붙는다");
        }

        [Test]
        public void Validator_CatchesBadEndings()
        {
            var c = new CampaignDef { Id = "t" };
            c.Endings.Add(new EndingDef { Id = "a" });
            c.Endings.Add(new EndingDef { Id = "a", Any = { new EndingConditionDef { SurvivalBelow = 0.5f } } });
            var p = c.EndingProblems(k => true);
            Assert.IsTrue(p.Any(x => x.Contains("겹칩니다")));
            Assert.IsTrue(p.Any(x => x.Contains("기본 엔딩")));
            CollectionAssert.IsEmpty(C.EndingProblems(_data.Strings.Has));
        }
    }
}
