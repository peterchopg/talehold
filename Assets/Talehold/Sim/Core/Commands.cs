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

        /// <summary>
        /// 명령 사실(12.7 경로 A)의 중요도. 0이면 사실로 남기지 않는다(진행 확인, 디버그 Command).
        /// 기본 3(개인의 전환점, 05 5.8). 큰 결정은 4로 올린다.
        /// </summary>
        public virtual int LogImportance => 3;

        /// <summary>명령 사실의 세부 종류. 기본은 타입 이름에서 "Command"를 뺀 것.</summary>
        public virtual string LogSubType
        {
            get
            {
                string name = GetType().Name;
                return name.EndsWith("Command", StringComparison.Ordinal) ? name.Substring(0, name.Length - "Command".Length) : name;
            }
        }

        /// <summary>이 Command의 명령 사실. 아직 없으면 무효 ID.</summary>
        public EntryId Fact { get; internal set; }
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

                if (result.Accepted) world.CommandFact(command); // 경로 A. 처리기가 이미 만들었으면 그대로

                var record = new CommandRecord(world.Clock.Tick, command, result);
                _history.Add(record);
                if (!result.Accepted) _lastRejections.Add(record);
            }
        }
    }
}
