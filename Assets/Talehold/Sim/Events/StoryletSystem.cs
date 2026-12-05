using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Events
{
    /// <summary>
    /// 스토리렛 엔진 (05 5.7 구현 규칙). hourly·scheduled는 정시 단계, onFact는 틱 9단계에서 처리한다.
    /// 무작위는 Events 스트림. 후보는 데이터 순서.
    /// 틱을 넘는 상태(발생 기록·쿨다운·대기 사실·대기 장면)는 World.StoryletLedger에 둔다 (08 8.5).
    /// 이 객체에는 정의에서 다시 만들 수 있는 것만 있다.
    /// </summary>
    public sealed class StoryletSystem
    {
        readonly GameData _data;
        readonly StoryletsBalance _b;
        readonly HashSet<string> _watched;
        readonly DecisionSystem _decisions;
        StoryletLedger _ledger; // Register한 World의 장부 (HasFired용)

        public StoryletSystem(GameData data, DecisionSystem decisions = null)
        {
            _decisions = decisions ?? new DecisionSystem(data);
            _data = data;
            _b = data.Balance.Storylets;
            _watched = new HashSet<string>(data.Storylets.Where(s => s.Trigger.Type == StoryletTriggers.OnFact).SelectMany(s => s.Trigger.AllFacts), StringComparer.Ordinal); // fact + facts (05 5.7)
        }

        /// <summary>틱 단계에 등록하고 사실 기록을 구독한다.</summary>
        public void Register(World world)
        {
            _ledger = world.StoryletLedger;
            world.Pipeline.Register(TickStage.Hourly, new HourlyStep(this));
            world.Pipeline.Register(TickStage.FactReactions, new FactStep(this));
            var tb = _data.Balance.Storyteller;
            var ledger = world.StoryletLedger;
            world.Log.Recorded += e =>
            {
                world.Storyteller.Observe(e, tb); // 긴장도 (스토리텔러)
                if (_watched.Contains(e.SubType)) ledger.EnqueueFact(e, ledger.Depth);
            };
            world.Daily.At(0, 0, "storyteller", w => w.Storyteller.DailyDecay(tb));
        }

        /// <summary>한 번이라도 발생했나 (테스트·스토리텔러). 장부는 World.StoryletLedger.</summary>
        public bool HasFired(string id) => _ledger != null && _ledger.HasFired(id);

        sealed class HourlyStep : ITickSystem
        {
            readonly StoryletSystem _s;
            public HourlyStep(StoryletSystem s) => _s = s;
            public void Tick(World world) => _s.Hourly(world);
        }

        sealed class FactStep : ITickSystem
        {
            readonly StoryletSystem _s;
            public FactStep(StoryletSystem s) => _s = s;
            public void Tick(World world)
            {
                world.StoryletLedger.Scenes.Flush(world, _s._data, world.Run.Phase == RunPhase.Life); // 전투 중 난 이야기의 장면 (17.13)
                _s.AtStart(world);
                _s.Reactions(world);
            }
        }

        /// <summary>
        /// 시작 시각 이하로 잡힌 예약 사건은 런의 첫 틱에 난다 (07 7.13 1일 06시 환영).
        /// 시간마다 단계는 정시에만 돌아 시작 시각(정시)을 지난 뒤에는 잡지 못한다.
        /// </summary>
        void AtStart(World world)
        {
            long start = (long)_data.Balance.StartHour * SimClock.MinutesPerHour;
            if (world.Clock.Tick != start + 1) return;
            foreach (var s in _data.Storylets.Where(s => s.Trigger.Type == StoryletTriggers.Scheduled))
                if ((long)(s.Trigger.Day - 1) * SimClock.MinutesPerDay + s.Trigger.Hour * SimClock.MinutesPerHour <= start)
                    TryFire(world, s, null);
        }

        // ---------- 발생 시점 ----------

        void Hourly(World world)
        {
            long now = world.Clock.Tick;
            long start = (long)_data.Balance.StartHour * SimClock.MinutesPerHour; // 런은 이 시각에서 시작해 첫 틱에 +1분이 된다
            foreach (var s in _data.Storylets.Where(s => s.Trigger.Type == StoryletTriggers.Scheduled))
            {
                long at = (long)(s.Trigger.Day - 1) * SimClock.MinutesPerDay + s.Trigger.Hour * SimClock.MinutesPerHour;
                if (at > start && now == at) TryFire(world, s, null); // 시작 시각 이하는 Reactions가 첫 틱에 (07 7.13)
            }

            var hourly = _data.Storylets.Where(s => s.Trigger.Type == StoryletTriggers.Hourly).ToList();
            if (hourly.Count == 0) return;
            var rng = world.Rng[RngStream.Events];
            var teller = world.Storyteller;
            var tb = _data.Balance.Storyteller;
            if (!rng.Chance(_b.HourlyChance * teller.ChanceMultiplier(now, tb))) return; // 스토리텔러 배수

            var candidates = new List<(StoryletDef def, Binding binding, double weight)>();
            foreach (var s in hourly)
            {
                if (!teller.Allows(s, now, tb)) continue;
                var b = Bind(world, s, null);
                if (b != null) candidates.Add((s, b, s.Weight * teller.WeightMultiplier(s, world, tb)));
            }
            if (candidates.Count == 0) return;
            double total = candidates.Sum(c => c.weight);
            double r = rng.NextDouble() * total;
            foreach (var c in candidates)
            {
                r -= c.weight;
                if (r < 0) { Fire(world, _data, _decisions, c.def, c.binding, null); return; }
            }
            Fire(world, _data, _decisions, candidates[candidates.Count - 1].def, candidates[candidates.Count - 1].binding, null);
        }

        void Reactions(World world)
        {
            var ledger = world.StoryletLedger;
            while (ledger.PendingFactCount > 0)
            {
                var (fact, depth) = ledger.DequeueFact();
                if (depth >= _b.MaxDepth || fact.Actors.Count == 0) continue; // fact.actor가 없으면 반응하지 않는다
                foreach (var s in _data.Storylets)
                {
                    if (s.Trigger.Type != StoryletTriggers.OnFact || !s.Trigger.Matches(fact.SubType)) continue; // 한 사실은 한 스토리렛을 한 번만
                    ledger.Depth = depth + 1; // 이 안에서 생긴 사실은 한 단계 깊다
                    TryFire(world, s, fact);
                    ledger.Depth = 0;
                }
            }
        }

        // ---------- 판정과 발생 ----------

        internal sealed class Binding
        {
            public readonly Dictionary<string, Character> Roles = new Dictionary<string, Character>(StringComparer.Ordinal);
            public readonly List<Character> Order = new List<Character>();
            public readonly List<SourceRef> Sources = new List<SourceRef>();
        }

        void TryFire(World world, StoryletDef s, LogEntry fact)
        {
            var b = Bind(world, s, fact);
            if (b != null) Fire(world, _data, _decisions, s, b, fact);
        }

        /// <summary>날짜·once·쿨다운 → 배역 → 조건. 하나라도 안 되면 null.</summary>
        Binding Bind(World world, StoryletDef s, LogEntry fact)
        {
            long now = world.Clock.Tick;
            int day = world.Clock.Day;
            if (s.DayRange != null && (day < s.DayRange[0] || day > s.DayRange[1])) return null;
            if (s.Tutorial && !world.Options.Tutorial) return null; // 가이드 사건 (07 7.13)
            var ledger = world.StoryletLedger;
            if ((s.Once || s.Trigger.Type == StoryletTriggers.Scheduled) && ledger.HasFired(s.Id)) return null;
            bool perRole = s.CooldownScope != null && s.CooldownScope.StartsWith("perRole:", StringComparison.Ordinal);
            if (!perRole && s.CooldownDays > 0 && ledger.TryGetLastFired(s.Id, out var last) && now - last < s.CooldownDays * SimClock.MinutesPerDay) return null;

            var b = new Binding();
            var rng = world.Rng[RngStream.Events];
            foreach (var role in s.Roles)
            {
                var scored = new List<(Character c, double priority, List<SourceRef> sources)>();
                foreach (var c in world.Characters.All.Where(c => c.Status == CharacterStatus.Active && !b.Order.Contains(c)).OrderBy(c => c.Id.Value))
                {
                    if (perRole && s.CooldownScope.Substring(8) == role.Name && ledger.TryGetRoleCooldown(s.Id, c.Id.Value, out var cd)
                        && now - cd < s.CooldownDays * SimClock.MinutesPerDay) continue;
                    var ctx = new StoryletContext(world, _data, b.Roles, c, fact);
                    var src = new List<SourceRef>();
                    if (role.ParsedFilter != null && !DslEvaluator.Test(role.ParsedFilter, ctx, src)) continue;
                    double p = role.ParsedPriority == null ? 0 : Math.Max(0, DslEvaluator.Number(role.ParsedPriority, ctx, src));
                    scored.Add((c, p, src));
                }
                if (scored.Count == 0) return null;
                var top = scored.OrderByDescending(x => x.priority).ThenBy(x => x.c.Id.Value).Take(_b.BindTop).ToList();
                double total = top.Sum(x => x.priority + 1);
                double r = rng.NextDouble() * total;
                var pick = top[top.Count - 1];
                foreach (var x in top)
                {
                    r -= x.priority + 1;
                    if (r < 0) { pick = x; break; }
                }
                b.Roles[role.Name] = pick.c;
                b.Order.Add(pick.c);
                b.Sources.AddRange(pick.sources);
            }

            var cond = new StoryletContext(world, _data, b.Roles, null, fact);
            if (!DslEvaluator.AllTrue(s.ParsedConditions, cond, b.Sources)) return null;
            return b;
        }

        /// <summary>
        /// 발생 (05 5.7): 사건 사실 → 효과 → 장면 → 결정 → 쿨다운. 자리 사건(24.4)도 이 길을 쓴다:
        /// occasion이 있으면 효과식이 그 자리(leaveOccasion)를 안다.
        /// </summary>
        internal static void Fire(World world, GameData data, DecisionSystem decisions, StoryletDef s, Binding b, LogEntry fact,
            Lord.OccasionRecord occasion = null)
        {
            long now = world.Clock.Tick;
            var causes = new List<CauseCandidate>();
            if (fact != null) causes.Add(new CauseCandidate(fact.Id, CauseKind.Trigger, 1f));
            causes.AddRange(SourceCauses(world, b.Sources.Distinct().ToList()));

            var args = b.Order.Select(c => c.Name).ToList();
            if (fact != null && fact.Actors.Count > 0) args.Add(world.Characters.Get(fact.Actors[0])?.Name ?? "");
            var entry = world.Log.Record(now, LogType.Storylet, s.Id, s.Log.Importance, b.Order.Select(c => c.Id).ToArray(), causes,
                textKey: s.TextKey, textArgs: args.ToArray());
            if (s.Arc != null) { entry.ArcId = s.Arc.Id; entry.ArcStep = s.Arc.Step; entry.ArcFinal = s.Arc.Final; } // 줄기 (12.9)

            DslEffects.ApplyAll(s.ParsedEffects, new EffectScope(world, data, b.Roles, entry.Id, s.Id, occasion));
            if (s.Scene.Count > 0) // 이야기 장면 (17.13). 전투 중이면 생활로 돌아와서
            {
                if (world.Run.Phase == RunPhase.Life) StoryScenes.Play(world, data, s, b.Roles, entry.Id);
                else world.StoryletLedger.Scenes.Add(s, b.Roles, entry.Id, now + (long)(data.Balance.Storylets.ScenePendingHours * SimClock.MinutesPerHour));
            }
            if (s.Decision != null)
            {
                decisions.Open(world, s, entry.Id, b.Roles, b.Order); // 성주 결정 (5.11 단계 8)
                world.Storyteller.LastDecision = now;
            }

            world.StoryletLedger.MarkFired(s.Id, now);
            if (s.CooldownScope != null && s.CooldownScope.StartsWith("perRole:", StringComparison.Ordinal)
                && b.Roles.TryGetValue(s.CooldownScope.Substring(8), out var holder))
                world.StoryletLedger.SetRoleCooldown(s.Id, holder.Id.Value, now);
        }

        /// <summary>경로 E (12.7): 장부 출처는 값의 부호 쪽 상위 기여자 2개, 기억은 그 원인 사실. 비중은 출처 수로 나눈다.</summary>
        internal static List<CauseCandidate> SourceCauses(World world, List<SourceRef> sources)
        {
            var result = new List<CauseCandidate>();
            if (sources.Count == 0) return result;
            float share = 1f / sources.Count;
            long now = world.Clock.Tick;
            foreach (var r in sources)
            {
                if (r.Type == SourceType.Fact || r.Type == SourceType.FactBasis) // 사실 그 자체 (daysSince·욕구의 까닭·함께 일함)
                {
                    result.Add(new CauseCandidate(new EntryId(r.Key), CauseKind.Condition, share));
                    continue;
                }
                if (r.Type == SourceType.Motive) // 동기를 만든 사실 (17.12: 전에는 버려졌다)
                {
                    if (r.Key != 0) result.Add(new CauseCandidate(new EntryId(r.Key), CauseKind.Motive, share));
                    continue;
                }
                if (r.Type == SourceType.Command) // 직무를 맡긴 성주의 명령
                {
                    result.Add(new CauseCandidate(new EntryId(r.Key), CauseKind.Command, share));
                    continue;
                }
                var owner = world.Characters.Get(new CharacterId(r.OwnerId));
                if (owner == null) continue;
                if (r.Type == SourceType.Memory)
                {
                    var m = owner.Memories.Items.FirstOrDefault(x => x.Id.Value == r.Key);
                    if (m != null) result.Add(new CauseCandidate(m.CauseEntry, CauseKind.Condition, share));
                    continue;
                }
                if (r.Type != SourceType.Ledger) continue;
                TrackedValue tracked;
                if (Social.RelationLedgerKey.Is(r.Key))
                {
                    var (to, axis) = Social.RelationLedgerKey.Decode(r.Key);
                    tracked = world.Relations.Get(owner.Id, new CharacterId(to))?.Axis(axis);
                }
                else tracked = owner.Tracked(r.Key);
                if (tracked == null) continue;
                int sign = tracked.Value >= 0f ? 1 : -1;
                foreach (var (entry, s) in tracked.Ledger.TopContributors(2, sign, now))
                    result.Add(new CauseCandidate(entry, CauseKind.Condition, share * s));
            }
            return result;
        }
    }
}
