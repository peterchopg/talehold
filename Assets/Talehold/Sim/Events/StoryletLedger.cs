using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Talehold.Sim.Log;

namespace Talehold.Sim.Events
{
    /// <summary>
    /// 스토리렛 장부 (05 5.7, 08 8.5): 스토리렛 엔진이 틱을 넘어 기억하는 런 상태.
    /// 처리 대기 중인 계기 사실과 깊이, 스토리렛별 마지막 발생 시각, perRole 배역 쿨다운,
    /// 한 번이라도 발생한 스토리렛, 전투 중 미뤄 둔 이야기 장면(17.13). World.StoryletLedger.
    /// </summary>
    public sealed class StoryletLedger
    {
        readonly Queue<(LogEntry fact, int depth)> _facts = new Queue<(LogEntry, int)>();
        readonly Dictionary<string, long> _lastFired = new Dictionary<string, long>(StringComparer.Ordinal);
        readonly Dictionary<(string storylet, int character), long> _roleCooldown = new Dictionary<(string, int), long>();
        readonly HashSet<string> _fired = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>전투 중 난 이야기의 장면 (17.13). 생활로 돌아오면 들어온 순서대로 한다.</summary>
        public StoryScenes.Pending Scenes { get; } = new StoryScenes.Pending();

        /// <summary>지금 처리 중인 반응의 깊이. 반응 처리 밖에서는 0이다.</summary>
        internal int Depth { get; set; }

        /// <summary>한 번이라도 발생했나.</summary>
        public bool HasFired(string id) => _fired.Contains(id);

        public bool TryGetLastFired(string id, out long tick) => _lastFired.TryGetValue(id, out tick);

        public bool TryGetRoleCooldown(string id, int character, out long tick) => _roleCooldown.TryGetValue((id, character), out tick);

        /// <summary>발생 기록과 마지막 발생 시각.</summary>
        internal void MarkFired(string id, long now)
        {
            _fired.Add(id);
            _lastFired[id] = now;
        }

        internal void SetRoleCooldown(string id, int character, long now) => _roleCooldown[(id, character)] = now;

        // ---------- 처리 대기 중인 계기 사실 (onFact) ----------

        public int PendingFactCount => _facts.Count;

        internal void EnqueueFact(LogEntry fact, int depth) => _facts.Enqueue((fact, depth));

        internal (LogEntry fact, int depth) DequeueFact() => _facts.Dequeue();

        // ---------- 상태 해시 (08 8.5) ----------

        /// <summary>
        /// 상태 해시의 덤프 끝에 덧붙인다. 비어 있으면 아무것도 쓰지 않는다(덤프 그대로).
        /// 집합·사전은 ID 순(서수 비교), 대기 사실과 장면은 처리할 순서 그대로, 장면의 배역은 이름 순.
        /// </summary>
        internal void AppendHash(StringBuilder sb)
        {
            foreach (var id in _fired.OrderBy(x => x, StringComparer.Ordinal))
                sb.Append("storylet fired ").Append(id).Append('\n');
            foreach (var kv in _lastFired.OrderBy(x => x.Key, StringComparer.Ordinal))
                sb.Append("storylet last ").Append(kv.Key).Append(' ').Append(kv.Value).Append('\n');
            foreach (var kv in _roleCooldown.OrderBy(x => x.Key.storylet, StringComparer.Ordinal).ThenBy(x => x.Key.character))
                sb.Append("storylet cooldown ").Append(kv.Key.storylet).Append(' ').Append(kv.Key.character).Append(' ').Append(kv.Value).Append('\n');
            foreach (var (fact, depth) in _facts)
                sb.Append("storylet fact ").Append(fact.Id.Value).Append(' ').Append(depth).Append('\n');
            foreach (var (def, roles, fact, until) in Scenes.Items)
            {
                sb.Append("storylet scene ").Append(def.Id).Append(' ').Append(fact.Value).Append(' ').Append(until);
                foreach (var kv in roles.OrderBy(x => x.Key, StringComparer.Ordinal))
                    sb.Append(' ').Append(kv.Key).Append('=').Append(kv.Value.Id.Value);
                sb.Append('\n');
            }
        }
    }
}
