using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.View.Events;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class DecisionTests
    {
        static GameData _data;
        static StoryletDef Feast => _data.Storylets.First(s => s.Id == "feast_proposal");

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile).OrderBy(e => e.Id.Value);

        /// <summary>축제 제안 사건을 직접 열어 둔 런. urgent면 긴급도만 바꾼 복사본.</summary>
        static (World w, DecisionSystem system, PendingDecision d, Character proposer) Opened(bool urgent = false, ulong seed = 91UL)
        {
            var w = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            var proposer = w.Characters.All.OrderBy(c => c.Id.Value).First();
            var s = Feast;
            if (urgent)
                s = new StoryletDef
                {
                    Id = s.Id, Log = s.Log, Trigger = s.Trigger,
                    Decision = new DecisionDef { Urgency = DecisionUrgency.Urgent, Choices = s.Decision.Choices, DefaultChoice = s.Decision.DefaultChoice },
                };
            var fact = w.Log.Record(w.Clock.Tick, LogType.Storylet, s.Id, 3, new[] { proposer.Id }, textKey: s.TextKey, textArgs: proposer.Name);
            var roles = new Dictionary<string, Character> { ["proposer"] = proposer };
            var system = new DecisionSystem(_data);
            var d = system.Open(w, s, fact.Id, roles, new[] { proposer });
            return (w, system, d, proposer);
        }

        [Test]
        public void FeastLoadsWithParsedChoices()
        {
            var dec = Feast.Decision;
            Assert.AreEqual(DecisionUrgency.Request, dec.Urgency);
            Assert.AreEqual(2, dec.Choice("accept").ParsedEffects.Count);
            Assert.AreEqual("decline", dec.DefaultChoice);
        }

        [Test]
        public void ValidatorCatchesBadDecisions()
        {
            var bad = new StoryletDef
            {
                Id = "badd", Trigger = new StoryletTriggerDef { Type = "hourly" },
                Decision = new DecisionDef
                {
                    Urgency = "someday", DefaultChoice = "maybe",
                    Choices = { new DecisionChoiceDef { Id = "a", Values = { ["greed"] = 1 } }, new DecisionChoiceDef { Id = "a" } },
                },
            };
            var data = new GameData
            {
                Balance = _data.Balance, Skills = _data.Skills, Traits = _data.Traits, Memories = _data.Memories, Jobs = _data.Jobs,
                Languages = _data.Languages, Storylets = new List<StoryletDef> { bad },
            };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors.Where(e => e.ToString().Contains("badd")));
            foreach (var expect in new[] { "urgency", "중복", "greed", "defaultChoice", "story.badd.prompt", "story.badd.a.log" })
                StringAssert.Contains(expect, all, expect);
        }

        [Test]
        public void ChoosingRecordsCommandFactThenReactionsThenEffects()
        {
            var (w, _, d, proposer) = Opened();
            w.Economy.Stockpile.Food = 50;
            var accept = Feast.Decision.Choice("accept");
            var loyaltyBefore = w.Characters.All.ToDictionary(c => c.Id, c => c.Loyalty);
            w.Enqueue(new ChooseDecisionCommand(d.Id, "accept"));
            w.Tick();

            Assert.IsNull(w.Decisions.Get(d.Id), "고르면 대기열에서 빠진다");
            var fact = Facts(w).Single(e => e.SubType == "ChooseDecision");
            Assert.AreEqual(LogType.Command, fact.Type);
            Assert.IsTrue((fact.Flags & LogFlags.PlayerDecision) != 0);
            Assert.IsTrue(fact.Causes.Any(c => c.Entry == d.Fact && c.Kind == CauseKind.Trigger), "사건 사실이 계기");
            StringAssert.Contains(proposer.Name, _data.Strings.Get(fact.TextKey, fact.TextArgs));

            Assert.AreEqual(40, w.Economy.Stockpile.Food, "선택지 효과");
            Assert.IsTrue(proposer.MoodFactors.Items.Any(f => f.DefId == "event.feast_proposal" && f.Source == fact.Id));
            var b = _data.Balance.Decisions;
            foreach (var c in w.Characters.All)
            {
                int r = DecisionSystem.Reaction(c, accept);
                float expected = Mathf.Clamp(r * b.LoyaltyPerReaction, -b.LoyaltyMax, b.LoyaltyMax);
                Assert.AreEqual(Mathf.Clamp(loyaltyBefore[c.Id] + expected, 0f, 100f), c.Loyalty, 0.01f, c.Name);
                if (r >= b.MoodThreshold) Assert.IsTrue(c.MoodFactors.Items.Any(f => f.DefId == b.LikedMood && f.Source == fact.Id), c.Name);
            }
            Assert.AreEqual(1 * proposer.ValueOf("bond") + 1 * proposer.ValueOf("freedom"), DecisionSystem.Reaction(proposer, accept), "반응 = Σ 태그 × 강도");
        }

        [Test]
        public void ExpiredRequestAppliesDefaultAsPlayerDecision()
        {
            var (w, _, d, proposer) = Opened();
            long expires = d.ExpiresAt;
            Assert.AreEqual(w.Clock.Tick + 24 * SimClock.MinutesPerHour, expires);
            while (w.Clock.Tick < expires + SimClock.MinutesPerHour) w.Tick();
            Assert.IsNull(w.Decisions.Get(d.Id));
            var fact = Facts(w).Single(e => e.SubType == "DecisionExpired");
            Assert.AreEqual(LogType.Command, fact.Type, "기한 만료 시 기본 선택이 Command 사실로 (5.11 단계 8)");
            Assert.IsTrue((fact.Flags & LogFlags.PlayerDecision) != 0, "무시도 선택이다");
            Assert.AreEqual(Feast.ChoiceLogKey("decline"), fact.TextKey);
            Assert.IsTrue(proposer.MoodFactors.Items.Any(f => f.DefId == "event.feast_proposal" && f.Value < 0), "기본 선택(거절)의 효과");
        }

        [Test]
        public void UrgentStopsClockUntilChosen()
        {
            var (w, _, d, _) = Opened(urgent: true);
            Assert.IsTrue(w.RequestsPause, "urgent는 자동 일시정지");
            Assert.AreEqual(-1, d.ExpiresAt);
            long t = w.Clock.Tick;
            for (int i = 0; i < 30; i++) w.Tick();
            Assert.AreEqual(t, w.Clock.Tick, "고를 때까지 진행하지 않는다");
            w.Enqueue(new ChooseDecisionCommand(d.Id, "decline"));
            w.Tick();
            Assert.IsFalse(w.Decisions.HasUrgent);
            w.Tick();
            Assert.Greater(w.Clock.Tick, t, "고르면 다시 흐른다");
        }

        [Test]
        public void BadChoicesAreRejected()
        {
            var (w, _, d, _) = Opened();
            w.Enqueue(new ChooseDecisionCommand(999, "accept"));
            w.Enqueue(new ChooseDecisionCommand(d.Id, "riot"));
            w.Tick();
            CollectionAssert.AreEqual(new[] { "err.no_decision", "err.unknown_choice" }, w.Commands.LastRejections.Select(r => r.Result.ErrorKey).ToArray());
            Assert.IsNotNull(w.Decisions.Get(d.Id), "거절되면 그대로 대기");
        }

        [Test]
        public void PreviewMatchesReactionSigns()
        {
            var (w, _, d, _) = Opened();
            var accept = Feast.Decision.Choice("accept");
            var (likes, dislikes) = DecisionPanel.Preview(w, accept);
            foreach (var c in w.Characters.All)
            {
                int r = DecisionSystem.Reaction(c, accept);
                Assert.AreEqual(r > 0, likes.Contains(c.Name), c.Name);
                Assert.AreEqual(r < 0, dislikes.Contains(c.Name), c.Name);
            }
            var m = DecisionPanel.Model(w, _data, d);
            StringAssert.DoesNotContain("‹", m.Prompt + m.Title + m.DefaultLine);
            Assert.AreEqual("남은 시간 24시간", m.Remaining);
            Assert.IsTrue(_data.Strings.Has("hud.inbox"));
        }

        [Test]
        public void WindowModelNumbersChoicesAndShowsDefault()
        {
            var (w, _, d, _) = Opened();
            var m = DecisionPanel.Model(w, _data, d);
            Assert.AreEqual(d.Id, m.Id);
            Assert.IsFalse(m.Urgent);
            Assert.AreEqual(Feast.Decision.Choices.Count, m.Choices.Count);
            for (int i = 0; i < m.Choices.Count; i++)
            {
                Assert.AreEqual(Feast.Decision.Choices[i].Id, m.Choices[i].Id);
                StringAssert.StartsWith(DecisionPanel.Number(i) + " ", m.Choices[i].Label, "①②… 번호");
                var (likes, dislikes) = DecisionPanel.Preview(w, Feast.Decision.Choices[i]);
                CollectionAssert.AreEqual(likes, m.Choices[i].Likes);
                CollectionAssert.AreEqual(dislikes, m.Choices[i].Dislikes);
            }
            Assert.AreEqual("①", DecisionPanel.Number(0));
            Assert.AreEqual("③", DecisionPanel.Number(2));
            StringAssert.StartsWith("답하지 않으면 → ", m.DefaultLine);
            Assert.IsFalse(m.Warn, "24시간은 경고 아님");
            Assert.IsFalse(string.IsNullOrEmpty(m.Title));
            Assert.IsFalse(string.IsNullOrEmpty(m.Prompt));

            // 같은 상태면 열쇠가 같아 판을 다시 짓지 않는다. 시간이 흘러 남은 시간이 바뀌면 열쇠도 바뀐다
            Assert.AreEqual(m.Signature, DecisionPanel.Model(w, _data, d).Signature);
            for (int i = 0; i < SimClock.MinutesPerHour; i++) w.Tick();
            Assert.AreNotEqual(m.Signature, DecisionPanel.Model(w, _data, d).Signature);

            var (uw, _, ud, _) = Opened(urgent: true);
            var um = DecisionPanel.Model(uw, _data, ud);
            Assert.IsTrue(um.Urgent);
            Assert.IsNull(um.Remaining, "urgent는 남은 시간이 없다");
            Assert.IsNull(um.DefaultLine);
        }

        [Test]
        public void InboxRowsListRequestsAndWarnUnderThreshold()
        {
            var (w, _, d, _) = Opened();
            var rows = DecisionPanel.InboxRows(w, _data);
            Assert.AreEqual(1, rows.Count);
            Assert.AreEqual(d.Id, rows[0].Id);
            Assert.AreEqual("남은 시간 24시간", rows[0].Remaining);
            Assert.IsFalse(rows[0].Warn);

            int warn = _data.Balance.Decisions.InboxWarnHours;
            Assert.AreEqual(12, warn);
            for (int i = 0; i < (24 - warn + 1) * SimClock.MinutesPerHour; i++) w.Tick();
            rows = DecisionPanel.InboxRows(w, _data);
            Assert.AreEqual(warn - 1 + "", rows[0].Remaining.Replace("남은 시간 ", "").Replace("시간", ""));
            Assert.IsTrue(rows[0].Warn, "기준 미만이면 빨간색");
            Assert.IsTrue(_data.Strings.Has("decision.inbox.title") && _data.Strings.Has("decision.inbox.empty"));

            var (uw, _, _, _) = Opened(urgent: true);
            Assert.AreEqual(0, DecisionPanel.InboxRows(uw, _data).Count, "urgent는 알림함에 넣지 않는다");
        }

        [Test]
        public void StoryletWithDecisionOpensRequest()
        {
            float chance = _data.Balance.Storylets.HourlyChance;
            _data.Balance.Storylets.HourlyChance = 1f;
            try
            {
                var w = NewRun.Create(_data, 92UL, "first_winter", RunPhase.Life);
                foreach (var c in w.Characters.All) c.MoodFactors.Add(new MoodFactorDef { Id = "test_joy", Value = 40 }, w.Clock.Tick);
                w.Economy.Stockpile.Food = 50;
                // 잔치에는 근거가 있어야 한다 (17.8, 2026-11-30): 기쁜 일 없이 기분만 좋으면 열지 않는다
                for (int i = 0; i < 6 * SimClock.MinutesPerHour; i++) w.Tick();
                Assert.IsFalse(w.Decisions.Items.Any(x => x.Storylet.Id == "feast_proposal"), "웨이브를 막거나 영웅이 나지 않으면 잔치는 없다");
                w.Log.Record(w.Clock.Tick, LogType.Battle, "WaveDefended", 4, w.Characters.All.Select(c => c.Id).ToArray());
                for (int i = 0; i < 6 * SimClock.MinutesPerHour && !w.Decisions.Items.Any(x => x.Storylet.Id == "feast_proposal"); i++) w.Tick();
                var d = w.Decisions.Items.FirstOrDefault(x => x.Storylet.Id == "feast_proposal");
                Assert.IsNotNull(d, "축제 제안이 결정을 연다");
                Assert.AreEqual("feast_proposal", d.Storylet.Id);
                Assert.AreEqual(Facts(w).Single(e => e.SubType == "feast_proposal").Id, d.Fact);
                foreach (var id in new[] { "quiet_kindness", "pantry_worry", "feast_proposal" })
                {
                    var s = _data.Storylets.First(x => x.Id == id);
                    string all = string.Join(" ", s.Roles.Select(r => r.Filter).Concat(s.Conditions));
                    Assert.IsTrue(all.Contains("relation(") || all.Contains("motive(") || all.Contains("daysSince("), id + ": 근거 사실이 문에 있다 (17.2 N1)");
                }
            }
            finally { _data.Balance.Storylets.HourlyChance = chance; }
        }
    }
}
