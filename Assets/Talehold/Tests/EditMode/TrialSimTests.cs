using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Run;
using Talehold.View.BattleProto.Trial;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>방법 A "시험의 장" 샌드박스: 직업 배정, 결정론, 날씨·재앙·특성 판정, 정산.</summary>
    public class TrialSimTests
    {
        static GameData _data;
        static TrialConfig _cfg;

        [OneTimeSetUp]
        public void Load()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
            string path = Path.Combine(Application.streamingAssetsPath, "Proto", "trial.json");
            _cfg = File.Exists(path) ? JsonData.LoadFile<TrialConfig>(path) : TrialConfig.CreateDefault();
        }

        static TrialState NewState(ulong seed = 51UL) => TrialState.FromWorld(NewRun.Create(_data, seed, "first_winter", RunPhase.Life), _cfg);

        [Test]
        public void ConfigFileHasTwelveClassesAndNoDuplicates()
        {
            Assert.AreEqual(12, _cfg.Classes.Count);
            Assert.AreEqual(_cfg.Classes.Count, _cfg.Classes.Select(c => c.Id).Distinct().Count());
            Assert.AreEqual(4, _cfg.Weathers.Count);
            Assert.GreaterOrEqual(_cfg.Events.Count, 4);
        }

        [Test]
        public void ResidentsGetClassesFromTheirGrowth()
        {
            var s = NewState();
            Assert.IsNotEmpty(s.Members);
            foreach (var m in s.Members)
            {
                Assert.IsNotNull(_cfg.Class(m.ClassId), m.Name);
                Assert.GreaterOrEqual(m.Level, 1);
            }
            Assert.Greater(s.Members.Select(m => m.ClassId).Distinct().Count(), s.Members.Count / 2, "같은 직업이 몰리지 않는다");
            Assert.IsTrue(s.Members.Any(m => m.Squad >= 0), "자동 편성");
        }

        [Test]
        public void SameSeedSameBattle()
        {
            string Run()
            {
                var s = NewState(77UL);
                var sim = s.CreateBattle();
                while (!sim.Over) sim.Step();
                return sim.Winner + ":" + sim.Time.ToString("0.00") + ":" + sim.Judgments.Count + ":" + string.Join(",", sim.Units.Select(u => u.Hp.ToString("0.0")));
            }
            Assert.AreEqual(Run(), Run());
        }

        [Test]
        public void BattleEndsWithinTimeLimit()
        {
            var sim = NewState().CreateBattle();
            int guard = 0;
            while (!sim.Over && guard++ < 100000) sim.Step();
            Assert.IsTrue(sim.Over);
            Assert.LessOrEqual(sim.Time, _cfg.TimeLimit + _cfg.StepSeconds * 2);
            Assert.IsNotNull(sim.EndReason);
        }

        [Test]
        public void EveryEventLeavesAJudgmentCard()
        {
            foreach (var ev in _cfg.Events)
            {
                var sim = NewState().CreateBattle();
                for (int i = 0; i < 60; i++) sim.Step();
                int before = sim.Judgments.Count;
                sim.RollEvent(ev.Id);
                Assert.Greater(sim.Judgments.Count, before, ev.Id);
            }
        }

        [Test]
        public void LightningRodIsStruckFarMoreOften()
        {
            int rodHits = 0, otherHits = 0;
            for (ulong seed = 1; seed <= 80; seed++)
            {
                var s = NewState(seed);
                foreach (var m in s.Members) m.Traits.Remove("rod");
                var rodMember = s.Members.First(m => m.Squad >= 0);
                rodMember.Traits.Add("rod");
                var sim = s.CreateBattle();
                var rod = sim.Units.First(u => u.Side == 0 && u.Name == rodMember.Name);
                sim.RollEvent("lightning");
                foreach (var j in sim.Judgments.Where(j => j.Title.StartsWith("낙뢰")))
                    if (j.Title.EndsWith(rod.Name)) rodHits++; else otherHits++;
            }
            float units = NewState(1).CreateBattle().Units.Count;
            Assert.Greater(rodHits / 80f, 1.5f * (rodHits + otherHits) / 80f / units, "피뢰침 체질이 평균보다 훨씬 자주 맞는다");
        }

        [Test]
        public void SettlementGivesXpAndGold()
        {
            var s = NewState();
            int gold = s.Gold;
            var sim = s.CreateBattle();
            while (!sim.Over) sim.Step();
            var r = s.Settle(sim);
            Assert.IsNotEmpty(r.Lines);
            Assert.AreEqual(gold + r.Gold, s.Gold);
            Assert.IsTrue(r.Lines.All(l => l.Xp >= 0));
            Assert.AreEqual(r.Win ? 2 : 1, s.TrialLevel);
        }
    }
}
