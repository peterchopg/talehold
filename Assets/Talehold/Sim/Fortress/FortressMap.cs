using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Fortress
{
    public sealed class ClearSceneryCommand : Command
    {
        public Tile Tile { get; }
        public ClearSceneryCommand(Tile tile) => Tile = tile;

        internal static void Register(World world, EconomyDef economy)
        {
            world.Commands.Register<ClearSceneryCommand>((w, cmd) =>
            {
                if (w.Run.Phase != RunPhase.Life) return CommandResult.Reject("err.wrong_phase");
                if (w.TerrainWork?.InGallery(cmd.Tile) == true) return CommandResult.Reject("err.terrain_gallery");
                string kind = w.Map.ResourceAt(cmd.Tile);
                if (kind == null) return CommandResult.Reject("err.no_scenery");
                if (w.Outdoor != null && Economy.OutdoorGathering.IsExterior(w.Map, cmd.Tile))
                    return CommandResult.Reject("err.outdoor_order");
                int amount = economy.ClearingMaterial(kind);
                w.Map.ClearResource(cmd.Tile);
                w.Economy.Stockpile.Material += amount;
                w.Log.Record(w.Clock.Tick, LogType.Economy, "SceneryCleared", 2, null,
                    new[] { new CauseCandidate(w.CommandFact(cmd), CauseKind.Command, 1f) },
                    textKey: "log.scenery." + kind, textArgs: new[] { amount.ToString() });
                w.Raise(new SceneryCleared(cmd.Tile));
                return CommandResult.Ok();
            });
        }
    }

    public sealed class SceneryCleared : SimEvent
    {
        public Tile Tile { get; }
        public SceneryCleared(Tile tile) => Tile = tile;
    }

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

        WalkableGrid _dryGrid;
        IReadOnlyCollection<Tile> _waterObstacles;
        bool[] _inside;
        bool _ownDef;
        readonly IReadOnlyList<FurnitureDef> _furniture;
        /// <summary>가구 정의 (도구 걸이 찾기, 20.3 1b단계).</summary>
        public IReadOnlyList<FurnitureDef> FurnitureTypes => _furniture;
        readonly IReadOnlyList<MapScenery.Prop> _trees;
        readonly IReadOnlyList<Tile> _rocks;
        /// <summary>막을 후보 마당 소품 칸(solidKinds, y·x 순). 막기 검사를 통과한 것만 막는다 (15.3).</summary>
        IReadOnlyList<Tile> _solidProps;
        readonly PlaceholderArtBalance _scenery;
        /// <summary>울타리 변 (15 울타리): (칸, 직선 방향), 칸 순.</summary>
        IReadOnlyList<(Tile tile, int dir)> _fenceWalls;
        /// <summary>지금 막고 있는 마당 소품 칸.</summary>
        public IReadOnlyCollection<Tile> SolidProps => _solidPropsOn;
        readonly HashSet<Tile> _solidPropsOn = new HashSet<Tile>();
        readonly Dictionary<Tile, string> _resources = new Dictionary<Tile, string>();
        readonly HashSet<Tile> _cleared = new HashSet<Tile>();
        public IEnumerable<Tile> ClearedResources => _cleared;
        readonly HashSet<Tile> _solidTiles = new HashSet<Tile>();
        public bool IsSolid(Tile tile) => _solidTiles.Contains(tile);

        public FortressMap(MapDef def, IReadOnlyList<FurnitureDef> furniture = null,
            IReadOnlyList<FacilityDef> facilities = null, PlaceholderArtBalance scenery = null)
        {
            Def = scenery == null ? def : def.CloneForRun();
            _ownDef = scenery != null;
            Facilities = new FacilityLevels(facilities);
            _furniture = furniture;
            _scenery = scenery;
            var layout = scenery == null ? null : MapScenery.Analyze(def, scenery);
            _trees = Def.Trees ?? layout?.Props.Where(p => p.Kind == MapScenery.TreeKind).ToArray();
            UpdateScenery(layout);
            _rocks = def.RockTiles.Select(Tile.From).ToArray();
            RebuildNavigation();
            Seats = new SeatMap(Def, furniture);
            _inside = Inside(def);
        }

        void UpdateScenery(MapScenery.Layout layout)
        {
            var solidKinds = _scenery?.Props?.SolidKinds;
            _solidProps = layout == null || solidKinds == null || solidKinds.Count == 0 ? (IReadOnlyList<Tile>)System.Array.Empty<Tile>() :
                layout.Props.Where(p => solidKinds.Contains(p.Kind))
                    .Select(p => new Tile((int)System.Math.Round(p.X), (int)System.Math.Round(p.Y)))
                    .Distinct().OrderBy(t => t.Y).ThenBy(t => t.X).ToArray();
            var wallKinds = _scenery?.Props?.WallKinds;
            _fenceWalls = layout == null || wallKinds == null || wallKinds.Count == 0 ? (IReadOnlyList<(Tile, int)>)System.Array.Empty<(Tile, int)>() :
                layout.Props.Where(p => wallKinds.Contains(p.Kind) && p.Dir >= 0 && p.Dir < WalkableGrid.StraightDirections)
                    .Select(p => (new Tile((int)System.Math.Round(p.X), (int)System.Math.Round(p.Y)), p.Dir))
                    .Distinct().OrderBy(w => w.Item1.Y).ThenBy(w => w.Item1.X).ThenBy(w => w.Item2).ToArray();
        }

        void RebuildNavigation()
        {
            _solidTiles.Clear();
            _resources.Clear();
            if (_trees != null)
            {
                // Older saves can already own a building over one of the initial tree tiles.
                Def.Trees = _trees.Where(p => ResourceAvailable(p.Tile)).ToArray();
                foreach (var tree in Def.Trees) { _solidTiles.Add(tree.Tile); _resources[tree.Tile] = MapScenery.TreeKind; }
            }
            Def.Rocks = _rocks.Where(ResourceAvailable).ToArray();
            _solidTiles.UnionWith(Def.Rocks);
            foreach (var tile in Def.Rocks) _resources[tile] = MapScenery.RockKind;
            if (_furniture != null)
                foreach (var p in Def.Furniture)
                {
                    var type = _furniture.FirstOrDefault(f => f.Id == p.Type);
                    if (p.Pos?.Length == 2 && type != null &&
                        !type.Seats.Any(s => s.Offset[0] == 0 && s.Offset[1] == 0))
                        _solidTiles.Add(Tile.From(p.Pos));
                }
            BlockSolidProps();
            var grid = _solidTiles.Count == 0 && _construction.Count == 0 ? Def.Grid :
                Def.Grid.WithObstacles(_solidTiles.Concat(_construction));
            _dryGrid = RaiseFences(grid);
            ApplyWaterObstacles();
        }

        internal void SetWaterObstacles(IReadOnlyCollection<Tile> blocked)
        {
            _waterObstacles = blocked;
            ApplyWaterObstacles();
        }

        void ApplyWaterObstacles()
        {
            Grid = _waterObstacles == null ? _dryGrid : _dryGrid.WithObstacles(_waterObstacles);
            Pathfinder = new Pathfinder(Grid);
        }

        /// <summary>
        /// 마당 소품 막기 (15.3): 칸 순으로, 막아도 성 안 시작 칸에서 닿는 칸 수가 그 칸 하나만큼만 주는 소품만 막는다.
        /// 자리 칸·가구 칸·이미 막힌 칸 위의 소품은 건너뛴다.
        /// </summary>
        void BlockSolidProps()
        {
            _solidPropsOn.Clear();
            if (_solidProps.Count == 0) return;
            var keep = new HashSet<Tile>();
            if (_furniture != null)
                foreach (var p in Def.Furniture)
                {
                    if (p.Pos?.Length != 2) continue;
                    var t = Tile.From(p.Pos);
                    keep.Add(t);
                    var type = _furniture.FirstOrDefault(f => f.Id == p.Type);
                    if (type != null) foreach (var s in type.Seats) keep.Add(s.TileAt(p.Pos, p.Flip));
                }
            foreach (var kv in Def.Workplaces) foreach (var w in kv.Value) keep.Add(Tile.From(w));
            var blocked = new HashSet<Tile>(_solidTiles);
            blocked.UnionWith(_construction);
            var grid = Def.Grid.WithObstacles(blocked);
            var start = NearestWalkableOn(grid, Spawn);
            if (!start.HasValue) return;
            var cur = grid.Reachable(start.Value, null);
            int reach = Count(cur);
            foreach (var t in _solidProps)
            {
                if (keep.Contains(t) || !grid.InBounds(t) || !grid.IsWalkable(t) || t == start.Value) continue;
                var trial = grid.WithObstacles(new[] { t });
                var r = trial.Reachable(start.Value, null);
                int n = Count(r);
                if (n != reach - (cur[grid.Index(t)] ? 1 : 0)) continue; // 막으면 다른 칸이 끊긴다
                grid = trial;
                cur = r;
                reach = n;
                _solidPropsOn.Add(t);
                _solidTiles.Add(t);
            }
        }

        /// <summary>
        /// 울타리 변을 칸 순으로 벽으로 세운다(15 울타리). 세우면 성 안 시작 칸에서 닿는 칸 수가 줄어드는 변은 세우지 않고
        /// 입구로 남긴다(Def.OpenFences, View가 그리지 않는다).
        /// </summary>
        WalkableGrid RaiseFences(WalkableGrid grid)
        {
            Def.OpenFences ??= new HashSet<(int x, int y, int dir)>();
            Def.OpenFences.Clear();
            if (_fenceWalls == null || _fenceWalls.Count == 0) return grid;
            var start = NearestWalkableOn(grid, Spawn);
            if (!start.HasValue) return grid;
            int reach = Count(grid.Reachable(start.Value, null));
            foreach (var w in _fenceWalls)
            {
                var trial = grid.WithWalls(new[] { w });
                int n = Count(trial.Reachable(start.Value, null));
                if (n < reach) { Def.OpenFences.Add((w.tile.X, w.tile.Y, w.dir)); continue; } // 막으면 다른 칸이 끊긴다: 입구
                grid = trial;
            }
            return grid;
        }

        static int Count(bool[] cells)
        {
            int n = 0;
            foreach (var c in cells) if (c) n++;
            return n;
        }

        static Tile? NearestWalkableOn(WalkableGrid grid, Tile from)
        {
            int max = System.Math.Max(grid.Width, grid.Height);
            for (int r = 0; r <= max; r++)
                for (int y = from.Y - r; y <= from.Y + r; y++)
                    for (int x = from.X - r; x <= from.X + r; x++)
                    {
                        if (System.Math.Max(System.Math.Abs(x - from.X), System.Math.Abs(y - from.Y)) != r) continue;
                        var t = new Tile(x, y);
                        if (grid.InBounds(t) && grid.IsWalkable(t)) return t;
                    }
            return null;
        }

        bool ResourceAvailable(Tile tile) => !_cleared.Contains(tile) && Def.Buildings.All(b => !b.Contains(tile));

        public string ResourceAt(Tile tile)
        {
            return Grid.InBounds(tile) && _resources.TryGetValue(tile, out var kind) ? kind : null;
        }

        internal void ClearResource(Tile tile)
        {
            _cleared.Add(tile);
            RebuildNavigation();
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
            MapComposer.Compose(Def, Facilities.Defs, Facilities.LevelOf,
                f => Facilities.Find(f.Id).Offset, f => Facilities.Pending(f.Id)?.IsMove == true);
            if (_scenery != null) UpdateScenery(MapScenery.Analyze(Def, _scenery));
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
            foreach (var site in Facilities.Queue)
                foreach (var t in ConstructionSite.BlockedTiles(site, Facilities.Find(site.Def.Id)))
                    if (grid.IsWalkable(t)) _construction.Add(t);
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
