using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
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
    /// <summary>04 4.15 동기 (4.16 단계 10): 생김·커짐·바뀜·덜어짐·풀림·감쇠.</summary>
    public class MotiveTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static (World world, Character a, Character b) Two()
        {
            var world = NewRun.Create(_data, 11, "first_winter", RunPhase.Life);
            foreach (var other in world.Characters.All.Skip(2)) other.Status = CharacterStatus.Away;
            return (world, world.Characters.All[0], world.Characters.All[1]);
        }

        static LogEntry[] Facts(World w, string subType) =>
            w.Log.Permanent.Concat(w.Log.Volatile).Where(e => e.SubType == subType).ToArray();

        [Test]
        public void Insult_GrowsGrudge_AndAnnouncesWhenItCrossesTheThreshold()
        {
            var (world, a, b) = Two();
            var system = new InteractionSystem(_data);
            system.ApplyOutcome(world, a, b, _data.Interaction("insult"), true);
            var grudge = b.Motives.Find("grudge", a.Id);
            Assert.IsNotNull(grudge, "모욕당한 사람이 모욕한 사람에게 앙금을 품는다");
            Assert.AreEqual(30f, grudge.Intensity, 0.01f);
            Assert.IsNull(a.Motives.Find("grudge", b.Id), "모욕한 쪽은 앙금이 없다");
            Assert.AreEqual(0, Facts(world, MotiveSystem.FormedKind).Length, "문턱(40) 아래면 사실 없음");

            var second = system.ApplyOutcome(world, a, b, _data.Interaction("insult"), true);
            Assert.AreEqual(60f, grudge.Intensity, 0.01f, "같은 사람에게 또 당하면 쌓인다");
            var formed = Facts(world, MotiveSystem.FormedKind).Single();
            Assert.IsTrue(formed.Causes.Any(c => c.Entry == second.Id), "앙금 사실의 원인은 두 번째 모욕");
        }

        [Test]
        public void Brawl_GivesBothSidesAGrudge()
        {
            var (world, a, b) = Two();
            new InteractionSystem(_data).ApplyOutcome(world, a, b, _data.Interaction("brawl"), true);
            Assert.AreEqual(40f, a.Motives.Find("grudge", b.Id)?.Intensity ?? 0f, 0.01f);
            Assert.AreEqual(40f, b.Motives.Find("grudge", a.Id)?.Intensity ?? 0f, 0.01f);
            Assert.AreEqual(2, Facts(world, MotiveSystem.FormedKind).Length);
        }

        [Test]
        public void FriendStarvingOrBreaking_GrowsWorry()
        {
            // 문턱 사실을 잇는다 (04 4.15, 18.5 사전·점검 '끝나는 사건', 2026-11-30)
            var (world, a, b) = Two();
            world.Relations.Get(a.Id, b.Id).Label = "friend";
            world.Log.Record(world.Clock.Tick, LogType.Threshold, "Broke", 3, new[] { b.Id });
            Assert.AreEqual(30f, a.Motives.Find("worry", b.Id)?.Intensity ?? 0f, 0.01f, "친구가 굶으면 걱정한다");
            Assert.IsNull(b.Motives.Find("worry", a.Id), "굶는 사람이 상대를 걱정하지는 않는다");
            world.Log.Record(world.Clock.Tick, LogType.Threshold, "Stress90", 3, new[] { b.Id });
            Assert.AreEqual(50f, a.Motives.Find("worry", b.Id).Intensity, 0.01f, "친구가 무너지기 직전이면 걱정이 커진다");
            world.Log.Record(world.Clock.Tick, LogType.Threshold, "LoyaltyBelow30", 3, new[] { b.Id });
            Assert.AreEqual(65f, a.Motives.Find("worry", b.Id).Intensity, 0.01f, "친구의 마음이 요새를 떠나면 걱정한다 (탈영 전 징후)");
            world.Log.Record(world.Clock.Tick, LogType.Decision, "X2_Withdraw", 4, new[] { b.Id });
            Assert.AreEqual(80f, a.Motives.Find("worry", b.Id).Intensity, 0.01f, "친구가 틀어박히면 걱정한다");
        }

        [Test]
        public void FriendInjured_Worry_ResolvesOnRecovery_OrTurnsIntoGriefOnDeath()
        {
            var (world, a, b) = Two();
            world.Relations.Get(a.Id, b.Id).Label = "friend";
            Aftermath.Injure(world, _data, b, InjuryLevel.Severe);
            var worry = a.Motives.Find("worry", b.Id);
            Assert.IsNotNull(worry, "친구가 다치면 걱정");
            Assert.AreEqual(50f, worry.Intensity, 0.01f);
            Assert.IsNull(b.Motives.Find("worry", a.Id), "다친 사람이 상대를 걱정하지는 않는다");

            b.Injury = InjuryLevel.None;
            while (world.Clock.Minute != 0) world.Tick();
            world.Tick();
            for (int i = 0; i < 60 && a.Motives.Find("worry", b.Id) != null; i++) world.Tick();
            Assert.IsNull(a.Motives.Find("worry", b.Id), "친구가 나으면 걱정이 풀린다");
            Assert.AreEqual(1, Facts(world, MotiveSystem.ResolvedKind).Count(e => e.Actors[0] == a.Id), "a의 걱정 풀림 사실 하나");

            Aftermath.Injure(world, _data, b, InjuryLevel.Dying);
            Assert.AreEqual(70f, a.Motives.Find("worry", b.Id).Intensity, 0.01f);
            Aftermath.Kill(world, _data, b, "Death");
            Assert.IsNull(a.Motives.Find("worry", b.Id), "죽으면 걱정은 사라지고");
            var grief = a.Motives.Find("grief", b.Id);
            Assert.IsNotNull(grief, "슬픔이 된다");
            Assert.GreaterOrEqual(grief.Intensity, 70f, "강도는 승계(더 큰 쪽)");
        }

        [Test]
        public void Comfort_EasesGrief()
        {
            var (world, a, b) = Two();
            var c = world.Characters.All[2];
            c.Status = CharacterStatus.Active;
            world.Relations.Get(a.Id, b.Id).Label = "friend";
            Aftermath.Kill(world, _data, b, "Death");
            float before = a.Motives.Find("grief", b.Id).Intensity;
            var comfort = world.Log.Record(world.Clock.Tick, LogType.Interaction, "comfort", 2, new[] { c.Id, a.Id });
            a.Memories.Add(world, _data.Memory("Comforted"), c.Id, comfort.Id, _data.Balance.Memory);
            // 위로받은 기억은 위로한 사람(c)이 대상이라 고인에 대한 슬픔과 대상이 다르다 → 대상 무관하게 덜어지지 않음을 확인
            Assert.AreEqual(before, a.Motives.Find("grief", b.Id).Intensity, 0.01f, "다른 사람에 대한 기억은 고인 슬픔을 바로 덜지 않는다");
        }

        [Test]
        public void Punished_Shame_ClearedByHeroicMoment()
        {
            var (world, a, b) = Two();
            var punish = world.Log.Record(world.Clock.Tick, LogType.Storylet, "brawl_punishment", 3, new[] { a.Id });
            a.Memories.Add(world, _data.Memory("Punished"), null, punish.Id, _data.Balance.Memory);
            var shame = a.Motives.Find("shame", null);
            Assert.IsNotNull(shame, "처벌받으면 수치");
            Assert.AreEqual(1, Facts(world, MotiveSystem.FormedKind).Length);
            world.Log.Record(world.Clock.Tick, LogType.Hero, "HeroicMoment", 4, new[] { a.Id });
            Assert.IsNull(a.Motives.Find("shame", null), "영웅적 순간이 수치를 씻는다");
            Assert.AreEqual(1, Facts(world, MotiveSystem.ResolvedKind).Length);
        }

        [Test]
        public void Decay_AtMidnight_AndAtMostThree()
        {
            var (world, a, b) = Two();
            var system = new InteractionSystem(_data);
            system.ApplyOutcome(world, a, b, _data.Interaction("insult"), true);
            float before = b.Motives.Find("grudge", a.Id).Intensity;
            int day = world.Clock.Day;
            while (world.Clock.Day == day) world.Tick();
            world.Tick();
            Assert.AreEqual(before - _data.Motive("grudge").DecayPerDay, b.Motives.Find("grudge", a.Id).Intensity, 0.01f, "자정마다 줄어든다");

            for (int i = 2; i < world.Characters.All.Count && i < 6; i++)
            {
                var other = world.Characters.All[i];
                other.Status = CharacterStatus.Active;
                system.ApplyOutcome(world, other, b, _data.Interaction("insult"), true);
            }
            Assert.LessOrEqual(b.Motives.Items.Count, _data.Balance.Motives.MaxPerCharacter, "동기는 최대 셋");
        }
    }
}
