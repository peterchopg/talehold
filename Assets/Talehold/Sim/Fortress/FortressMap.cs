using System.Collections.Generic;
using System.Linq;
using Talehold.Data;

namespace Talehold.Sim.Fortress
{
    /// <summary>런에서 쓰는 요새 맵: 정의, 격자, 길찾기 (06 6.2, 08 8.4).</summary>
    public sealed class FortressMap
    {
        /// <summary>맵 정의. 처음 완공 때 런 전용 사본으로 바뀐다(데이터의 맵은 바꾸지 않는다, 16.6 단계 5).</summary>
        public MapDef Def { get; private set; }
        public WalkableGrid Grid { get; private set; }
        public Pathfinder Pathfinder { get; private set; }
        /// <summary>가구의 자리와 예약 (15.3).</summary>
        public SeatMap Seats { get; }
        /// <summary>시설의 지금 레벨 (16.5 단계 4).</summary>
        public FacilityLevels Facilities { get; }
        /// <summary>공사 칸: 공사 줄의 시설이 새로 늘어날 벽 칸. 막혀 있다 (16.6 단계 9b).</summary>
        public IReadOnlyList<Tile> ConstructionTiles => _construction;
        readonly List<Tile> _construction = new List<Tile>();

        bool[] _inside;
        bool _ownDef;
        readonly IReadOnlyList<FurnitureDef> _furniture;
        readonly IReadOnlyList<MapScenery.Prop> _trees;
        readonly HashSet<Tile> _solidTiles = new HashSet<Tile>();
        public bool IsSolid(Tile tile) => _solidTiles.Contains(tile);

        public FortressMap(MapDef def, IReadOnlyList<FurnitureDef> furniture = null,
            IReadOnlyList<FacilityDef> facilities = null, PlaceholderArtBalance scenery = null)
        {
            Def = scenery == null ? def : def.CloneForRun();
            _ownDef = scenery != null;
            Facilities = new FacilityLevels(facilities);
            _furniture = furniture;
            _trees = Def.Trees ?? (scenery == null ? null :
                MapScenery.Analyze(def, scenery).Props.Where(p => p.Kind == "tree").ToArray());
            RebuildNavigation();
            Seats = new SeatMap(Def, furniture);
            _inside = Inside(def);
        }

        void RebuildNavigation()
        {
            _solidTiles.Clear();
            if (_trees != null)
            {
                // Older saves can already own a building over one of the initial tree tiles.
                Def.Trees = _trees.Where(p => Def.Buildings.All(b => !b.Contains(p.Tile))).ToArray();
                foreach (var tree in Def.Trees) _solidTiles.Add(tree.Tile);
            }
            if (_furniture != null)
                foreach (var p in Def.Furniture)
                {
                    var type = _furniture.FirstOrDefault(f => f.Id == p.Type);
                    if (p.Pos?.Length == 2 && type != null &&
                        !type.Seats.Any(s => s.Offset[0] == 0 && s.Offset[1] == 0))
                        _solidTiles.Add(Tile.From(p.Pos));
                }
            Grid = _solidTiles.Count == 0 ? Def.Grid : Def.Grid.WithObstacles(_solidTiles);
            Pathfinder = new Pathfinder(Grid);
        }

        /// <summary>성 안 = 성문 통로를 막고 성채에서 걸어서 닿는 칸 (06 6.2).</summary>
        static bool[] Inside(MapDef def)
        {
            var passage = new List<Tile>();
            foreach (var p in def.GatePassage) passage.Add(Tile.From(p));
            return def.Keep.Area.Count > 0 ? def.Grid.Reachable(Tile.From(def.Keep.Area[0]), passage) : new bool[def.Grid.Width * def.Grid.Height];
        }

        /// <summary>
        /// 지금 시설 레벨로 맵을 다시 합친다 (16.9 ②~④): 건물·가구, 걸을 칸, 길찾기, 성 안 칸, 자리.
        /// 돌려주는 것은 쥔 자리를 잃은 주민.
        /// </summary>
        public List<Core.CharacterId> Recompose()
        {
            if (!_ownDef) { Def = Def.CloneForRun(); _ownDef = true; }
            MapComposer.Compose(Def, Facilities.Defs, Facilities.LevelOf);
            BlockConstruction();
            RebuildNavigation();
            _inside = Inside(Def);
            return Seats.Rebuild(Def, _furniture);
        }

        /// <summary>공사 줄의 공사 칸을 걸을 수 없게 한다 (16.6-5, 단계 9b). 공사 줄 순서, 칸은 y·x 순.</summary>
        void BlockConstruction()
        {
            _construction.Clear();
            var grid = Def.Grid;
            var cells = new bool[grid.Width * grid.Height];
            bool any = false;
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                    cells[y * grid.Width + x] = grid.IsWalkable(new Tile(x, y));
            foreach (var site in Facilities.Queue)
                foreach (var t in ConstructionSite.BlockedTiles(site, Facilities.Find(site.Def.Id)?.Level ?? 0))
                {
                    if (!grid.IsWalkable(t)) continue;
                    cells[grid.Index(t)] = false;
                    _construction.Add(t);
                    any = true;
                }
            if (any) Def.Grid = new WalkableGrid(grid.Width, grid.Height, cells);
        }

        /// <summary>from에서 가장 가까운 걸을 칸 (체비셰프 거리 순, 같으면 y·x 순). 없으면 null.</summary>
        public Tile? NearestWalkable(Tile from, System.Predicate<Tile> available = null)
        {
            int max = System.Math.Max(Grid.Width, Grid.Height);
            for (int r = 0; r <= max; r++)
                for (int y = from.Y - r; y <= from.Y + r; y++)
                    for (int x = from.X - r; x <= from.X + r; x++)
                    {
                        if (System.Math.Max(System.Math.Abs(x - from.X), System.Math.Abs(y - from.Y)) != r) continue;
                        var t = new Tile(x, y);
                        if (Grid.IsWalkable(t) && (available == null || available(t))) return t;
                    }
            return null;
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
