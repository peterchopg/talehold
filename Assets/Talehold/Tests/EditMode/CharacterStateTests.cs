using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using UnityEngine;

namespace Talehold.Tests
{
    public class CharacterStateTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static MoodFactorDef Factor(string id) => _data.MoodFactors.First(f => f.Id == id);

        /// <summary>능력치·특성을 직접 정한 단순 캐릭터.</summary>
        static (World world, Character c, CharacterStateSystem system) Setup(string race = "human", int will = 10, params string[] traits)
        {
            var world = new World(1UL);
            var c = new Character(world.Ids.NextCharacter(), "test", "테스트", race, "adult");
            for (int i = 0; i < 6; i++) c.Stats[(StatId)i] = 10;
            c.Stats[StatId.Wil] = will;
            c.Traits.AddRange(traits);
            world.Characters.Add(c);
            var system = new CharacterStateSystem(_data);
            world.Pipeline.Register(TickStage.Decay, system);
            return (world, c, system);
        }

        static void RunHours(World world, float hours)
        {
            int ticks = (int)(hours * SimClock.MinutesPerHour);
            for (int i = 0; i < ticks; i++) world.Tick();
        }

        // ---------- 욕구 ----------

        [Test]
        public void Needs_DecayAtSpecRates()
        {
            var (world, c, _) = Setup();
            RunHours(world, 4);
            Assert.AreEqual(100 - 4 * 4, c.Need(NeedIds.Hunger), 0.01, "배고픔 시간당 4 (03 3.9, W6)");
            Assert.AreEqual(100 - 4 * 4, c.Need(NeedIds.Sleep), 0.01);
            Assert.AreEqual(100 - 4 * 3, c.Need(NeedIds.Recreation), 0.01);
            Assert.AreEqual(100 - 4 * _data.Balance.State.NeedDecayPerHour[NeedIds.Social], c.Need(NeedIds.Social), 0.01, "사교 감소는 튜닝값 (W4 전까지 0)");
        }

        [Test]
        public void Needs_TraitMultiplierApplies()
        {
            var (world, c, _) = Setup("human", 10, "glutton");
            RunHours(world, 4);
            Assert.AreEqual(100 - 4 * 4 * 1.3, c.Need(NeedIds.Hunger), 0.01, "대식가는 배고픔 ×1.3");
        }

        [Test]
        public void Needs_SleepingRestoresSleepAndFatigue()
        {
            var (world, c, _) = Setup();
            c.Needs[1] = 20f;
            c.Fatigue = 60f;
            c.Activity = Activity.Sleeping;
            RunHours(world, 2);
            Assert.AreEqual(20 + 2 * 12, c.Need(NeedIds.Sleep), 0.01);
            Assert.AreEqual(60 - 2 * 15, c.Fatigue, 0.01);
        }

        [Test]
        public void Needs_HungerDecaysAtHalfWhileAsleep()
        {
            var (world, c, _) = Setup();
            c.Activity = Activity.Sleeping;
            RunHours(world, 4);
            float m = _data.Balance.State.SleepNeedDecayMultiplier[NeedIds.Hunger];
            Assert.AreEqual(0.5f, m, 1e-4, "잠든 동안 배고픔 ×0.5 (03 3.9, 2026-11-24)");
            Assert.AreEqual(100 - 4 * 4 * m, c.Need(NeedIds.Hunger), 0.01, "밤사이 공복이 덜 깎인다");
            Assert.AreEqual(100 - 4 * 3, c.Need(NeedIds.Recreation), 0.01, "다른 욕구는 그대로");
        }

        [Test]
        public void Needs_PausedDuringBattle()
        {
            var (world, c, _) = Setup();
            world.Run.TransitionTo(world, Talehold.Sim.Run.RunPhase.WaveAlert);
            world.Run.TransitionTo(world, Talehold.Sim.Run.RunPhase.Muster);
            world.Run.TransitionTo(world, Talehold.Sim.Run.RunPhase.Battle);
            RunHours(world, 3);
            Assert.AreEqual(100f, c.Need(NeedIds.Hunger), "전투 중에는 욕구가 줄지 않는다");
            Assert.AreEqual(3 * SimClock.MinutesPerHour, world.Clock.Tick, "시계는 흐른다");
        }

        [Test]
        public void Fatigue_RisesWhileWorkingAndStaysInRange()
        {
            var (world, c, _) = Setup();
            c.Activity = Activity.Working;
            RunHours(world, 5);
            Assert.AreEqual(30f, c.Fatigue, 0.01);
            RunHours(world, 20);
            Assert.AreEqual(100f, c.Fatigue, 0.01);
        }

        // ---------- 기분 요인 ----------

        [Test]
        public void NeedFactors_OnlyTheWorstOneApplies()
        {
            var (world, c, _) = Setup();
            c.Needs[0] = 25f; // 배고픔 30 미만
            world.Tick();
            Assert.IsTrue(c.MoodFactors.Has("hunger_low"));
            Assert.AreEqual(-5, c.Mood);

            c.Needs[0] = 5f; // 10 미만
            world.Tick();
            Assert.IsFalse(c.MoodFactors.Has("hunger_low"));
            Assert.IsTrue(c.MoodFactors.Has("hunger_critical"));
            Assert.AreEqual(-12, c.Mood);

            c.Needs[0] = 90f;
            world.Tick();
            Assert.IsFalse(c.MoodFactors.Has("hunger_critical"));
            Assert.AreEqual(0, c.Mood);
        }

        [Test]
        public void MoodFactor_SameIdRefreshesAndKeepsLargerValue()
        {
            var list = new MoodFactorList();
            list.Add(Factor("rough_meal"), 0);
            list.Add(Factor("rough_meal"), 100, 2f);
            Assert.AreEqual(1, list.Count("rough_meal"));
            Assert.AreEqual(-6, list.Items[0].Value, "절댓값이 큰 값");
            Assert.AreEqual(100 + 6 * 60, list.Items[0].ExpiresAt, "기간 갱신");
        }

        [Test]
        public void MoodFactor_StackablePerKeyUpToMax()
        {
            var list = new MoodFactorList();
            var def = Factor("friend_died");
            for (int key = 1; key <= 7; key++) list.Add(def, key * 10, 1f, key);
            Assert.AreEqual(def.MaxStacks, list.Count("friend_died"));
            Assert.IsFalse(list.Items.Any(f => f.StackKey == 1 || f.StackKey == 2), "넘치면 가장 먼저 끝나는 것부터 바뀐다");

            list.Add(def, 1000, 1f, 7);
            Assert.AreEqual(def.MaxStacks, list.Count("friend_died"), "같은 키는 쌓이지 않고 갱신");
        }

        [Test]
        public void MoodFactor_ExpiresOnTime()
        {
            var (world, c, _) = Setup();
            c.MoodFactors.Add(Factor("pleasant_chat"), world.Clock.Tick);
            RunHours(world, 11);
            Assert.IsTrue(c.MoodFactors.Has("pleasant_chat"));
            RunHours(world, 1);
            Assert.IsFalse(c.MoodFactors.Has("pleasant_chat"), "12시간 뒤 만료");
        }

        [Test]
        public void MoodFactor_OrcFeelsStronger()
        {
            // 03 3.5에서 오크 기본 배수가 빠졌다(2026-11-27). 배수를 쓰는 길은 데이터로 남아 있어 잠시 준다.
            var orc = _data.Races.Find(r => r.Id == "orc");
            float before = orc.MoodFactorMultiplier;
            orc.MoodFactorMultiplier = 1.2f;
            try
            {
                var (world, c, system) = Setup("orc");
                c.Needs[0] = 5f;
                world.Tick();
                Assert.AreEqual(-14, c.Mood, "굶주림 −12 × 1.2 = −14.4 → −14");
                Assert.AreEqual(1.2f, system.MoodMultiplier(c), 0.0001);
            }
            finally { orc.MoodFactorMultiplier = before; }
        }

        [Test]
        public void Mood_IsClampedToRange()
        {
            var (world, c, _) = Setup();
            var def = Factor("friend_died");
            for (int key = 1; key <= 5; key++) c.MoodFactors.Add(def, world.Clock.Tick, 1f, key);
            world.Tick();
            Assert.AreEqual(-100, c.Mood);
        }

        // ---------- 스트레스 ----------

        [Test]
        public void Stress_RisesWithNegativeMoodScaledByWill()
        {
            var (world, c, _) = Setup("human", 10);
            var def = Factor("friend_died");
            c.MoodFactors.Add(def, world.Clock.Tick, 2f, 1); // −50
            RunHours(world, 2);
            Assert.AreEqual(-50, c.Mood);
            Assert.AreEqual(2 * 50 * 0.03 * 1.0, c.Stress, 0.05, "기분 −50, 의지 10 → 시간당 +1.5");

            var (world2, strong, _) = Setup("human", 20);
            strong.MoodFactors.Add(def, world2.Clock.Tick, 2f, 1);
            RunHours(world2, 2);
            Assert.Less(strong.Stress, c.Stress, "의지가 높으면 덜 쌓인다");
        }

        [Test]
        public void Stress_RecoversFasterWhileSleeping()
        {
            var (world, awake, _) = Setup();
            awake.StressTrack.SetInitial(50f);
            RunHours(world, 4);

            var (world2, sleeper, _) = Setup();
            sleeper.StressTrack.SetInitial(50f);
            sleeper.Activity = Activity.Sleeping;
            RunHours(world2, 4);

            Assert.AreEqual(50 - 4 * 0.5, awake.Stress, 0.05);
            Assert.AreEqual(50 - 4 * 0.5 * 1.5, sleeper.Stress, 0.05);
        }

        [Test]
        public void Stress_DoesNotGoBelowZero()
        {
            var (world, c, _) = Setup();
            RunHours(world, 3);
            Assert.AreEqual(0f, c.Stress);
        }

        // ---------- 레지스트리 ----------

        [Test]
        public void Registry_KeepsIdOrderAndSkipsDeparted()
        {
            var world = new World(1UL);
            var a = new Character(world.Ids.NextCharacter(), "a", "A", "human", "adult");
            var b = new Character(world.Ids.NextCharacter(), "b", "B", "human", "adult") { Status = CharacterStatus.Dead };
            world.Characters.Add(a);
            world.Characters.Add(b);

            Assert.Throws<System.InvalidOperationException>(() => world.Characters.Add(a));
            CollectionAssert.AreEqual(new[] { a }, world.Characters.Present().ToArray());
            Assert.AreSame(b, world.Characters.Get(b.Id));
        }

        // ---------- 일 기분 요인 (03 3.8, 2026-11-30) ----------

        [Test]
        public void LovedWork_OnlyWhileDoingPassionJob()
        {
            var (world, c, _) = Setup();
            var farmer = _data.Jobs.First(j => j.Id == "farmer");
            c.JobId = farmer.Id;
            c.Skills.Add(new SkillState(farmer.Skill, 3) { Interest = InterestLevel.Passion });
            var work = _data.Actions.First(a => a.Id == "L1_Work");
            var rest = _data.Actions.First(a => a.Id == "L5_Rest");
            string id = _data.MoodFactors.First(f => f.WorkInterest == "passion").Id;

            c.Action = new Talehold.Sim.AI.ActionState(work, world.Clock.Tick);
            c.Activity = Activity.Working;
            world.Tick();
            Assert.IsTrue(c.MoodFactors.Has(id), "열정 있는 직무를 하는 동안 붙는다");

            c.Action = new Talehold.Sim.AI.ActionState(rest, world.Clock.Tick);
            c.Activity = Activity.Resting;
            world.Tick();
            Assert.IsFalse(c.MoodFactors.Has(id), "일을 멈추면 뗀다");

            c.Skills[0].Interest = InterestLevel.Interest;
            c.Action = new Talehold.Sim.AI.ActionState(work, world.Clock.Tick);
            c.Activity = Activity.Working;
            world.Tick();
            Assert.IsFalse(c.MoodFactors.Has(id), "관심만으로는 붙지 않는다");
            Assert.IsTrue(_data.Strings.Has("mood.why." + id), "[왜?] 문구");
        }

        // ---------- 관계 기분 요인 (03 3.9, 2026-11-25) ----------

        /// <summary>n명과 서로의 관계(라벨 없음), 상태 시스템만 돌리는 세계.</summary>
        static (World world, Character[] p) Group(int n)
        {
            var world = new World(1UL);
            var p = new Character[n];
            for (int i = 0; i < n; i++)
            {
                p[i] = new Character(world.Ids.NextCharacter(), "test", "T" + i, "human", "adult");
                for (int s = 0; s < 6; s++) p[i].Stats[(StatId)s] = 10;
                world.Characters.Add(p[i]);
            }
            new Talehold.Sim.Social.RelationSystem(_data).CreateFirstImpressions(world);
            foreach (var r in world.Relations.All) r.Label = null;
            world.Pipeline.Register(TickStage.Decay, new CharacterStateSystem(_data));
            return (world, p);
        }

        static string[] FriendFactors(Character c) =>
            new[] { "has_friend", "has_friends", "has_best_friend", "no_friends" }.Where(c.MoodFactors.Has).ToArray();

        [Test]
        public void RelationMood_FollowsHowManyFriendsYouHave()
        {
            var (world, p) = Group(4);
            world.Tick();
            CollectionAssert.IsEmpty(FriendFactors(p[0]), "처음 사흘은 친구가 없어도 벌점이 없다");

            world.Relations.Get(p[0].Id, p[1].Id).Label = "friend";
            world.Tick();
            CollectionAssert.AreEquivalent(new[] { "has_friend" }, FriendFactors(p[0]));
            CollectionAssert.IsEmpty(FriendFactors(p[1]), "자기→상대 방향만 센다");

            world.Relations.Get(p[0].Id, p[2].Id).Label = "best_friend";
            world.Tick();
            CollectionAssert.AreEquivalent(new[] { "has_friends", "has_best_friend" }, FriendFactors(p[0]));

            world.Relations.Get(p[0].Id, p[1].Id).Label = "awkward";
            world.Relations.Get(p[0].Id, p[2].Id).Label = null;
            world.Tick();
            CollectionAssert.IsEmpty(FriendFactors(p[0]), "관계가 식으면 요인이 떨어진다");
        }

        [Test]
        public void RelationMood_RivalSpursAndEnemyWeighs()
        {
            // 맞수·적대 라벨이 기분을 연다 (03 3.9, 2026-11-30)
            var (world, p) = Group(3);
            world.Relations.Get(p[0].Id, p[1].Id).Label = "rival";
            world.Relations.Get(p[0].Id, p[2].Id).Label = "nemesis";
            world.Tick();
            Assert.IsTrue(p[0].MoodFactors.Has("has_rival"));
            Assert.IsTrue(p[0].MoodFactors.Has("has_enemy"));
            Assert.IsFalse(p[1].MoodFactors.Has("has_enemy"), "자기→상대 방향만 센다");
            world.Relations.Get(p[0].Id, p[2].Id).Label = null;
            world.Tick();
            Assert.IsFalse(p[0].MoodFactors.Has("has_enemy"), "관계가 풀리면 뗀다");
        }

        [Test]
        public void RelationMood_NoFriendsOnlyFromDayFour()
        {
            var (world, p) = Group(2);
            int fromDay = Factor("no_friends").FromDay;
            while (world.Clock.Day < fromDay) world.Tick();
            world.Tick();
            Assert.IsTrue(p[0].MoodFactors.Has("no_friends"));
            world.Relations.Get(p[0].Id, p[1].Id).Label = "friend";
            world.Tick();
            Assert.IsFalse(p[0].MoodFactors.Has("no_friends"));
            Assert.IsTrue(p[0].MoodFactors.Has("has_friend"));
        }

        [Test]
        public void RelationMood_DeadFriendsDoNotCount()
        {
            var (world, p) = Group(2);
            world.Relations.Get(p[0].Id, p[1].Id).Label = "friend";
            world.Tick();
            Assert.IsTrue(p[0].MoodFactors.Has("has_friend"));
            p[1].Status = CharacterStatus.Dead;
            world.Tick();
            Assert.IsFalse(p[0].MoodFactors.Has("has_friend"), "요새에 없는 사람은 세지 않는다");
        }
    }
}
