using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Front;
using UnityEngine;
using Kind = Talehold.View.Front.PrologueModel.ShotKind;

namespace Talehold.Tests
{
    /// <summary>부임 장면 (22.7, 22.12 단계 5).</summary>
    public class PrologueModelTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World Prologue(string lord = "세린")
        {
            var m = new RunSetupModel(_data, "first_winter", 4242, false);
            m.SetLordName(lord);
            return m.Build(RunPhase.Prologue);
        }

        [Test]
        public void FirstRun_IntroducesEveryoneOncePairsFirst()
        {
            var world = Prologue();
            var shots = PrologueModel.Shots(world, _data, firstRun: true);
            Assert.AreEqual(Kind.Arrive, shots[0].Kind);
            StringAssert.Contains("세린 영주", shots[0].Caption);
            Assert.AreEqual(Kind.Greet, shots[1].Kind);

            var intro = shots.Skip(2).ToList();
            int pairs = RunSetupModel.StartingPairs(world).Count;
            Assert.IsTrue(intro.Take(pairs).All(s => s.Kind == Kind.Pair && s.Actors.Count == 2), "시작 관계 쌍을 먼저");
            Assert.IsTrue(intro.Skip(pairs).All(s => s.Kind == Kind.Resident), "나머지는 한 명씩");
            CollectionAssert.AreEquivalent(world.Characters.All.Select(c => c.Id), intro.SelectMany(s => s.Actors), "모두 한 번씩 소개");
            CollectionAssert.IsOrdered(intro.Skip(pairs).Select(s => s.Actors[0].Value).ToList(), "나머지는 ID 순");

            var b = _data.Balance.Front;
            Assert.AreEqual(b.PrologueArriveSeconds, shots[0].Seconds);
            Assert.AreEqual(b.ProloguePairSeconds, intro[0].Seconds);
            Assert.AreEqual(b.PrologueResidentSeconds, intro.Last().Seconds);
        }

        [Test]
        public void LaterRun_OnlyArriveAndGreet()
        {
            var shots = PrologueModel.Shots(Prologue(), _data, firstRun: false);
            CollectionAssert.AreEqual(new[] { Kind.Arrive, Kind.Greet }, shots.Select(s => s.Kind));
            Assert.Less(PrologueModel.TotalSeconds(shots), PrologueModel.TotalSeconds(PrologueModel.Shots(Prologue(), _data, true)), "첫 판이 더 길다");
        }

        [Test]
        public void Captions_ComeFromFactsAndData()
        {
            var world = Prologue();
            var shots = PrologueModel.Shots(world, _data, true);
            var pair = RunSetupModel.StartingPairs(world)[0];
            Assert.AreEqual(_data.Strings.Get(pair.TextKey, world.Characters.Get(pair.A).Name, world.Characters.Get(pair.B).Name),
                shots.First(s => s.Kind == Kind.Pair).Caption, "쌍 소개 = 사연 사실 문장");

            var resident = shots.First(s => s.Kind == Kind.Resident);
            var c = world.Characters.Get(resident.Actors[0]);
            StringAssert.StartsWith(c.Name + " · " + _data.Job(c.JobId).Name, resident.Caption);
            StringAssert.EndsWith(_data.Traits.Find(t => t.Id == c.CoreTrait).Name, resident.Caption);
        }

        [Test]
        public void Greeter_IsMostLoyalThenLowestId()
        {
            var world = Prologue();
            var greeter = PrologueModel.Representative(world);
            float top = world.Characters.All.Max(c => c.Loyalty);
            Assert.AreEqual(top, greeter.Loyalty);
            Assert.AreEqual(world.Characters.All.Where(c => c.Loyalty == top).Min(c => c.Id.Value), greeter.Id.Value);
            StringAssert.StartsWith(greeter.Name, PrologueModel.Shots(world, _data, false)[1].Caption);
        }

        [Test]
        public void Prologue_HoldsClockUntilAcknowledge()
        {
            var world = Prologue();
            long start = world.Clock.Tick;
            for (int i = 0; i < 30; i++) world.Tick();
            Assert.AreEqual(start, world.Clock.Tick, "프롤로그 동안 시계가 멈춘다");
            world.Enqueue(new AcknowledgeCommand());
            for (int i = 0; i < 3; i++) world.Tick();
            Assert.AreEqual(RunPhase.Life, world.Run.Phase);
            Assert.Greater(world.Clock.Tick, start, "확인 뒤 생활이 흐른다");
        }
    }
}
