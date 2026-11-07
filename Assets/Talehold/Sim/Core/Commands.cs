using System;
using System.Collections.Generic;

namespace Talehold.Sim.Core
{
    /// <summary>
    /// View → Sim 입력의 기반 클래스. 상태를 바꾸는 모든 입력은 Command로 들어온다.
    /// 목록은 docs/spec/07-ui-ux.md 7.11.
    /// </summary>
    public abstract class Command
    {
        /// <summary>큐에 들어온 순서. CommandQueue가 붙인다.</summary>
        public int Sequence { get; internal set; }

        /// <summary>큐에 들어온 시점의 틱.</summary>
        public long EnqueuedTick { get; internal set; }
    }

    public readonly struct CommandResult
    {
        public readonly bool Accepted;

        /// <summary>거절 사유 텍스트 키 (예: "err.no_command_points"). 수락이면 null.</summary>
        public readonly string ErrorKey;

        CommandResult(bool accepted, string errorKey)
        {
            Accepted = accepted;
            ErrorKey = errorKey;
        }

        public static CommandResult Ok() => new CommandResult(true, null);

        public static CommandResult Reject(string errorKey)
        {
            if (string.IsNullOrEmpty(errorKey)) throw new ArgumentException("errorKey is required", nameof(errorKey));
            return new CommandResult(false, errorKey);
        }
    }

    /// <summary>적용된(또는 거절된) Command의 기록. 재현과 디버그에 쓴다.</summary>
    public readonly struct CommandRecord
    {
        public readonly long AppliedTick;
        public readonly Command Command;
        public readonly CommandResult Result;

        public CommandRecord(long appliedTick, Command command, CommandResult result)
        {
            AppliedTick = appliedTick;
            Command = command;
            Result = result;
        }
    }

    /// <summary>
    /// Command를 받아 두었다가 틱 1단계(08 8.4)에서 들어온 순서대로 처리한다.
    /// 처리기는 Command 타입마다 하나씩 등록한다.
    /// </summary>
    public sealed class CommandQueue
    {
        readonly List<Command> _pending = new List<Command>();
        readonly Dictionary<Type, Func<World, Command, CommandResult>> _handlers =
            new Dictionary<Type, Func<World, Command, CommandResult>>();
        readonly List<CommandRecord> _history = new List<CommandRecord>();
        readonly List<CommandRecord> _lastRejections = new List<CommandRecord>();
        int _nextSequence = 1;

        public int PendingCount => _pending.Count;

        /// <summary>런 시작부터의 모든 처리 기록(거절 포함). 재현 테스트에 쓴다.</summary>
        public IReadOnlyList<CommandRecord> History => _history;

        /// <summary>직전 틱에서 거절된 Command. View가 토스트로 띄운다.</summary>
        public IReadOnlyList<CommandRecord> LastRejections => _lastRejections;

        public void Register<T>(Func<World, T, CommandResult> handler) where T : Command
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            var type = typeof(T);
            if (_handlers.ContainsKey(type))
                throw new InvalidOperationException($"Handler for {type.Name} is already registered");
            _handlers[type] = (world, command) => handler(world, (T)command);
        }

        public void Enqueue(Command command, long currentTick)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            command.Sequence = _nextSequence++;
            command.EnqueuedTick = currentTick;
            _pending.Add(command);
        }

        /// <summary>대기 중인 Command를 들어온 순서대로 모두 처리한다.</summary>
        public void ProcessAll(World world)
        {
            _lastRejections.Clear();
            if (_pending.Count == 0) return;

            // 처리 중에 새로 들어온 Command는 다음 틱으로 넘긴다.
            var batch = _pending.ToArray();
            _pending.Clear();

            foreach (var command in batch)
            {
                CommandResult result = _handlers.TryGetValue(command.GetType(), out var handler)
                    ? handler(world, command)
                    : CommandResult.Reject("err.unknown_command");

                var record = new CommandRecord(world.Clock.Tick, command, result);
                _history.Add(record);
                if (!result.Accepted) _lastRejections.Add(record);
            }
        }
    }
}
