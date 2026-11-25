using System;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;

namespace Talehold.Sim.Fortress
{
    /// <summary>들르기 종류 (20.3 1b단계): 행동 장소로 걷기 전에 걸이에 들러 도구를 꺼내거나 돌려놓는다.</summary>
    public enum ToolErrandKind { None, Fetch, Return }

    /// <summary>들르기 하나: 무엇을 하러 어느 걸이(가구 칸)의 어느 칸에 서는가.</summary>
    public sealed class ToolErrand
    {
        public ToolErrandKind Kind { get; }
        public string Item { get; }
        public Tile Rack { get; }
        public Tile Stand { get; }
        public ToolErrand(ToolErrandKind kind, string item, Tile rack, Tile stand) { Kind = kind; Item = item; Rack = rack; Stand = stand; }
    }

    /// <summary>
    /// 도구 걸이 (20.3 1b단계). 걸이에 남은 수는 저장하지 않고 든 사람에게서 센다:
    /// 칸 수 − 그 걸이에서 꺼낸 도구를 든, 성 안에 있는 주민 수.
    /// </summary>
    public static class ToolRacks
    {
        /// <summary>걸이(가구 칸 rack)의 holds 정의. 걸이가 아니면 null.</summary>
        public static HoldsDef HoldsAt(FortressMap map, Tile rack)
        {
            if (map?.Def?.Furniture == null || map.FurnitureTypes == null) return null;
            foreach (var p in map.Def.Furniture)
                if (p.Pos != null && p.Pos.Length >= 2 && p.Pos[0] == rack.X && p.Pos[1] == rack.Y)
                    return TypeOf(map, p.Type)?.Holds;
            return null;
        }

        /// <summary>걸이에 남은 도구 수.</summary>
        public static int Free(World world, Tile rack, HoldsDef holds)
        {
            if (holds == null) return 0;
            int n = holds.Count;
            foreach (var c in world.Characters.Present())
                if (c.Tool != null && c.Tool.Rack == rack) n--;
            return Math.Max(0, n);
        }

        /// <summary>걸이에서 꺼낼 때 서는 칸: holds.stand, 막혔으면 걸을 수 있는 이웃 칸(남·동·서·북 순). 지도가 없으면 stand 그대로.</summary>
        public static Tile StandOf(Tile rack, HoldsDef holds, WalkableGrid grid = null)
        {
            var s = holds?.Stand;
            var stand = s != null && s.Length >= 2 ? new Tile(rack.X + s[0], rack.Y + s[1]) : rack;
            if (grid == null || grid.IsWalkable(stand)) return stand;
            foreach (var (dx, dy) in Around)
            {
                var t = new Tile(rack.X + dx, rack.Y + dy);
                if (grid.IsWalkable(t)) return t;
            }
            return stand;
        }

        static readonly (int, int)[] Around = { (0, 1), (1, 0), (-1, 0), (0, -1) };

        /// <summary>
        /// 새 행동을 시작할 때 들를 곳 (20.3 1b단계): 든 도구가 tool과 다르면 돌려놓기, tool이 있고 손이 비었으면
        /// 행동 장소(place) 안의 걸이 중 남은 칸이 있는 가장 가까운 곳(맨해튼 거리, 같으면 가구 순서)에서 꺼내기.
        /// 다른 건물의 꾸밈 걸이에서는 꺼내지 않는다. allowFetch가 거짓이면 돌려놓기만 본다. 들를 곳이 없으면 null.
        /// </summary>
        public static ToolErrand Plan(World world, Character c, string tool, string place = null, bool allowFetch = true)
        {
            var map = world.Map;
            if (map == null) return null;
            if (c.Tool != null && c.Tool.Item != tool)
            {
                var h = HoldsAt(map, c.Tool.Rack);
                if (h == null) { c.Tool = null; return Plan(world, c, tool, place, allowFetch); } // 걸이가 없어졌다(시설 변경): 돌아간 것으로 본다
                return new ToolErrand(ToolErrandKind.Return, c.Tool.Item, c.Tool.Rack, StandOf(c.Tool.Rack, h, map.Grid));
            }
            if (!allowFetch || tool == null || place == null || c.Tool != null) return null;
            ToolErrand best = null;
            int bestD = int.MaxValue;
            foreach (var p in map.Def.Furniture)
            {
                if (p.Pos == null || p.Pos.Length < 2 || p.Place != place) continue;
                var h = TypeOf(map, p.Type)?.Holds;
                if (h == null || h.Item != tool) continue;
                var rack = new Tile(p.Pos[0], p.Pos[1]);
                if (Free(world, rack, h) <= 0) continue;
                var stand = StandOf(rack, h, map.Grid);
                int d = Math.Abs(stand.X - c.Position.X) + Math.Abs(stand.Y - c.Position.Y);
                if (d < bestD) { bestD = d; best = new ToolErrand(ToolErrandKind.Fetch, tool, rack, stand); }
            }
            return best;
        }

        /// <summary>걸이 앞에서 손을 뻗은 뒤: 꺼내기는 아직 남았으면 손에 들고, 돌려놓기는 손을 비운다.</summary>
        public static void Apply(World world, Character c, ToolErrand e)
        {
            if (e.Kind == ToolErrandKind.Return) { c.Tool = null; return; }
            if (e.Kind == ToolErrandKind.Fetch && c.Tool == null && Free(world, e.Rack, HoldsAt(world.Map, e.Rack)) > 0)
                c.Tool = new ToolHold(e.Item, e.Rack);
        }

        /// <summary>걸이에 닿지 못했을 때: 꺼내기는 맨손, 돌려놓기는 걸이로 돌아간 것으로 본다.</summary>
        public static void Skip(Character c, ToolErrand e)
        {
            if (e.Kind == ToolErrandKind.Return) c.Tool = null;
        }

        static FurnitureDef TypeOf(FortressMap map, string id)
        {
            foreach (var f in map.FurnitureTypes) if (f.Id == id) return f;
            return null;
        }
    }
}
