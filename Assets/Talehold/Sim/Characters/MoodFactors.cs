using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Core;

namespace Talehold.Sim.Characters
{
    /// <summary>캐릭터에 붙은 기분 요인 하나 (03 3.9).</summary>
    public sealed class MoodFactor
    {
        public string DefId { get; }
        public int Value { get; internal set; }

        /// <summary>만료 틱. null이면 조건이 사라지거나 제거할 때까지 유지된다.</summary>
        public long? ExpiresAt { get; internal set; }

        /// <summary>쌓이는 요인을 구분하는 키 (예: 죽은 친구의 CharacterId). 쌓이지 않는 요인은 0.</summary>
        public int StackKey { get; }

        /// <summary>이 요인을 만든 사실. 인과 기록(12)이 붙기 전에는 비어 있다.</summary>
        public EntryId Source { get; internal set; }

        internal MoodFactor(string defId, int value, long? expiresAt, int stackKey, EntryId source)
        {
            DefId = defId;
            Value = value;
            ExpiresAt = expiresAt;
            StackKey = stackKey;
            Source = source;
        }
    }

    /// <summary>
    /// 기분 요인 목록. 기분 = 요인 값의 합 (03 3.9 "기분(무드)과 기분 요인").
    /// 중첩 규칙: 같은 id는 쌓이지 않고 기간을 갱신하며 절댓값이 큰 값을 쓴다.
    /// stackable 요인은 StackKey가 다르면 maxStacks까지 따로 쌓이고, 넘치면 가장 먼저 끝나는 것을 바꾼다.
    /// </summary>
    public sealed class MoodFactorList
    {
        readonly List<MoodFactor> _items = new List<MoodFactor>();

        public IReadOnlyList<MoodFactor> Items => _items;

        public void Add(MoodFactorDef def, long now, float valueMultiplier = 1f, int stackKey = 0, EntryId source = default)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));

            int value = (int)Math.Round(def.Value * valueMultiplier, MidpointRounding.AwayFromZero);
            long? expiresAt = def.DurationHours > 0
                ? now + (long)Math.Round(def.DurationHours * SimClock.MinutesPerHour)
                : (long?)null;
            int key = def.Stackable ? stackKey : 0;

            var same = Find(def.Id, key);
            if (same != null)
            {
                same.ExpiresAt = expiresAt;
                if (Math.Abs(value) > Math.Abs(same.Value)) same.Value = value;
                if (source.IsValid) same.Source = source;
                return;
            }

            if (def.Stackable && Count(def.Id) >= def.MaxStacks)
                _items.Remove(SoonestToExpire(def.Id));

            _items.Add(new MoodFactor(def.Id, value, expiresAt, key, source));
        }

        public bool Has(string defId) => Count(defId) > 0;

        public int Count(string defId)
        {
            int n = 0;
            foreach (var f in _items)
                if (f.DefId == defId) n++;
            return n;
        }

        public void Remove(string defId) => _items.RemoveAll(f => f.DefId == defId);

        public void Expire(long now) => _items.RemoveAll(f => f.ExpiresAt.HasValue && f.ExpiresAt.Value <= now);

        public int Total(int min, int max)
        {
            int sum = 0;
            foreach (var f in _items) sum += f.Value;
            return sum < min ? min : sum > max ? max : sum;
        }

        MoodFactor Find(string defId, int key)
        {
            foreach (var f in _items)
                if (f.DefId == defId && f.StackKey == key) return f;
            return null;
        }

        MoodFactor SoonestToExpire(string defId)
        {
            MoodFactor soonest = null;
            foreach (var f in _items)
            {
                if (f.DefId != defId) continue;
                long at = f.ExpiresAt ?? long.MaxValue;
                if (soonest == null || at < (soonest.ExpiresAt ?? long.MaxValue)) soonest = f;
            }
            return soonest;
        }
    }
}
