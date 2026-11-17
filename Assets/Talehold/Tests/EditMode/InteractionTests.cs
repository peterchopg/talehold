using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class InteractionTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>n명(능력치 10, 가치관 같음, 쉬는 중)과 관계(호감 0, 신뢰 10, 존경 10), 상호작용 규칙.</summary>
        static (World w, List<Character> p, InteractionSystem sys) Group(int n = 3)
        {
            var w = new World(1UL, 0, RunPhase.Life, _data.Balance.Log);
            var people = new List<Character>();
            for (int i = 0; i < n; i++)
            {
                var c = new Character(w.Ids.NextCharacter(), "t", "T" + i, "human", "adult", _data.Balance.Log);
                for (int s = 0; s < StatBlock.Count; s++) c.Stats[(StatId)s] = 10;
                c.Position = new Tile(10 + i, 10);
                c.Activity = Activity.Resting;
                w.Characters.Add(c);
                people.Add(c);
            }
            var rel = new RelationSystem(_data);
            rel.CreateFirstImpressions(w);
            foreach (var r in w.Relations.All)
            {
                r.Affinity.SetInitial(0f);
                r.Trust.SetInitial(10f);
                r.Respect.SetInitial(10f);
            }
            return (w, people, new InteractionSystem(_data, rel));
        }

        static InteractionDef Kind(string id) => _data.Interaction(id);

        // ---------- 대화 가능 · 대상 ----------

        [Test]
        public void Talkable_OnlyIdleRestingOrSocializingAndNotBusy()
        {
            var (w, p, sys) = Group(1);
            var c = p[0];
            Assert.IsTrue(sys.IsTalkable(w, c), "쉬는 중");
            c.Activity = Activity.Working;
            Assert.IsFalse(sys.IsTalkable(w, c), "일하는 중은 대화 불가");
            c.Activity = Activity.Sleeping;
            Assert.IsFalse(sys.IsTalkable(w, c));
        }

        [Test]
        public void Target_PrefersLikedAndComfortMotive()
        {
            var (w, p, sys) = Group(3);
            var f = w.Log.Record(0, LogType.Interaction, "Chat", 1, null);
            w.Relations.Get(p[0].Id, p[2].Id).AddAffinity(f.Id, 50f, 0);
            Assert.AreEqual(p[2].Id, sys.SelectSocialTarget(w, p[0]).target.Id, "호감이 높은 상대");

            var kind = p[0];
            kind.Traits.Add("kind");
            p[1].StressTrack.SetInitial(80f);
            w.Relations.Get(p[0].Id, p[2].Id).AddAffinity(f.Id, -45f, 0); // 5
            Assert.AreEqual(p[1].Id, sys.SelectSocialTarget(w, kind).target.Id, "다정한 사람은 스트레스 높은 상대를 위로하러 (comfortMotive)");
        }

        // ---------- 결과 처리 (5.3) ----------

        [Test]
        public void Outcome_ChatRecordsFactAndChangesBothWays()
        {
            var (w, p, sys) = Group(2);
            p[0].Needs[3] = 50f;
            p[1].Needs[3] = 50f;
            var fact = sys.ApplyOutcome(w, p[0], p[1], Kind("chat"), success: true);

            Assert.AreEqual(LogType.Interaction, fact.Type);
            Assert.AreEqual("chat", fact.SubType);
            CollectionAssert.AreEqual(new[] { p[0].Id, p[1].Id }, fact.Actors);
            Assert.AreEqual(Tier.Volatile, fact.Tier, "잡담은 중요도 1, 임시 사실");
            foreach (var (a, b) in new[] { (p[0], p[1]), (p[1], p[0]) })
            {
                var r = w.Relations.Get(a.Id, b.Id);
                Assert.AreEqual(2f, r.Affinity.Value, "양쪽 호감 +2");
                Assert.AreEqual(fact.Id, r.Affinity.Ledger.Items.Single().Entry, "변화의 원인 = 상호작용 사실");
            }
            Assert.AreEqual(60f, p[0].Need(NeedIds.Social), 1e-4, "사교 +10 (03 3.9)");
            Assert.AreEqual(60f, p[1].Need(NeedIds.Social), 1e-4);
        }

        [Test]
        public void Outcome_ComplimentUsesTargetSideAndTraitMultiplier()
        {
            var (w, p, sys) = Group(2);
            p[1].Traits.Add("proud");
            var fact = sys.ApplyOutcome(w, p[0], p[1], Kind("compliment"), success: true);
            Assert.AreEqual(6f, w.Relations.Get(p[1].Id, p[0].Id).Affinity.Value, 1e-4, "대상→시도자 호감 +4 × 자존심 1.5");
            Assert.AreEqual(0f, w.Relations.Get(p[0].Id, p[1].Id).Affinity.Value, "시도자 쪽은 그대로");
            Assert.AreEqual(fact.Id, p[1].MoodFactors.Items.Single(m => m.DefId == "complimented").Source, "기분 요인 출처 = 사실");
        }

        [Test]
        public void Outcome_ComfortLowersStressAndBuildsTrust()
        {
            var (w, p, sys) = Group(2);
            p[1].StressTrack.SetInitial(70f);
            var fact = sys.ApplyOutcome(w, p[0], p[1], Kind("comfort"), success: true);
            Assert.AreEqual(60f, p[1].Stress, 1e-4);
            Assert.AreEqual(fact.Id, p[1].StressTrack.Ledger.Items.Single().Entry);
            Assert.AreEqual(16f, w.Relations.Get(p[1].Id, p[0].Id).Trust.Value, 1e-4, "대상→시도자 신뢰 +6");
        }

        [Test]
        public void Outcome_FailedArgueAndBrawlTrigger()
        {
            var (w, p, sys) = Group(2);
            var argue = sys.ApplyOutcome(w, p[0], p[1], Kind("argue"), success: false);
            Assert.AreEqual(-6f, w.Relations.Get(p[0].Id, p[1].Id).Affinity.Value);
            Assert.IsTrue(p[0].MoodFactors.Has("argued") && p[1].MoodFactors.Has("argued"));
            var brawl = sys.ApplyOutcome(w, p[0], p[1], Kind("brawl"), success: true, trigger: argue.Id);
            Assert.AreEqual(-18f, w.Relations.Get(p[1].Id, p[0].Id).Affinity.Value);
            Assert.AreEqual(argue.Id, brawl.Causes.Single().Entry, "주먹다짐의 계기 = 언쟁");
            Assert.AreEqual(Tier.Permanent, brawl.Tier, "주먹다짐은 중요도 3");
        }

        [Test]
        public void Success_FormulaAndClamp()
        {
            var (w, p, sys) = Group(2);
            Assert.AreEqual(0.85f, sys.SuccessChance(w, p[0], p[1], Kind("chat")), 1e-4);
            p[0].Stats[StatId.Cha] = 15;
            Assert.AreEqual(0.95f, sys.SuccessChance(w, p[0], p[1], Kind("chat")), 1e-4, "매력 +5 → +10%p, 95%에서 자름");
            Assert.AreEqual(0.3f, sys.SuccessChance(w, p[0], p[1], Kind("argue")), 1e-4, "고정 확률은 보정 없음");
        }

        // ---------- 진행 ----------

        [Test]
        public void Interact_BindsBothAndRespectsCooldownAndCap()
        {
            var (w, p, sys) = Group(2);
            long? until = sys.Interact(w, p[0], p[1]);
            Assert.IsTrue(until.HasValue, "잡담은 언제나 가능");
            Assert.AreEqual(Activity.Socializing, p[1].Activity);
            Assert.AreEqual(until.Value, p[1].BusyUntilTick);
            Assert.IsFalse(sys.IsTalkable(w, p[1]), "상호작용 중에는 다른 사람과 대화 불가");
            Assert.AreEqual(1, w.Interactions.Today(p[0].Id, p[1].Id));

            for (int i = 0; i < _data.Balance.Interactions.DailyPairCap; i++)
                sys.ApplyOutcome(w, p[0], p[1], Kind("chat"), true);
            p[1].Activity = Activity.Resting;
            for (long t = w.Clock.Tick; t < until.Value; t++) w.Clock.Advance();
            Assert.IsNull(sys.SelectSocialTarget(w, p[0]).target, "쌍의 하루 상한");
        }

        [Test]
        public void Run_ResidentsInteractAndKeepSocialNeedUp()
        {
            var world = NewRun.Create(_data, 6UL, "first_winter", RunPhase.Life);
            var facts = new List<LogEntry>();
            world.Events.Subscribe(batch => facts.AddRange(batch.OfType<FactRecorded>().Select(f => f.Entry)));
            // 사교 욕구가 상호작용으로 실제로 오르는지 본다(끝 시점의 값은 맵·일과에 따라 달라진다, 15.5 단계 6)
            int raised = 0;
            var before = new Dictionary<CharacterId, float>();
            for (int i = 0; i < 3 * SimClock.MinutesPerDay; i++)
            {
                foreach (var c in world.Characters.All) before[c.Id] = c.Need(NeedIds.Social);
                world.Tick();
                raised += world.Characters.All.Count(c => c.Need(NeedIds.Social) >= before[c.Id] + _data.Balance.Interactions.SocialRestore * 0.5f);
            }

            var interactions = facts.Where(f => f.Type == LogType.Interaction).ToList();
            Assert.Greater(interactions.Count, 5, "사교 행동으로 상호작용이 일어난다");
            Assert.Greater(raised, 5, "상호작용이 사교 욕구를 채운다");

            var again = NewRun.Create(_data, 6UL, "first_winter", RunPhase.Life);
            for (int i = 0; i < 3 * SimClock.MinutesPerDay; i++) again.Tick();
            Assert.AreEqual(StateHasher.HashText(world), StateHasher.HashText(again), "같은 시드 같은 사회");
        }

        [Test]
        public void Validator_CatchesBadInteractions()
        {
            var data = new GameData
            {
                Balance = _data.Balance, Traits = _data.Traits, MoodFactors = _data.MoodFactors, Skills = _data.Skills,
                Interactions = new List<InteractionDef>
                {
                    new InteractionDef
                    {
                        Id = "boast", Importance = 9, DurationMinutes = 0, Condition = "relation(self, target).fondness >= 3",
                        Success = new List<InteractionEffectDef> { new InteractionEffectDef { Who = "everyone", Axis = "love", Delta = 1 } },
                        Escalate = new EscalateDef { To = "duel", Chance = 2 },
                    },
                },
            };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors);
            StringAssert.Contains("importance", all);
            StringAssert.Contains("durationMinutes", all);
            StringAssert.Contains("fondness", all);
            StringAssert.Contains("everyone", all);
            StringAssert.Contains("love", all);
            StringAssert.Contains("duel", all);
            StringAssert.Contains("escalate.chance", all);
        }
    }
}
