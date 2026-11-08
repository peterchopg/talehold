using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>특성 변화 규칙 (03 3.10 구현 규칙, 3.19 단계 9).</summary>
    public class TraitRuleTests
    {
        static GameData _data;
        static string DataDir => Path.Combine(Application.streamingAssetsPath, "Data");

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(DataDir);
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld() => NewRun.Create(_data, 71UL, "first_winter", RunPhase.Life);
        static MemoryBalance B => _data.Balance.Memory;
        static TraitRuleSystem Rules => new TraitRuleSystem(_data);

        static Character Pick(World w) => w.Characters.All.OrderBy(c => c.Id.Value).First();
        static Character Other(World w, Character c) => w.Characters.All.OrderBy(x => x.Id.Value).First(x => x != c);

        static EntryId Fact(World w, LogType type = LogType.Battle, LogFlags flags = LogFlags.None) =>
            w.Log.Record(w.Clock.Tick, type, "Test", 3, null, null, flags).Id;

        static LogEntry LastChange(World w) => w.Log.Permanent.LastOrDefault(e => e.SubType == "TraitChanged");
        static HashSet<int> CauseIds(LogEntry e) => new HashSet<int>(e.Causes.Select(c => c.Entry.Value));

        static void Remember(World w, Character c, string type, EntryId fact, Character subject = null) =>
            c.Memories.Add(w, _data.Memory(type), (subject ?? Other(w, c)).Id, fact, B);

        [Test]
        public void FourRulesLoadWithTextAndValidatorCatchesBadIds()
        {
            Assert.GreaterOrEqual(_data.TraitRules.Count, 4, "MVP 특성 변화 규칙 4개 (3.18)");
            foreach (var r in _data.TraitRules)
            {
                Assert.IsTrue(_data.Strings.Has(r.LogKey), r.LogKey);
                if (r.Condition != null) Assert.IsNotNull(r.ParsedCondition, r.Id);
                if (r.Streak != null) Assert.IsNotNull(r.Streak.Parsed, r.Id);
            }

            var data = DataLoader.LoadAll(DataDir).Data;
            data.TraitRules.Add(new TraitRuleDef
            {
                Id = "broken", Add = "no_such_trait", Condition = "self.stat.luck >= 1",
                Evidence = { new TraitEvidenceDef { Memories = new List<string> { "NoSuchMemory" }, CauseFlag = "Lucky" } },
            });
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            var text = string.Join("\n", errors.Select(e => e.ToString()));
            StringAssert.Contains("no_such_trait", text);
            StringAssert.Contains("NoSuchMemory", text);
            StringAssert.Contains("Lucky", text);
            StringAssert.Contains("luck", text, "능력치 placeholder 검사");
            StringAssert.Contains("log.trait.broken", text, "문구 키가 필요하다");
        }

        [Test]
        public void OvercomeReplacesCowardInPlaceWithHeroicMemoriesAsCauses()
        {
            var w = NewWorld();
            var c = Pick(w);
            c.Traits.Clear();
            c.Traits.Add("coward");
            c.Traits.Add("glutton");
            c.Stats[StatId.Wil] = 12;

            var first = Fact(w, flags: LogFlags.Heroic);
            Remember(w, c, "Saved", first);
            Remember(w, c, "Saved", Fact(w)); // Heroic 표시가 없으면 증거가 아니다
            Rules.Run(w);
            Assert.AreEqual("coward", c.CoreTrait, "Heroic 구원 기억 1개로는 부족하다");

            var second = Fact(w, flags: LogFlags.Heroic);
            Remember(w, c, "Saved", second);
            c.Stats[StatId.Wil] = 9;
            Rules.Run(w);
            Assert.AreEqual("coward", c.CoreTrait, "의지 10 미만");

            c.Stats[StatId.Wil] = 10;
            Rules.Run(w);
            Assert.AreEqual("overcomer", c.CoreTrait, "같은 자리(핵심 특성)로 교체");
            Assert.IsFalse(c.HasTrait("coward"));
            Assert.AreEqual(2, c.Traits.Count);
            var change = LastChange(w);
            Assert.IsNotNull(change);
            Assert.AreEqual(LogType.Threshold, change.Type);
            CollectionAssert.AreEqual(new[] { c.Id }, change.Actors);
            Assert.AreEqual("log.trait.overcome", change.TextKey);
            CollectionAssert.AreEquivalent(new[] { first.Value, second.Value }, CauseIds(change), "원인 = 그 기억들의 사실");
            Assert.IsTrue(change.Causes.All(x => x.Kind == CauseKind.Condition));

            int count = w.Log.Permanent.Count(e => e.SubType == "TraitChanged");
            Rules.Run(w);
            Assert.AreEqual(count, w.Log.Permanent.Count(e => e.SubType == "TraitChanged"), "이미 바뀐 뒤에는 다시 일어나지 않는다");
        }

        [Test]
        public void TraumaFromRecentFriendDeathsThenHealingByComfort()
        {
            var w = NewWorld();
            var c = Pick(w);
            c.Traits.Clear();
            c.Traits.Add("glutton");
            var d1 = Fact(w, LogType.Death);
            Remember(w, c, "FriendDied", d1);
            Rules.Run(w);
            Assert.IsFalse(c.HasTrait("war_trauma"), "친구 죽음 1번으로는 아니다");
            var d2 = Fact(w, LogType.Death);
            Remember(w, c, "FriendDied", d2);
            Rules.Run(w);
            Assert.AreEqual("war_trauma", c.Traits.Last(), "끝에 더한다");
            CollectionAssert.AreEquivalent(new[] { d1.Value, d2.Value }, CauseIds(LastChange(w)), "원인 = 사망 사실들");

            var comforts = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                var f = Fact(w, LogType.Interaction);
                comforts.Add(f.Value);
                Remember(w, c, "Comforted", f);
                if (i < 3)
                {
                    Rules.Run(w);
                    Assert.IsTrue(c.HasTrait("war_trauma"), $"위로 {i + 1}번");
                }
            }
            Rules.Run(w);
            Assert.IsFalse(c.HasTrait("war_trauma"), "위로 4번 → 치유");
            var heal = LastChange(w);
            Assert.AreEqual("log.trait.healing", heal.TextKey);
            CollectionAssert.AreEquivalent(comforts, CauseIds(heal));
        }

        [Test]
        public void SameEvidenceDoesNotReapplyAfterHealing()
        {
            var w = NewWorld();
            var c = Pick(w);
            c.Traits.Clear();
            c.Traits.Add("glutton");
            Remember(w, c, "FriendDied", Fact(w, LogType.Death));
            Remember(w, c, "FriendDied", Fact(w, LogType.Death));
            Rules.Run(w);
            Assert.IsTrue(c.HasTrait("war_trauma"));
            for (int i = 0; i < 4; i++) Remember(w, c, "Comforted", Fact(w, LogType.Interaction));
            Rules.Run(w);
            Assert.IsFalse(c.HasTrait("war_trauma"), "치유");

            int changes = w.Log.Permanent.Count(e => e.SubType == "TraitChanged");
            for (int day = 0; day < 3; day++) Rules.Run(w);
            Assert.IsFalse(c.HasTrait("war_trauma"), "같은 친구 죽음 2건으로는 다시 생기지 않는다 (200시드 조사의 반복)");
            Assert.AreEqual(changes, w.Log.Permanent.Count(e => e.SubType == "TraitChanged"));

            var d3 = Fact(w, LogType.Death);
            var d4 = Fact(w, LogType.Death);
            Remember(w, c, "FriendDied", d3);
            Remember(w, c, "FriendDied", d4);
            Rules.Run(w);
            Assert.IsTrue(c.HasTrait("war_trauma"), "새 죽음이면 다시");
            CollectionAssert.AreEquivalent(new[] { d3.Value, d4.Value }, CauseIds(LastChange(w)), "원인은 새 증거");
            Rules.Run(w);
            Assert.IsTrue(c.HasTrait("war_trauma"), "이미 쓴 위로 4번으로는 다시 치유되지 않는다");
        }

        [Test]
        public void OldFriendDeathsDoNotCountForTrauma()
        {
            var w = NewWorld();
            var c = Pick(w);
            Remember(w, c, "FriendDied", Fact(w, LogType.Death));
            while (w.Clock.Day < 4) w.Tick(); // 매일 검사도 함께 돈다
            Remember(w, c, "FriendDied", Fact(w, LogType.Death));
            Rules.Run(w);
            Assert.IsFalse(c.HasTrait("war_trauma"), "2일 창 밖의 사망은 같은 웨이브가 아니다");
        }

        [Test]
        public void CynicismNeedsFiveLowLoyaltyDaysAndNegativeDecisions()
        {
            var w = NewWorld();
            var c = Pick(w);
            c.Traits.Remove("cynic");
            var commands = new List<int>();
            for (int i = 0; i < 3; i++)
            {
                var f = Fact(w, LogType.Command);
                commands.Add(f.Value);
                c.LoyaltyTrack.Change(f, -10f - i, w.Clock.Tick);
            }
            c.LoyaltyTrack.Change(Fact(w, LogType.Outcome), -100f, w.Clock.Tick); // Command가 아닌 항목은 증거가 아니다
            Assert.Less(c.Loyalty, 20f);

            for (int day = 1; day <= 4; day++)
            {
                Rules.Run(w);
                Assert.IsFalse(c.HasTrait("cynic"), $"{day}일째");
                Assert.AreEqual(day, c.TraitStreaks["cynicism"]);
            }
            Rules.Run(w);
            Assert.IsTrue(c.HasTrait("cynic"), "5일 연속");
            Assert.IsFalse(c.TraitStreaks.ContainsKey("cynicism"));
            CollectionAssert.AreEquivalent(commands, CauseIds(LastChange(w)), "원인 = 충성 장부의 Command 사실");
        }

        [Test]
        public void StreakResetsWhenConditionBreaks()
        {
            var w = NewWorld();
            var c = Pick(w);
            c.Traits.Remove("cynic");
            c.LoyaltyTrack.Change(Fact(w, LogType.Command), -100f, w.Clock.Tick);
            Rules.Run(w);
            Rules.Run(w);
            Assert.AreEqual(2, c.TraitStreaks["cynicism"]);
            c.LoyaltyTrack.Change(Fact(w, LogType.Command), 50f, w.Clock.Tick);
            Rules.Run(w);
            Assert.IsFalse(c.TraitStreaks.ContainsKey("cynicism"), "조건이 깨지면 0");
        }
    }
}
