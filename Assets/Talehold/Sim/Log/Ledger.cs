using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;

namespace Talehold.Sim.Log
{
    /// <summary>캐릭터 장부 종류. SourceRef(Ledger)의 Key (04 4.11). 관계는 W4에서 대상 ID로 붙인다.</summary>
    public static class LedgerKind
    {
        public const int Loyalty = 1;
        public const int Stress = 2;
        public const int Fame = 3;
    }

    /// <summary>장부 항목: 이 사실이 값을 얼마나 바꿨나 (12.3).</summary>
    public readonly struct Contribution
    {
        public readonly EntryId Entry;
        public readonly float Delta;
        public readonly long Tick;
        /// <summary>핵심 기억에서 나온 기여는 최신성 감쇠를 받지 않는다 (12.6).</summary>
        public readonly bool Core;

        public Contribution(EntryId entry, float delta, long tick, bool core)
        {
            Entry = entry;
            Delta = delta;
            Tick = tick;
            Core = core;
        }
    }

    /// <summary>
    /// 기여 장부 (12.6). 크기 제한, 같은 사실은 합산, 작은 변화는 사실별로 모았다가 기준을 넘으면 적는다.
    /// 가득 차면 |delta| × 최신성이 가장 작은 항목(동률이면 EntryId가 작은 것)을 버린다.
    /// </summary>
    public sealed class ContributionLedger
    {
        readonly int _capacity;
        readonly float _minDelta;
        readonly float _halfLifeTicks;
        readonly List<Contribution> _items = new List<Contribution>();
        /// <summary>아직 기준에 못 미친 작은 변화. EntryId 오름차순 리스트(순회 순서 고정).</summary>
        readonly List<Contribution> _pending = new List<Contribution>();

        public IReadOnlyList<Contribution> Items => _items;
        public int Capacity => _capacity;

        public ContributionLedger(int capacity, LogBalance b)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            _capacity = capacity;
            _minDelta = b.LedgerMinDelta;
            _halfLifeTicks = b.HalfLifeDays * SimClock.MinutesPerDay;
        }

        public void Add(EntryId entry, float delta, long tick, bool core = false)
        {
            if (!entry.IsValid) throw new ArgumentException("장부에는 사실 ID가 필요합니다 (12.6)", nameof(entry));
            if (delta == 0f) return;

            int i = _items.FindIndex(c => c.Entry == entry);
            if (i >= 0)
            {
                var old = _items[i];
                _items[i] = new Contribution(entry, old.Delta + delta, tick, old.Core || core);
                return;
            }

            // 작은 변화는 모았다가 기준을 넘으면 적는다.
            int p = _pending.FindIndex(c => c.Entry == entry);
            float sum = delta + (p >= 0 ? _pending[p].Delta : 0f);
            bool isCore = core || (p >= 0 && _pending[p].Core);
            if (Math.Abs(sum) < _minDelta)
            {
                var c = new Contribution(entry, sum, tick, isCore);
                if (p >= 0) _pending[p] = c;
                else _pending.Insert(InsertIndex(_pending, entry), c);
                return;
            }
            if (p >= 0) _pending.RemoveAt(p);

            if (_items.Count >= _capacity) Evict(tick);
            _items.Add(new Contribution(entry, sum, tick, isCore));
        }

        public float Weight(Contribution c, long now)
        {
            if (c.Core) return Math.Abs(c.Delta);
            double recency = Math.Pow(0.5, (now - c.Tick) / _halfLifeTicks);
            return (float)(Math.Abs(c.Delta) * recency);
        }

        /// <summary>
        /// 같은 방향(sign &gt; 0이면 +, &lt; 0이면 −) 항목을 가중치 내림차순(동률이면 EntryId 오름차순)으로 n개.
        /// share = 가중치 / 같은 방향 가중치 합 (12.6 상위 기여자 질의).
        /// </summary>
        public List<(EntryId entry, float share)> TopContributors(int n, int sign, long now)
        {
            var same = _items.Where(c => sign > 0 ? c.Delta > 0f : c.Delta < 0f)
                .Select(c => (c.Entry, w: Weight(c, now)))
                .OrderByDescending(x => x.w).ThenBy(x => x.Entry.Value)
                .ToList();
            float total = same.Sum(x => x.w);
            var result = new List<(EntryId, float)>();
            if (total <= 0f) return result;
            foreach (var (entry, w) in same.Take(n)) result.Add((entry, w / total));
            return result;
        }

        void Evict(long now)
        {
            int victim = 0;
            for (int i = 1; i < _items.Count; i++)
            {
                float wi = Weight(_items[i], now), wv = Weight(_items[victim], now);
                if (wi < wv || (wi == wv && _items[i].Entry.Value < _items[victim].Entry.Value)) victim = i;
            }
            _items.RemoveAt(victim);
        }

        static int InsertIndex(List<Contribution> list, EntryId entry)
        {
            int i = 0;
            while (i < list.Count && list[i].Entry.Value < entry.Value) i++;
            return i;
        }
    }

    /// <summary>
    /// 출처 추적 값 (12.2, 12.6): 충성·스트레스·관계 등. 값은 사실 ID를 받는 API로만 바꾼다.
    /// 원인 없는 변화는 이름이 다른 ChangeWithoutCause로만, 이유는 Need(욕구) · None(자연 회복)만 허용한다.
    /// </summary>
    public sealed class TrackedValue
    {
        public float Value { get; private set; }
        public float Min { get; }
        public float Max { get; }
        public ContributionLedger Ledger { get; }

        public TrackedValue(float min, float max, int ledgerSize, LogBalance b)
        {
            Min = min;
            Max = max;
            Ledger = new ContributionLedger(ledgerSize, b);
        }

        /// <summary>런 생성 때의 초기값. 변화가 아니므로 장부에 적지 않는다(런 생성·테스트 전용).</summary>
        public void SetInitial(float value) => Value = Clamp(value);

        /// <summary>사실 cause가 값을 delta만큼 바꾼다. 실제로 바뀐 양(범위로 잘린 뒤)을 장부에 적고 돌려준다.</summary>
        public float Change(EntryId cause, float delta, long tick, bool core = false)
        {
            if (!cause.IsValid) throw new ArgumentException("추적 값은 원인 사실 ID 없이 바꿀 수 없습니다 (12.6)", nameof(cause));
            float applied = Apply(delta);
            if (applied != 0f) Ledger.Add(cause, applied, tick, core);
            return applied;
        }

        /// <summary>원인 사실이 없는 변화(욕구 결핍·자연 회복). 장부에 적지 않는다.</summary>
        public float ChangeWithoutCause(float delta, SourceType reason)
        {
            if (reason != SourceType.Need && reason != SourceType.None)
                throw new ArgumentException($"원인 없는 변화의 이유는 Need·None만 됩니다: {reason}", nameof(reason));
            return Apply(delta);
        }

        float Apply(float delta)
        {
            float before = Value;
            Value = Clamp(Value + delta);
            return Value - before;
        }

        float Clamp(float v) => v < Min ? Min : v > Max ? Max : v;

        public override string ToString() => Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
    }
}
