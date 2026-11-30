using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.View.Front;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>지난 이야기 카드 (22.9 구현 규칙, 22.12 단계 8).</summary>
    public class ResumeModelTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World Run(string lord = "세린")
        {
            var m = new RunSetupModel(_data, "first_winter", 4242, false);
            m.SetLordName(lord);
            var w = m.Build(RunPhase.Life);
            for (int i = 0; i < 5 * SimClock.MinutesPerDay; i++) w.Tick(); // 6일 아침쯤
            return w;
        }

        [Test]
        public void Title_HasFortressChapterAndDay()
        {
            var w = Run();
            var card = ResumeModel.For(w, _data);
            Assert.AreEqual($"세린 스트롱홀드 · 1장 부임 · {w.Clock.Day}일", card.Title);
            StringAssert.Contains(_data.Strings.Get("chapter.first_winter.c1.ahead"), card.Next);
        }

        [Test]
        public void Recent_OnlyLastDays()
        {
            var w = Run();
            var id = w.Characters.All[0].Id;
            long now = w.Clock.Tick;
            long old = now - (_data.Balance.Front.ResumeDays + 1) * SimClock.MinutesPerDay;
            var oldFact = w.Log.Record(old, LogType.Interaction, "OldBig", 5, new[] { id });
            var card = ResumeModel.For(w, _data);
            Assert.IsFalse(card.Recent.Any(h => h.Fact == oldFact.Id), "사흘보다 오래된 일은 들지 않는다");
            Assert.LessOrEqual(card.Recent.Count, _data.Balance.Front.Highlight.Count);
            Assert.IsTrue(card.Recent.All(h => w.Log.Get(h.Fact).Tick >= now - _data.Balance.Front.ResumeDays * SimClock.MinutesPerDay));
        }

        [Test]
        public void Worried_StressPlusTopConcernThenId()
        {
            var w = Run();
            var worried = ResumeModel.Worried(w, _data, 8);
            Assert.LessOrEqual(ResumeModel.For(w, _data).Worried.Count, _data.Balance.Front.ResumeWorried);
            var scores = worried.Select(x =>
            {
                var c = w.Characters.Get(x.Id);
                var info = Talehold.View.Info.ResidentInfo.Build(w, _data, x.Id);
                return c.Stress + info.Concerns.Max(k => k.value);
            }).ToList();
            CollectionAssert.AreEqual(scores.OrderByDescending(v => v).ToList(), scores, "스트레스 + 가장 큰 고민 순");
            foreach (var x in worried)
                StringAssert.StartsWith(w.Characters.Get(x.Id).Name + " · ", x.Line);
        }
    }
}
