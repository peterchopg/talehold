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

        public FortressMap(MapDef def)
        {
            Def = def;
            Pathfinder = new Pathfinder(def.Grid);
        }

        public Tile Spawn => Tile.From(Def.Spawn);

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
