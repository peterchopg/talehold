using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Run;
using Talehold.View.BattleProto.Trial;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>방법 A 전술 층: 분대 전략과 상성, 선전포고·대화, 돌발 사건 룰렛.</summary>
    public class TrialTacticsTests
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
            _cfg = (File.Exists(path) ? JsonData.LoadFile<TrialConfig>(path) : TrialConfig.CreateDefault()).EnsureDefaults();
        }

        static TrialSim NewBattle(ulong seed = 51UL)
        {
            var s = TrialState.FromWorld(NewRun.Create(_data, seed, "first_winter", RunPhase.Life), _cfg);
            s.AutoAssign();
            return s.CreateBattle();
        }

        [Test]
        public void StrategiesFormACounterCycle()
        {
            var sim = NewBattle();
            Assert.AreEqual(1, sim.Matchup("shield", "assault"));
            Assert.AreEqual(1, sim.Matchup("assault", "volley"));
            Assert.AreEqual(1, sim.Matchup("volley", "flank"));
            Assert.AreEqual(1, sim.Matchup("flank", "shield"));
            Assert.AreEqual(-1, sim.Matchup("assault", "shield"));
            Assert.AreEqual(0, sim.Matchup("hold", "assault"));
        }

        [Test]
        public void EverySquadFacesAnOpponentAndEnemiesPickStrategies()
        {
            var sim = NewBattle();
            Assert.IsTrue(sim.Squads.All(q => q.Opponent >= 0));
            Assert.IsTrue(sim.Squads.Where(q => q.Side == 1).All(q => _cfg.Strategy(q.Strategy) != null));
            Assert.IsTrue(sim.AllySquads.All(q => q.Strategy == null), "아군은 플레이어가 고른다");
        }

        [Test]
        public void CommitWritesDeclarationDialogueAndStrategyCards()
        {
            var sim = NewBattle();
            foreach (var q in sim.AllySquads) sim.SetStrategy(q, "assault");
            sim.Commit();
            Assert.IsTrue(sim.AllySquads.All(q => q.Strategy == "assault"));
            Assert.GreaterOrEqual(sim.Prelude.Count, 5);
            Assert.AreEqual(-1, sim.Prelude[0].Side);
            Assert.AreEqual(-1, sim.Prelude[sim.Prelude.Count - 1].Side);
            Assert.IsTrue(sim.Prelude.Any(d => d.Side == 1), "적의 선전포고");
            Assert.IsTrue(sim.Prelude.Any(d => d.Side == 0), "아군의 대답");
            Assert.IsTrue(sim.Prelude.All(d => !string.IsNullOrEmpty(d.Text)));
            Assert.AreEqual(sim.AllySquads.Count(), sim.Judgments.Count(j => j.Kind == "strategy"));
        }

        [Test]
        public void IncidentCanStillPauseTheBattle()
        {
            bool old = _cfg.IncidentPausesBattle;
            _cfg.IncidentPausesBattle = true;
            try
            {
                var sim = NewBattle();
                sim.AutoResolveIncidents = false;
                sim.Commit();
                for (int i = 0; i < 40; i++) sim.Step();
                Assert.IsNotNull(sim.PendingIncident ?? sim.StartIncident("arrows"));
                float t = sim.Time;
                for (int i = 0; i < 10; i++) sim.Step();
                Assert.AreEqual(t, sim.Time, "옛 방식: 판정 전에는 전투가 멈춘다");
            }
            finally { _cfg.IncidentPausesBattle = old; }
        }

        [Test]
        public void IncidentWaitsOnTheSideWhileTheBattleGoesOn()
        {
            Assert.IsFalse(_cfg.IncidentPausesBattle);
            int Outcome(int wait)
            {
                var s = NewBattle();
                s.AutoResolveIncidents = false;
                s.Commit();
                for (int i = 0; i < 3; i++) s.Step();
                var started = s.PendingIncident ?? s.StartIncident("arrows");
                float t0 = s.Time;
                for (int i = 0; i < wait && !s.Over; i++) s.Step();
                if (wait > 0 && !s.Over) Assert.Greater(s.Time, t0, "판정을 기다리는 동안에도 전투는 계속된다");
                Assert.AreSame(started, s.PendingIncident, "기다리는 동안 새 사건이 겹치지 않는다");
                return s.Spin();
            }
            Assert.AreEqual(Outcome(0), Outcome(15), "굴림은 사건이 날 때 정해져 누르는 때와 무관하다");

            var sim = NewBattle();
            sim.AutoResolveIncidents = false;
            sim.Commit();
            for (int i = 0; i < 40; i++) sim.Step();
            var inc = sim.PendingIncident ?? sim.StartIncident("arrows");
            Assert.IsNotNull(inc);
            float t = sim.Time;
            int k = sim.Spin();
            Assert.GreaterOrEqual(k, 0);
            Assert.IsTrue(inc.Spot > 0f && inc.Spot < 1f);
            sim.ApplyIncident();
            Assert.IsTrue(sim.PendingIncident == null);
            Assert.IsNotNull(inc.Summary);
            sim.Step();
            Assert.Greater(sim.Time, t);
            Assert.IsTrue(sim.Judgments.Any(j => j.Title.StartsWith("돌발 사건")));
        }

        [Test]
        public void OnlyTrainedResidentsLeaveSkillCastsForCutIns()
        {
            var sim = NewBattle();
            sim.Commit();
            for (int i = 0; i < 4000 && !sim.Over && sim.SkillCasts.Count < 3; i++) sim.Step();
            Assert.Greater(sim.SkillCasts.Count, 0, "주민이 능력을 쓰면 컷인 기록이 남는다");
            foreach (var c in sim.SkillCasts)
            {
                Assert.AreEqual(0, c.Unit.Side);
                Assert.AreNotEqual(0, c.Unit.ResidentId, "의용병은 컷인 대상이 아니다");
                Assert.IsFalse(c.Unit.Summoned);
                Assert.AreEqual(c.Unit.Class.Ability, c.Ability);
            }
            foreach (var k in _cfg.Classes.Where(k => k.AbilityCooldown > 0f))
                Assert.AreNotEqual(k.Ability, _cfg.SkillName(k.Ability, null), $"{k.Id}: 기술 이름이 있어야 한다");
        }

        [Test]
        public void ShieldWallMakesArrowRainEasierToBlock()
        {
            var shield = NewBattle(7UL);
            foreach (var q in shield.AllySquads) shield.SetStrategy(q, "shield");
            shield.Commit();
            var a = shield.StartIncident("arrows");
            var assault = NewBattle(7UL);
            foreach (var q in assault.AllySquads) assault.SetStrategy(q, "assault");
            assault.Commit();
            var b = assault.StartIncident("arrows");
            float Good(TrialIncident i) => i.Slots.Where(s => s.Outcome.BadScale <= 0f).Sum(s => s.Weight) / i.Total;
            Assert.Greater(Good(a), Good(b));
            Assert.IsTrue(a.Reasons.Any(r => r.label.Contains("방진")));
        }

        [Test]
        public void AutomaticBattlesGetIncidentsWithinTheCap()
        {
            int total = 0;
            for (ulong seed = 1; seed <= 8; seed++)
            {
                var sim = NewBattle(seed);
                int guard = 0;
                while (!sim.Over && guard++ < 100000) sim.Step();
                Assert.IsTrue(sim.Over);
                Assert.LessOrEqual(sim.IncidentHistory.Count, _cfg.IncidentMax);
                Assert.IsTrue(sim.IncidentHistory.All(i => i.Result >= 0 && i.Summary != null));
                total += sim.IncidentHistory.Count;
            }
            Assert.Greater(total, 0);
        }
    }
}
