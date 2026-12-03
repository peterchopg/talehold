using System;
using System.Collections.Generic;
using System.Linq;
using SimTile = Talehold.Data.Tile;

namespace Talehold.Data
{
    public static class MapScenery
    {
        public const string TreeKind = "tree";
        public const string RockKind = "rock";
        static float Lerp(float a, float b, float t) => a + (b - a) * t;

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
            /// <summary>야외 장소 마당 칸 → 땅 종류(09 9.0.6 야외 장소). 밭·길보다 뒤에 정한다.</summary>
            public Dictionary<SimTile, string> Yards = new Dictionary<SimTile, string>();
            /// <summary>소품(나무·작물·울타리·분수·작업장 소품·깃발), 놓은 순서대로.</summary>
            public List<Prop> Props = new List<Prop>();
        }

        static readonly (int dx, int dy)[] Dirs = { (0, -1), (1, 0), (0, 1), (-1, 0) }; // 북·동·남·서

        static IEnumerable<SimTile> Rectangle(int[] rect)
        {
            for (int y = rect[1]; y < rect[1] + rect[3]; y++)
                for (int x = rect[0]; x < rect[0] + rect[2]; x++)
                    yield return new SimTile(x, y);
        }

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
            if (map.OldGrowth != null)
                layout.Walls.UnionWith(map.OldGrowth.Walls.Select(SimTile.From));
            var seen = new HashSet<SimTile>();
            if (map.Terrain is { } terrain)
            {
                layout.Walls.UnionWith(terrain.Walls.Select(SimTile.From));
                seen.UnionWith(terrain.Features.Where(f => !f.Walkable).SelectMany(f => f.Tiles).Select(SimTile.From));
            }
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                {
                    var start = new SimTile(x, y);
                    if (grid.IsWalkable(start) || seen.Contains(start) || layout.Walls.Contains(start)) continue;
                    var comp = Flood(start, t => In(t) && !grid.IsWalkable(t) && !seen.Contains(t) && !layout.Walls.Contains(t)).ToList();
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
                {
                    var points = map.Workplaces[key];
                    if (points.Count == 0 || ((key == "farm" || key == "training_ground") &&
                        map.FacilityIds?.Contains(key) == true && map.OutdoorFacilityPlots?.ContainsKey(key) != true)) continue;
                    foreach (var t in Route(plaza.Value, SimTile.From(points[0]), walk)) layout.Path.Add(t);
                }
                foreach (var t in Square(plaza.Value, b.PlazaRadius)) if (In(t) && grid.IsWalkable(t)) layout.Paving.Add(t);
            }
            if (map.OldGrowth != null)
                layout.Path.UnionWith(map.OldGrowth.Trails.Select(SimTile.From));
            if (map.Terrain != null)
                layout.Path.UnionWith(map.Terrain.Trails.SelectMany(t => t).Select(SimTile.From));

            // 성채 구역 돌바닥, 농장 밭
            if (map.Keep.Area.Count == 2)
            {
                var a = SimTile.From(map.Keep.Area[0]);
                var c = SimTile.From(map.Keep.Area[1]);
                for (int y = a.Y; y <= c.Y; y++)
                    for (int x = a.X; x <= c.X; x++) layout.Paving.Add(new SimTile(x, y));
            }
            bool Available(SimTile tile) => In(tile) && grid.IsWalkable(tile) && layout.Inside.Contains(tile);
            bool IsFacility(string id) => map.FacilityIds?.Contains(id) == true;
            if (map.OutdoorFacilityPlots?.TryGetValue("farm", out var farmPlot) == true)
            {
                foreach (var tile in Rectangle(farmPlot))
                    if (Available(tile)) layout.Field.Add(tile);
            }
            else if (!IsFacility("farm") && map.Workplaces.TryGetValue("farm", out var farm))
            {
                foreach (var pos in farm)
                    foreach (var tile in Square(SimTile.From(pos), b.FieldRadius))
                        if (Available(tile) && !layout.Path.Contains(tile)) layout.Field.Add(tile);
            }

            foreach (var yard in b.Yards ?? new List<YardDef>())
            {
                if (yard?.Place == null) continue;
                IEnumerable<SimTile> tiles;
                if (map.OutdoorFacilityPlots?.TryGetValue(yard.Place, out var plot) == true)
                    tiles = Rectangle(plot);
                else if (!IsFacility(yard.Place) && map.Workplaces.TryGetValue(yard.Place, out var points) && points.Count > 0)
                {
                    var center = SimTile.From(points[0]);
                    tiles = Rectangle(new[] { center.X - yard.HalfWidth, center.Y - yard.HalfHeight, yard.HalfWidth * 2 + 1, yard.HalfHeight * 2 + 1 });
                }
                else continue;

                foreach (var tile in tiles)
                    if (Available(tile) && !layout.Field.Contains(tile) && !layout.Yards.ContainsKey(tile))
                        layout.Yards[tile] = yard.Ground;
            }

            PlaceProps(map, b, layout);
            foreach (var tile in map.Rocks ?? map.RockTiles.Select(SimTile.From))
                layout.Props.Add(new Prop { Kind = RockKind, X = tile.X, Y = tile.Y, Scale = 1f });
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
            public SimTile Tile => new SimTile((int)Math.Round(X), (int)Math.Round(Y));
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
            if (map.OldGrowth != null)
            {
                var meadow = map.OldGrowth;
                reserved.UnionWith(meadow.Herbs.Select(SimTile.From));
                foreach (var p in meadow.Areas.SelectMany(a => a.Trees.Append(a.Access)))
                    reserved.UnionWith(Square(SimTile.From(p), meadow.WorkClearRadius));
                foreach (var p in meadow.Trails)
                    reserved.UnionWith(Square(SimTile.From(p), meadow.TrailClearRadius));
            }
            if (map.Terrain is { } terrain)
            {
                reserved.UnionWith(terrain.Features.SelectMany(f => f.Tiles).Select(SimTile.From));
                foreach (var p in terrain.Sites.SelectMany(s => s.Resources.Prepend(s.Access)).Concat(terrain.Trails.SelectMany(t => t)))
                    reserved.UnionWith(Square(SimTile.From(p), terrain.TrailClearRadius));
            }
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
                if (map.FacilityIds != null && map.FacilityIds.Contains(key) && !map.Furniture.Any(p => p.Place == key) && !map.Buildings.Any(b => b.Place == key))
                    continue; // 아직 짓지 않은 시설 곁에는 소품을 두지 않는다 (지을 칸을 막지 않게, 23.4)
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

            reserved.UnionWith(layout.Yards.Keys); // 작업장 곁 소품 뒤로는 마당을 비워 둔다(나무를 심지 않는다)

            // 밭: 작물 + 가장자리 울타리
            foreach (var t in layout.Field.OrderBy(t => t.Y).ThenBy(t => t.X))
            {
                int n = Math.Max(0, pb.CropsPerTile);
                for (int i = 0; i < n; i++)
                    layout.Props.Add(new Prop { Kind = "crop", X = t.X + (i + 0.5f) / n - 0.5f, Y = t.Y + (i % 2 == 0 ? -0.18f : 0.18f), Scale = 1f, Flip = i % 2 == 1 });
                for (int d = 0; d < Dirs.Length; d++)
                {
                    var nb = new SimTile(t.X + Dirs[d].dx, t.Y + Dirs[d].dy);
                    if (!layout.Field.Contains(nb) && !layout.Path.Contains(t) && !layout.Path.Contains(nb))
                        layout.Props.Add(new Prop { Kind = "fence", X = t.X, Y = t.Y, Dir = d, Scale = 1f });
                }
            }

            // 마당 울타리: 울타리를 두는 마당의 가장자리 변(이웃이 같은 마당이 아니고 길도 아닌 쪽). 길이 지나는 곳은 입구로 비운다.
            foreach (var y in b.Yards ?? new List<YardDef>())
            {
                if (y?.Place == null || !y.Fence) continue;
                foreach (var kv in layout.Yards.Where(kv => kv.Value == y.Ground).OrderBy(kv => kv.Key.Y).ThenBy(kv => kv.Key.X))
                {
                    var t = kv.Key;
                    if (layout.Path.Contains(t)) continue;
                    for (int d = 0; d < Dirs.Length; d++)
                    {
                        var nb = new SimTile(t.X + Dirs[d].dx, t.Y + Dirs[d].dy);
                        if ((!layout.Yards.TryGetValue(nb, out var g) || g != y.Ground) && !layout.Path.Contains(nb))
                            layout.Props.Add(new Prop { Kind = "fence", X = t.X, Y = t.Y, Dir = d, Scale = 1f });
                    }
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
                    int steps = Math.Max(Math.Abs(z.X - a.X), Math.Abs(z.Y - a.Y));
                    for (int s = 0; s <= steps; s++)
                    {
                        float k = steps == 0 ? 0f : s / (float)steps;
                        var p = new SimTile((int)Math.Round(Lerp(a.X, z.X, k)), (int)Math.Round(Lerp(a.Y, z.Y, k)));
                        foreach (var q in Square(p, 1)) lanes.Add(q);
                    }
                }
            }

            // 나무: 성 밖(여백 포함)은 촘촘히, 성 안 빈 풀밭은 드문드문
            if (map.Trees != null)
            {
                layout.Props.AddRange(map.Trees);
                return;
            }
            int m = map.Terrain == null ? Math.Max(0, pb.Margin) : 0;
            var rockTiles = new HashSet<SimTile>(map.RockTiles.Select(SimTile.From));
            int treeIndex = 0;
            for (int y = -m; y < grid.Height + m; y++)
                for (int x = -m; x < grid.Width + m; x++)
                {
                    var t = new SimTile(x, y);
                    if (InGrid(t) && !grid.IsWalkable(t)) continue;
                    if (reserved.Contains(t) || occupied.Contains(t) || lanes.Contains(t) || rockTiles.Contains(t)) continue;
                    bool inside = layout.Inside.Contains(t);
                    if (Noise(x + 101, y + 57) >= (inside ? pb.TreeInside : pb.TreeOutside)) continue;
                    if (Square(t, pb.TreeClear).Any(structures.Contains)) continue;
                    if (inside && Square(t, 1).Any(reserved.Contains)) continue; // 성 안은 길·밭·자리에서 한 칸 띄운다
                    layout.Props.Add(TreeAt(t, treeIndex++, pb));
                }
            if (map.OldGrowth != null)
                foreach (var p in map.OldGrowth.Areas.SelectMany(a => a.Trees))
                    layout.Props.Add(TreeAt(SimTile.From(p), treeIndex++, pb));
            if (map.Terrain != null)
                foreach (var p in map.Terrain.Sites.Where(s => s.ResourceKind == TreeKind).SelectMany(s => s.Resources))
                    layout.Props.Add(TreeAt(SimTile.From(p), treeIndex++, pb));
        }

        static Prop TreeAt(SimTile t, int index, PlaceholderPropsBalance b) => new Prop
        {
            Kind = TreeKind, Dir = index,
            X = t.X + (Noise(t.X + 13, t.Y + 3) - 0.5f) * 0.4f,
            Y = t.Y + (Noise(t.X + 7, t.Y + 21) - 0.5f) * 0.4f,
            Scale = Lerp(b.TreeScaleMin, b.TreeScaleMax, Noise(t.X + 31, t.Y + 17)),
            Flip = Noise(t.X + 5, t.Y + 9) > 0.5f,
        };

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
                    int d = Math.Max(dx, dy);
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
    }
}
