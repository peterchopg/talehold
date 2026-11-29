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
        public void IncidentPausesUntilTheWheelIsSpun()
        {
            var sim = NewBattle();
            sim.AutoResolveIncidents = false;
            sim.Commit();
            for (int i = 0; i < 40; i++) sim.Step();
            var inc = sim.PendingIncident ?? sim.StartIncident("arrows");
            Assert.IsNotNull(inc);
            float t = sim.Time;
            for (int i = 0; i < 10; i++) sim.Step();
            Assert.AreEqual(t, sim.Time, "룰렛을 돌리기 전에는 전투가 멈춘다");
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
