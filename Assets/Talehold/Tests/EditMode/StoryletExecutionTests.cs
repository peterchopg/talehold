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
    /// <summary>
    /// 실측(18.5)에서 0번이던 사건이, 조건이 채워지면 제대로 실행되는지 (2026-11-30).
    /// 각 사건마다: 근거가 없을 때는 안 나고 → 근거를 채우면 나며 → 효과가 그 사건을 원인으로 남는다.
    /// 시간마다 사건은 그 사건 하나만 남기고 시간당 확률을 1로 둔다 (판정 직전까지만 강제, 문은 데이터 그대로).
    /// </summary>
    public class StoryletExecutionTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static IEnumerable<LogEntry> Facts(World w, string id) => w.Log.Permanent.Concat(w.Log.Volatile).Where(e => e.SubType == id);

        /// <summary>이 사건 하나만, 시간당 확률 1로 돌린다. 끝나면 데이터를 되돌린다.</summary>
        static void Only(string id, System.Action body)
        {
            var saved = _data.Storylets.ToList();
            float chance = _data.Balance.Storylets.HourlyChance;
            _data.Storylets.RemoveAll(s => s.Id != id);
            Assert.AreEqual(1, _data.Storylets.Count, id);
            _data.Balance.Storylets.HourlyChance = 1f;
            try { body(); }
            finally
            {
                _data.Storylets.Clear();
                _data.Storylets.AddRange(saved);
                _data.Balance.Storylets.HourlyChance = chance;
            }
        }

        /// <summary>n명만 남긴 세계. 나머지는 자리를 비운다.</summary>
        static (World w, List<Character> cs) Cast(ulong seed, int n)
        {
            var w = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            var all = w.Characters.All.OrderBy(c => c.Id.Value).ToList();
            foreach (var c in all.Skip(n)) c.Status = CharacterStatus.Away;
            return (w, all.Take(n).ToList());
        }

        /// <summary>다음 정시가 hour가 되기 직전 분까지 돌린다. 그 뒤 한 틱이 그 정시의 판정이다.</summary>
        static void UntilJustBefore(World w, int hour)
        {
            long target = (long)hour * SimClock.MinutesPerHour % SimClock.MinutesPerDay;
            while ((w.Clock.Tick + 1) % SimClock.MinutesPerDay != target) w.Tick();
        }

        static void At(World w, int hour, System.Action setup)
        {
            UntilJustBefore(w, hour);
            setup();
            w.Tick();
        }

        static Relation Rel(World w, Character a, Character b) => w.Relations.Get(a.Id, b.Id);

        static bool Caused(TrackedValue v, LogEntry fact) => v.Ledger.Items.Any(x => x.Entry == fact.Id);

        static void NoTraits(Character c, params string[] ids) { foreach (var id in ids) c.Traits.Remove(id); }

        [Test]
        public void PantryWorry_NeedsALowPantryAndARecentBrokeFact()
        {
            Only("pantry_worry", () =>
            {
                var (w, cs) = Cast(201UL, 2);
                var worrier = cs[0];
                At(w, 8, () => { worrier.LoyaltyTrack.SetInitial(60f); cs[1].LoyaltyTrack.SetInitial(0f); w.Economy.Stockpile.Food = 20; });
                Assert.IsEmpty(Facts(w, "pantry_worry"), "곳간이 비어도 누가 굶지 않았으면 걱정하지 않는다");

                var broke = w.Log.Record(w.Clock.Tick, LogType.Threshold, "Broke", 3, new[] { cs[1].Id });
                At(w, 9, () => { worrier.LoyaltyTrack.SetInitial(60f); w.Economy.Stockpile.Food = 20; });
                var story = Facts(w, "pantry_worry").SingleOrDefault();
                Assert.IsNotNull(story, "곳간 30 밑 + 이틀 안 곤궁 → 걱정");
                CollectionAssert.AreEqual(new[] { worrier.Id }, story.Actors);
                Assert.IsTrue(Caused(worrier.StressTrack, story), "스트레스의 원인 = 걱정 사건");
                Assert.IsTrue(story.Causes.Any(c => c.Entry == broke.Id), "사건의 원인 = 곤궁 사실 (daysSince <= 2, 12.7 경로 E)");
            });
        }

        [Test]
        public void DaysSince_OnlyARecencyComparisonLeavesTheFactAsACause()
        {
            var w = NewRun.Create(_data, 209UL, "first_winter", RunPhase.Life);
            var death = w.Log.Record(w.Clock.Tick, LogType.Death, "Death", 4, new[] { w.Characters.All.First().Id });
            var ctx = new Talehold.Sim.Events.StoryletContext(w, _data, new Dictionary<string, Character>());
            List<Talehold.Sim.Log.SourceRef> Sources(string expr)
            {
                var src = new List<Talehold.Sim.Log.SourceRef>();
                Assert.IsTrue(Talehold.Sim.Events.Dsl.DslEvaluator.Test(Talehold.Data.Dsl.DslParser.Parse(expr), ctx, src), expr);
                return src;
            }
            var recent = Sources("daysSince('Death') <= 2");
            Assert.IsTrue(recent.Any(r => r.Type == SourceType.Fact && r.Key == death.Id.Value), "최근임을 요구하면 그 사실이 출처");
            Assert.IsTrue(Sources("2 >= daysSince('Death')").Any(r => r.Type == SourceType.Fact), "오른쪽에 와도 같다");
            Assert.IsFalse(Sources("daysSince('Death') >= 0").Any(r => r.Type == SourceType.Fact), "없었음을 요구하는 비교는 원인을 남기지 않는다");
            Assert.IsFalse(Sources("daysSince('Broke') >= 3").Any(r => r.Type == SourceType.Fact), "없던 사실은 출처가 없다");
        }

        [Test]
        public void RestRequest_OpensADecisionForAnExhaustedWorker()
        {
            Only("rest_request", () =>
            {
                var (w, cs) = Cast(202UL, 1);
                var worker = cs[0];
                At(w, 9, () => { worker.JobId = "farmer"; worker.StressTrack.SetInitial(30f); worker.Fatigue = 80f; });
                Assert.IsEmpty(Facts(w, "rest_request"), "스트레스가 55 밑이면 부탁하지 않는다");

                At(w, 10, () => { worker.JobId = "farmer"; worker.StressTrack.SetInitial(65f); worker.Fatigue = 80f; });
                var story = Facts(w, "rest_request").SingleOrDefault();
                Assert.IsNotNull(story, "스트레스 55+ · 직무 · 피로 70+ → 쉬게 해 달라는 부탁");
                var d = w.Decisions.Items.SingleOrDefault(x => x.Storylet.Id == "rest_request");
                Assert.IsNotNull(d, "성주 결정이 열린다");
                Assert.AreEqual(story.Id, d.Fact);
            });
        }

        [Test]
        public void Whispers_ABigotedSpeakerWhispersAboutADislikedOtherRace()
        {
            Only("whispers", () =>
            {
                var w = NewRun.Create(_data, 203UL, "first_winter", RunPhase.Life);
                var all = w.Characters.All.OrderBy(c => c.Id.Value).ToList();
                var speaker = all[0];
                var target = all.First(c => c.RaceId != speaker.RaceId);
                foreach (var c in all) if (c != speaker && c != target) c.Status = CharacterStatus.Away;
                NoTraits(speaker, "bigoted");
                NoTraits(target, "bigoted");
                void Setup()
                {
                    speaker.StressTrack.SetInitial(45f);
                    Rel(w, speaker, target).Affinity.SetInitial(-25f);
                    Rel(w, target, speaker).Affinity.SetInitial(-25f);
                }
                At(w, 9, Setup);
                Assert.IsEmpty(Facts(w, "whispers"), "편협하지 않으면 수군거리지 않는다");

                speaker.Traits.Add("bigoted");
                At(w, 10, Setup);
                var story = Facts(w, "whispers").SingleOrDefault();
                Assert.IsNotNull(story, "편협 · 스트레스 30+ · 싫어하는 다른 종족 · 긴장 −10+ → 수군거림");
                CollectionAssert.AreEqual(new[] { speaker.Id, target.Id }, story.Actors);
                Assert.IsTrue(target.Memories.Items.Any(m => m.Type == "Insulted" && m.Subject == speaker.Id), "들은 쪽에 모욕당함 기억");
                Assert.IsTrue(Caused(target.StressTrack, story));
            });
        }

        [Test]
        public void GossipDefended_AFriendOfTheSubjectTakesTheirSide()
        {
            Only("gossip_defended", () =>
            {
                var (w, cs) = Cast(204UL, 3);
                Character speaker = cs[0], subject = cs[1], listener = cs[2];
                var social = new InteractionSystem(_data);
                social.ApplyOutcome(w, subject, speaker, _data.Interaction("insult"), true);
                social.ApplyOutcome(w, subject, speaker, _data.Interaction("insult"), true); // 말하는 쪽의 앙금 = 대상이 두 번 모욕함
                void Setup(float listenerToSubject)
                {
                    speaker.StressTrack.SetInitial(30f);
                    subject.StressTrack.SetInitial(0f);
                    listener.StressTrack.SetInitial(0f);
                    Rel(w, speaker, listener).Affinity.SetInitial(20f);
                    Rel(w, listener, subject).Affinity.SetInitial(listenerToSubject);
                }
                At(w, 9, () => Setup(0f));
                Assert.IsEmpty(Facts(w, "gossip_defended"), "대상과 친하지 않으면 편을 들지 않는다 (그때는 뒷말로 갈린다)");

                At(w, 10, () => Setup(45f));
                var story = Facts(w, "gossip_defended").SingleOrDefault();
                Assert.IsNotNull(story, "앙금 30+ · 듣는 쪽이 대상과 친함 → 편 들기");
                CollectionAssert.AreEqual(new[] { speaker.Id, subject.Id, listener.Id }, story.Actors);
                Assert.IsTrue(Caused(Rel(w, listener, speaker).Trust, story), "듣는 쪽→말하는 쪽 신뢰가 이 사건으로 바뀐다");
                Assert.IsTrue(Caused(Rel(w, listener, subject).Trust, story), "듣는 쪽→대상 신뢰가 이 사건으로 바뀐다");
            });
        }

        [Test]
        public void WorkAccident_AnExhaustedWorkerGetsALightInjury()
        {
            Only("work_accident", () =>
            {
                var (w, cs) = Cast(205UL, 1);
                var worker = cs[0];
                NoTraits(worker, "workaholic");
                At(w, 9, () => { worker.JobId = "farmer"; worker.Fatigue = 30f; });
                Assert.IsEmpty(Facts(w, "work_accident"), "지치지 않았으면 다치지 않는다");

                At(w, 10, () => { worker.JobId = "farmer"; worker.Fatigue = 70f; });
                var story = Facts(w, "work_accident").SingleOrDefault();
                Assert.IsNotNull(story, "직무 · 근무 시간 · 피로 55+ → 작업 사고");
                Assert.AreEqual(InjuryLevel.Light, worker.Injury, "경상");
                Assert.IsTrue(w.Log.Get(worker.InjuryFact).Causes.Any(c => c.Entry == story.Id), "부상의 원인 = 사고");
                Assert.IsTrue(Caused(worker.StressTrack, story));
            });
        }

        [Test]
        public void PrewaveDread_SomeoneSitsUpWithTheSleeplessOnTheEve()
        {
            Only("prewave_dread", () =>
            {
                var (w, cs) = Cast(206UL, 2);
                Character sleepless = cs[0], keeper = cs[1];
                void Setup(int hoursToWave)
                {
                    sleepless.StressTrack.SetInitial(45f);
                    sleepless.Injury = InjuryLevel.Light; // 다친 몸 = 두려움의 근거
                    keeper.StressTrack.SetInitial(0f);
                    keeper.Injury = InjuryLevel.None;
                    Rel(w, sleepless, keeper).Affinity.SetInitial(25f);
                    w.Run.NextWaveTick = w.Clock.Tick + 1 + hoursToWave * SimClock.MinutesPerHour;
                }
                At(w, 21, () => Setup(30));
                Assert.IsEmpty(Facts(w, "prewave_dread"), "웨이브가 멀면 잠 못 드는 밤도 없다");

                At(w, 22, () => Setup(10));
                var story = Facts(w, "prewave_dread").SingleOrDefault();
                Assert.IsNotNull(story, "웨이브 14시간 안 · 밤 · 두려움의 근거 → 전날 밤");
                CollectionAssert.AreEqual(new[] { sleepless.Id, keeper.Id }, story.Actors);
                Assert.IsTrue(sleepless.Memories.Items.Any(m => m.Type == "Comforted" && m.Subject == keeper.Id), "곁을 지켜 준 사람을 기억한다");
                Assert.IsTrue(Caused(Rel(w, sleepless, keeper).Trust, story));
            });
        }

        [Test]
        public void Funeral_AFriendOfTheDeadIsComfortedAtTheFarewell()
        {
            var (w, cs) = Cast(207UL, 3);
            Character speaker = cs[0], mourner = cs[1], dead = cs[2];
            NoTraits(mourner, "kind", "honorable");
            mourner.LoyaltyTrack.SetInitial(10f);
            speaker.LoyaltyTrack.SetInitial(80f);
            var b = _data.Balance.Memory;
            var stranger = w.Log.Record(w.Clock.Tick, LogType.Death, "Death", 4, new[] { dead.Id });
            w.Tick();
            Assert.IsEmpty(Facts(w, "funeral"), "고인을 잃은 친구가 없으면 장례 장면도 없다");

            mourner.Memories.Add(w, _data.Memory("FriendDied"), dead.Id, stranger.Id, b);
            dead.Status = CharacterStatus.Dead;
            var death = w.Log.Record(w.Clock.Tick, LogType.Death, "Death", 4, new[] { dead.Id });
            w.Tick();
            var story = Facts(w, "funeral").SingleOrDefault();
            Assert.IsNotNull(story, "죽음 사실 · 고인을 잃은 친구 · 말할 사람 → 장례");
            Assert.IsTrue(story.Causes.Any(c => c.Entry == death.Id), "장례의 원인 = 그 죽음");
            CollectionAssert.AreEqual(new[] { speaker.Id, mourner.Id }, story.Actors);
            Assert.AreEqual(dead.Name, story.TextArgs.Last(), "문장에 고인의 이름");
            Assert.IsTrue(mourner.Memories.Items.Any(m => m.Type == "Comforted" && m.Subject == speaker.Id));
        }

        [Test]
        public void FirstFrost_OnDay61TheFarmerSighs()
        {
            var (w, cs) = Cast(208UL, 2);
            Character grower = cs[0], other = cs[1];
            void Farming(Character c, int level)
            {
                var s = c.Skills.Find(x => x.Id == "farming");
                if (s == null) c.Skills.Add(new SkillState("farming", level)); else s.Level = level;
            }
            Farming(grower, 4);
            Farming(other, 0);
            var frost = _data.Storylets.Single(s => s.Id == "first_frost");
            long at = (long)(frost.Trigger.Day - 1) * SimClock.MinutesPerDay + frost.Trigger.Hour * SimClock.MinutesPerHour;
            // 60일을 다 돌리지 않고 시계만 그 직전으로 옮긴다 (예약 판정만 본다)
            typeof(SimClock).GetProperty(nameof(SimClock.Tick)).SetValue(w.Clock, at - 2);
            w.Tick();
            Assert.IsEmpty(Facts(w, "first_frost"), "61일 7시 전에는 없다");
            w.Tick();
            var story = Facts(w, "first_frost").SingleOrDefault();
            Assert.IsNotNull(story, "61일 7시, 밭을 아는 사람");
            CollectionAssert.AreEqual(new[] { grower.Id }, story.Actors);
            Assert.IsTrue(Caused(grower.StressTrack, story));
        }
    }
}
