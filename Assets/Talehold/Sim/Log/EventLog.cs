using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;

namespace Talehold.Sim.Log
{
    /// <summary>
    /// 이벤트 로그 (12). 추가만 가능하다. 사실은 만들 때 원인을 붙이고(12.7, 12.8), 이후 재계산하지 않는다.
    /// 임시 사실은 최근 N일·최대 M개만 두고, 영구 사실이 원인으로 인용하면 영구로 승격한다(12.5).
    /// </summary>
    public sealed class EventLog
    {
        readonly LogBalance _b;
        readonly IdSequences _ids;
        readonly Action<SimEvent> _raise;
        /// <summary>ID 오름차순. 영구 사실은 지우지 않는다.</summary>
        readonly List<LogEntry> _permanent = new List<LogEntry>();
        /// <summary>ID 오름차순(= 시간순). 오래된 것부터 정리한다.</summary>
        readonly List<LogEntry> _volatile = new List<LogEntry>();

        public LogBalance Balance => _b;
        public IReadOnlyList<LogEntry> Permanent => _permanent;
        public IReadOnlyList<LogEntry> Volatile => _volatile;

        public EventLog(LogBalance balance, IdSequences ids, Action<SimEvent> raise)
        {
            _b = balance ?? new LogBalance();
            _ids = ids;
            _raise = raise;
        }

        /// <summary>남아 있는 사실. 정리된 임시 사실이면 null.</summary>
        /// <summary>사실이 기록될 때마다 (onFact 스토리렛, 05 5.7). Sim 안의 시스템만 구독한다.</summary>
        public event Action<LogEntry> Recorded;

        public LogEntry Get(EntryId id)
        {
            return Find(_permanent, id) ?? Find(_volatile, id);
        }

        /// <summary>
        /// 사실을 기록한다. 원인 후보는 12.8 규칙으로 고르고, 인용된 임시 사실은 영구로 승격한다.
        /// 중요도가 기준 이상이거나 명령이면 처음부터 영구.
        /// </summary>
        public LogEntry Record(long tick, LogType type, string subType, int importance, IReadOnlyList<CharacterId> actors,
            IEnumerable<CauseCandidate> causes = null, LogFlags flags = LogFlags.None, string textKey = null, params string[] textArgs)
        {
            if (importance < 1 || importance > 5) throw new ArgumentOutOfRangeException(nameof(importance));
            var id = _ids.NextEntry();
            var links = SelectCauses(id, causes);
            if (links.Any(l => l.Kind == CauseKind.Command)) flags |= LogFlags.PlayerDecision;

            var tier = importance >= _b.PermanentImportance || type == LogType.Command ? Tier.Permanent : Tier.Volatile;
            var entry = new LogEntry(id, tick, type, subType, actors ?? Array.Empty<CharacterId>(), importance, tier, links, flags,
                textKey, textArgs ?? Array.Empty<string>());

            if (tier == Tier.Permanent)
            {
                foreach (var link in links) Promote(link.Entry);
                _permanent.Add(entry);
            }
            else
            {
                _volatile.Add(entry);
                if (_volatile.Count > _b.VolatileMax) _volatile.RemoveAt(0);
            }

            _raise?.Invoke(new FactRecorded(entry));
            Recorded?.Invoke(entry);
            return entry;
        }

        /// <summary>보관 기간이 지난 임시 사실을 지운다 (매일 00:00).</summary>
        public void Prune(long now)
        {
            long keepFrom = now - (long)_b.VolatileDays * SimClock.MinutesPerDay;
            int remove = 0;
            while (remove < _volatile.Count && _volatile[remove].Tick < keepFrom) remove++;
            if (remove > 0) _volatile.RemoveRange(0, remove);
        }

        /// <summary>
        /// 12.8 원인 선택: 앞선 사실만 · 같은 사실은 비중 합산 · 비중 0.15 미만 버림(성주의 명령은 0.10까지) ·
        /// 비중 내림차순(동률이면 최근 Id 먼저) · 최대 N개 저장 · 성주의 명령은 표시 개수 안으로.
        /// </summary>
        List<CauseLink> SelectCauses(EntryId result, IEnumerable<CauseCandidate> candidates)
        {
            var links = new List<CauseLink>();
            if (candidates == null) return links;

            var merged = new List<CauseCandidate>();
            foreach (var c in candidates)
            {
                if (!c.Entry.IsValid || c.Entry.Value >= result.Value || Get(c.Entry) == null) continue; // 시간 순서·정리된 사실
                int i = merged.FindIndex(m => m.Entry == c.Entry);
                if (i < 0)
                {
                    merged.Add(c);
                    continue;
                }
                var m0 = merged[i];
                var kind = m0.Kind == CauseKind.Command || c.Kind == CauseKind.Command ? CauseKind.Command : (c.Share > m0.Share ? c.Kind : m0.Kind);
                merged[i] = new CauseCandidate(m0.Entry, kind, m0.Share + c.Share, m0.LabelKey ?? c.LabelKey);
            }

            var kept = merged
                .Where(c => c.Share >= (c.Kind == CauseKind.Command ? _b.PlayerMinShare : _b.MinShare))
                .OrderByDescending(c => c.Share).ThenByDescending(c => c.Entry.Value)
                .Take(_b.MaxCausesStored)
                .ToList();

            // 성주 우선: 표시 개수 밖으로 밀린 명령을 표시 개수 안 마지막 자리로 올린다.
            for (int i = _b.CausesShown; i < kept.Count; i++)
            {
                if (kept[i].Kind != CauseKind.Command) continue;
                int slot = _b.CausesShown - 1;
                while (slot >= 0 && kept[slot].Kind == CauseKind.Command) slot--;
                if (slot < 0) break;
                var cmd = kept[i];
                kept.RemoveAt(i);
                kept.Insert(slot, cmd);
            }

            foreach (var c in kept) links.Add(new CauseLink(c.Entry, c.Kind, c.Share, c.LabelKey));
            return links;
        }

        /// <summary>
        /// 나중에 인용할 기록이 가리키는 임시 사실을 지금 영구로 올린다 (12.5: 관계 인연처럼 원인 인용 전에 지워지면 안 되는 것).
        /// 이미 영구거나 정리된 사실이면 아무것도 하지 않는다.
        /// </summary>
        internal void PromoteToPermanent(EntryId id) => Promote(id);

        void Promote(EntryId id)
        {
            int i = _volatile.FindIndex(e => e.Id == id);
            if (i < 0) return;
            var e = _volatile[i];
            _volatile.RemoveAt(i);
            e.Tier = Tier.Permanent;
            // 영구 목록은 ID 순서를 유지한다.
            int at = _permanent.FindIndex(p => p.Id.Value > e.Id.Value);
            if (at < 0) _permanent.Add(e);
            else _permanent.Insert(at, e);
        }

        static LogEntry Find(List<LogEntry> list, EntryId id)
        {
            int lo = 0, hi = list.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                int v = list[mid].Id.Value;
                if (v == id.Value) return list[mid];
                if (v < id.Value) lo = mid + 1;
                else hi = mid - 1;
            }
            return null;
        }
    }
}
