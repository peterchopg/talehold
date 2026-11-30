using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class StoryletTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile).OrderBy(e => e.Id.Value);

        [Test]
        public void CoreStoryletsLoadParsed()
        {
            CollectionAssert.IsSubsetOf(new[] { "lord_arrival", "friendship_toast", "mourning", "feast_proposal" }, _data.Storylets.Select(s => s.Id).ToList());
            Assert.GreaterOrEqual(_data.Storylets.Count, 10, "W6 스토리렛 10개 이상");
            foreach (var s in _data.Storylets) Assert.IsTrue(_data.Strings.Has(s.TextKey), s.Id);
            var toast = _data.Storylets.First(s => s.Id == "friendship_toast");
            Assert.IsNotNull(toast.Roles[1].ParsedFilter);
            Assert.AreEqual(3, toast.ParsedConditions.Count, "호감 + 저녁 18~23시 (17.12)");
            Assert.AreEqual(4, toast.ParsedEffects.Count);
        }

        [Test]
        public void ValidatorCatchesBadStorylets()
        {
            var bad = new List<StoryletDef>
            {
                new StoryletDef { Id = "a", Trigger = new StoryletTriggerDef { Type = "sometimes" } },
                new StoryletDef { Id = "b", Trigger = new StoryletTriggerDef { Type = "hourly" },
                    Roles = { new StoryletRoleDef { Name = "x", Filter = "y.stress > 1" }, new StoryletRoleDef { Name = "x" } },
                    Effects = { "x.mood += 5" }, CooldownScope = "perRole:z" },
                new StoryletDef { Id = "c", Trigger = new StoryletTriggerDef { Type = "onFact" } },
            };
            var data = new GameData
            {
                Balance = _data.Balance, Skills = _data.Skills, Traits = _data.Traits, Memories = _data.Memories, Jobs = _data.Jobs,
                Languages = _data.Languages, Storylets = bad,
            };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors.Where(e => e.ToString().Contains("스토리렛")));
            foreach (var expect in new[] { "trigger.type", "알 수 없는 경로 'y.stress'", "배역 이름 'x'", "기간", "cooldownScope", "trigger.fact", "story.b" })
                StringAssert.Contains(expect, all, expect);
        }

        [Test]
        public void ScheduledFiresOnceAtTheHourWithEffects()
        {
            var w = NewRun.Create(_data, 81UL, "first_winter", RunPhase.Life);
            long nine = 9 * SimClock.MinutesPerHour;
            while (w.Clock.Tick < nine + 120) w.Tick();
            var fact = Facts(w).Single(e => e.SubType == "lord_arrival");
            Assert.AreEqual(LogType.Storylet, fact.Type);
            Assert.AreEqual(nine, fact.Tick, "1일 09:00");
            var elder = w.Characters.Get(fact.Actors[0]);
            Assert.IsTrue(elder.LoyaltyTrack.Ledger.Items.Any(x => x.Entry == fact.Id), "효과의 원인 = 사건 사실");
            StringAssert.Contains(elder.Name, _data.Strings.Get(fact.TextKey, fact.TextArgs));
            StringAssert.DoesNotContain("‹", _data.Strings.Get(fact.TextKey, fact.TextArgs));
        }

        [Test]
        public void OnFactReactsInSameTickWithTriggerCause()
        {
            var w = NewRun.Create(_data, 82UL, "first_winter", RunPhase.Life);
            var cs = w.Characters.All.OrderBy(c => c.Id.Value).ToList();
            w.Relations.Get(cs[1].Id, cs[0].Id).Label = "friend";
            Aftermath.Kill(w, _data, cs[0], "Death");
            var death = Facts(w).Single(e => e.SubType == "Death");
            w.Tick();
            var mourning = Facts(w).Single(e => e.SubType == "mourning");
            Assert.AreEqual(cs[1].Id, mourning.Actors[0], "FriendDied 기억이 있는 친구가 애도한다");
            Assert.IsTrue(mourning.Causes.Any(c => c.Entry == death.Id && c.Kind == CauseKind.Trigger), "계기 사실이 원인");
            Assert.AreEqual($"{cs[1].Name}{Talehold.Data.Text.Josa.Pick(cs[1].Name, "은/는")} {cs[0].Name}의 죽음을 애도했다.",
                _data.Strings.Get(mourning.TextKey, mourning.TextArgs));
            // 기분은 애도가 아니라 "친구가 죽음" 기분 요인이 맡는다 (03 3.9, 2026-11-30): 원인 = 죽음 사실
            Assert.IsFalse(cs[1].MoodFactors.Items.Any(f => f.DefId == "event.mourning"), "같은 슬픔을 두 번 세지 않는다");
            Assert.IsTrue(cs[1].MoodFactors.Items.Any(f => f.DefId == _data.Balance.Memory.FriendDiedMoodFactor && f.Source == death.Id));
        }

        static List<string> Sequence(ulong seed, int days)
        {
            var w = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            for (int i = 0; i < days * SimClock.MinutesPerDay; i++) w.Tick();
            return Facts(w).Where(e => e.Type == LogType.Storylet)
                .Select(e => $"{e.Tick} {e.SubType} {string.Join(",", e.Actors.Select(a => a.Value))}").ToList();
        }

        [Test]
        public void SameSeedSameStoryletSequence()
        {
            var a = Sequence(83UL, 20);
            var b = Sequence(83UL, 20);
            CollectionAssert.AreEqual(a, b, "같은 시드 → 같은 사건 순서 (5.11 단계 7)");
            Debug.Log($"[storylets] 20일 {a.Count}건: " + string.Join(" | ", a.Take(8)));
            Assert.Greater(a.Count, 0);
        }

        [Test]
        public void W6StoryletsFireInAShortRun()
        {
            var seen = new HashSet<string>();
            int decisions = 0;
            foreach (ulong seed in new ulong[] { 1, 2, 3, 4, 5 })
            {
                var w = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
                for (int i = 0; i < 15 * SimClock.MinutesPerDay; i++) w.Tick();
                foreach (var e in Facts(w).Where(e => e.Type == LogType.Storylet))
                {
                    seen.Add(e.SubType);
                    StringAssert.DoesNotContain("‹", _data.Strings.Get(e.TextKey, e.TextArgs), e.SubType);
                }
                decisions += Facts(w).Count(e => e.SubType == "ChooseDecision" || e.SubType == "DecisionExpired");
            }
            Debug.Log("[storylets] 5시드 15일: " + string.Join(", ", seen.OrderBy(x => x)) + $" · 결정 {decisions}");
            Assert.GreaterOrEqual(seen.Count, 5, "여러 종류가 실제로 일어난다");
            Assert.Greater(decisions, 0, "결정 사건이 열리고 처리된다");
        }

        [Test]
        public void EmptyRoleMeansNoEvent()
        {
            var never = new StoryletDef
            {
                Id = "never_cast", Trigger = new StoryletTriggerDef { Type = StoryletTriggers.Hourly }, Weight = 1000f,
                Roles = { new StoryletRoleDef { Name = "nobody", Filter = "false", ParsedFilter = DslParser.Parse("false") } },
            };
            var once = new StoryletDef
            {
                Id = "only_once", Trigger = new StoryletTriggerDef { Type = StoryletTriggers.Hourly }, Weight = 1000f, Once = true,
            };
            _data.Storylets.Add(never);
            _data.Storylets.Add(once);
            float chance = _data.Balance.Storylets.HourlyChance;
            _data.Balance.Storylets.HourlyChance = 1f;
            try
            {
                var w = NewRun.Create(_data, 84UL, "first_winter", RunPhase.Life);
                for (int i = 0; i < 3 * SimClock.MinutesPerDay; i++) w.Tick();
                Assert.IsFalse(Facts(w).Any(e => e.SubType == "never_cast"), "배역이 비면 발생하지 않는다 (5.11 단계 7)");
                Assert.AreEqual(1, Facts(w).Count(e => e.SubType == "only_once"), "once는 런당 한 번");
            }
            finally
            {
                _data.Storylets.Remove(never);
                _data.Storylets.Remove(once);
                _data.Balance.Storylets.HourlyChance = chance;
            }
        }

        [Test]
        public void ConditionSourcesBecomeCauses()
        {
            var w = NewRun.Create(_data, 85UL, "first_winter", RunPhase.Life);
            var cs = w.Characters.All.OrderBy(c => c.Id.Value).ToList();
            var host = cs[0];
            var guest = cs[1];
            var r = w.Relations.Get(host.Id, guest.Id);
            var reason = w.Log.Record(w.Clock.Tick, LogType.Outcome, "Bonding", 3, new[] { host.Id, guest.Id });
            r.AddAffinity(reason.Id, 80f, w.Clock.Tick);
            r.Label = "best_friend";
            foreach (var c in cs.Skip(2)) c.Status = CharacterStatus.Away; // 둘만 남긴다
            var toast = _data.Storylets.First(s => s.Id == "friendship_toast");
            float chance = _data.Balance.Storylets.HourlyChance;
            _data.Balance.Storylets.HourlyChance = 1f;
            try
            {
                while (w.Clock.MinuteOfDay != 17 * SimClock.MinutesPerHour + 59) w.Tick(); // 우정 축배는 저녁 18~23시 (17.12)
                host.MoodFactors.Add(new MoodFactorDef { Id = "test_joy", Value = 30 }, w.Clock.Tick);
                for (int i = 0; i < 2 * SimClock.MinutesPerHour + 1 && !Facts(w).Any(e => e.SubType == "friendship_toast"); i++) w.Tick();
            }
            finally { _data.Balance.Storylets.HourlyChance = chance; }
            var fact = Facts(w).FirstOrDefault(e => e.SubType == "friendship_toast");
            Assert.IsNotNull(fact, "저녁에 우정 축배가 난다");
            Assert.IsTrue(fact.Causes.Any(c => c.Entry == reason.Id && c.Kind == CauseKind.Condition), "호감을 올린 사실이 조건 원인 (경로 E)");
        }
    }
}
