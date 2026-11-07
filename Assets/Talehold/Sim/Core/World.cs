using Talehold.Sim.Characters;

namespace Talehold.Sim.Core
{
    /// <summary>
    /// 시뮬레이션 전체 상태의 루트. View는 이 객체를 읽기만 하고, 변경은 Command로 전달한다.
    /// 한 틱의 처리 순서는 TickPipeline이 정한다 (docs/spec/08-tech-architecture.md 8.4).
    /// </summary>
    public sealed class World
    {
        public SimClock Clock { get; }
        public Rng Rng { get; }
        public IdSequences Ids { get; } = new IdSequences();
        public CommandQueue Commands { get; } = new CommandQueue();
        public EventBus Events { get; } = new EventBus();
        public TickPipeline Pipeline { get; } = new TickPipeline();
        public DailySchedule Daily { get; } = new DailySchedule();
        public CharacterRegistry Characters { get; } = new CharacterRegistry();

        /// <summary>이번 틱에서 자동 일시정지를 요청했는가 (07 7.7). 매 틱 시작 때 지워진다.</summary>
        public bool RequestsPause { get; private set; }

        public World(ulong seed, long startTick = 0)
        {
            Rng = new Rng(seed);
            Clock = new SimClock(startTick);

            Pipeline.Register(TickStage.Commands, new CommandStep());
            Pipeline.Register(TickStage.Clock, new ClockStep());
            Pipeline.Register(TickStage.PublishEvents, new PublishStep());
        }

        /// <summary>View가 입력을 넣는 유일한 입구.</summary>
        public void Enqueue(Command command) => Commands.Enqueue(command, Clock.Tick);

        /// <summary>틱 안에서 시스템이 이벤트를 남긴다. 틱 끝에 발행된다.</summary>
        public void Raise(SimEvent simEvent) => Events.Raise(simEvent, Clock.Tick);

        public void RequestPause() => RequestsPause = true;

        /// <summary>게임 1분 진행.</summary>
        public void Tick()
        {
            RequestsPause = false;
            Pipeline.Run(this);
        }

        sealed class CommandStep : ITickSystem
        {
            public void Tick(World world) => world.Commands.ProcessAll(world);
        }

        sealed class ClockStep : ITickSystem
        {
            public void Tick(World world)
            {
                world.Clock.Advance();
                world.Daily.RunDue(world);
            }
        }

        sealed class PublishStep : ITickSystem
        {
            public void Tick(World world) => world.Events.Flush();
        }
    }
}
