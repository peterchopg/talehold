using System.Collections.Generic;
using Talehold.Data;

namespace Talehold.Sim.Fortress
{
    /// <summary>런에서 쓰는 요새 맵: 정의, 격자, 길찾기 (06 6.2, 08 8.4).</summary>
    public sealed class FortressMap
    {
        public MapDef Def { get; }
        public WalkableGrid Grid => Def.Grid;
        public Pathfinder Pathfinder { get; }
        /// <summary>가구의 자리와 예약 (15.3).</summary>
        public SeatMap Seats { get; }
        /// <summary>시설의 지금 레벨 (16.5 단계 4).</summary>
        public FacilityLevels Facilities { get; }

        readonly bool[] _inside;

        public FortressMap(MapDef def, IReadOnlyList<FurnitureDef> furniture = null, IReadOnlyList<FacilityDef> facilities = null)
        {
            Def = def;
            Pathfinder = new Pathfinder(def.Grid);
            Seats = new SeatMap(def, furniture);
            Facilities = new FacilityLevels(facilities);
            // 성 안 = 성문 통로를 막고 성채에서 걸어서 닿는 칸 (06 6.2).
            var passage = new List<Tile>();
            foreach (var p in def.GatePassage) passage.Add(Tile.From(p));
            _inside = def.Keep.Area.Count > 0 ? def.Grid.Reachable(Tile.From(def.Keep.Area[0]), passage) : new bool[def.Grid.Width * def.Grid.Height];
        }

        public Tile Spawn => Tile.From(Def.Spawn);

        /// <summary>성 안 칸인가 (성문 통로 자체는 성 안이 아니다).</summary>
        public bool IsInside(Tile t) => Grid.InBounds(t) && _inside[Grid.Index(t)];

        /// <summary>from부터 너비 우선(이웃 순서 고정)으로 찾은 걸을 수 있는 칸 count개. 런 시작 배치에 쓴다.</summary>
        public List<Tile> NearbyWalkable(Tile from, int count)
        {
            var result = new List<Tile>();
            if (count <= 0 || !Grid.IsWalkable(from)) return result;

            var seen = new bool[Grid.Width * Grid.Height];
            var queue = new Queue<Tile>();
            seen[Grid.Index(from)] = true;
            queue.Enqueue(from);
            while (queue.Count > 0 && result.Count < count)
            {
                var t = queue.Dequeue();
                result.Add(t);
                for (int dir = 0; dir < WalkableGrid.Directions.Count; dir++)
                {
                    if (!Grid.CanStep(t, dir)) continue;
                    var d = WalkableGrid.Directions[dir];
                    var n = new Tile(t.X + d.X, t.Y + d.Y);
                    if (seen[Grid.Index(n)]) continue;
                    seen[Grid.Index(n)] = true;
                    queue.Enqueue(n);
                }
            }
            return result;
        }
    }
}
