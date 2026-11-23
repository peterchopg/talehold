using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Run;

namespace Talehold.Sim.Economy
{
    /// <summary>정책 바꾸기 (07 7.11 SetPolicy, 13.9).</summary>
    public sealed class SetPolicyCommand : Command
    {
        public string Policy { get; }
        public string Option { get; }

        public SetPolicyCommand(string policy, string option)
        {
            Policy = policy;
            Option = option;
        }
    }

    /// <summary>지금 정책 (13.9): 정책 ID → 선택지 ID. 정책 ID 순으로 순회한다(해시, 08 8.5).</summary>
    public sealed class PolicyState
    {
        readonly SortedDictionary<string, string> _values = new SortedDictionary<string, string>(StringComparer.Ordinal);
        /// <summary>정책마다 마지막으로 바꾼 명령 사실. 그 정책 효과의 원인(12.7 경로 A).</summary>
        readonly SortedDictionary<string, EntryId> _facts = new SortedDictionary<string, EntryId>(StringComparer.Ordinal);

        public IEnumerable<KeyValuePair<string, string>> All => _values;

        public string Get(string policy, string fallback = null) => _values.TryGetValue(policy, out var v) ? v : fallback;
        public EntryId FactOf(string policy) => _facts.TryGetValue(policy, out var f) ? f : default;

        internal void Set(string policy, string option, EntryId fact)
        {
            _values[policy] = option;
            if (fact.IsValid) _facts[policy] = fact;
        }

        /// <summary>런 시작: 정의의 기본값.</summary>
        internal void Reset(IReadOnlyList<PolicyDef> defs)
        {
            _values.Clear();
            _facts.Clear();
            foreach (var d in defs) if (d.Id != null && d.Default != null) _values[d.Id] = d.Default;
        }
    }

    /// <summary>SetPolicy 처리 (13.9 배급 구현 규칙).</summary>
    public static class Policies
    {
        public static void RegisterCommands(World world, GameData data)
        {
            world.Policies.Reset(data.Policies);
            world.Commands.Register<SetPolicyCommand>((w, cmd) =>
            {
                if (w.Run.Phase != RunPhase.Life) return CommandResult.Reject("err.wrong_phase");
                PolicyDef def = null;
                foreach (var d in data.Policies) if (d.Id == cmd.Policy) { def = d; break; }
                if (def == null) return CommandResult.Reject("err.unknown_policy");
                if (cmd.Option == null || !def.Options.Contains(cmd.Option)) return CommandResult.Reject("err.unknown_option");
                if (w.Policies.Get(cmd.Policy) == cmd.Option) return CommandResult.Reject("err.same_policy");
                w.Policies.Set(cmd.Policy, cmd.Option, w.CommandFact(cmd));
                return CommandResult.Ok();
            });
        }
    }
}
