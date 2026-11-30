using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>장 (22.8, 22.12 단계 1): 끝난 웨이브 → 장, 장 데이터 검증.</summary>
    public class ChapterTests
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
        public void FirstWinter_ChapterTurnsWhenTheReportIsAcknowledged()
        {
            var c = _data.Campaign("first_winter");
            Assert.AreEqual(9, c.Chapters.Count, "웨이브마다 한 장, 9장");
            var w = NewRun.Create(_data, 7UL, c.Map, RunPhase.Life, c.Id);
            Assert.AreEqual(0, Chapters.Index(w, c), "시작은 1장");

            w.Waves[0].Fought = true; // 웨이브 1을 치르는 중
            Assert.AreEqual(0, Chapters.Index(c, w.Waves, RunPhase.Battle), "전투 중에는 아직 1장");
            Assert.AreEqual(0, Chapters.Index(c, w.Waves, RunPhase.BattleResult), "보고서 중에도 1장");
            Assert.AreEqual(1, Chapters.Index(c, w.Waves, RunPhase.Life), "보고서를 확인하면 2장");

            foreach (var p in w.Waves.Where(p => !p.Def.Final)) p.Fought = true;
            Assert.AreEqual(8, Chapters.Index(c, w.Waves, RunPhase.Life), "최종전 앞은 9장 (마지막 준비)");
            Assert.AreEqual("마지막 준비", _data.Strings.Get(c.ChapterKey(c.Chapters[8])));
        }

        [Test]
        public void Demo_HasTwoChapters_AndStaysInTheLast()
        {
            var c = _data.Campaign("demo");
            var w = NewRun.Create(_data, 23UL, c.Map, RunPhase.Life, c.Id);
            foreach (var p in w.Waves) p.Fought = true;
            Assert.AreEqual(1, Chapters.Index(c, w.Waves, RunPhase.Life), "웨이브 2 뒤에도 2장");
        }

        [Test]
        public void CampaignWithoutChapters_ShowsNone()
        {
            var c = new CampaignDef { Id = "x" };
            Assert.AreEqual(-1, Chapters.Index(c, new Talehold.Sim.Combat.WavePlan[0], RunPhase.Life));
        }

        [Test]
        public void Validator_CatchesBadChapters()
        {
            var c = new CampaignDef
            {
                Id = "t",
                Waves = { new WaveDef { Id = "a" }, new WaveDef { Id = "b" }, new WaveDef { Id = "f", Final = true } },
                Chapters = { new ChapterDef { Id = "c1", AfterWave = "a" }, new ChapterDef { Id = "c2", AfterWave = "b" }, new ChapterDef { Id = "c3", AfterWave = "a" },
                             new ChapterDef { Id = "c4", AfterWave = "zz" }, new ChapterDef { Id = "c5", AfterWave = "f" }, new ChapterDef { Id = "c2", AfterWave = null } },
            };
            var p = c.ChapterProblems(k => k != "chapter.t.c5");
            Assert.IsTrue(p.Any(x => x.Contains("첫 장")), "첫 장에 afterWave");
            Assert.IsTrue(p.Any(x => x.Contains("순서")), "되돌아간 웨이브");
            Assert.IsTrue(p.Any(x => x.Contains("'zz'")), "없는 웨이브");
            Assert.IsTrue(p.Any(x => x.Contains("최종전")), "최종전 뒤");
            Assert.IsTrue(p.Any(x => x.Contains("중복")), "ID 중복");
            Assert.IsTrue(p.Any(x => x.Contains("chapter.t.c5")), "문자열 없음");
            foreach (var real in _data.Campaigns) CollectionAssert.IsEmpty(real.ChapterProblems(_data.Strings.Has), real.Id);
        }
    }
}
