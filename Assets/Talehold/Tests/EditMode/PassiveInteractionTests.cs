using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class PassiveInteractionTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static JobDef SkilledJob() => _data.Jobs.First(j => j.Workplace != null && j.Skill != null && j.Output != null);

        /// <summary>n명이 같은 직무로 작업장에서 일하는 중(정시 직전이 아니라 정시 틱에서 시스템을 직접 부른다).</summary>
        static (World w, List<Character> p, PassiveInteractionSystem sys, InteractionSystem inter) Workers(int n, string jobId = null)
        {
            var w = new World(1UL, 8 * SimClock.MinutesPerHour, RunPhase.Life, _data.Balance.Log);
            var people = new List<Character>();
            for (int i = 0; i < n; i++)
            {
                var c = new Character(w.Ids.NextCharacter(), "t", "W" + i, "human", "adult", _data.Balance.Log);
                for (int s = 0; s < StatBlock.Count; s++) c.Stats[(StatId)s] = 10;
                c.JobId = jobId ?? SkilledJob().Id;
                c.Activity = Activity.Working;
                c.Position = new Tile(10 + i, 10);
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
            var inter = new InteractionSystem(_data, rel);
            return (w, people, new PassiveInteractionSystem(_data, inter), inter);
        }

        static List<LogEntry> Interactions(World w) =>
            w.Log.Volatile.Concat(w.Log.Permanent).Where(e => e.Type == LogType.Interaction).ToList();

        [Test]
        public void OnlyCoWorkersAtSameWorkplaceCountHours()
        {
            var (w, p, sys, _) = Workers(3);
            p[2].Activity = Activity.Resting;
            for (int h = 0; h < 4; h++) sys.Tick(w);
            Assert.AreEqual(4, w.Interactions.HoursWorkedNear(p[0].Id, p[1].Id), "함께 일한 시간 +1/시간");
            Assert.AreEqual(0, w.Interactions.HoursWorkedNear(p[0].Id, p[2].Id), "쉬는 사람은 세지 않음");
        }

        [Test]
        public void DifferentWorkplacesDoNotPair()
        {
            var other = _data.Jobs.First(j => j.Workplace != null && j.Workplace != SkilledJob().Workplace);
            var (w, p, sys, _) = Workers(2);
            p[1].JobId = other.Id;
            sys.Tick(w);
            Assert.AreEqual(0, w.Interactions.HoursWorkedNear(p[0].Id, p[1].Id));
        }

        [Test]
        public void ChatHappensAtRoughlyChatChanceAndRestoresSocial()
        {
            var (w, p, sys, _) = Workers(2);
            int hours = 0, chats = 0;
            for (int i = 0; i < 400; i++)
            {
                int before = Interactions(w).Count(e => e.SubType == InteractionIds.Chat);
                w.Interactions.ResetDay();
                sys.Tick(w);
                hours++;
                if (Interactions(w).Count(e => e.SubType == InteractionIds.Chat) > before) chats++;
            }
            float rate = chats / (float)hours;
            Assert.AreEqual(_data.Balance.Passive.ChatChance, rate, 0.08f, "잡담 확률");
            Assert.AreEqual(Character.NeedMax, p[0].Need(NeedIds.Social), 1e-3, "잡담마다 사교 회복");
        }

        [Test]
        public void TeachNeedsSkillGapAndRaisesLearnersRespect()
        {
            var job = SkilledJob();
            var (w, p, sys, _) = Workers(2, job.Id);
            p[0].Skills.Add(new SkillState(job.Skill, _data.Balance.Passive.TeachSkillGap + 1));
            for (int i = 0; i < 200; i++) { w.Interactions.ResetDay(); sys.Tick(w); }

            var teach = Interactions(w).Where(e => e.SubType == InteractionIds.PassiveTeach).ToList();
            Assert.Greater(teach.Count, 0, "기술 차이가 있으면 가르친다");
            Assert.IsTrue(teach.All(e => e.Actors[0] == p[0].Id), "기술이 높은 쪽이 가르친다");
            Assert.Greater(w.Relations.Get(p[1].Id, p[0].Id).Respect.Value, 10f, "배우는 쪽 → 가르치는 쪽 존경 상승");
            Assert.AreEqual(10f, w.Relations.Get(p[0].Id, p[1].Id).Respect.Value, "가르치는 쪽은 그대로");

            var (w2, _, sys2, _) = Workers(2, job.Id);
            for (int i = 0; i < 200; i++) { w2.Interactions.ResetDay(); sys2.Tick(w2); }
            Assert.IsFalse(Interactions(w2).Any(e => e.SubType == InteractionIds.PassiveTeach), "차이가 없으면 가르치지 않는다");
        }

        [Test]
        public void FrictionOnlyWhenSomeoneDislikes()
        {
            var (w, p, sys, _) = Workers(2);
            for (int i = 0; i < 200; i++) { w.Interactions.ResetDay(); sys.Tick(w); }
            Assert.IsFalse(Interactions(w).Any(e => e.SubType == InteractionIds.Friction), "호감 0이면 마찰 없음");

            var (w2, p2, sys2, _) = Workers(2);
            var f = w2.Log.Record(0, LogType.Interaction, "seed", 1, null);
            w2.Relations.Get(p2[1].Id, p2[0].Id).AddAffinity(f.Id, -60f, 0);
            for (int i = 0; i < 100; i++) { w2.Interactions.ResetDay(); sys2.Tick(w2); }
            var friction = Interactions(w2).Where(e => e.SubType == InteractionIds.Friction).ToList();
            Assert.Greater(friction.Count, 0);
            Assert.IsTrue(friction.All(e => e.Actors[0] == p2[1].Id), "싫어하는 쪽이 마찰을 일으킨다");
        }

        [Test]
        public void RespectsDailyPairCap()
        {
            var (w, p, sys, _) = Workers(2);
            for (int i = 0; i < 100; i++) sys.Tick(w);
            Assert.AreEqual(_data.Balance.Interactions.DailyPairCap, w.Interactions.Today(p[0].Id, p[1].Id), "하루 상한까지만");
            Assert.AreEqual(100, w.Interactions.HoursWorkedNear(p[0].Id, p[1].Id), "함께 일한 시간은 상한과 무관");
        }

        [Test]
        public void CollaborationFactorNeedsMutualDislike()
        {
            var (w, p, sys, _) = Workers(2);
            var f = w.Log.Record(0, LogType.Interaction, "seed", 1, null);
            Assert.AreEqual(1f, sys.CollaborationFactor(w, p[0]));
            w.Relations.Get(p[0].Id, p[1].Id).AddAffinity(f.Id, -30f, 0);
            Assert.AreEqual(1f, sys.CollaborationFactor(w, p[0]), "한쪽만 싫어하면 1");
            w.Relations.Get(p[1].Id, p[0].Id).AddAffinity(f.Id, -30f, 0);
            Assert.AreEqual(_data.Balance.Passive.CollaborationBadFactor, sys.CollaborationFactor(w, p[0]));
            p[1].Activity = Activity.Resting;
            Assert.AreEqual(1f, sys.CollaborationFactor(w, p[0]), "상대가 지금 함께 일하지 않으면 1");

            p[1].Activity = Activity.Working;
            var job = _data.Jobs.First(j => j.Id == p[0].JobId);
            float withCollab = new ProductionSystem(_data, sys).RatePerHour(w, p[0], job);
            float without = new ProductionSystem(_data).RatePerHour(w, p[0], job);
            Assert.AreEqual(without * _data.Balance.Passive.CollaborationBadFactor, withCollab, 1e-4, "생산 효율에 곱한다");
        }

        [Test]
        public void Run_WorkplaceChatsHappenAndAreDeterministic()
        {
            var world = NewRun.Create(_data, 6UL, "first_winter", RunPhase.Life);
            for (int i = 0; i < 2 * SimClock.MinutesPerDay; i++) world.Tick();
            Assert.IsTrue(world.Interactions.WorkedNear.Any(kv => kv.Value > 0), "함께 일한 시간이 쌓인다");

            var again = NewRun.Create(_data, 6UL, "first_winter", RunPhase.Life);
            for (int i = 0; i < 2 * SimClock.MinutesPerDay; i++) again.Tick();
            Assert.AreEqual(StateHasher.HashText(world), StateHasher.HashText(again));
        }

        [Test]
        public void Validator_CatchesBadPassiveBalance()
        {
            var original = _data.Balance.Passive;
            _data.Balance.Passive = new PassiveBalance { ChatChance = 0.8f, TeachSkillGap = 0 };
            var errors = new List<DataError>();
            try
            {
                var data = new GameData
                {
                    Balance = _data.Balance, Traits = _data.Traits, MoodFactors = _data.MoodFactors, Skills = _data.Skills,
                    Interactions = _data.Interactions.Where(x => x.Id != InteractionIds.Friction).ToList(),
                };
                Validator.Validate(data, errors);
            }
            finally { _data.Balance.Passive = original; }
            string all = string.Join("\n", errors);
            StringAssert.Contains("friction", all);
            StringAssert.Contains("합이 1 이하", all);
            StringAssert.Contains("teachSkillGap", all);
        }
    }
}
