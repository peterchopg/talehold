using System;
using System.Collections.Generic;

namespace Talehold.Data
{
    /// <summary>
    /// 시설 레벨로 맵을 합친다 (16.4 구현 규칙). 맵 파일의 비트맵은 지형만 담고(BaseGrid),
    /// 시설의 건물·가구를 맵에 넣은 뒤 건물 칸을 다시 찍는다(벽·칸막이 = 막힘, 실내·문 = 걸을 수 있음).
    /// 순서는 시설 목록 순서 그대로(자리 번호의 결정론, 15.3).
    /// </summary>
    public static class MapComposer
    {
        /// <summary>levelOf(시설) = 그 시설의 지금 레벨(0 = 없음).</summary>
        public static void Compose(MapDef map, IReadOnlyList<FacilityDef> facilities, Func<FacilityDef, int> levelOf,
            Func<FacilityDef, Tile> offsetOf = null, Func<FacilityDef, bool> relocating = null, Action<string> placementError = null)
        {
            if (map?.Grid == null) return;
            if (map.BaseGrid == null) map.BaseGrid = map.Grid;
            if (map.OwnBuildings == null) { map.OwnBuildings = new List<BuildingDef>(map.Buildings); map.OwnFurniture = new List<FurniturePlacementDef>(map.Furniture); }
            if (map.OwnZoneSlots == null) { map.OwnZoneSlots = new List<List<int[]>>(); foreach (var z in map.Zones) map.OwnZoneSlots.Add(new List<int[]>(z.Slots)); }
            map.OwnWorkplaces ??= new Dictionary<string, List<int[]>>(map.Workplaces, map.Workplaces.Comparer);
            map.Workplaces = new Dictionary<string, List<int[]>>(map.OwnWorkplaces, map.OwnWorkplaces.Comparer);

            var outdoorPlots = new Dictionary<string, int[]>(StringComparer.Ordinal);
            var buildings = new List<BuildingDef>(map.OwnBuildings);
            var furniture = new List<FurniturePlacementDef>(map.OwnFurniture);
            for (int i = 0; i < map.OwnFurniture.Count; i++) map.OwnFurniture[i].Source ??= "map:" + i;
            if (facilities != null)
                foreach (var f in facilities)
                {
                    if (relocating?.Invoke(f) == true) { map.Workplaces.Remove(f.Id); continue; }
                    int levelNo = levelOf(f);
                    var level = f.Level(levelNo);
                    if (level == null) continue;
                    Tile offset = offsetOf?.Invoke(f) ?? default;
                    if (level.Building != null)
                        buildings.Add(Translate(level.Building, f.Id, offset));
                    else if (f.PlotValid)
                        outdoorPlots.Add(f.Id, ShiftRect(f.Plot, offset));
                    for (int i = 0; i < level.Furniture.Count; i++)
                    {
                        var p = level.Furniture[i];
                        furniture.Add(new FurniturePlacementDef { Type = p.Type, Pos = Shift(p.Pos, offset), Place = f.Id, Flip = p.Flip, Source = $"facility:{f.Id}:{levelNo}:{i}" });
                    }
                    if (offset != default && map.OwnWorkplaces.TryGetValue(f.Id, out var workplace))
                        map.Workplaces[f.Id] = workplace.ConvertAll(pos => Shift(pos, offset));
                }
            // 자동 꾸밈 (15.3): 건물마다 그 건물 가구 뒤에 막는 꾸밈 가구를 붙인다
            if (map.DecorRules != null && map.FurnitureTypes != null)
                foreach (var b in buildings)
                {
                    DecorRuleDef rule = null;
                    foreach (var r in map.DecorRules) if (r.Place == b.Place) { rule = r; break; }
                    if (rule == null) continue;
                    furniture.AddRange(DecorPlanner.Plan(b, furniture, map.FurnitureTypes, rule, map.PlacementOverrides, placementError));
                }
            map.OutdoorFacilityPlots = outdoorPlots;
            map.Buildings = buildings;
            map.Furniture = furniture;
            // 구역 슬롯: 맵 파일의 슬롯 뒤에 시설 목록 순서대로 레벨의 zoneSlots를 붙인다 (16.5 단계 8c).
            for (int i = 0; i < map.Zones.Count && i < map.OwnZoneSlots.Count; i++)
            {
                var zone = map.Zones[i];
                var slots = new List<int[]>(map.OwnZoneSlots[i]);
                if (facilities != null)
                    foreach (var f in facilities)
                    {
                        var level = relocating?.Invoke(f) == true ? null : f.Level(levelOf(f));
                        if (level != null && level.ZoneSlots.TryGetValue(zone.Id ?? "", out var extra)) slots.AddRange(extra);
                    }
                zone.Slots = slots;
            }
            map.Grid = Stamp(map.BaseGrid, buildings);
        }

        public static int[] ShiftRect(int[] rect, Tile offset) =>
            rect?.Length == 4 ? new[] { rect[0] + offset.X, rect[1] + offset.Y, rect[2], rect[3] } : null;

        static int[] Shift(int[] point, Tile offset) => new[] { point[0] + offset.X, point[1] + offset.Y };

        public static BuildingDef Translate(BuildingDef source, string place, Tile offset) => new BuildingDef
        {
            Place = place,
            LayoutOffset = offset,
            Rect = ShiftRect(source.Rect, offset),
            Doors = source.Doors.ConvertAll(p => Shift(p, offset)),
            Partitions = source.Partitions.ConvertAll(p => new[]
                { p[0] + offset.X, p[1] + offset.Y, p[2] + offset.X, p[3] + offset.Y }),
        };

        /// <summary>지형 격자에 건물 칸을 찍은 새 격자.</summary>
        public static WalkableGrid Stamp(WalkableGrid baseGrid, IEnumerable<BuildingDef> buildings)
        {
            var cells = new bool[baseGrid.Width * baseGrid.Height];
            for (int y = 0; y < baseGrid.Height; y++)
                for (int x = 0; x < baseGrid.Width; x++)
                    cells[y * baseGrid.Width + x] = baseGrid.IsWalkable(new Tile(x, y));
            foreach (var b in buildings)
            {
                if (!b.Valid) continue;
                for (int y = b.Rect[1]; y < b.Rect[1] + b.Rect[3]; y++)
                    for (int x = b.Rect[0]; x < b.Rect[0] + b.Rect[2]; x++)
                    {
                        var t = new Tile(x, y);
                        if (baseGrid.InBounds(t)) cells[y * baseGrid.Width + x] = !b.IsWall(t);
                    }
            }
            return new WalkableGrid(baseGrid.Width, baseGrid.Height, cells);
        }
    }
}
