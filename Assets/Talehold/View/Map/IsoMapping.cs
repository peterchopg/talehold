using Talehold.Data;
using UnityEngine;

namespace Talehold.View.Map
{
    /// <summary>
    /// Sim 타일 좌표(원점 왼쪽 위, y 아래로 증가, 06 6.2) ↔ 아이소메트릭 Grid 셀 ↔ 월드 좌표.
    /// 셀 = (x, −y). 화면에서 북쪽이 왼쪽 위, 동쪽이 오른쪽 위로 보인다.
    /// </summary>
    public static class IsoMapping
    {
        public static Vector3Int ToCell(Tile t) => new Vector3Int(t.X, -t.Y, 0);

        public static Tile ToTile(Vector3Int cell) => new Tile(cell.x, -cell.y);

        /// <summary>연속 타일 좌표(칸 중심 기준)를 월드 좌표로.</summary>
        public static Vector3 ToWorld(Grid grid, float x, float y)
        {
            var local = grid.CellToLocalInterpolated(new Vector3(x + 0.5f, -y + 0.5f, 0f));
            return grid.transform.TransformPoint(local);
        }

        public static Tile WorldToTile(Grid grid, Vector3 world)
        {
            world.z = 0f;
            return ToTile(grid.WorldToCell(world));
        }
    }
}
