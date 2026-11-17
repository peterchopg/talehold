using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.View.Map;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.World3D
{
    /// <summary>
    /// 도트 3D 화면의 계산 (09 9.17). 순수 함수라 씬 없이 시험한다.
    /// 좌표: Sim 타일 (x, y) → 월드 (x, 높이, −y). 1칸 = 1유닛.
    /// </summary>
    public static class World3dPlan
    {
        public static Vector3 ToWorld(float x, float y, float height = 0f) => new Vector3(x, height, -y);

        public static SimTile ToTile(Vector3 world) => new SimTile(Mathf.RoundToInt(world.x), Mathf.RoundToInt(-world.z));

        /// <summary>세워 짓는 덩어리: 성벽 칸·탑·건물(감싸는 직사각형).</summary>
        public sealed class Block
        {
            public string Surface;   // castleWall · tower · buildingWall
            public RectInt Area;     // 타일 좌표, 양 끝 포함 아님(xMax·yMax는 다음 칸)
            public float Height;
            public string Place;     // 건물만: 장소 ID (지붕 타일)
            public bool Roof;
            public BuildingDef Def;  // 맵 건물 정의 (15.3 단계 6). 없으면 옛 막힌 덩어리 건물
        }

        /// <summary>땅 위에 까는 얇은 판: path · paving · field.</summary>
        public sealed class Flat
        {
            public string Surface;
            public SimTile Tile;
        }

        public static List<Block> Blocks(MapDef map, PlaceholderArt.Layout layout, World3dBalance b)
        {
            var list = new List<Block>();
            var towers = new HashSet<SimTile>(map.Towers.Select(t => SimTile.From(t.Pos)));
            foreach (var t in layout.Walls.Where(t => !towers.Contains(t)).OrderBy(t => t.Y).ThenBy(t => t.X))
                list.Add(new Block { Surface = "castleWall", Area = new RectInt(t.X, t.Y, 1, 1), Height = b.CastleWallHeight });
            foreach (var t in towers.OrderBy(t => t.Y).ThenBy(t => t.X))
                list.Add(new Block { Surface = "tower", Area = new RectInt(t.X, t.Y, 1, 1), Height = b.TowerHeight });
            if (map.Buildings.Count > 0) // 건물 정의가 있으면 그것으로 (15.3 단계 6)
            {
                foreach (var d in map.Buildings.Where(d => d.Valid))
                    list.Add(new Block { Surface = "buildingWall", Area = new RectInt(d.Rect[0], d.Rect[1], d.Rect[2], d.Rect[3]), Height = b.BuildingHeight, Place = d.Place, Roof = true, Def = d });
                return list;
            }
            foreach (var (tiles, place) in layout.Buildings)
            {
                int x0 = tiles.Min(t => t.X), y0 = tiles.Min(t => t.Y), x1 = tiles.Max(t => t.X), y1 = tiles.Max(t => t.Y);
                list.Add(new Block { Surface = "buildingWall", Area = new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1), Height = b.BuildingHeight, Place = place, Roof = true });
            }
            return list;
        }

        /// <summary>길·돌바닥·밭 칸. 한 칸에 여럿이면 돌바닥 > 길 > 밭 순으로 하나.</summary>
        public static List<Flat> Flats(PlaceholderArt.Layout layout)
        {
            var map = new Dictionary<SimTile, string>();
            foreach (var t in layout.Field) map[t] = "field";
            foreach (var t in layout.Path) map[t] = "path";
            foreach (var t in layout.Paving) map[t] = "paving";
            return map.OrderBy(kv => kv.Key.Y).ThenBy(kv => kv.Key.X).Select(kv => new Flat { Surface = kv.Value, Tile = kv.Key }).ToList();
        }

        /// <summary>지붕 타일: 장소별 → 기본.</summary>
        public static string RoofTile(World3dBalance b, string place) =>
            place != null && b.Roofs.TryGetValue(place, out var id) ? id : b.Tiles.TryGetValue("roof", out var d) ? d : null;

        /// <summary>렌더 텍스처 크기와 직교 크기: 화면 ÷ 배율, 한 칸 = unitsPerTexel.</summary>
        public static (int w, int h, float ortho) RenderSize(int screenW, int screenH, int scale, float unitsPerTexel)
        {
            int s = Mathf.Max(1, scale);
            int w = Mathf.Max(1, screenW / s), h = Mathf.Max(1, screenH / s);
            return (w, h, h * unitsPerTexel / 2f);
        }

        /// <summary>배율 단계 이동: 목록 안에서만.</summary>
        public static int StepScale(IReadOnlyList<int> scales, int current, int dir)
        {
            var sorted = scales.OrderBy(x => x).ToList();
            int i = sorted.IndexOf(current);
            if (i < 0) i = 0;
            return sorted[Mathf.Clamp(i + dir, 0, sorted.Count - 1)];
        }
    }
}
