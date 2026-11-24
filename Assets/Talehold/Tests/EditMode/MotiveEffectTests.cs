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

namespace Talehold.Tests
{
    /// <summary>04 4.15 단계 11: 동기 가산·사교 대상 기울기·대화 경향·[왜?] 원인.</summary>
    public class MotiveEffectTests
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
            b.Position = a.Position;
            foreach (var t in new[] { new Tile(a.Position.X + 2, a.Position.Y), new Tile(a.Position.X - 2, a.Position.Y), new Tile(a.Position.X, a.Position.Y + 2) })
                if (world.Map.Grid.InBounds(t) && world.Map.Grid.IsWalkable(t)) { b.Position = t; break; }
            return (world, a, b);
        }

        static ActionDef Action(string id) => _data.Actions.First(x => x.Id == id);

        [Test]
        public void Worry_BoostsHelpingThatFriend_Only()
        {
            var (world, a, b) = Two();
            var c = world.Characters.All[2];
            world.Relations.Get(a.Id, b.Id).Label = "friend";
            Aftermath.Injure(world, _data, b, InjuryLevel.Severe); // 걱정 50
            var toB = MotiveEffects.ActionBonus(_data, a, Action("L8_Help"), b.Id);
            Assert.IsNotNull(toB, "걱정되는 친구를 돕는 점수가 오른다");
            Assert.AreEqual(15f * 0.5f, toB.Sum(f => f.Delta), 0.01f);
            Assert.AreEqual(FactorKind.Motive, toB[0].Kind);
            Assert.IsNull(MotiveEffects.ActionBonus(_data, a, Action("L8_Help"), c.Id), "다른 사람을 돕는 점수는 그대로");
        }

        [Test]
        public void Grief_WeighsOnWork()
        {
            var (world, a, b) = Two();
            world.Relations.Get(a.Id, b.Id).Label = "friend";
            Aftermath.Kill(world, _data, b, "Death"); // 슬픔 60
            var work = MotiveEffects.ActionBonus(_data, a, Action("L1_Work"), null);
            Assert.IsNotNull(work);
            Assert.Less(work.Sum(f => f.Delta), 0f, "슬픔은 근무 점수를 깎는다");
        }

        [Test]
        public void Grudge_LowersSocialTarget_AndTiltsTowardArguments()
        {
            var (world, a, b) = Two();
            var interactions = new InteractionSystem(_data);
            var (t0, s0) = interactions.SelectSocialTarget(world, b);
            Assert.AreEqual(a.Id, t0?.Id, "평소엔 곁의 a와 대화하려 한다");

            interactions.ApplyOutcome(world, a, b, _data.Interaction("insult"), true);
            interactions.ApplyOutcome(world, a, b, _data.Interaction("insult"), true); // b → a 앙금 60
            var fact = world.Log.Record(world.Clock.Tick, Talehold.Sim.Log.LogType.Interaction, "test", 1, new[] { a.Id, b.Id });
            var r = world.Relations.Get(b.Id, a.Id);
            r.AddAffinity(fact.Id, -r.Affinity.Value, world.Clock.Tick); // 관계는 0으로 맞춰 동기 효과만 본다
            float grudge = b.Motives.Find("grudge", a.Id).Intensity;
            Assert.AreEqual(60f, grudge, 0.01f);

            var (t1, s1) = interactions.SelectSocialTarget(world, b);
            float r0 = 0f;
            Assert.Less(s1, s0 + 1e-4f, "앙금이 있는 사람은 사교 대상 점수가 낮다");
            Assert.AreEqual(1f + (2f - 1f) * 0.6f, MotiveEffects.Tendency(_data, b, a.Id, "argue"), 1e-4f, "앙금 → 언쟁 경향 ×1.6");
            Assert.AreEqual(1f + (0.5f - 1f) * 0.6f, MotiveEffects.Tendency(_data, b, a.Id, "chat"), 1e-4f, "잡담은 줄어든다");
            Assert.AreEqual(1f, MotiveEffects.Tendency(_data, a, b.Id, "argue"), 1e-4f, "앙금이 없는 쪽은 그대로");
            Assert.AreEqual(0f, r0);
        }

        [Test]
        public void MotiveFactor_BecomesDecisionCause()
        {
            var (world, a, b) = Two();
            world.Relations.Get(a.Id, b.Id).Label = "friend";
            var injury = Aftermath.Injure(world, _data, b, InjuryLevel.Severe);
            var worry = a.Motives.Find("worry", b.Id);
            var factors = new List<ScoreFactor>(MotiveEffects.ActionBonus(_data, a, Action("L8_Help"), b.Id));
            var score = new ActionScore("L8_Help", b.Id, 50f, factors);
            var causes = DecisionCauses.Build(world, a, score, Action("L8_Help"));
            Assert.IsTrue(causes.Any(x => x.Entry == worry.CauseEntry && x.Kind == CauseKind.Motive), "[왜?]: 걱정을 만든 사실(부상)");
            Assert.AreEqual(injury.Id, worry.CauseEntry);
        }
    }
}
