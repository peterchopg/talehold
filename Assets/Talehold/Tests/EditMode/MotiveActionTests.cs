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
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>04 4.16 단계 12: 동기 행동 L13 찾아가기 · L14 혼자 연습 · L15 추모.</summary>
    public class MotiveActionTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>두 사람만 남긴 세계(아침 6시). a의 행동 시작을 모은다.</summary>
        static (World world, Character a, Character b, List<string> started) Two()
        {
            var world = NewRun.Create(_data, 11, "first_winter", RunPhase.Life);
            foreach (var other in world.Characters.All.Skip(2)) other.Status = CharacterStatus.Away;
            var a = world.Characters.All[0];
            var b = world.Characters.All[1];
            var started = new List<string>();
            world.Events.Subscribe(batch => started.AddRange(batch.OfType<ActionStarted>().Where(e => e.Character == a.Id).Select(e => e.ActionId)));
            return (world, a, b, started);
        }

        [Test]
        public void WorriedFriend_VisitsWithinADay()
        {
            var (world, a, b, started) = Two();
            world.Relations.Get(a.Id, b.Id).Label = "friend";
            Aftermath.Injure(world, _data, b, InjuryLevel.Severe);
            Assert.GreaterOrEqual(a.Motives.Find("worry", b.Id).Intensity, 30f);
            bool near = false;
            for (int i = 0; i < SimClock.MinutesPerDay; i++)
            {
                world.Tick();
                if (a.Action?.Def.Id == "L13_Visit" && a.Action.Performing)
                {
                    near |= Talehold.Sim.Social.InteractionSystem.Distance(a, b) <= _data.Balance.Ai.Targets.FollowDistance + 0.01f;
                    Assert.AreEqual(b.Id, a.Action.Target, "걱정되는 친구를 찾아간다");
                }
            }
            CollectionAssert.Contains(started, "L13_Visit", "친구가 다치면 24시간 안에 찾아간다");
            Assert.IsTrue(near, "곁(3칸 안)에 머문다");
        }

        [Test]
        public void Shame_PracticesAloneInFreeTime()
        {
            var (world, a, b, started) = Two();
            a.TrainingSkill = null; // 훈련 방침·열정이 없는 주민: 평소엔 훈련(L2)을 하지 않는다
            foreach (var sk in a.Skills) sk.Interest = InterestLevel.None;
            var punish = world.Log.Record(world.Clock.Tick, LogType.Storylet, "brawl_punishment", 3, new[] { a.Id });
            a.Memories.Add(world, _data.Memory("Punished"), null, punish.Id, _data.Balance.Memory);
            Assert.GreaterOrEqual(a.Motives.Find("shame", null).Intensity, 30f);
            for (int i = 0; i < SimClock.MinutesPerDay && !started.Contains("L14_Practice"); i++) world.Tick();
            CollectionAssert.Contains(started, "L14_Practice", "수치가 있는 주민은 자유 시간에 혼자 연습한다");
        }

        [Test]
        public void Mourning_EasesGrief_WithACause()
        {
            var (world, a, b, started) = Two();
            world.Relations.Get(a.Id, b.Id).Label = "friend";
            Aftermath.Kill(world, _data, b, "Death");
            var grief = a.Motives.Find("grief", b.Id);
            Assert.IsNotNull(grief);
            LogEntry eased = null;
            for (int i = 0; i < 2 * SimClock.MinutesPerDay && eased == null; i++)
            {
                world.Tick();
                eased = world.Log.Permanent.Concat(world.Log.Volatile).FirstOrDefault(e => e.SubType == "MotiveEased");
            }
            Assert.IsNotNull(eased, "이틀 안에 고인을 추모한다");
            CollectionAssert.Contains(started, "L15_Mourn");
            var now = a.Motives.Find("grief", b.Id);
            Assert.IsTrue(now == null || now.IntensityTrack.Ledger.TopContributors(3, -1, world.Clock.Tick).Any(x => x.Item1 == eased.Id), "슬픔 감소의 원인은 추모 사실");
        }
    }
}
