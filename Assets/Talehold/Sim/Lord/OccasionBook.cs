using System.Collections.Generic;
using Talehold.Sim.Core;

namespace Talehold.Sim.Lord
{
    /// <summary>자리의 상태 (24.4 자리의 진행). 단계 1a의 자리는 Booked에서 머물고 접히기만 한다.</summary>
    public enum OccasionStatus { Booked, Gathering, Held, Done, Cancelled }

    /// <summary>
    /// 자리 기록 하나 (24.4 자리 기록). 끝나거나 접힌 자리도 런 끝까지 남는다. 저장·해시에 든다(24.14).
    /// 하루 상한·같은 장소의 하루 수는 사실의 문구 인자가 아니라 이 기록을 읽는다.
    /// </summary>
    public sealed class OccasionRecord
    {
        public OccasionId Id { get; }
        public string Kind { get; }
        /// <summary>갈래. 없으면 null.</summary>
        public string Option { get; }
        /// <summary>참석자, CharacterId 순.</summary>
        public IReadOnlyList<CharacterId> Participants { get; }
        /// <summary>인자: 시설·인용 사실·약속 종류·다른 주민. 없으면 null/무효 ID.</summary>
        public string Facility { get; }
        public EntryId Cite { get; }
        public string Promise { get; }
        public CharacterId? Subject { get; }
        /// <summary>장소 시설 ID (정의의 gather.place).</summary>
        public string Place { get; }
        public OccasionStatus Status { get; internal set; }
        public long BookedTick { get; }
        /// <summary>차리는 날 (하루 상한·같은 장소의 하루 수를 이 날로 센다).</summary>
        public int Day { get; }
        /// <summary>차려진 틱. 아직이면 -1.</summary>
        public long HeldTick { get; internal set; } = -1;
        /// <summary>낸 비용. 시장에서 산 식량도 Food에 든다(Silver는 그 값).</summary>
        public int AttentionPaid { get; }
        public int FoodPaid { get; }
        public int DrinkPaid { get; }
        public int SilverPaid { get; }
        /// <summary>막은 가구(맵 가구 번호). 모이기 시작할 때 채운다(단계 1b).</summary>
        public List<int> Furniture { get; } = new List<int>();
        /// <summary>자리를 연 명령 사실. 접힘·차려짐의 원인이 된다.</summary>
        public EntryId CommandFact { get; }

        internal OccasionRecord(OccasionId id, string kind, string option, IReadOnlyList<CharacterId> participants, string facility,
            EntryId cite, string promise, CharacterId? subject, string place, long bookedTick, int day,
            int attention, int food, int drink, int silver, EntryId commandFact)
        {
            Id = id; Kind = kind; Option = option; Participants = participants; Facility = facility;
            Cite = cite; Promise = promise; Subject = subject; Place = place; BookedTick = bookedTick; Day = day;
            AttentionPaid = attention; FoodPaid = food; DrinkPaid = drink; SilverPaid = silver; CommandFact = commandFact;
            Status = OccasionStatus.Booked;
        }

        /// <summary>아직 끝나지도 접히지도 않았다.</summary>
        public bool Open => Status == OccasionStatus.Booked || Status == OccasionStatus.Gathering;
    }

    /// <summary>
    /// World.Occasions: 자리 기록 전체, OccasionId 순. 자리 종류 정의도 쥔다(경제 상태가 EconomyDef를 쥐는 것과 같다).
    /// 그래서 화면·봇이 GameData 없이 Occasions.Check(world, command)를 부를 수 있다.
    /// </summary>
    public sealed class OccasionBook
    {
        readonly List<OccasionRecord> _all = new List<OccasionRecord>();
        IReadOnlyList<Talehold.Data.OccasionDef> _defs = System.Array.Empty<Talehold.Data.OccasionDef>();
        public IReadOnlyList<OccasionRecord> All => _all;
        /// <summary>자리 종류 정의 (occasions.json). 손잡이를 붙이지 않은 런은 비어 있다.</summary>
        public IReadOnlyList<Talehold.Data.OccasionDef> Defs => _defs;

        public Talehold.Data.OccasionDef Def(string kind)
        {
            if (kind == null) return null;
            foreach (var d in _defs) if (d.Id == kind) return d;
            return null;
        }

        internal void SetDefs(IReadOnlyList<Talehold.Data.OccasionDef> defs) => _defs = defs ?? System.Array.Empty<Talehold.Data.OccasionDef>();

        public OccasionRecord Find(OccasionId id)
        {
            foreach (var r in _all) if (r.Id == id) return r;
            return null;
        }

        /// <summary>ID 순으로 늘 끝에 붙는다(발급 순서 = ID 순서).</summary>
        internal void Add(OccasionRecord record) => _all.Add(record);
    }
}
