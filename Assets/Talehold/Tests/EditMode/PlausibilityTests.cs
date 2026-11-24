using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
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
    /// <summary>17.2 납득 규칙 (17.9 단계 2): 대상의 근거·마음의 짐·언쟁 악화.</summary>
    public class PlausibilityTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>자유 시간(19시), 두 사람만, b는 a 곁 2칸. a는 스트레스 95, 욕구는 모두 참.</summary>
        static (World world, Character a, Character b, LogEntry note) Stressed(float affinity)
        {
            var world = NewRun.Create(_data, 11, "first_winter", RunPhase.Life);
            var a = world.Characters.All[0];
            var b = world.Characters.All[1];
            foreach (var other in world.Characters.All.Skip(2)) other.Status = CharacterStatus.Away;
            while (world.Clock.Hour != 19) world.Clock.Advance();
            foreach (var t in new[] { new Tile(a.Position.X + 2, a.Position.Y), new Tile(a.Position.X - 2, a.Position.Y), new Tile(a.Position.X, a.Position.Y + 2) })
                if (world.Map.Grid.InBounds(t) && world.Map.Grid.IsWalkable(t)) { b.Position = t; break; }
            for (int i = 0; i < a.Needs.Length; i++) a.Needs[i] = Character.NeedMax;
            a.Traits.Clear();
            a.Traits.Add("sharp_tongue");
            var note = world.Log.Record(world.Clock.Tick, LogType.Interaction, "test", 1, new[] { a.Id, b.Id });
            a.StressTrack.Change(note.Id, 95f - a.Stress, world.Clock.Tick);
            foreach (var r in new[] { world.Relations.Get(a.Id, b.Id), world.Relations.Get(b.Id, a.Id) })
                r.AddAffinity(note.Id, affinity - r.Affinity.Value, world.Clock.Tick);
            return (world, a, b, note);
        }

        static void AddBurden(World world, Character c, string moodId, EntryId source) =>
            c.MoodFactors.Add(_data.MoodFactors.First(m => m.Id == moodId), world.Clock.Tick, 1f, 0, source);

        [Test]
        public void Friends_NeverLashOutAtEachOther_EvenAtStress95()
        {
            var (world, a, b, note) = Stressed(40f);
            AddBurden(world, a, "insulted", note.Id); // 다른 일로 마음이 무겁다
            Assert.IsNull(TargetSelection.Outburst(world, a, _data.Balance.Ai.Targets).target, "잘 지내는 사람은 폭발 대상이 아니다 (N2)");
            var system = new DecisionSystem(_data);
            for (int i = 0; i < 20; i++)
            {
                a.Action = null;
                var trace = system.Decide(world, a, StartReason.Initial);
                Assert.AreNotEqual("X3_Outburst", trace.Chosen.ActionId, "친구에게 화를 터뜨리지 않는다");
            }
        }

        [Test]
        public void Enemy_WithBasis_CanBeTheTarget()
        {
            var (world, a, b, note) = Stressed(-30f);
            Assert.AreEqual(b.Id, TargetSelection.Outburst(world, a, _data.Balance.Ai.Targets).target?.Id, "호감 −30이면 근거가 있다");

            var (w2, a2, b2, n2) = Stressed(0f);
            Assert.IsNull(TargetSelection.Outburst(w2, a2, _data.Balance.Ai.Targets).target, "그냥 아는 사이(호감 0)는 근거가 없다");
            var insult = w2.Log.Record(w2.Clock.Tick, LogType.Interaction, "insult", 3, new[] { b2.Id, a2.Id });
            a2.Memories.Add(w2, _data.Memory("Insulted"), b2.Id, insult.Id, _data.Balance.Memory);
            Assert.AreEqual(b2.Id, TargetSelection.Outburst(w2, a2, _data.Balance.Ai.Targets).target?.Id, "그 사람에게 모욕당한 기억이 근거가 된다");
        }

        [Test]
        public void NoBurden_NoBreakdown_AndVentNamesTheBurden()
        {
            var (world, a, b, note) = Stressed(40f);
            foreach (var id in a.MoodFactors.Items.Select(f => f.DefId).Distinct().ToList()) a.MoodFactors.Remove(id);
            Assert.AreEqual(0f, Burden.Value(a));
            var system = new DecisionSystem(_data);
            for (int i = 0; i < 10; i++)
            {
                a.Action = null;
                var id = system.Decide(world, a, StartReason.Initial).Chosen.ActionId;
                Assert.IsFalse(id.StartsWith("X"), $"마음의 짐이 없으면 스트레스 95여도 붕괴 행동이 없다 ({id})");
            }

            var died = world.Log.Record(world.Clock.Tick, LogType.Death, "Death", 4, new[] { b.Id });
            AddBurden(world, a, "friend_died", died.Id);
            Assert.Greater(Burden.Value(a), 5f);
            DecisionTrace vent = null;
            for (int i = 0; i < 20 && vent == null; i++)
            {
                a.Action = null;
                var t = system.Decide(world, a, StartReason.Initial);
                if (t.Chosen.ActionId == "X5_Vent") vent = t;
            }
            Assert.IsNotNull(vent, "근거 있는 대상이 없으면 혼자 화풀이를 한다");
            Assert.IsTrue(vent.Chosen.Factors.Any(f => f.LabelKey == "input.self.burden"), "[왜?]에 마음의 짐");

            for (int i = 0; i < 25 && !a.Action.Completed; i++) world.Tick();
            var relief = world.Log.Permanent.Concat(world.Log.Volatile).LastOrDefault(e => e.SubType == "StressRelieved");
            Assert.IsNotNull(relief, "화풀이를 마치면 스트레스가 내려간다");
            Assert.IsTrue(relief.Causes.Any(c => c.Entry == died.Id), "화풀이 사실의 원인 = 짐의 출처(친구의 죽음)");
        }

        [Test]
        public void ArgueEscalation_NeedsBasisNotJustStress()
        {
            var esc = _data.Interaction("argue").Escalate;
            var (world, a, b, note) = Stressed(40f);
            Assert.IsFalse(DslEvaluator.Test(esc.ParsedCondition, new InteractionContext(world, a, b)), "친구 사이는 스트레스 95여도 주먹다짐으로 번지지 않는다");
            var (w2, a2, b2, _) = Stressed(-15f);
            Assert.IsTrue(DslEvaluator.Test(esc.ParsedCondition, new InteractionContext(w2, a2, b2)), "스트레스 + 싫어함(−15)이면 번질 수 있다");
        }
    }
}
