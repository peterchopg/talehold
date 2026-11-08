using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;

namespace Talehold.Sim.Social
{
    /// <summary>화자별 줄 사용 시각 (05 5.9 최근 1일 중복 금지). 키 "화자 ID|줄 ID".</summary>
    public sealed class LineHistory
    {
        readonly SortedDictionary<string, long> _used = new SortedDictionary<string, long>(StringComparer.Ordinal);

        static string Key(CharacterId speaker, string lineId) => speaker.Value + "|" + lineId;

        public long LastUsed(CharacterId speaker, string lineId) => _used.TryGetValue(Key(speaker, lineId), out var t) ? t : long.MinValue;

        internal void Record(CharacterId speaker, string lineId, long tick) => _used[Key(speaker, lineId)] = tick;

        /// <summary>창을 지난 기록을 지운다 (매일 00:00).</summary>
        public void PruneBefore(long tick)
        {
            foreach (var key in _used.Where(kv => kv.Value < tick).Select(kv => kv.Key).ToList()) _used.Remove(key);
        }

        public IEnumerable<KeyValuePair<string, long>> All => _used;
    }

    /// <summary>
    /// 대사 선택 (05 5.9 선택 규칙): 조건을 모두 만족하는 항목 중 조건 수가 가장 많은 것들 → 화자가 최근에 쓴 줄 제외 →
    /// Social 스트림으로 하나. 없으면 조건 수가 그다음인 항목으로. 끝까지 없으면 null(아이콘만).
    /// </summary>
    public sealed class LineSelector
    {
        readonly Dictionary<string, List<LineSetDef>> _byKey;
        readonly long _window;

        public LineSelector(GameData data)
        {
            _window = (long)(data.Balance.Lines.RepeatWindowHours * SimClock.MinutesPerHour);
            _byKey = new Dictionary<string, List<LineSetDef>>(StringComparer.Ordinal);
            foreach (var set in data.LineSets)
            {
                if (set.ParsedConditions == null || set.Key == null) continue; // 검증 실패 항목은 쓰지 않는다
                if (!_byKey.TryGetValue(set.Key, out var list)) _byKey[set.Key] = list = new List<LineSetDef>();
                list.Add(set);
            }
        }

        /// <summary>줄 ID를 고르고 사용 기록을 남긴다. 후보가 없으면 null이고 무작위를 쓰지 않는다.</summary>
        public string Pick(World world, Character speaker, Character target, string key)
        {
            if (!_byKey.TryGetValue(key, out var sets)) return null;
            long now = world.Clock.Tick;
            var ctx = new InteractionContext(world, speaker, target);
            var passing = sets.Where(s => s.ParsedConditions.All(c => DslEvaluator.Test(c, ctx))).ToList();

            foreach (int count in passing.Select(s => s.ParsedConditions.Count).Distinct().OrderByDescending(n => n))
            {
                var candidates = new List<string>();
                foreach (var set in passing.Where(s => s.ParsedConditions.Count == count)) // 파일 순서
                    for (int i = 0; i < set.Lines.Count; i++)
                    {
                        string id = LineSetDef.LineId(set.Id, i);
                        long last = world.Lines.LastUsed(speaker.Id, id);
                        if (last == long.MinValue || now - last >= _window) candidates.Add(id);
                    }
                if (candidates.Count == 0) continue;
                string pick = candidates[world.Rng[RngStream.Social].Range(0, candidates.Count)];
                world.Lines.Record(speaker.Id, pick, now);
                return pick;
            }
            return null;
        }
    }
}
