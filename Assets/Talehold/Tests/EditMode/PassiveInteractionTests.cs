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

        /// <summary>수동 잡담·가르침·마찰을 끄고 함께 일하는 시간만 본다.</summary>
        static void WithoutPassiveRolls(System.Action body)
        {
            var b = _data.Balance.Passive;
            float chat = b.ChatChance, teach = b.TeachChance, friction = b.FrictionChance;
            b.ChatChance = b.TeachChance = b.FrictionChance = 0f;
            try { body(); }
            finally { b.ChatChance = chat; b.TeachChance = teach; b.FrictionChance = friction; }
        }

        static int TrustFacts(World w) =>
            w.Log.Volatile.Concat(w.Log.Permanent).Count(e => e.SubType == PassiveInteractionSystem.WorkedTogetherTrust);

        [Test]
        public void Chances_FollowRelationsNotFixedOdds()
        {
            // 원인이 이끄는 확률 (05 5.4, 2026-11-30)
            var (w, p, sys, _) = Workers(2);
            var b = _data.Balance.Passive;
            var (chat0, teach0, friction0) = sys.Chances(w, p[0], p[1]);
            Assert.AreEqual(b.ChatChance, chat0, 1e-5, "관계가 없으면 기준 확률");
            Assert.AreEqual(0f, teach0, "기술 차이가 없으면 가르침 없음");
            Assert.AreEqual(0f, friction0, "근거가 없으면 마찰 없음");

            w.Relations.Get(p[0].Id, p[1].Id).Affinity.SetInitial(60f);
            w.Relations.Get(p[1].Id, p[0].Id).Affinity.SetInitial(60f);
            Assert.Greater(sys.Chances(w, p[0], p[1]).chat, chat0, "사이가 좋으면 더 말을 나눈다");

            w.Relations.Get(p[0].Id, p[1].Id).Affinity.SetInitial(-40f);
            w.Relations.Get(p[1].Id, p[0].Id).Affinity.SetInitial(-40f);
            var bad = sys.Chances(w, p[0], p[1]);
            Assert.Less(bad.chat, chat0, "사이가 나쁘면 덜 나눈다");
            Assert.AreEqual(b.FrictionChance, bad.friction, 1e-5, "앙금이 없으면 마찰은 기준 확률");
        }

        [Test]
        public void PassiveOutcomes_PointToThePlacementCommand()
        {
            // 원인 = 같은 곳에 둔 직무 배치 명령 (05 5.4, 2026-11-30)
            var (w, p, sys, _) = Workers(2);
            var order = w.Log.Record(w.Clock.Tick, LogType.Command, "AssignJob", 3, new[] { p[1].Id });
            Talehold.Sim.Economy.JobAssignment.Change(w, _data, p[1], p[1].JobId, order.Id);
            p[1].Activity = Activity.Working; // 배치 뒤 다시 일하는 중
            var pb = _data.Balance.Passive;
            float chat = pb.ChatChance;
            pb.ChatChance = 1f;
            try
            {
                w.Interactions.ResetDay();
                sys.Tick(w);
            }
            finally { pb.ChatChance = chat; }
            var talk = Interactions(w).Last(e => e.SubType == InteractionIds.Chat);
            Assert.IsTrue(talk.Causes.Any(c => c.Entry == order.Id), "함께 일하다 생긴 잡담의 원인은 그 배치 명령");
        }

        [Test]
        public void WorkingTogether_BuildsTrustEverySixHours()
        {
            WithoutPassiveRolls(() =>
            {
                var (w, p, sys, _) = Workers(2);
                int every = _data.Balance.Passive.TrustEveryHours;
                for (int h = 0; h < every - 1; h++) sys.Tick(w);
                Assert.AreEqual(0, TrustFacts(w));
                Assert.AreEqual(10f, w.Relations.Get(p[0].Id, p[1].Id).Trust.Value, 1e-4);
                sys.Tick(w);
                Assert.AreEqual(1, TrustFacts(w), "함께 일한 6시간마다 사실 하나 (05 5.4)");
                Assert.AreEqual(10f + _data.Balance.Passive.TrustDelta, w.Relations.Get(p[0].Id, p[1].Id).Trust.Value, 1e-4);
                Assert.AreEqual(10f + _data.Balance.Passive.TrustDelta, w.Relations.Get(p[1].Id, p[0].Id).Trust.Value, 1e-4);
            });
        }

        [Test]
        public void WorkingTogether_NoTrustTowardSomeoneYouDislike_AndKindTrustFaster()
        {
            WithoutPassiveRolls(() =>
            {
                var (w, p, sys, _) = Workers(2);
                p[1].Traits.Add("kind");
                w.Relations.Get(p[0].Id, p[1].Id).Affinity.SetInitial(-15f);
                for (int h = 0; h < _data.Balance.Passive.TrustEveryHours; h++) sys.Tick(w);
                Assert.AreEqual(10f, w.Relations.Get(p[0].Id, p[1].Id).Trust.Value, 1e-4, "싫어하는 상대는 믿게 되지 않는다");
                float kind = _data.Balance.Passive.TrustTraitMultipliers["kind"];
                Assert.AreEqual(10f + _data.Balance.Passive.TrustDelta * kind, w.Relations.Get(p[1].Id, p[0].Id).Trust.Value, 1e-4, "다정한 사람은 빨리 믿는다");
            });
        }

        static int SocialIdx() => NeedIds.All.ToList().IndexOf(NeedIds.Social);

        static void SetSocial(IEnumerable<Character> people, float v)
        {
            foreach (var c in people) c.Needs[SocialIdx()] = v;
        }

        [Test]
        public void FriendCompany_FillsSocialPerFriendAtWork_OnlyFromOwnLabel()
        {
            WithoutPassiveRolls(() =>
            {
                var (w, p, sys, _) = Workers(3);
                SetSocial(p, 50f);
                foreach (var r in w.Relations.All) { r.Label = null; r.Affinity.SetInitial(-5f); } // 아는 사이 몫을 빼고 친구만 본다
                w.Relations.Get(p[0].Id, p[1].Id).Label = "friend";
                w.Relations.Get(p[0].Id, p[2].Id).Label = "best_friend";
                w.Relations.Get(p[1].Id, p[0].Id).Label = "friend";
                w.Relations.Get(p[2].Id, p[0].Id).Label = "awkward";
                int facts = w.Log.Volatile.Count + w.Log.Permanent.Count;
                sys.Tick(w);
                float per = _data.Balance.Passive.CompanySocialPerFriend;
                Assert.AreEqual(50f + 2 * per, p[0].Need(NeedIds.Social), 1e-4, "곁의 친구 2명 (05 5.4)");
                Assert.AreEqual(50f + per, p[1].Need(NeedIds.Social), 1e-4, "자기→상대 라벨로 센다");
                Assert.AreEqual(50f, p[2].Need(NeedIds.Social), 1e-4, "어색한 사이는 곁에 있어도 차지 않는다");
                Assert.AreEqual(facts, w.Log.Volatile.Count + w.Log.Permanent.Count, "말을 걸지 않으니 사실이 없다");
            });
        }

        [Test]
        public void FriendCompany_AcquaintancesYouDoNotDislikeFillALittle()
        {
            WithoutPassiveRolls(() =>
            {
                var (w, p, sys, _) = Workers(3);
                SetSocial(p, 50f);
                foreach (var r in w.Relations.All) r.Label = null;
                w.Relations.Get(p[0].Id, p[1].Id).Affinity.SetInitial(0f);
                w.Relations.Get(p[0].Id, p[2].Id).Affinity.SetInitial(-1f);
                w.Relations.Get(p[1].Id, p[0].Id).Affinity.SetInitial(-1f);
                w.Relations.Get(p[1].Id, p[2].Id).Affinity.SetInitial(-1f);
                sys.Tick(w);
                Assert.AreEqual(50f + _data.Balance.Passive.CompanySocialPerAcquaintance, p[0].Need(NeedIds.Social), 1e-4,
                    "싫어하지 않는 아는 사이 1명 (호감 0 이상), 호감 −1인 상대는 세지 않는다 (05 5.4)");
                Assert.AreEqual(50f, p[1].Need(NeedIds.Social), 1e-4, "곁의 모두를 조금이라도 싫어하면 차지 않는다");
            });
        }

        static Talehold.Sim.AI.ActionState Doing(string place, string activity, World w) =>
            new Talehold.Sim.AI.ActionState(_data.Actions.First(a => a.Exec?.Place == place && a.Exec.Activity == activity), w.Clock.Tick);

        [Test]
        public void FriendCompany_SameSpaceCountsWhateverYouDo_FarApartInsideIsFine()
        {
            WithoutPassiveRolls(() =>
            {
                var (w, p, sys, _) = Workers(3, "cook");
                SetSocial(p, 50f);
                foreach (var r in w.Relations.All) { r.Label = null; r.Affinity.SetInitial(0f); }
                p[0].Position = new Tile(10, 10); // 식당에서 일하는 요리사
                p[1].JobId = JobKinds.None; p[1].Activity = Activity.Eating; p[1].Position = new Tile(30, 10);
                p[1].Action = Doing("canteen", "Eating", w); // 식당에서 먹는 손님, 20칸 떨어져 있다
                p[2].JobId = JobKinds.None; p[2].Activity = Activity.Resting; p[2].Position = new Tile(11, 10);
                p[2].Action = Doing("tavern", "Resting", w); // 바로 옆 칸이지만 선술집 행동
                sys.Tick(w);
                float acq = _data.Balance.Passive.CompanySocialPerAcquaintance;
                Assert.AreEqual(50f + acq, p[0].Need(NeedIds.Social), 1e-4, "같은 공간(식당)이면 멀어도 곁 (05 5.4)");
                Assert.AreEqual(50f + acq, p[1].Need(NeedIds.Social), 1e-4, "손님도 일하는 사람 곁에 있다");
                Assert.AreEqual(50f, p[2].Need(NeedIds.Social), 1e-4, "공간이 다르면 칸이 가까워도 곁이 아니다");
            });
        }

        [Test]
        public void FriendCompany_WalkingUsesTileDistance_OnlyOnDuty()
        {
            WithoutPassiveRolls(() =>
            {
                var (w, p, sys, _) = Workers(3);
                SetSocial(p, 50f);
                foreach (var r in w.Relations.All) { r.Label = null; r.Affinity.SetInitial(0f); }
                p[0].Position = new Tile(10, 10);
                p[1].Activity = Activity.Idle; p[1].Position = new Tile(12, 10); // 일감 사이를 걷는 중
                p[1].Move.Set(new List<Tile> { new Tile(13, 10) });
                p[1].Action = Doing(ExecPlaces.Workplace, "Working", w);
                p[2].Activity = Activity.Idle; p[2].Position = new Tile(11, 10); // 지나가는 사람
                p[2].Move.Set(new List<Tile> { new Tile(13, 10) });
                p[2].Action = Doing("tavern", "Resting", w);
                sys.Tick(w);
                float acq = _data.Balance.Passive.CompanySocialPerAcquaintance;
                Assert.AreEqual(50f + acq, p[0].Need(NeedIds.Social), 1e-4, "걷는 동료는 칸 거리로, 지나가는 사람은 세지 않는다");
                Assert.AreEqual(50f + acq, p[1].Need(NeedIds.Social), 1e-4);
                Assert.AreEqual(50f, p[2].Need(NeedIds.Social), 1e-4);
            });
        }

        [Test]
        public void FriendCompany_IsCapped()
        {
            WithoutPassiveRolls(() =>
            {
                var (w, p, sys, _) = Workers(6);
                SetSocial(p, 50f);
                foreach (var r in w.Relations.All) r.Label = null;
                for (int i = 1; i < p.Count; i++) w.Relations.Get(p[0].Id, p[i].Id).Label = "friend";
                sys.Tick(w);
                Assert.AreEqual(50f + _data.Balance.Passive.CompanySocialMax, p[0].Need(NeedIds.Social), 1e-4, "친구 5명이어도 최대치");
            });
        }

        [Test]
        public void FriendCompany_NoSpaceUsesTileDistance_SleepersDoNotCount()
        {
            WithoutPassiveRolls(() =>
            {
                var (w, p, sys, _) = Workers(4);
                SetSocial(p, 50f);
                foreach (var r in w.Relations.All) r.Label = "friend";
                p[0].Activity = Activity.Resting; p[0].Position = new Tile(10, 10);
                p[1].Activity = Activity.Resting; p[1].Position = new Tile(12, 10);
                p[2].Activity = Activity.Resting; p[2].Position = new Tile(40, 10);
                p[3].Activity = Activity.Sleeping; p[3].Position = new Tile(11, 10);
                sys.Tick(w);
                float per = _data.Balance.Passive.CompanySocialPerFriend;
                Assert.AreEqual(50f + per, p[0].Need(NeedIds.Social), 1e-4, "가까이서 함께 쉬는 친구 1명");
                Assert.AreEqual(50f, p[2].Need(NeedIds.Social), 1e-4, "멀리서 쉬면 곁이 아니다");
                Assert.AreEqual(50f, p[3].Need(NeedIds.Social), 1e-4, "자는 사람은 곁 판정에 들지 않는다");
            });
        }

        [Test]
        public void WalkingBetweenTasksOnDuty_StillWorksTogether()
        {
            WithoutPassiveRolls(() =>
            {
                var (w, p, sys, _) = Workers(3);
                var duty = _data.Actions.First(a => a.Exec?.Place == ExecPlaces.Workplace && a.Exec.Activity == "Working");
                var offDuty = _data.Actions.First(a => a.Exec?.Place != ExecPlaces.Workplace && a.Exec?.Activity == "Resting");
                p[1].Activity = Activity.Idle; // 다음 일감으로 걷는 중 (도착 전에는 Idle)
                p[1].Move.Set(new List<Tile> { new Tile(30, 10) });
                p[1].Action = new Talehold.Sim.AI.ActionState(duty, w.Clock.Tick);
                p[2].Activity = Activity.Idle;
                p[2].Move.Set(new List<Tile> { new Tile(30, 10) });
                p[2].Action = new Talehold.Sim.AI.ActionState(offDuty, w.Clock.Tick);
                Assert.IsTrue(p[1].Move.Moving);
                sys.Tick(w);
                Assert.AreEqual(1, w.Interactions.HoursWorkedNear(p[0].Id, p[1].Id), "직무 행동 중이면 일감 사이를 걸어도 함께 일한다 (05 5.4)");
                Assert.AreEqual(0, w.Interactions.HoursWorkedNear(p[0].Id, p[2].Id), "직무가 아닌 행동으로 걷는 사람은 아니다");
            });
        }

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
            var pb = _data.Balance.Passive;
            float weight = pb.ChatAffinityWeight;
            pb.ChatAffinityWeight = 0f; // 기준 확률만 본다 (관계 보정은 Chances_FollowRelationsNotFixedOdds)
            try
            {
            for (int i = 0; i < 400; i++)
            {
                int before = Interactions(w).Count(e => e.SubType == InteractionIds.Chat);
                w.Interactions.ResetDay();
                sys.Tick(w);
                hours++;
                if (Interactions(w).Count(e => e.SubType == InteractionIds.Chat) > before) chats++;
            }
            }
            finally { pb.ChatAffinityWeight = weight; }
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
            Assert.AreEqual(1f - _data.Balance.Passive.CollaborationBadPenalty, sys.CollaborationFactor(w, p[0]), 1e-4f);
            p[1].Activity = Activity.Resting;
            Assert.AreEqual(1f, sys.CollaborationFactor(w, p[0]), "상대가 지금 함께 일하지 않으면 1");

            p[1].Activity = Activity.Working;
            var job = _data.Jobs.First(j => j.Id == p[0].JobId);
            float withCollab = new ProductionSystem(_data, sys).RatePerHour(w, p[0], job);
            float without = new ProductionSystem(_data).RatePerHour(w, p[0], job);
            Assert.AreEqual(without * (1f - _data.Balance.Passive.CollaborationBadPenalty), withCollab, 1e-4, "생산 효율에 곱한다");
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
        public void OutdoorShift_SameArea_CountsAsWorkingTogether()
        {
            // 채집꾼의 직무 행동은 시작 즉시 성 밖 채집 근무로 넘어가 끝난 상태가 된다. 그 근무 중에는 구역이 일터다:
            // 같은 구역으로 나간 사람끼리 함께 일한 시간이 쌓인다 (05 5.4 구현 2026-12-05).
            var world = NewRun.Create(_data, 6UL, "first_winter", RunPhase.Life);
            Assert.IsNotNull(world.Outdoor);
            var sys = new PassiveInteractionSystem(_data, new InteractionSystem(_data, new RelationSystem(_data)));
            Character a = null, b = null;
            for (int i = 0; i < 2 * SimClock.MinutesPerDay && b == null; i++)
            {
                world.Tick();
                var outside = world.Characters.Present().Where(c => c.Status == CharacterStatus.Active && world.Outdoor.WorkOf(c.Id)?.AreaId != null)
                    .OrderBy(c => c.Id.Value).ToList();
                a = outside.FirstOrDefault(c => outside.Any(o => o != c && world.Outdoor.WorkOf(o.Id).AreaId == world.Outdoor.WorkOf(c.Id).AreaId));
                b = a == null ? null : outside.First(o => o != a && world.Outdoor.WorkOf(o.Id).AreaId == world.Outdoor.WorkOf(a.Id).AreaId);
            }
            Assert.IsNotNull(b, "이틀 안에 두 사람이 같은 구역으로 성 밖 채집을 나간다");
            string area = world.Outdoor.WorkOf(a.Id).AreaId;
            Assert.AreEqual(area, sys.WorkplaceOf(world, a), "성 밖 채집 근무 중에는 구역이 일터다");
            Assert.AreEqual(area, sys.WorkplaceOf(world, b));
            Assert.AreNotEqual(_data.Job(a.JobId).Workplace, sys.WorkplaceOf(world, a), "시설에 남아 일하는 사람과는 같은 일터가 아니다");
            Assert.IsNull(sys.SpaceOf(world, a), "성 밖에는 시설 공간이 없어 곁은 칸 거리로 본다");

            var before = world.Interactions.HoursWorkedNear(a.Id, b.Id);
            sys.Tick(world);
            Assert.AreEqual(before + 1, world.Interactions.HoursWorkedNear(a.Id, b.Id), "같은 구역의 한 시간은 함께 일한 한 시간이다");
        }

        [Test]
        public void Validator_CatchesBadPassiveBalance()
        {
            var original = _data.Balance.Passive;
            _data.Balance.Passive = new PassiveBalance { ChatChance = 0.9f, TeachSkillGap = 0 };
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
            [Test]
        public void Collaboration_FriendsTrustAndReconciliationRaiseIt()
        {
            var (w, p, sys, _) = Workers(3);
            var b = _data.Balance.Passive;
            var f = w.Log.Record(0, LogType.Interaction, "seed", 1, null);
            Assert.AreEqual(1f, sys.CollaborationFactor(w, p[0]), "보통 사이면 1");
            foreach (var o in new[] { p[1], p[2] })
            {
                w.Relations.Get(p[0].Id, o.Id).AddAffinity(f.Id, 40f, 0);
                w.Relations.Get(o.Id, p[0].Id).AddAffinity(f.Id, 40f, 0);
            }
            Assert.AreEqual(1f + 2 * b.CollaborationGoodBonus, sys.CollaborationFactor(w, p[0]), 1e-4f, "친한 사람이 둘이면 몫이 쌓인다");
            w.Relations.Get(p[0].Id, p[1].Id).AddTrust(f.Id, 30f, 0);
            w.Relations.Get(p[1].Id, p[0].Id).AddTrust(f.Id, 30f, 0);
            Assert.AreEqual(1f + 2 * b.CollaborationGoodBonus + b.CollaborationTrustBonus, sys.CollaborationFactor(w, p[0]), 1e-4f, "서로 믿으면 더");
            var mem = _data.Memories.First(m => m.Id == b.CollaborationReconciledMemory);
            p[0].Memories.Add(w, mem, p[2].Id, f.Id, _data.Balance.Memory);
            Assert.AreEqual(b.CollaborationMax, sys.CollaborationFactor(w, p[0]), 1e-4f, "화해까지 더하면 상한에서 멈춘다");
        }

        [Test]
        public void Fatigue_LowersProduction()
        {
            var c = new Character(new CharacterId(1), "t", "F", "human", "adult", _data.Balance.Log);
            var prod = _data.Economy.Production;
            c.Fatigue = prod.FatigueFrom - 1f;
            Assert.AreEqual(1f, ProductionSystem.FatigueFactor(prod, c));
            c.Fatigue = prod.FatigueFrom;
            Assert.AreEqual(prod.FatigueFactor, ProductionSystem.FatigueFactor(prod, c));
        }

        static void GiveSkill(Character c, string skill, int level, InterestLevel interest = InterestLevel.Interest)
        {
            c.Skills.Add(new SkillState(skill, level) { Interest = interest });
        }

        [Test]
        public void SkillXp_FromWork_FasterBesideATeacher()
        {
            var job = SkilledJob();
            var (w, p, sys, _) = Workers(2, job.Id);
            GiveSkill(p[0], job.Skill, 1);
            GiveSkill(p[1], job.Skill, 2);
            var growth = new SkillGrowthSystem(_data, sys);
            growth.Tick(w);
            float alone = p[0].Skill(job.Skill).Xp;
            float expected = _data.Balance.Skills.JobXpPerHour * _data.Balance.Skills.InterestFactors[1] * (_data.Ages.Find(a => a.Id == "adult")?.LearningMultiplier ?? 1f);
            Assert.AreEqual(expected, alone, 1e-4f, "직무 시간당 경험치 × 관심도 × 나이대");

            var (w2, q, sys2, _) = Workers(2, job.Id);
            GiveSkill(q[0], job.Skill, 1);
            GiveSkill(q[1], job.Skill, 1 + _data.Balance.Skills.TeacherGap);
            new SkillGrowthSystem(_data, sys2).Tick(w2);
            Assert.AreEqual(alone * _data.Balance.Skills.TeacherMultiplier, q[0].Skill(job.Skill).Xp, 1e-4f, "교관 곁이면 빨리 는다 (누구 옆에 두느냐)");
        }

        [Test]
        public void SkillXp_LevelsUpWithFactAndMilestone()
        {
            var job = SkilledJob();
            var (w, p, _, _) = Workers(1, job.Id);
            GiveSkill(p[0], job.Skill, 4);
            var cause = w.Log.Record(0, LogType.Command, "AssignJob", 2, new[] { p[0].Id });
            SkillGrowthSystem.AddXp(w, _data, p[0], job.Skill, _data.Balance.Skills.XpPerLevelStep * 5 + 7f, cause.Id, CauseKind.Command);
            Assert.AreEqual(5, p[0].Skill(job.Skill).Level);
            Assert.AreEqual(7f, p[0].Skill(job.Skill).Xp, 1e-4f, "넘친 경험치는 이어 간다");
            var up = w.Log.Permanent.Concat(w.Log.Volatile).Single(e => e.SubType == SkillGrowthSystem.SkillUpKind);
            Assert.AreEqual(_data.Balance.Skills.MilestoneImportance, up.Importance, "레벨 5는 영구 사실");
            Assert.AreEqual(cause.Id, up.Causes[0].Entry, "원인 = 경험치의 계기");
        }
    }
}
