using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Run;
using Talehold.Sim.Economy;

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

        readonly Social.InteractionSystem _interactions;

        public DecisionSystem(GameData data, Social.InteractionSystem interactions = null)
        {
            _data = data;
            _interactions = interactions ?? new Social.InteractionSystem(data);
            _b = data.Balance.Ai;
            _scorer = new UtilityScorer(data);
            Schedule = new Schedule(data.Schedule);
            _traits = data.Traits.ToDictionary(t => t.Id);
            // 후보: 생활·붕괴 범주, 실행이 있고, 대상이 없거나 대상 선택기가 있는 행동 (04 4.8).
            _candidates = data.Actions
                .Where(a => (a.Category == ActionCategories.Life || a.Category == ActionCategories.Breakdown) && a.Exec != null
                            && (a.Target == null || a.TargetSelector != null))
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
                // 상호작용으로 묶인 동안은 결정하지 않는다. 풀리면 하던 행동을 끝내고 다시 고른다 (05 5.3 구현 규칙).
                if (c.BusyUntilTick > now) continue;
                if (c.BusyUntilTick >= 0)
                {
                    c.BusyUntilTick = -1;
                    if (c.Action != null && !c.Action.Completed) { c.Action.Completed = true; c.Activity = Activity.Idle; }
                }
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
            var gates = new LifeGateContext(world, c, _data, Schedule, _interactions);
            var current = c.Action != null && !c.Action.Completed ? c.Action.Def : null;

            var scores = new List<ActionScore>();
            foreach (var def in _candidates)
            {
                if (!DslEvaluator.AllTrue(def.ParsedGate, gates)) continue;
                if (def.Exec.FarmTask != null)
                {
                    if (world.Farm == null || !Enum.TryParse(def.Exec.FarmTask, out FarmWork work)) continue;
                    if (Schedule.SlotAt(c, world.Clock.MinuteOfDay) != SlotIds.Work) continue;
                    var (task, factors) = world.Farm.Plan(world, c, work);
                    if (task.HasValue)
                        scores.Add(_scorer.Score(def, c, inputs, ai, def == current, factors, farmTask: task));
                    continue;
                }
                if (world.Farm?.IsFarmer(c) == true && def.Exec.Place == ExecPlaces.Workplace && def.Exec.Activity == nameof(Activity.Working))
                    continue;
                if (LifeActionSystem.SeatBlocked(world, c, def, _data))
                {
                    world.Map.Facilities.NoteTurnedAway(LifeActionSystem.PlaceOf(world, def.Exec, c, _data), c.Id); // 수요 지표 (16.7)
                    continue; // 자리가 다 찼다 (15.3)
                }
                if (def.TargetSelector == null)
                {
                    scores.Add(_scorer.Score(def, c, inputs, ai, def == current));
                    continue;
                }
                // 대상 행동: 선택기로 대상을 고르고, 대상 입력을 끼우고, 관계 가산을 더한다 (04 4.8, 4.6 단계 9a).
                var (target, targetInputs) = SelectTarget(world, c, def, inputs);
                if (target == null) continue;
                var extras = RelationBonus(world, def, c, target);
                extras.AddRange(MemoryBonus(_data, def, c, target));
                scores.Add(_scorer.Score(def, c, targetInputs, ai, def == current, extras, target.Id));
            }
            if (scores.Count == 0) return null;

            var (chosen, runnerUp) = _scorer.Select(scores, ai);
            var trace = new DecisionTrace(now, c.Id, chosen, runnerUp);
            if (c.Traces == null) c.Traces = new DecisionTraceBuffer(_b.TraceBufferSize);
            c.Traces.Add(trace);

            var def0 = _candidates.First(d => d.Id == chosen.ActionId);
            if (def0 == current && Nullable.Equals(chosen.FarmTask, c.Action.FarmTask))
            {
                c.Action.NextReevalTick = now + _b.ReevaluateMinutes;
                return trace;
            }

            string previous = c.Action?.Def.Id;
            var state = LifeActionSystem.Start(world, c, def0, _data, chosen.Target, chosen.FarmTask);
            trace.Seat = state?.Seat;
            world.Raise(new ActionStarted(c.Id, def0.Id, previous, reason));

            // 의미 있는 결정은 사실로 남긴다 (04 4.10, 12.7 경로 B). 새 행동을 시작할 때만.
            if (def0.LogImportance > 0)
            {
                var flags = DecisionCauses.IsCounterTrait(c, def0, _traits) ? Log.LogFlags.CounterTrait : Log.LogFlags.None;
                if (flags != Log.LogFlags.None) trace.Flags |= DecisionFlags.CounterTrait;
                var causes = DecisionCauses.Build(world, c, chosen, def0);
                causes.AddRange(DecisionCauses.Seat(world, c, state?.Seat));
                var fact = world.Log.Record(now, Log.LogType.Decision, def0.Id, def0.LogImportance, new[] { c.Id },
                    causes, flags, "log.decision." + def0.Id, c.Name);
                state.DecisionFact = fact.Id;
            }
            return trace;
        }

        /// <summary>대상 선택기(targetSelector)로 대상과 대상 입력을 정한다. 종류는 실행 종류처럼 코드의 규칙, 수치는 balance.ai.targets.</summary>
        (Character target, IInputSource inputs) SelectTarget(World world, Character c, ActionDef def, IInputSource inputs)
        {
            var kind = def.Exec.Interaction != null ? _data.Interaction(def.Exec.Interaction) : null;
            switch (def.TargetSelector)
            {
                case TargetSelectors.Help:
                {
                    var (t, need, distance) = TargetSelection.Help(world, c, _b.Targets, kind);
                    return (t, t == null ? null : new TargetInputs(inputs).With("target.need", need).With("distance", distance));
                }
                case TargetSelectors.Outburst:
                {
                    var (t, affinity) = TargetSelection.Outburst(world, c, _b.Targets, kind);
                    return (t, t == null ? null : new TargetInputs(inputs).With("target.affinity", affinity,
                        new Log.SourceRef(Log.SourceType.Ledger, c.Id.Value, Social.RelationLedgerKey.Of(t.Id.Value, 0))));
                }
                default:
                {
                    var (t, score) = _interactions.SelectSocialTarget(world, c);
                    return (t, t == null ? null : new TargetInputs(inputs).With("target.score", score));
                }
            }
        }

        /// <summary>관계 가산 (04 4.8): 축/100 × 가중치. 출처 = 관찰자의 관계 장부.</summary>
        internal static List<ScoreFactor> RelationBonus(World world, ActionDef def, Character c, Character target)
        {
            var list = new List<ScoreFactor>();
            var r = world.Relations.Get(c.Id, target.Id);
            if (r == null) return list;
            for (int axis = 0; axis < Social.RelationLedgerKey.Axes.Length; axis++)
            {
                string name = Social.RelationLedgerKey.Axes[axis];
                if (!def.RelationBonus.TryGetValue(name, out var w) || w == 0f) continue;
                float v = r.Axis(name).Value / 100f * w;
                if (v != 0f)
                    list.Add(new ScoreFactor(FactorKind.Relation, "relation." + name, v, name,
                        new Log.SourceRef(Log.SourceType.Ledger, c.Id.Value, Social.RelationLedgerKey.Of(target.Id.Value, axis))));
            }
            return list;
        }

        /// <summary>
        /// 기억 가산 (04 4.8, 03 3.12 구현 규칙): 행동의 memoryBonus 타입 중 대상이 대상 인물인 기억을
        /// bonus × 강도/100(핵심 100)이 큰 절댓값 순으로 최대 maxBonuses개. 출처 = 그 기억.
        /// </summary>
        internal static List<ScoreFactor> MemoryBonus(GameData data, ActionDef def, Character c, Character target)
        {
            var list = new List<ScoreFactor>();
            if (def.MemoryBonus.Count == 0) return list;
            foreach (var m in c.Memories.About(target.Id))
            {
                if (!def.MemoryBonus.TryGetValue(m.Type, out var bonus)) continue;
                float v = bonus * m.EffectiveStrength / 100f;
                if (v != 0f) list.Add(new ScoreFactor(FactorKind.Memory, "memory." + m.Type, v, m.Type, new Log.SourceRef(Log.SourceType.Memory, c.Id.Value, m.Id.Value)));
            }
            return list.OrderByDescending(f => Math.Abs(f.Delta)).ThenBy(f => f.Ref.Key).Take(data.Balance.Memory.MaxBonuses).ToList();
        }

        /// <summary>대상 입력(target.score·target.need·target.affinity·distance)을 끼워 넣는 입력원. 나머지는 자기 입력.</summary>
        internal sealed class TargetInputs : IInputSource
        {
            readonly IInputSource _inner;
            readonly List<(string input, float value, Log.SourceRef source)> _values = new List<(string, float, Log.SourceRef)>(2);

            public TargetInputs(IInputSource inner) => _inner = inner;

            public TargetInputs With(string input, float value, Log.SourceRef source = default)
            {
                _values.Add((input, value, source));
                return this;
            }

            public float Get(ConsiderationDef c)
            {
                foreach (var v in _values) if (v.input == c.Input) return v.value;
                return _inner.Get(c);
            }

            public Log.SourceRef SourceOf(ConsiderationDef c)
            {
                foreach (var v in _values) if (v.input == c.Input) return v.source;
                return _inner.SourceOf(c);
            }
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
