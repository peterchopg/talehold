using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;

namespace Talehold.Sim.Run
{
    /// <summary>고목림 후보를 실제 이동 격자에서 검사하고 확정한다 (19.5).</summary>
    static class OldGrowthTerrain
    {
        public static FortressMap Create(World world, GameData data, MapDef source, string campaign, RunOptions options)
        {
            if (options?.SavedOldGrowth is { } saved)
                return Build(data, source, options, saved);

            var config = data.OldGrowth;
            if ((options?.TerrainId != RegionalTerrain.OldGrowthId &&
                 (options?.TerrainId != null || options?.GenerateOldGrowth != true)) || config?.Map != source.Id ||
                (campaign != null && !config.Campaigns.Contains(campaign))) return null;

            // 같은 Generation 수열의 사본을 사용해 기존 주민·시작 지갑의 수열을 유지한다.
            var state = world.Rng[RngStream.Generation].Snapshot;
            var rng = Pcg32.FromSnapshot(state.State, state.Increment);
            var choices = config.Variants.Where(v => v.Id != config.Fallback).ToList();
            if (choices.Count > 0)
            {
                int first = rng.NextInt(choices.Count);
                for (int i = 0; i < choices.Count; i++)
                {
                    var variant = choices[(first + i) % choices.Count];
                    var near = Tile.From(config.WorkOffsets[rng.NextInt(config.WorkOffsets.Count)]);
                    var deep = Tile.From(config.WorkOffsets[rng.NextInt(config.WorkOffsets.Count)]);
                    var trial = TryBuild(data, source, options, config, variant, near, deep);
                    if (trial == null && (near != default || deep != default))
                        trial = TryBuild(data, source, options, config, variant);
                    if (trial != null) return trial;
                }
            }

            var fallback = config.Variants.FirstOrDefault(v => v.Id == config.Fallback);
            return (fallback == null ? null : TryBuild(data, source, options, config, fallback))
                ?? throw new InvalidDataException("고목림의 기본 배치를 사용할 수 없습니다");
        }

        static FortressMap TryBuild(GameData data, MapDef source, RunOptions options, OldGrowthDef config, OldGrowthVariantDef variant,
            Tile near = default, Tile deep = default)
        {
            try
            {
                return Build(data, source, options, Resolve(source, config, variant, near, deep));
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }

        static OldGrowthLayoutDef Resolve(MapDef source, OldGrowthDef config, OldGrowthVariantDef variant, Tile near, Tile deep)
        {
            var old = source.BaseGrid ?? source.Grid;
            if (config.Size?.Length != 2 || config.Size[0] < old.Width || config.Size[1] < old.Height)
                throw new InvalidDataException("고목림 격자가 기존 맵보다 작습니다");
            if (variant.OpenWall == null || variant.Wall == null || variant.Trail?.Count != 2 || variant.Areas?.Count != 2 ||
                variant.Areas.Any(a => a == null) || variant.Trail.Any(points => points == null || points.Count < 2))
                throw new InvalidDataException("고목림 성벽 또는 길이 없습니다");
            int width = config.Size[0], height = config.Size[1];
            var cells = new bool[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    cells[y * width + x] = x >= old.Width || y >= old.Height || old.IsWalkable(new Tile(x, y));
            SetRectangles(variant.OpenWall, true);
            SetRectangles(variant.Wall, false);

            var result = new OldGrowthLayoutDef
            {
                Version = OldGrowthLayoutDef.CurrentVersion,
                Variant = variant.Id,
                Size = config.Size.ToArray(),
                Walkable = new WalkableGrid(width, height, cells).Encode(),
                WorkClearRadius = config.WorkClearRadius,
                TrailClearRadius = config.TrailClearRadius,
                BuiltFacilities = config.BuiltFacilities.ToList(),
                FoodSources = config.FoodSources.ToList(),
                Trails = ExpandTrail(variant.Trail[0], near).Concat(ExpandTrail(variant.Trail[1], deep)).Distinct().Select(Point).ToList(),
                Herbs = ShiftPoints(variant.Herbs, near),
                Ridge = ShiftPoints(variant.Ridge, default),
                Areas = variant.Areas.Select((a, index) =>
                {
                    var offset = index == 0 ? near : deep;
                    return new OldGrowthWorkAreaDef
                    {
                        Id = a.Id,
                        Access = Point(Shift(ReadPoint(a.Access), offset)),
                        Trees = ShiftPoints(a.Trees, offset),
                    };
                }).ToList(),
            };
            for (int i = 0; i < cells.Length; i++)
                if (!cells[i]) result.Walls.Add(new[] { i % width, i / width });
            return result;

            IEnumerable<Tile> ExpandTrail(List<int[]> points, Tile offset)
            {
                var waypoints = points.Select(ReadPoint).ToArray();
                int last = waypoints.Length - 1;
                var end = waypoints[last];
                var turn = waypoints[last - 1];
                // 끝 구간이 향하는 방향을 유지해 마지막 꺾이는 점과 접근 칸을 옮긴다.
                if (end.X == turn.X) waypoints[last - 1] = new Tile(turn.X + offset.X, turn.Y);
                else if (end.Y == turn.Y) waypoints[last - 1] = new Tile(turn.X, turn.Y + offset.Y);
                waypoints[last] = Shift(end, offset);
                if (waypoints.Any(t => t.X < 0 || t.Y < 0 || t.X >= width || t.Y >= height))
                    throw new InvalidDataException("고목림 길이 맵 밖에 있습니다");
                return Trail(waypoints);
            }

            void SetRectangles(List<int[]> rectangles, bool walkable)
            {
                foreach (var r in rectangles)
                {
                    if (r?.Length != 4 || r[0] < 0 || r[1] < 0 || r[2] <= 0 || r[3] <= 0 ||
                        r[2] > width - r[0] || r[3] > height - r[1])
                        throw new InvalidDataException("고목림 성벽 영역이 맵 밖에 있습니다");
                    for (int y = r[1]; y < r[1] + r[3]; y++)
                        for (int x = r[0]; x < r[0] + r[2]; x++)
                            cells[y * width + x] = walkable;
                }
            }
        }

        static IEnumerable<Tile> Trail(IReadOnlyList<Tile> points)
        {
            Tile previous = points[0];
            yield return previous;
            foreach (var next in points.Skip(1))
            {
                if (next.X != previous.X && next.Y != previous.Y)
                    throw new InvalidDataException("고목림 길의 좌표는 가로 또는 세로로 이웃해야 합니다");
                var step = new Tile(Math.Sign(next.X - previous.X), Math.Sign(next.Y - previous.Y));
                while (previous != next)
                {
                    previous = new Tile(previous.X + step.X, previous.Y + step.Y);
                    yield return previous;
                }
            }
        }

        static FortressMap Build(GameData data, MapDef source, RunOptions options, OldGrowthLayoutDef layout)
        {
            if (layout.Version != OldGrowthLayoutDef.CurrentVersion || layout.Size?.Length != 2)
                throw new InvalidDataException("고목림 생성 버전 또는 격자 크기가 잘못됐습니다");

            var map = source.CloneForRun();
            var facilities = data.FacilitiesOf(map.Id);
            map.OldGrowth = layout;
            map.Size = layout.Size;
            map.Walkable = layout.Walkable;
            map.BaseGrid = WalkableGrid.Decode(map.Size[0], map.Size[1], map.Walkable);
            ValidatePoints(map.BaseGrid, layout);
            ValidateFacilityFootprints(map, facilities);
            map.RockTiles = map.RockTiles.Concat(layout.Ridge).ToList();
            var built = new HashSet<string>(layout.BuiltFacilities, StringComparer.Ordinal);
            built.UnionWith(options.PrebuiltFacilities ?? Array.Empty<string>());
            MapComposer.Compose(map, facilities, f => built.Contains(f.Id) ? Math.Max(1, f.StartLevel) : f.StartLevel);

            var result = new FortressMap(map, data.Furniture, facilities, data.Balance.PlaceholderArt);
            foreach (var entry in result.Facilities.All)
                if (built.Contains(entry.Def.Id) && entry.Level == 0)
                {
                    result.Facilities.SetLevel(entry, 1);
                    entry.Unlocked = true;
                }
            ValidatePaths(result, data.Balance.Movement);
            return result;
        }

        static void ValidatePoints(WalkableGrid grid, OldGrowthLayoutDef layout)
        {
            if (layout.Areas?.Count != 2 || layout.Areas.Any(a => a == null || string.IsNullOrEmpty(a.Id) || a.Trees?.Count is null or 0) ||
                layout.Areas[0].Id == layout.Areas[1].Id || layout.Walls == null || layout.Trails == null ||
                layout.Ridge == null || layout.Herbs?.Count is null or 0 || layout.BuiltFacilities == null ||
                layout.FoodSources?.Distinct(StringComparer.Ordinal).Count() != 2 ||
                layout.WorkClearRadius < 1 || layout.WorkClearRadius > Math.Min(grid.Width, grid.Height) ||
                layout.TrailClearRadius < 0 || layout.TrailClearRadius > layout.WorkClearRadius)
                throw new InvalidDataException("고목림 배치에 두 작업 구역과 약초가 필요합니다");

            var walls = new HashSet<Tile>();
            foreach (var point in layout.Walls)
                if (!walls.Add(ReadPoint(point)))
                    throw new InvalidDataException("고목림 성벽 좌표가 중복되었습니다");
            int wallCount = 0;
            for (int i = 0; i < grid.Width * grid.Height; i++)
            {
                var tile = grid.At(i);
                if (grid.IsWalkable(tile)) continue;
                wallCount++;
                if (!walls.Contains(tile)) throw new InvalidDataException("고목림 성벽과 통행 격자가 다릅니다");
            }
            if (wallCount != walls.Count) throw new InvalidDataException("고목림 성벽과 통행 격자가 다릅니다");

            var trees = new HashSet<Tile>();
            foreach (var point in layout.Areas.SelectMany(a => a.Trees))
                if (!trees.Add(ReadPoint(point)))
                    throw new InvalidDataException("서로 다른 고목림 나무가 한 칸에 있습니다");
            foreach (var point in layout.Trails.Concat(layout.Herbs).Concat(layout.Ridge)
                         .Concat(layout.Areas.Select(a => a.Access)).Concat(layout.Areas.SelectMany(a => a.Trees)))
                if (!grid.IsWalkable(ReadPoint(point)))
                    throw new InvalidDataException("고목림의 작업·접근 좌표가 성벽 또는 맵 밖에 있습니다");
        }

        static void ValidateFacilityFootprints(MapDef map, IReadOnlyList<FacilityDef> facilities)
        {
            var gate = map.GatePassage.Select(Tile.From).ToArray();
            var grid = map.BaseGrid;
            var inside = grid.Reachable(Tile.From(map.Keep.Area[0]), gate);
            foreach (var facility in facilities.Where(f => f.PlotValid))
            {
                var p = facility.Plot;
                for (int y = p[1]; y < p[1] + p[3]; y++)
                    for (int x = p[0]; x < p[0] + p[2]; x++)
                    {
                        var tile = new Tile(x, y);
                        if (!grid.InBounds(tile) || !inside[grid.Index(tile)])
                            throw new InvalidDataException($"고목림 성벽이 {facility.Id} 부지와 겹칩니다");
                    }
            }
        }

        static void ValidatePaths(FortressMap map, MovementBalance movement)
        {
            var layout = map.Def.OldGrowth;
            var gate = new HashSet<Tile>(map.Def.GatePassage.Select(Tile.From));
            var store = map.Facilities.All.Select(f => f.Def.Level(f.Level)?.Store).FirstOrDefault(p => p?.Length == 2);
            if (store == null || !map.IsInside(Tile.From(store)) || !map.Grid.IsWalkable(Tile.From(store)) || gate.Count == 0 ||
                gate.Any(t => !map.Grid.IsWalkable(t)))
                throw new InvalidDataException("고목림의 하역 칸이나 성문에 접근할 수 없습니다");
            var drop = Tile.From(store);
            var reachable = map.Grid.Reachable(drop);
            bool Accessible(Tile t) => map.Grid.InBounds(t) && reachable[map.Grid.Index(t)];
            bool Exterior(Tile t) => map.Grid.InBounds(t) && !map.IsInside(t) && !gate.Contains(t);
            if (layout.Trails.Select(Tile.From).Any(t => !Accessible(t) || (map.IsInside(t) && !gate.Contains(t))) ||
                layout.Herbs.Select(Tile.From).Any(t => !Exterior(t)))
                throw new InvalidDataException("고목림의 길 또는 약초가 성 밖의 통행 구역과 맞지 않습니다");
            if (!map.Def.Rocks.Any(t => Exterior(t) && Neighbors(t).Any(n => Exterior(n) && Accessible(n))))
                throw new InvalidDataException("고목림의 성 밖에서 석재에 접근할 수 없습니다");
            foreach (string id in layout.FoodSources)
            {
                var source = map.Facilities.Find(id);
                var level = source?.Def.Level(source.Level);
                var food = level?.Pile?.Pos ?? level?.Dropoff;
                if (food?.Length != 2 || !map.IsInside(Tile.From(food)) || !Accessible(Tile.From(food)))
                    throw new InvalidDataException($"고목림 식량 원천 {id}을 이용할 수 없습니다");
            }
            float nearest = float.MaxValue;
            foreach (var area in layout.Areas)
            {
                var access = Tile.From(area.Access);
                var trip = map.Pathfinder.FindPath(drop, access);
                var back = map.Pathfinder.FindPath(access, drop);
                if (!Exterior(access) || trip == null || back == null || !trip.Any(gate.Contains) || !back.Any(gate.Contains) ||
                    !area.Trees.Select(Tile.From).Any(t => Neighbors(t).Contains(access)) ||
                    area.Trees.Select(Tile.From).Any(t => !Exterior(t) || map.ResourceAt(t) != MapScenery.TreeKind ||
                        !Neighbors(t).Any(n => Exterior(n) && Accessible(n))))
                    throw new InvalidDataException("고목림 일터와 창고 사이를 왕복할 수 없습니다");
                float steps = 0f;
                var previous = drop;
                foreach (var tile in trip)
                {
                    steps += tile.X != previous.X && tile.Y != previous.Y ? movement.DiagonalStepLength : 1f;
                    previous = tile;
                }
                nearest = Math.Min(nearest, steps);
            }
            if (nearest > movement.LifeSpeedBase * (SimClock.MinutesPerDay / 2))
                throw new InvalidDataException("가장 가까운 고목림 일터까지 반나절 안에 닿을 수 없습니다");
        }

        static IEnumerable<Tile> Neighbors(Tile t) => WalkableGrid.Directions.Take(WalkableGrid.StraightDirections)
            .Select(d => new Tile(t.X + d.X, t.Y + d.Y));

        static Tile ReadPoint(int[] p) => p?.Length == 2 ? Tile.From(p) : throw new InvalidDataException("고목림 좌표는 [x, y]입니다");
        static int[] Point(Tile t) => new[] { t.X, t.Y };
        static Tile Shift(Tile tile, Tile offset) => new Tile(tile.X + offset.X, tile.Y + offset.Y);
        static List<int[]> ShiftPoints(List<int[]> points, Tile offset) => points?.Select(p => Point(Shift(ReadPoint(p), offset))).ToList();
    }
}
