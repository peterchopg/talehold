using System;
using System.Collections.Generic;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Run
{
    /// <summary>런 단계 (docs/spec/02-game-structure.md 2.3).</summary>
    public enum RunPhase
    {
        Prologue,
        Life,
        WaveAlert,
        Muster,
        Battle,
        BattleResult,
        Ending,
        Fallen,
        Chronicle,
        Over,
    }

    /// <summary>단계가 바뀔 때 View에 알린다. 같은 때 LogType.Phase 사실도 남긴다.</summary>
    public sealed class PhaseChanged : SimEvent
    {
        public RunPhase From { get; }
        public RunPhase To { get; }

        public PhaseChanged(RunPhase from, RunPhase to)
        {
            From = from;
            To = to;
        }
    }

    /// <summary>프롤로그·전투 보고서·연대기를 확인했다 (07 7.11). 진행 확인이라 명령 사실을 남기지 않는다 (12.7).</summary>
    public sealed class AcknowledgeCommand : Command
    {
        public override int LogImportance => 0;
    }

    /// <summary>배치를 확정하고 집결을 시작한다 (07 7.11). 배치 내용은 전투 시스템에서 붙인다.</summary>
    public sealed class ConfirmDeploymentCommand : Command { }

    /// <summary>
    /// 런 상태 기계. 전환은 Sim 안에서만 일어나고, 표 2.3에 없는 전환은 예외다.
    /// </summary>
    public sealed class RunState
    {
        static readonly Dictionary<RunPhase, RunPhase[]> Allowed = new Dictionary<RunPhase, RunPhase[]>
        {
            [RunPhase.Prologue] = new[] { RunPhase.Life },
            [RunPhase.Life] = new[] { RunPhase.WaveAlert, RunPhase.Fallen, RunPhase.Chronicle },
            [RunPhase.WaveAlert] = new[] { RunPhase.Muster },
            [RunPhase.Muster] = new[] { RunPhase.Battle },
            [RunPhase.Battle] = new[] { RunPhase.BattleResult, RunPhase.Fallen },
            [RunPhase.BattleResult] = new[] { RunPhase.Life, RunPhase.Ending },
            [RunPhase.Ending] = new[] { RunPhase.Chronicle },
            [RunPhase.Fallen] = new[] { RunPhase.Chronicle },
            [RunPhase.Chronicle] = new[] { RunPhase.Over },
            [RunPhase.Over] = new RunPhase[0],
        };

        /// <summary>들어가면 자동 일시정지를 요청하는 단계 (07 7.7 "항상 멈추는 것").</summary>
        static readonly HashSet<RunPhase> PauseOnEnter = new HashSet<RunPhase>
        {
            RunPhase.WaveAlert, RunPhase.BattleResult, RunPhase.Ending, RunPhase.Fallen, RunPhase.Chronicle,
        };

        public RunPhase Phase { get; private set; }

        /// <summary>마지막 웨이브(최종전)가 끝났는가. 전투 보고서 확인 뒤 엔딩으로 갈지 정한다.</summary>
        public bool FinalBattleDone { get; set; }

        /// <summary>디버그 Command를 하나라도 수락했는가. 연대기에 표시한다 (08 8.10).</summary>
        public bool DebugUsed { get; private set; }

        public void MarkDebugUsed() => DebugUsed = true;

        /// <summary>다음 웨이브 시각(틱). 없으면 경보가 울리지 않는다 (06 6.5 구현 규칙; 일정은 캠페인 데이터와 함께).</summary>
        public long? NextWaveTick { get; set; }

        /// <summary>배치 확정 직전에 부른다: 저장한 계획이 없으면 기본 계획을 만든다(전투 시스템이 채운다).</summary>
        public Action<World> OnConfirmDeployment { get; set; }

        /// <summary>
        /// 단계 전환 사실을 남긴 뒤 부르는 걸이 (24.3 전투 뒤 짬, 24.4 경보 때 자리 접기, 11 Q89). 인자: 이전 단계, 새 단계, 전환 사실.
        /// NewRun이 붙인다. 전투 상태·명령에는 닿지 않는다.
        /// </summary>
        public Action<World, RunPhase, RunPhase, EntryId> OnTransition { get; set; }

        public RunState(RunPhase initial) => Phase = initial;

        /// <summary>생활 시계가 흐르는 단계 (02 2.3 표의 "시계" 열).</summary>
        public bool ClockRuns => Phase == RunPhase.Life || Phase == RunPhase.Muster || Phase == RunPhase.Battle;

        /// <summary>전투 중에는 욕구가 줄지 않는다 (02 2.8).</summary>
        public bool NeedsPaused => Phase == RunPhase.Battle;

        public bool CanTransitionTo(RunPhase next) => Array.IndexOf(Allowed[Phase], next) >= 0;

        public void TransitionTo(World world, RunPhase next)
        {
            if (!CanTransitionTo(next))
                throw new InvalidOperationException($"{Phase} → {next} 전환은 허용되지 않습니다 (02 2.3)");

            var from = Phase;
            Phase = next;
            world.Raise(new PhaseChanged(from, next));
            // 단계 전환 사실: 원인 없음 (12.3 LogType.Phase).
            var phaseFact = world.Log.Record(world.Clock.Tick, LogType.Phase, next.ToString(), world.Log.Balance.PhaseImportance, null,
                textKey: "log.phase." + next);
            world.Outdoor?.InterruptContractOnPhaseChange(world, phaseFact.Id);
            OnTransition?.Invoke(world, from, next, phaseFact.Id); // 성주의 짬·자리 (24.3·24.4)
            if (PauseOnEnter.Contains(next)) world.RequestPause();
            if (next == RunPhase.Fallen) TransitionTo(world, RunPhase.Chronicle); // 함락 → 즉시 연대기 (02 2.3)
        }

        /// <summary>런 단계 Command의 처리기를 등록한다.</summary>
        public void RegisterCommands(World world)
        {
            world.Commands.Register<AcknowledgeCommand>((w, _) => Acknowledge(w));
            world.Commands.Register<ConfirmDeploymentCommand>((w, _) =>
            {
                if (Phase != RunPhase.WaveAlert) return CommandResult.Reject("err.wrong_phase");
                OnConfirmDeployment?.Invoke(w);
                TransitionTo(w, RunPhase.Muster);
                return CommandResult.Ok();
            });
        }

        CommandResult Acknowledge(World world)
        {
            switch (Phase)
            {
                case RunPhase.Prologue:
                    TransitionTo(world, RunPhase.Life);
                    return CommandResult.Ok();
                case RunPhase.BattleResult:
                    TransitionTo(world, FinalBattleDone ? RunPhase.Ending : RunPhase.Life);
                    return CommandResult.Ok();
                case RunPhase.Ending: // 엔딩 카드 확인 → 연대기 (02 2.3, 22.10)
                    TransitionTo(world, RunPhase.Chronicle);
                    return CommandResult.Ok();
                case RunPhase.Chronicle:
                    TransitionTo(world, RunPhase.Over);
                    return CommandResult.Ok();
                default:
                    return CommandResult.Reject("err.wrong_phase");
            }
        }
    }
}
