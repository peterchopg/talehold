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
        public static void Compose(MapDef map, IReadOnlyList<FacilityDef> facilities, Func<FacilityDef, int> levelOf)
        {
            if (map?.Grid == null) return;
            if (map.BaseGrid == null) map.BaseGrid = map.Grid;
            if (map.OwnBuildings == null) { map.OwnBuildings = new List<BuildingDef>(map.Buildings); map.OwnFurniture = new List<FurniturePlacementDef>(map.Furniture); }

            var buildings = new List<BuildingDef>(map.OwnBuildings);
            var furniture = new List<FurniturePlacementDef>(map.OwnFurniture);
            if (facilities != null)
                foreach (var f in facilities)
                {
                    var level = f.Level(levelOf(f));
                    if (level == null) continue;
                    if (level.Building != null)
                        buildings.Add(new BuildingDef { Place = f.Id, Rect = level.Building.Rect, Doors = level.Building.Doors, Partitions = level.Building.Partitions });
                    foreach (var p in level.Furniture)
                        furniture.Add(new FurniturePlacementDef { Type = p.Type, Pos = p.Pos, Place = f.Id });
                }
            map.Buildings = buildings;
            map.Furniture = furniture;
            map.Grid = Stamp(map.BaseGrid, buildings);
        }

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
