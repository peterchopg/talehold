using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Fortress;
using UnityEngine;

namespace Talehold.View.Front
{
    /// <summary>런의 좌표 그대로 양피지 지도를 그린다 (07 7.13).</summary>
    internal static class RunSetupMap
    {
        const int Cell = 8, Margin = 12;
        static readonly Color32 Paper = new Color32(237, 217, 170, 255);
        static readonly Color32 Inner = new Color32(224, 199, 150, 255);
        static readonly Color32 Ink = new Color32(77, 55, 37, 255);
        static readonly Color32 Trail = new Color32(223, 188, 132, 255);
        static readonly Color32 Ridge = new Color32(163, 143, 113, 255);
        static readonly Color32 Herbs = new Color32(128, 138, 82, 255);
        static readonly Color32 Trees = new Color32(82, 104, 68, 255);
        static readonly Color32 Gate = new Color32(156, 103, 31, 255);
        static readonly Color32 Near = new Color32(29, 82, 73, 255);
        static readonly Color32 Deep = new Color32(137, 49, 47, 255);

        public static Color32 RouteColor(int index) => index == 0 ? Near : Deep;

        public static Texture2D Texture(FortressMap map, RunTerrainPreview preview)
        {
            var grid = map.Grid;
            var layout = map.Def.OldGrowth;
            int width = grid.Width * Cell + Margin * 2;
            int height = grid.Height * Cell + Margin * 2;
            var pixels = new Color32[width * height];

            void Pixel(int x, int y, Color32 color) => pixels[y * width + x] = color;
            Vector2Int Center(Tile t) => new Vector2Int(Margin + t.X * Cell + Cell / 2,
                Margin + (grid.Height - 1 - t.Y) * Cell + Cell / 2);

            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int edge = Mathf.Min(Mathf.Min(x, width - x - 1), Mathf.Min(y, height - y - 1));
                    var tile = new Tile((x - Margin) / Cell, grid.Height - 1 - (y - Margin) / Cell);
                    bool inside = edge >= Margin && map.IsInside(tile);
                    var paper = inside ? Inner : Paper;
                    float grain = ((x * 37 ^ y * 103) & 15) / 150f;
                    var color = edge == 3 || edge == 7 ? Color32.Lerp(Paper, Ink, edge == 3 ? 0.74f : 0.38f) :
                        Color32.Lerp(paper, Ink, grain + (inside && !grid.IsWalkable(tile) ? 0.23f : 0));
                    Pixel(x, y, color);
                }

            void FillCell(Tile t, Color32 color, int inset = 0)
            {
                var p = Center(t);
                for (int y = -Cell / 2 + inset; y < Cell / 2 - inset; y++)
                    for (int x = -Cell / 2 + inset; x < Cell / 2 - inset; x++)
                        Pixel(p.x + x, p.y + y, color);
            }

            if (map.Def.Trees != null)
                foreach (var tree in map.Def.Trees)
                    if (grid.InBounds(tree.Tile))
                        FillCell(tree.Tile, Color32.Lerp(Paper, Trees, 0.50f), 1);
            foreach (var building in map.Def.Buildings)
            {
                if (!building.Valid) continue;
                var rect = building.Rect;
                var roof = Color32.Lerp(Inner, Ink, 0.32f);
                for (int y = rect[1]; y < rect[1] + rect[3]; y++)
                    for (int x = rect[0]; x < rect[0] + rect[2]; x++)
                    {
                        var tile = new Tile(x, y);
                        if (grid.InBounds(tile)) FillCell(tile, roof);
                    }
            }
            var region = map.Def.Terrain;
            if (region != null)
            {
                foreach (var path in region.Trails)
                    foreach (var point in path) FillCell(Tile.From(point), Trail);
                foreach (var feature in region.Features)
                {
                    var color = feature.Kind switch
                    {
                        "water" => new Color32(94, 143, 151, 255),
                        "shallows" => new Color32(146, 177, 166, 255),
                        "cliff" => new Color32(119, 111, 99, 255),
                        _ => Ridge
                    };
                    foreach (var point in feature.Tiles) FillCell(Tile.From(point), color);
                }
                foreach (var point in region.Walls) FillCell(Tile.From(point), Ink);
            }
            else
            {
                foreach (var tile in layout.Trails) FillCell(Tile.From(tile), Trail);
                foreach (var tile in layout.Ridge) FillCell(Tile.From(tile), Ridge);
                foreach (var tile in layout.Herbs) FillCell(Tile.From(tile), Herbs, 1);
                foreach (var tile in layout.Walls) FillCell(Tile.From(tile), Ink);

                foreach (var area in layout.Areas)
                    foreach (var position in area.Trees)
                    {
                        var tile = Tile.From(position);
                        if (map.ResourceAt(tile) != MapScenery.TreeKind) continue;
                        var p = Center(tile);
                        // 작은 침엽수 표시는 약초 바탕을 남긴다.
                        for (int y = -2; y <= 3; y++)
                            for (int x = -(3 - y) / 2; x <= (3 - y) / 2; x++)
                                Pixel(p.x + x, p.y + y, Trees);
                        Pixel(p.x, p.y - 3, Ink);
                    }
            }

            void Mark(Tile tile, Color32 color, bool diamond)
            {
                var p = Center(tile);
                const int radius = 6;
                for (int y = -radius; y <= radius; y++)
                    for (int x = -radius; x <= radius; x++)
                    {
                        int distance = diamond ? Mathf.Abs(x) + Mathf.Abs(y) : Mathf.Max(Mathf.Abs(x), Mathf.Abs(y));
                        if (distance <= radius) Pixel(p.x + x, p.y + y, distance <= radius - 2 ? color : Paper);
                    }
            }

            void Route(Tile start, IReadOnlyList<Tile> path, Color32 color, bool dashed, int weight,
                HashSet<(int, int)> drawn)
            {
                if (path == null) return;
                int phase = 0;
                foreach (var tile in path)
                {
                    var from = Center(start);
                    var to = Center(tile);
                    int a = grid.Index(start), b = grid.Index(tile);
                    var edge = a < b ? (a, b) : (b, a);
                    if (drawn.Add(edge))
                        for (int step = 0; step <= Cell; step++)
                        {
                            if (dashed && (phase + step) % 14 >= 8) continue;
                            int x = from.x + (to.x - from.x) * step / Cell;
                            int y = from.y + (to.y - from.y) * step / Cell;
                            for (int dy = -weight; dy <= weight; dy++)
                                for (int dx = -weight; dx <= weight; dx++)
                                    Pixel(x + dx, y + dy, color);
                        }
                    phase += Cell;
                    start = tile;
                }
            }

            for (int i = 0; i < preview.Routes.Count; i++)
            {
                var route = preview.Routes[i];
                var drawn = new HashSet<(int, int)>();
                Route(preview.Store, route.Outbound, RouteColor(i), i > 0, 1, drawn);
                Route(route.Access, route.Return, RouteColor(i), i > 0, 1, drawn);
                Mark(route.Access, RouteColor(i), true);
            }
            foreach (var gate in map.Def.GatePassage) Mark(Tile.From(gate), Gate, true);
            Mark(preview.Store, Ink, false);

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
