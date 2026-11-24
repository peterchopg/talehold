using System.Collections.Generic;
using Talehold.Sim.Core;

namespace Talehold.Sim.Characters
{
    /// <summary>
    /// 동기 하나 (04 4.15): 경험이 남긴 마음. 강도는 기여 장부를 가진 추적 값이라 사실 ID로만 바뀐다(12.6).
    /// </summary>
    public sealed class Motive
    {
        public string Type { get; }
        /// <summary>대상 인물. 대상 없는 동기는 null.</summary>
        public CharacterId? Subject { get; }
        public Log.TrackedValue IntensityTrack { get; }
        public float Intensity => IntensityTrack.Value;
        public int SinceDay { get; }
        /// <summary>처음 만든 사실.</summary>
        public EntryId CauseEntry { get; }
        /// <summary>MotiveFormed 사실을 남겼나 (문턱을 처음 넘을 때 한 번).</summary>
        public bool Announced { get; internal set; }

        internal Motive(string type, CharacterId? subject, Log.TrackedValue track, int sinceDay, EntryId cause)
        {
            Type = type;
            Subject = subject;
            IntensityTrack = track;
            SinceDay = sinceDay;
            CauseEntry = cause;
        }
    }

    /// <summary>한 사람의 동기 목록. 강도 내림차순(같으면 종류·대상 ID 순)으로 유지한다.</summary>
    public sealed class MotiveList
    {
        readonly List<Motive> _items = new List<Motive>();
        public IReadOnlyList<Motive> Items => _items;

        public Motive Find(string type, CharacterId? subject)
        {
            foreach (var m in _items)
                if (m.Type == type && m.Subject == subject) return m;
            return null;
        }

        internal void Add(Motive m)
        {
            _items.Add(m);
            Sort();
        }

        internal void Remove(Motive m) => _items.Remove(m);

        internal void Sort() => _items.Sort((a, b) =>
        {
            int c = b.Intensity.CompareTo(a.Intensity);
            if (c != 0) return c;
            c = string.CompareOrdinal(a.Type, b.Type);
            if (c != 0) return c;
            return (a.Subject?.Value ?? 0).CompareTo(b.Subject?.Value ?? 0);
        });
    }
}
