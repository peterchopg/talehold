using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    public class ScheduleAndRunTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static Character Person(params string[] traits)
        {
            var c = new Character(new CharacterId(1), "t", "T", "human", "adult");
            c.Traits.AddRange(traits);
            return c;
        }

        static int At(int hour) => hour * SimClock.MinutesPerHour;

        // ---------- 일과 ----------

        [Test]
        public void Schedule_DefaultDayMatchesSpec()
        {
            var s = new Schedule(_data.Schedule);
            var c = Person();
            Assert.AreEqual(SlotIds.Meal, s.SlotAt(c, At(7)));
            Assert.AreEqual(SlotIds.Work, s.SlotAt(c, At(9)));
            Assert.AreEqual(SlotIds.Meal, s.SlotAt(c, At(12)));
            Assert.AreEqual(SlotIds.Work, s.SlotAt(c, At(17)));
            Assert.AreEqual(SlotIds.Meal, s.SlotAt(c, At(18)));
            Assert.AreEqual(SlotIds.Free, s.SlotAt(c, At(21)));
            Assert.AreEqual(SlotIds.Sleep, s.SlotAt(c, At(23)));
            Assert.AreEqual(SlotIds.Sleep, s.SlotAt(c, At(3)));
        }

        [Test]
        public void Schedule_TrainingTakesLastTwoWorkHours()
        {
            var s = new Schedule(_data.Schedule);
            var c = Person();
            c.TrainingSkill = "melee";
            Assert.AreEqual(SlotIds.Work, s.SlotAt(c, At(15)));
            Assert.AreEqual(SlotIds.Train, s.SlotAt(c, At(16)));
            Assert.AreEqual(SlotIds.Train, s.SlotAt(c, At(17)));
            Assert.AreEqual(SlotIds.Work, s.SlotAt(c, At(10)), "오전 근무는 그대로");

            s.Variant = "long";
            Assert.AreEqual(SlotIds.Work, s.SlotAt(c, At(16)));
            Assert.AreEqual(SlotIds.Train, s.SlotAt(c, At(17)), "연장이면 17~19");
            s.Variant = "short";
            Assert.AreEqual(SlotIds.Train, s.SlotAt(c, At(14)), "단축이면 14~16");
        }

        [Test]
        public void Schedule_NightOwlSleepsTwoHoursLater()
        {
            var s = new Schedule(_data.Schedule);
            var owl = Person("night_owl");
            Assert.AreEqual(SlotIds.Free, s.SlotAt(owl, At(22)));
            Assert.AreEqual(SlotIds.Free, s.SlotAt(owl, At(23)));
            Assert.AreEqual(SlotIds.Sleep, s.SlotAt(owl, At(0)));
            Assert.AreEqual(SlotIds.Sleep, s.SlotAt(owl, At(7)), "수면이 00~08로 밀려 아침 식사 칸을 덮는다");
            Assert.AreEqual(SlotIds.Work, s.SlotAt(owl, At(8)));
        }

        [Test]
        public void Schedule_InputsFollowSpecTable()
        {
            var s = new Schedule(_data.Schedule);
            var c = Person();
            Assert.AreEqual(1f, s.Input(c, At(9), "work"));
            Assert.AreEqual(0.2f, s.Input(c, At(20), "work"), 0.0001);
            Assert.AreEqual(0.3f, s.Input(c, At(9), "meal"), 0.0001);
            Assert.AreEqual(1f, s.Input(c, At(23), "sleep"));
            Assert.AreEqual(0.3f, s.Input(c, At(9), "sleep"), 0.0001);
        }

        [Test]
        public void ScheduleValidator_CatchesGapsAndOverlaps()
        {
            var errors = new List<DataError>();
            var data = new GameData
            {
                Traits = _data.Traits,
                Schedule = new ScheduleDef
                {
                    Variants = new Dictionary<string, List<ScheduleBlockDef>>
                    {
                        ["default"] = new List<ScheduleBlockDef>
                        {
                            new ScheduleBlockDef { From = 6, To = 12, Slot = "work" },
                            new ScheduleBlockDef { From = 11, To = 20, Slot = "free" },
                        },
                    },
                    Inputs = _data.Schedule.Inputs,
                },
            };
            Validator.Validate(data, errors);
            Assert.IsTrue(errors.Any(e => e.Message.Contains("11시가 2번")), string.Join("\n", errors));
            Assert.IsTrue(errors.Any(e => e.Message.Contains("0시가 0번")), string.Join("\n", errors));
        }

        // ---------- 런 단계 ----------

        [Test]
        public void Run_AllowsOnlySpecTransitions()
        {
            var world = new World(1UL, 0, RunPhase.Prologue);
            Assert.Throws<InvalidOperationException>(() => world.Run.TransitionTo(world, RunPhase.Battle));
            world.Run.TransitionTo(world, RunPhase.Life);
            Assert.Throws<InvalidOperationException>(() => world.Run.TransitionTo(world, RunPhase.Muster));
            world.Run.TransitionTo(world, RunPhase.WaveAlert);
            Assert.AreEqual(RunPhase.WaveAlert, world.Run.Phase);
        }

        [Test]
        public void Run_ClockStopsInPrologueAndAcknowledgeStartsLife()
        {
            var world = new World(1UL, At(6), RunPhase.Prologue);
            for (int i = 0; i < 10; i++) world.Tick();
            Assert.AreEqual(At(6), world.Clock.Tick, "프롤로그에서는 시계가 멈춘다");

            world.Enqueue(new AcknowledgeCommand());
            world.Tick();
            Assert.AreEqual(RunPhase.Life, world.Run.Phase);
            Assert.AreEqual(At(6) + 1, world.Clock.Tick, "확인한 틱부터 시계가 흐른다");
        }

        [Test]
        public void Run_WaveAlertPausesAndConfirmStartsMuster()
        {
            var world = new World(1UL);
            var changes = new List<PhaseChanged>();
            world.Events.Subscribe(batch => changes.AddRange(batch.OfType<PhaseChanged>()));

            world.Daily.At(8, 0, "test-alert", w => w.Run.TransitionTo(w, RunPhase.WaveAlert));
            for (int i = 0; i < At(8); i++) world.Tick();

            Assert.AreEqual(RunPhase.WaveAlert, world.Run.Phase);
            Assert.IsTrue(world.RequestsPause, "경보는 항상 자동 일시정지");
            long frozen = world.Clock.Tick;
            world.Tick();
            Assert.AreEqual(frozen, world.Clock.Tick);

            world.Enqueue(new AcknowledgeCommand());
            world.Tick();
            Assert.AreEqual(1, world.Commands.LastRejections.Count, "경보 중 Acknowledge는 거절");

            world.Enqueue(new ConfirmDeploymentCommand());
            world.Tick();
            Assert.AreEqual(RunPhase.Muster, world.Run.Phase);
            Assert.AreEqual(frozen + 1, world.Clock.Tick);
            CollectionAssert.AreEqual(new[] { RunPhase.WaveAlert, RunPhase.Muster }, changes.Select(c => c.To));
        }

        [Test]
        public void Run_BattleResultGoesToEndingAfterFinalBattle()
        {
            var world = new World(1UL);
            world.Run.TransitionTo(world, RunPhase.WaveAlert);
            world.Run.TransitionTo(world, RunPhase.Muster);
            world.Run.TransitionTo(world, RunPhase.Battle);
            world.Run.TransitionTo(world, RunPhase.BattleResult);

            world.Enqueue(new AcknowledgeCommand());
            world.Tick();
            Assert.AreEqual(RunPhase.Life, world.Run.Phase);

            world.Run.TransitionTo(world, RunPhase.WaveAlert);
            world.Run.TransitionTo(world, RunPhase.Muster);
            world.Run.TransitionTo(world, RunPhase.Battle);
            world.Run.TransitionTo(world, RunPhase.BattleResult);
            world.Run.FinalBattleDone = true;
            world.Enqueue(new AcknowledgeCommand());
            world.Tick();
            Assert.AreEqual(RunPhase.Ending, world.Run.Phase);
        }

        [Test]
        public void Run_FallenGoesToChronicleThenOver()
        {
            var world = new World(1UL);
            world.Run.TransitionTo(world, RunPhase.Fallen);
            Assert.IsTrue(world.RequestsPause);
            Assert.AreEqual(RunPhase.Chronicle, world.Run.Phase, "함락 → 즉시 연대기");
            world.Enqueue(new AcknowledgeCommand());
            world.Tick();
            Assert.AreEqual(RunPhase.Over, world.Run.Phase);
        }
    }
}
