using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;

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
        public IReadOnlyList<string> Activities { get; }

        public CharacterId? Occupant { get; internal set; }
        /// <summary>이 자리를 쥔 행동. 쥔 사람의 지금 행동이 이것이 아니면 놓는다.</summary>
        internal ActionState Holder { get; set; }

        internal Seat(int index, string place, Tile tile, Tile facing, string furniture, IReadOnlyList<string> activities)
        {
            Index = index;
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

        public SeatMap(MapDef map, IReadOnlyList<FurnitureDef> furniture) => Build(map, furniture);

        /// <summary>
        /// 맵이 바뀐 뒤 자리 목록을 다시 짓는다 (16.9 ④). 같은 장소·칸·가구의 자리가 있으면 쥔 사람이 그대로 쥐고,
        /// 없으면 놓는다. 돌려주는 것은 자리를 잃은 사람.
        /// </summary>
        public List<CharacterId> Rebuild(MapDef map, IReadOnlyList<FurnitureDef> furniture)
        {
            var held = new List<Seat>();
            foreach (var s in _seats) if (s.Occupant.HasValue) held.Add(s);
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
            return lost;
        }

        void Build(MapDef map, IReadOnlyList<FurnitureDef> furniture)
        {
            if (map?.Furniture == null || furniture == null) return;
            foreach (var p in map.Furniture)
            {
                FurnitureDef def = null;
                for (int i = 0; i < furniture.Count; i++) if (furniture[i].Id == p.Type) { def = furniture[i]; break; }
                if (def == null || p.Pos == null) continue;
                foreach (var s in def.Seats)
                {
                    var tile = new Tile(p.Pos[0] + s.Offset[0], p.Pos[1] + s.Offset[1]);
                    _seats.Add(new Seat(_seats.Count, p.Place, tile, Facings.Step(s.Facing), def.Id, def.Activities));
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
        public bool AnyFree(string place, string activity, CharacterId who)
        {
            foreach (var s in _seats)
                if (s.Serves(place, activity) && (!s.Occupant.HasValue || s.Occupant.Value == who)) return true;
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

        internal bool ReserveAt(string place, string activity, Tile tile, Character c, ActionState holder)
        {
            foreach (var seat in _seats)
            {
                if (seat.Tile != tile || !seat.Serves(place, activity) || seat.Occupant.HasValue) continue;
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
                if (!s.Serves(place, activity) || s.Occupant.HasValue && s.Occupant.Value != c.Id) continue;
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
        public void Sweep(CharacterRegistry characters)
        {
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
}
