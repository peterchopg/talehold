using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class DecisionCausesTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        sealed class FakeInputs : IInputSource
        {
            readonly Dictionary<string, float> _v;
            public FakeInputs(Dictionary<string, float> v) => _v = v;
            public float Get(ConsiderationDef c) => _v[c.Input];
        }

        static ActionDef Action(string id) => _data.Actions.Single(a => a.Id == id);

        static UtilityScorer NoNoise() => new UtilityScorer(new GameData
        {
            Balance = new BalanceDef { Ai = new AiBalance { NoiseAmplitude = 0f } },
            Traits = _data.Traits,
        });

        static Character Person() => new Character(new CharacterId(1), "t", "T", "human", "adult");

        // ---------- 요인 분해 기준 (04 4.11) ----------

        [Test]
        public void Factors_CompareAgainstUsualLevel()
        {
            var scorer = NoNoise();
            var rng = new Rng(1)[RngStream.AI];

            var withdraw = scorer.Score(Action("X2_Withdraw"), Person(), new FakeInputs(new Dictionary<string, float> { ["self.stress"] = 0.95f, ["self.burden"] = 0.5f }), rng, false);
            Assert.Greater(withdraw.Factors.Single(f => f.Kind == FactorKind.Consideration && f.Source == "self.stress").Delta, 0f, "평소보다 높은 스트레스는 붕괴 점수를 올린 요인");

            var eat = scorer.Score(Action("L3_Eat"), Person(), new FakeInputs(new Dictionary<string, float> { ["self.need.hunger"] = 0.1f, ["schedule.meal"] = 1f }), rng, false);
            Assert.Less(eat.Factors.Single(f => f.Source == "self.need.hunger").Delta, 0f, "배부르면(결핍 0.1) 식사를 깎은 요인");
            Assert.Greater(eat.Factors.Single(f => f.Source == "schedule.meal").Delta, 0f, "식사 시간대는 올린 요인");
        }

        [Test]
        public void Inputs_ReportLedgerAndNeedSources()
        {
            var c = Person();
            var inputs = new CharacterInputs(c, new Schedule(_data.Schedule), 600, _data.Balance.Ai, _data);
            var stress = inputs.SourceOf(new ConsiderationDef { Input = "self.stress" });
            Assert.AreEqual(SourceType.Ledger, stress.Type);
            Assert.AreEqual(LedgerKind.Stress, stress.Key);
            Assert.AreSame(c.StressTrack, c.Tracked(stress.Key));
            Assert.AreEqual(SourceType.Need, inputs.SourceOf(new ConsiderationDef { Input = "self.need.sleep" }).Type);
            Assert.AreEqual(SourceType.None, inputs.SourceOf(new ConsiderationDef { Input = "self.mood" }).Type);
        }

        // ---------- 경로 B ----------

        /// <summary>새 런에서 한 사람만 남기고, 스트레스를 '모욕' 사실로 95까지 올린 세계 (20시, 자유 시간).</summary>
        static (World world, Character c, LogEntry insult) Stressed()
        {
            var world = ClassicRun.Create(_data, 21UL, "first_winter", RunPhase.Life);
            var c = world.Characters.All[0];
            foreach (var o in world.Characters.All.Skip(1)) o.Status = CharacterStatus.Away;
            c.Traits.Clear();
            while (world.Clock.Hour != 20) world.Clock.Advance();
            var insult = world.Log.Record(world.Clock.Tick, LogType.Interaction, "Insult", 2, new[] { c.Id });
            c.StressTrack.SetInitial(60f);
            c.StressTrack.Change(insult.Id, 35f, world.Clock.Tick);
            // 모욕은 "모욕당함" 기분을 남긴다: 붕괴 행동의 근거(마음의 짐, 17.2 N1)
            c.MoodFactors.Add(_data.MoodFactors.First(m => m.Id == "insulted"), world.Clock.Tick, 1f, 0, insult.Id);
            return (world, c, insult);
        }

        [Test]
        public void Breakdown_BecomesDecisionFactCausedByStressSource()
        {
            var (world, c, insult) = Stressed();
            world.Tick();
            Assert.AreEqual(ActionCategories.Breakdown, c.Action.Def.Category, $"스트레스 95면 붕괴 행동: {c.Traces.Latest.Chosen} / {c.Traces.Latest.RunnerUp}");

            var fact = world.Log.Permanent.Single(e => e.Type == LogType.Decision);
            Assert.AreEqual(c.Action.Def.Id, fact.SubType);
            Assert.AreEqual(4, fact.Importance, "붕괴 행동은 중요도 4 (04 4.10)");
            Assert.AreEqual(c.Id, fact.Actors.Single());
            Assert.AreEqual(c.Action.DecisionFact, fact.Id);

            var cause = fact.Causes.Single();
            Assert.AreEqual(insult.Id, cause.Entry, "스트레스 장부의 기여자가 동기");
            Assert.AreEqual(CauseKind.Motive, cause.Kind);
            Assert.AreEqual(Tier.Permanent, world.Log.Get(insult.Id).Tier, "인용된 임시 상호작용은 승격");
        }

        [Test]
        public void ContinuingTheSameActionIsNotANewDecision()
        {
            var (world, c, _) = Stressed();
            for (int i = 0; i < 6 * 60; i++) world.Tick();
            int decisions = world.Log.Permanent.Count(e => e.Type == LogType.Decision);
            int starts = c.Traces.Count; // 재평가도 기록은 남는다
            Assert.Greater(starts, decisions, "재평가로 계속하는 것은 결정 사실이 아니다");
        }

        [Test]
        public void LowLoyaltyCitesWhatLoweredIt()
        {
            var world = new World(1UL);
            var c = Person();
            world.Characters.Add(c);
            c.LoyaltyTrack.SetInitial(50f);
            var policy = world.Log.Record(0, LogType.Command, "SetPolicy", 3, null);
            var praise = world.Log.Record(0, LogType.Interaction, "Praise", 3, null);
            c.LoyaltyTrack.Change(praise.Id, 5f, 0);
            c.LoyaltyTrack.Change(policy.Id, -35f, 0);

            var chosen = new ActionScore("X4_Desert", null, 40f, new[]
            {
                new ScoreFactor(FactorKind.Consideration, "input.self.loyalty", 10f, "self.loyalty", new SourceRef(SourceType.Ledger, c.Id.Value, LedgerKind.Loyalty)),
                new ScoreFactor(FactorKind.Noise, "ai.noise", 2f, null),
            });
            var causes = DecisionCauses.Build(world, c, chosen, Action("X4_Desert"));
            Assert.AreEqual(policy.Id, causes.Single().Entry, "inverse 곡선: 값을 깎은 기여자가 원인 (04 4.11)");
            Assert.AreEqual(10f / 12f, causes.Single().Share, 1e-4, "share = 요인 delta / 양(+) 요인 합, 노이즈도 분모");
        }

        [Test]
        public void CounterTraitWhenChosenAgainstTrait()
        {
            var traits = _data.Traits.ToDictionary(t => t.Id);
            var coward = Person();
            coward.Traits.Add("coward");
            Assert.IsTrue(DecisionCauses.IsCounterTrait(coward, Action("B4_Rescue"), traits), "겁쟁이(구원 ×0.6)가 구원을 고름");
            Assert.IsFalse(DecisionCauses.IsCounterTrait(coward, Action("B7_Flee"), traits), "겁쟁이가 도주는 성격대로");
        }
    }
}
