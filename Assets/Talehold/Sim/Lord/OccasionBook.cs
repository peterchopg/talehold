using System.Collections.Generic;
using Talehold.Sim.Core;

namespace Talehold.Sim.Lord
{
    /// <summary>자리의 상태 (24.4 자리의 진행): 잡힘 → 모이는 중 → 차려짐 → 끝, 또는 접힘.</summary>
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
        /// <summary>참석자, CharacterId 순. 모이는 동안 올 수 없게 된 사람은 빠진다(Dropped로 간다, 24.4).</summary>
        public IReadOnlyList<CharacterId> Participants => _participants;
        readonly List<CharacterId> _participants;
        /// <summary>모이는 동안 명단에서 빠진 사람(빠진 차례).</summary>
        public IReadOnlyList<CharacterId> Dropped => _dropped;
        readonly List<CharacterId> _dropped = new List<CharacterId>();
        /// <summary>차려진 뒤 자리를 뜬 사람(주먹다짐·인터럽트, 24.5). 명단에는 남는다.</summary>
        public IReadOnlyList<CharacterId> Left => _left;
        readonly List<CharacterId> _left = new List<CharacterId>();
        /// <summary>
        /// 지금 식탁에 앉을 수 있는 사람 = 명단 − 자리를 뜬 사람, CharacterId 순. 막은 자리(Seat.ReservedGuests)가 이 목록을 가리킨다.
        /// </summary>
        internal List<CharacterId> AtTable { get; }
        /// <summary>자리 행동을 시작한 사람. 그 뒤 행동이 바뀌었으면(인터럽트) 빠지거나 자리를 뜬 것으로 본다.</summary>
        internal List<CharacterId> Seated { get; } = new List<CharacterId>();
        /// <summary>모이기 시작한 틱. 아직이면 -1.</summary>
        public long GatherTick { get; internal set; } = -1;
        /// <summary>차려짐 사실 OccasionHeld. 식탁의 대화와 바탕 효과의 원인이 된다. 아직이면 무효 ID.</summary>
        public EntryId HeldFact { get; internal set; }
        /// <summary>바탕 효과를 적용했다(틱 9단계, 24.4).</summary>
        public bool BaseApplied { get; internal set; }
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
        /// <summary>참석자 한 사람에게 실제로 준 상(은화, 24.6 부름의 상 갈래). 차려질 때 금고에서 지갑으로 간다. 금고가 모자라면 있는 만큼. 없으면 0.</summary>
        public int RewardPaid { get; internal set; }
        /// <summary>막은 가구(맵 가구 번호). 모이기 시작할 때 채운다(단계 1b).</summary>
        public List<int> Furniture { get; } = new List<int>();
        /// <summary>자리를 연 명령 사실. 접힘·차려짐의 원인이 된다.</summary>
        public EntryId CommandFact { get; }

        internal OccasionRecord(OccasionId id, string kind, string option, IReadOnlyList<CharacterId> participants, string facility,
            EntryId cite, string promise, CharacterId? subject, string place, long bookedTick, int day,
            int attention, int food, int drink, int silver, EntryId commandFact)
        {
            Id = id; Kind = kind; Option = option; Facility = facility;
            _participants = new List<CharacterId>(participants);
            AtTable = new List<CharacterId>(participants);
            Cite = cite; Promise = promise; Subject = subject; Place = place; BookedTick = bookedTick; Day = day;
            AttentionPaid = attention; FoodPaid = food; DrinkPaid = drink; SilverPaid = silver; CommandFact = commandFact;
            Status = OccasionStatus.Booked;
        }

        /// <summary>아직 끝나지도 접히지도 않았다.</summary>
        public bool Open => Status == OccasionStatus.Booked || Status == OccasionStatus.Gathering;

        /// <summary>모이는 중이거나 차려져 있다(참석자가 자리에 묶이는 동안).</summary>
        public bool Active => Status == OccasionStatus.Gathering || Status == OccasionStatus.Held;

        /// <summary>명단에서 뺀다 (모이는 동안 빠지는 사람, 24.4).</summary>
        internal void Drop(CharacterId who)
        {
            if (!_participants.Remove(who)) return;
            _dropped.Add(who);
            AtTable.Remove(who);
            Seated.Remove(who);
        }

        /// <summary>자리를 뜬다 (차려진 뒤, 24.5 주먹다짐). 명단에는 남긴다.</summary>
        internal void Leave(CharacterId who)
        {
            if (!AtTable.Remove(who)) return;
            _left.Add(who);
            Seated.Remove(who);
        }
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

        /// <summary>사이가 나쁜 쌍의 관계 라벨 (balance.json lord.hostileLabels). Occasions.HostilePair가 읽는다.</summary>
        public IReadOnlyList<string> HostileLabels { get; private set; } = System.Array.Empty<string>();

        internal void SetHostileLabels(IReadOnlyList<string> labels) => HostileLabels = labels ?? System.Array.Empty<string>();

        /// <summary>생활 걸음 속도(타일/분) = WalkBase + 민첩 × WalkPerAgi (balance.json movement). 성 밖 손님의 돌아오는 시간(24.4)에 쓴다.</summary>
        public float WalkBase { get; private set; }
        public float WalkPerAgi { get; private set; }
        /// <summary>짐을 진 걸음의 배율 (balance.json haul.carrySpeed).</summary>
        public float CarrySpeed { get; private set; } = 1f;
        /// <summary>올림 전에 빼는 부동소수 오차 여유(분). 규칙 수치가 아니다.</summary>
        internal const double CeilSlack = 1e-4;

        /// <summary>일과 칸 계산 (02 2.4). 부름의 gather.slots 판정(24.4 8번)이 읽는다. 손잡이를 붙이지 않은 런은 null.</summary>
        public Talehold.Sim.Characters.Schedule Schedule { get; private set; }

        internal void SetSchedule(Talehold.Sim.Characters.Schedule schedule) => Schedule = schedule;

        internal void SetWalk(float lifeSpeedBase, float lifeSpeedPerAgi, float carrySpeed) { WalkBase = lifeSpeedBase; WalkPerAgi = lifeSpeedPerAgi; CarrySpeed = carrySpeed; }

        public OccasionRecord Find(OccasionId id)
        {
            foreach (var r in _all) if (r.Id == id) return r;
            return null;
        }

        /// <summary>ID 순으로 늘 끝에 붙는다(발급 순서 = ID 순서).</summary>
        internal void Add(OccasionRecord record) => _all.Add(record);
    }
}
