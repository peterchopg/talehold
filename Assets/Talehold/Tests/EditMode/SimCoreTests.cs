using System.Collections.Generic;
using NUnit.Framework;
using Talehold.Sim.Core;

namespace Talehold.Tests
{
    public class SimCoreTests
    {
        sealed class AddCommand : Command
        {
            public int Amount;
        }

        sealed class OtherCommand : Command { }

        sealed class NoteEvent : SimEvent
        {
            public string Text;
        }

        sealed class RecordingSystem : ITickSystem
        {
            readonly List<string> _log;
            readonly string _name;

            public RecordingSystem(List<string> log, string name)
            {
                _log = log;
                _name = name;
            }

            public void Tick(World world) => _log.Add(_name);
        }

        // ---------- IDs ----------

        [Test]
        public void Ids_StartAtOneAndNeverRepeat()
        {
            var ids = new IdSequences();
            Assert.AreEqual(new CharacterId(1), ids.NextCharacter());
            Assert.AreEqual(new CharacterId(2), ids.NextCharacter());
            Assert.AreEqual(new EntryId(1), ids.NextEntry());
            Assert.IsFalse(default(CharacterId).IsValid);
        }

        [Test]
        public void Ids_SortByValue()
        {
            var list = new List<CharacterId> { new CharacterId(3), new CharacterId(1), new CharacterId(2) };
            list.Sort();
            CollectionAssert.AreEqual(new[] { new CharacterId(1), new CharacterId(2), new CharacterId(3) }, list);
        }

        // ---------- Commands ----------

        [Test]
        public void Commands_AppliedInArrivalOrderAtStartOfNextTick()
        {
            var world = new World(1UL);
            var applied = new List<int>();
            world.Commands.Register<AddCommand>((w, c) =>
            {
                applied.Add(c.Amount);
                return CommandResult.Ok();
            });

            world.Enqueue(new AddCommand { Amount = 1 });
            world.Enqueue(new AddCommand { Amount = 2 });
            Assert.IsEmpty(applied, "Command는 Tick 전에는 적용되지 않는다");

            world.Tick();

            CollectionAssert.AreEqual(new[] { 1, 2 }, applied);
            Assert.AreEqual(2, world.Commands.History.Count);
            Assert.AreEqual(0, world.Commands.History[0].AppliedTick, "1단계는 시계 진행 전에 처리된다");
        }

        [Test]
        public void Commands_UnknownTypeIsRejectedAndReported()
        {
            var world = new World(1UL);
            world.Enqueue(new OtherCommand());
            world.Tick();

            Assert.AreEqual(1, world.Commands.LastRejections.Count);
            Assert.AreEqual("err.unknown_command", world.Commands.LastRejections[0].Result.ErrorKey);

            world.Tick();
            Assert.AreEqual(0, world.Commands.LastRejections.Count, "거절 목록은 매 틱 새로 채운다");
        }

        [Test]
        public void Commands_EnqueuedDuringProcessingWaitForNextTick()
        {
            var world = new World(1UL);
            var applied = new List<int>();
            world.Commands.Register<AddCommand>((w, c) =>
            {
                applied.Add(c.Amount);
                if (c.Amount == 1) w.Enqueue(new AddCommand { Amount = 2 });
                return CommandResult.Ok();
            });

            world.Enqueue(new AddCommand { Amount = 1 });
            world.Tick();
            CollectionAssert.AreEqual(new[] { 1 }, applied);

            world.Tick();
            CollectionAssert.AreEqual(new[] { 1, 2 }, applied);
        }

        // ---------- EventBus ----------

        [Test]
        public void Events_PublishedOnceAtEndOfTick()
        {
            var world = new World(1UL);
            var batches = new List<IReadOnlyList<SimEvent>>();
            world.Events.Subscribe(batch => batches.Add(batch));

            var log = new List<string>();
            world.Pipeline.Register(TickStage.Decisions, new RecordingSystem(log, "decide"));
            world.Pipeline.Register(TickStage.Decisions, new RaiseSystem("a"));
            world.Pipeline.Register(TickStage.Thresholds, new RaiseSystem("b"));

            world.Tick();

            Assert.AreEqual(1, batches.Count, "한 틱의 이벤트는 한 번에 발행된다");
            Assert.AreEqual(2, batches[0].Count);
            Assert.AreEqual("a", ((NoteEvent)batches[0][0]).Text);
            Assert.AreEqual(1, batches[0][0].Tick, "이벤트에는 시계 진행 뒤의 틱이 찍힌다");
        }

        [Test]
        public void Events_NoSubscriberCallWhenNothingRaised()
        {
            var world = new World(1UL);
            int calls = 0;
            world.Events.Subscribe(_ => calls++);
            world.Tick();
            Assert.AreEqual(0, calls);
        }

        sealed class RaiseSystem : ITickSystem
        {
            readonly string _text;
            public RaiseSystem(string text) => _text = text;
            public void Tick(World world) => world.Raise(new NoteEvent { Text = _text });
        }

        // ---------- TickPipeline ----------

        [Test]
        public void Pipeline_RunsStagesInSpecOrderRegardlessOfRegistrationOrder()
        {
            var world = new World(1UL);
            var log = new List<string>();
            world.Pipeline.Register(TickStage.FactReactions, new RecordingSystem(log, "facts"));
            world.Pipeline.Register(TickStage.Decay, new RecordingSystem(log, "decay"));
            world.Pipeline.Register(TickStage.Movement, new RecordingSystem(log, "move"));
            world.Pipeline.Register(TickStage.Decisions, new RecordingSystem(log, "decide-1"));
            world.Pipeline.Register(TickStage.Decisions, new RecordingSystem(log, "decide-2"));

            world.Tick();

            CollectionAssert.AreEqual(new[] { "decay", "decide-1", "decide-2", "move", "facts" }, log);
        }

        [Test]
        public void Pipeline_HourlyStageRunsOnlyOnTheHour()
        {
            var world = new World(1UL, 6 * SimClock.MinutesPerHour); // 06:00
            var log = new List<string>();
            world.Pipeline.Register(TickStage.Hourly, new RecordingSystem(log, "hourly"));

            for (int i = 0; i < 120; i++) world.Tick(); // 06:01 ~ 08:00

            Assert.AreEqual(2, log.Count, "07:00, 08:00 두 번");
        }

        [Test]
        public void DailySchedule_RunsEachEntryOncePerDayInRegistrationOrder()
        {
            var world = new World(1UL, 0);
            var log = new List<string>();
            world.Daily.At(18, 0, "payroll", w => log.Add($"{w.Clock.Day}:payroll"));
            world.Daily.At(6, 0, "autosave", w => log.Add($"{w.Clock.Day}:autosave"));
            world.Daily.At(6, 0, "relief", w => log.Add($"{w.Clock.Day}:relief"));

            for (int i = 0; i < 2 * SimClock.MinutesPerDay; i++) world.Tick();

            CollectionAssert.AreEqual(new[]
            {
                "1:autosave", "1:relief", "1:payroll",
                "2:autosave", "2:relief", "2:payroll",
            }, log);
        }

        [Test]
        public void World_RequestPauseIsClearedNextTick()
        {
            var world = new World(1UL);
            world.Daily.At(0, 1, "alert", w => w.RequestPause());

            world.Tick();
            Assert.IsTrue(world.RequestsPause);

            world.Tick();
            Assert.IsFalse(world.RequestsPause);
        }

        [Test]
        public void World_SameSeedAndCommandsGiveSameHistory()
        {
            List<string> Run()
            {
                var world = new World(42UL);
                var trace = new List<string>();
                world.Commands.Register<AddCommand>((w, c) =>
                {
                    trace.Add($"{w.Clock.Tick}:{c.Amount}:{w.Rng[RngStream.Events].NextInt(100)}");
                    return CommandResult.Ok();
                });
                for (int i = 0; i < 50; i++)
                {
                    if (i % 7 == 0) world.Enqueue(new AddCommand { Amount = i });
                    world.Tick();
                }
                return trace;
            }

            CollectionAssert.AreEqual(Run(), Run());
        }
    }
}
