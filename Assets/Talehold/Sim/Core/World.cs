using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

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

        /// <summary>기억이 생긴 순간 (동기 계기, 04 4.15). 기억 목록과 기억.</summary>
        public event System.Action<Characters.MemoryList, Characters.Memory> MemoryAdded;
        internal void OnMemoryAdded(Characters.MemoryList list, Characters.Memory m) => MemoryAdded?.Invoke(list, m);
        public CharacterRegistry Characters { get; } = new CharacterRegistry();
        public RunState Run { get; }

        /// <summary>World.Tick()을 부른 횟수 (전투 스텝 포함). 입력 기록의 시각 (08 8.8 구현 규칙).</summary>
        public long Ticks { get; private set; }

        /// <summary>들어온 입력 기록 (저장, 08 8.8).</summary>
        public Save.InputLog Inputs { get; } = new Save.InputLog();

        /// <summary>런을 만든 설정. NewRun으로 만들지 않은 시스템 테스트 런은 null.</summary>
        public Save.RunSetup Setup { get; internal set; }

        /// <summary>런 옵션 (튜토리얼 등).</summary>
        public RunOptions Options { get; internal set; } = new RunOptions();
        public Economy.FarmSystem Farm { get; internal set; }
        public Economy.ProductionSystem Production { get; internal set; }
        public Economy.TimberSearch Timber { get; internal set; }
        public Economy.OutdoorGathering Outdoor { get; internal set; }
        public Economy.TerrainWork TerrainWork { get; internal set; }
        /// <summary>산출 더미와 나르기 (20.4 2단계).</summary>
        public Economy.HaulSystem Haul { get; internal set; }

        /// <summary>요새 맵. 맵을 쓰지 않는 시스템 테스트에서는 null이다.</summary>
        public FortressMap Map { get; private set; }

        /// <summary>주민 사이의 방향 관계 (05 5.1). 관계를 쓰지 않는 테스트에서는 비어 있다.</summary>
        public Social.RelationRegistry Relations { get; } = new Social.RelationRegistry();
        /// <summary>요새 단위 지표 캐시 (05 5.6). 매 정시 갱신.</summary>
        public Social.FortressMetrics Metrics { get; } = new Social.FortressMetrics();
        /// <summary>화자별 대사 사용 기록 (05 5.9).</summary>
        public Social.LineHistory Lines { get; } = new Social.LineHistory();

        /// <summary>쌍별 상호작용 이력 (05 5.3 쿨다운·하루 상한).</summary>
        public Social.InteractionHistory Interactions { get; } = new Social.InteractionHistory();

        /// <summary>지금 정책 (13.9). NewRun이 정의의 기본값으로 채운다.</summary>
        public Economy.PolicyState Policies { get; } = new Economy.PolicyState();

        /// <summary>요새 경제 (13). 경제를 쓰지 않는 시스템 테스트에서는 null이다.</summary>
        public Economy.EconomyState Economy { get; private set; }

        /// <summary>저장한 배치 계획 (06 6.5). 없으면 확정할 때 기본 계획.</summary>
        public Combat.DeploymentPlan Deployment { get; internal set; }

        /// <summary>파손된 시설 (06 6.10). 수리(13.10) 전까지 쓸 수 없다.</summary>
        public System.Collections.Generic.SortedSet<string> DamagedFacilities { get; } = new System.Collections.Generic.SortedSet<string>(StringComparer.Ordinal);

        /// <summary>캠페인 웨이브 구성 (06 6.9). 캠페인이 없으면 비어 있다.</summary>
        public System.Collections.Generic.List<Combat.WavePlan> Waves { get; } = new System.Collections.Generic.List<Combat.WavePlan>();

        /// <summary>웨이브 ID → 정찰 보고서 (06 6.4).</summary>
        public System.Collections.Generic.SortedDictionary<string, Combat.ScoutReport> Reports { get; } =
            new System.Collections.Generic.SortedDictionary<string, Combat.ScoutReport>(StringComparer.Ordinal);

        /// <summary>스토리텔러: 긴장도와 페이싱 (05 5.7).</summary>
        public Events.Storyteller Storyteller { get; private set; } = new Events.Storyteller();

        /// <summary>대기 중인 성주 결정 (05 5.7). urgent가 있으면 생활 시계가 멈춘다.</summary>
        public Events.DecisionQueue Decisions { get; } = new Events.DecisionQueue();

        /// <summary>스토리렛 장부 (05 5.7, 08 8.5): 발생 기록·쿨다운·대기 사실·대기 장면.</summary>
        public Events.StoryletLedger StoryletLedger { get; } = new Events.StoryletLedger();

        /// <summary>성주의 짬 (24.3). 바꾸는 함수는 모두 사실 ID를 받는다.</summary>
        public Lord.LordState Lord { get; } = new Lord.LordState();

        /// <summary>성주가 연 자리의 기록 (24.4). 끝나거나 접힌 자리도 런 끝까지 남는다.</summary>
        public Lord.OccasionBook Occasions { get; } = new Lord.OccasionBook();

        /// <summary>전투가 끝난 스텝에 부르는 여파 처리 (NewRun이 붙인다).</summary>
        public Action<World, Combat.BattleSim> AftermathRunner { get; set; }

        /// <summary>진행 중인 전투. Battle 단계에서만 있다.</summary>
        public Combat.BattleSim Battle { get; internal set; }

        public void AttachEconomy(Economy.EconomyState economy)
        {
            if (Economy != null) throw new InvalidOperationException("경제는 한 번만 붙인다");
            Economy = economy;
            Daily.At(0, 0, "economy-close-day", w => w.Economy.CloseDay(w)); // 하루치 세수 사실 (13.11)
        }

        public void AttachMap(MapDef def, IReadOnlyList<FurnitureDef> furniture = null,
            IReadOnlyList<FacilityDef> facilities = null, PlaceholderArtBalance scenery = null)
            => AttachMap(new FortressMap(def, furniture, facilities, scenery));

        internal void AttachMap(FortressMap map)
        {
            if (Map != null) throw new InvalidOperationException("맵은 한 번만 붙인다");
            Map = map;
        }

        /// <summary>이번 틱에서 자동 일시정지를 요청했는가 (07 7.7). 매 틱 시작 때 지워진다.</summary>
        public bool RequestsPause { get; private set; }

        /// <summary>이벤트 로그 (12). 사실은 추가만 된다.</summary>
        public EventLog Log { get; }

        /// <param name="initialPhase">새 런은 Prologue로 시작한다. 기본값 Life는 시스템 테스트용 "이미 돌아가는 세계"다.</param>
        /// <param name="log">로그 수치. 없으면 명세 기본값.</param>
        public World(ulong seed, long startTick = 0, RunPhase initialPhase = RunPhase.Life, LogBalance log = null)
        {
            Rng = new Rng(seed);
            Clock = new SimClock(startTick);
            Log = new EventLog(log, Ids, Raise);
            Run = new RunState(initialPhase);
            Storyteller = new Events.Storyteller(startTick);
            Run.RegisterCommands(this);
            Daily.At(0, 0, "log-prune", w => w.Log.Prune(w.Clock.Tick)); // 임시 사실 정리 (12.5)

            Pipeline.Register(TickStage.Commands, new CommandStep());
            Pipeline.Register(TickStage.Clock, new ClockStep());
            Pipeline.Register(TickStage.PublishEvents, new PublishStep());
        }

        /// <summary>View가 입력을 넣는 유일한 입구.</summary>
        public void Enqueue(Command command)
        {
            Inputs.Add(Save.SaveBuilder.ToInput(command, Ticks)); // 넣는 순간의 모습 그대로 (08 8.8)
            Commands.Enqueue(command, Clock.Tick);
        }

        /// <summary>전투 Command 기록 (BattleSim.Enqueue가 부른다).</summary>
        internal void RecordBattleInput(Combat.BattleCommand command) => Inputs.Add(Save.SaveBuilder.ToInput(command, Ticks));

        /// <summary>틱 안에서 시스템이 이벤트를 남긴다. 틱 끝에 발행된다.</summary>
        public void Raise(SimEvent simEvent) => Events.Raise(simEvent, Clock.Tick);

        public void RequestPause() => RequestsPause = true;

        /// <summary>
        /// 이 Command의 명령 사실(12.7 경로 A). 처리기 안에서 원인으로 쓸 때 먼저 불러도 된다. 같은 Command는 사실 하나.
        /// 중요도 0인 Command는 사실이 없고 무효 ID를 돌려준다.
        /// </summary>
        public EntryId CommandFact(Command command)
        {
            if (command.Fact.IsValid || command.LogImportance <= 0) return command.Fact;
            var entry = Log.Record(Clock.Tick, LogType.Command, command.LogSubType, command.LogImportance, null,
                textKey: "log.command." + command.LogSubType);
            command.Fact = entry.Id;
            return entry.Id;
        }

        /// <summary>
        /// 문구 키·인자·관련 캐릭터·원인을 정하는 명령 사실 (24.13, 단계 1a). 같은 Command는 사실 하나:
        /// 이미 사실이 있으면 그대로 돌려준다. 처리기가 수락을 정한 뒤 처리 안에서 부른다.
        /// </summary>
        public EntryId CommandFact(Command command, string textKey, string[] textArgs,
            IReadOnlyList<CharacterId> actors = null, IEnumerable<Log.CauseCandidate> causes = null)
        {
            if (command.Fact.IsValid || command.LogImportance <= 0) return command.Fact;
            var entry = Log.Record(Clock.Tick, LogType.Command, command.LogSubType, command.LogImportance, actors, causes,
                textKey: textKey, textArgs: textArgs);
            command.Fact = entry.Id;
            return entry.Id;
        }

        /// <summary>게임 1분 진행. 시계가 멈춘 단계에서는 Command 처리와 이벤트 발행만 한다.</summary>
        public void Tick()
        {
            Ticks++;
            RequestsPause = false;
            // 전투 단계: Tick 한 번 = 전투 1스텝, 20스텝(전투 1초)마다 생활 1분 (02 2.8, 08 8.4)
            if (Run.Phase == RunPhase.Battle && Battle != null)
            {
                Battle.Step();
                if (Battle.Over && Battle.Outcome == Combat.BattleOutcome.Defended && Battle.Wave != null && Battle.Wave.Def.Final)
                    Run.FinalBattleDone = true; // 최종전 승리 → 보고서 확인 뒤 엔딩
                if (Battle.Over) AftermathRunner?.Invoke(this, Battle); // 06 6.11 여파 (단계 전환 전)
                if (Battle.Over)
                    Run.TransitionTo(this, Battle.Outcome == Combat.BattleOutcome.Fallen ? RunPhase.Fallen : RunPhase.BattleResult); // 06 6.9 구현 규칙
                else if (Battle.StepCount % Battle.StepsPerGameMinute != 0) return;
            }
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
