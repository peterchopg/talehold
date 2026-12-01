using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Fortress
{
    /// <summary>
    /// 시설 열림 (23.5): 잠긴(start: locked) 시설의 unlock 조건을 런 시작과 매일 06:00에 시설 ID 순으로 판정한다.
    /// 조건 하나라도 맞으면 열리고(닫히지 않는다) FacilityUnlocked 사실을 남긴다. 원인은 조건을 채운 근거다.
    /// 조건 종류만 코드가 알고, 무엇을 볼지는 데이터가 정한다(시설·기술·사실 ID로 분기하지 않는다).
    /// </summary>
    public sealed class FacilityUnlockSystem
    {
        public const string UnlockedKind = "FacilityUnlocked";

        readonly GameData _data;
        /// <summary>조건이 보는 사실 종류 → 그 종류를 세는 조건들의 사실 목록.</summary>
        readonly Dictionary<string, List<List<EntryId>>> _byKind = new Dictionary<string, List<List<EntryId>>>(StringComparer.Ordinal);
        /// <summary>(시설, 조건 번호) → 그 조건이 센 사실 (순서대로).</summary>
        readonly Dictionary<(string, int), List<EntryId>> _facts = new Dictionary<(string, int), List<EntryId>>();
        /// <summary>(시설, 조건 번호) → 지표가 기준 이상이었던 연속 일수.</summary>
        readonly Dictionary<(string, int), int> _streaks = new Dictionary<(string, int), int>();
        /// <summary>지표 연속 일수를 마지막으로 센 날 (런 시작 판정과 그날 06:00이 겹쳐도 하루로 센다).</summary>
        int _streakDay = -1;

        public FacilityUnlockSystem(GameData data) => _data = data;

        public void Register(World world)
        {
            if (world.Map == null) return;
            foreach (var e in world.Map.Facilities.All)
                for (int i = 0; i < e.Def.Unlock.Count; i++)
                {
                    var u = e.Def.Unlock[i];
                    if (u.Type != UnlockTypes.Fact) continue;
                    var list = new List<EntryId>();
                    _facts[(e.Def.Id, i)] = list;
                    foreach (var k in u.FactKinds.Distinct())
                    {
                        if (!_byKind.TryGetValue(k, out var lists)) _byKind[k] = lists = new List<List<EntryId>>();
                        lists.Add(list);
                    }
                }
            if (_byKind.Count > 0)
                world.Log.Recorded += entry =>
                {
                    if (entry.SubType != null && _byKind.TryGetValue(entry.SubType, out var lists))
                        foreach (var list in lists) list.Add(entry.Id);
                };
            world.Daily.At(_data.Balance.Facilities.UnlockHour, 0, "facility-unlock", Run);
        }

        /// <summary>판정 한 번 (06:00, 런 시작). 지표 연속 일수를 먼저 갱신한다.</summary>
        public void Run(World world)
        {
            var facilities = world.Map?.Facilities;
            if (facilities == null) return;
            var people = world.Characters.All.Where(c => c.Status == CharacterStatus.Active || c.Status == CharacterStatus.Away)
                .OrderBy(c => c.Id.Value).ToList();
            bool changed = false;
            bool countDay = world.Clock.Day != _streakDay;
            _streakDay = world.Clock.Day;
            foreach (var e in facilities.All.OrderBy(e => e.Def.Id, StringComparer.Ordinal))
            {
                if (e.Unlocked || e.Def.Unlock.Count == 0) continue;
                for (int i = 0; i < e.Def.Unlock.Count; i++)
                {
                    var u = e.Def.Unlock[i];
                    if (u.Type != UnlockTypes.Metric || !countDay) continue;
                    var key = (e.Def.Id, i);
                    _streaks.TryGetValue(key, out int n);
                    _streaks[key] = Metric(people, u.Metric) >= u.Min ? n + 1 : 0;
                }
                for (int i = 0; i < e.Def.Unlock.Count; i++)
                {
                    if (!Met(world, people, e.Def, i, out var subject, out var causes, out string textKey, out string[] args)) continue;
                    e.Unlocked = true;
                    world.Log.Record(world.Clock.Tick, LogType.Economy, UnlockedKind, _data.Balance.Facilities.UnlockImportance,
                        subject.HasValue ? new[] { subject.Value } : null, causes, textKey: textKey, textArgs: args);
                    changed = true;
                    break;
                }
            }
            if (changed) world.Raise(new FacilitiesChanged());
        }

        bool Met(World world, List<Character> people, FacilityDef def, int index, out CharacterId? subject,
            out CauseCandidate[] causes, out string textKey, out string[] args)
        {
            var u = def.Unlock[index];
            string place = FacilityOrders.PlaceName(_data, def.Id);
            subject = null; causes = null; textKey = null; args = null;
            switch (u.Type)
            {
                case UnlockTypes.Interest:
                case UnlockTypes.Skill:
                {
                    bool interest = u.Type == UnlockTypes.Interest;
                    var who = people.Where(c =>
                    {
                        var s = c.Skill(u.Skill);
                        return s != null && (interest ? (int)s.Interest >= u.Min : s.Level >= u.Min);
                    }).ToList();
                    if (who.Count < Math.Max(1, u.Count)) return false;
                    var person = who[Math.Max(1, u.Count) - 1]; // 기준을 채운 사람(ID 순)
                    subject = person.Id;
                    var cause = interest ? default : LatestAbout(world, person.Id, Characters.SkillGrowthSystem.SkillUpKind); // 처음부터 그랬으면 원인 없이 주어만
                    causes = cause.IsValid ? new[] { new CauseCandidate(cause, CauseKind.Condition, 1f) } : null;
                    string skillName = _data.Skills.Find(k => k.Id == u.Skill)?.Name ?? u.Skill;
                    textKey = "log.facility.Unlocked." + u.Type;
                    args = new[] { person.Name, skillName, place };
                    return true;
                }
                case UnlockTypes.Fact:
                {
                    if (!_facts.TryGetValue((def.Id, index), out var list) || list.Count < Math.Max(1, u.Count)) return false;
                    causes = new[] { new CauseCandidate(list[Math.Max(1, u.Count) - 1], CauseKind.Trigger, 1f) };
                    textKey = "log.facility.Unlocked.fact";
                    args = new[] { place };
                    return true;
                }
                case UnlockTypes.Metric:
                {
                    _streaks.TryGetValue((def.Id, index), out int n);
                    if (n < Math.Max(1, u.Days)) return false;
                    // 경로 D (12.7): 지표에 가장 크게 기여한 주민의 장부 상위 기여 사실
                    var top = people.OrderByDescending(c => c.Stress).ThenBy(c => c.Id.Value).FirstOrDefault();
                    if (top != null)
                    {
                        subject = top.Id;
                        causes = top.StressTrack.Ledger.TopContributors(2, 1, world.Clock.Tick)
                            .Select(x => new CauseCandidate(x.entry, CauseKind.Condition, x.share)).ToArray();
                        if (causes.Length == 0) causes = null;
                    }
                    textKey = "log.facility.Unlocked.metric";
                    args = new[] { place };
                    return true;
                }
            }
            return false;
        }

        static float Metric(List<Character> people, string metric)
        {
            if (people.Count == 0) return 0f;
            switch (metric)
            {
                case UnlockMetrics.StressAvg: return (float)people.Average(c => (double)c.Stress);
            }
            return 0f;
        }

        /// <summary>그 사람이 주어인 가장 최근 kind 사실. 없으면 default.</summary>
        static EntryId LatestAbout(World world, CharacterId who, string kind)
        {
            var hit = world.Log.Permanent.Concat(world.Log.Volatile)
                .Where(e => e.SubType == kind && e.Actors != null && e.Actors.Contains(who))
                .OrderByDescending(e => e.Tick).ThenByDescending(e => e.Id.Value).FirstOrDefault();
            return hit?.Id ?? default;
        }
    }
}
