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
            return layout;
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
        public static (Sprite sprite, Vector2 origin, float frontY) Box(Vector2[] corners, float height, float roof, Color wall, Color top, bool hipRoof)
        {
            var west = corners.OrderBy(c => c.x).First();
            var east = corners.OrderByDescending(c => c.x).First();
            var south = corners.OrderBy(c => c.y).First();
            var north = corners.OrderByDescending(c => c.y).First();
            var up = new Vector2(0, height);
            var center = (west + east + south + north) / 4f + up;
            var apex = center + new Vector2(0, roof);
            var max = new Vector2(east.x, Mathf.Max(north.y + height, apex.y));
            var r = new Raster(new Vector2(west.x, south.y), max);
            var edge = Color.Lerp(wall, Color.black, 0.55f);

            r.Fill(Shade(wall, 0.78f), west, south, south + up, west + up);   // 왼쪽 벽
            r.Fill(Shade(wall, 0.94f), south, east, east + up, south + up);   // 오른쪽 벽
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
            return (r.ToSprite(), r.Min, south.y);
        }

        static Color Shade(Color c, float k) => new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), 1f);

        /// <summary>칸 사각형(타일 좌표, 포함 범위)의 바닥 네 모서리(월드).</summary>
        public static Vector2[] Footprint(Grid grid, float x0, float y0, float x1, float y1) => new[]
        {
            (Vector2)IsoMapping.ToWorld(grid, x0 - 0.5f, y0 - 0.5f), (Vector2)IsoMapping.ToWorld(grid, x1 + 0.5f, y0 - 0.5f),
            (Vector2)IsoMapping.ToWorld(grid, x1 + 0.5f, y1 + 0.5f), (Vector2)IsoMapping.ToWorld(grid, x0 - 0.5f, y1 + 0.5f),
        };

        // ---------- 사람 ----------

        static Sprite _body, _head, _hair, _eyes, _shadow, _ring, _bubble, _arrow;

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
        public static Sprite Shadow => _shadow != null ? _shadow : _shadow = Ellipse(64, 32, new Color(0f, 0f, 0f, 0.35f), false, 110f);
        public static Sprite Ring => _ring != null ? _ring : _ring = Ellipse(80, 40, Color.white, true, 100f);
        /// <summary>머리 위 아이콘 원(흰 바탕 + 갈색 테두리).</summary>
        public static Sprite IconBubble => _bubble != null ? _bubble : _bubble = Bubble(40);
        /// <summary>선택 화살표 ▼ (흰색, 금색으로 물들인다).</summary>
        public static Sprite Arrow => _arrow != null ? _arrow : _arrow = Triangle(32, 24);

        enum Part { Body, Head, Hair, Eyes }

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

        /// <summary>"글자|색" 데이터 → (글자, 색). 형식이 틀리면 null.</summary>
        public static (string glyph, Color color)? Icon(string spec)
        {
            if (string.IsNullOrEmpty(spec)) return null;
            int bar = spec.IndexOf('|');
            if (bar <= 0) return null;
            return (spec.Substring(0, bar), Hex(spec.Substring(bar + 1)));
        }

        /// <summary>주민의 머리카락 색: 원형 ID 글자 합으로 팔레트에서 고른다(실행마다 같다).</summary>
        public static Color HairColor(PlaceholderArtBalance art, string archetypeId)
        {
            if (art.Hair.Count == 0) return Color.gray;
            int sum = 0;
            foreach (char ch in archetypeId ?? "") sum += ch;
            return Hex(art.Hair[sum % art.Hair.Count]);
        }

        static float RoundedBox(float x, float y, float hx, float hy, float r)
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
