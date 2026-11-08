using System;
using System.Collections.Generic;

namespace Talehold.Sim.Core
{
    /// <summary>
    /// 한 틱의 처리 단계. 순서는 docs/spec/08-tech-architecture.md 8.4의 표와 같다.
    /// 단계를 추가하거나 순서를 바꾸면 명세 표를 먼저 고친다.
    /// </summary>
    public enum TickStage
    {
        Commands = 1,
        Clock = 2,
        Decay = 3,
        ActionProgress = 4,
        Decisions = 5,
        Movement = 6,
        Hourly = 7,
        Thresholds = 8,
        FactReactions = 9,
        PhaseTransition = 10,
        PublishEvents = 11,
    }

    /// <summary>파이프라인의 한 단계에 끼워지는 시스템.</summary>
    public interface ITickSystem
    {
        void Tick(World world);
    }

    /// <summary>
    /// 단계 순서대로 시스템을 실행한다. 같은 단계 안에서는 등록한 순서대로 실행한다.
    /// Hourly 단계는 분이 0일 때만 실행한다.
    /// 런 단계의 시계가 멈춰 있으면(02 2.3) Commands와 PublishEvents만 실행한다.
    /// </summary>
    public sealed class TickPipeline
    {
        static readonly TickStage[] Order = (TickStage[])Enum.GetValues(typeof(TickStage));

        readonly List<ITickSystem>[] _systems;

        public TickPipeline()
        {
            _systems = new List<ITickSystem>[Order.Length];
            for (int i = 0; i < _systems.Length; i++) _systems[i] = new List<ITickSystem>();
        }

        public void Register(TickStage stage, ITickSystem system)
        {
            if (system == null) throw new ArgumentNullException(nameof(system));
            _systems[IndexOf(stage)].Add(system);
        }

        public IReadOnlyList<ITickSystem> SystemsAt(TickStage stage) => _systems[IndexOf(stage)];

        public void Run(World world)
        {
            for (int i = 0; i < Order.Length; i++)
            {
                var stage = Order[i];
                bool alwaysRuns = stage == TickStage.Commands || stage == TickStage.PublishEvents;
                // Commands 단계에서 단계가 바뀔 수 있으므로 매 단계마다 다시 확인한다.
                if (!alwaysRuns && (!world.Run.ClockRuns || world.Decisions.HasUrgent)) continue; // urgent 결정 중에는 시계가 멈춘다 (05 5.7)
                if (stage == TickStage.Hourly && world.Clock.Minute != 0) continue;
                foreach (var system in _systems[i]) system.Tick(world);
            }
        }

        static int IndexOf(TickStage stage)
        {
            int index = (int)stage - 1;
            if (index < 0 || index >= Order.Length) throw new ArgumentOutOfRangeException(nameof(stage), stage, null);
            return index;
        }
    }

    /// <summary>
    /// 하루 중 정해진 시각에 한 번씩 실행할 일 (02 2.4 "하루의 고정 처리 순서").
    /// 같은 시각에 여러 개면 등록한 순서대로 실행한다.
    /// </summary>
    public sealed class DailySchedule
    {
        readonly struct Entry
        {
            public readonly int MinuteOfDay;
            public readonly string Name;
            public readonly Action<World> Run;

            public Entry(int minuteOfDay, string name, Action<World> run)
            {
                MinuteOfDay = minuteOfDay;
                Name = name;
                Run = run;
            }
        }

        readonly List<Entry> _entries = new List<Entry>();

        public void At(int hour, int minute, string name, Action<World> run)
        {
            if (hour < 0 || hour > 23) throw new ArgumentOutOfRangeException(nameof(hour));
            if (minute < 0 || minute > 59) throw new ArgumentOutOfRangeException(nameof(minute));
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("name is required", nameof(name));
            if (run == null) throw new ArgumentNullException(nameof(run));
            _entries.Add(new Entry(hour * SimClock.MinutesPerHour + minute, name, run));
        }

        public void RunDue(World world)
        {
            int now = world.Clock.MinuteOfDay;
            foreach (var entry in _entries)
                if (entry.MinuteOfDay == now) entry.Run(world);
        }
    }
}
