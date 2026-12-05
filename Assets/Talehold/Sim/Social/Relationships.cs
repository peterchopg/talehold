using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Social
{
    /// <summary>
    /// 한 방향의 관계 (05 5.1): From이 To를 보는 시각. 세 축은 추적 값이라 사실 ID를 받는 API로만 바뀐다 (12.6).
    /// </summary>
    public sealed class Relation
    {
        readonly float _trustGainMultiplier;

        public CharacterId From { get; }
        public CharacterId To { get; }
        public TrackedValue Affinity { get; }
        public TrackedValue Trust { get; }
        public TrackedValue Respect { get; }
        /// <summary>지금 라벨 ID. 없으면 null.</summary>
        public string Label { get; internal set; }
        /// <summary>마지막 상호작용 시각. 감쇠는 이 뒤 N일부터.</summary>
        public long LastInteractionTick { get; internal set; }
        /// <summary>두 사람의 인연(함께 겪은 일, 05 5.1). 한 번 생기면 런 끝까지 남는다. 두 방향에 같은 값.</summary>
        public bool HasBond { get; internal set; }
        /// <summary>처음 인연이 된 사실. 시작 라벨에서 사연 없이 준 인연이면 0 (05 5.2).</summary>
        public EntryId BondFactId { get; internal set; }

        internal Relation(CharacterId from, CharacterId to, float trustGainMultiplier, LogBalance log, long now)
        {
            From = from;
            To = to;
            _trustGainMultiplier = trustGainMultiplier;
            int size = log.LedgerSizes.TryGetValue("relation", out var n) ? n : 12;
            Affinity = new TrackedValue(-100f, 100f, size, log);
            Trust = new TrackedValue(0f, 100f, size, log);
            Respect = new TrackedValue(0f, 100f, size, log);
            LastInteractionTick = now;
        }

        public float AddAffinity(EntryId cause, float delta, long tick) => Affinity.Change(cause, delta, tick);

        /// <summary>신뢰를 올리는 변화에만 관찰자 종족의 신뢰 증가 배수를 곱한다 (엘프 ×0.7, 03 3.5).</summary>
        public float AddTrust(EntryId cause, float delta, long tick) =>
            Trust.Change(cause, delta > 0f ? delta * _trustGainMultiplier : delta, tick);

        public float AddRespect(EntryId cause, float delta, long tick) => Respect.Change(cause, delta, tick);

        public TrackedValue Axis(string axis)
        {
            switch (axis)
            {
                case RelationAxisIds.Affinity: return Affinity;
                case RelationAxisIds.Trust: return Trust;
                case RelationAxisIds.Respect: return Respect;
                default: throw new ArgumentException($"없는 관계 축 '{axis}'", nameof(axis));
            }
        }

        public override string ToString() => $"{From}→{To} 호감 {Affinity} 신뢰 {Trust} 존경 {Respect} [{Label ?? "-"}]" + (HasBond ? $" 인연 {BondFactId}" : "");
    }

    /// <summary>모든 방향 관계. (From, To) ID 순으로 순회한다 (CLAUDE.md 규칙 4).</summary>
    public sealed class RelationRegistry
    {
        readonly SortedDictionary<long, Relation> _map = new SortedDictionary<long, Relation>();

        static long Key(CharacterId from, CharacterId to) => ((long)from.Value << 32) | (uint)to.Value;

        public IEnumerable<Relation> All => _map.Values;
        public int Count => _map.Count;

        public Relation Get(CharacterId from, CharacterId to) => _map.TryGetValue(Key(from, to), out var r) ? r : null;

        internal Relation Add(Relation r)
        {
            var key = Key(r.From, r.To);
            if (_map.ContainsKey(key)) throw new InvalidOperationException($"관계 {r.From}→{r.To}가 이미 있습니다");
            _map[key] = r;
            return r;
        }
    }

    /// <summary>
    /// 관계 규칙 (05 5.1, 5.2): 첫인상, 시작 템플릿, 라벨 판정(히스테리시스), 하루 감쇠와 라벨 변화 사실.
    /// </summary>
    public sealed class RelationSystem
    {
        readonly GameData _data;
        readonly RelationsBalance _b;
        readonly Dictionary<string, TraitDef> _traits;
        readonly Dictionary<string, RaceDef> _races;
        /// <summary>함께 겪은 일로 치는 사실 이름 (relations.bondFacts). 정의에서 다시 만드는 캐시.</summary>
        readonly HashSet<string> _bondFacts;

        /// <summary>시작 관계 사연 사실의 SubType (5.2). 이 시스템이 직접 남기는 이름이다.</summary>
        public const string BackstoryKind = "Backstory";

        public RelationSystem(GameData data)
        {
            _data = data;
            _b = data.Balance.Relations;
            _traits = data.Traits.ToDictionary(t => t.Id);
            _races = data.Races.ToDictionary(r => r.Id);
            _bondFacts = new HashSet<string>(_b.BondFacts ?? new List<string>(), StringComparer.Ordinal);
        }

        /// <summary>사실 기록을 구독해 인연을 남긴다 (5.1 인연). 동기 생김처럼 사실이 기록되는 그 자리에서 (08 8.4 9단계 설명).</summary>
        public void Register(World world)
        {
            world.Log.Recorded += e => ObserveFact(world, e);
        }

        // ---------- 인연 (5.1) ----------

        /// <summary>
        /// 사실이 bondFacts에 있으면 행위자 안의 모든 쌍(CharacterId 순)에 인연을 남긴다. 실패한 상호작용은 인연이 아니다.
        /// 이미 인연이 있는 쌍은 그대로(첫 일이 남는다). 새 인연이 하나라도 생기면 그 사실을 영구로 승격한다(12.5).
        /// </summary>
        public void ObserveFact(World world, LogEntry e)
        {
            if (_bondFacts.Count == 0 || e.Actors.Count < 2 || !_bondFacts.Contains(e.SubType)) return;
            if (InteractionSystem.Failed(e)) return;
            var ids = new List<CharacterId>(e.Actors.Count);
            foreach (var a in e.Actors)
                if (!ids.Contains(a)) ids.Add(a);
            ids.Sort((x, y) => x.Value.CompareTo(y.Value));

            bool any = false;
            for (int i = 0; i < ids.Count; i++)
                for (int j = i + 1; j < ids.Count; j++)
                    any |= SetBond(world, ids[i], ids[j], e.Id);
            if (any) world.Log.PromoteToPermanent(e.Id);
        }

        /// <summary>두 방향 관계에 인연을 둔다. 이미 있는 방향은 그대로. 새로 둔 방향이 있으면 참.</summary>
        static bool SetBond(World world, CharacterId a, CharacterId b, EntryId fact)
        {
            bool set = false;
            foreach (var r in new[] { world.Relations.Get(a, b), world.Relations.Get(b, a) })
            {
                if (r == null || r.HasBond) continue;
                r.HasBond = true;
                r.BondFactId = fact;
                set = true;
            }
            return set;
        }

        // ---------- 첫인상 (5.2) ----------

        /// <summary>관찰자의 대상 종족 태도 = 종족 기본 태도 × 관찰자 특성의 배수 곱. 같은 종족이면 0.</summary>
        public float RaceAttitude(Character observer, Character target)
        {
            if (observer.RaceId == target.RaceId) return 0f;
            if (!_races.TryGetValue(observer.RaceId, out var race) || !race.Attitudes.TryGetValue(target.RaceId, out var baseAttitude)) return 0f;
            float m = 1f;
            foreach (var t in observer.Traits)
                if (_traits.TryGetValue(t, out var td)) m *= td.RaceAttitudeMultiplier;
            return baseAttitude * m;
        }

        public float TraitCompat(Character observer, Character target)
        {
            float sum = 0f;
            foreach (var t in observer.Traits)
                if (_traits.TryGetValue(t, out var td))
                    foreach (var other in target.Traits)
                        if (td.Compat.TryGetValue(other, out var v)) sum += v;
            return sum;
        }

        /// <summary>모든 방향 쌍(관찰자 ID → 대상 ID 순)의 첫인상. 초기값이라 장부에 적지 않는다.</summary>
        public void CreateFirstImpressions(World world)
        {
            var fi = _b.FirstImpression;
            var rng = world.Rng[RngStream.Social];
            var people = world.Characters.All.Where(c => c.Status == CharacterStatus.Active || c.Status == CharacterStatus.Away).ToList();
            foreach (var o in people)
                foreach (var t in people)
                {
                    if (o.Id == t.Id) continue;
                    float trustMul = _races.TryGetValue(o.RaceId, out var race) ? race.TrustGainMultiplier : 1f;
                    var r = world.Relations.Add(new Relation(o.Id, t.Id, trustMul, _data.Balance.Log, world.Clock.Tick));
                    float affinity = RaceAttitude(o, t) + TraitCompat(o, t)
                                     + (t.Stats[StatId.Cha] - fi.CharismaBase) * fi.CharismaPerPoint
                                     + rng.Range(-fi.Noise, fi.Noise + 1);
                    int bestSkill = t.Skills.Count == 0 ? 0 : t.Skills.Max(s => s.Level);
                    r.Affinity.SetInitial(affinity);
                    r.Trust.SetInitial(fi.Trust);
                    r.Respect.SetInitial(fi.RespectBase + bestSkill * fi.RespectPerSkillLevel);
                }
        }

        /// <summary>
        /// 시작 관계 템플릿 (03 3.4): 겹치지 않는 쌍과 템플릿을 Generation 스트림으로 고르고,
        /// 쌍마다 사연 사실(Backstory)을 만들어 그 사실 ID로 변화를 적는다.
        /// </summary>
        public void ApplyStartingTemplates(World world)
        {
            if (_b.StartingTemplatePairs <= 0 || _b.Templates.Count == 0) return;
            var rng = world.Rng[RngStream.Generation];
            var ids = world.Characters.All.Select(c => c.Id).ToList();
            var used = new HashSet<CharacterId>();
            long now = world.Clock.Tick;

            for (int n = 0; n < _b.StartingTemplatePairs; n++)
            {
                var pairs = new List<(CharacterId a, CharacterId b)>();
                for (int i = 0; i < ids.Count; i++)
                    for (int j = i + 1; j < ids.Count; j++)
                        if (!used.Contains(ids[i]) && !used.Contains(ids[j])) pairs.Add((ids[i], ids[j]));
                if (pairs.Count == 0) break;

                var (a, b) = pairs[rng.NextInt(pairs.Count)];
                var template = _b.Templates[rng.NextInt(_b.Templates.Count)];
                used.Add(a);
                used.Add(b);

                var fact = world.Log.Record(now, LogType.StateChange, BackstoryKind, 3, new[] { a, b },
                    textKey: "log.backstory." + template.Id, textArgs: new[] { world.Characters.Get(a).Name, world.Characters.Get(b).Name });
                Apply(world.Relations.Get(a, b), template.AToB, fact.Id, now);
                Apply(world.Relations.Get(b, a), template.BToA, fact.Id, now);
            }
        }

        static void Apply(Relation r, RelationDeltaDef d, EntryId cause, long tick)
        {
            if (r == null || d == null) return;
            if (d.Affinity != 0f) r.AddAffinity(cause, d.Affinity, tick);
            if (d.Trust != 0f) r.AddTrust(cause, d.Trust, tick);
            if (d.Respect != 0f) r.AddRespect(cause, d.Respect, tick);
        }

        /// <summary>
        /// 런 생성 때의 라벨. 시작 상태는 변화가 아니라 사실 없이 둔다.
        /// 인연이 필요한 라벨의 문턱을 시작부터 넘은 쌍은 시작 라벨을 깎지 않고 인연을 준다(5.2):
        /// 그 쌍의 사연 사실(Backstory)이 있으면 그것, 없으면 사실 ID 없는 인연. 지금 템플릿으로는 생기지 않는다.
        /// </summary>
        public void InitializeLabels(World world)
        {
            foreach (var r in world.Relations.All)
            {
                var label = Evaluate(r, world, ignoreBond: true);
                if (label != null && label.RequiresBond && !r.HasBond)
                    SetBond(world, r.From, r.To, StartBondFact(world, r.From, r.To));
                r.Label = label?.Id;
            }
        }

        static EntryId StartBondFact(World world, CharacterId a, CharacterId b)
        {
            foreach (var e in world.Log.Permanent)
                if (e.SubType == BackstoryKind && e.Actors.Contains(a) && e.Actors.Contains(b)) return e.Id;
            return default;
        }

        // ---------- 라벨 (5.1) ----------

        /// <summary>위에서부터, 지금 라벨이면 범위를 나오는 여유만큼 넓혀서, 아니면 그대로 맞는지 본다.</summary>
        /// <param name="world">원수 라벨의 핵심 기억 조건을 보려면 필요하다. 없으면 그 라벨은 거짓.</param>
        /// <param name="ignoreBond">인연 조건을 보지 않는다 (시작 라벨, 5.2).</param>
        public RelationLabelDef Evaluate(Relation r, World world = null, bool ignoreBond = false)
        {
            foreach (var l in _b.Labels)
            {
                float margin = l.Id == r.Label ? _b.ExitMargin : 0f;
                if (l.RequiresCoreMemory && !(world?.Characters.Get(r.From)?.Memories.HasCoreAbout(r.To) ?? false)) continue; // 상대 관련 핵심 기억 (03 3.12)
                if (l.RequiresBond && !r.HasBond && !ignoreBond) continue; // 두 사람의 인연 (5.1)
                if (In(r.Affinity.Value, l.Affinity, margin) && In(r.Trust.Value, l.Trust, margin) && In(r.Respect.Value, l.Respect, margin))
                    return l;
            }
            return null;
        }

        static bool In(float v, float?[] range, float margin)
        {
            if (range == null) return true;
            if (range[0].HasValue && v < range[0].Value - margin) return false;
            if (range[1].HasValue && v > range[1].Value + margin) return false;
            return true;
        }

        /// <summary>라벨을 다시 계산하고, 바뀌었으면 사실을 남긴다 (경로 D). 상호작용 끝과 00:00에 부른다.</summary>
        public LogEntry RefreshLabel(World world, Relation r)
        {
            var next = Evaluate(r, world);
            string nextId = next?.Id;
            if (nextId == r.Label) return null;

            var prev = r.Label == null ? null : _b.Labels.Find(l => l.Id == r.Label);
            r.Label = nextId;
            var basis = next ?? prev;
            bool lost = next == null;
            long now = world.Clock.Tick;

            var causes = new List<CauseCandidate>();
            var axes = new List<(string axis, float?[] range)>();
            if (basis.Affinity != null) axes.Add((RelationAxisIds.Affinity, basis.Affinity));
            if (basis.Trust != null) axes.Add((RelationAxisIds.Trust, basis.Trust));
            if (basis.Respect != null) axes.Add((RelationAxisIds.Respect, basis.Respect));
            foreach (var (axis, range) in axes)
            {
                int sign = Direction(range, r.Affinity.Value);
                if (lost) sign = -sign; // 라벨을 잃었으면 반대쪽 기여자가 원인
                foreach (var (entry, share) in r.Axis(axis).Ledger.TopContributors(3, sign, now))
                    causes.Add(new CauseCandidate(entry, CauseKind.Condition, share / axes.Count));
            }
            // 인연이 필요한 라벨이 되면 그 인연(함께 겪은 일)이 계기다 (5.1 인연, 12 경로 D)
            if (next != null && next.RequiresBond && r.BondFactId.IsValid)
                causes.Add(new CauseCandidate(r.BondFactId, CauseKind.Trigger, 1f));

            var from = world.Characters.Get(r.From);
            var to = world.Characters.Get(r.To);
            return world.Log.Record(now, LogType.Threshold, "LabelChanged", basis.Importance, new[] { r.From, r.To }, causes,
                textKey: "log.relation." + (nextId ?? "none"), textArgs: new[] { from?.Name, to?.Name, prev?.Id ?? "", nextId ?? "" });
        }

        /// <summary>최소만 있는 축은 +, 최대만 있는 축은 −, 범위 축은 호감이 0보다 크면 + (5.1 라벨 데이터).</summary>
        static int Direction(float?[] range, float affinity)
        {
            if (range[0].HasValue && !range[1].HasValue) return 1;
            if (!range[0].HasValue && range[1].HasValue) return -1;
            return affinity > 0f ? 1 : -1;
        }

        // ---------- 하루 (00:00) ----------

        /// <summary>자연 감쇠(원인 없는 변화) 뒤 라벨을 다시 계산한다.</summary>
        public void DailyUpdate(World world)
        {
            long now = world.Clock.Tick;
            long quiet = (long)(_b.DecayStartDays * SimClock.MinutesPerDay);
            foreach (var r in world.Relations.All)
            {
                float a = r.Affinity.Value;
                if (now - r.LastInteractionTick >= quiet && Math.Abs(a) < _b.DecayExemptAbsAffinity && a != 0f)
                    r.Affinity.ChangeWithoutCause(-Math.Sign(a) * Math.Min(_b.DecayPerDay, Math.Abs(a)), SourceType.None);
                RefreshLabel(world, r);
            }
        }
    }
}
