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
            var building = entry?.Def.Level(entry.Level)?.Building;
            return building?.Valid == true && !map.Def.Keep.Area.Any(p => building.Contains(Tile.From(p)));
        }

        public static Tile OffsetFor(BuildingDef template, Tile anchor) =>
            new Tile(anchor.X - template.Rect[0], anchor.Y - template.Rect[1]);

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
                return Tiles(MapComposer.ShiftRect(entry.Def.Level(targetLevel).Building.Rect,
                    OffsetFor(entry.Def.Level(targetLevel).Building, anchor.Value)));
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
                var target = site.Def.Level(site.TargetLevel).Building;
                Tile? siteAnchor = site.PlacementOffset is Tile offset
                    ? new Tile(target.Rect[0] + offset.X, target.Rect[1] + offset.Y) : (Tile?)null;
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
