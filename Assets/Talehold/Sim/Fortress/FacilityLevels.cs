using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;

namespace Talehold.Sim.Fortress
{
    /// <summary>
    /// 시설의 지금 레벨 (16.5 구현 규칙 단계 4). 시설 목록 순서 그대로 둔다(결정론).
    /// 레벨은 강화·수요 성장(단계 5·7)에서 바뀐다.
    /// </summary>
    public sealed class FacilityLevels
    {
        public sealed class Entry
        {
            public FacilityDef Def { get; }
            public int Level { get; internal set; }
            public Tile Offset { get; internal set; }
            /// <summary>지을 수 있다 (23.4·23.5): start가 built·open이면 처음부터, locked면 열림 판정 뒤.</summary>
            public bool Unlocked { get; internal set; }

            // 수요 성장 (16.7 단계 7)
            /// <summary>붐빈 날·한산한 날 연속 일수.</summary>
            public int BusyDays { get; internal set; }
            public int QuietDays { get; internal set; }
            /// <summary>연속된 붐빈 날·한산한 날의 사실 (커지고 줄어든 원인).</summary>
            internal List<EntryId> BusyFacts { get; } = new List<EntryId>();
            internal List<EntryId> QuietFacts { get; } = new List<EntryId>();
            /// <summary>오늘 자리가 없어 후보에서 빠진 주민 (같은 사람은 한 번).</summary>
            internal HashSet<int> TurnedAwayToday { get; } = new HashSet<int>();
            public int TurnedAwayCount => TurnedAwayToday.Count;
            /// <summary>
            /// 가장 최근의 지음·강화·옮김(FacilityBuilt·FacilityMoved)·수요 성장(FacilityGrew) 사실 (05 5.4 함께 먹는 자리의 원인).
            /// 원인 링크에만 쓰므로 상태 해시에 넣지 않는다(저장은 입력 재생이라 불러오면 다시 채워진다, 08 8.8).
            /// </summary>
            public EntryId LastChangeFact { get; internal set; }

            internal Entry(FacilityDef def, int level)
            {
                Def = def;
                Level = level;
                Unlocked = def.StartsUnlocked;
            }
        }

        /// <summary>공사 하나 (16.6 단계 5): 목표 레벨, 쌓인 작업분, 필요한 작업분(인·시간 × 60), 주문 사실.</summary>
        public sealed class Construction
        {
            public FacilityDef Def { get; }
            public int TargetLevel { get; }
            public float WorkMinutes { get; internal set; }
            public int RequiredMinutes { get; }
            public EntryId OrderFact { get; }
            public Tile? PlacementOffset { get; }
            public int[] SourceRect { get; }
            public bool IsMove => SourceRect != null;
            /// <summary>현장에 닿아야 하는 자재(선불로 뺀 양, 20.4 3단계). 0이면 자재를 기다리지 않는다.</summary>
            public int MaterialNeeded { get; internal set; }
            /// <summary>현장에 닿은 자재.</summary>
            public int MaterialDelivered { get; internal set; }
            /// <summary>받은 자재 비율만큼의 작업분 상한.</summary>
            public float WorkCap => MaterialNeeded <= 0 ? RequiredMinutes : RequiredMinutes * System.Math.Min(1f, MaterialDelivered / (float)MaterialNeeded);
            /// <summary>작업분이 상한에 닿아 자재를 기다린다.</summary>
            public bool WaitingMaterial => MaterialNeeded > MaterialDelivered && WorkMinutes >= WorkCap;

            internal Construction(FacilityDef def, int targetLevel, int requiredMinutes, EntryId orderFact,
                Tile? placementOffset, int[] sourceRect)
            {
                Def = def;
                TargetLevel = targetLevel;
                RequiredMinutes = requiredMinutes;
                OrderFact = orderFact;
                PlacementOffset = placementOffset;
                SourceRect = sourceRect;
            }
        }

        readonly List<Entry> _entries = new List<Entry>();
        public IReadOnlyList<Entry> All => _entries;
        readonly List<FacilityDef> _defs = new List<FacilityDef>();
        /// <summary>시설 정의 (목록 순서). 맵 합치기에 쓴다.</summary>
        public IReadOnlyList<FacilityDef> Defs => _defs;
        readonly List<Construction> _queue = new List<Construction>();
        /// <summary>공사 줄 (받은 순서). 맨 앞만 작업량을 받는다.</summary>
        public IReadOnlyList<Construction> Queue => _queue;

        public FacilityLevels(IReadOnlyList<FacilityDef> facilities)
        {
            if (facilities == null) return;
            foreach (var f in facilities) { _entries.Add(new Entry(f, f.StartLevel)); _defs.Add(f); }
        }

        /// <summary>최근 7일(오래된 것부터) 하루 시장 거래액 (16.7 marketSales).</summary>
        readonly List<long> _salesDays = new List<long>();
        public IReadOnlyList<long> SalesDays => _salesDays;
        long _salesSeen;
        public long MarketSales7 { get { long s = 0; foreach (var v in _salesDays) s += v; return s; } }

        /// <summary>하루를 닫는다: 누적 거래액과의 차이가 그날 거래액.</summary>
        internal void CloseSalesDay(long salesTotal)
        {
            _salesDays.Add(salesTotal - _salesSeen);
            _salesSeen = salesTotal;
            if (_salesDays.Count > 7) _salesDays.RemoveAt(0);
        }

        /// <summary>자리가 다 차서 그 장소의 행동이 후보에서 빠졌다 (15.3 → 16.7 turnedAway).</summary>
        public void NoteTurnedAway(string place, CharacterId who) => Find(place)?.TurnedAwayToday.Add(who.Value);

        /// <summary>수요 성장으로 레벨을 바꾼다 (맵 바꾸기는 FacilityChange.Apply).</summary>
        internal void SetLevel(Entry e, int level) => e.Level = level;

        /// <summary>그 시설의 지금 레벨. 모르는 시설이면 시작 레벨.</summary>
        /// <summary>지어진(레벨 1 이상) 시설들의 지금 레벨 효과 값을 곱한다. 효과가 없으면 1.</summary>
        public float EffectProduct(string effect)
        {
            float f = 1f;
            foreach (var e in _entries)
            {
                var level = IsOperating(e.Def.Id) ? e.Def.Level(e.Level) : null;
                if (level != null && level.Effects.TryGetValue(effect, out var v)) f *= v;
            }
            return f;
        }

        public int LevelOf(FacilityDef def) => Find(def.Id)?.Level ?? def.StartLevel;
        public bool IsOperating(string id) => (Find(id)?.Level ?? 0) > 0 && Pending(id)?.IsMove != true;

        /// <summary>그 시설의 공사. 없으면 null.</summary>
        public Construction Pending(string id)
        {
            for (int i = 0; i < _queue.Count; i++) if (_queue[i].Def.Id == id) return _queue[i];
            return null;
        }

        internal void Enqueue(FacilityDef def, int targetLevel, int requiredMinutes, EntryId orderFact,
            Tile? placementOffset = null, int[] sourceRect = null) =>
            _queue.Add(new Construction(def, targetLevel, requiredMinutes, orderFact, placementOffset, sourceRect));

        /// <summary>완공: 레벨을 올리고 공사 줄에서 뺀다.</summary>
        internal void Finish(Construction site)
        {
            _queue.Remove(site);
            var entry = Find(site.Def.Id);
            entry.Level = site.TargetLevel;
            if (site.PlacementOffset.HasValue) entry.Offset = site.PlacementOffset.Value;
        }

        public Entry Find(string id)
        {
            if (id == null) return null;
            for (int i = 0; i < _entries.Count; i++) if (_entries[i].Def.Id == id) return _entries[i];
            return null;
        }

        /// <summary>
        /// 그 직무의 일터가 있다 (13.4 직무 = 일터, 23.6): 작업장이 시설이 아니거나(성 밖 등), 지어진(레벨 1 이상) 시설이다.
        /// 무직·모르는 직무는 true(따로 거절한다).
        /// </summary>
        public bool HasWorkplace(GameData data, string jobId)
        {
            var facility = Find(data.Job(jobId)?.Workplace);
            return facility == null || facility.Level > 0;
        }

        /// <summary>
        /// 직무 정원: 작업장이 시설이면 그 시설 지금 레벨의 jobs[직무]. 레벨에 그 직무가 없으면 null(정원 없음),
        /// 시설이 아직 없으면 0. 작업장이 시설이 아니면 null.
        /// </summary>
        public int? JobCapacity(GameData data, string jobId)
        {
            var job = data.Job(jobId);
            var facility = Find(job?.Workplace);
            if (facility == null) return null;
            var level = facility.Def.Level(facility.Level);
            if (level == null) return 0;
            return level.Jobs.TryGetValue(jobId, out var n) ? n : (int?)null;
        }

        /// <summary>그 직무를 맡은 주민 수(활동 중·성 밖). except는 세지 않는다.</summary>
        public static int JobCount(World world, string jobId, CharacterId? except = null)
        {
            int n = 0;
            foreach (var c in world.Characters.Present())
            {
                if (except.HasValue && c.Id == except.Value) continue;
                if ((c.Status == CharacterStatus.Active || c.Status == CharacterStatus.Away) && (c.JobId ?? JobKinds.None) == jobId) n++;
            }
            return n;
        }

        /// <summary>이 직무에 한 명 더 넣을 수 있는가.</summary>
        public bool HasRoom(World world, GameData data, string jobId, CharacterId? except = null)
        {
            var cap = JobCapacity(data, jobId);
            return !cap.HasValue || JobCount(world, jobId, except) < cap.Value;
        }
    }
}
