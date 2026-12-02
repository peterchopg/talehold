using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;

namespace Talehold.Sim.Fortress
{
    /// <summary>
    /// 공사 현장 (16.6 구현 규칙 단계 9b): 공사 칸 막기, 건설 직무 주민이 서는 현장 칸, 현장에 있는지.
    /// </summary>
    public static class ConstructionSite
    {
        /// <summary>건설 직무의 일터가 공사 현장일 때의 장소 ID (맵 workplaces 키가 아니다).</summary>
        public const string Place = "construction_site";
        public const string PlacementError = "err.site_obstructed";

        public static bool CanRelocate(FortressMap map, FacilityLevels.Entry entry)
        {
            if (entry == null || entry.Level <= 0 || entry.Def.Fixed) return false;
            var shape = MapComposer.ShiftRect(ShapeRect(entry.Def, entry.Level), entry.Offset); // 건물이 없으면 부지 견본 (23.10 단계 10)
            return shape != null && !map.Def.Keep.Area.Any(p => Tiles(shape).Contains(Tile.From(p)));
        }

        public static Tile OffsetFor(BuildingDef template, Tile anchor) =>
            new Tile(anchor.X - template.Rect[0], anchor.Y - template.Rect[1]);

        /// <summary>기준 칸이 가리키는 모양 (16.6 자리 고르기): 그 레벨 건물 사각형, 건물이 없으면(밭·훈련소) 부지 견본.</summary>
        public static int[] ShapeRect(FacilityDef def, int level)
        {
            var b = def.Level(level)?.Building;
            return b != null && b.Valid ? b.Rect : def.Plot;
        }

        public static Tile OffsetFor(int[] shape, Tile anchor) => new Tile(anchor.X - shape[0], anchor.Y - shape[1]);

        public static IEnumerable<Tile> Tiles(int[] rect)
        {
            if (rect?.Length != 4) yield break;
            for (int y = rect[1]; y < rect[1] + rect[3]; y++)
                for (int x = rect[0]; x < rect[0] + rect[2]; x++)
                    yield return new Tile(x, y);
        }

        public static IEnumerable<Tile> PlacementTiles(FacilityLevels.Entry entry, int targetLevel, Tile? anchor = null)
        {
            if (anchor.HasValue)
            {
                var off = OffsetFor(ShapeRect(entry.Def, targetLevel), anchor.Value);
                var level = entry.Def.Level(targetLevel);
                if (level.Building != null && level.Building.Valid) return Tiles(MapComposer.ShiftRect(level.Building.Rect, off));
                return level.Furniture.Where(f => f.Pos != null && f.Pos.Length == 2).Select(f => new Tile(f.Pos[0] + off.X, f.Pos[1] + off.Y)); // 바깥 시설은 가구 칸
            }
            return PlacementTiles(entry.Def, entry.Level, targetLevel)
                .Select(t => new Tile(t.X + entry.Offset.X, t.Y + entry.Offset.Y));
        }

        public static IEnumerable<Tile> PlacementTiles(FacilityDef def, int currentLevel, int targetLevel)
        {
            var next = def.Level(targetLevel);
            if (next == null) yield break;
            var current = def.Level(currentLevel);
            var target = next.Building;
            var rect = target != null && target.Valid ? target.Rect : current == null ? def.Plot : null;
            if (rect != null && rect.Length == 4)
            {
                for (int y = rect[1]; y < rect[1] + rect[3]; y++)
                    for (int x = rect[0]; x < rect[0] + rect[2]; x++)
                    {
                        var tile = new Tile(x, y);
                        if (current?.Building?.Contains(tile) != true) yield return tile;
                    }
            }
            else
            {
                var occupied = new HashSet<Tile>(current?.Furniture.Select(f => Tile.From(f.Pos)) ?? Enumerable.Empty<Tile>());
                foreach (var f in next.Furniture)
                    if (!occupied.Contains(Tile.From(f.Pos))) yield return Tile.From(f.Pos);
            }
        }

        public static bool Obstructed(FortressMap map, FacilityLevels.Entry entry, int targetLevel, Tile? anchor = null)
        {
            var tiles = PlacementTiles(entry, targetLevel, anchor).ToArray();
            if (tiles.Length == 0) return false;
            var current = map.Def.Buildings.FirstOrDefault(b => b.Place == entry.Def.Id);
            bool freePlacement = anchor.HasValue || entry.Offset != default;
            var reserved = new HashSet<Tile>();
            foreach (var site in map.Facilities.Queue.Where(site => site.Def.Id != entry.Def.Id))
            {
                var other = map.Facilities.Find(site.Def.Id);
                var target = ShapeRect(site.Def, site.TargetLevel); // 건물 없는 시설(밭)은 부지 견본 기준 (16.6)
                Tile? siteAnchor = site.PlacementOffset is Tile offset
                    ? new Tile(target[0] + offset.X, target[1] + offset.Y) : (Tile?)null;
                reserved.UnionWith(PlacementTiles(other, site.TargetLevel, siteAnchor));
                reserved.UnionWith(Tiles(site.SourceRect));
            }
            if (freePlacement)
            {
                foreach (var other in map.Facilities.All)
                    if (other != entry && other.Level > 0 && other.Def.Level(other.Level)?.Building == null)
                        reserved.UnionWith(Tiles(other.Def.Plot));
                foreach (var pair in map.Def.Workplaces)
                    if (pair.Key != entry.Def.Id && (map.Facilities.Find(pair.Key)?.Level ?? 1) > 0)
                        reserved.UnionWith(pair.Value.Select(Tile.From));
                if (map.Def.Spawn?.Length == 2) reserved.Add(map.Spawn);
                reserved.UnionWith(map.Def.GatePassage.Select(Tile.From));
                reserved.UnionWith(map.Def.Zones.SelectMany(z => z.Slots).Select(Tile.From));
                foreach (var b in map.Def.Buildings.Where(b => b.Place != entry.Def.Id))
                    reserved.UnionWith(Exits(b));
            }

            bool Occupied(Tile t)
            {
                bool ownTile = current?.Contains(t) == true;
                return reserved.Contains(t) || (!ownTile &&
                    ((map.IsSolid(t) && map.ResourceAt(t) == null) || !map.Def.Grid.IsWalkable(t) || (freePlacement && !map.IsInside(t)))) || // 나무·바위는 공사가 벤다 (16.6)
                    map.Def.Buildings.Any(b => b.Place != entry.Def.Id && b.Contains(t));
            }

            if (tiles.Any(Occupied)) return true;
            var next = entry.Def.Level(targetLevel).Building;
            if (!freePlacement || next == null) return false;
            var translated = MapComposer.Translate(next, entry.Def.Id,
                anchor.HasValue ? OffsetFor(next, anchor.Value) : entry.Offset);
            return Exits(translated).Any(Occupied);
        }

        public const string OutsideBuildAreaError = "err.outside_build_area";
        public const string CutsPathError = "err.cuts_path";

        /// <summary>시설의 마지막 레벨 모양(건물 사각형, 없으면 부지 견본)을 offset만큼 옮긴 칸 (16.6 짓는 땅).</summary>
        public static IEnumerable<Tile> FinalFootprint(FacilityDef def, Tile offset)
        {
            var last = def.Level(def.Levels.Count)?.Building;
            return Tiles(MapComposer.ShiftRect(last != null && last.Valid ? last.Rect : def.Plot, offset));
        }

        /// <summary>
        /// 자리 고르기 검사 (16.6, 23.10 단계 4): ① Lv3 모양이 짓는 땅 안이고 전투 뼈대·고정 시설 자리와 겹치지 않음,
        /// ② 지어졌거나 짓는 중인 다른 시설의 Lv3 모양과 겹치지 않음, ③ 지은 뒤에도 지금 닿는 문 앞·일터·성문 통로에 시작점에서 닿음.
        /// 통과하면 null, 아니면 거절 키.
        /// </summary>
        public static string CheckPlacement(FortressMap map, FacilityLevels.Entry entry, int targetLevel, Tile offset)
        {
            var def = map.Def;
            var footprint = new HashSet<Tile>(FinalFootprint(entry.Def, offset));
            if (def.BuildArea.Count > 0 && !footprint.All(t => def.BuildArea.Any(r => r != null && r.Length == 4
                    && t.X >= r[0] && t.Y >= r[1] && t.X < r[0] + r[2] && t.Y < r[1] + r[3])))
                return OutsideBuildAreaError;
            if (footprint.Any(t => !map.IsInside(t))) return OutsideBuildAreaError;
            var skeleton = new HashSet<Tile>();
            foreach (var z in def.Zones)
            {
                skeleton.UnionWith(z.Slots.Where(p => p != null && p.Length == 2).Select(Tile.From));
                if (z.Fallback != null && z.Fallback.Length == 2) skeleton.Add(Tile.From(z.Fallback));
            }
            skeleton.UnionWith(def.Towers.Where(t => t.Pos != null && t.Pos.Length == 2).Select(t => Tile.From(t.Pos)));
            foreach (var l in def.LadderPoints.Values) skeleton.UnionWith(l.Where(p => p != null && p.Length == 2).Select(Tile.From));
            foreach (var l in def.Approaches.Values) skeleton.UnionWith(l.Where(p => p != null && p.Length == 2).Select(Tile.From));
            skeleton.UnionWith(def.GatePassage.Select(Tile.From));
            if (def.Spawn != null && def.Spawn.Length == 2) skeleton.Add(map.Spawn);
            if (def.Keep.Area.Count == 2)
            {
                var a = Tile.From(def.Keep.Area[0]);
                var b = Tile.From(def.Keep.Area[1]);
                for (int y = a.Y; y <= b.Y; y++) for (int x = a.X; x <= b.X; x++) skeleton.Add(new Tile(x, y));
            }
            foreach (var other in map.Facilities.All)
            {
                if (other == entry) continue;
                var site = map.Facilities.Pending(other.Def.Id);
                if (other.Def.Fixed) skeleton.UnionWith(Tiles(other.Def.Plot));
                else if ((other.Level > 0 || site != null)
                    && FinalFootprint(other.Def, site?.PlacementOffset ?? other.Offset).Any(footprint.Contains))
                    return PlacementError;
            }
            if (footprint.Any(skeleton.Contains)) return OutsideBuildAreaError;
            return CutsPath(map, entry, targetLevel, offset, footprint) ? CutsPathError : null;
        }

        /// <summary>지은 뒤의 맵으로 다시 합쳐, 지금 시작점에서 닿는 목표(문 앞·일터 지점·성문 통로) 가운데 닿지 않게 되는 것이 있는가.</summary>
        static bool CutsPath(FortressMap map, FacilityLevels.Entry entry, int targetLevel, Tile offset, HashSet<Tile> cleared)
        {
            var after = map.Def.CloneForRun();
            MapComposer.Compose(after, map.Facilities.Defs,
                f => f == entry.Def ? targetLevel : map.Facilities.LevelOf(f),
                f => f == entry.Def ? offset : map.Facilities.Find(f.Id).Offset);
            // 지금 맵의 추가 막힘(나무·바위·소품·공사 칸)은 그대로 두되, 짓는 자리에서 베는 칸은 뺀다
            bool Extra(Tile t) => map.Def.Grid.IsWalkable(t) && !map.Grid.IsWalkable(t) && !cleared.Contains(t);
            bool WalkNow(Tile t) => map.Grid.IsWalkable(t);
            bool WalkThen(Tile t) => after.Grid.IsWalkable(t) && !Extra(t);
            var before = Reach(map.Grid, map.Spawn, WalkNow);
            var reach = Reach(after.Grid, map.Spawn, WalkThen);
            foreach (var target in Targets(map.Def).Concat(Targets(after)).Distinct())
            {
                bool then = Reached(reach, target, WalkThen);
                if (!then && (Reached(before, target, WalkNow) || IsNew(after, entry.Def.Id, target))) return true;
            }
            return false;
        }

        static bool IsNew(MapDef after, string place, Tile target) =>
            after.Buildings.Where(b => b.Place == place).SelectMany(Exits).Contains(target) ||
            (after.Workplaces.TryGetValue(place, out var w) && w.Any(p => p != null && p.Length == 2 && Tile.From(p) == target));

        static IEnumerable<Tile> Targets(MapDef def)
        {
            foreach (var b in def.Buildings) foreach (var t in Exits(b)) yield return t;
            foreach (var kv in def.Workplaces.OrderBy(k => k.Key, System.StringComparer.Ordinal))
                foreach (var p in kv.Value) if (p != null && p.Length == 2) yield return Tile.From(p);
            foreach (var p in def.GatePassage) yield return Tile.From(p);
        }

        /// <summary>목표 칸이 닿은 칸이거나, 걸을 수 없는 목표(가구 위 일터 지점 등)면 둘레 한 칸이 닿은 칸.</summary>
        static bool Reached(HashSet<Tile> reach, Tile target, System.Func<Tile, bool> walkable)
        {
            if (reach.Contains(target)) return true;
            if (walkable(target)) return false;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (reach.Contains(new Tile(target.X + dx, target.Y + dy))) return true;
            return false;
        }

        /// <summary>4방향 너비 우선. 시작점이 막혀 있으면 네 이웃에서 시작한다.</summary>
        static HashSet<Tile> Reach(WalkableGrid grid, Tile from, System.Func<Tile, bool> walkable)
        {
            var seen = new HashSet<Tile>();
            var queue = new Queue<Tile>();
            void Visit(Tile t) { if (grid.InBounds(t) && walkable(t) && seen.Add(t)) queue.Enqueue(t); }
            Visit(from);
            if (seen.Count == 0) { Visit(new Tile(from.X, from.Y + 1)); Visit(new Tile(from.X, from.Y - 1)); Visit(new Tile(from.X + 1, from.Y)); Visit(new Tile(from.X - 1, from.Y)); }
            while (queue.Count > 0)
            {
                var t = queue.Dequeue();
                Visit(new Tile(t.X + 1, t.Y)); Visit(new Tile(t.X - 1, t.Y)); Visit(new Tile(t.X, t.Y + 1)); Visit(new Tile(t.X, t.Y - 1));
            }
            return seen;
        }

        static IEnumerable<Tile> Exits(BuildingDef building)
        {
            foreach (var door in building.Doors.Select(Tile.From).Where(building.IsBorder))
            {
                var r = building.Rect;
                if (door.X == r[0]) yield return new Tile(door.X - 1, door.Y);
                else if (door.X == r[0] + r[2] - 1) yield return new Tile(door.X + 1, door.Y);
                else yield return new Tile(door.X, door.Y == r[1] ? door.Y - 1 : door.Y + 1);
            }
        }

        public static int[] TargetRect(FacilityLevels.Construction site, FacilityLevels.Entry entry)
        {
            var rect = site.Def.Level(site.TargetLevel)?.Building?.Rect ?? site.Def.Plot;
            return MapComposer.ShiftRect(rect, site.PlacementOffset ?? entry.Offset);
        }

        /// <summary>공사 칸: 목표 레벨 건물의 벽 가운데 지금 레벨 건물 밖에 있는 칸 (새로 늘어날 칸, 16.6-5).</summary>
        public static IEnumerable<Tile> BlockedTiles(FacilityLevels.Construction site, FacilityLevels.Entry entry)
        {
            if (site.PlacementOffset.HasValue)
                return Tiles(TargetRect(site, entry)).Union(Tiles(site.SourceRect));
            var target = site.Def.Level(site.TargetLevel)?.Building;
            if (target == null || !target.Valid) return Enumerable.Empty<Tile>();
            return PlacementTiles(entry, site.TargetLevel)
                .Where(t => target.IsWall(new Tile(t.X - entry.Offset.X, t.Y - entry.Offset.Y)));
        }

        /// <summary>
        /// 현장 칸: 부지와 그 둘레 1칸의 걸을 칸 가운데 지금 건물과 목표 건물(사각형) 밖인 칸.
        /// 목표 건물 안은 새 벽에 갇힐 수 있어 뺀다. 부지 가운데에서 맨해튼 거리가 가까운 순(같으면 y·x 순).
        /// </summary>
        public static List<Tile> Spots(FortressMap map, FacilityLevels.Construction site)
        {
            var entry = map.Facilities.Find(site.Def.Id);
            var plot = site.PlacementOffset.HasValue ? TargetRect(site, entry) : MapComposer.ShiftRect(site.Def.Plot, entry.Offset);
            var spots = new List<Tile>();
            if (plot == null || plot.Length != 4) return spots;
            var now = map.Def.Buildings.FirstOrDefault(b => b.Place == site.Def.Id);
            var target = site.Def.Level(site.TargetLevel)?.Building;
            if (target != null) target = MapComposer.Translate(target, site.Def.Id, site.PlacementOffset ?? entry.Offset);
            for (int y = plot[1] - 1; y <= plot[1] + plot[3]; y++)
                for (int x = plot[0] - 1; x <= plot[0] + plot[2]; x++)
                {
                    var t = new Tile(x, y);
                    if (!map.Grid.IsWalkable(t)) continue;
                    if (now != null && now.Valid && now.Contains(t)) continue;
                    if (target != null && target.Valid && target.Contains(t)) continue;
                    spots.Add(t);
                }
            int cx = plot[0] + plot[2] / 2, cy = plot[1] + plot[3] / 2;
            spots.Sort((a, b) =>
            {
                int da = System.Math.Abs(a.X - cx) + System.Math.Abs(a.Y - cy), db = System.Math.Abs(b.X - cx) + System.Math.Abs(b.Y - cy);
                if (da != db) return da.CompareTo(db);
                return a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X);
            });
            if (!site.IsMove) return spots;
            var origin = site.SourceRect;
            var oldSpots = Tiles(new[] { origin[0] - 1, origin[1] - 1, origin[2] + 2, origin[3] + 2 })
                .Where(map.Grid.IsWalkable).ToList();
            var both = new List<Tile>(spots.Count + oldSpots.Count);
            for (int i = 0; i < System.Math.Max(spots.Count, oldSpots.Count); i++)
            {
                if (i < spots.Count) both.Add(spots[i]);
                if (i < oldSpots.Count) both.Add(oldSpots[i]);
            }
            return both.Distinct().ToList();
        }

        /// <summary>맨 앞 공사의 현장 칸 가운데 이 주민의 칸 (ID로 나눠 흩어진다). 공사가 없으면 null.</summary>
        public static Tile? SpotFor(FortressMap map, CharacterId id)
        {
            if (map?.Facilities == null || map.Facilities.Queue.Count == 0) return null;
            var site = map.Facilities.Queue[0];
            var spots = Spots(map, site);
            if (spots.Count > 0) return spots[id.Value % spots.Count];
            var plot = TargetRect(site, map.Facilities.Find(site.Def.Id));
            return plot != null && plot.Length == 4 ? map.NearestWalkable(new Tile(plot[0] + plot[2] / 2, plot[1] + plot[3] / 2)) : null;
        }

        /// <summary>부지에서 체비셰프 거리 1 안이면 현장에 있다.</summary>
        public static bool AtSite(FacilityLevels.Construction site, Tile t, FacilityLevels.Entry entry = null)
        {
            return Near(site.SourceRect, t) || Near(site.PlacementOffset.HasValue || (entry != null && entry.Offset != default)
                ? TargetRect(site, entry) : site.Def.Plot, t);
        }

        static bool Near(int[] p, Tile t)
        {
            if (p == null || p.Length != 4) return false;
            return t.X >= p[0] - 1 && t.Y >= p[1] - 1 && t.X <= p[0] + p[2] && t.Y <= p[1] + p[3];
        }
    }
}
