using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;

namespace Talehold.Sim.Events
{
    /// <summary>
    /// 스토리렛 조건·filter·priority의 세계 (05 5.7 스토리렛 엔진 구현 규칙). 값과 함께 출처(SourceRef)를 돌려준다.
    /// </summary>
    public sealed class StoryletContext : IDslContext
    {
        readonly World _world;
        readonly GameData _data;
        readonly IReadOnlyDictionary<string, Character> _roles;
        readonly Character _self;
        readonly LogEntry _fact;
        readonly Lord.OccasionRecord _occasion;

        /// <param name="occasion">자리 사건(24.4)이면 그 자리. occasion.* 경로가 읽는다.</param>
        public StoryletContext(World world, GameData data, IReadOnlyDictionary<string, Character> roles, Character self = null, LogEntry fact = null,
            Lord.OccasionRecord occasion = null)
        {
            _occasion = occasion;
            _world = world;
            _data = data;
            _roles = roles;
            _self = self;
            _fact = fact;
        }

        Character Who(string name)
        {
            if (name == "self" && _self != null) return _self;
            if (_roles.TryGetValue(name, out var c)) return c;
            throw new NotSupportedException($"배역 '{name}'가 아직 묶이지 않았습니다");
        }

        public DslValue Resolve(IReadOnlyList<string> path, List<SourceRef> sources)
        {
            switch (path[0])
            {
                case "day": return DslValue.Of(_world.Clock.Day);
                case "hour": return DslValue.Of(_world.Clock.MinuteOfDay / SimClock.MinutesPerHour); // 지금 시 (05 5.7, 2026-11-30)
                case "hoursToWave": // 다음 웨이브까지 시간, 없으면 9999 (05 5.7, 2026-11-30)
                    return DslValue.Of(_world.Run.NextWaveTick.HasValue && _world.Run.NextWaveTick.Value >= _world.Clock.Tick
                        ? (_world.Run.NextWaveTick.Value - _world.Clock.Tick) / (double)SimClock.MinutesPerHour : 9999);
                case "phase": return DslValue.Of(_world.Run.Phase.ToString());
                case "fortress":
                    var m = _world.Metrics;
                    switch (path[1])
                    {
                        case "cohesion": return DslValue.Of(m.Cohesion);
                        case "mood": return DslValue.Of(m.Mood);
                        case "support": return DslValue.Of(m.Support);
                        default: return DslValue.Of(m.RaceTension);
                    }
                case "fact":
                    var first = _fact != null && _fact.Actors.Count > 0 ? _fact.Actors[0].Value : 0;
                    return DslValue.OfEntity(first);
                case "occasion": // 지금 자리의 값 (24.11). 검증기가 onOccasion 밖에서는 막는다
                {
                    var r = _occasion ?? throw new NotSupportedException("occasion.*은 자리 사건에서만 씁니다 (24.4)");
                    switch (path[1])
                    {
                        case "kind": return DslValue.Of(r.Kind);
                        case "option": return DslValue.Of(r.Option ?? "");
                        case "size": return DslValue.Of(r.AtTable.Count);
                        case "drink": return DslValue.Of(r.DrinkPaid > 0);
                        case "silver": return DslValue.Of(r.RewardPaid); // 한 사람에게 실제로 준 상 (24.6, 단계 3)
                        default: throw new NotSupportedException($"스토리렛 경로 'occasion.{path[1]}'가 없습니다");
                    }
                }
            }

            var c = Who(path[0]);
            if (path.Count == 1) return DslValue.OfEntity(c.Id.Value);
            switch (path[1])
            {
                case "stress":
                    sources?.Add(new SourceRef(SourceType.Ledger, c.Id.Value, LedgerKind.Stress));
                    return DslValue.Of(c.Stress);
                case "loyalty":
                    sources?.Add(new SourceRef(SourceType.Ledger, c.Id.Value, LedgerKind.Loyalty));
                    return DslValue.Of(c.Loyalty);
                case "mood": return DslValue.Of(c.Mood);
                case "fatigue": return DslValue.Of(c.Fatigue);
                case "wallet": return DslValue.Of(c.Wallet.Balance); // 지갑 (17.11)
                case "arrears": // 밀린 급여 액수 (13.8, 17.11)
                {
                    int owed = 0;
                    var list = _world.Economy?.Arrears;
                    if (list != null) foreach (var w in list) if (w.Who == c.Id) owed += w.Amount;
                    return DslValue.Of(owed);
                }
                case "grievance": return DslValue.Of(AI.Grievance.Total(AI.Grievance.Items(_world, c, _data)));
                case "injured": return DslValue.Of(c.Injury != InjuryLevel.None);
                case "race": return DslValue.Of(c.RaceId);
                case "job": // 원인 = 그 직무를 맡긴 명령 (12.7 경로 E, 17.12)
                    if (c.JobChangeFact.IsValid) sources?.Add(new SourceRef(SourceType.Command, c.Id.Value, c.JobChangeFact.Value));
                    return DslValue.Of(c.JobId ?? JobKinds.None);
                case "age": return DslValue.Of(c.AgeId);
                case "need": // 원인 = 모자란 까닭이 된 그 사람의 최근 사실 (balance.storylets.needCauses, 17.12)
                    if (sources != null && _data.Balance.Storylets.NeedCauses.TryGetValue(path[2], out var why))
                    {
                        var cause = Recent(e => why.Contains(e.SubType) && e.Actors.Contains(c.Id));
                        if (cause != null) sources.Add(new SourceRef(SourceType.Fact, c.Id.Value, cause.Id.Value));
                    }
                    return DslValue.Of(c.Need(path[2]));
                case "stat": return DslValue.Of(c.Stats[StatBlock.Parse(path[2])]);
                case "fame":
                    sources?.Add(new SourceRef(SourceType.Ledger, c.Id.Value, LedgerKind.Fame));
                    return DslValue.Of(c.Fame);
                case "field": return DslValue.Of(Heroes.RepresentativeField(_data, c)?.Id ?? "none");
                case "capable": return DslValue.Of(Heroes.IsCapable(_data, c));
                case "hero": return DslValue.Of(c.IsHero);
                case "recognition": // 인정 욕구 = 가진 특성의 recognition 합, 특성 순서대로 (24.11)
                {
                    double sum = 0;
                    foreach (var id in c.Traits) sum += _data.Traits.Find(x => x.Id == id)?.Recognition ?? 0f;
                    return DslValue.Of(sum);
                }
                case "momentDays": return DslValue.Of(Heroes.MomentDays(_world, _data, c));
                case "skill":
                    var skill = c.Skill(path[2] == DslVocabulary.JobSkill ? _data.Job(c.JobId ?? JobKinds.None)?.Skill : path[2]);
                    if (path.Count == 4)
                        return DslValue.Of(skill == null ? "none" : skill.Interest == InterestLevel.Passion ? "passion" : skill.Interest == InterestLevel.Interest ? "interest" : "none");
                    return DslValue.Of(skill?.Level ?? 0);
                default: throw new NotSupportedException($"스토리렛 경로 '{string.Join(".", path)}'가 없습니다");
            }
        }

        /// <summary>조건이 원인으로 가리킬 최근 사실: 기간(causeLookbackDays) 안에서 뒤에서부터 찾는다.</summary>
        LogEntry Recent(Func<LogEntry, bool> match)
        {
            long from = _world.Clock.Tick - (long)(_data.Balance.Storylets.CauseLookbackDays * SimClock.MinutesPerDay);
            LogEntry best = null;
            foreach (var list in new[] { _world.Log.Permanent, _world.Log.Volatile })
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var e = list[i];
                    if (e.Tick < from) break;
                    if (match(e) && (best == null || e.Id.Value > best.Id.Value)) { best = e; break; }
                }
            return best;
        }

        /// <summary>
        /// attended·othersAttended가 세는 자리 (24.11): 상태 Held·Done, 그 종류(·갈래), 차려진 날이 최근 days일 안(오늘 − days &lt; 그 날 ≤ 오늘).
        /// 지금 처리 중인 자리도 이미 차려졌으므로 든다.
        /// </summary>
        bool Counted(Lord.OccasionRecord r, string kind, double days, string option)
        {
            if (r.Status != Lord.OccasionStatus.Held && r.Status != Lord.OccasionStatus.Done) return false;
            if (r.Kind != kind || (option != null && r.Option != option) || r.HeldTick < 0) return false;
            int heldDay = (int)(r.HeldTick / SimClock.MinutesPerDay) + 1; // SimClock.Day와 같은 셈
            int today = _world.Clock.Day;
            return heldDay <= today && heldDay > today - days;
        }

        static bool Contains(IReadOnlyList<CharacterId> list, CharacterId id)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == id) return true;
            return false;
        }

        Character Entity(DslValue v) => _world.Characters.Get(new CharacterId(v.Entity))
                                         ?? throw new DslEvaluationException("개체가 없습니다", 0);

        public DslValue Call(string name, IReadOnlyList<DslValue> args, string member, List<SourceRef> sources)
        {
            switch (name)
            {
                case "relation":
                {
                    var a = Entity(args[0]);
                    var b = Entity(args[1]);
                    var r = _world.Relations.Get(a.Id, b.Id);
                    if (r == null) return DslValue.Of(0);
                    int axis = Array.IndexOf(Social.RelationLedgerKey.Axes, member);
                    sources?.Add(new SourceRef(SourceType.Ledger, a.Id.Value, Social.RelationLedgerKey.Of(b.Id.Value, axis)));
                    return DslValue.Of(r.Axis(member).Value);
                }
                case "label":
                    return DslValue.Of(_world.Relations.Get(Entity(args[0]).Id, Entity(args[1]).Id)?.Label ?? "");
                case "hoursWorkedNear": // 원인 = 둘이 함께 일한 가장 최근 사실 (17.12)
                {
                    var a = Entity(args[0]).Id;
                    var b = Entity(args[1]).Id;
                    if (sources != null)
                    {
                        var together = Recent(e => e.SubType == Social.PassiveInteractionSystem.WorkedTogetherTrust && e.Actors.Contains(a) && e.Actors.Contains(b));
                        if (together != null) sources.Add(new SourceRef(SourceType.FactBasis, a.Value, together.Id.Value));
                    }
                    return DslValue.Of(_world.Interactions.HoursWorkedNear(a, b));
                }
                case "has":
                    return DslValue.Of(Entity(args[0]).HasTrait(args[1].Text));
                case "motive": // 동기 강도 (04 4.15): 종류(·대상)가 맞는 가장 강한 것, 없으면 0. 출처 = 동기를 만든 사실
                {
                    var c = Entity(args[0]);
                    CharacterId? subject = args.Count > 2 ? Entity(args[2]).Id : (CharacterId?)null;
                    foreach (var m in c.Motives.Items) // 강도 내림차순
                        if (m.Type == args[1].Text && (!subject.HasValue || m.Subject == subject))
                        {
                            sources?.Add(new SourceRef(SourceType.Motive, c.Id.Value, m.CauseEntry.Value));
                            return DslValue.Of(m.Intensity);
                        }
                    return DslValue.Of(0);
                }
                case "memory":
                {
                    var c = Entity(args[0]);
                    CharacterId? subject = args.Count > 2 ? Entity(args[2]).Id : (CharacterId?)null;
                    foreach (var m in c.Memories.Items)
                        if (m.Type == args[1].Text && (!subject.HasValue || m.Subject == subject))
                        {
                            sources?.Add(new SourceRef(SourceType.Memory, c.Id.Value, m.Id.Value));
                            return DslValue.Of(true);
                        }
                    return DslValue.Of(false);
                }
                case "resource":
                {
                    var eco = _world.Economy;
                    if (eco == null) return DslValue.Of(0);
                    switch (args[0].Text)
                    {
                        case "food": return DslValue.Of(eco.Stockpile.Food);
                        case "material": return DslValue.Of(eco.Stockpile.Material);
                        default: return DslValue.Of(eco.Treasury.Balance);
                    }
                }
                case "daysSince":
                {
                    LogEntry last = null;
                    foreach (var list in new[] { _world.Log.Permanent, _world.Log.Volatile })
                        foreach (var e in list)
                            if (e.SubType == args[0].Text && (last == null || e.Id.Value > last.Id.Value)) last = e;
                    if (last != null) sources?.Add(new SourceRef(SourceType.Fact, 0, last.Id.Value)); // 최근임을 요구하는 비교만 남긴다 (DslEvaluator.Compare, 12.7 경로 E)
                    return DslValue.Of(last == null ? 9999 : (_world.Clock.Tick - last.Tick) / (double)SimClock.MinutesPerDay);
                }
                case "daysSinceBetween": // a·b가 둘 다 관련된 가장 최근 그 종류 사실 뒤의 날 수, 없으면 9999 (24.11)
                {
                    var a = Entity(args[0]).Id;
                    var b = Entity(args[1]).Id;
                    LogEntry last = null;
                    foreach (var list in new[] { _world.Log.Permanent, _world.Log.Volatile })
                        foreach (var e in list)
                            if (e.SubType == args[2].Text && e.Actors.Contains(a) && e.Actors.Contains(b) && (last == null || e.Id.Value > last.Id.Value)) last = e;
                    if (last != null) sources?.Add(new SourceRef(SourceType.Fact, a.Value, last.Id.Value)); // daysSince와 같은 규칙
                    return DslValue.Of(last == null ? 9999 : (_world.Clock.Tick - last.Tick) / (double)SimClock.MinutesPerDay);
                }
                case "attended": // a가 최근 n일 앉은 그 종류의 자리 수 (24.11)
                {
                    var a = Entity(args[0]).Id;
                    string option = args.Count > 3 ? args[3].Text : null;
                    int count = 0;
                    var latest = default(EntryId);
                    foreach (var r in _world.Occasions.All)
                    {
                        if (!Counted(r, args[1].Text, args[2].Number, option) || !Contains(r.Participants, a)) continue;
                        count++;
                        latest = r.HeldFact;
                    }
                    if (count > 0) sources?.Add(new SourceRef(SourceType.FactBasis, a.Value, latest.Value)); // 큼을 요구할 때만 남는다
                    return DslValue.Of(count);
                }
                case "othersAttended": // 같은 범위의 자리마다 a를 뺀 앉은 사람 수의 합 (24.11)
                {
                    var a = Entity(args[0]).Id;
                    int sum = 0;
                    var latest = default(EntryId);
                    bool any = false;
                    foreach (var r in _world.Occasions.All)
                    {
                        if (!Counted(r, args[1].Text, args[2].Number, null)) continue;
                        int others = r.Participants.Count - (Contains(r.Participants, a) ? 1 : 0);
                        if (others <= 0) continue;
                        sum += others;
                        latest = r.HeldFact;
                        any = true;
                    }
                    if (any) sources?.Add(new SourceRef(SourceType.FactBasis, a.Value, latest.Value));
                    return DslValue.Of(sum);
                }
                default: throw new NotSupportedException($"스토리렛 함수 '{name}'가 없습니다");
            }
        }
    }
}
