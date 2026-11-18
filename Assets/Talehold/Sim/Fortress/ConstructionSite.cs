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

        public static bool Obstructed(FortressMap map, FacilityLevels.Entry entry, int targetLevel)
        {
            var tiles = PlacementTiles(entry.Def, entry.Level, targetLevel).ToArray();
            if (tiles.Length == 0) return false;
            var pending = new HashSet<Tile>(map.Facilities.Queue
                .Where(site => site.Def.Id != entry.Def.Id)
                .SelectMany(site => PlacementTiles(site.Def,
                    map.Facilities.Find(site.Def.Id)?.Level ?? 0, site.TargetLevel)));
            return tiles.Any(tile => map.IsSolid(tile) || !map.Def.Grid.IsWalkable(tile) || pending.Contains(tile) ||
                map.Def.Buildings.Any(b => b.Place != entry.Def.Id && b.Contains(tile)));
        }

        /// <summary>공사 칸: 목표 레벨 건물의 벽 가운데 지금 레벨 건물 밖에 있는 칸 (새로 늘어날 칸, 16.6-5).</summary>
        public static List<Tile> BlockedTiles(FacilityLevels.Construction site, int currentLevel)
        {
            var result = new List<Tile>();
            var target = site.Def.Level(site.TargetLevel)?.Building;
            if (target == null || !target.Valid) return result;
            var now = site.Def.Level(currentLevel)?.Building;
            for (int y = target.Rect[1]; y < target.Rect[1] + target.Rect[3]; y++)
                for (int x = target.Rect[0]; x < target.Rect[0] + target.Rect[2]; x++)
                {
                    var t = new Tile(x, y);
                    if (target.IsWall(t) && !(now != null && now.Valid && now.Contains(t))) result.Add(t);
                }
            return result;
        }

        /// <summary>
        /// 현장 칸: 부지와 그 둘레 1칸의 걸을 칸 가운데 지금 건물과 목표 건물(사각형) 밖인 칸.
        /// 목표 건물 안은 새 벽에 갇힐 수 있어 뺀다. 부지 가운데에서 맨해튼 거리가 가까운 순(같으면 y·x 순).
        /// </summary>
        public static List<Tile> Spots(FortressMap map, FacilityLevels.Construction site)
        {
            var plot = site.Def.Plot;
            var spots = new List<Tile>();
            if (plot == null || plot.Length != 4) return spots;
            var now = site.Def.Level(map.Facilities.Find(site.Def.Id)?.Level ?? 0)?.Building;
            var target = site.Def.Level(site.TargetLevel)?.Building;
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
            return spots;
        }

        /// <summary>맨 앞 공사의 현장 칸 가운데 이 주민의 칸 (ID로 나눠 흩어진다). 공사가 없으면 null.</summary>
        public static Tile? SpotFor(FortressMap map, CharacterId id)
        {
            if (map?.Facilities == null || map.Facilities.Queue.Count == 0) return null;
            var site = map.Facilities.Queue[0];
            var spots = Spots(map, site);
            if (spots.Count > 0) return spots[id.Value % spots.Count];
            var plot = site.Def.Plot;
            return plot != null && plot.Length == 4 ? map.NearestWalkable(new Tile(plot[0] + plot[2] / 2, plot[1] + plot[3] / 2)) : null;
        }

        /// <summary>부지에서 체비셰프 거리 1 안이면 현장에 있다.</summary>
        public static bool AtSite(FacilityLevels.Construction site, Tile t)
        {
            var p = site.Def.Plot;
            if (p == null || p.Length != 4) return false;
            return t.X >= p[0] - 1 && t.Y >= p[1] - 1 && t.X <= p[0] + p[2] && t.Y <= p[1] + p[3];
        }
    }
}
