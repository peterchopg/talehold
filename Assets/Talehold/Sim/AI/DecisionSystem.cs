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
    /// <summary>결정 밖의 일 갈래 (12.10 상황 문장). 문구 키는 why.situation.{이름}이라 이름을 바꾸지 않는다.</summary>
    public enum OutsideWork { None, ClearingPassage, TimberReturn, HerbReturn, OutdoorTask, OutdoorReturn, TerrainWork }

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
                // 빈사는 그 자리에 쓰러져 결정하지 않는다 (03 3.9, 04 단계 9b).
                if (c.Injury == InjuryLevel.Dying)
                {
                    if (c.Action != null && !c.Action.Completed) { c.Action.Completed = true; c.Move.Clear(); world.Map?.Seats.Release(c.Id); }
                    c.Activity = Activity.Resting;
                    continue;
                }
                if (c.Move.ClearingPassage || world.Timber?.IsReturning(c.Id) == true || world.Outdoor?.WorkOf(c.Id) != null) continue;
                // 상호작용으로 묶인 동안은 결정하지 않는다. 풀리면 하던 행동을 끝내고 다시 고른다 (05 5.3 구현 규칙).
                if (c.BusyUntilTick > now) continue;
                if (c.BusyUntilTick >= 0)
                {
                    c.BusyUntilTick = -1;
                    if (c.Action != null && !c.Action.Completed) { c.Action.Completed = true; c.Activity = Activity.Idle; }
                }
                bool critical = NewlyCritical(c);
                bool interrupt = Treatment.NewEmergency(world, _data, c); // 새 빈사 환자 (04 단계 9b)
                var a = c.Action;
                // 성주의 자리 행동(실행 장소 occasion)은 위급 욕구로는 끊지 않는다. 위급 표시는 위에서 갱신했다 (04 4.2, 24.4).
                if (critical && !(a != null && !a.Completed && a.Def.Exec?.Place == ExecPlaces.Occasion)) interrupt = true;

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
            var inputs = new CharacterInputs(c, Schedule, world.Clock.MinuteOfDay, _b, _data, world);
            var gates = new LifeGateContext(world, c, _data, Schedule, _interactions);
            var current = c.Action != null && !c.Action.Completed ? c.Action.Def : null;

            var scores = new List<ActionScore>();
            // 생활 명령 (04 4.9): 근무 시간대의 직무 점수에 명령 압력과 직무 불만을 붙인다. 직무가 후보였는지 기억해 태업을 가린다.
            bool workSlot = Schedule.SlotAt(c, world.Clock.MinuteOfDay) == SlotIds.Work;
            List<GrievanceItem> grievances = null;
            List<ScoreFactor> workFactors = null;
            bool workCandidate = false;
            ActionScore bestWork = null; // 태업이면 결정 기록의 BestCompliant (04 4.11, 12.10 태업 문장)
            List<ScoreFactor> WorkFactors()
            {
                if (workFactors != null) return workFactors;
                grievances = Grievance.Items(world, c, _data);
                workFactors = OrderFactors(c, grievances);
                return workFactors;
            }
            void NoteWork(ActionScore s)
            {
                workCandidate = true;
                if (bestWork == null || s.Score > bestWork.Score || (s.Score == bestWork.Score && string.CompareOrdinal(s.ActionId, bestWork.ActionId) < 0))
                    bestWork = s;
            }
            foreach (var def in _candidates)
            {
                if (!DslEvaluator.AllTrue(def.ParsedGate, gates)) continue;
                if (!workSlot && world.Outdoor?.Contract?.Status == TimberContractStatus.Accepted &&
                    world.Outdoor.Contract.Worker == c.Id && def.Exec.Place == ExecPlaces.Workplace &&
                    def.Exec.Activity == nameof(Activity.Working)) continue;
                // 성주의 자리에 잡힌 손님은 모이는 시각이 가까우면 성 밖 직무에 나서지 않는다. 후보가 아니라 태업이 아니다 (04 4.2, 24.4 성 밖의 손님).
                if (def.Exec.Place == ExecPlaces.Workplace && def.Exec.Activity == nameof(Activity.Working) &&
                    _data.Job(c.JobId ?? JobKinds.None)?.SearchesTimber == true && Lord.Occasions.HoldsOutside(world, c.Id)) continue;
                if (def.Exec.FarmTask != null)
                {
                    if (world.Farm == null || !Enum.TryParse(def.Exec.FarmTask, out FarmWork work)) continue;
                    if (Schedule.SlotAt(c, world.Clock.MinuteOfDay) != SlotIds.Work) continue;
                    var (task, factors) = world.Farm.Plan(world, c, work);
                    if (task.HasValue)
                    {
                        var farmFactors = new List<ScoreFactor>(factors);
                        farmFactors.AddRange(WorkFactors()); // 밭 작업도 직무다 (04 4.9)
                        var farmMotive = MotiveEffects.ActionBonus(_data, c, def, null);
                        if (farmMotive != null) farmFactors.AddRange(farmMotive);
                        var farmScore = _scorer.Score(def, c, inputs, ai, def == current, farmFactors, farmTask: task);
                        scores.Add(farmScore);
                        NoteWork(farmScore);
                    }
                    continue;
                }
                if (def.Exec.Kind == ExecKinds.Haul)
                {
                    // 나르기 (L16, 20.4 2단계): 더미·내려놓는 곳을 따로 계획한다. 농부에게는 직무다.
                    if (world.Haul == null) continue;
                    var (haul, haulFactors) = world.Haul.Plan(world, c);
                    if (!haul.HasValue) continue;
                    var hf = new List<ScoreFactor>(haulFactors);
                    bool haulIsJob = world.Farm?.IsFarmer(c) == true
                        || _data.Job(c.JobId ?? JobKinds.None)?.Hauls == true // 잡역 (13.4)
                        || (world.Haul.IsBuilder(c) && (haul.Value.From != null && haul.Value.From == HaulSystem.StoreOf(world)?.facility || c.Carrying?.Item == ItemIds.Material)); // 인부의 자재 나르기 (20.4 3단계)
                    bool haulWork = workSlot && haulIsJob;
                    if (haulWork) hf.AddRange(WorkFactors());
                    var haulScore = _scorer.Score(def, c, inputs, ai, def == current, hf);
                    scores.Add(haulScore);
                    if (haulWork) NoteWork(haulScore);
                    continue;
                }
                if (world.Farm?.IsFarmer(c) == true && def.Exec.Place == ExecPlaces.Workplace && def.Exec.Activity == nameof(Activity.Working))
                    continue;
                // 공사가 자재를 기다리면 인부는 현장 일 대신 나르기만 본다 (20.4 3단계)
                if (def.Exec.Place == ExecPlaces.Workplace && def.Exec.Activity == nameof(Activity.Working) && world.Haul?.IsBuilder(c) == true
                    && world.Map?.Facilities.Queue.Count > 0 && world.Map.Facilities.Queue[0].WaitingMaterial && HaulSystem.MaterialToFetch(world, c) > 0)
                    continue;
                if (LifeActionSystem.SeatBlocked(world, c, def, _data))
                {
                    world.Map.Facilities.NoteTurnedAway(LifeActionSystem.PlaceOf(world, def.Exec, c, _data), c.Id); // 수요 지표 (16.7)
                    continue; // 자리가 다 찼다 (15.3)
                }
                if (def.TargetSelector == null)
                {
                    bool work = workSlot && IsWork(def);
                    var plain = MotiveEffects.ActionBonus(_data, c, def, null); // 동기 가산 (04 4.15 단계 11)
                    if (work) { plain ??= new List<ScoreFactor>(); plain.AddRange(WorkFactors()); }
                    var plainScore = _scorer.Score(def, c, inputs, ai, def == current, plain);
                    scores.Add(plainScore);
                    if (work) NoteWork(plainScore);
                    continue;
                }
                // 대상 행동: 선택기로 대상을 고르고, 대상 입력을 끼우고, 관계 가산을 더한다 (04 4.8, 4.6 단계 9a).
                var (target, targetInputs) = SelectTarget(world, c, def, inputs);
                if (target == null) continue;
                var extras = RelationBonus(world, def, c, target);
                extras.AddRange(MemoryBonus(_data, def, c, target));
                var motive = MotiveEffects.ActionBonus(_data, c, def, target.Id);
                if (motive != null) extras.AddRange(motive);
                scores.Add(_scorer.Score(def, c, targetInputs, ai, def == current, extras, target.Id));
            }
            if (scores.Count == 0) return null;

            var (chosen, runnerUp) = _scorer.Select(scores, ai);
            var trace = new DecisionTrace(now, c.Id, chosen, runnerUp);
            if (c.Traces == null) c.Traces = new DecisionTraceBuffer(_b.TraceBufferSize);
            c.Traces.Add(trace);

            var def0 = _candidates.First(d => d.Id == chosen.ActionId);
            if (workSlot && workCandidate && !IsWork(def0) && !def0.ShirkExempt && !_data.Balance.Grievance.ExemptActivities.Contains(def0.Exec.Activity))
            {
                trace.BestCompliant = bestWork; // 직무 후보 중 최고 점수: 불만 요인이 여기 붙어 있다 (04 4.11). 기록은 해시·저장에 들지 않는다
                Shirk(world, c, trace, def0, grievances ?? Grievance.Items(world, c, _data), chosen);
            }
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

        /// <summary>
        /// 결정 밖의 일에 묶였는가 (읽기용, 12.10 기록 확인): 길 치우기, 벌목 귀환, 성주가 맡긴 성 밖 일(계약·탐색).
        /// 이 동안 하는 일은 최근 결정 기록의 이유로 설명되지 않는다. 채집꾼의 평소 채집 길(직무 L1을 고른 결과)은 묶임이 아니다.
        /// 상호작용 묶임(BusyUntilTick)은 따로 본다.
        /// </summary>
        public static bool OutsideDecision(World world, Character c)
        {
            var kind = OutsideWorkOf(world, c);
            return kind != OutsideWork.None && kind != OutsideWork.TerrainWork;
        }

        /// <summary>
        /// 결정 밖의 일 갈래 (읽기용, 12.10 상황 문장). 차례: 길 치우기 → 벌목 귀환 → 성주가 맡긴 성 밖 일(돌아오는 중이면 귀환) → 지형 작업(19.8).
        /// 지형 작업은 상호작용 묶임(BusyUntilTick)으로 이미 결정 밖이라 OutsideDecision에는 들지 않는다. 상태는 읽기만 한다.
        /// </summary>
        public static OutsideWork OutsideWorkOf(World world, Character c)
        {
            if (c.Move.ClearingPassage) return OutsideWork.ClearingPassage;
            if (world.Timber?.IsReturning(c.Id) == true) return world.Timber.SearchingHerbs ? OutsideWork.HerbReturn : OutsideWork.TimberReturn;
            var outdoor = world.Outdoor?.WorkOf(c.Id);
            if (outdoor != null && !outdoor.RoutineTrip) return outdoor.Returning ? OutsideWork.OutdoorReturn : OutsideWork.OutdoorTask;
            if (world.TerrainWork?.Worker == c.Id) return OutsideWork.TerrainWork;
            return OutsideWork.None;
        }

        /// <summary>직무 행동: 실행 장소가 직무의 작업장 (L1, 농부의 밭 작업).</summary>
        static bool IsWork(ActionDef def) => def.Exec?.Place == ExecPlaces.Workplace || def.Exec?.Kind == ExecKinds.Haul;

        /// <summary>명령 압력(+ 세기 × 복종도)과 직무 불만(− 항목 × 반발 계수) 가산 (04 4.9 생활 명령).</summary>
        List<ScoreFactor> OrderFactors(Character c, List<GrievanceItem> items)
        {
            var g = _data.Balance.Grievance;
            var list = new List<ScoreFactor>(items.Count + 1);
            var order = c.JobChangeFact.Value != 0 ? new Log.SourceRef(Log.SourceType.Command, c.Id.Value, c.JobChangeFact.Value) : default;
            list.Add(new ScoreFactor(FactorKind.Order, "ai.order", g.LifeOrderStrength * Grievance.Obedience(c, _data), c.JobId, order));
            float resist = Grievance.Resist(c, _data);
            foreach (var i in items)
            {
                var src = i.Source.Value != 0 ? new Log.SourceRef(Log.SourceType.Command, c.Id.Value, i.Source.Value) : default;
                list.Add(new ScoreFactor(FactorKind.Order, i.Label, -i.Value * resist * g.PenaltyWeight, c.JobId, src));
            }
            return list;
        }

        /// <summary>
        /// 태업 (04 4.9): 근무 시간에 직무 대신 면제가 아닌 행동을 골랐다. 하루 처음이면 사실(원인 = 불만 출처),
        /// 충성 −shirkLoyalty × R, 불만이 크면 "하기 싫은 일" 기분 요인. 결정 기록에는 늘 거부 표시.
        /// </summary>
        void Shirk(World world, Character c, DecisionTrace trace, ActionDef chosen, List<GrievanceItem> items, ActionScore score)
        {
            trace.Flags |= DecisionFlags.Refusal;
            int day = world.Clock.Day;
            if (c.LastShirkDay == day) return;
            c.LastShirkDay = day;
            var g = _data.Balance.Grievance;
            long now = world.Clock.Tick;
            var causes = new List<Log.CauseCandidate>();
            var reasons = new List<string>();
            foreach (var i in items)
            {
                reasons.Add(_data.Strings.Get(i.Label));
                if (i.Source.Value != 0 && !causes.Exists(x => x.Entry == i.Source))
                    causes.Add(new Log.CauseCandidate(i.Source, Log.CauseKind.Condition, i.Value, i.Label));
            }
            // 그 결정 (04 4.9): 직무 대신 고른 행동을 이기게 한 원인. 둘 다 없으면 지금 직무를 배치한 명령 (18.5 실측)
            foreach (var x in DecisionCauses.Build(world, c, score, chosen))
                if (!causes.Exists(y => y.Entry == x.Entry)) causes.Add(x);
            if (causes.Count == 0 && c.JobChangeFact.IsValid)
                causes.Add(new Log.CauseCandidate(c.JobChangeFact, Log.CauseKind.Condition, 1f));
            var fact = world.Log.Record(now, Log.LogType.Decision, "Shirked", g.ShirkImportance, new[] { c.Id }, causes,
                textKey: "log.grievance.Shirked", textArgs: new[] { c.Name, reasons.Count > 0 ? string.Join(", ", reasons) : _data.Strings.Get("grievance.none") });
            c.LoyaltyTrack.Change(fact.Id, -g.ShirkLoyalty * Grievance.Resist(c, _data), now);
            if (Grievance.Total(items) >= g.DislikedFrom && _data.Job(c.JobId ?? JobKinds.None)?.Basic != true) // 기본 일엔 "하기 싫은 일" 없음 (Q48)
            {
                var mood = _data.MoodFactors.FirstOrDefault(m => m.Id == g.DislikedMoodFactor);
                if (mood != null) c.MoodFactors.Add(mood, now, 1f, 0, fact.Id);
            }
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
                case TargetSelectors.Motive:
                {
                    var (t, score, distance) = TargetSelection.MotiveSubject(world, c, def, _data, _b.Targets);
                    return (t, t == null ? null : new TargetInputs(inputs).With("target.score", score).With("distance", distance));
                }
                case TargetSelectors.Patient:
                {
                    var (t, injury) = Treatment.SelectPatient(world, _data, c);
                    return (t, t == null ? null : new TargetInputs(inputs).With("target.injury", injury));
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
