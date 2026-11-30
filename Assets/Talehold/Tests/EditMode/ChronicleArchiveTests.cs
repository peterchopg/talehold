using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Front;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>연대기 책: 이야기들·삽화·보관소·내보내기 (07 7.10 구현 규칙).</summary>
    public class ChronicleArchiveTests
    {
        static GameData _data;
        string _dir;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [SetUp] public void Dir() => _dir = Path.Combine(Path.GetTempPath(), "talehold-chronicle-" + System.Guid.NewGuid().ToString("N"));
        [TearDown] public void Clean() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

        static World Run()
        {
            var m = new RunSetupModel(_data, "first_winter", 4242, false);
            m.SetLordName("세린");
            return m.Build(RunPhase.Life);
        }

        static void Fact(World w, int a, int b, int minute, string arc = null, int step = 0)
        {
            var ids = w.Characters.All.Select(c => c.Id).ToArray();
            var e = w.Log.Record(w.Clock.Tick + minute, LogType.Interaction, "Story" + minute, 3, new[] { ids[a], ids[b] },
                textKey: "log.backstory.rivals", textArgs: new[] { "가" + minute, "나" });
            if (arc != null) { e.ArcId = arc; e.ArcStep = step; }
        }

        [Test]
        public void Stories_PairsWithThreeFactsAndArcsByStep()
        {
            var w = Run();
            Fact(w, 0, 1, 1); Fact(w, 1, 0, 2); Fact(w, 0, 1, 3); // 0·1 쌍: 3개 → 한 장
            Fact(w, 2, 3, 4); Fact(w, 2, 3, 5);                   // 2·3 쌍: 2개 → 장 없음
            Fact(w, 4, 5, 9, "grudge", 2); Fact(w, 4, 5, 8, "grudge", 1); // 줄기: 단계 순
            var stories = ChronicleBook.Stories(w, _data);
            Assert.AreEqual(2, stories.Count, "줄기 하나 + 쌍 하나");
            var arc = stories[0];
            StringAssert.StartsWith("가8", arc.Lines[0].Text, "줄기는 단계 순");
            var pair = stories[1];
            string a = w.Characters.All[0].Name, b = w.Characters.All[1].Name;
            Assert.AreEqual(_data.Strings.Get("chronicle.story.title", _data.Strings.Get("chronicle.story.cast2", a, b)), pair.Title);
            Assert.AreEqual(3, pair.Lines.Count);
            CollectionAssert.AreEquivalent(new[] { w.Characters.All[0].Id, w.Characters.All[1].Id }, pair.Cast, "삽화 = 배역");
            var toc = ChronicleBook.Build(w, _data)[1];
            Assert.AreEqual(pair.Title, toc.Lines[1].Text, "차례에 이야기들이 먼저");
        }

        [Test]
        public void Stories_FoldRepeatedLines()
        {
            var w = Run();
            var ids = w.Characters.All.Select(c => c.Id).ToArray();
            for (int i = 0; i < 3; i++)
                w.Log.Record(w.Clock.Tick + i, LogType.Interaction, "Same", 3, new[] { ids[0], ids[1] }, textKey: "log.backstory.rivals", textArgs: new[] { "가", "나" });
            var story = ChronicleBook.Stories(w, _data).Single();
            Assert.AreEqual(1, story.Lines.Count, "연달아 같은 문장은 한 줄");
            Assert.AreEqual(_data.Strings.Get("chronicle.story.repeat", _data.Strings.Get("log.backstory.rivals", "가", "나"), "3"), story.Lines[0].Text);
        }

        [Test]
        public void Highlights_OnePerArcAndFinalBonus()
        {
            var w = Run();
            Fact(w, 0, 1, 1, "grudge", 1); Fact(w, 0, 1, 2, "grudge", 2);
            var picked = ChapterModel.Highlights(w, _data, 0, long.MaxValue);
            Assert.AreEqual(1, picked.Count(p => w.Log.Get(p.Fact).ArcId == "grudge"), "같은 줄기에서 하나만");
        }

        [Test]
        public void Archive_SavesLoadsAndExports()
        {
            var w = Run();
            Fact(w, 0, 1, 1); Fact(w, 1, 0, 2); Fact(w, 0, 1, 3);
            var book = ChronicleArchive.From(w, _data, "20261201-120000");
            Assert.AreEqual(ChronicleBook.Build(w, _data).Count, book.pages.Count);
            Assert.IsTrue(book.pages.Any(p => p.cast.Count == 2 && p.cast.All(f => !string.IsNullOrEmpty(f.archetype))), "삽화 초상화는 원형으로 남는다");
            StringAssert.StartsWith("20261201-120000-세린스트롱홀드", book.id);

            ChronicleArchive.Save(book, _dir);
            File.WriteAllText(Path.Combine(_dir, "broken.json"), "{ not json");
            var loaded = ChronicleArchive.LoadAll(_dir);
            Assert.AreEqual(1, loaded.Count, "깨진 파일은 건너뛴다");
            Assert.AreEqual(ChronicleArchive.Text(book), ChronicleArchive.Text(loaded[0]), "다시 읽어도 같은 책");

            string txt = File.ReadAllText(ChronicleArchive.ExportText(book, _dir));
            StringAssert.Contains("# 세린 스트롱홀드 연대기", txt);
        }
    }
}
