using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;

namespace Talehold.Sim.Run
{
    /// <summary>시드별 후보를 확정하고, 저장된 좌표로 같은 이동 격자를 복원한다 (19.5).</summary>
    public static class RegionalTerrain
    {
        public const string OldGrowthId = "old_growth";

        public static IReadOnlyList<string> Available(GameData data, string mapId, string campaignId = null)
        {
            bool supportsForest = Supports(data.OldGrowth?.Map, data.OldGrowth?.Campaigns, mapId, campaignId);
            var config = data.Terrains;
            if (Supports(config?.Map, config?.Campaigns, mapId, campaignId))
                return config.Choices.Where(id => id != OldGrowthId || supportsForest).ToArray();
            return supportsForest ? new[] { OldGrowthId } : Array.Empty<string>();
        }

        public static string Choose(GameData data, ulong seed, string mapId, string campaignId = null)
        {
            var choices = Available(data, mapId, campaignId);
            return choices.Count == 0 ? null : choices[new Rng(seed)[RngStream.Generation].NextInt(choices.Count)];
        }

        static bool Supports(string configuredMap, List<string> campaigns, string map, string campaign) =>
            configuredMap != null && configuredMap == map && (campaign == null || campaigns?.Contains(campaign) == true);

        internal static FortressMap Create(World world, GameData data, MapDef source, string campaign, RunOptions options)
        {
            if (options?.SavedTerrain is { } saved) return Build(data, source, options, saved);
            if (options?.TerrainId == null || options.TerrainId == OldGrowthId) return null;
            var config = data.Terrains;
            var region = config?.Regions.FirstOrDefault(r => r.Id == options.TerrainId);
            if (region == null || !Supports(config.Map, config.Campaigns, source.Id, campaign))
                throw new InvalidDataException($"'{options.TerrainId}' 지형은 '{source.Id}' 맵에 사용할 수 없습니다");

            var snapshot = world.Rng[RngStream.Generation].Snapshot;
            var rng = Pcg32.FromSnapshot(snapshot.State, snapshot.Increment);
            var candidates = region.Variants.Where(v => v.Id != region.Fallback).ToArray();
            // 기본 배치도 유효 후보로 뽑힐 수 있고, 다른 후보가 모두 실패할 때 다시 검사한다.
            int first = rng.NextInt(region.Variants.Count);
            if (first == candidates.Length)
            {
                var defaultTrial = TryBuild(region.Variants.Single(v => v.Id == region.Fallback));
                if (defaultTrial != null) return defaultTrial;
            }
            for (int i = 0; i < candidates.Length; i++)
            {
                var trial = TryBuild(candidates[(first + i) % candidates.Length]);
                if (trial != null) return trial;
            }

            var fallback = region.Variants.Single(v => v.Id == region.Fallback);
            return Build(data, source, options, Resolve(source, config, region, fallback));

            FortressMap TryBuild(RegionalTerrainVariantDef candidate)
            {
                try { return Build(data, source, options, Resolve(source, config, region, candidate)); }
                catch (InvalidDataException) { return null; }
            }
        }

        static RegionalTerrainLayoutDef Resolve(MapDef source, RegionalTerrainsDef config, RegionalTerrainDef region,
            RegionalTerrainVariantDef variant)
        {
            var old = source.BaseGrid ?? source.Grid;
            if (region.Size?.Length != 2 || region.Size[0] < old.Width || region.Size[1] < old.Height)
                throw new InvalidDataException($"{region.Id} 지형 격자가 기존 맵보다 작습니다");
            int width = region.Size[0], height = region.Size[1];
            var land = new bool[width * height];
            for (int i = 0; i < land.Length; i++)
            {
                var tile = new Tile(i % width, i / width);
                land[i] = !old.InBounds(tile) || old.IsWalkable(tile);
            }
            foreach (var tile in Rectangles(variant.OpenWall, width, height)) land[tile.Y * width + tile.X] = true;
            foreach (var tile in Rectangles(variant.Wall, width, height)) land[tile.Y * width + tile.X] = false;

            var walls = Enumerable.Range(0, land.Length).Where(i => !land[i]).Select(i => new[] { i % width, i / width }).ToList();
            var layers = variant.Layers ?? throw new InvalidDataException("자연 지형 층이 없습니다");
            var cover = new RegionalTerrainLayerDef[land.Length];
            foreach (var layer in layers)
            {
                if (layer == null || string.IsNullOrEmpty(layer.Kind) || float.IsNaN(layer.Height) || float.IsInfinity(layer.Height))
                    throw new InvalidDataException("자연 지형 층의 종류 또는 높이가 잘못되었습니다");
                foreach (var tile in Rectangles(layer.Rectangles, width, height))
                {
                    int index = tile.Y * width + tile.X;
                    if (!land[index]) throw new InvalidDataException("자연 지형이 성벽과 겹칩니다");
                    cover[index] = layer;
                }
            }
            var features = new Dictionary<RegionalTerrainLayerDef, RegionalTerrainFeatureDef>();
            foreach (var layer in layers)
                features.Add(layer, new RegionalTerrainFeatureDef { Kind = layer.Kind, Walkable = layer.Walkable, Height = layer.Height });
            for (int i = 0; i < land.Length; i++)
            {
                var layer = cover[i];
                if (layer == null) continue;
                land[i] = layer.Walkable;
                features[layer].Tiles.Add(new[] { i % width, i / width });
            }
            var grid = new WalkableGrid(width, height, land);
            var sites = variant.Sites ?? throw new InvalidDataException("지역 작업터가 없습니다");
            if (sites.Any(s => s?.Resources == null)) throw new InvalidDataException("지역 자원 좌표가 없습니다");
            var siteRocks = sites.Where(s => s.ResourceKind == MapScenery.RockKind).SelectMany(s => s.Resources);
            var rocks = source.RockTiles.Concat(siteRocks).Select(Read).Distinct().Where(grid.IsWalkable).Select(Point).ToList();
            return new RegionalTerrainLayoutDef
            {
                Version = RegionalTerrainLayoutDef.CurrentVersion,
                Id = region.Id,
                Variant = variant.Id,
                Size = region.Size.ToArray(),
                Walkable = grid.Encode(),
                TrailClearRadius = config.TrailClearRadius,
                BuiltFacilities = config.BuiltFacilities.ToList(),
                FoodSources = config.FoodSources.ToList(),
                Walls = walls,
                Trails = (variant.Trails ?? throw new InvalidDataException("지역 작업로가 없습니다"))
                    .Select(t => Expand(t, grid).Select(Point).ToList()).ToList(),
                Sites = sites.Select(s => new RegionalTerrainSiteDef
                {
                    Id = s.Id, Access = Point(Read(s.Access)), ResourceKind = s.ResourceKind, ResourceFeature = s.ResourceFeature,
                    Resources = s.Resources.Select(p => Point(Read(p))).ToList(),
                }).ToList(),
                Features = layers.Select(l => features[l]).Where(f => f.Tiles.Count > 0).ToList(),
                Rocks = rocks,
                SouthApproach = variant.SouthApproach?.Select(p => Point(Read(p))).ToList(),
                ClosureFeature = region.ClosureFeature,
                AlternateFeature = region.AlternateFeature,
            };
        }

        static FortressMap Build(GameData data, MapDef source, RunOptions options, RegionalTerrainLayoutDef layout)
        {
            if (layout.Version != RegionalTerrainLayoutDef.CurrentVersion || layout.Size?.Length != 2 ||
                string.IsNullOrEmpty(layout.Id) || string.IsNullOrEmpty(layout.Variant))
                throw new InvalidDataException("확정 지형의 버전·종류·크기가 잘못되었습니다");

            var map = source.CloneForRun();
            var facilities = data.FacilitiesOf(map.Id);
            map.Terrain = layout;
            map.Size = layout.Size;
            map.Walkable = layout.Walkable;
            map.BaseGrid = WalkableGrid.Decode(map.Size[0], map.Size[1], map.Walkable);
            map.RockTiles = layout.Rocks;
            ValidateCoordinates(map.BaseGrid, layout);
            map.Approaches = new Dictionary<string, List<int[]>>(map.Approaches, StringComparer.Ordinal) { ["south"] = layout.SouthApproach };

            var gate = map.GatePassage.Select(Read).ToArray();
            var baseGrid = map.BaseGrid;
            var inside = baseGrid.Reachable(Read(map.Keep.Area[0]), gate);
            foreach (var facility in facilities.Where(f => f.PlotValid))
                if (Rectangles(new[] { facility.Plot }, baseGrid.Width, baseGrid.Height)
                    .Any(t => !baseGrid.IsWalkable(t) || !inside[baseGrid.Index(t)] || gate.Contains(t)))
                    throw new InvalidDataException($"{facility.Id} 부지가 성 밖 또는 자연 장벽에 놓입니다");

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
            ValidateRoutes(result, layout, gate, data.Balance.Movement);
            return result;
        }

        static void ValidateCoordinates(WalkableGrid grid, RegionalTerrainLayoutDef layout)
        {
            if (layout.Walls?.Count is null or 0 || layout.Features?.Count is null or 0 || layout.Sites?.Count is null or 0 ||
                layout.Trails?.Count is null or 0 || layout.BuiltFacilities == null || layout.Rocks == null ||
                layout.FoodSources?.Distinct(StringComparer.Ordinal).Count() != 2 || layout.TrailClearRadius < 0 ||
                layout.TrailClearRadius > Math.Min(grid.Width, grid.Height))
                throw new InvalidDataException("확정 지형에 성벽·자연 지형·작업터·길·식량 원천이 필요합니다");

            var walls = new HashSet<Tile>();
            foreach (var wall in layout.Walls.Select(Read))
                if (!grid.InBounds(wall) || grid.IsWalkable(wall) || !walls.Add(wall))
                    throw new InvalidDataException("성벽 좌표가 통행 격자와 다릅니다");
            var features = new Dictionary<Tile, string>();
            int blocked = walls.Count;
            foreach (var feature in layout.Features)
            {
                if (feature?.Tiles?.Count is null or 0 || string.IsNullOrEmpty(feature.Kind) ||
                    float.IsNaN(feature.Height) || float.IsInfinity(feature.Height))
                    throw new InvalidDataException("자연 지형 칸의 종류 또는 높이가 잘못되었습니다");
                foreach (var tile in feature.Tiles.Select(Read))
                    if (!grid.InBounds(tile) || grid.IsWalkable(tile) != feature.Walkable || walls.Contains(tile) ||
                        !features.TryAdd(tile, feature.Kind))
                        throw new InvalidDataException("자연 지형 좌표가 통행 격자와 다릅니다");
                if (!feature.Walkable) blocked += feature.Tiles.Count;
            }
            if (Enumerable.Range(0, grid.Width * grid.Height).Count(i => !grid.IsWalkable(grid.At(i))) != blocked)
                throw new InvalidDataException("통행 격자의 자연 지형 또는 성벽 좌표가 누락되었습니다");

            var siteIds = new HashSet<string>(StringComparer.Ordinal);
            var resources = new HashSet<Tile>();
            foreach (var site in layout.Sites)
            {
                if (string.IsNullOrEmpty(site?.Id) || !siteIds.Add(site.Id) || string.IsNullOrEmpty(site.ResourceKind) ||
                    !grid.IsWalkable(Read(site.Access)) || site.Resources?.Count is null or 0)
                    throw new InvalidDataException("작업터의 종류·접근·자원 좌표가 잘못되었습니다");
                foreach (var tile in site.Resources.Select(Read))
                    if (!resources.Add(tile) || (site.ResourceFeature == null ? !grid.IsWalkable(tile) :
                        !features.TryGetValue(tile, out string kind) || kind != site.ResourceFeature))
                        throw new InvalidDataException($"{site.Id} 작업터의 자원 좌표와 자연 지형이 맞지 않습니다");
                if (site.ResourceFeature != null && !Neighbors(Read(site.Access)).Any(t =>
                    features.TryGetValue(t, out string kind) && kind == site.ResourceFeature))
                    throw new InvalidDataException($"{site.Id} 작업터가 자원 지형에 닿지 않습니다");
            }
            if (layout.Rocks.Any(p => !grid.IsWalkable(Read(p))))
                throw new InvalidDataException("석재가 땅 위에 있지 않습니다");
        }

        static void ValidateRoutes(FortressMap map, RegionalTerrainLayoutDef layout, Tile[] gate, MovementBalance movement)
        {
            var grid = map.Grid;
            var store = map.Facilities.All.Select(f => f.Def.Level(f.Level)?.Store).FirstOrDefault(p => p?.Length == 2);
            if (store == null || !map.IsInside(Read(store)) || !grid.IsWalkable(Read(store)) || gate.Length == 0 || gate.Any(t => !grid.IsWalkable(t)))
                throw new InvalidDataException("창고 또는 성문에 접근할 수 없습니다");
            var drop = Read(store);
            var reachable = grid.Reachable(drop);
            bool Reached(Tile t) => grid.InBounds(t) && reachable[grid.Index(t)];
            bool Exterior(Tile t) => grid.InBounds(t) && !map.IsInside(t) && !gate.Contains(t);
            if (layout.Trails.SelectMany(trail => Expand(trail, grid)).Any(t => !Reached(t) || (!Exterior(t) && !gate.Contains(t))))
                throw new InvalidDataException("지역 작업로가 성문을 통해 이어지지 않습니다");
            var approach = Expand(layout.SouthApproach, grid, allowSouthEntry: true).ToList();
            if (approach.Count == 0 || approach.Any(t => !Exterior(t) || !Reached(t)))
                throw new InvalidDataException("남쪽 적 접근로가 지역 자연 지형과 겹칩니다");
            foreach (var id in layout.FoodSources)
            {
                var facility = map.Facilities.Find(id);
                var level = facility?.Def.Level(facility.Level);
                var food = level?.Pile?.Pos ?? level?.Dropoff;
                if (food?.Length != 2 || !map.IsInside(Read(food)) || !Reached(Read(food)))
                    throw new InvalidDataException($"{id} 식량 원천을 이용할 수 없습니다");
            }
            var primary = Read(layout.Sites[0].Access);
            float steps = float.MaxValue;
            foreach (var site in layout.Sites)
            {
                var access = Read(site.Access);
                var route = map.Pathfinder.FindPath(drop, access);
                var back = map.Pathfinder.FindPath(access, drop);
                if (!Exterior(access) || route == null || back == null || !route.Any(gate.Contains) || !back.Any(gate.Contains))
                    throw new InvalidDataException($"{site.Id} 작업터와 창고 사이를 왕복할 수 없습니다");
                foreach (var tile in site.Resources.Select(Read))
                {
                    if (!Exterior(tile) || (!Reached(tile) && !Neighbors(tile).Any(t => Exterior(t) && Reached(t))) ||
                        ((site.ResourceKind == MapScenery.RockKind || site.ResourceKind == MapScenery.TreeKind) && map.ResourceAt(tile) != site.ResourceKind))
                        throw new InvalidDataException($"{site.Id} 작업터의 자원에 접근할 수 없습니다");
                }
                var previous = drop;
                float length = 0f;
                foreach (var tile in route)
                {
                    length += tile.X != previous.X && tile.Y != previous.Y ? movement.DiagonalStepLength : 1f;
                    previous = tile;
                }
                steps = Math.Min(steps, length);
            }
            if (steps > movement.LifeSpeedBase * (SimClock.MinutesPerDay / 2))
                throw new InvalidDataException("가장 가까운 작업터까지 반나절 안에 닿을 수 없습니다");

            if (layout.ClosureFeature == null && layout.AlternateFeature == null) return;
            var closed = new HashSet<Tile>(layout.Cells(layout.ClosureFeature));
            var high = new HashSet<Tile>(layout.Cells(layout.AlternateFeature));
            var alternate = new Pathfinder(grid.WithObstacles(closed));
            if (closed.Count == 0 || high.Count == 0 || approach.Any(closed.Contains) ||
                map.Pathfinder.FindPath(drop, primary)?.Any(closed.Contains) != true ||
                alternate.FindPath(drop, primary)?.Any(high.Contains) != true || alternate.FindPath(primary, drop)?.Any(high.Contains) != true)
                throw new InvalidDataException("가까운 건널목과 높은 우회로를 통해 먼 둔치를 왕복할 수 없습니다");
        }

        static IEnumerable<Tile> Rectangles(IEnumerable<int[]> rectangles, int width, int height)
        {
            if (rectangles == null) throw new InvalidDataException("지형 사각형이 없습니다");
            foreach (var rect in rectangles)
            {
                if (rect?.Length != 4 || rect[0] < 0 || rect[1] < 0 || rect[2] <= 0 || rect[3] <= 0 ||
                    rect[2] > width - rect[0] || rect[3] > height - rect[1])
                    throw new InvalidDataException("지형 사각형이 맵 밖에 있습니다");
                for (int y = rect[1]; y < rect[1] + rect[3]; y++)
                    for (int x = rect[0]; x < rect[0] + rect[2]; x++) yield return new Tile(x, y);
            }
        }

        static IEnumerable<Tile> Expand(IReadOnlyList<int[]> points, WalkableGrid grid, bool allowSouthEntry = false)
        {
            if (points?.Count is null or < 2) throw new InvalidDataException("길에 좌표가 두 개 이상 필요합니다");
            var current = Read(points[0]);
            if (allowSouthEntry && current.Y >= grid.Height) current = new Tile(current.X, grid.Height - 1);
            if (!grid.InBounds(current)) throw new InvalidDataException("길 좌표가 맵 밖에 있습니다");
            yield return current;
            foreach (var point in points.Skip(1))
            {
                var end = Read(point);
                if (!grid.InBounds(end)) throw new InvalidDataException("길 좌표가 맵 밖에 있습니다");
                if (current.X != end.X && current.Y != end.Y)
                    throw new InvalidDataException("길 좌표는 가로 또는 세로로 이어져야 합니다");
                int dx = Math.Sign(end.X - current.X), dy = Math.Sign(end.Y - current.Y);
                while (current != end)
                {
                    current = new Tile(current.X + dx, current.Y + dy);
                    yield return current;
                }
            }
        }

        static Tile Read(int[] point) => point?.Length == 2 ? Tile.From(point) : throw new InvalidDataException("지형 좌표는 [x, y]입니다");
        static int[] Point(Tile t) => new[] { t.X, t.Y };
        static IEnumerable<Tile> Neighbors(Tile t) => WalkableGrid.Directions.Take(WalkableGrid.StraightDirections)
            .Select(d => new Tile(t.X + d.X, t.Y + d.Y));
    }
}
