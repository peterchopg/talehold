using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;

namespace Talehold.Sim.Social
{
    /// <summary>쌍별 상호작용 이력: 종류별 마지막 시각(쿨다운)과 오늘 횟수(하루 상한). 키는 (작은 ID, 큰 ID).</summary>
    public sealed class InteractionHistory
    {
        readonly SortedDictionary<string, long> _last = new SortedDictionary<string, long>(StringComparer.Ordinal);
        readonly SortedDictionary<string, int> _today = new SortedDictionary<string, int>(StringComparer.Ordinal);
        readonly SortedDictionary<string, int> _workedNear = new SortedDictionary<string, int>(StringComparer.Ordinal);
        readonly SortedDictionary<(int Observer, int Subject), (InjuryLevel Level, EntryId Fact)> _injuries =
            new SortedDictionary<(int Observer, int Subject), (InjuryLevel Level, EntryId Fact)>();

        static string Pair(CharacterId a, CharacterId b) => a.Value < b.Value ? $"{a.Value}|{b.Value}" : $"{b.Value}|{a.Value}";

        public long LastTick(CharacterId a, CharacterId b, string kind) => _last.TryGetValue(Pair(a, b) + "|" + kind, out var t) ? t : long.MinValue;
        public int Today(CharacterId a, CharacterId b) => _today.TryGetValue(Pair(a, b), out var n) ? n : 0;

        internal void Record(CharacterId a, CharacterId b, string kind, long tick)
        {
            _last[Pair(a, b) + "|" + kind] = tick;
            _today[Pair(a, b)] = Today(a, b) + 1;
        }

        public void ResetDay() => _today.Clear();

        /// <summary>같은 작업장에서 함께 일한 시간 (05 5.4 hoursWorkedNear). 스토리렛 조건에 쓰인다.</summary>
        public int HoursWorkedNear(CharacterId a, CharacterId b) => _workedNear.TryGetValue(Pair(a, b), out var h) ? h : 0;
        internal void AddWorkedNear(CharacterId a, CharacterId b, int hours) => _workedNear[Pair(a, b)] = HoursWorkedNear(a, b) + hours;

        public IEnumerable<KeyValuePair<string, long>> LastTicks => _last;
        public IEnumerable<KeyValuePair<string, int>> TodayCounts => _today;
        public IEnumerable<KeyValuePair<string, int>> WorkedNear => _workedNear;

        public (InjuryLevel Level, EntryId Fact)? KnownInjury(CharacterId observer, CharacterId subject) =>
            _injuries.TryGetValue((observer.Value, subject.Value), out var known) ? known : ((InjuryLevel, EntryId)?)null;

        internal void RecordInjuryObservation(CharacterId observer, CharacterId subject, InjuryLevel level, EntryId fact)
            => _injuries[(observer.Value, subject.Value)] = (level, fact);

        internal IEnumerable<KeyValuePair<(int Observer, int Subject), (InjuryLevel Level, EntryId Fact)>> InjuryObservations
            => _injuries;
    }

    /// <summary>
    /// 일상 상호작용 (05 5.3, 구현 규칙): 대화 가능 판정, 사교 대상 선택(04 4.8), 종류 추첨·성공 판정·결과 처리.
    /// 무작위는 Social 스트림. 결과는 사실 하나를 먼저 만들고 모든 변화를 그 ID로 적는다.
    /// </summary>
    public sealed class InteractionSystem
    {
        readonly GameData _data;
        readonly InteractionsBalance _b;
        readonly RelationSystem _relations;
        readonly Dictionary<string, MoodFactorDef> _moods;
        readonly Dictionary<string, RaceDef> _races;
        readonly Dictionary<string, TraitDef> _traits;
        readonly HashSet<Activity> _interruptible;
        readonly LineSelector _lines;

        public InteractionSystem(GameData data, RelationSystem relations = null)
        {
            _data = data;
            _lines = new LineSelector(data);
            _b = data.Balance.Interactions;
            _relations = relations ?? new RelationSystem(data);
            _moods = data.MoodFactors.ToDictionary(m => m.Id);
            _races = data.Races.ToDictionary(r => r.Id);
            _traits = data.Traits.ToDictionary(t => t.Id);
            _interruptible = new HashSet<Activity>(_b.InterruptibleActivities.Select(a => (Activity)Enum.Parse(typeof(Activity), a)));
        }

        // ---------- 대화 가능 · 대상 선택 ----------

        /// <summary>
        /// Active, 걷지 않음, 인터럽트 가능한 활동, 다른 상호작용 중이 아님 (5.3 구현 규칙), 성주의 자리 행동(실행 장소 occasion) 중이 아님
        /// (24.4 자리 행동: 부름의 자리 행동은 Socializing이라 말을 걸면 묶임이 풀릴 때 자리 행동이 끝나 명단에서 빠졌다).
        /// </summary>
        public bool IsTalkable(World world, Character c) =>
            c.Status == CharacterStatus.Active && !c.Move.Moving && _interruptible.Contains(c.Activity) && c.BusyUntilTick <= world.Clock.Tick
            && !(c.Action is { Completed: false } a && a.Def.Exec?.Place == ExecPlaces.Occasion);

        /// <summary>정해진 상호작용의 대상 (04 4.6 단계 9a): Active이고 다른 상호작용에 묶여 있지 않다. 활동은 묻지 않는다.</summary>
        public bool IsAvailable(World world, Character c) => c.Status == CharacterStatus.Active && c.BusyUntilTick <= world.Clock.Tick;

        public static float Distance(Character a, Character b)
        {
            int dx = a.Position.X - b.Position.X, dy = a.Position.Y - b.Position.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>가까운 생활 대화를 시도할 때 드러난 부상을 두 사람이 각자의 기록에 남긴다.</summary>
        internal void ObserveEncounter(World world, Character a, Character b)
        {
            if (world.Run.Phase != Talehold.Sim.Run.RunPhase.Life || a.Id == b.Id ||
                a.Status != CharacterStatus.Active || b.Status != CharacterStatus.Active ||
                a.Activity == Activity.Sleeping || b.Activity == Activity.Sleeping ||
                Distance(a, b) > _b.ApproachDistance || !HasClearEncounter(world, a.Position, b.Position)) return;

            if (a.Injury != InjuryLevel.Dying) ObserveInjury(world, a, b);
            if (b.Injury != InjuryLevel.Dying) ObserveInjury(world, b, a);
        }

        static bool HasClearEncounter(World world, Tile from, Tile to)
        {
            var grid = world.Map?.Grid;
            if (grid == null) return true;

            int x = from.X, y = from.Y;
            int dx = Math.Abs(to.X - x), dy = Math.Abs(to.Y - y);
            int stepX = Math.Sign(to.X - x), stepY = Math.Sign(to.Y - y);
            int error = dx - dy;
            while (x != to.X || y != to.Y)
            {
                int twiceError = 2 * error;
                int lastX = x, lastY = y;
                if (twiceError > -dy) { error -= dy; x += stepX; }
                if (twiceError < dx) { error += dx; y += stepY; }
                if (x != lastX && y != lastY &&
                    !grid.IsWalkable(new Tile(x, lastY)) && !grid.IsWalkable(new Tile(lastX, y))) return false;
                if ((x != to.X || y != to.Y) && !grid.IsWalkable(new Tile(x, y))) return false;
            }
            return true;
        }

        static void ObserveInjury(World world, Character observer, Character subject)
        {
            var previous = world.Interactions.KnownInjury(observer.Id, subject.Id);
            var level = subject.Injury;
            if (previous?.Level == level || previous == null && level == InjuryLevel.None) return;
            var causes = previous.HasValue
                ? new[] { new CauseCandidate(previous.Value.Fact, CauseKind.Condition, 1f) } : null;
            var fact = world.Log.Record(world.Clock.Tick, LogType.StateChange, "ObservedInjury", 1,
                new[] { observer.Id, subject.Id }, causes, textKey: "log.observed_injury." + level,
                textArgs: new[] { observer.Name, subject.Name });
            world.Interactions.RecordInjuryObservation(observer.Id, subject.Id, level, fact.Id);
        }

        /// <summary>04 4.8 사교 대상 점수가 가장 높은 대화 가능 주민(범위 안, 쌍 하루 상한 남음). 동률이면 ID 순.</summary>
        public (Character target, float score) SelectSocialTarget(World world, Character self)
        {
            Character best = null;
            float bestScore = float.MinValue;
            foreach (var t in world.Characters.Present())
            {
                if (t.Id == self.Id || !IsTalkable(world, t)) continue;
                float d = Distance(self, t);
                if (d > _b.TargetRange || world.Interactions.Today(self.Id, t.Id) >= _data.Balance.Interactions.DailyPairCap) continue;
                var rel = world.Relations.Get(self.Id, t.Id);
                float affinity = rel?.Affinity.Value ?? 0f;
                float score = affinity / 100f * _b.TargetAffinityWeight
                              + (d <= _b.SamePlaceDistance ? _b.TargetSamePlaceWeight : 0f)
                              + (1f - Math.Min(1f, d / _b.TargetRange)) * _b.TargetDistanceWeight
                              + _b.TargetTalkableWeight
                              + (t.Stress / 100f >= _b.ComfortStressThreshold ? ComfortMotive(self) : 0f)
                              + AI.MotiveEffects.TargetBias(_data, self, t.Id).bias * _b.TargetMotiveWeight // 걱정 +, 앙금 − (04 4.15 단계 11)
                              + SeekScore(world, self, t); // 사과·화해할 이유가 있는 사람을 찾아간다 (05 5.3)
                if (score > bestScore) { best = t; bestScore = score; }
            }
            return (best, best == null ? 0f : Math.Max(0f, Math.Min(1f, bestScore)));
        }

        /// <summary>찾아가는 기울기: seekBias가 있는 상호작용마다 시도 경향 × seekBias (조건·쿨다운을 통과할 때만).</summary>
        float SeekScore(World world, Character self, Character t)
        {
            float s = 0f;
            foreach (var x in _data.Interactions)
                if (x.SeekBias > 0f) s += TendencyWeight(world, self, t, x) * x.SeekBias;
            return s;
        }

        float ComfortMotive(Character c)
        {
            float m = 0f;
            foreach (var t in c.Traits)
                if (_traits.TryGetValue(t, out var td)) m += td.ComfortMotive;
            return m;
        }

        // ---------- 상호작용 ----------

        /// <summary>
        /// self가 target에게 상호작용을 건다. 종류 추첨 → 성공 판정 → 결과 처리 → (언쟁 실패면) 악화.
        /// 두 사람을 상호작용 시간 동안 묶고, 끝나는 틱을 돌려준다. 고를 종류가 없으면 null.
        /// </summary>
        public long? Interact(World world, Character self, Character target)
        {
            var rng = world.Rng[RngStream.Social];
            long now = world.Clock.Tick;
            var ctx = new InteractionContext(world, self, target);

            // 시도 경향 가중 추첨 (조건·쿨다운을 통과한 고를 수 있는 종류).
            var options = new List<(InteractionDef def, float weight)>();
            foreach (var x in _data.Interactions)
            {
                float w = TendencyWeight(world, self, target, x, ctx);
                if (w > 0f) options.Add((x, w));
            }
            if (options.Count == 0) return null;
            var chosen = Pick(options, rng);
            return Run(world, self, target, chosen, ctx, CausesOfChoice(world, self, target, chosen, ctx));
        }

        /// <summary>
        /// 시도 경향 가중치 (05 5.3 구현 규칙): 고를 수 있고 조건·쿨다운을 통과하면
        /// (base + 사교 결핍 × socialDeficit) × 시도자 특성 배수 × 동기 배수, 아니면 0.
        /// </summary>
        public float TendencyWeight(World world, Character self, Character target, InteractionDef x, InteractionContext ctx = null)
            => TendencyWeight(world, self, target, x, ctx, false);

        /// <summary>
        /// 시도 경향 가중치. atOccasion이 참이면 차려진 자리의 판정(24.5)이라 occasionOnly 종류도 후보다.
        /// 거짓이면(L7·찾아가기) occasionOnly 종류는 0.
        /// </summary>
        public float TendencyWeight(World world, Character self, Character target, InteractionDef x, InteractionContext ctx, bool atOccasion)
        {
            if (!x.Selectable) return 0f;
            if (x.OccasionOnly && !atOccasion) return 0f;
            if (x.CalmHours > 0f && InCalmPeriod(world, self, target, x.CalmHours)) return 0f;
            if (x.OffenseRequiredHours > 0f && ApologyCause(world, self, target, x.OffenseRequiredHours) == null) return 0f;
            ctx = ctx ?? new InteractionContext(world, self, target);
            if (x.Condition != null && (x.ParsedCondition == null || !DslEvaluator.Test(x.ParsedCondition, ctx))) return 0f;
            long last = world.Interactions.LastTick(self.Id, target.Id, x.Id);
            if (last != long.MinValue && world.Clock.Tick - last < (long)(x.CooldownHours * SimClock.MinutesPerHour)) return 0f; // 기록 없음 = 쿨다운 없음
            float w = (x.Tendency.Base + (1f - self.Need(NeedIds.Social) / Character.NeedMax) * x.Tendency.SocialDeficit)
                      * TraitProduct(self, x.Tendency.TraitMultipliers)
                      * AI.MotiveEffects.Tendency(_data, self, target.Id, x.Id); // 동기 배수 (05 5.3)
            return Math.Max(0f, w);
        }

        /// <summary>
        /// 정해진 상호작용 (05 5.3 구현 규칙, 04 4.6 단계 9a): 추첨·조건·쿨다운 없이 kind를 한다. cause가 있으면 사실의 원인(결정 사실).
        /// </summary>
        public long InteractAs(World world, Character self, Character target, InteractionDef kind, EntryId? cause)
            => Run(world, self, target, kind, new InteractionContext(world, self, target),
                cause.HasValue ? new[] { new CauseCandidate(cause.Value, CauseKind.Trigger, 1f) } : null);

        /// <summary>
        /// 차려진 자리의 손님 쌍 판정 (24.5 식탁의 대화, 05 5.3 차려진 자리의 판정). L7 경로(Interact)와 같은 종류 추첨·성공 판정·
        /// 효과·기록(쿨다운·오늘 횟수)·악화를 쓴다. 다른 점은 넷: 묶지 않는다(BusyUntilTick·이동·활동을 바꾸지 않는다),
        /// 계기 사실(OccasionHeld)을 원인(Trigger)에 더한다, occasionOnly 종류도 후보다, 대화 가능 조건을 보지 않는다.
        /// 쌍의 하루 상한은 부르는 쪽이 본다. 고를 종류가 없으면 null.
        /// </summary>
        public OccasionTalk InteractAtOccasion(World world, Character self, Character target, EntryId trigger)
        {
            var rng = world.Rng[RngStream.Social];
            var ctx = new InteractionContext(world, self, target);
            var options = new List<(InteractionDef def, float weight)>();
            foreach (var x in _data.Interactions)
            {
                float w = TendencyWeight(world, self, target, x, ctx, true);
                if (w > 0f) options.Add((x, w));
            }
            if (options.Count == 0) return null;
            var chosen = Pick(options, rng);
            var causes = CausesOfChoice(world, self, target, chosen, ctx);
            if (trigger.IsValid) causes.Add(new CauseCandidate(trigger, CauseKind.Trigger, 1f));
            var (fact, success, escalated, _) = Settle(world, self, target, chosen, ctx, causes);
            return new OccasionTalk(chosen, fact, success, escalated);
        }

        long Run(World world, Character self, Character target, InteractionDef kind, InteractionContext ctx, IEnumerable<CauseCandidate> causes)
        {
            var (_, _, _, until) = Settle(world, self, target, kind, ctx, causes);
            Bind(world, self, until);
            Bind(world, target, until);
            return until;
        }

        /// <summary>성공 판정 → 결과 처리 → (조건이 맞으면) 악화. 묶지 않는다. 끝나는 틱(상호작용 시간, 악화면 더한 값)을 돌려준다.</summary>
        (LogEntry fact, bool success, InteractionDef escalated, long until) Settle(World world, Character self, Character target,
            InteractionDef kind, InteractionContext ctx, IEnumerable<CauseCandidate> causes)
        {
            var rng = world.Rng[RngStream.Social];
            long now = world.Clock.Tick;
            InteractionDef escalated = null;
            var fact = Resolve(world, self, target, kind, rng, causes);
            long until = now + kind.DurationMinutes;

            // 악화: 실패한 언쟁(또는 onSuccess면 성공한 폭발)이 조건을 만족하면 확률로 주먹다짐 (5.3).
            var esc = kind.Escalate;
            if (esc != null && fact.success == esc.OnSuccess && (esc.ParsedCondition == null || DslEvaluator.Test(esc.ParsedCondition, ctx)))
            {
                var previous = esc.PreviousFailureHours > 0f
                    ? LatestBetween(world, self, target, esc.PreviousFailureHours, e => e.Id.Value < fact.entry.Id.Value &&
                        (IsRepair(e) || e.SubType == kind.Id))
                    : null;
                float chance = EscalateChance(self, target, esc);
                bool hasPriorFailure = previous != null && previous.SubType == kind.Id && Failed(previous)
                    && now - previous.Tick >= kind.DurationMinutes;
                if ((esc.PreviousFailureHours <= 0f || hasPriorFailure) && rng.NextDouble() < chance)
                {
                    var to = _data.Interaction(esc.To);
                    var escalationCauses = new List<CauseCandidate> { new CauseCandidate(fact.entry.Id, CauseKind.Trigger, 1f) };
                    if (previous != null) escalationCauses.Add(new CauseCandidate(previous.Id, CauseKind.Condition, 1f));
                    Resolve(world, self, target, to, rng, escalationCauses);
                    until += to.DurationMinutes;
                    escalated = to;
                }
            }
            return (fact.entry, fact.success, escalated, until);
        }

        (LogEntry entry, bool success) Resolve(World world, Character self, Character target, InteractionDef kind, Pcg32 rng, IEnumerable<CauseCandidate> causes)
        {
            bool success = !kind.SuccessChance.HasValue || rng.NextDouble() < SuccessChance(world, self, target, kind);
            return (RecordOutcome(world, self, target, kind, success, causes), success);
        }

        static bool Failed(LogEntry e) => e.TextKey?.EndsWith(".fail", StringComparison.Ordinal) == true;

        bool IsRepair(LogEntry e) => !Failed(e) && _data.Interaction(e.SubType)?.RepairsOnSuccess == true;

        bool IsOffense(LogEntry e, CharacterId actor)
        {
            var kind = _data.Interaction(e.SubType);
            if (kind == null) return false;
            if (Failed(e)) return kind.BothOffendOnFailure;
            return kind.BothOffendOnSuccess || kind.OffendsOnSuccess && e.Actors[0] == actor;
        }

        bool InCalmPeriod(World world, Character self, Character target, float hours)
        {
            var latest = LatestBetween(world, self, target, hours,
                e => !Failed(e) && _data.Interaction(e.SubType)?.CalmsOnSuccess == true || IsOffense(e, target.Id));
            return latest != null && !IsOffense(latest, target.Id);
        }

        LogEntry ApologyCause(World world, Character self, Character target, float hours)
        {
            var latest = LatestBetween(world, self, target, hours, e => IsRepair(e) || IsOffense(e, self.Id));
            return latest != null && !IsRepair(latest) ? latest : null;
        }

        static LogEntry LatestBetween(World world, Character self, Character target, float hours, Func<LogEntry, bool> matches)
        {
            long first = world.Clock.Tick - (long)(hours * SimClock.MinutesPerHour);
            LogEntry latest = null;
            foreach (var list in new[] { world.Log.Permanent, world.Log.Volatile })
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var e = list[i];
                    if (e.Tick < first || latest != null && e.Id.Value <= latest.Id.Value) break;
                    if (e.Type != LogType.Interaction || e.Actors.Count != 2) continue;
                    var a = e.Actors[0];
                    var b = e.Actors[1];
                    if ((a == self.Id && b == target.Id || a == target.Id && b == self.Id) && matches(e))
                    {
                        latest = e;
                        break;
                    }
                }
            return latest;
        }

        List<CauseCandidate> CausesOfChoice(World world, Character self, Character target, InteractionDef kind, InteractionContext ctx)
        {
            var causes = new List<CauseCandidate>();
            if (kind.OffenseRequiredHours > 0f)
            {
                var offense = ApologyCause(world, self, target, kind.OffenseRequiredHours);
                if (offense != null)
                {
                    causes.Add(new CauseCandidate(offense.Id, CauseKind.Trigger, 1f));
                    return causes;
                }
            }

            if (kind.ParsedCondition == null) return causes;
            var sources = new List<SourceRef>();
            if (!DslEvaluator.Test(kind.ParsedCondition, ctx, sources)) return causes;
            float share = 1f / Math.Max(1, sources.Count);
            long now = world.Clock.Tick;
            foreach (var source in sources)
            {
                var owner = world.Characters.Get(new CharacterId(source.OwnerId));
                if (owner == null) continue;
                EntryId? background = null;
                switch (source.Type)
                {
                    case SourceType.Memory:
                        background = owner.Memories.Items.FirstOrDefault(m => m.Id.Value == source.Key)?.CauseEntry;
                        break;
                    case SourceType.Motive:
                        background = new EntryId(source.Key);
                        break;
                    case SourceType.Trait:
                        var trait = owner.Traits[source.Key];
                        if (_traits.TryGetValue(trait, out var definition))
                            background = RecordBasis(world, self, target, "trait", owner.Name, definition.Name);
                        break;
                    case SourceType.ValueGap:
                        var counterpart = world.Characters.Get(new CharacterId(source.Key));
                        if (counterpart != null)
                            background = RecordBasis(world, self, target, "values", owner.Name, counterpart.Name,
                                InteractionContext.ValueGap(owner, counterpart).ToString(System.Globalization.CultureInfo.InvariantCulture));
                        break;
                    case SourceType.Ledger:
                        TrackedValue tracked;
                        Character other = null;
                        string axis = null;
                        if (RelationLedgerKey.Is(source.Key))
                        {
                            var key = RelationLedgerKey.Decode(source.Key);
                            other = world.Characters.Get(new CharacterId(key.target));
                            axis = key.axis;
                            tracked = other == null ? null : world.Relations.Get(owner.Id, other.Id)?.Axis(axis);
                        }
                        else tracked = owner.Tracked(source.Key);
                        if (tracked == null) break;
                        int sign = tracked.Value < 0f ? -1 : 1;
                        var top = tracked.Ledger.TopContributors(2, sign, now).Where(c => world.Log.Get(c.entry) != null).ToList();
                        foreach (var (entry, weight) in top)
                            causes.Add(new CauseCandidate(entry, CauseKind.Condition, share * weight));
                        if (top.Count == 0)
                        {
                            var value = tracked.Value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
                            background = other != null
                                ? RecordBasis(world, self, target, "relation." + axis, owner.Name, other.Name, value)
                                : RecordBasis(world, self, target, "stress", owner.Name, value);
                        }
                        break;
                }
                if (background.HasValue) causes.Add(new CauseCandidate(background.Value, CauseKind.Condition, share));
            }
            return causes;
        }

        static EntryId RecordBasis(World world, Character self, Character target, string kind, params string[] args)
            => world.Log.Record(world.Clock.Tick, LogType.StateChange, "SocialContext", 1, new[] { self.Id, target.Id },
                textKey: "log.social_basis." + kind, textArgs: args).Id;

        /// <summary>
        /// 결과 처리 (5.3 순서): 사실 → 관계 → 기분 → 스트레스·욕구 → 사교 회복 → 라벨. 판정 없이 결과를 정해 부를 수도 있다
        /// (스토리렛이 상호작용을 일으킬 때, 테스트).
        /// </summary>
        public LogEntry ApplyOutcome(World world, Character self, Character target, InteractionDef kind, bool success, EntryId? trigger = null)
            => RecordOutcome(world, self, target, kind, success,
                trigger.HasValue ? new[] { new CauseCandidate(trigger.Value, CauseKind.Trigger, 1f) } : null);

        LogEntry RecordOutcome(World world, Character self, Character target, InteractionDef kind, bool success, IEnumerable<CauseCandidate> causes)
        {
            long now = world.Clock.Tick;
            var entry = world.Log.Record(now, LogType.Interaction, kind.Id, kind.Importance, new[] { self.Id, target.Id }, causes,
                textKey: "log.interaction." + kind.Id + (success ? "" : ".fail"), textArgs: new[] { self.Name, target.Name });
            // 대사는 관계가 바뀌기 전 상태로 고른다.
            bool reply = !success && kind.TargetSpeaksOnFailure;
            entry.LineTopicTextKey = TopicTextKey(world, entry);
            entry.LineId = _lines.Pick(world, reply ? target : self, reply ? self : target,
                LineKeys.For(kind.Id, success), entry.LineTopicTextKey != null);

            foreach (var e in success ? kind.Success : kind.Failure) Apply(world, self, target, e, entry.Id);

            if (success && kind.RestoresSocialOnSuccess)
            {
                // 관계별 회복량은 결과가 라벨에 반영되기 전에 둘 다 정한다 (05 5.3).
                float selfRestore = SocialRestoreFor(world, self, target);
                float targetRestore = SocialRestoreFor(world, target, self);
                AddNeed(self, NeedIds.Social, selfRestore);
                AddNeed(target, NeedIds.Social, targetRestore);
            }
            foreach (var r in new[] { world.Relations.Get(self.Id, target.Id), world.Relations.Get(target.Id, self.Id) })
            {
                if (r == null) continue;
                r.LastInteractionTick = now;
                _relations.RefreshLabel(world, r);
            }
            world.Interactions.Record(self.Id, target.Id, kind.Id, now);
            return entry;
        }

        string TopicTextKey(World world, LogEntry entry)
        {
            foreach (var link in entry.Causes)
            {
                if (link.Kind != CauseKind.Trigger) continue;
                var cause = world.Log.Get(link.Entry);
                if (cause?.Type != LogType.Interaction || cause.Actors.Count != 2) continue;
                if (!cause.Actors.Contains(entry.Actors[0]) || !cause.Actors.Contains(entry.Actors[1])) continue;
                var key = _data.Interaction(cause.SubType)?.TopicTextKey;
                if (key != null) return key;
            }
            return null;
        }

        /// <summary>5.3 성공 판정. 고정 확률이면 보정 없음. 5%~95%.</summary>
        public float SuccessChance(World world, Character self, Character target, InteractionDef kind)
        {
            float p = kind.SuccessChance ?? 1f;
            if (kind.FixedChance) return p;
            var targetToSelf = world.Relations.Get(target.Id, self.Id);
            p += (self.Stats[StatId.Cha] - _b.CharismaBase) * _b.SuccessPerCharisma
                 + (targetToSelf?.Affinity.Value ?? 0f) * _b.SuccessPerAffinity
                 + target.Mood * _b.SuccessPerMood;
            foreach (var t in target.Traits) // 받는 쪽 성격 (05 5.3 사과·화해: 다정하면 잘 받아 준다)
                if (kind.TargetTraitChance.TryGetValue(t, out var add)) p += add;
            return Math.Max(_b.SuccessMin, Math.Min(_b.SuccessMax, p));
        }

        void Apply(World world, Character self, Character target, InteractionEffectDef e, EntryId fact)
        {
            long now = world.Clock.Tick;
            if (e.Axis != null)
            {
                bool selfSide = e.Who == EffectWho.Both || e.Who == EffectWho.Self || e.Who == EffectWho.SelfToTarget;
                bool targetSide = e.Who == EffectWho.Both || e.Who == EffectWho.Target || e.Who == EffectWho.TargetToSelf;
                if (selfSide) ChangeAxis(world.Relations.Get(self.Id, target.Id), self, e, fact, now);
                if (targetSide) ChangeAxis(world.Relations.Get(target.Id, self.Id), target, e, fact, now);
                return;
            }

            foreach (var c in Affected(self, target, e.Who))
            {
                if (e.Injury != null)
                {
                    // 부상 (05 5.3.1): 사람마다 따로 판정, 더 무거운 부상이면 그대로. 원인 = 이 상호작용 사실.
                    if (e.Chance.HasValue && world.Rng[RngStream.Social].NextDouble() >= e.Chance.Value) continue;
                    var level = (InjuryLevel)Enum.Parse(typeof(InjuryLevel), e.Injury);
                    if (c.Injury >= level) continue;
                    Combat.Aftermath.Injure(world, _data, c, level, new[] { new CauseCandidate(fact, CauseKind.Trigger, 1f) });
                }
                else if (e.Memory != null)
                {
                    var def = _data.Memory(e.Memory);
                    if (def != null) c.Memories.Add(world, def, c == self ? target.Id : self.Id, fact, _data.Balance.Memory);
                }
                else if (e.MoodFactor != null && _moods.TryGetValue(e.MoodFactor, out var mood))
                    c.MoodFactors.Add(mood, now, _races.TryGetValue(c.RaceId, out var race) ? race.MoodFactorMultiplier : 1f, 0, fact);
                else if (e.Stress.HasValue)
                    c.StressTrack.Change(fact, e.Stress.Value * TraitProduct(c, e.TraitMultipliers), now);
                else if (e.Need != null)
                    AddNeed(c, e.Need, e.Delta * TraitProduct(c, e.TraitMultipliers));
            }
        }

        void ChangeAxis(Relation r, Character observer, InteractionEffectDef e, EntryId fact, long now)
        {
            if (r == null) return;
            float delta = e.Delta * TraitProduct(observer, e.TraitMultipliers);
            switch (e.Axis)
            {
                case RelationAxisIds.Affinity: r.AddAffinity(fact, delta, now); break;
                case RelationAxisIds.Trust: r.AddTrust(fact, delta, now); break;
                default: r.AddRespect(fact, delta, now); break;
            }
        }

        static IEnumerable<Character> Affected(Character self, Character target, string who)
        {
            if (who == EffectWho.Both || who == EffectWho.Self || who == EffectWho.SelfToTarget) yield return self;
            if (who == EffectWho.Both || who == EffectWho.Target || who == EffectWho.TargetToSelf) yield return target;
        }

        /// <summary>observer가 other와 대화해 채우는 사교 (05 5.3): observer→other 라벨별, 없으면 기본값.</summary>
        internal float SocialRestoreFor(World world, Character observer, Character other)
        {
            string label = world.Relations.Get(observer.Id, other.Id)?.Label;
            return label != null && _b.SocialRestoreByLabel.TryGetValue(label, out var v) ? v : _b.SocialRestore;
        }

        static void AddNeed(Character c, string need, float delta)
        {
            for (int i = 0; i < NeedIds.All.Count; i++)
                if (NeedIds.All[i] == need) c.Needs[i] = Math.Max(0f, Math.Min(Character.NeedMax, c.Needs[i] + delta));
        }

        /// <summary>
        /// 상호작용 묶임의 상대 (읽기용, 12.10 상황 문장). c가 지금 묶여 있으면 c가 든 가장 최근 상호작용 사실을 보고,
        /// 그 상대도 같은 시각까지 묶여 있으면 상대를 돌려준다. speaker: c가 사실의 첫째 행위자(말을 건 쪽)인가.
        /// 묶여 있지 않거나 맞는 사실이 없으면(지형 작업처럼 상호작용이 아닌 묶임) null. 상태는 읽기만 한다.
        /// </summary>
        public static CharacterId? BoundPartner(World world, Character c, out bool speaker)
        {
            speaker = false;
            if (c == null || c.BusyUntilTick <= world.Clock.Tick) return null;
            // 두 목록 모두 ID 오름차순이라 뒤에서 처음 만나는 c의 상호작용 사실이 그 목록의 가장 최근 것이다
            var a = LatestInteraction(world.Log.Volatile, c.Id, world.Clock.Tick);
            var b = LatestInteraction(world.Log.Permanent, c.Id, world.Clock.Tick);
            var e = a == null ? b : b == null ? a : a.Id.Value > b.Id.Value ? a : b;
            if (e == null) return null;
            var other = e.Actors[0] == c.Id ? e.Actors[1] : e.Actors[0];
            if (world.Characters.Get(other)?.BusyUntilTick != c.BusyUntilTick) return null;
            speaker = e.Actors[0] == c.Id;
            return other;
        }

        static LogEntry LatestInteraction(IReadOnlyList<LogEntry> list, CharacterId id, long now)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var e = list[i];
                if (e.Type != LogType.Interaction || e.Tick > now || e.Actors.Count < 2) continue;
                if (e.Actors[0] == id || e.Actors[1] == id) return e;
            }
            return null;
        }

        /// <summary>상호작용 동안 묶는다: 걷기를 멈추고 Socializing. 진행 중이던 행동은 끝내고, 풀리면 다시 고른다.</summary>
        static void Bind(World world, Character c, long until)
        {
            c.BusyUntilTick = until;
            c.Move.Clear();
            c.Activity = Activity.Socializing;
        }

        /// <summary>번질 확률 (05 5.3): 기본 × 양쪽 성격 배수 × 둘 사이 동기(앙금) 배수.</summary>
        public float EscalateChance(Character self, Character target, EscalateDef esc)
        {
            float chance = esc.Chance * TraitProduct(self, esc.TraitMultipliers) * TraitProduct(target, esc.TraitMultipliers);
            float max = _data.Balance.Motives.MaxIntensity;
            foreach (var kv in esc.MotiveMultipliers)
            {
                float a = self.Motives.Find(kv.Key, target.Id)?.Intensity ?? 0f;
                float b = target.Motives.Find(kv.Key, self.Id)?.Intensity ?? 0f;
                chance *= 1f + kv.Value * Math.Max(a, b) / Math.Max(1f, max);
            }
            return chance;
        }

        float TraitProduct(Character c, Dictionary<string, float> multipliers)
        {
            float m = 1f;
            if (multipliers == null || multipliers.Count == 0) return m;
            foreach (var t in c.Traits)
                if (multipliers.TryGetValue(t, out var v)) m *= v;
            return m;
        }

        static InteractionDef Pick(List<(InteractionDef def, float weight)> options, Pcg32 rng)
        {
            double total = options.Sum(o => (double)o.weight);
            double r = rng.NextDouble() * total;
            foreach (var (def, weight) in options)
            {
                if (r < weight) return def;
                r -= weight;
            }
            return options[options.Count - 1].def;
        }
    }

    /// <summary>차려진 자리의 판정 한 번의 결과 (24.5 식탁의 대화). 악화가 났으면 Escalated에 번진 종류(주먹다짐).</summary>
    public sealed class OccasionTalk
    {
        public InteractionDef Kind { get; }
        public LogEntry Fact { get; }
        public bool Success { get; }
        public InteractionDef Escalated { get; }

        public OccasionTalk(InteractionDef kind, LogEntry fact, bool success, InteractionDef escalated)
        {
            Kind = kind; Fact = fact; Success = success; Escalated = escalated;
        }
    }

    /// <summary>상호작용 조건식의 세계 (05 5.3 구현 규칙 어휘). 관계 값은 관계 장부를 출처로 넘긴다.</summary>
    public sealed class InteractionContext : IDslContext
    {
        readonly World _world;
        readonly Character _self;
        readonly Character _target;

        public InteractionContext(World world, Character self, Character target)
        {
            _world = world;
            _self = self;
            _target = target;
        }

        /// <summary>self와 speaker(대사 조건, 5.9)는 시도자다.</summary>
        Character Who(string role) => role == "self" || role == "speaker" ? _self : role == "target" ? _target : throw new NotSupportedException(role);

        public DslValue Resolve(IReadOnlyList<string> path, List<SourceRef> sources)
        {
            var c = Who(path[0]);
            if (path.Count == 1) return DslValue.OfEntity(c.Id.Value);
            switch (path[1])
            {
                case "stress":
                    sources.Add(new SourceRef(SourceType.Ledger, c.Id.Value, LedgerKind.Stress));
                    return DslValue.Of(c.Stress);
                case "mood": return DslValue.Of(c.Mood);
                case "cha": return DslValue.Of(c.Stats[StatId.Cha]);
                case "race": return DslValue.Of(c.RaceId);
                default: throw new NotSupportedException($"상호작용 조건에는 '{string.Join(".", path)}'가 없습니다");
            }
        }

        internal static int ValueGap(Character a, Character b)
        {
            int gap = 0;
            for (int i = 0; i < a.Values.Length; i++) gap = Math.Max(gap, Math.Abs(a.Values[i] - b.Values[i]));
            return gap;
        }

        public DslValue Call(string name, IReadOnlyList<DslValue> args, string member, List<SourceRef> sources)
        {
            switch (name)
            {
                case "relation":
                    var r = _world.Relations.Get(new CharacterId(args[0].Entity), new CharacterId(args[1].Entity));
                    if (r == null) return DslValue.Of(0);
                    int axis = member == "affinity" ? 0 : member == "trust" ? 1 : 2;
                    sources.Add(new SourceRef(SourceType.Ledger, args[0].Entity, RelationLedgerKey.Of(args[1].Entity, axis)));
                    return DslValue.Of(r.Axis(member).Value);
                case "has":
                    var who = _world.Characters.Get(new CharacterId(args[0].Entity));
                    int index = who?.Traits.IndexOf(args[1].Text) ?? -1;
                    if (index >= 0) sources.Add(new SourceRef(SourceType.Trait, who.Id.Value, index));
                    return DslValue.Of(index >= 0);
                case "valueGap":
                    var a = _world.Characters.Get(new CharacterId(args[0].Entity));
                    var b = _world.Characters.Get(new CharacterId(args[1].Entity));
                    sources.Add(new SourceRef(SourceType.ValueGap, a.Id.Value, b.Id.Value));
                    return DslValue.Of(ValueGap(a, b));
                case "memory": // 그 사람에 대한 기억 (05 5.3 화해의 근거)
                {
                    var holder = _world.Characters.Get(new CharacterId(args[0].Entity));
                    CharacterId? subject = args.Count > 2 ? new CharacterId(args[2].Entity) : (CharacterId?)null;
                    if (holder == null) return DslValue.Of(false);
                    foreach (var m in holder.Memories.Items)
                        if (m.Type == args[1].Text && (!subject.HasValue || m.Subject == subject))
                        {
                            sources.Add(new SourceRef(SourceType.Memory, holder.Id.Value, m.Id.Value));
                            return DslValue.Of(true);
                        }
                    return DslValue.Of(false);
                }
                case "hoursWorkedNear":
                    return DslValue.Of(_world.Interactions.HoursWorkedNear(new CharacterId(args[0].Entity), new CharacterId(args[1].Entity)));
                case "motive": // 동기 강도 (04 4.15)
                {
                    var holder = _world.Characters.Get(new CharacterId(args[0].Entity));
                    CharacterId? subject = args.Count > 2 ? new CharacterId(args[2].Entity) : (CharacterId?)null;
                    if (holder == null) return DslValue.Of(0);
                    foreach (var m in holder.Motives.Items)
                        if (m.Type == args[1].Text && (!subject.HasValue || m.Subject == subject))
                        {
                            sources.Add(AI.MotiveEffects.SourceOf(holder, m));
                            return DslValue.Of(m.Intensity);
                        }
                    return DslValue.Of(0);
                }
                default:
                    throw new NotSupportedException($"상호작용 조건에는 함수 '{name}'가 없습니다");
            }
        }
    }

    /// <summary>관계 축 장부의 SourceRef 키 (04 4.8): 1000 + 대상 ID × 3 + 축 번호(호감 0, 신뢰 1, 존경 2).</summary>
    public static class RelationLedgerKey
    {
        public const int Base = 1000;
        public static readonly string[] Axes = { RelationAxisIds.Affinity, RelationAxisIds.Trust, RelationAxisIds.Respect };

        public static int Of(int target, int axis) => Base + target * 3 + axis;
        public static bool Is(int key) => key >= Base;
        public static (int target, string axis) Decode(int key) => ((key - Base) / 3, Axes[(key - Base) % 3]);
    }
}
