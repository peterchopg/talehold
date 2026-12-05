using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Fortress
{
    /// <summary>가구의 자리 하나 (15.3). 한 번에 한 명.</summary>
    public sealed class Seat
    {
        /// <summary>자리 번호: 맵의 가구 순서 × 가구의 자리 순서.</summary>
        public int Index { get; }
        public string Place { get; }
        public Tile Tile { get; }
        /// <summary>바라보는 방향(칸 단위, 북쪽이 y 감소).</summary>
        public Tile Facing { get; }
        public string Furniture { get; }
        /// <summary>이 자리가 붙은 가구의 번호(맵 가구 순서). 같은 가구의 자리는 이웃이다(15.3).</summary>
        public int FurnitureIndex { get; }
        public IReadOnlyList<string> Activities { get; }

        public CharacterId? Occupant { get; internal set; }
        /// <summary>이 자리를 쥔 행동. 쥔 사람의 지금 행동이 이것이 아니면 놓는다.</summary>
        internal ActionState Holder { get; set; }

        /// <summary>
        /// 이 자리를 막은 성주의 자리 (15.3 자리 막기, 24.5). 없으면 null. 막힌 자리는 그 자리의 참석자만 쥘 수 있고,
        /// Sweep은 풀지 않는다(자리 진행이 Done·Cancelled에서 푼다).
        /// </summary>
        public OccasionId? ReservedFor { get; internal set; }
        /// <summary>막은 자리의 참석자 명단(자리 기록의 명단을 그대로 가리킨다).</summary>
        internal IReadOnlyList<CharacterId> ReservedGuests { get; set; }

        /// <summary>who가 이 자리를 쥘 수 있는가: 막히지 않았거나 막은 자리의 참석자다. 앉아 있는지는 보지 않는다.</summary>
        public bool Allows(CharacterId who)
        {
            if (!ReservedFor.HasValue) return true;
            var guests = ReservedGuests;
            if (guests == null) return false;
            for (int i = 0; i < guests.Count; i++) if (guests[i] == who) return true;
            return false;
        }

        /// <summary>who에게 비어 있는가: 비었거나 who가 쥐었고, who가 쥘 수 있다.</summary>
        internal bool FreeFor(CharacterId who) => (!Occupant.HasValue || Occupant.Value == who) && Allows(who);

        internal Seat(int index, string place, Tile tile, Tile facing, string furniture, IReadOnlyList<string> activities, int furnitureIndex = -1)
        {
            Index = index;
            FurnitureIndex = furnitureIndex;
            Place = place;
            Tile = tile;
            Facing = facing;
            Furniture = furniture;
            Activities = activities;
        }

        public bool Serves(string place, string activity)
        {
            if (Place != place) return false;
            for (int i = 0; i < Activities.Count; i++) if (Activities[i] == activity) return true;
            return false;
        }
    }

    /// <summary>
    /// 맵의 자리 목록과 예약 (15.3 구현 규칙). 모든 순회는 자리 번호 순이다(08 8.5).
    /// </summary>
    public sealed class SeatMap
    {
        readonly List<Seat> _seats = new List<Seat>();
        public IReadOnlyList<Seat> All => _seats;

        /// <summary>단골 자리 마찰 사실의 종류 (15.3). 관계 내력에 남도록 Interaction이지만 상호작용 정의는 없다(헤드리스는 따로 센다, 08 8.9).</summary>
        public const string SeatTakenKind = "SeatTaken";

        public SeatMap(MapDef map, IReadOnlyList<FurnitureDef> furniture) => Build(map, furniture);

        /// <summary>
        /// 맵이 바뀐 뒤 자리 목록을 다시 짓는다 (16.9 ④). 같은 장소·칸·가구의 자리가 있으면 쥔 사람이 그대로 쥐고,
        /// 없으면 놓는다. 돌려주는 것은 자리를 잃은 사람.
        /// </summary>
        public List<CharacterId> Rebuild(MapDef map, IReadOnlyList<FurnitureDef> furniture)
        {
            var held = new List<Seat>();
            var blocked = new List<Seat>();
            foreach (var s in _seats)
            {
                if (s.Occupant.HasValue) held.Add(s);
                if (s.ReservedFor.HasValue) blocked.Add(s);
            }
            _seats.Clear();
            Build(map, furniture);
            var lost = new List<CharacterId>();
            foreach (var old in held)
            {
                Seat same = null;
                foreach (var s in _seats)
                    if (!s.Occupant.HasValue && s.Place == old.Place && s.Tile == old.Tile && s.Furniture == old.Furniture) { same = s; break; }
                if (same == null) { lost.Add(old.Occupant.Value); continue; }
                same.Occupant = old.Occupant;
                same.Holder = old.Holder;
            }
            // 자리 막기 (15.3): 같은 장소·칸·가구의 자리로 옮긴다. 가구 번호가 바뀌었는지는 자리 진행이 보고 다시 고른다(24.4).
            foreach (var old in blocked)
                foreach (var s in _seats)
                    if (!s.ReservedFor.HasValue && s.Place == old.Place && s.Tile == old.Tile && s.Furniture == old.Furniture)
                    {
                        s.ReservedFor = old.ReservedFor;
                        s.ReservedGuests = old.ReservedGuests;
                        break;
                    }
            return lost;
        }

        /// <summary>그 가구(맵 가구 번호)의 자리를 모두 그 자리 몫으로 막는다 (15.3 자리 막기). 앉아 있는 사람은 내쫓지 않는다.</summary>
        internal void Block(int furnitureIndex, OccasionId occasion, IReadOnlyList<CharacterId> guests)
        {
            foreach (var s in _seats)
                if (s.FurnitureIndex == furnitureIndex) { s.ReservedFor = occasion; s.ReservedGuests = guests; }
        }

        /// <summary>그 자리가 막은 자리를 모두 푼다. 쥔 사람은 그대로 둔다.</summary>
        internal void Unblock(OccasionId occasion)
        {
            foreach (var s in _seats)
                if (s.ReservedFor == occasion) { s.ReservedFor = null; s.ReservedGuests = null; }
        }

        /// <summary>그 자리가 막은 자리 수.</summary>
        public int BlockedBy(OccasionId occasion)
        {
            int n = 0;
            foreach (var s in _seats) if (s.ReservedFor == occasion) n++;
            return n;
        }

        /// <summary>
        /// 그 자리가 막은 자리 가운데 who가 쥘 수 있는 자리: who가 이미 쥔 자리가 먼저, 아니면 빈 자리(번호 순). 없으면 null.
        /// people이 있으면 빈 자리 가운데 who가 아닌 사람이 서 있지 않은 자리를 먼저 고른다(쉬는 사람이 선 칸에는 닿지 못한다, 24.4).
        /// 매 틱 경로라 칸 집합을 만들지 않고 사람을 순회한다(08 8.11).
        /// </summary>
        internal Seat BlockedSeatFor(OccasionId occasion, CharacterId who, IReadOnlyList<Character> people = null)
        {
            Seat free = null, clear = null;
            foreach (var s in _seats)
            {
                if (s.ReservedFor != occasion || !s.Allows(who)) continue;
                if (s.Occupant == who) return s;
                if (s.Occupant.HasValue) continue;
                if (free == null) free = s;
                if (clear == null && people != null && !SomeoneStands(people, who, s.Tile)) clear = s;
            }
            return clear ?? free;
        }

        static bool SomeoneStands(IReadOnlyList<Character> people, CharacterId who, Tile tile)
        {
            for (int i = 0; i < people.Count; i++)
                if (people[i].Id != who && people[i].Position == tile) return true;
            return false;
        }

        /// <summary>그 자리가 막은 자리 가운데 c가 쥘 수 있는 자리(BlockedSeatFor)를 쥔다 (04 S18). 없으면 null.</summary>
        internal Seat ReserveBlocked(OccasionId occasion, Character c, ActionState holder, IReadOnlyList<Character> people = null)
        {
            var seat = BlockedSeatFor(occasion, c.Id, people);
            if (seat == null) return null;
            Release(c.Id);
            seat.Occupant = c.Id;
            seat.Holder = holder;
            return seat;
        }

        void Build(MapDef map, IReadOnlyList<FurnitureDef> furniture)
        {
            if (map?.Furniture == null || furniture == null) return;
            int fi = -1;
            foreach (var p in map.Furniture)
            {
                fi++;
                FurnitureDef def = null;
                for (int i = 0; i < furniture.Count; i++) if (furniture[i].Id == p.Type) { def = furniture[i]; break; }
                if (def == null || p.Pos == null) continue;
                foreach (var s in def.Seats)
                {
                    // 자리별 활동(노점의 상인·손님 자리)이 있으면 그것, 없으면 가구 활동. flip이면 앞뒤를 뒤집는다 (13.6 장보기)
                    _seats.Add(new Seat(_seats.Count, p.Place, s.TileAt(p.Pos, p.Flip), Facings.Step(s.FacingWhen(p.Flip)), def.Id,
                        s.Activities ?? def.Activities, fi));
                }
            }
        }

        /// <summary>이 장소·활동에 맞는 자리가 맵에 있는가.</summary>
        public bool Covers(string place, string activity)
        {
            if (place == null) return false;
            foreach (var s in _seats) if (s.Serves(place, activity)) return true;
            return false;
        }

        /// <summary>쓸 수 있는 자리가 있는가: 비었거나 who가 쥔 자리.</summary>
        internal bool AnyFreeWorkpoint(World world, string place, string activity, Character c)
        {
            foreach (var seat in _seats)
                if (seat.Serves(place, activity) && seat.FreeFor(c.Id) &&
                    !c.Move.RetryLater(seat.Tile, world.Clock.Tick) && !LifeActionSystem.WorkpointClaimed(world, seat.Tile, c.Id)) return true;
            return false;
        }

        public bool AnyFree(string place, string activity, CharacterId who)
        {
            foreach (var s in _seats)
                if (s.Serves(place, activity) && s.FreeFor(who)) return true;
            return false;
        }

        /// <summary>who가 쥔 자리. 없으면 null.</summary>
        public Seat Of(CharacterId who)
        {
            foreach (var s in _seats) if (s.Occupant.HasValue && s.Occupant.Value == who) return s;
            return null;
        }

        public void Release(CharacterId who)
        {
            foreach (var s in _seats)
                if (s.Occupant.HasValue && s.Occupant.Value == who) { s.Occupant = null; s.Holder = null; }
        }

        // ───────── 사교적 자리 고르기·단골 자리 (15.3) ─────────

        readonly List<SeatHabit> _habits = new List<SeatHabit>();
        /// <summary>단골 기록(주민·활동·장소·칸·가구별 사용 횟수). 주민 ID, 활동, 칸 y, x 순.</summary>
        public IReadOnlyList<SeatHabit> Habits => _habits;

        /// <summary>그 주민의 그 활동 단골 자리 기록(habitUses 이상 가운데 가장 많이 쓴 것, 같으면 칸 y, x 순). 없으면 null.</summary>
        public SeatHabit HabitOf(CharacterId who, string activity, int habitUses)
        {
            SeatHabit best = null;
            foreach (var h in _habits)
            {
                if (h.Who != who || h.Activity != activity || h.Uses < habitUses) continue;
                if (best == null || h.Uses > best.Uses) best = h; // _habits는 칸 y, x 순으로 정렬돼 있어 같으면 앞 것
            }
            return best;
        }

        SeatHabit HabitRecord(CharacterId who, string activity, Seat s, bool create)
        {
            foreach (var h in _habits)
                if (h.Who == who && h.Activity == activity && h.Matches(s)) return h;
            if (!create) return null;
            var n = new SeatHabit(who, activity, s.Place, s.Tile, s.Furniture);
            _habits.Add(n);
            _habits.Sort(SeatHabit.Compare);
            return n;
        }

        /// <summary>
        /// 자리 점수로 고른다 (15.3 사교적 자리 고르기). world가 없으면 예전처럼 맨해튼 거리만 본다(시험·도구용).
        /// 고른 이유(요인)를 SeatChoice로 돌려준다. 단골 셈·마찰도 여기서.
        /// </summary>
        public SeatChoice Reserve(World world, string place, string activity, Character c, ActionState holder, SeatsBalance b, GameData data = null)
        {
            if (world == null || b == null)
            {
                var plain = Reserve(place, activity, c, holder);
                return plain == null ? null : new SeatChoice(plain, Array.Empty<ScoreFactor>());
            }
            bool social = b.SocialActivities.Contains(activity);
            int[] field = world.Map?.Pathfinder?.CostField(c.Position);
            var grid = world.Map?.Grid;
            long now = world.Clock.Tick;
            var mine = social ? HabitOf(c.Id, activity, b.HabitUses) : null;

            Seat best = null;
            float bestScore = float.MinValue;
            List<ScoreFactor> bestFactors = null;
            foreach (var s in _seats)
            {
                if (!s.Serves(place, activity) || !s.FreeFor(c.Id)) continue;
                if (LifeActionSystem.NeedsWorkpoint(holder?.Def.Exec) && (c.Move.RetryLater(s.Tile, world.Clock.Tick) || LifeActionSystem.WorkpointClaimed(world, s.Tile, c.Id))) continue;
                float steps;
                if (field != null && grid != null && grid.InBounds(s.Tile))
                {
                    int g = field[grid.Index(s.Tile)];
                    if (g < 0) continue; // 걸어서 닿지 않는 자리
                    steps = g / (float)Pathfinder.StraightCost;
                }
                else steps = Math.Abs(s.Tile.X - c.Position.X) + Math.Abs(s.Tile.Y - c.Position.Y);

                var factors = new List<ScoreFactor>();
                float score = -steps * b.DistanceWeight;
                factors.Add(new ScoreFactor(FactorKind.Value, "seat.distance", score, steps.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)));
                if (social)
                {
                    foreach (var o in _seats)
                    {
                        if (o == s || !o.Occupant.HasValue || o.Occupant.Value == c.Id || !Neighbors(s, o)) continue;
                        var r = world.Relations.Get(c.Id, o.Occupant.Value);
                        if (r == null) continue;
                        float v = r.Affinity.Value / 100f * b.RelationWeight; // mixSeating은 시설 갈래(16.5)가 생기면 곱한다
                        if (v == 0f) continue;
                        score += v;
                        factors.Add(new ScoreFactor(FactorKind.Relation, v > 0 ? "seat.near" : "seat.avoid", v, o.Occupant.Value.Value.ToString(),
                            new SourceRef(SourceType.Ledger, c.Id.Value, Social.RelationLedgerKey.Of(o.Occupant.Value.Value, 0))));
                    }
                    if (data != null)
                        foreach (var o in _seats) // 동기 항 (15.3 공식, 04 4.15 단계 11): 걱정 +, 앙금 −
                        {
                            if (o == s || !o.Occupant.HasValue || o.Occupant.Value == c.Id || !Neighbors(s, o)) continue;
                            var (bias, strongest) = AI.MotiveEffects.TargetBias(data, c, o.Occupant.Value);
                            if (bias == 0f || strongest == null) continue;
                            float mv = bias * b.MotiveWeight;
                            score += mv;
                            factors.Add(new ScoreFactor(FactorKind.Motive, mv > 0 ? "seat.near" : "seat.avoid", mv, o.Occupant.Value.Value.ToString(),
                                AI.MotiveEffects.SourceOf(c, strongest)));
                        }
                    if (mine != null && mine.Matches(s))
                    {
                        score += b.HabitBonus;
                        factors.Add(new ScoreFactor(FactorKind.Memory, "seat.habit", b.HabitBonus, s.Index.ToString()));
                    }
                    float mourn = MournPenalty(world, c, activity, s, b, now);
                    if (mourn > 0f)
                    {
                        score -= mourn;
                        factors.Add(new ScoreFactor(FactorKind.Memory, "seat.mourn", -mourn, s.Index.ToString()));
                    }
                }
                if (score > bestScore) { best = s; bestScore = score; bestFactors = factors; }
            }

            // 마찰: 내 단골 자리에 남이 앉아 있다 (15.3 단골 자리)
            if (mine != null)
                foreach (var s in _seats)
                {
                    if (!mine.Matches(s) || !s.Occupant.HasValue || s.Occupant.Value == c.Id) continue;
                    var r = world.Relations.Get(c.Id, s.Occupant.Value);
                    if (r == null || (r.Label != null && b.FriendLabels.Contains(r.Label))) break;
                    var other = world.Characters.Get(s.Occupant.Value);
                    var fact = world.Log.Record(now, LogType.Interaction, SeatTakenKind, 1, new[] { c.Id, s.Occupant.Value },
                        textKey: "log.seat.SeatTaken", textArgs: new[] { c.Name, other?.Name ?? "" });
                    r.AddAffinity(fact.Id, b.FrictionAffinity, now);
                    break;
                }

            if (best == null) return null;
            Release(c.Id);
            best.Occupant = c.Id;
            best.Holder = holder;
            if (social) HabitRecord(c.Id, activity, best, true).Uses++;
            return new SeatChoice(best, bestFactors);
        }

        /// <summary>떠난(활동 상태가 아닌) 단골 주인의 자리 감점. 주인의 친구 이상은 더 피한다.</summary>
        float MournPenalty(World world, Character c, string activity, Seat s, SeatsBalance b, long now)
        {
            float worst = 0f;
            long window = (long)b.MournDays * 24 * 60;
            foreach (var h in _habits)
            {
                if (h.Activity != activity || h.Who == c.Id || h.LeftTick < 0 || now - h.LeftTick >= window || h.Uses < b.HabitUses || !h.Matches(s)) continue;
                if (HabitOf(h.Who, activity, b.HabitUses) != h) continue;
                var r = world.Relations.Get(c.Id, h.Who);
                bool friend = r?.Label != null && b.FriendLabels.Contains(r.Label);
                worst = Math.Max(worst, friend ? b.MournPenaltyFriend : b.MournPenalty);
            }
            return worst;
        }

        /// <summary>이웃 자리: 같은 가구의 자리, 또는 자리 칸 사이 체비셰프 거리 1.</summary>
        public static bool Neighbors(Seat a, Seat b)
        {
            if (a.FurnitureIndex >= 0 && a.FurnitureIndex == b.FurnitureIndex) return true;
            return Math.Max(Math.Abs(a.Tile.X - b.Tile.X), Math.Abs(a.Tile.Y - b.Tile.Y)) <= 1;
        }

        /// <summary>그 가구(맵 가구 번호)의 이 장소·활동 자리 가운데 비었거나 who가 쥔 첫 자리(번호 순). 없으면 null.</summary>
        public Seat FreeOn(int furnitureIndex, string place, string activity, CharacterId who)
        {
            foreach (var s in _seats)
                if (s.FurnitureIndex == furnitureIndex && s.Serves(place, activity) && s.FreeFor(who)) return s;
            return null;
        }

        /// <summary>그 가구의 이 장소·활동 자리를 쥔다 (13.6 장터: 좌판 주인은 자기 노점 상인 자리). 없으면 null.</summary>
        public Seat ReserveOn(int furnitureIndex, string place, string activity, Character c, ActionState holder)
        {
            var seat = FreeOn(furnitureIndex, place, activity, c.Id);
            if (seat == null) return null;
            Release(c.Id);
            seat.Occupant = c.Id;
            seat.Holder = holder;
            return seat;
        }

        internal bool ReserveAt(string place, string activity, Tile tile, Character c, ActionState holder)
        {
            foreach (var seat in _seats)
            {
                if (seat.Tile != tile || !seat.Serves(place, activity) || seat.Occupant.HasValue || !seat.Allows(c.Id)) continue;
                seat.Occupant = c.Id;
                seat.Holder = holder;
                return true;
            }
            return false;
        }

        /// <summary>빈 자리 가운데 from에서 맨해튼 거리가 가장 가까운 것(같으면 번호 순)을 쥔다. 없으면 null.</summary>
        public Seat Reserve(string place, string activity, Character c, ActionState holder)
        {
            Seat best = null;
            int bestDist = int.MaxValue;
            foreach (var s in _seats)
            {
                if (!s.Serves(place, activity) || !s.FreeFor(c.Id)) continue;
                int d = Math.Abs(s.Tile.X - c.Position.X) + Math.Abs(s.Tile.Y - c.Position.Y);
                if (d < bestDist) { best = s; bestDist = d; }
            }
            if (best == null) return null;
            Release(c.Id);
            best.Occupant = c.Id;
            best.Holder = holder;
            return best;
        }

        /// <summary>놓아야 할 자리를 놓는다: 쥔 사람이 활동 중이 아니거나, 지금 행동이 그 자리를 쥔 행동이 아니거나, 끝났다.</summary>
        public void Sweep(CharacterRegistry characters) => Sweep(characters, -1);

        /// <summary>자리를 놓고, 떠난 단골 주인을 처음 본 틱을 단골 기록에 적는다 (15.3 단골 자리).</summary>
        public void Sweep(CharacterRegistry characters, long now)
        {
            if (now >= 0)
                foreach (var h in _habits)
                {
                    if (h.LeftTick >= 0) continue;
                    var owner = characters.Get(h.Who);
                    if (owner == null || owner.Status != CharacterStatus.Active) h.LeftTick = now;
                }
            foreach (var s in _seats)
            {
                if (!s.Occupant.HasValue) continue;
                var c = characters.Get(s.Occupant.Value);
                if (c == null || c.Status != CharacterStatus.Active || c.Action != s.Holder || s.Holder == null || s.Holder.Completed)
                {
                    s.Occupant = null;
                    s.Holder = null;
                }
            }
        }
    }

    /// <summary>고른 자리와 그 이유(결정 기록의 자리 요인, 15.3).</summary>
    public sealed class SeatChoice
    {
        public Seat Seat { get; }
        public IReadOnlyList<ScoreFactor> Factors { get; }
        public SeatChoice(Seat seat, IReadOnlyList<ScoreFactor> factors) { Seat = seat; Factors = factors; }
    }

    /// <summary>단골 셈 하나: 주민이 그 활동으로 그 장소·칸·가구의 자리를 쓴 횟수 (15.3 단골 자리).</summary>
    public sealed class SeatHabit
    {
        public CharacterId Who { get; }
        public string Activity { get; }
        public string Place { get; }
        public Tile Tile { get; }
        public string Furniture { get; }
        public int Uses { get; internal set; }
        /// <summary>주인이 떠난 것을 처음 본 틱. 아직이면 −1.</summary>
        public long LeftTick { get; internal set; } = -1;

        internal SeatHabit(CharacterId who, string activity, string place, Tile tile, string furniture)
        {
            Who = who; Activity = activity; Place = place; Tile = tile; Furniture = furniture;
        }

        public bool Matches(Seat s) => s.Place == Place && s.Tile == Tile && s.Furniture == Furniture;

        internal static int Compare(SeatHabit a, SeatHabit b)
        {
            int c = a.Who.Value.CompareTo(b.Who.Value);
            if (c != 0) return c;
            c = string.CompareOrdinal(a.Activity, b.Activity);
            if (c != 0) return c;
            c = a.Tile.Y.CompareTo(b.Tile.Y);
            if (c != 0) return c;
            c = a.Tile.X.CompareTo(b.Tile.X);
            if (c != 0) return c;
            c = string.CompareOrdinal(a.Place, b.Place);
            return c != 0 ? c : string.CompareOrdinal(a.Furniture, b.Furniture);
        }
    }
}
