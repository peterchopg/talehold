using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class MemoryTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld(ulong seed = 61UL) => NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
        static EntryId Fact(World w) => w.Log.Record(w.Clock.Tick, LogType.Outcome, "Test", 1, null).Id;
        static MemoryBalance B => _data.Balance.Memory;

        [Test]
        public void DataHasTwentyOneTypesWithNames()
        {
            Assert.AreEqual(21, _data.Memories.Count, "03 3.12 표: MVP 16 + Overlooked(24.5, 단계 2a) + 부름 4종(24.6, 단계 3)");
            foreach (var m in _data.Memories) Assert.IsTrue(_data.Strings.Has("memory." + m.Id), m.Id);
            CollectionAssert.Contains(Validator.RequiredStringKeys(_data).ToList(), "memory.SavedBy");
        }

        [Test]
        public void CoreFlagCauseAndCap()
        {
            var w = NewWorld();
            var c = w.Characters.All.First();
            var other = w.Characters.All.Last().Id;
            Assert.Throws<System.ArgumentException>(() => c.Memories.Add(w, _data.Memory("Insulted"), other, default, B), "원인 사실이 없으면 안 된다");
            var core = c.Memories.Add(w, _data.Memory("FriendDied"), other, Fact(w), B);
            Assert.IsTrue(core.IsCore, "|감정| 70 ≥ 60");
            Assert.IsFalse(c.Memories.Add(w, _data.Memory("Insulted"), other, Fact(w), B).IsCore);
            Assert.IsTrue(c.Memories.HasCoreAbout(other));

            for (int i = 0; i < B.MaxMemories + 5; i++) c.Memories.Add(w, _data.Memory("GiftReceived"), other, Fact(w), B);
            Assert.AreEqual(B.MaxMemories, c.Memories.Items.Count(m => !m.IsCore), "일반 기억 최대 30");
            Assert.IsTrue(c.Memories.Items.Contains(core), "핵심 기억은 지우지 않는다");
            Assert.IsTrue(c.Memories.Has("Insulted"), "약한 것(선물 30)부터 지우므로 모욕(50)은 남는다");
        }

        [Test]
        public void DailyDecayUsesRaceMultiplier()
        {
            var w = NewWorld();
            var c = w.Characters.All.First();
            var other = w.Characters.All.Last().Id;
            var bad = c.Memories.Add(w, _data.Memory("Insulted"), other, Fact(w), B);
            var good = c.Memories.Add(w, _data.Memory("Comforted"), other, Fact(w), B);
            var core = c.Memories.Add(w, _data.Memory("FriendDied"), other, Fact(w), B);
            float neg = _data.Races.Find(r => r.Id == c.RaceId).NegativeMemoryDecayMultiplier;
            MemoryDecay.Run(w, _data);
            Assert.AreEqual(50f - 3f * neg, bad.Strength, 1e-4, "부정 기억은 종족 배수");
            Assert.AreEqual(40f - 3f, good.Strength, 1e-4);
            Assert.AreEqual(100f, core.Strength, "핵심 기억은 줄지 않는다");
            for (int i = 0; i < 20; i++) MemoryDecay.Run(w, _data);
            Assert.IsFalse(c.Memories.Items.Contains(good), "0이 되면 지운다");
            Assert.AreEqual(1f, _data.Races.Find(r => r.Id == "dwarf").NegativeMemoryDecayMultiplier, "드워프 기본 감쇠");
        }

        [Test]
        public void InteractionsLeaveMemoriesWithCauses()
        {
            var w = NewWorld(62UL);
            for (int i = 0; i < 15 * SimClock.MinutesPerDay; i++) w.Tick();
            var all = w.Characters.All.SelectMany(c => c.Memories.Items.Select(m => (c, m))).ToList();
            Assert.IsNotEmpty(all, "15일이면 상호작용 기억이 생긴다");
            foreach (var (c, m) in all)
            {
                Assert.IsTrue(m.Subject.HasValue && m.Subject.Value != c.Id);
                var cause = w.Log.Get(m.CauseEntry);
                if (cause != null) Assert.IsTrue(cause.Type == LogType.Interaction || cause.Type == LogType.Storylet, m.Type + " " + cause.Type); // 위로받음은 속마음 털어놓기 스토리렛에서도
            }
            Debug.Log("[memories] " + string.Join(", ", all.GroupBy(x => x.m.Type).Select(g => g.Key + " " + g.Count())));
        }

        [Test]
        public void FoughtTogetherAndFriendDied()
        {
            var w = NewWorld();
            var ids = w.Characters.All.OrderBy(c => c.Id.Value).Take(3).ToList();
            var plan = new DeploymentPlan().Add(ids[0].Id, "gate", 0).Add(ids[1].Id, "gate", 1);
            var battle = DeploymentSystem.StartBattle(w, _data, plan);
            battle.Over = true;
            battle.Outcome = BattleOutcome.Defended;
            Aftermath.Run(w, battle, _data);
            var m = ids[0].Memories.Items.Single(x => x.Type == "FoughtTogether");
            Assert.AreEqual(ids[1].Id, m.Subject);
            Assert.AreEqual("FoughtTogether", w.Log.Get(m.CauseEntry).SubType);

            w.Relations.Get(ids[2].Id, ids[0].Id).Label = "friend";
            Aftermath.Kill(w, _data, ids[0], "Death");
            var grief = ids[2].Memories.Items.Single(x => x.Type == "FriendDied");
            Assert.AreEqual(ids[0].Id, grief.Subject);
            Assert.IsTrue(grief.IsCore);
            Assert.AreEqual("Death", w.Log.Get(grief.CauseEntry).SubType);
            Assert.IsFalse(ids[1].Memories.Has("FriendDied"), "친구가 아니면 없다");
            // 친구가 죽음 기분 요인 (03 3.9, 2026-11-30): 원인 = 죽음 사실, 친구가 아니면 없다
            var sorrow = ids[2].MoodFactors.Items.Single(f => f.DefId == B.FriendDiedMoodFactor);
            Assert.AreEqual("Death", w.Log.Get(sorrow.Source).SubType);
            Assert.Less(sorrow.Value, 0);
            Assert.IsFalse(ids[1].MoodFactors.Has(B.FriendDiedMoodFactor));
        }

        [Test]
        public void FriendDiedMoodStacksPerDeadFriend()
        {
            var w = NewWorld();
            var ids = w.Characters.All.OrderBy(c => c.Id.Value).Take(3).ToList();
            w.Relations.Get(ids[2].Id, ids[0].Id).Label = "friend";
            w.Relations.Get(ids[2].Id, ids[1].Id).Label = "best_friend";
            Aftermath.Kill(w, _data, ids[0], "Death");
            Aftermath.Kill(w, _data, ids[1], "Death");
            Assert.AreEqual(2, ids[2].MoodFactors.Count(B.FriendDiedMoodFactor), "죽은 친구마다 따로 쌓인다");
            var mourning = _data.Storylets.Find(s => s.Id == "mourning");
            Assert.IsFalse(mourning.Effects.Any(e => e.Contains(".mood")), "애도는 기분을 두 번 세지 않는다");
        }

        [Test]
        public void MemoryBonusAddsUpToTwoStrongest()
        {
            var w = NewWorld();
            var c = w.Characters.All.First();
            var t = w.Characters.All.Last();
            var rescue = _data.Actions.Find(a => a.Id == "B4_Rescue");
            c.Memories.Add(w, _data.Memory("SavedBy"), t.Id, Fact(w), B);       // 15 × 1.0 (핵심)
            c.Memories.Add(w, _data.Memory("LearnedFrom"), t.Id, Fact(w), B);   // 8 × 0.5
            c.Memories.Add(w, _data.Memory("FoughtTogether"), t.Id, Fact(w), B); // 6 × 0.4
            c.Memories.Add(w, _data.Memory("Abandoned"), w.Characters.All.ElementAt(1).Id, Fact(w), B); // 다른 사람
            var bonus = DecisionSystem.MemoryBonus(_data, rescue, c, t);
            Assert.AreEqual(2, bonus.Count, "최대 2개");
            Assert.AreEqual(15f, bonus[0].Delta, 1e-4);
            Assert.AreEqual(4f, bonus[1].Delta, 1e-4);
            Assert.IsTrue(bonus.All(f => f.Kind == FactorKind.Memory && f.Ref.Type == SourceType.Memory));
            Assert.IsTrue(_data.Strings.Has(bonus[0].LabelKey));
        }

        [Test]
        public void NemesisNeedsCoreMemory()
        {
            var w = NewWorld();
            var a = w.Characters.All.First();
            var b = w.Characters.All.Last();
            var r = w.Relations.Get(a.Id, b.Id);
            r.Affinity.SetInitial(-80f);
            var system = new RelationSystem(_data);
            Assert.AreNotEqual("nemesis", system.Evaluate(r, w)?.Id, "핵심 기억이 없으면 원수가 아니다");
            a.Memories.Add(w, _data.Memory("Abandoned"), b.Id, Fact(w), B);
            Assert.AreNotEqual("nemesis", system.Evaluate(r, w)?.Id, "|−50| < 60은 핵심이 아니다");
            a.Memories.Add(w, _data.Memory("WitnessedDeath"), b.Id, Fact(w), B);
            Assert.AreEqual("nemesis", system.Evaluate(r, w)?.Id);
        }
    }
}
