using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.Map
{
    /// <summary>
    /// 그림 에셋 전의 도형 아트 (09 9.8 구현 규칙 W6 프로그래머 아트).
    /// 맵 데이터만으로 지형 구분·길·성벽·건물을 정하고, 텍스처에 다각형을 칠해 스프라이트를 만든다.
    /// </summary>
    public static class PlaceholderArt
    {
        public static Color Hex(string hex) => Ui.UiTheme.Hex(hex);

        // ---------- 맵 해석 (순수, 테스트 가능) ----------

        /// <summary>맵 해석 결과: 성 안 칸, 길 칸, 성벽 칸, 건물 덩어리(→ 장소 ID).</summary>
        public sealed class Layout
        {
            public HashSet<SimTile> Inside = new HashSet<SimTile>();
            public HashSet<SimTile> Path = new HashSet<SimTile>();
            public HashSet<SimTile> Walls = new HashSet<SimTile>();
            public List<(List<SimTile> tiles, string place)> Buildings = new List<(List<SimTile>, string)>();
            public HashSet<SimTile> Field = new HashSet<SimTile>();
            public HashSet<SimTile> Paving = new HashSet<SimTile>();
            /// <summary>소품(나무·작물·울타리·분수·작업장 소품·깃발), 놓은 순서대로.</summary>
            public List<Prop> Props = new List<Prop>();
        }

        static readonly (int dx, int dy)[] Dirs = { (0, -1), (1, 0), (0, 1), (-1, 0) }; // 북·동·남·서

        public static Layout Analyze(MapDef map, PlaceholderArtBalance b)
        {
            var grid = map.Grid;
            var layout = new Layout();
            var gate = new HashSet<SimTile>(map.GatePassage.Select(SimTile.From));
            bool In(SimTile t) => t.X >= 0 && t.Y >= 0 && t.X < grid.Width && t.Y < grid.Height;

            // 성 안: 성채에서 걸어서 닿는 칸 (성문 통로는 막고)
            if (map.Workplaces.TryGetValue("keep", out var keepPts) && keepPts.Count > 0)
                foreach (var t in Flood(SimTile.From(keepPts[0]), t => In(t) && grid.IsWalkable(t) && !gate.Contains(t)))
                    layout.Inside.Add(t);

            // 막힌 칸 덩어리: 성 밖 걸을 수 있는 칸이나 맵 가장자리에 닿으면 성벽, 아니면 건물
            var seen = new HashSet<SimTile>();
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                {
                    var start = new SimTile(x, y);
                    if (grid.IsWalkable(start) || seen.Contains(start)) continue;
                    var comp = Flood(start, t => In(t) && !grid.IsWalkable(t)).ToList();
                    foreach (var t in comp) seen.Add(t);
                    bool wall = comp.Any(t => Dirs.Any(d =>
                    {
                        var n = new SimTile(t.X + d.dx, t.Y + d.dy);
                        return !In(n) || (grid.IsWalkable(n) && !layout.Inside.Contains(n) && !gate.Contains(n));
                    }));
                    if (wall) { foreach (var t in comp) layout.Walls.Add(t); continue; }
                    layout.Buildings.Add((comp, NearestPlace(map, comp, b.BuildingReach)));
                }

            // 길: 성문 → 광장 → 각 작업장
            var walk = new System.Func<SimTile, bool>(t => In(t) && (grid.IsWalkable(t) || gate.Contains(t)));
            var plaza = map.Spawn != null ? SimTile.From(map.Spawn) : (SimTile?)null;
            if (plaza.HasValue)
            {
                foreach (var g in gate.OrderBy(t => t.X).ThenBy(t => t.Y).Take(1))
                    foreach (var t in Route(g, plaza.Value, walk)) layout.Path.Add(t);
                foreach (var key in map.Workplaces.Keys.OrderBy(k => k, System.StringComparer.Ordinal))
                    foreach (var t in Route(plaza.Value, SimTile.From(map.Workplaces[key][0]), walk)) layout.Path.Add(t);
                foreach (var t in Square(plaza.Value, b.PlazaRadius)) if (In(t) && grid.IsWalkable(t)) layout.Paving.Add(t);
            }

            // 성채 구역 돌바닥, 농장 밭
            if (map.Keep.Area.Count == 2)
            {
                var a = SimTile.From(map.Keep.Area[0]);
                var c = SimTile.From(map.Keep.Area[1]);
                for (int y = a.Y; y <= c.Y; y++)
                    for (int x = a.X; x <= c.X; x++) layout.Paving.Add(new SimTile(x, y));
            }
            if (map.Workplaces.TryGetValue("farm", out var farm))
                foreach (var p in farm)
                    foreach (var t in Square(SimTile.From(p), b.FieldRadius))
                        if (In(t) && grid.IsWalkable(t) && layout.Inside.Contains(t) && !layout.Path.Contains(t)) layout.Field.Add(t);

            PlaceProps(map, b, layout);
            return layout;
        }

        /// <summary>소품 하나: 종류, 칸 좌표(연속), 크기, 좌우 뒤집기, 변 방향(울타리), 위로 띄움(깃발).</summary>
        public struct Prop
        {
            public string Kind;
            public float X, Y;
            public float Scale;
            public bool Flip;
            public int Dir;
            public float Lift;
        }

        /// <summary>소품 배치 (09 9.8 W6 소품·건물 외관). 좌표 무늬(Noise)와 ID 순서만 쓴다.</summary>
        static void PlaceProps(MapDef map, PlaceholderArtBalance b, Layout layout)
        {
            var pb = b.Props ?? new PlaceholderPropsBalance();
            var grid = map.Grid;
            bool InGrid(SimTile t) => t.X >= 0 && t.Y >= 0 && t.X < grid.Width && t.Y < grid.Height;

            // 구조물(성벽·건물·탑) 칸, 비워 둘 칸
            var structures = new HashSet<SimTile>(layout.Walls);
            foreach (var (tiles, _) in layout.Buildings) foreach (var t in tiles) structures.Add(t);
            var reserved = new HashSet<SimTile>(layout.Path);
            reserved.UnionWith(layout.Field);
            reserved.UnionWith(layout.Paving);
            foreach (var z in map.Zones)
            {
                foreach (var sl in z.Slots) reserved.Add(SimTile.From(sl));
                if (z.Fallback != null && z.Fallback.Length == 2) reserved.Add(SimTile.From(z.Fallback));
            }
            foreach (var kv in map.Workplaces) foreach (var p in kv.Value) reserved.Add(SimTile.From(p));
            foreach (var g in map.GatePassage) reserved.Add(SimTile.From(g));
            var occupied = new HashSet<SimTile>();
            var plaza = map.Spawn != null ? SimTile.From(map.Spawn) : (SimTile?)null;

            // 광장 분수
            if (plaza.HasValue)
            {
                layout.Props.Add(new Prop { Kind = "fountain", X = plaza.Value.X, Y = plaza.Value.Y, Scale = 1f });
                foreach (var t in Square(plaza.Value, 1)) occupied.Add(t);
            }

            // 작업장 소품: 가까운 빈 칸부터 (같으면 y, x 순)
            foreach (var key in pb.Near.Keys.OrderBy(k => k, System.StringComparer.Ordinal))
            {
                if (!map.Workplaces.TryGetValue(key, out var pts) || pts.Count == 0) continue;
                var c = SimTile.From(pts[0]);
                var free = Square(c, pb.NearRadius)
                    .Where(t => InGrid(t) && grid.IsWalkable(t) && layout.Inside.Contains(t) && !reserved.Contains(t) && !occupied.Contains(t))
                    .OrderBy(t => (t.X - c.X) * (t.X - c.X) + (t.Y - c.Y) * (t.Y - c.Y)).ThenBy(t => t.Y).ThenBy(t => t.X).ToList();
                int i = 0;
                foreach (var kind in pb.Near[key])
                {
                    if (i >= free.Count) break;
                    var t = free[i++];
                    occupied.Add(t);
                    layout.Props.Add(new Prop { Kind = kind, X = t.X, Y = t.Y, Scale = 1f, Flip = Noise(t.X + 5, t.Y + 9) > 0.5f });
                }
            }

            // 밭: 작물 + 가장자리 울타리
            foreach (var t in layout.Field.OrderBy(t => t.Y).ThenBy(t => t.X))
            {
                int n = Mathf.Max(0, pb.CropsPerTile);
                for (int i = 0; i < n; i++)
                    layout.Props.Add(new Prop { Kind = "crop", X = t.X + (i + 0.5f) / n - 0.5f, Y = t.Y + (i % 2 == 0 ? -0.18f : 0.18f), Scale = 1f, Flip = i % 2 == 1 });
                for (int d = 0; d < Dirs.Length; d++)
                {
                    var nb = new SimTile(t.X + Dirs[d].dx, t.Y + Dirs[d].dy);
                    if (!layout.Field.Contains(nb) && !layout.Path.Contains(nb))
                        layout.Props.Add(new Prop { Kind = "fence", X = t.X, Y = t.Y, Dir = d, Scale = 1f });
                }
            }

            // 망루·성채 탑 깃발
            float top = b.TowerHeight + b.RoofHeight;
            var towerTiles = map.Towers.Select(tw => SimTile.From(tw.Pos)).ToList();
            if (map.Keep.Area.Count == 2)
            {
                var a = SimTile.From(map.Keep.Area[0]);
                var z = SimTile.From(map.Keep.Area[1]);
                towerTiles.AddRange(new[] { new SimTile(a.X, a.Y), new SimTile(z.X, a.Y), new SimTile(a.X, z.Y), new SimTile(z.X, z.Y) });
            }
            foreach (var t in towerTiles) layout.Props.Add(new Prop { Kind = "flag", X = t.X, Y = t.Y, Scale = 1f, Lift = top });
            structures.UnionWith(towerTiles);

            // 적 접근로(선분) 1칸 이내는 비운다
            var lanes = new HashSet<SimTile>();
            foreach (var key in map.Approaches.Keys.OrderBy(k => k, System.StringComparer.Ordinal))
            {
                var pts = map.Approaches[key];
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    var a = SimTile.From(pts[i]);
                    var z = SimTile.From(pts[i + 1]);
                    int steps = Mathf.Max(Mathf.Abs(z.X - a.X), Mathf.Abs(z.Y - a.Y));
                    for (int s = 0; s <= steps; s++)
                    {
                        float k = steps == 0 ? 0f : s / (float)steps;
                        var p = new SimTile(Mathf.RoundToInt(Mathf.Lerp(a.X, z.X, k)), Mathf.RoundToInt(Mathf.Lerp(a.Y, z.Y, k)));
                        foreach (var q in Square(p, 1)) lanes.Add(q);
                    }
                }
            }

            // 나무: 성 밖(여백 포함)은 촘촘히, 성 안 빈 풀밭은 드문드문
            int m = Mathf.Max(0, pb.Margin);
            for (int y = -m; y < grid.Height + m; y++)
                for (int x = -m; x < grid.Width + m; x++)
                {
                    var t = new SimTile(x, y);
                    if (InGrid(t) && !grid.IsWalkable(t)) continue;
                    if (reserved.Contains(t) || occupied.Contains(t) || lanes.Contains(t)) continue;
                    bool inside = layout.Inside.Contains(t);
                    if (Noise(x + 101, y + 57) >= (inside ? pb.TreeInside : pb.TreeOutside)) continue;
                    if (Square(t, pb.TreeClear).Any(structures.Contains)) continue;
                    if (inside && Square(t, 1).Any(reserved.Contains)) continue; // 성 안은 길·밭·자리에서 한 칸 띄운다
                    layout.Props.Add(new Prop
                    {
                        Kind = "tree",
                        X = x + (Noise(x + 13, y + 3) - 0.5f) * 0.4f,
                        Y = y + (Noise(x + 7, y + 21) - 0.5f) * 0.4f,
                        Scale = Mathf.Lerp(pb.TreeScaleMin, pb.TreeScaleMax, Noise(x + 31, y + 17)),
                        Flip = Noise(x + 5, y + 9) > 0.5f,
                    });
                }
        }

        static IEnumerable<SimTile> Square(SimTile c, int r)
        {
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++) yield return new SimTile(c.X + dx, c.Y + dy);
        }

        /// <summary>건물 덩어리 경계까지 체비셰프 거리가 가장 가까운 작업장 (같으면 ID 순). reach 밖이면 null.</summary>
        static string NearestPlace(MapDef map, List<SimTile> comp, int reach)
        {
            int x0 = comp.Min(t => t.X), x1 = comp.Max(t => t.X), y0 = comp.Min(t => t.Y), y1 = comp.Max(t => t.Y);
            string best = null;
            int bestD = int.MaxValue;
            foreach (var kv in map.Workplaces.OrderBy(k => k.Key, System.StringComparer.Ordinal))
                foreach (var p in kv.Value)
                {
                    int dx = p[0] < x0 ? x0 - p[0] : p[0] > x1 ? p[0] - x1 : 0;
                    int dy = p[1] < y0 ? y0 - p[1] : p[1] > y1 ? p[1] - y1 : 0;
                    int d = Mathf.Max(dx, dy);
                    if (d <= reach && d < bestD) { bestD = d; best = kv.Key; }
                }
            return best;
        }

        static IEnumerable<SimTile> Flood(SimTile start, System.Func<SimTile, bool> ok)
        {
            if (!ok(start)) yield break;
            var seen = new HashSet<SimTile> { start };
            var queue = new Queue<SimTile>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var t = queue.Dequeue();
                yield return t;
                foreach (var d in Dirs)
                {
                    var n = new SimTile(t.X + d.dx, t.Y + d.dy);
                    if (seen.Contains(n) || !ok(n)) continue;
                    seen.Add(n);
                    queue.Enqueue(n);
                }
            }
        }

        /// <summary>4방향 BFS 최단 경로 (이웃 순서 북·동·남·서). 길이 없으면 빈 목록.</summary>
        public static List<SimTile> Route(SimTile from, SimTile to, System.Func<SimTile, bool> ok)
        {
            var prev = new Dictionary<SimTile, SimTile>();
            var queue = new Queue<SimTile>();
            queue.Enqueue(from);
            prev[from] = from;
            while (queue.Count > 0)
            {
                var t = queue.Dequeue();
                if (t.Equals(to)) break;
                foreach (var d in Dirs)
                {
                    var n = new SimTile(t.X + d.dx, t.Y + d.dy);
                    if (prev.ContainsKey(n) || !ok(n)) continue;
                    prev[n] = t;
                    queue.Enqueue(n);
                }
            }
            var path = new List<SimTile>();
            if (!prev.ContainsKey(to)) return path;
            for (var t = to; !t.Equals(from); t = prev[t]) path.Add(t);
            path.Add(from);
            path.Reverse();
            return path;
        }

        /// <summary>칸마다 좌표로 정해지는 0~1 값 (지형 얼룩, 결정적).</summary>
        public static float Noise(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }

        // ---------- 스프라이트 ----------

        /// <summary>경계선 없는 흰 마름모 (128×64). 무늬: 0 없음, 1 밭 이랑, 2 돌바닥.</summary>
        public static Sprite Ground(int pattern)
        {
            const int w = 128, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            float cx = (w - 1) / 2f, cy = (h - 1) / 2f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float d = Mathf.Abs(x - cx) / (w / 2f) + Mathf.Abs(y - cy) / (h / 2f);
                    if (d > 1.02f) { px[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                    float v = 1f;
                    if (pattern == 1 && ((x + 2 * y) / 10) % 2 == 0) v = 0.82f;               // 이랑
                    if (pattern == 2 && (((x - 2 * y + 512) % 32 < 2) || ((x + 2 * y) % 32 < 2))) v = 0.8f; // 돌 줄눈
                    byte b = (byte)(255 * v);
                    px[y * w + x] = new Color32(b, b, b, 255);
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), w);
        }

        /// <summary>텍스처 위에 월드 좌표 다각형을 칠하는 작은 래스터라이저.</summary>
        sealed class Raster
        {
            public const float Ppu = 96f;
            readonly Color32[] _px;
            public readonly int W, H;
            public readonly Vector2 Min;

            public Raster(Vector2 min, Vector2 max)
            {
                Min = min - new Vector2(0.05f, 0.05f);
                W = Mathf.CeilToInt((max.x - Min.x + 0.05f) * Ppu) + 2;
                H = Mathf.CeilToInt((max.y - Min.y + 0.05f) * Ppu) + 2;
                _px = new Color32[W * H];
            }

            Vector2 P(Vector2 world) => (world - Min) * Ppu;

            public void Fill(Color c, params Vector2[] poly)
            {
                var pts = poly.Select(P).ToArray();
                int x0 = Mathf.Max(0, Mathf.FloorToInt(pts.Min(p => p.x))), x1 = Mathf.Min(W - 1, Mathf.CeilToInt(pts.Max(p => p.x)));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(pts.Min(p => p.y))), y1 = Mathf.Min(H - 1, Mathf.CeilToInt(pts.Max(p => p.y)));
                var c32 = (Color32)c;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                        if (Inside(pts, x + 0.5f, y + 0.5f)) _px[y * W + x] = c32;
            }

            public void Line(Color c, Vector2 a, Vector2 b, float width = 1.5f)
            {
                var pa = P(a);
                var pb = P(b);
                int steps = Mathf.CeilToInt(Vector2.Distance(pa, pb)) + 1;
                var c32 = (Color32)c;
                int r = Mathf.CeilToInt(width / 2f);
                for (int i = 0; i <= steps; i++)
                {
                    var p = Vector2.Lerp(pa, pb, i / (float)steps);
                    for (int dy = -r; dy < r; dy++)
                        for (int dx = -r; dx < r; dx++)
                        {
                            int x = Mathf.RoundToInt(p.x) + dx, y = Mathf.RoundToInt(p.y) + dy;
                            if (x >= 0 && y >= 0 && x < W && y < H && _px[y * W + x].a > 0) _px[y * W + x] = c32;
                        }
                }
            }

            static bool Inside(Vector2[] poly, float x, float y)
            {
                bool inside = false;
                for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                    if ((poly[i].y > y) != (poly[j].y > y) && x < (poly[j].x - poly[i].x) * (y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                        inside = !inside;
                return inside;
            }

            public Sprite ToSprite()
            {
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                tex.SetPixels32(_px);
                tex.Apply();
                return Sprite.Create(tex, new Rect(0, 0, W, H), Vector2.zero, Ppu);
            }
        }

        /// <summary>
        /// 바닥 네 모서리(월드)와 높이로 입체 상자 + 지붕을 그린 스프라이트. 스프라이트 원점(왼쪽 아래)의 월드 위치와
        /// 정렬에 쓸 바닥 앞쪽 점의 y를 함께 돌려준다.
        /// </summary>
        /// <summary>건물 외관: 문·창문 색, 굴뚝 (09 9.8 W6 소품·건물 외관).</summary>
        public sealed class Facade
        {
            public Color Door, Window, Chimney;
            public bool HasChimney;
        }

        public static (Sprite sprite, Vector2 origin, float frontY) Box(Vector2[] corners, float height, float roof, Color wall, Color top, bool hipRoof, Facade facade = null)
        {
            var west = corners.OrderBy(c => c.x).First();
            var east = corners.OrderByDescending(c => c.x).First();
            var south = corners.OrderBy(c => c.y).First();
            var north = corners.OrderByDescending(c => c.y).First();
            var up = new Vector2(0, height);
            var center = (west + east + south + north) / 4f + up;
            var apex = center + new Vector2(0, roof);
            var chimneyBase = Vector2.Lerp(apex, east + up, 0.42f);
            float maxY = Mathf.Max(north.y + height, apex.y);
            if (facade != null && facade.HasChimney && hipRoof) maxY = Mathf.Max(maxY, chimneyBase.y + 0.36f);
            var max = new Vector2(east.x, maxY);
            var r = new Raster(new Vector2(west.x, south.y), max);
            var edge = Color.Lerp(wall, Color.black, 0.55f);

            r.Fill(Shade(wall, 0.78f), west, south, south + up, west + up);   // 왼쪽 벽
            r.Fill(Shade(wall, 0.94f), south, east, east + up, south + up);   // 오른쪽 벽
            if (facade != null) Facades(r, facade, edge, west, south, east, height);
            if (hipRoof && roof > 0f)
            {
                r.Fill(Shade(top, 1.08f), north + up, west + up, apex);
                r.Fill(Shade(top, 1.0f), north + up, east + up, apex);
                r.Fill(Shade(top, 0.86f), west + up, south + up, apex);
                r.Fill(Shade(top, 0.72f), south + up, east + up, apex);
                r.Line(edge, west + up, apex);
                r.Line(edge, south + up, apex);
                r.Line(edge, east + up, apex);
            }
            else r.Fill(top, west + up, south + up, east + up, north + up);
            r.Line(edge, west, south);
            r.Line(edge, south, east);
            r.Line(edge, south, south + up);
            r.Line(edge, west + up, south + up);
            r.Line(edge, south + up, east + up);
            if (facade != null && facade.HasChimney && hipRoof && roof > 0f)
            {
                // 굴뚝: 지붕 오른쪽 면 위 작은 기둥 (두 면 명암 + 어두운 윗면)
                var cb = chimneyBase;
                r.Fill(Shade(facade.Chimney, 0.8f), cb + new Vector2(-0.07f, -0.06f), cb + new Vector2(0f, -0.09f), cb + new Vector2(0f, 0.3f), cb + new Vector2(-0.07f, 0.33f));
                r.Fill(facade.Chimney, cb + new Vector2(0f, -0.09f), cb + new Vector2(0.07f, -0.06f), cb + new Vector2(0.07f, 0.33f), cb + new Vector2(0f, 0.3f));
                r.Fill(Shade(facade.Chimney, 0.45f), cb + new Vector2(-0.07f, 0.33f), cb + new Vector2(0f, 0.3f), cb + new Vector2(0.07f, 0.33f), cb + new Vector2(0f, 0.36f));
            }
            return (r.ToSprite(), r.Min, south.y);
        }

        /// <summary>오른쪽(남동) 벽 가운데 문, 두 벽에 길이에 따라 창문.</summary>
        static void Facades(Raster r, Facade f, Color edge, Vector2 west, Vector2 south, Vector2 east, float h)
        {
            Vector2 At(Vector2 a, Vector2 b, float u, float v) => a + (b - a) * u + new Vector2(0f, v);
            void Quad(Color c, Vector2 a, Vector2 b, float u0, float u1, float v0, float v1) =>
                r.Fill(c, At(a, b, u0, v0), At(a, b, u1, v0), At(a, b, u1, v1), At(a, b, u0, v1));
            void Window(Vector2 a, Vector2 b, float u, float len)
            {
                float hw = 0.08f / len, fw = 0.105f / len;
                Quad(edge, a, b, u - fw, u + fw, h * 0.4f, h * 0.76f);
                Quad(f.Window, a, b, u - hw, u + hw, h * 0.44f, h * 0.72f);
                Quad(edge, a, b, u - 0.012f / len, u + 0.012f / len, h * 0.44f, h * 0.72f); // 창살
            }
            float leftLen = Vector2.Distance(west, south), rightLen = Vector2.Distance(south, east);
            int nl = Mathf.Max(1, Mathf.FloorToInt(leftLen / 0.7f));
            for (int i = 0; i < nl; i++) Window(west, south, (i + 0.5f) / nl, leftLen);
            int nr = Mathf.Max(1, Mathf.FloorToInt(rightLen / 0.7f));
            for (int i = 0; i < nr; i++)
            {
                float u = (i + 0.5f) / nr;
                if (Mathf.Abs(u - 0.5f) * rightLen < 0.26f) continue; // 문 자리
                Window(south, east, u, rightLen);
            }
            float dh = 0.14f / rightLen, dv = Mathf.Min(0.56f, h * 0.62f);
            Quad(edge, south, east, 0.5f - dh - 0.025f / rightLen, 0.5f + dh + 0.025f / rightLen, 0f, dv + 0.03f);
            Quad(f.Door, south, east, 0.5f - dh, 0.5f + dh, 0f, dv);
        }

        /// <summary>칸 변 하나의 울타리(기둥 둘 + 가로대 둘). a·b는 변 양 끝(월드).</summary>
        public static (Sprite sprite, Vector2 origin, float frontY) Fence(Vector2 a, Vector2 b, Color wood)
        {
            var r = new Raster(Vector2.Min(a, b) - new Vector2(0.04f, 0f), Vector2.Max(a, b) + new Vector2(0.04f, 0.26f));
            var dark = Color.Lerp(wood, Color.black, 0.45f);
            foreach (float hgt in new[] { 0.08f, 0.17f })
            {
                r.Fill(dark, a + new Vector2(0, hgt - 0.025f), b + new Vector2(0, hgt - 0.025f), b + new Vector2(0, hgt + 0.025f), a + new Vector2(0, hgt + 0.025f));
                r.Fill(wood, a + new Vector2(0, hgt - 0.012f), b + new Vector2(0, hgt - 0.012f), b + new Vector2(0, hgt + 0.018f), a + new Vector2(0, hgt + 0.018f));
            }
            foreach (var p in new[] { a, b, Vector2.Lerp(a, b, 0.5f) })
            {
                r.Fill(dark, p + new Vector2(-0.03f, 0f), p + new Vector2(0.03f, 0f), p + new Vector2(0.03f, 0.24f), p + new Vector2(-0.03f, 0.24f));
                r.Fill(wood, p + new Vector2(-0.018f, 0.01f), p + new Vector2(0.018f, 0.01f), p + new Vector2(0.018f, 0.225f), p + new Vector2(-0.018f, 0.225f));
            }
            return (r.ToSprite(), r.Min, Mathf.Min(a.y, b.y));
        }

        // ---------- 소품 (09 9.8 W6 소품·건물 외관) ----------

        /// <summary>거리 함수(SDF)로 도형을 겹쳐 칠하는 작은 캔버스. 나중에 칠한 것이 위, 테두리는 어두운 갈색.</summary>
        internal sealed class Canvas
        {
            readonly Color32[] _px;
            readonly int _w, _h;
            static readonly Color32 Outline = new Color32(40, 30, 22, 255);
            public Canvas(int w, int h) { _w = w; _h = h; _px = new Color32[w * h]; }

            public void Shape(System.Func<float, float, float> sdf, Color fill, bool outline = true)
            {
                var c = (Color32)fill;
                for (int y = 0; y < _h; y++)
                    for (int x = 0; x < _w; x++)
                    {
                        float d = sdf(x + 0.5f, y + 0.5f);
                        if (d < -0.5f) Blend(x, y, c);
                        else if (outline && d < 1.2f) Blend(x, y, Outline);
                    }
            }

            void Blend(int x, int y, Color32 c)
            {
                int i = y * _w + x;
                if (c.a == 255 || _px[i].a == 0) { _px[i] = c.a == 255 ? c : new Color32(c.r, c.g, c.b, (byte)Mathf.Max(_px[i].a, c.a)); return; }
                _px[i] = Color32.Lerp(_px[i], new Color32(c.r, c.g, c.b, _px[i].a), c.a / 255f);
            }

            public Sprite ToSprite(float footY, float ppu, float pivotX = 0.5f)
            {
                var tex = new Texture2D(_w, _h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                tex.SetPixels32(_px);
                tex.Apply();
                return Sprite.Create(tex, new Rect(0, 0, _w, _h), new Vector2(pivotX, footY / _h), ppu);
            }
        }

        internal static System.Func<float, float, float> Circle(float cx, float cy, float r) => (x, y) => Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy)) - r;
        internal static System.Func<float, float, float> Oval(float cx, float cy, float rx, float ry) =>
            (x, y) => (new Vector2((x - cx) / rx, (y - cy) / ry).magnitude - 1f) * Mathf.Min(rx, ry);
        internal static System.Func<float, float, float> RBox(float cx, float cy, float hx, float hy, float rr) => (x, y) => RoundedBox(x - cx, y - cy, hx, hy, rr);
        internal static System.Func<float, float, float> Union(params System.Func<float, float, float>[] fs) => (x, y) => fs.Min(f => f(x, y));
        /// <summary>선분 a→b에서 반지름 r인 굵은 선.</summary>
        internal static System.Func<float, float, float> Seg(float ax, float ay, float bx, float by, float r) => (x, y) =>
        {
            var a = new Vector2(ax, ay);
            var ab = new Vector2(bx, by) - a;
            var p = new Vector2(x, y) - a;
            float t = Mathf.Clamp01(Vector2.Dot(p, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
            return (p - ab * t).magnitude - r;
        };
        static readonly Color Soft = new Color(0f, 0f, 0f, 0.28f);

        static readonly Dictionary<string, Sprite> _props = new Dictionary<string, Sprite>();

        /// <summary>그릴 줄 아는 소품 종류 (데이터 검증용).</summary>
        public static readonly string[] PropKinds = { "tree", "crop", "fence", "fountain", "flag", "barrel", "sack", "dummy", "crate", "table", "anvil" };

        /// <summary>종류별 소품 스프라이트(발이 피벗). 나무·작물·분수·통·자루·허수아비·깃발. 상자·탁자·모루는 Box로 그린다.</summary>
        public static Sprite PropSprite(string kind, PlaceholderPropsBalance pb, Color stone)
        {
            if (_props.TryGetValue(kind, out var cached) && cached != null) return cached;
            Sprite s = null;
            switch (kind)
            {
                case "tree":
                {
                    var c = new Canvas(64, 92);
                    c.Shape(Oval(32, 7, 22, 6), Soft, false);
                    c.Shape(RBox(32, 18, 5, 13, 2), Hex(pb.Trunk));
                    c.Shape(Union(Circle(19, 44, 15), Circle(45, 44, 15), Circle(32, 62, 20), Circle(32, 44, 17)), Hex(pb.LeafDark));
                    c.Shape(Union(Circle(28, 66, 12), Circle(19, 49, 8), Circle(42, 52, 7)), Hex(pb.Leaf), false);
                    s = c.ToSprite(7, 70f);
                    break;
                }
                case "crop":
                {
                    var c = new Canvas(26, 24);
                    var leaf = Hex(pb.Crop);
                    c.Shape(RBox(13, 7, 1.5f, 6, 1), Color.Lerp(leaf, Color.black, 0.3f), false);
                    c.Shape(Oval(7, 12, 6, 3), leaf);
                    c.Shape(Oval(19, 14, 6, 3), leaf);
                    c.Shape(Oval(13, 18, 3, 5.5f), leaf);
                    s = c.ToSprite(2, 96f);
                    break;
                }
                case "fountain":
                {
                    var c = new Canvas(100, 86);
                    var water = Hex(pb.Water);
                    c.Shape(Oval(50, 18, 44, 15), Color.Lerp(stone, Color.black, 0.25f));
                    c.Shape(Oval(50, 25, 44, 15), stone);
                    c.Shape(Oval(50, 26, 36, 10.5f), water, false);
                    c.Shape(RBox(50, 40, 5, 14, 2), stone);
                    c.Shape(Oval(50, 54, 15, 5), stone);
                    var spray = Color.Lerp(water, Color.white, 0.45f);
                    c.Shape(Circle(50, 64, 5.5f), spray, false);
                    c.Shape(Union(Circle(39, 52, 2.5f), Circle(61, 52, 2.5f), Circle(33, 40, 2.2f), Circle(67, 40, 2.2f)), spray, false);
                    s = c.ToSprite(6, 74f); // 광장 중심이 보이게 조금 크게
                    break;
                }
                case "barrel":
                {
                    var c = new Canvas(30, 40);
                    var wood = Hex(pb.Wood);
                    c.Shape(Oval(15, 4, 13, 4), Soft, false);
                    c.Shape(RBox(15, 18, 11, 14, 5), wood);
                    c.Shape(Union(RBox(15, 10, 11, 1.3f, 0), RBox(15, 26, 11, 1.3f, 0)), Hex(pb.Iron), false);
                    c.Shape(Oval(15, 31, 9.5f, 3.2f), Color.Lerp(wood, Color.white, 0.2f));
                    s = c.ToSprite(4, 96f);
                    break;
                }
                case "sack":
                {
                    var c = new Canvas(32, 32);
                    var straw = Hex(pb.Straw);
                    c.Shape(Oval(16, 4, 13, 3.5f), Soft, false);
                    c.Shape(Union(Oval(16, 13, 12, 10), RBox(16, 25, 4, 3.5f, 1.5f)), straw);
                    c.Shape(RBox(16, 21.5f, 5, 1.2f, 0), Hex(pb.Trunk), false);
                    s = c.ToSprite(3, 96f);
                    break;
                }
                case "dummy":
                {
                    var c = new Canvas(40, 72);
                    var wood = Hex(pb.Wood);
                    var straw = Hex(pb.Straw);
                    c.Shape(Oval(20, 4, 12, 3.5f), Soft, false);
                    c.Shape(RBox(20, 22, 2.5f, 20, 1), wood);
                    c.Shape(RBox(20, 42, 16, 2.5f, 1), wood);
                    c.Shape(Oval(20, 37, 8, 11), straw);
                    c.Shape(Circle(20, 56, 8), straw);
                    c.Shape(Circle(20, 37, 3.5f), Hex(pb.Flag), false); // 과녁
                    s = c.ToSprite(3, 80f);
                    break;
                }
                case "flag":
                {
                    var c = new Canvas(40, 52);
                    c.Shape(RBox(4, 26, 1.6f, 25, 1), Hex(pb.Iron));
                    c.Shape(RBox(19, 41, 13, 8, 1), Hex(pb.Flag));
                    c.Shape(RBox(19, 41, 13, 1.5f, 0), Hex(pb.Straw), false);
                    s = c.ToSprite(0, 96f, 4f / 40f);
                    break;
                }
            }
            _props[kind] = s;
            return s;
        }

        static Color Shade(Color c, float k) => new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), 1f);

        /// <summary>칸 사각형(타일 좌표, 포함 범위)의 바닥 네 모서리(월드).</summary>
        public static Vector2[] Footprint(Grid grid, float x0, float y0, float x1, float y1) => new[]
        {
            (Vector2)IsoMapping.ToWorld(grid, x0 - 0.5f, y0 - 0.5f), (Vector2)IsoMapping.ToWorld(grid, x1 + 0.5f, y0 - 0.5f),
            (Vector2)IsoMapping.ToWorld(grid, x1 + 0.5f, y1 + 0.5f), (Vector2)IsoMapping.ToWorld(grid, x0 - 0.5f, y1 + 0.5f),
        };

        // ---------- 사람 ----------

        static Sprite _body, _head, _hair, _eyes, _shadow, _ring, _bubble, _arrow, _ears, _beard, _tusks;

        // 2등신 (09 9.8 W6 일상 표현): 캔버스 48×84, 발이 피벗. 머리 중심 (24, 54) 반지름 16, 몸통은 작게.
        const int PW = 48, PH = 84;
        static readonly Vector2 HeadCenter = new Vector2(24, 56);
        const float HeadRadius = 16f;

        /// <summary>몸(둥근 몸통 + 다리), 흰색(직무 색으로 물들인다). 발이 피벗.</summary>
        public static Sprite Body => _body != null ? _body : _body = Person(Part.Body);
        /// <summary>얼굴 원, 흰색(피부색).</summary>
        public static Sprite Head => _head != null ? _head : _head = Person(Part.Head);
        /// <summary>머리카락: 정수리 덮개 + 오른쪽으로 내린 앞머리(좌우 뒤집어 보는 방향을 보인다).</summary>
        public static Sprite Hair => _hair != null ? _hair : _hair = Person(Part.Hair);
        /// <summary>눈 두 점(오른쪽으로 치우침), 색 그대로.</summary>
        public static Sprite Eyes => _eyes != null ? _eyes : _eyes = Person(Part.Eyes);
        /// <summary>종족 얼굴 (09 9.8 W6 종족 얼굴): 뾰족 귀(흰색, 피부색), 수염(흰색, 머리카락 색), 엄니(색 그대로).</summary>
        public static Sprite Ears => _ears != null ? _ears : _ears = Person(Part.Ears);
        public static Sprite Beard => _beard != null ? _beard : _beard = Person(Part.Beard);
        public static Sprite Tusks => _tusks != null ? _tusks : _tusks = Person(Part.Tusks);
        public static Sprite Shadow => _shadow != null ? _shadow : _shadow = Ellipse(64, 32, new Color(0f, 0f, 0f, 0.35f), false, 110f);
        public static Sprite Ring => _ring != null ? _ring : _ring = Ellipse(80, 40, Color.white, true, 100f);
        /// <summary>머리 위 아이콘 원(흰 바탕 + 갈색 테두리).</summary>
        public static Sprite IconBubble => _bubble != null ? _bubble : _bubble = Bubble(40);
        /// <summary>선택 화살표 ▼ (흰색, 금색으로 물들인다).</summary>
        public static Sprite Arrow => _arrow != null ? _arrow : _arrow = Triangle(32, 24);

        enum Part { Body, Head, Hair, Eyes, Ears, Beard, Tusks }

        static Sprite Person(Part part)
        {
            var tex = new Texture2D(PW, PH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[PW * PH];
            var outline = new Color32(40, 30, 22, 255);
            for (int y = 0; y < PH; y++)
                for (int x = 0; x < PW; x++)
                {
                    float fx = x + 0.5f, fy = y + 0.5f;
                    var p = new Vector2(fx, fy);
                    float head = Vector2.Distance(p, HeadCenter) - HeadRadius;
                    float d;
                    switch (part)
                    {
                        case Part.Head: d = head; break;
                        case Part.Hair:
                            // 정수리 덮개(머리보다 조금 큰 원의 위쪽) + 오른쪽 앞머리
                            float cap = Mathf.Max(Vector2.Distance(p, HeadCenter + new Vector2(-1, 2)) - (HeadRadius + 1.5f), 56f - fy);
                            float bang = RoundedBox(fx - 32, fy - 62, 7f, 5f, 4f); // 눈을 가리지 않게 위로
                            d = Mathf.Min(cap, Mathf.Max(bang, head - 1.5f));
                            break;
                        case Part.Eyes:
                            d = Mathf.Min(Vector2.Distance(p, new Vector2(21, 50)), Vector2.Distance(p, new Vector2(30, 50))) - 3f;
                            break;
                        case Part.Ears: // 머리 양옆에서 위·바깥으로 뾰족하게
                            d = Mathf.Min(SegDist(p, new Vector2(10, 55), new Vector2(3, 65)) - 2.6f, SegDist(p, new Vector2(38, 55), new Vector2(45, 65)) - 2.6f);
                            break;
                        case Part.Beard: // 얼굴 아래쪽(눈 아래)을 조금 넓게 덮는다
                            d = Mathf.Max(Vector2.Distance(p, HeadCenter + new Vector2(1, -2)) - (HeadRadius + 1.5f), fy - 46.5f);
                            break;
                        case Part.Tusks: // 입 양쪽 위로 솟은 흰 엄니 둘
                            d = Mathf.Min(RoundedBox(fx - 22, fy - 45, 1.4f, 2.6f, 1.2f), RoundedBox(fx - 31, fy - 45, 1.4f, 2.6f, 1.2f));
                            break;
                        default:
                            float torso = RoundedBox(fx - 24, fy - 26, 10.5f, 11f, 5f);
                            float legs = Mathf.Min(RoundedBox(fx - 19.5f, fy - 7, 3.8f, 7f, 2.5f), RoundedBox(fx - 28.5f, fy - 7, 3.8f, 7f, 2.5f));
                            d = Mathf.Min(torso, legs);
                            break;
                    }
                    if (part == Part.Eyes)
                    {
                        px[y * PW + x] = d < 0.5f ? new Color32(35, 25, 20, (byte)(255 * Mathf.Clamp01(0.5f - d + 0.5f))) : new Color32(0, 0, 0, 0);
                        continue;
                    }
                    if (d > 1.5f) px[y * PW + x] = new Color32(0, 0, 0, 0);
                    else if (d > -0.5f) px[y * PW + x] = outline;
                    else
                    {
                        byte v = (byte)(fx < 24 ? 255 : 232); // 오른쪽을 살짝 어둡게
                        px[y * PW + x] = new Color32(v, v, v, 255);
                    }
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, PW, PH), new Vector2(0.5f, 0f), 72f); // 키 약 1.17칸 (사람이 주인공으로 보이게)
        }

        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        static Sprite Bubble(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            float c = size / 2f, r = size / 2f - 1.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(c, c)) - r;
                    px[y * size + x] = d > 0.5f ? new Color32(0, 0, 0, 0) : d > -2.5f ? new Color32(90, 66, 45, 255) : new Color32(255, 251, 240, 255);
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 70f);
        }

        static Sprite Triangle(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float t = (y + 0.5f) / h;                 // 0 = 아래 꼭짓점
                    float half = t * (w / 2f - 2f);
                    float dx = Mathf.Abs(x + 0.5f - w / 2f);
                    px[y * w + x] = dx <= half ? (dx >= half - 2.5f || y >= h - 3 ? new Color32(90, 66, 45, 255) : new Color32(255, 255, 255, 255)) : new Color32(0, 0, 0, 0);
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0f), 90f);
        }

        /// <summary>"글자|색[|그림 아이콘 ID]" 데이터 → (글자, 색). 형식이 틀리면 null.</summary>
        public static (string glyph, Color color)? Icon(string spec)
        {
            if (string.IsNullOrEmpty(spec)) return null;
            var parts = spec.Split('|');
            if (parts.Length < 2 || parts[0].Length == 0) return null;
            return (parts[0], Hex(parts[1]));
        }

        /// <summary>"글자|색|그림 아이콘 ID"의 그림 ID (09 9.8 W6 맵 그림 아이콘). 없으면 null.</summary>
        public static string IconId(string spec)
        {
            if (string.IsNullOrEmpty(spec)) return null;
            var parts = spec.Split('|');
            return parts.Length >= 3 && parts[2].Length > 0 ? parts[2] : null;
        }

        /// <summary>주민의 머리카락 색: 원형 ID 해시로 팔레트에서 고른다(실행마다 같다).</summary>
        public static Color HairColor(PlaceholderArtBalance art, string archetypeId)
        {
            if (art.Hair.Count == 0) return Color.gray;
            uint hash = 2166136261u; // FNV-1a: 글자 합보다 원형마다 고르게 퍼진다
            foreach (char ch in archetypeId ?? "") hash = unchecked((hash ^ ch) * 16777619u);
            return Hex(art.Hair[(int)(hash % (uint)art.Hair.Count)]);
        }

        internal static float RoundedBox(float x, float y, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(x) - hx + r, qy = Mathf.Abs(y) - hy + r;
            return new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - r;
        }

        static Sprite Ellipse(int w, int h, Color c, bool ring, float ppu)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = (x + 0.5f - w / 2f) / (w / 2f), dy = (y + 0.5f - h / 2f) / (h / 2f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = ring ? Mathf.Clamp01(1f - Mathf.Abs(d - 0.85f) * 12f) : Mathf.Clamp01((1f - d) * 4f);
                    px[y * w + x] = new Color(c.r, c.g, c.b, c.a * a);
                }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), ppu);
        }
    }
}
