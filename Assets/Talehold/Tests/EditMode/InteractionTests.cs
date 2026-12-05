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
        public void Escalation_GrowsWithGrudge()
        {
            // 번질 확률은 둘 사이 앙금에 따라 커진다 (05 5.3, 2026-11-30)
            var w = NewRun.Create(_data, 11, "first_winter", RunPhase.Life);
            var p = w.Characters.All.OrderBy(c => c.Id.Value).Take(2).ToArray();
            foreach (var c in p) c.Traits.Remove("berserker");
            var sys = new InteractionSystem(_data);
            var esc = Kind("argue").Escalate;
            float calm = sys.EscalateChance(p[0], p[1], esc);
            Assert.AreEqual(esc.Chance, calm, 1e-5, "앙금도 광전사도 없으면 기본 확률");
            for (int i = 0; i < 4; i++) sys.ApplyOutcome(w, p[1], p[0], Kind("insult"), true); // 모욕당한 p[0]의 앙금 30 × 4 → 최대 100
            Assert.AreEqual(100f, p[0].Motives.Find("grudge", p[1].Id).Intensity, 0.01f);
            Assert.AreEqual(esc.Chance * 2f, sys.EscalateChance(p[0], p[1], esc), 1e-4, "앙금 100이면 두 배");
            Assert.AreEqual(esc.Chance * 2f, sys.EscalateChance(p[1], p[0], esc), 1e-4, "어느 쪽에서 시작해도 같다");
        }

        [Test]
        public void Success_FormulaAndClamp()
        {
            var (w, p, sys) = Group(2);
            Assert.AreEqual(0.85f, sys.SuccessChance(w, p[0], p[1], Kind("chat")), 1e-4);
            p[0].Stats[StatId.Cha] = 15;
            Assert.AreEqual(0.95f, sys.SuccessChance(w, p[0], p[1], Kind("chat")), 1e-4, "매력 +5 → +10%p, 95%에서 자름");
            // 언쟁 해결도 원인이 이끈다 (05 5.3, 2026-11-30): 매력 +5 → +10%p, 받는 쪽 성격
            float argue = sys.SuccessChance(w, p[0], p[1], Kind("argue"));
            Assert.Greater(argue, 0.3f + 0.09f, "매력이 높으면 언쟁이 잘 풀린다");
            p[1].Traits.Add("proud");
            Assert.AreEqual(argue - 0.1f, sys.SuccessChance(w, p[0], p[1], Kind("argue")), 1e-4, "자존심 센 상대와는 덜 풀린다");
            Assert.IsFalse(_data.Interactions.Any(x => x.FixedChance), "원인과 무관한 고정 판정이 없다 (18.5)");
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
        public void Comfort_BlocksConflictAcrossSmallTalkAndExpires()
        {
            var (world, p, sys) = Group(3);
            var a = p[0];
            var b = p[1];
            a.Traits.Add("sharp_tongue");
            b.Traits.Add("sharp_tongue");
            Assert.Greater(sys.TendencyWeight(world, a, b, Kind("insult")), 0f);
            sys.ApplyOutcome(world, a, b, Kind("comfort"), true);
            sys.ApplyOutcome(world, a, b, Kind("chat"), true);
            Assert.AreEqual(0f, sys.TendencyWeight(world, a, b, Kind("insult")));
            Assert.AreEqual(0f, sys.TendencyWeight(world, b, a, Kind("argue")));
            Assert.Greater(sys.TendencyWeight(world, a, p[2], Kind("insult")), 0f, "다른 쌍에는 영향 없음");

            for (int i = 0; i <= Kind("insult").CalmHours * SimClock.MinutesPerHour; i++) world.Clock.Advance();
            Assert.Greater(sys.TendencyWeight(world, a, b, Kind("insult")), 0f);
        }

        [Test]
        public void NewOffenseAfterComfort_EndsCalmForTheRecipient()
        {
            var (world, p, sys) = Group(2);
            p[0].Traits.Add("sharp_tongue");
            sys.ApplyOutcome(world, p[0], p[1], Kind("comfort"), true);
            sys.ApplyOutcome(world, p[1], p[0], Kind("outburst"), true);
            Assert.Greater(sys.TendencyWeight(world, p[0], p[1], Kind("insult")), 0f);
        }

        [Test]
        public void Apology_RequiresAndLinksAnUnrepairedOffense()
        {
            var (world, p, sys) = Group(2);
            var a = p[0];
            var b = p[1];
            world.Relations.Get(b.Id, a.Id).Affinity.SetInitial(-30f);
            Assert.AreEqual(0f, sys.TendencyWeight(world, a, b, Kind("apologize")));
            var offense = sys.ApplyOutcome(world, a, b, Kind("insult"), true);
            sys.ApplyOutcome(world, a, b, Kind("chat"), true); // 잡담을 쿨다운으로 걸러 사과를 고르게 한다.
            Assert.Greater(sys.TendencyWeight(world, a, b, Kind("apologize")), 0f);
            sys.Interact(world, a, b);
            var apology = world.Log.Permanent.Single(e => e.SubType == "apologize");
            Assert.AreEqual(offense.Id, apology.Causes.Single().Entry);

            var (other, pair, second) = Group(2);
            other.Relations.Get(pair[1].Id, pair[0].Id).Affinity.SetInitial(-80f);
            second.ApplyOutcome(other, pair[0], pair[1], Kind("insult"), true);
            second.ApplyOutcome(other, pair[0], pair[1], Kind("reconcile"), true);
            Assert.AreEqual(0f, second.TendencyWeight(other, pair[0], pair[1], Kind("apologize")));
        }

        [Test]
        public void Argue_RecordsTheValueGapThatAllowedTheChoice()
        {
            var (world, p, sys) = Group(2);
            p[0].Values[0] = 2;
            p[1].Values[0] = 0;
            sys.ApplyOutcome(world, p[0], p[1], Kind("chat"), true);
            sys.Interact(world, p[0], p[1]);
            var argument = world.Log.Volatile.Single(e => e.SubType == "argue");
            var context = world.Log.Get(argument.Causes.Single().Entry);
            Assert.AreEqual("log.social_basis.values", context.TextKey);
            CollectionAssert.AreEqual(new[] { p[0].Name, p[1].Name, "2" }, context.TextArgs);
        }

        [Test]
        public void FailedComfort_UsesTheRespondentsVoiceAndConflictsDoNotRestoreSocial()
        {
            var (world, p, sys) = Group(2);
            p[0].Needs[3] = p[1].Needs[3] = 50f;
            var rejected = sys.ApplyOutcome(world, p[0], p[1], Kind("comfort"), false);
            Assert.AreEqual(p[0].Id, rejected.Actors[0]);
            Assert.IsNotNull(rejected.LineId);
            Assert.AreEqual(world.Clock.Tick, world.Lines.LastUsed(p[1].Id, rejected.LineId));
            Assert.AreEqual(long.MinValue, world.Lines.LastUsed(p[0].Id, rejected.LineId));
            sys.ApplyOutcome(world, p[0], p[1], Kind("argue"), false);
            sys.ApplyOutcome(world, p[0], p[1], Kind("insult"), true);
            sys.ApplyOutcome(world, p[0], p[1], Kind("brawl"), true);
            Assert.AreEqual(45f, p[0].Need(NeedIds.Social), "거절당한 위로만 시도자 사교 −5, 갈등은 0 (05 5.3, 2026-11-25)");
            Assert.AreEqual(50f, p[1].Need(NeedIds.Social));
        }

        [Test]
        public void BoundPartner_DuringInteraction_NamesOtherAndWhoSpoke()
        {
            // 12.10 상황 문장의 읽기 질의: 묶은 상호작용 사실의 상대와 말을 건 쪽. 묶임이 풀리면 없다.
            var (world, p, sys) = Group(3);
            Assert.IsNull(InteractionSystem.BoundPartner(world, p[0], out _), "묶이기 전");
            long until = sys.InteractAs(world, p[0], p[1], Forced("chat", success: true), null);
            Assert.AreEqual(p[1].Id, InteractionSystem.BoundPartner(world, p[0], out bool speaker0));
            Assert.IsTrue(speaker0, "사실의 첫째 행위자가 말을 건 쪽");
            Assert.AreEqual(p[0].Id, InteractionSystem.BoundPartner(world, p[1], out bool speaker1));
            Assert.IsFalse(speaker1, "말을 받은 쪽");
            Assert.IsNull(InteractionSystem.BoundPartner(world, p[2], out _), "끼지 않은 사람");
            Assert.AreEqual(until, p[1].BusyUntilTick, "읽기 질의는 상태를 바꾸지 않는다");
            while (world.Clock.Tick < until) world.Clock.Advance();
            Assert.IsNull(InteractionSystem.BoundPartner(world, p[1], out _), "묶임이 풀리면 없다");
        }

        /// <summary>실제 데이터의 결과 효과를 그대로 쓰고 성공 여부만 정한 상호작용.</summary>
        static InteractionDef Forced(string id, bool success)
        {
            var real = Kind(id);
            return new InteractionDef
            {
                Id = real.Id, Importance = real.Importance, DurationMinutes = real.DurationMinutes,
                SuccessChance = success ? 1f : 0f, FixedChance = true,
                Success = real.Success, Failure = real.Failure, RestoresSocialOnSuccess = real.RestoresSocialOnSuccess,
            };
        }

        static int SocialIndex => NeedIds.All.ToList().IndexOf(NeedIds.Social);

        [Test]
        public void Rejection_LowersOnlyTheInitiatorsSocial([Values("chat", "deep_talk", "compliment", "comfort", "reconcile", "apologize")] string id)
        {
            var (world, p, sys) = Group(2);
            p[0].Needs[SocialIndex] = 50f;
            p[1].Needs[SocialIndex] = 50f;
            sys.InteractAs(world, p[0], p[1], Forced(id, success: false), null);
            Assert.AreEqual(45f, p[0].Need(NeedIds.Social), 0.001f, "거절당한 시도자는 외로워진다 (05 5.3)");
            Assert.AreEqual(50f, p[1].Need(NeedIds.Social), 0.001f, "거절한 쪽은 그대로다");
        }

        [Test]
        public void Rejection_HurtsTheInitiatorsFondnessByPersonality([Values("chat", "compliment", "comfort", "apologize")] string id)
        {
            var (world, p, sys) = Group(4);
            p[2].Traits.Add("proud");
            p[3].Traits.Add("kind");
            float Hurt(Character self, Character target)
            {
                float before = world.Relations.Get(self.Id, target.Id).Affinity.Value;
                sys.InteractAs(world, self, target, Forced(id, success: false), null);
                return world.Relations.Get(self.Id, target.Id).Affinity.Value - before;
            }
            Assert.AreEqual(-2f, Hurt(p[0], p[1]), 1e-4, "거절당한 시도자→상대 호감 −2 (05 5.3)");
            Assert.AreEqual(-3f, Hurt(p[2], p[1]), 1e-4, "자존심 센 사람은 ×1.5");
            Assert.AreEqual(-1f, Hurt(p[3], p[1]), 1e-4, "다정한 사람은 ×0.5");
        }

        [Test]
        public void SocialRestore_DependsOnEachSidesOwnLabel()
        {
            var (world, p, sys) = Group(2);
            p[0].Needs[SocialIndex] = 50f;
            p[1].Needs[SocialIndex] = 50f;
            world.Relations.Get(p[0].Id, p[1].Id).Label = "best_friend";
            world.Relations.Get(p[1].Id, p[0].Id).Label = null;
            float expectSelf = _data.Balance.Interactions.SocialRestoreByLabel["best_friend"];
            float expectTarget = _data.Balance.Interactions.SocialRestore;
            sys.InteractAs(world, p[0], p[1], Forced("chat", success: true), null);
            Assert.AreEqual(50f + expectSelf, p[0].Need(NeedIds.Social), 0.001f, "절친과의 대화는 더 채운다 (05 5.3)");
            Assert.AreEqual(50f + expectTarget, p[1].Need(NeedIds.Social), 0.001f, "라벨 없는 쪽은 기본값");
            Assert.Greater(expectSelf, expectTarget);
        }

        [Test]
        public void SuccessfulChat_BuildsALittleTrustByPersonality()
        {
            var (world, p, sys) = Group(2);
            p[1].Traits.Add("cynic");
            sys.InteractAs(world, p[0], p[1], Forced("chat", success: true), null);
            Assert.AreEqual(11f, world.Relations.Get(p[0].Id, p[1].Id).Trust.Value, 1e-4, "성공한 잡담 신뢰 +1 (05 5.1)");
            Assert.AreEqual(10.5f, world.Relations.Get(p[1].Id, p[0].Id).Trust.Value, 1e-4, "냉소가는 ×0.5");
        }

        [Test]
        public void SocialRestore_IsSmallerWithSomeoneYouDislike()
        {
            var (world, p, sys) = Group(2);
            p[0].Needs[SocialIndex] = 50f;
            world.Relations.Get(p[0].Id, p[1].Id).Label = "awkward";
            sys.InteractAs(world, p[0], p[1], Forced("chat", success: true), null);
            Assert.AreEqual(50f + _data.Balance.Interactions.SocialRestoreByLabel["awkward"], p[0].Need(NeedIds.Social), 0.001f);
            Assert.Less(_data.Balance.Interactions.SocialRestoreByLabel["awkward"], _data.Balance.Interactions.SocialRestore);
        }

        [Test]
        public void Conflicts_NeitherFillNorDrainSocial([Values("argue", "insult")] string id)
        {
            var (world, p, sys) = Group(2);
            p[0].Needs[SocialIndex] = 50f;
            p[1].Needs[SocialIndex] = 50f;
            sys.InteractAs(world, p[0], p[1], Forced(id, success: id == "insult"), null);
            Assert.AreEqual(50f, p[0].Need(NeedIds.Social), 0.001f);
            Assert.AreEqual(50f, p[1].Need(NeedIds.Social), 0.001f);
        }

        [Test]
        public void SuccessfulChat_LeavesPleasantChatOnBothOnce()
        {
            var (world, p, sys) = Group(2);
            p[0].Needs[SocialIndex] = 50f;
            p[1].Needs[SocialIndex] = 50f;
            sys.InteractAs(world, p[0], p[1], Forced("chat", success: true), null);
            Assert.AreEqual(60f, p[0].Need(NeedIds.Social), 0.001f);
            Assert.AreEqual(60f, p[1].Need(NeedIds.Social), 0.001f);
            Assert.IsTrue(p[0].MoodFactors.Has("pleasant_chat") && p[1].MoodFactors.Has("pleasant_chat"));

            for (int i = 0; i < 60; i++) world.Clock.Advance();
            sys.InteractAs(world, p[1], p[0], Forced("chat", success: true), null);
            Assert.AreEqual(1, p[0].MoodFactors.Count("pleasant_chat"), "같은 사람에게는 하나만 남는다 (05 5.3)");

            sys.InteractAs(world, p[0], p[1], Forced("chat", success: false), null);
            Assert.AreEqual(1, p[0].MoodFactors.Count("pleasant_chat"), "실패한 잡담은 기분 효과를 남기지 않는다");
        }

        [Test]
        public void Escalation_RequiresAndLinksTwoSeparateFailedArguments()
        {
            var (world, p, sys) = Group(2);
            var argument = new InteractionDef
            {
                Id = "argue", Importance = 2, DurationMinutes = 20, SuccessChance = 0f, FixedChance = true,
                Escalate = new EscalateDef { To = "brawl", Chance = 1f, PreviousFailureHours = 24f },
            };
            sys.InteractAs(world, p[0], p[1], argument, null);
            var first = world.Log.Volatile.Single(e => e.SubType == argument.Id);
            Assert.IsFalse(world.Log.Permanent.Any(e => e.SubType == "brawl"));

            for (int i = 0; i < argument.DurationMinutes; i++) world.Clock.Advance();
            sys.InteractAs(world, p[1], p[0], argument, null);
            var brawl = world.Log.Permanent.Single(e => e.SubType == "brawl");
            var causes = brawl.Causes.Select(c => world.Log.Get(c.Entry)).ToList();
            Assert.AreEqual(2, causes.Count);
            Assert.IsTrue(causes.Any(e => e.Id == first.Id));
            Assert.IsTrue(causes.Any(e => e.Tick > first.Tick && e.SubType == argument.Id));

            var (other, pair, second) = Group(2);
            second.InteractAs(other, pair[0], pair[1], argument, null);
            for (int i = 0; i < argument.DurationMinutes; i++) other.Clock.Advance();
            second.ApplyOutcome(other, pair[0], pair[1], Kind("argue"), true);
            for (int i = 0; i < argument.DurationMinutes; i++) other.Clock.Advance();
            second.InteractAs(other, pair[0], pair[1], argument, null);
            Assert.IsFalse(other.Log.Permanent.Any(e => e.SubType == "brawl"), "해결된 언쟁보다 앞선 실패는 쓰지 않는다.");
        }

        [Test]
        public void InjuryKnowledge_ChangesOnlyForTheResidentWhoSeesTheRecovery()
        {
            var (world, people, sys) = Group(3);
            var observer = people[0];
            var injured = people[1];
            var other = people[2];
            injured.Injury = InjuryLevel.Light;

            sys.ObserveEncounter(world, observer, injured);
            var first = world.Interactions.KnownInjury(observer.Id, injured.Id).Value;
            Assert.AreEqual(InjuryLevel.Light, first.Level);
            Assert.IsNull(world.Interactions.KnownInjury(other.Id, injured.Id));
            Assert.IsNull(world.Interactions.KnownInjury(injured.Id, observer.Id));
            sys.ObserveEncounter(world, observer, injured);
            Assert.AreEqual(first.Fact, world.Interactions.KnownInjury(observer.Id, injured.Id).Value.Fact);

            injured.Injury = InjuryLevel.None;
            injured.Position = new Tile(20, 20);
            sys.ObserveEncounter(world, observer, injured);
            Assert.AreEqual(first.Fact, world.Interactions.KnownInjury(observer.Id, injured.Id).Value.Fact);
            injured.Position = new Tile(11, 10);
            sys.ObserveEncounter(world, observer, injured);
            var recovery = world.Interactions.KnownInjury(observer.Id, injured.Id).Value;
            Assert.AreEqual(InjuryLevel.None, recovery.Level);
            Assert.AreEqual(first.Fact, world.Log.Get(recovery.Fact).Causes.Single().Entry);
            Assert.IsNull(world.Interactions.KnownInjury(other.Id, injured.Id));
        }

        [Test]
        public void InjuryKnowledge_WallAndSleepBlockObservation()
        {
            var (world, people, sys) = Group(2);
            var a = people[0];
            var b = people[1];
            var grid = new WalkableGrid(3, 2, new[] { true, false, true, true, true, true });
            world.AttachMap(new MapDef { Id = "observation", Grid = grid, Spawn = new[] { 0, 0 } });
            a.Position = new Tile(0, 0);
            b.Position = new Tile(2, 0);
            b.Injury = InjuryLevel.Severe;
            sys.ObserveEncounter(world, a, b);
            Assert.IsNull(world.Interactions.KnownInjury(a.Id, b.Id), "벽 너머의 중상은 확인할 수 없다");

            a.Position = new Tile(0, 1);
            b.Position = new Tile(2, 1);
            a.Activity = Activity.Sleeping;
            sys.ObserveEncounter(world, a, b);
            Assert.IsNull(world.Interactions.KnownInjury(a.Id, b.Id));
            a.Activity = Activity.Idle;
            sys.ObserveEncounter(world, a, b);
            Assert.AreEqual(InjuryLevel.Severe, world.Interactions.KnownInjury(a.Id, b.Id).Value.Level);
        }

        [Test]
        public void ApproachingForConversation_RecordsVisibleInjuryBeforeTheDialogue()
        {
            var (world, people, sys) = Group(2);
            var a = people[0];
            var b = people[1];
            b.Injury = InjuryLevel.Light;
            a.Action = new Talehold.Sim.AI.ActionState(_data.Actions.Single(d => d.Id == "L7_Socialize"), world.Clock.Tick)
            {
                Target = b.Id,
            };
            new Talehold.Sim.AI.LifeActionSystem(_data, sys).Tick(world);
            var seen = world.Interactions.KnownInjury(a.Id, b.Id).Value;
            Assert.AreEqual(InjuryLevel.Light, seen.Level);
            var dialogue = world.Log.Volatile.Concat(world.Log.Permanent).Single(e => e.Type == LogType.Interaction);
            Assert.Less(seen.Fact.Value, dialogue.Id.Value);
        }

        [Test]
        public void InjuryKnowledge_ReplaysTheSameDirectedObservationsAfterLoading()
        {
            // 저장은 시드와 명령을 다시 돌려 복원하므로 부상을 직접 넣지 않고 실제 런에서 관찰이 생길 때까지 돌린다.
            // 정해 둔 날수에 기대면 다른 시스템 변경으로 첫 관찰이 늦어질 때 이 테스트가 깨진다.
            // 시작 주민 구성이 바뀌면 한 시드의 첫 부상이 늦어질 수 있어 몇 시드를 차례로 본다.
            World world = null;
            int limit = 30 * SimClock.MinutesPerDay;
            for (ulong seed = 1; seed <= 4 && (world == null || !world.Interactions.InjuryObservations.Any()); seed++)
            {
                world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
                for (int i = 0; i < limit && !world.Interactions.InjuryObservations.Any(); i++) world.Tick();
            }
            for (int i = 0; i < SimClock.MinutesPerDay; i++) world.Tick();
            var observations = world.Interactions.InjuryObservations.ToArray();
            Assert.IsNotEmpty(observations, "실제 런의 상호작용에서 30일 안에 부상을 관찰한다");
            var save = Talehold.Sim.Save.SaveBuilder.Build(world, _data);
            var loaded = Talehold.Sim.Save.SaveBuilder.Load(_data, save);
            CollectionAssert.AreEqual(observations, loaded.Interactions.InjuryObservations.ToArray());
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
