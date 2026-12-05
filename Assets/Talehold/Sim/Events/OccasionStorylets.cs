using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;
using Talehold.Sim.Lord;

namespace Talehold.Sim.Events
{
    /// <summary>
    /// 자리 사건 엔진 (24.4 자리 사건 엔진의 규칙, 단계 2a). 차려진 자리 하나마다 한 번:
    /// 자리 사건 고르기 → 바탕 효과(replacesBase면 건너뜀) → 자리 사건 발생.
    /// 배역 묶기는 무작위 없이 되짚어 찾고, 고르기만 Events 스트림을 쓴다(후보가 있을 때만).
    /// 스토리텔러는 조절하지 않는다(성주가 연 자리다). 틱을 넘는 상태는 자리 기록과 스토리렛 장부에 있다.
    /// </summary>
    internal sealed class OccasionStorylets
    {
        readonly GameData _data;
        readonly DecisionSystem _decisions;
        /// <summary>onOccasion 스토리렛, 스토리렛 ID 순(서수). 정의에서 다시 만들 수 있다.</summary>
        readonly List<StoryletDef> _storylets = new List<StoryletDef>();

        internal OccasionStorylets(GameData data, DecisionSystem decisions = null)
        {
            _data = data;
            _decisions = decisions ?? new DecisionSystem(data);
            foreach (var s in data.Storylets)
                if (s.Trigger.Type == StoryletTriggers.OnOccasion) _storylets.Add(s);
            _storylets.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        }

        /// <summary>
        /// 차려진 자리 하나를 처리한다. 자리 사건이 하나도 맞지 않으면 바탕 효과만 적용한다(단계 1b와 같다).
        /// 차려짐 사실을 장부에서 찾지 못하면 사건을 고르지 않고(무작위도 뽑지 않고) 바탕 효과만 적용한다(단계 1b의 동작).
        /// </summary>
        internal void Process(World w, OccasionDef def, OccasionRecord r)
        {
            var held = w.Log.Get(r.HeldFact);
            if (held == null) { ApplyBase(w, def, r); return; }
            StoryletDef pick = null;
            StoryletSystem.Binding binding = null;
            if (_storylets.Count > 0)
            {
                var candidates = new List<(StoryletDef def, StoryletSystem.Binding b)>();
                foreach (var s in _storylets)
                {
                    if (!Matches(s, r)) continue;
                    var b = Bind(w, s, r, held);
                    if (b != null) candidates.Add((s, b));
                }
                if (candidates.Count > 0)
                {
                    double total = 0;
                    foreach (var c in candidates) total += c.def.Weight;
                    double roll = w.Rng[RngStream.Events].NextDouble() * total;
                    (pick, binding) = candidates[candidates.Count - 1];
                    foreach (var c in candidates)
                    {
                        roll -= c.def.Weight;
                        if (roll < 0) { (pick, binding) = c; break; }
                    }
                }
            }

            if (pick == null || !pick.ReplacesBase) ApplyBase(w, def, r);
            if (pick != null) StoryletSystem.Fire(w, _data, _decisions, pick, binding, held, r);
        }

        static bool Matches(StoryletDef s, OccasionRecord r) =>
            s.Trigger.Occasion == r.Kind && (s.Trigger.Option == null || s.Trigger.Option == r.Option);

        // ---------- 바탕 효과 (24.4) ----------

        /// <summary>
        /// 바탕 효과: 참석자(CharacterId 순, Active)마다 배역 guest로. 종류의 효과(출처 occasion.{kind})를 먼저,
        /// 갈래의 효과(출처 occasion.{kind}.{option})를 그 뒤에. 원인 = OccasionHeld.
        /// 단계 3 (24.6): 같은 사람에게 같은 갈래를 repeatWindowDays 안에 다시 했으면 갈래의 효과 대신 repeatEffects.
        /// 배역 victim을 쓰는 효과는 인용 사실의 관련 캐릭터에서 참석자를 뺀 사람(CharacterId 순, Active)마다 한 번씩
        /// (배역 guest = 참석자, victim = 그 사람), 출처 occasion.{kind}.{option}.victim. victim이 없으면 건너뛴다.
        /// </summary>
        void ApplyBase(World w, OccasionDef def, OccasionRecord r)
        {
            var kindEffects = Parsed(def.ParsedBaseEffects, def.BaseEffects);
            var option = def.Option(r.Option);
            var optionEffects = option == null ? null : Parsed(option.ParsedBaseEffects, option.BaseEffects);
            var repeatEffects = option == null || option.RepeatWindowDays <= 0 ? null : Parsed(option.ParsedRepeatEffects, option.RepeatEffects);
            bool any = kindEffects.Count > 0 || (optionEffects != null && optionEffects.Count > 0) || (repeatEffects != null && repeatEffects.Count > 0);
            if (!any) return;
            string kindSource = "occasion." + r.Kind;
            string optionSource = option == null ? null : kindSource + "." + option.Id;
            var victims = Victims(w, r);
            foreach (var id in r.Participants)
            {
                var c = w.Characters.Get(id);
                if (c == null || c.Status != CharacterStatus.Active) continue;
                var roles = new Dictionary<string, Character> { ["guest"] = c };
                if (kindEffects.Count > 0) ApplySplit(w, kindEffects, roles, r, kindSource, victims);
                var effects = repeatEffects != null && Repeated(w, def, option, r, id) ? repeatEffects : optionEffects;
                if (effects != null && effects.Count > 0) ApplySplit(w, effects, roles, r, optionSource, victims);
            }
        }

        const string VictimRole = "victim";

        /// <summary>guest만 쓰는 효과는 그대로, victim을 쓰는 효과는 피해자마다 (식 순서는 지킨다: guest 효과를 먼저 모두, 그다음 피해자마다).</summary>
        void ApplySplit(World w, IReadOnlyList<DslEffect> effects, Dictionary<string, Character> roles, OccasionRecord r, string source, List<Character> victims)
        {
            List<DslEffect> guestOnly = null, victimOnes = null;
            foreach (var e in effects)
            {
                if (UsesRole(e, VictimRole)) (victimOnes ??= new List<DslEffect>()).Add(e);
                else (guestOnly ??= new List<DslEffect>()).Add(e);
            }
            if (guestOnly != null) DslEffects.ApplyAll(guestOnly, new EffectScope(w, _data, roles, r.HeldFact, source, r));
            if (victimOnes == null) return;
            foreach (var v in victims)
            {
                var vr = new Dictionary<string, Character>(roles) { [VictimRole] = v };
                DslEffects.ApplyAll(victimOnes, new EffectScope(w, _data, vr, r.HeldFact, source + "." + VictimRole, r));
            }
        }

        /// <summary>
        /// 잘못을 당한 사람 (24.6 victim): 인용 사실의 관련 캐릭터에서 참석자를 뺀 Active 주민, CharacterId 순. 인용이 없거나 사실이 지워졌으면 빈 목록.
        /// </summary>
        static List<Character> Victims(World w, OccasionRecord r)
        {
            var list = new List<Character>();
            var e = r.Cite.IsValid ? w.Log.Get(r.Cite) : null;
            if (e == null) return list;
            foreach (var id in e.Actors)
            {
                bool guest = false;
                foreach (var p in r.Participants) if (p == id) { guest = true; break; }
                if (guest) continue;
                var c = w.Characters.Get(id);
                if (c != null && c.Status == CharacterStatus.Active && !list.Contains(c)) list.Add(c);
            }
            list.Sort((a, b) => a.Id.Value.CompareTo(b.Id.Value));
            return list;
        }

        /// <summary>
        /// 되풀이 (24.6): 다른 자리 기록 가운데 같은 종류·같은 갈래로 차려졌고(Held·Done) 그 사람이 참석자이며,
        /// 차려진 날이 오늘을 넣어 repeatWindowDays 안인 것이 있다. 화면의 예상 줄은 Occasions.WouldRepeat로 같은 판정을 묻는다(r = null).
        /// </summary>
        internal static bool Repeated(World w, OccasionDef def, OccasionOptionDef option, OccasionRecord r, CharacterId who)
        {
            int today = w.Clock.Day;
            foreach (var o in w.Occasions.All)
            {
                if (o == r || o.Kind != def.Id || o.Option != option.Id || o.HeldTick < 0) continue;
                if (o.Status != OccasionStatus.Held && o.Status != OccasionStatus.Done) continue;
                int day = (int)(o.HeldTick / SimClock.MinutesPerDay) + 1;
                if (day <= today - option.RepeatWindowDays) continue;
                foreach (var p in o.Participants) if (p == who) return true;
            }
            return false;
        }

        /// <summary>효과식이 그 배역 이름을 쓰는가 (대상 경로의 첫 마디, 관계·함수의 인자).</summary>
        static bool UsesRole(DslEffect e, string role)
        {
            if (e.Op == DslEffectOp.Call) return ArgsUse(e.Call.Args, role);
            if (e.Target is DslCall call) return ArgsUse(call.Args, role);
            return e.Target is DslPath p && p.Segments.Count > 0 && p.Segments[0] == role;
        }

        static bool ArgsUse(IReadOnlyList<DslExpr> args, string role)
        {
            foreach (var a in args)
                if (a is DslPath p && p.Segments.Count == 1 && p.Segments[0] == role) return true;
            return false;
        }

        /// <summary>검증기가 파싱한 효과. 검증하지 않은 정의면 여기서 파싱해 둔다.</summary>
        static IReadOnlyList<DslEffect> Parsed(List<DslEffect> parsed, List<string> source)
        {
            if (parsed.Count == 0 && source != null)
                foreach (var e in source) parsed.Add(DslParser.ParseEffect(e));
            return parsed;
        }

        // ---------- 판정과 배역 묶기 (24.4) ----------

        /// <summary>날짜·튜토리얼·once·전체 쿨다운 → 배역(되짚기) → 조건. 안 되면 null. 무작위를 쓰지 않는다.</summary>
        StoryletSystem.Binding Bind(World w, StoryletDef s, OccasionRecord r, LogEntry held)
        {
            long now = w.Clock.Tick;
            int day = w.Clock.Day;
            if (s.DayRange != null && (day < s.DayRange[0] || day > s.DayRange[1])) return null;
            if (s.Tutorial && !w.Options.Tutorial) return null;
            var ledger = w.StoryletLedger;
            if (s.Once && ledger.HasFired(s.Id)) return null;
            string cooldownRole = StoryletCooldownScope.PerRoleName(s.CooldownScope);
            if (cooldownRole == null && s.CooldownDays > 0 && ledger.TryGetLastFired(s.Id, out var last) && now - last < s.CooldownDays * SimClock.MinutesPerDay) return null;

            var b = new StoryletSystem.Binding();
            return Assign(w, s, r, held, b, 0, cooldownRole) ? b : null;
        }

        /// <summary>
        /// 배역 i부터 묶는다. 후보를 priority 내림차순 → CharacterId 오름차순으로 늘어놓고, 뒤 배역과 조건까지 맞는 첫 조합을 쓴다.
        /// 한 사람은 한 배역만. 맞으면 b에 배역과 출처가 남는다.
        /// </summary>
        bool Assign(World w, StoryletDef s, OccasionRecord r, LogEntry held, StoryletSystem.Binding b, int i, string cooldownRole)
        {
            if (i == s.Roles.Count)
            {
                var cond = new StoryletContext(w, _data, b.Roles, null, held, r);
                var src = new List<SourceRef>();
                if (!DslEvaluator.AllTrue(s.ParsedConditions, cond, src)) return false;
                b.Sources.AddRange(src);
                return true;
            }

            var role = s.Roles[i];
            long now = w.Clock.Tick;
            var scored = new List<(Character c, double priority, List<SourceRef> sources)>();
            foreach (var c in Pool(w, role, r))
            {
                if (b.Order.Contains(c)) continue;
                if (cooldownRole == role.Name && w.StoryletLedger.TryGetRoleCooldown(s.Id, c.Id.Value, out var cd)
                    && now - cd < s.CooldownDays * SimClock.MinutesPerDay) continue;
                var ctx = new StoryletContext(w, _data, b.Roles, c, held, r);
                var src = new List<SourceRef>();
                if (role.ParsedFilter != null && !DslEvaluator.Test(role.ParsedFilter, ctx, src)) continue;
                double p = role.ParsedPriority == null ? 0 : Math.Max(0, DslEvaluator.Number(role.ParsedPriority, ctx, src));
                scored.Add((c, p, src));
            }
            // 안정 정렬: Pool이 이미 CharacterId 순이므로 priority 내림차순만 맞추면 동률은 ID 순이다.
            scored.Sort((x, y) => y.priority != x.priority ? y.priority.CompareTo(x.priority) : x.c.Id.Value.CompareTo(y.c.Id.Value));

            foreach (var x in scored)
            {
                b.Roles[role.Name] = x.c;
                b.Order.Add(x.c);
                int mark = b.Sources.Count;
                b.Sources.AddRange(x.sources);
                if (Assign(w, s, r, held, b, i + 1, cooldownRole)) return true;
                b.Sources.RemoveRange(mark, b.Sources.Count - mark);
                b.Order.RemoveAt(b.Order.Count - 1);
                b.Roles.Remove(role.Name);
            }
            return false;
        }

        /// <summary>배역 범위 (24.11 from): participants(기본) = 지금 앉은 사람, all = Active 주민 전부. 둘 다 CharacterId 순.</summary>
        static List<Character> Pool(World w, StoryletRoleDef role, OccasionRecord r)
        {
            var pool = new List<Character>();
            if (role.From == StoryletRoleFrom.All)
            {
                foreach (var c in w.Characters.All)
                    if (c.Status == CharacterStatus.Active) pool.Add(c);
            }
            else
            {
                foreach (var id in r.AtTable)
                {
                    var c = w.Characters.Get(id);
                    if (c != null && c.Status == CharacterStatus.Active) pool.Add(c);
                }
            }
            pool.Sort((a, b) => a.Id.Value.CompareTo(b.Id.Value));
            return pool;
        }
    }
}
