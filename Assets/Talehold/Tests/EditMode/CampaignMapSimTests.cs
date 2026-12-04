using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Run;
using Talehold.View.BattleProto.Trial;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>부대 지도전 샌드박스: 부대 편성, 접촉하면 교전, 교전 결과가 부대에 남는다, 결정론, 끝.</summary>
    public class CampaignMapSimTests
    {
        static GameData _data;
        static TrialConfig _cfg;
        static CampaignConfig _ccfg;

        [OneTimeSetUp]
        public void Load()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
            string trial = Path.Combine(Application.streamingAssetsPath, "Proto", "trial.json");
            _cfg = (File.Exists(trial) ? JsonData.LoadFile<TrialConfig>(trial) : TrialConfig.CreateDefault()).EnsureDefaults();
            string campaign = Path.Combine(Application.streamingAssetsPath, "Proto", "campaign.json");
            _ccfg = File.Exists(campaign) ? JsonData.LoadFile<CampaignConfig>(campaign) : new CampaignConfig();
        }

        static CampaignMapSim NewMap(ulong seed = 1UL, int level = 1)
        {
            var world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            var state = TrialState.FromWorld(world, _cfg);
            var sim = new CampaignMapSim(_cfg, _ccfg, world.Map.Def, seed, level);
            sim.AddAllies(state.Members);
            return sim;
        }

        static CampaignMapSim Run(CampaignMapSim sim)
        {
            int guard = 0;
            while (!sim.Over && guard++ < 400000) sim.Step();
            Assert.IsTrue(sim.Over, "지도전이 끝나지 않음");
            return sim;
        }

        [Test]
        public void AlliesFormSquadsLedByTheHighestLevelResidents()
        {
            var sim = NewMap();
            var allies = sim.Squads.Where(q => q.Side == 0).ToList();
            Assert.Greater(allies.Count, 0);
            Assert.AreEqual(4, sim.Sectors.Count);
            Assert.IsTrue(allies.All(q => q.Members.Count <= _ccfg.MembersPerSquad));
            int lowestLeader = allies.Min(q => q.Leader.Level);
            int highestMember = allies.SelectMany(q => q.Members.Skip(1)).Select(m => m.Level).DefaultIfEmpty(0).Max();
            Assert.GreaterOrEqual(lowestLeader, highestMember, "대장은 대원보다 레벨이 낮지 않다");
            Assert.IsTrue(allies.All(q => q.Name.EndsWith(" 부대") && q.Name.StartsWith(q.Leader.Name)));
        }

        [Test]
        public void ContactOpensAnEngagementThatRunsItsOwnSideBattle()
        {
            var sim = NewMap();
            sim.PlanEnemies();
            int guard = 0;
            while (!sim.Over && sim.Engagements.Count == 0 && guard++ < 20000) sim.Step();
            Assert.Greater(sim.Engagements.Count, 0, "적과 부딪히면 교전이 열린다");
            var e = sim.Engagements[0];
            Assert.IsNotNull(e.Sim);
            Assert.AreSame(e, e.Ally.Engagement);
            Assert.AreSame(e, e.Enemy.Engagement);
            Assert.AreEqual(e.Ally.Members.Count(m => !m.Out), e.Sim.Units.Count(u => u.Side == 0 && !u.Summoned));
            float t = e.Sim.Time;
            sim.Step();
            Assert.Greater(e.Sim.Time, t, "교전은 지도와 함께 진행된다");
        }

        [Test]
        public void EngagementResultsStayOnTheSquads()
        {
            var sim = NewMap();
            sim.PlanEnemies();
            Run(sim);
            var done = sim.Engagements.Where(e => e.Over).ToList();
            Assert.Greater(done.Count, 0);
            foreach (var e in done)
            {
                Assert.IsTrue(e.Winner == 0 || e.Winner == 1);
                Assert.IsNull(e.Ally.Engagement);
                Assert.IsNull(e.Enemy.Engagement);
                var loser = e.Winner == 0 ? e.Enemy : e.Ally;
                Assert.IsTrue(loser.Destroyed || loser.Routed || loser.Losses > 0);
            }
            Assert.IsTrue(sim.Squads.Where(q => q.Destroyed).All(q => q.Members.All(m => m.Out)));
        }

        [Test]
        public void SameSeedSameCampaign()
        {
            var a = NewMap(7UL); a.PlanEnemies(); Run(a);
            var b = NewMap(7UL); b.PlanEnemies(); Run(b);
            Assert.AreEqual(a.Time, b.Time);
            Assert.AreEqual(a.Winner, b.Winner);
            Assert.AreEqual(a.Engagements.Count, b.Engagements.Count);
            CollectionAssert.AreEqual(a.Log, b.Log);
        }

        [Test]
        public void EasyWavesAreMostlyDefended()
        {
            int wins = 0;
            for (ulong seed = 1; seed <= 6; seed++)
            {
                var sim = NewMap(seed, 1);
                sim.PlanEnemies();
                Run(sim);
                if (sim.Winner == 0) wins++;
                Assert.LessOrEqual(sim.Time, _ccfg.TimeLimit + 300f);
            }
            Assert.GreaterOrEqual(wins, 4, "적 강도 1은 대부분 막아야 한다");
        }

        [Test]
        public void SkirmishesNeverSpawnTheirOwnReinforcements()
        {
            var sim = NewMap(3UL, 2);
            sim.PlanEnemies();
            Run(sim);
            foreach (var e in sim.Engagements)
                Assert.IsTrue(e.Sim.Units.Where(u => !u.Summoned).All(u => e.ByUnit.ContainsKey(u.Id)), "교전 안에서 지도에 없는 적이 생기면 안 된다");
        }
    }
}
