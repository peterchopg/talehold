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
    /// <summary>장 카드와 캠페인 띠 (22.8 구현 규칙, 22.12 단계 7).</summary>
    public class ChapterCardTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static (World w, CampaignDef c) Run()
        {
            var c = _data.Campaign("first_winter");
            return (NewRun.Create(_data, 7UL, c.Map, RunPhase.Life, c.Id), c);
        }

        [Test]
        public void Highlights_PickTopScoresOncePerChainInOrder()
        {
            var (w, c) = Run();
            var ids = w.Characters.All.Select(x => x.Id).ToArray();
            long t = w.Clock.Tick;
            var root = w.Log.Record(t + 10, LogType.Interaction, "Root", 3, new[] { ids[0] });
            var child = w.Log.Record(t + 20, LogType.Interaction, "Child", 4, new[] { ids[0], ids[1] },
                new[] { new CauseCandidate(root.Id, CauseKind.Condition, 1f) });
            var hero = w.Log.Record(t + 30, LogType.Interaction, "Hero", 3, new[] { ids[2] }, flags: LogFlags.Heroic);
            var plain = w.Log.Record(t + 40, LogType.Interaction, "Plain", 2, new[] { ids[3] });
            w.Log.Record(t + 50, LogType.Interaction, "NoOne", 5, new CharacterId[0]);

            var (from, to) = ChapterModel.Range(w, c, 0);
            var picked = ChapterModel.Highlights(w, _data, from, to);
            var facts = picked.Select(p => p.Fact).ToList();
            Assert.LessOrEqual(picked.Count, _data.Balance.Front.Highlight.Count);
            Assert.Contains(child.Id, facts, "사슬이 깊고 중요한 사실");
            Assert.Contains(hero.Id, facts, "의외 플래그(+3)");
            Assert.IsFalse(facts.Contains(root.Id), "같은 인과 사슬에서는 하나만");
            Assert.IsTrue(picked.All(p => p.Face.HasValue), "주민이 걸린 사실만");
            Assert.AreEqual(picked.Count, picked.Select(p => w.Log.Get(p.Fact).SubType).Distinct().Count(), "같은 종류는 한 번만");
            CollectionAssert.IsOrdered(picked.Select(p => w.Log.Get(p.Fact).Tick).ToList(), "일어난 순서로 보여 준다");
            Assert.Greater(ChapterModel.Score(w, w.Log.Get(hero.Id), _data.Balance.Front.Highlight),
                ChapterModel.Score(w, w.Log.Get(root.Id), _data.Balance.Front.Highlight), "같은 중요도면 의외 플래그가 높다");
            _ = plain;
        }

        [Test]
        public void Card_AfterFirstWave_ShowsSecondChapterAndNextQuestion()
        {
            var (w, c) = Run();
            var ids = w.Characters.All.Select(x => x.Id).ToArray();
            w.Log.Record(w.Clock.Tick + 5, LogType.Interaction, "Before", 3, new[] { ids[0] }, textKey: "log.backstory.rivals", textArgs: new[] { "가", "나" });
            w.Waves[0].Fought = true;

            Assert.AreEqual(1, Chapters.Index(w, c));
            var card = ChapterModel.For(w, _data, c, 1);
            Assert.AreEqual("2장 · 첫 상처", card.Title);
            Assert.AreEqual(1, card.Past.Count, "지난 장(1장) 동안의 사실");
            StringAssert.Contains(_data.Strings.Get("chapter.first_winter.c2.ahead"), card.Next);
            StringAssert.StartsWith(w.Waves[1].Def.Day + "일", card.Next, "다음 웨이브 날짜");
        }

        [Test]
        public void ChapterEndsWhenTheReportIsAcknowledged_SoItsBattleBelongsToIt()
        {
            var (w, c) = Run();
            var plan = w.Waves[0];
            plan.Fought = true;
            var defended = w.Log.Record(plan.Tick + 30, LogType.Battle, "WaveDefended", 4, new[] { w.Characters.All[0].Id });
            var back = w.Log.Record(plan.Tick + 90, LogType.Phase, nameof(RunPhase.Life), 1, null);
            var after = w.Log.Record(plan.Tick + 200, LogType.Interaction, "After", 3, new[] { w.Characters.All[1].Id });

            Assert.AreEqual(back.Tick, ChapterModel.Range(w, c, 0).To, "1장은 보고서를 확인해 생활로 돌아온 순간까지");
            Assert.AreEqual(back.Tick, ChapterModel.Range(w, c, 1).From);
            var card = ChapterModel.For(w, _data, c, 1);
            Assert.IsTrue(card.Past.Any(h => h.Fact == defended.Id), "장을 끝내는 전투는 그 장의 하이라이트 후보");
            Assert.IsFalse(card.Past.Any(h => h.Fact == after.Id), "다음 장의 일은 들지 않는다");
        }

        [Test]
        public void Strip_MarksChaptersWavesAndToday()
        {
            var (w, c) = Run();
            w.Waves[0].Fought = true;
            w.Log.Record(w.Clock.Tick, LogType.Battle, "WaveDefended", 4, new[] { w.Characters.All[0].Id });
            var strip = ChapterModel.StripOf(w, _data, c);
            Assert.AreEqual(c.Days, strip.Days);
            Assert.AreEqual(c.Chapters.Count, strip.Chapters.Count);
            Assert.AreEqual(1, strip.Chapters[0].FromDay);
            Assert.AreEqual(c.Waves[0].Day, strip.Chapters[0].ToDay, "1장은 웨이브 1의 날까지");
            Assert.AreEqual(c.Days, strip.Chapters.Last().ToDay);
            Assert.AreEqual(ChapterModel.WaveMark.Defended, strip.Waves[0].Mark);
            Assert.IsTrue(strip.Waves.Skip(1).All(x => x.Mark == ChapterModel.WaveMark.Ahead), "앞의 웨이브는 ?");
            Assert.AreEqual(1, strip.Current);
        }

        [Test]
        public void EveryChapter_HasAheadQuestion()
        {
            foreach (var c in _data.Campaigns)
                foreach (var ch in c.Chapters)
                    Assert.IsTrue(_data.Strings.Has(c.ChapterKey(ch) + ".ahead"), c.ChapterKey(ch));
        }
            [Test]
        public void Highlight_FaceIsTheSentenceSubject()
        {
            var (w, c) = Run();
            var a = w.Characters.All[0]; var b = w.Characters.All[1];
            var e = w.Log.Record(w.Clock.Tick + 5, Talehold.Sim.Log.LogType.Interaction, "Brood", 3, new[] { a.Id, b.Id },
                textKey: "log.backstory.rivals", textArgs: new[] { b.Name, a.Name }); // 주어는 두 번째 주민
            Assert.AreEqual(b.Id, ChapterModel.Subject(w, w.Log.Get(e.Id)));
        }
    }
}
