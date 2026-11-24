using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>화해·사과(05 5.3, 17.8)와 동기 계기 넓히기(04 4.15): 앙금이 풀릴 길, 성격에 따른 확률, 일상 계기.</summary>
    public class ReconcileTests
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
            var a = world.Characters.All[0];
            var b = world.Characters.All[1];
            a.Traits.Clear();
            b.Traits.Clear();
            var note = world.Log.Record(world.Clock.Tick, LogType.Interaction, "test", 1, new[] { a.Id, b.Id });
            foreach (var r in new[] { world.Relations.Get(a.Id, b.Id), world.Relations.Get(b.Id, a.Id) })
                r.AddAffinity(note.Id, -r.Affinity.Value, world.Clock.Tick); // 관계 0에서 시작
            return (world, a, b);
        }

        static bool Allowed(World w, Character self, Character target, string id) =>
            DslEvaluator.Test(_data.Interaction(id).ParsedCondition, new InteractionContext(w, self, target));

        [Test]
        public void Reconcile_NeedsGrudgeAndSharedGround()
        {
            var (world, a, b) = Two();
            var interactions = new InteractionSystem(_data);
            interactions.ApplyOutcome(world, a, b, _data.Interaction("insult"), true); // b → a 앙금
            Assert.IsFalse(Allowed(world, b, a, "reconcile"), "앙금만 있고 함께한 일이 없으면 화해하지 않는다");

            world.Interactions.AddWorkedNear(a.Id, b.Id, 16);
            Assert.IsTrue(Allowed(world, b, a, "reconcile"), "같은 일터에서 16시간 함께 일하면 화해할 수 있다");

            var (w2, a2, b2) = Two();
            interactions.ApplyOutcome(w2, a2, b2, _data.Interaction("insult"), true);
            var battle = w2.Log.Record(w2.Clock.Tick, LogType.Battle, "FoughtTogether", 2, new[] { a2.Id, b2.Id });
            b2.Memories.Add(w2, _data.Memory("FoughtTogether"), a2.Id, battle.Id, _data.Balance.Memory);
            Assert.IsTrue(Allowed(w2, b2, a2, "reconcile"), "함께 싸운 기억이 있으면 화해할 수 있다");
        }

        [Test]
        public void SuccessfulReconcile_ResolvesTheGrudge()
        {
            var (world, a, b) = Two();
            var interactions = new InteractionSystem(_data);
            interactions.ApplyOutcome(world, a, b, _data.Interaction("insult"), true);
            interactions.ApplyOutcome(world, a, b, _data.Interaction("insult"), true); // 앙금 60 (사실로 남음)
            Assert.IsNotNull(b.Motives.Find("grudge", a.Id));
            interactions.ApplyOutcome(world, b, a, _data.Interaction("reconcile"), true);
            Assert.IsNull(b.Motives.Find("grudge", a.Id), "화해하면 앙금이 풀린다");
            Assert.AreEqual(1, world.Log.Permanent.Concat(world.Log.Volatile).Count(e => e.SubType == MotiveSystem.ResolvedKind && e.Actors[0] == b.Id));
        }

        [Test]
        public void GentleOneApologizesFirst_AndKindOnesAcceptMore()
        {
            var (world, a, b) = Two();
            var interactions = new InteractionSystem(_data);
            interactions.ApplyOutcome(world, a, b, _data.Interaction("insult"), true); // b → a 앙금 (a가 잘못함)
            var apology = _data.Interaction("apologize");
            Assert.IsTrue(Allowed(world, a, b, "apologize"), "상대가 나에게 앙금이 있으면 사과할 수 있다");
            Assert.IsFalse(Allowed(world, b, a, "apologize"), "앙금을 품은 쪽이 사과할 이유는 없다");

            a.Traits.Add("kind");
            float gentle = interactions.TendencyWeight(world, a, b, apology);
            a.Traits.Clear();
            a.Traits.Add("proud");
            float proud = interactions.TendencyWeight(world, a, b, apology);
            Assert.Greater(gentle, proud * 10f, "온화한 사람이 훨씬 먼저 사과한다");

            b.Traits.Add("kind");
            float acceptKind = interactions.SuccessChance(world, a, b, apology);
            b.Traits.Clear();
            b.Traits.Add("proud");
            float acceptProud = interactions.SuccessChance(world, a, b, apology);
            Assert.Greater(acceptKind, acceptProud + 0.3f, "다정한 사람은 사과를 잘 받아 주고 자존심 센 사람은 잘 안 받는다");

            interactions.ApplyOutcome(world, a, b, apology, true);
            Assert.IsNull(b.Motives.Find("grudge", a.Id), "사과를 받아 주면 앙금이 풀린다");
        }

        [Test]
        public void EverydaySources_ShirkingCoworkerAndFriendAtTheLimit()
        {
            var (world, a, b) = Two();
            a.JobId = b.JobId = "farmer";
            world.Log.Record(world.Clock.Tick, LogType.Decision, "Shirked", 3, new[] { a.Id });
            Assert.IsNotNull(b.Motives.Find("grudge", a.Id), "같은 일터 동료가 태업하면 앙금(일이 내게 몰린다)");

            var (w2, c, d) = Two();
            w2.Relations.Get(c.Id, d.Id).Label = "friend";
            var limit = w2.Log.Record(w2.Clock.Tick, LogType.Threshold, "Stress70", 2, new[] { d.Id });
            var worry = c.Motives.Find("worry", d.Id);
            Assert.IsNotNull(worry, "친구가 한계에 다다르면 걱정");
            var note = w2.Log.Record(w2.Clock.Tick, LogType.Interaction, "test", 1, new[] { d.Id });
            d.StressTrack.Change(note.Id, 80f - d.Stress, w2.Clock.Tick);
            while (w2.Clock.Minute != 0) w2.Tick();
            w2.Tick();
            for (int i = 0; i < 59; i++) w2.Tick();
            Assert.IsNotNull(c.Motives.Find("worry", d.Id), "친구 스트레스가 높으면 걱정이 풀리지 않는다");
        }

        [Test]
        public void LashingOut_LeavesShame()
        {
            var (world, a, b) = Two();
            new InteractionSystem(_data).ApplyOutcome(world, a, b, _data.Interaction("outburst"), true);
            Assert.IsNotNull(a.Motives.Find("shame", null), "화를 터뜨린 사람은 부끄러움이 남는다");
        }
    }
}
