using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Run;

namespace Talehold.Sim.AI
{
    /// <summary>
    /// 틱 5단계(의사결정, 08 8.4). 생활 단계에서 결정 시점이 된 주민만 CharacterId 순으로 고른다 (04 4.2, 4.13 결정 시스템).
    /// 결정 시점: 행동 없음 · 완료 · 재평가 시각 · 인터럽트(욕구가 위급으로 떨어짐).
    /// </summary>
    public sealed class DecisionSystem : ITickSystem
    {
        readonly GameData _data;
        readonly AiBalance _b;
        readonly UtilityScorer _scorer;
        readonly List<ActionDef> _candidates;
        readonly Dictionary<string, TraitDef> _traits;
        /// <summary>캐릭터마다 위급(10 미만) 욕구 비트. 떨어지는 순간만 인터럽트로 친다.</summary>
        readonly Dictionary<CharacterId, int> _criticalMask = new Dictionary<CharacterId, int>();

        /// <summary>일과표. 노동 시간 정책(13.9)이 생기면 Variant를 바꾼다.</summary>
        public Schedule Schedule { get; }

        public DecisionSystem(GameData data)
        {
            _data = data;
            _b = data.Balance.Ai;
            _scorer = new UtilityScorer(data);
            Schedule = new Schedule(data.Schedule);
            _traits = data.Traits.ToDictionary(t => t.Id);
            // 후보: 생활·붕괴 범주, 실행이 있고, 대상이 없는 행동 (대상 선택은 W4).
            _candidates = data.Actions
                .Where(a => (a.Category == ActionCategories.Life || a.Category == ActionCategories.Breakdown) && a.Exec != null && a.Target == null)
                .ToList();
        }

        public IReadOnlyList<ActionDef> Candidates => _candidates;

        public void Tick(World world)
        {
            if (world.Run.Phase != RunPhase.Life) return;
            long now = world.Clock.Tick;
            foreach (var c in world.Characters.Present())
            {
                if (c.Status != CharacterStatus.Active) continue;
                bool interrupt = NewlyCritical(c);
                var a = c.Action;

                StartReason reason;
                if (a == null) reason = StartReason.Initial;
                else if (a.Completed) reason = StartReason.Completed;
                else if (interrupt) reason = StartReason.Interrupted;
                else if (now >= a.NextReevalTick) reason = StartReason.Reevaluated;
                else continue;

                Decide(world, c, reason);
            }
        }

        /// <summary>후보 점수를 매겨 고르고, 기록을 남기고, 다르면 새 행동을 시작한다.</summary>
        public DecisionTrace Decide(World world, Character c, StartReason reason)
        {
            long now = world.Clock.Tick;
            var ai = world.Rng[RngStream.AI];
            var inputs = new CharacterInputs(c, Schedule, world.Clock.MinuteOfDay, _b, _data);
            var gates = new LifeGateContext(world, c, _data, Schedule);
            var current = c.Action != null && !c.Action.Completed ? c.Action.Def : null;

            var scores = new List<ActionScore>();
            foreach (var def in _candidates)
            {
                if (!DslEvaluator.AllTrue(def.ParsedGate, gates)) continue;
                scores.Add(_scorer.Score(def, c, inputs, ai, def == current));
            }
            if (scores.Count == 0) return null;

            var (chosen, runnerUp) = _scorer.Select(scores, ai);
            var trace = new DecisionTrace(now, c.Id, chosen, runnerUp);
            if (c.Traces == null) c.Traces = new DecisionTraceBuffer(_b.TraceBufferSize);
            c.Traces.Add(trace);

            var def0 = _candidates.First(d => d.Id == chosen.ActionId);
            if (def0 == current)
            {
                c.Action.NextReevalTick = now + _b.ReevaluateMinutes;
                return trace;
            }

            string previous = c.Action?.Def.Id;
            var state = LifeActionSystem.Start(world, c, def0, _data);
            world.Raise(new ActionStarted(c.Id, def0.Id, previous, reason));

            // 의미 있는 결정은 사실로 남긴다 (04 4.10, 12.7 경로 B). 새 행동을 시작할 때만.
            if (def0.LogImportance > 0)
            {
                var flags = DecisionCauses.IsCounterTrait(c, def0, _traits) ? Log.LogFlags.CounterTrait : Log.LogFlags.None;
                if (flags != Log.LogFlags.None) trace.Flags |= DecisionFlags.CounterTrait;
                var fact = world.Log.Record(now, Log.LogType.Decision, def0.Id, def0.LogImportance, new[] { c.Id },
                    DecisionCauses.Build(world, c, chosen, def0), flags, "log.decision." + def0.Id, c.Name);
                state.DecisionFact = fact.Id;
            }
            return trace;
        }

        bool NewlyCritical(Character c)
        {
            int mask = 0;
            for (int i = 0; i < c.Needs.Length; i++)
                if (c.Needs[i] < _data.Balance.State.CriticalNeedBelow) mask |= 1 << i;
            _criticalMask.TryGetValue(c.Id, out int old);
            _criticalMask[c.Id] = mask;
            return (mask & ~old) != 0;
        }
    }
}
