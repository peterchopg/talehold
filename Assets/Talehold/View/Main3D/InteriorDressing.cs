using System.Collections.Generic;
using Talehold.Data;
using UnityEngine;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 실내 꾸밈(09 9.0.6 실내 꾸밈, View 전용): 열린 실내에 의자·깔개·곁 소품·모서리·벽 소품을 놓을 자리를 정한다.
    /// Sim 가구·자리·통행은 건드리지 않는다. 같은 입력이면 같은 결과(칸 좌표 해시, 무작위 없음).
    /// </summary>
    public static class InteriorDressing
    {
        public readonly struct Item
        {
            public readonly string Model;
            /// <summary>월드 바닥 위치(x, 0, −y).</summary>
            public readonly Vector3 Pos;
            public readonly float Yaw;
            public readonly float Height;
            public readonly string Kind;
            public Item(string model, Vector3 pos, float yaw, float height, string kind) { Model = model; Pos = pos; Yaw = yaw; Height = height; Kind = kind; }
        }

        public sealed class Plan
        {
            public readonly List<Item> Items = new List<Item>();
            /// <summary>깔개 사각형(월드 x·z 범위, 칸 가장자리 기준). 없으면 null.</summary>
            public Rect? Rug;
        }

        static readonly int[][] Dirs4 = { new[] { 0, 1 }, new[] { 1, 0 }, new[] { 0, -1 }, new[] { -1, 0 } };
        static readonly int[][] Dirs8 = { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 }, new[] { 1, 1 }, new[] { -1, 1 }, new[] { 1, -1 }, new[] { -1, -1 } };

        /// <param name="furniture">이 건물 안 가구(종류, 칸). 순서는 상관없다(안에서 칸 순으로 정렬).</param>
        public static Plan Build(BuildingDef def, IReadOnlyList<(string type, Tile pos)> furniture, IReadOnlyList<FurnitureDef> defs, Main3DConfig cfg)
        {
            var plan = new Plan();
            if (def == null || !def.Valid) return plan;
            var deco = cfg.DecorOf(def.Place);
            var list = new List<(string type, Tile pos)>(furniture);
            list.Sort((a, b) => a.pos.Y != b.pos.Y ? a.pos.Y.CompareTo(b.pos.Y) : a.pos.X != b.pos.X ? a.pos.X.CompareTo(b.pos.X) : string.CompareOrdinal(a.type, b.type));

            var taken = new HashSet<Tile>();
            foreach (var f in list) taken.Add(f.pos);
            // 문 앞뒤는 비운다
            foreach (var d in def.Doors)
            {
                if (d == null || d.Length != 2) continue;
                foreach (var o in Dirs4) taken.Add(new Tile(d[0] + o[0], d[1] + o[1]));
            }
            // 모든 가구의 자리 칸은 비운다(의자는 따로 놓는다)
            var seats = new List<(Tile tile, int[] toFurniture, string type)>();
            foreach (var f in list)
            {
                var fd = Find(defs, f.type);
                if (fd == null) continue;
                foreach (var s in fd.Seats)
                {
                    if (s.Offset == null || s.Offset.Length < 2) continue;
                    var t = new Tile(f.pos.X + s.Offset[0], f.pos.Y + s.Offset[1]);
                    seats.Add((t, new[] { -s.Offset[0], -s.Offset[1] }, f.type));
                }
            }
            var seatTiles = new HashSet<Tile>();
            foreach (var s in seats) seatTiles.Add(s.tile);

            bool Free(Tile t) => IsFloor(def, t) && !taken.Contains(t) && !seatTiles.Contains(t);

            // 의자
            var placedSeat = new HashSet<Tile>();
            foreach (var s in seats)
            {
                string model = Main3DPlan.Lookup(cfg.SeatModels, s.type, null);
                if (model == null || !IsFloor(def, s.tile) || taken.Contains(s.tile) || !placedSeat.Add(s.tile)) continue;
                plan.Items.Add(new Item(model, World(s.tile), Main3DPlan.FurnitureYaw(s.toFurniture), cfg.DecorHeight(model), "seat"));
            }
            foreach (var t in placedSeat) taken.Add(t);
            if (deco == null) return plan;

            // 깔개
            if (!string.IsNullOrEmpty(deco.rugUnder))
            {
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                foreach (var f in list)
                    if (f.type == deco.rugUnder) { x0 = Mathf.Min(x0, f.pos.X); y0 = Mathf.Min(y0, f.pos.Y); x1 = Mathf.Max(x1, f.pos.X); y1 = Mathf.Max(y1, f.pos.Y); }
                if (x0 <= x1)
                {
                    // 칸 중심 범위 + 여유, 실내(벽 안쪽 칸 가장자리)로 자른다
                    float ix0 = def.Rect[0] + 0.5f, iy0 = def.Rect[1] + 0.5f, ix1 = def.Rect[0] + def.Rect[2] - 1.5f, iy1 = def.Rect[1] + def.Rect[3] - 1.5f;
                    float ax = Mathf.Max(ix0, x0 - deco.rugMargin), bx = Mathf.Min(ix1, x1 + deco.rugMargin);
                    float ay = Mathf.Max(iy0, y0 - deco.rugMargin), by = Mathf.Min(iy1, y1 + deco.rugMargin);
                    plan.Rug = Rect.MinMaxRect(ax, -by, bx, -ay);
                }
            }

            // 곁 소품
            foreach (var rule in deco.near)
            {
                if (rule == null || string.IsNullOrEmpty(rule.model)) continue;
                foreach (var f in list)
                {
                    if (f.type != rule.furniture) continue;
                    foreach (var o in Dirs8)
                    {
                        var t = new Tile(f.pos.X + o[0], f.pos.Y + o[1]);
                        if (!Free(t)) continue;
                        plan.Items.Add(new Item(rule.model, World(t), Main3DPlan.FurnitureYaw(new[] { -o[0], -o[1] }), cfg.DecorHeight(rule.model), "near"));
                        taken.Add(t);
                        break;
                    }
                }
            }

            // 모서리·벽 소품: 실내 칸을 (y, x) 차례로
            int wallCount = 0;
            for (int y = def.Rect[1]; y < def.Rect[1] + def.Rect[3]; y++)
                for (int x = def.Rect[0]; x < def.Rect[0] + def.Rect[2]; x++)
                {
                    var t = new Tile(x, y);
                    if (!Free(t)) continue;
                    int[] w = null; int walls = 0, sx = 0, sy = 0;
                    foreach (var o in Dirs4)
                        if (def.IsWall(new Tile(x + o[0], y + o[1]))) { walls++; sx += o[0]; sy += o[1]; w ??= o; }
                    if (walls == 0) continue;
                    bool corner = walls >= 2 && sx != 0 && sy != 0; // 서로 직각인 두 벽
                    if (corner && deco.corner.Length > 0)
                    {
                        string m = deco.corner[Pick(x, y, 1, deco.corner.Length)];
                        var lean = new Vector3(Mathf.Sign(sx) * deco.wallInset, 0, -Mathf.Sign(sy) * deco.wallInset);
                        plan.Items.Add(new Item(m, World(t) + lean, Main3DPlan.FurnitureYaw(new[] { -sx, -sy }), cfg.DecorHeight(m), "corner"));
                        taken.Add(t);
                        continue;
                    }
                    if (walls != 1 || deco.wall.Length == 0 || deco.wallEvery <= 0) continue;
                    wallCount++;
                    if (wallCount % deco.wallEvery != 0) continue;
                    string wm = deco.wall[Pick(x, y, 2, deco.wall.Length)];
                    var toWall = new Vector3(w[0] * deco.wallInset, 0, -w[1] * deco.wallInset);
                    plan.Items.Add(new Item(wm, World(t) + toWall, Main3DPlan.FurnitureYaw(new[] { -w[0], -w[1] }), cfg.DecorHeight(wm), "wall"));
                    taken.Add(t);
                }
            return plan;
        }

        /// <summary>걸을 수 있는 방 칸(칸막이·벽·문이 아닌 실내).</summary>
        public static bool IsFloor(BuildingDef def, Tile t) => def.IsInterior(t) && !def.IsWall(t) && !def.IsDoor(t);

        static Vector3 World(Tile t) => new Vector3(t.X, 0, -t.Y);

        static FurnitureDef Find(IReadOnlyList<FurnitureDef> defs, string id)
        {
            foreach (var d in defs) if (d.Id == id) return d;
            return null;
        }

        /// <summary>칸 좌표 고정 해시로 0..n−1(System.Random 없이).</summary>
        static int Pick(int x, int y, int salt, int n)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(salt * 83492791);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (int)(h % (uint)n);
            }
        }

        /// <summary>깔개 판: rect(월드 x·z) 위 높이 lift, UV 0..1 한 장.</summary>
        public static Mesh RugMesh(Rect r, float lift)
        {
            var m = new Mesh { name = "Rug" };
            m.vertices = new[] { new Vector3(r.xMin, lift, r.yMax), new Vector3(r.xMax, lift, r.yMax), new Vector3(r.xMax, lift, r.yMin), new Vector3(r.xMin, lift, r.yMin) };
            bool wide = r.width >= r.height; // 깔개 그림은 가로가 긴 쪽
            m.uv = wide
                ? new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) }
                : new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
