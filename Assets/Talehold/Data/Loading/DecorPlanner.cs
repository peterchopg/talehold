using System;
using System.Collections.Generic;

namespace Talehold.Data
{
    /// <summary>decor.json 규칙 하나 (15.3 걸을 수 있는 곳과 막힌 곳 · 자동 꾸밈).</summary>
    public sealed class DecorRuleDef
    {
        public string Place { get; set; }
        public List<DecorNearDef> Near { get; set; } = new List<DecorNearDef>();
        public List<string> Corner { get; set; } = new List<string>();
        public List<string> Wall { get; set; } = new List<string>();
        public int WallEvery { get; set; } = 3;
    }

    public sealed class DecorNearDef
    {
        /// <summary>이 가구 종류 곁에.</summary>
        public string Furniture { get; set; }
        /// <summary>놓을 꾸밈 가구 종류.</summary>
        public string Type { get; set; }
    }

    /// <summary>
    /// 자동 꾸밈 (15.3): 건물 안에 자리 없는 꾸밈 가구를 놓는다. Sim은 이 칸을 막는다.
    /// 놓을 때마다 막기 검사(문에서 모든 방 칸에 닿는가)를 한다. 같은 입력이면 같은 결과(칸 좌표 해시, 무작위 없음).
    /// </summary>
    public static class DecorPlanner
    {
        static readonly int[][] Dirs4 = { new[] { 0, 1 }, new[] { 1, 0 }, new[] { 0, -1 }, new[] { -1, 0 } };
        static readonly int[][] Dirs8 = { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 }, new[] { 1, 1 }, new[] { -1, 1 }, new[] { 1, -1 }, new[] { -1, -1 } };

        /// <summary>걸을 수 있는 방 칸(칸막이·벽·문이 아닌 실내).</summary>
        public static bool IsFloor(BuildingDef def, Tile t) => def.IsInterior(t) && !def.IsWall(t) && !def.IsDoor(t);

        /// <param name="furniture">그 건물 안 가구(이미 놓인 것).</param>
        public static List<FurniturePlacementDef> Plan(BuildingDef def, IReadOnlyList<FurniturePlacementDef> furniture, IReadOnlyList<FurnitureDef> types, DecorRuleDef rule)
        {
            var result = new List<FurniturePlacementDef>();
            if (def == null || !def.Valid || rule == null) return result;
            var list = new List<FurniturePlacementDef>();
            foreach (var f in furniture) if (f?.Pos != null && f.Pos.Length == 2 && def.Contains(new Tile(f.Pos[0], f.Pos[1]))) list.Add(f);
            list.Sort((a, b) => a.Pos[1] != b.Pos[1] ? a.Pos[1].CompareTo(b.Pos[1]) : a.Pos[0] != b.Pos[0] ? a.Pos[0].CompareTo(b.Pos[0]) : string.CompareOrdinal(a.Type, b.Type));

            var taken = new HashSet<Tile>();   // 꾸밈을 두지 않을 칸
            var blocked = new HashSet<Tile>(); // 걸을 수 없는 방 칸(막는 가구·꾸밈)
            foreach (var f in list)
            {
                var t = new Tile(f.Pos[0], f.Pos[1]);
                taken.Add(t);
                var ft = Find(types, f.Type);
                bool seatOnTile = false;
                if (ft != null)
                    foreach (var s in ft.Seats)
                    {
                        if (s.Offset == null || s.Offset.Length < 2) continue;
                        if (s.Offset[0] == 0 && s.Offset[1] == 0) seatOnTile = true;
                        taken.Add(new Tile(t.X + s.Offset[0], t.Y + s.Offset[1]));
                    }
                if (!seatOnTile) blocked.Add(t);
            }
            foreach (var d in def.Doors)
            {
                if (d == null || d.Length != 2) continue;
                foreach (var o in Dirs4) taken.Add(new Tile(d[0] + o[0], d[1] + o[1]));
            }

            bool Free(Tile t) => IsFloor(def, t) && !taken.Contains(t);
            bool TryPlace(string type, Tile t)
            {
                if (Find(types, type) == null) return false;
                blocked.Add(t);
                if (!AllRoomsReachable(def, blocked)) { blocked.Remove(t); return false; }
                taken.Add(t);
                result.Add(new FurniturePlacementDef { Type = type, Pos = new[] { t.X, t.Y }, Place = def.Place });
                return true;
            }

            foreach (var rule0 in rule.Near)
            {
                if (rule0 == null || rule0.Type == null) continue;
                foreach (var f in list)
                {
                    if (f.Type != rule0.Furniture) continue;
                    foreach (var o in Dirs8)
                    {
                        var t = new Tile(f.Pos[0] + o[0], f.Pos[1] + o[1]);
                        if (Free(t) && TryPlace(rule0.Type, t)) break;
                    }
                }
            }

            int wallCount = 0;
            for (int y = def.Rect[1]; y < def.Rect[1] + def.Rect[3]; y++)
                for (int x = def.Rect[0]; x < def.Rect[0] + def.Rect[2]; x++)
                {
                    var t = new Tile(x, y);
                    if (!Free(t)) continue;
                    int walls = 0, sx = 0, sy = 0;
                    foreach (var o in Dirs4)
                        if (def.IsWall(new Tile(x + o[0], y + o[1]))) { walls++; sx += o[0]; sy += o[1]; }
                    if (walls == 0) continue;
                    if (walls >= 2 && sx != 0 && sy != 0) // 서로 직각인 두 벽
                    {
                        if (rule.Corner.Count > 0) TryPlace(rule.Corner[Pick(x, y, 1, rule.Corner.Count)], t);
                        continue;
                    }
                    if (walls != 1 || rule.Wall.Count == 0 || rule.WallEvery <= 0) continue;
                    wallCount++;
                    if (wallCount % rule.WallEvery != 0) continue;
                    TryPlace(rule.Wall[Pick(x, y, 2, rule.Wall.Count)], t);
                }
            return result;
        }

        /// <summary>막기 검사: 문 칸에서 4방향으로 퍼져, 막히지 않은 모든 방 칸에 닿는가.</summary>
        public static bool AllRoomsReachable(BuildingDef def, ICollection<Tile> blocked)
        {
            var seen = new HashSet<Tile>();
            var queue = new Queue<Tile>();
            foreach (var d in def.Doors)
            {
                if (d == null || d.Length != 2) continue;
                var t = new Tile(d[0], d[1]);
                if (seen.Add(t)) queue.Enqueue(t);
            }
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                foreach (var o in Dirs4)
                {
                    var n = new Tile(c.X + o[0], c.Y + o[1]);
                    if (seen.Contains(n) || blocked.Contains(n)) continue;
                    if (!IsFloor(def, n) && !def.IsDoor(n)) continue;
                    seen.Add(n);
                    queue.Enqueue(n);
                }
            }
            for (int y = def.Rect[1]; y < def.Rect[1] + def.Rect[3]; y++)
                for (int x = def.Rect[0]; x < def.Rect[0] + def.Rect[2]; x++)
                {
                    var t = new Tile(x, y);
                    if (IsFloor(def, t) && !blocked.Contains(t) && !seen.Contains(t)) return false;
                }
            return true;
        }

        static FurnitureDef Find(IReadOnlyList<FurnitureDef> types, string id)
        {
            if (types == null) return null;
            foreach (var d in types) if (d.Id == id) return d;
            return null;
        }

        /// <summary>칸 좌표 고정 해시로 0..n−1.</summary>
        static int Pick(int x, int y, int salt, int n)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(salt * 83492791);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (int)(h % (uint)n);
            }
        }
    }
}
