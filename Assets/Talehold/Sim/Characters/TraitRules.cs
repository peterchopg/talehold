using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Events;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;

namespace Talehold.Sim.Characters
{
    /// <summary>
    /// 특성 변화 규칙 (03 3.10 구현 규칙): 매일 00:00 주민을 ID 순으로, 규칙을 파일 순으로 검사한다.
    /// 조건과 증거는 데이터(traitRules.json)이고, 특성 ID로 분기하지 않는다.
    /// </summary>
    public sealed class TraitRuleSystem
    {
        readonly GameData _data;

        public TraitRuleSystem(GameData data) => _data = data;

        public void Run(World world)
        {
            foreach (var c in world.Characters.All.Where(c => c.Status == CharacterStatus.Active).OrderBy(c => c.Id.Value).ToList())
            {
                bool applied = false;
                foreach (var rule in _data.TraitRules)
                {
                    bool streakOk = UpdateStreak(world, c, rule);
                    if (applied || !streakOk) continue;
                    if (rule.Add != null && c.HasTrait(rule.Add)) continue;
                    if (rule.Requires.Any(t => !c.HasTrait(t))) continue;
                    if (rule.ParsedCondition != null && !DslEvaluator.Test(rule.ParsedCondition, Context(world, c))) continue;
                    var evidence = FindEvidence(world, c, rule);
                    if (evidence == null) continue;
                    Apply(world, c, rule, evidence);
                    applied = true; // 하루에 규칙 하나
                }
            }
        }

        StoryletContext Context(World world, Character c) =>
            new StoryletContext(world, _data, new Dictionary<string, Character>(), c);

        /// <summary>연속 일수를 갱신하고, 조건(없으면 참)이 충족됐는지 돌려준다.</summary>
        bool UpdateStreak(World world, Character c, TraitRuleDef rule)
        {
            if (rule.Streak?.Parsed == null) return true;
            if (DslEvaluator.Test(rule.Streak.Parsed, Context(world, c)))
            {
                c.TraitStreaks.TryGetValue(rule.Id, out int days);
                c.TraitStreaks[rule.Id] = days + 1;
                return days + 1 >= rule.Streak.Days;
            }
            c.TraitStreaks.Remove(rule.Id);
            return false;
        }

        /// <summary>증거 목록 중 처음 충족되는 것의 원인 사실들. 없으면 null.</summary>
        List<EntryId> FindEvidence(World world, Character c, TraitRuleDef rule)
        {
            foreach (var e in rule.Evidence)
            {
                c.TraitEvidenceUsed.TryGetValue(rule.Id, out var used);
                var found = e.Memories != null ? MemoryEvidence(world, c, e, used) : LedgerEvidence(world, c, e, used);
                if (found != null) return found;
            }
            return null;
        }

        static List<EntryId> MemoryEvidence(World world, Character c, TraitEvidenceDef e, SortedSet<int> used)
        {
            LogFlags flag = LogFlags.None;
            if (e.CauseFlag != null) Enum.TryParse(e.CauseFlag, out flag);
            int today = world.Clock.Day;
            var matches = c.Memories.Items.Where(m =>
            {
                if (!e.Memories.Contains(m.Type)) return false;
                if (used != null && used.Contains(m.CauseEntry.Value)) return false; // 이 규칙에 이미 쓴 증거
                if (e.WithinDays.HasValue && m.Day < today - e.WithinDays.Value) return false;
                if (e.SubjectAge != null)
                {
                    var subject = m.Subject.HasValue ? world.Characters.Get(m.Subject.Value) : null;
                    if (subject == null || subject.AgeId != e.SubjectAge) return false;
                }
                if (flag != LogFlags.None)
                {
                    var fact = world.Log.Get(m.CauseEntry);
                    if (fact == null || (fact.Flags & flag) == 0) return false;
                }
                return true;
            }).OrderByDescending(m => m.Id.Value).Take(e.Min).ToList();
            if (matches.Count < e.Min) return null;
            return matches.OrderBy(m => m.Id.Value).Select(m => m.CauseEntry).Distinct().ToList();
        }

        static List<EntryId> LedgerEvidence(World world, Character c, TraitEvidenceDef e, SortedSet<int> used)
        {
            int kind = e.Ledger == "stress" ? LedgerKind.Stress : LedgerKind.Loyalty;
            var track = c.Tracked(kind);
            if (track == null) return null;
            LogType type = LogType.Command;
            bool anyType = e.CauseType == null || !Enum.TryParse(e.CauseType, out type);
            var items = track.Ledger.Items.Where(x => Math.Sign(x.Delta) == e.Sign && (used == null || !used.Contains(x.Entry.Value)))
                .Where(x => anyType || world.Log.Get(x.Entry)?.Type == type)
                .GroupBy(x => x.Entry.Value)
                .Select(g => (entry: g.First().Entry, size: g.Sum(x => Math.Abs(x.Delta))))
                .OrderByDescending(x => x.size).ThenByDescending(x => x.entry.Value)
                .Take(e.Min).ToList();
            if (items.Count < e.Min) return null;
            return items.Select(x => x.entry).ToList();
        }

        void Apply(World world, Character c, TraitRuleDef rule, List<EntryId> evidence)
        {
            int at = -1;
            foreach (var t in rule.Remove)
            {
                int i = c.Traits.IndexOf(t);
                if (i < 0) continue;
                if (at < 0) at = i;
                c.Traits.RemoveAt(i);
            }
            if (rule.Add != null)
            {
                if (rule.Remove.Count == 1 && at >= 0) c.Traits.Insert(at, rule.Add); // 같은 자리 (핵심 특성이면 핵심 그대로)
                else c.Traits.Add(rule.Add);
            }
            c.TraitStreaks.Remove(rule.Id);
            if (!c.TraitEvidenceUsed.TryGetValue(rule.Id, out var usedSet)) c.TraitEvidenceUsed[rule.Id] = usedSet = new SortedSet<int>();
            foreach (var id in evidence) usedSet.Add(id.Value); // 같은 증거로 같은 규칙이 다시 적용되지 않는다 (03 3.10)
            float share = 1f / evidence.Count;
            world.Log.Record(world.Clock.Tick, LogType.Threshold, "TraitChanged", rule.Importance, new[] { c.Id },
                evidence.Select(id => new CauseCandidate(id, CauseKind.Condition, share)), textKey: rule.LogKey, textArgs: c.Name);
        }
    }
}
