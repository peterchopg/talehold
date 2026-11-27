using System.Collections.Generic;
using Newtonsoft.Json;

namespace Talehold.Data
{
    // 가구와 자리 (docs/spec/15-village.md 15.3 구현 규칙). 가구 ID로 분기하지 않는다(CLAUDE.md 규칙 12).

    /// <summary>바라보는 방향 이름 → 칸 방향. 북쪽이 y 감소.</summary>
    public static class Facings
    {
        public static readonly IReadOnlyList<string> All = new[] { "N", "E", "S", "W" };

        public static Tile Step(string facing)
        {
            switch (facing)
            {
                case "N": return new Tile(0, -1);
                case "E": return new Tile(1, 0);
                case "W": return new Tile(-1, 0);
                default: return new Tile(0, 1);
            }
        }
    }

    public sealed class SeatDef
    {
        /// <summary>가구 칸 기준 [dx, dy].</summary>
        public int[] Offset { get; set; } = { 0, 0 };
        public string Facing { get; set; } = "S";
        /// <summary>있으면 이 자리는 가구 activities 대신 이 활동만 받는다 (노점: 상인 Vending, 손님 Shopping·Eating, 13.6 장보기).</summary>
        public List<string> Activities { get; set; }

        /// <summary>가구 칸 pos에 놓인 이 자리의 칸. flip이면 앞뒤(y)를 뒤집는다.</summary>
        public Tile TileAt(int[] pos, bool flip = false) => new Tile(pos[0] + Offset[0], pos[1] + (flip ? -Offset[1] : Offset[1]));

        /// <summary>이 자리가 바라보는 방향. flip이면 N↔S.</summary>
        public string FacingWhen(bool flip) => !flip ? Facing : Facing == "N" ? "S" : Facing == "S" ? "N" : Facing;
    }

    /// <summary>View 전용: 자리 표시용 상자.</summary>
    public sealed class FurnitureLookDef
    {
        /// <summary>[가로, 높이, 세로] 유닛.</summary>
        public float[] Size { get; set; } = { 0.8f, 0.4f, 0.8f };
        public string Color { get; set; } = "8C6B45";
        /// <summary>3D 모델 ID (09 9.15 Props3D). 없거나 모델이 없으면 상자.</summary>
        public string Model { get; set; }
        /// <summary>모델의 앞을 맞추는 회전(도).</summary>
        public float Yaw { get; set; }
        /// <summary>자리마다 세우는 모델(의자 등)과 크기 [가로, 높이, 세로].</summary>
        public string SeatModel { get; set; }
        public float[] SeatSize { get; set; } = { 0.45f, 0.4f, 0.45f };
    }

    /// <summary>furniture.json 항목.</summary>
    public sealed class FurnitureDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>이 가구의 자리에서 할 수 있는 활동 (Activity 이름, 04 4.13 exec.activity).</summary>
        public List<string> Activities { get; set; } = new List<string>();
        public List<SeatDef> Seats { get; set; } = new List<SeatDef>();
        public FurnitureLookDef Look { get; set; } = new FurnitureLookDef();
        /// <summary>밭 칸 (13.5.1): 자리가 바라보는 칸이 밭이 되고 농장 시스템이 갈이·작물 상태를 붙인다.</summary>
        public bool Plot { get; set; }
        /// <summary>도구 걸이 (20.3 1b단계): 꽂히는 도구와 칸 수, 꺼낼 때 서는 칸. 없으면 null.</summary>
        public HoldsDef Holds { get; set; }
    }

    /// <summary>가구 holds (20.3 1b단계): 걸이에 꽂히는 도구 종류·칸 수, 꺼낼 때 서는 칸(가구 칸 기준 [dx, dy]).</summary>
    public sealed class HoldsDef
    {
        public string Item { get; set; }
        public int Count { get; set; }
        public int[] Stand { get; set; } = { 0, 1 };
    }

    /// <summary>맵 buildings 항목 (15.3 단계 6 구현 규칙): 테두리 칸이 벽, 그 안이 실내.</summary>
    public sealed class BuildingDef
    {
        public Tile LayoutOffset { get; set; }
        /// <summary>장소 ID (맵 workplaces 키).</summary>
        public string Place { get; set; }
        /// <summary>[x, y, 가로, 세로], 바깥 벽 포함.</summary>
        public int[] Rect { get; set; }
        public List<int[]> Doors { get; set; } = new List<int[]>();
        /// <summary>칸막이 [x0, y0, x1, y1] (양 끝 포함, 가로 또는 세로, 15.3 단계 6 2차).</summary>
        public List<int[]> Partitions { get; set; } = new List<int[]>();

        public bool Valid => Rect != null && Rect.Length == 4 && Rect[2] >= 3 && Rect[3] >= 3;

        public bool IsPartition(Tile t)
        {
            foreach (var p in Partitions)
            {
                if (p == null || p.Length != 4) continue;
                int x0 = System.Math.Min(p[0], p[2]), x1 = System.Math.Max(p[0], p[2]), y0 = System.Math.Min(p[1], p[3]), y1 = System.Math.Max(p[1], p[3]);
                if ((x0 == x1 || y0 == y1) && t.X >= x0 && t.X <= x1 && t.Y >= y0 && t.Y <= y1) return true;
            }
            return false;
        }

        /// <summary>세로 칸막이 위의 칸인가.</summary>
        public bool OnVerticalPartition(Tile t)
        {
            foreach (var p in Partitions)
                if (p != null && p.Length == 4 && p[0] == p[2] && p[0] == t.X && t.Y >= System.Math.Min(p[1], p[3]) && t.Y <= System.Math.Max(p[1], p[3])) return true;
            return false;
        }

        /// <summary>벽 칸: 테두리·칸막이 가운데 문이 아닌 칸.</summary>
        public bool IsWall(Tile t) => (IsBorder(t) || IsInterior(t) && IsPartition(t)) && !IsDoor(t);
        /// <summary>방 칸: 칸막이가 아닌 실내 칸(작업장·가구 자리).</summary>
        public bool IsRoom(Tile t) => IsInterior(t) && !IsPartition(t);
        public bool Contains(Tile t) => Valid && t.X >= Rect[0] && t.Y >= Rect[1] && t.X < Rect[0] + Rect[2] && t.Y < Rect[1] + Rect[3];
        public bool IsInterior(Tile t) => Valid && t.X > Rect[0] && t.Y > Rect[1] && t.X < Rect[0] + Rect[2] - 1 && t.Y < Rect[1] + Rect[3] - 1;
        public bool IsBorder(Tile t) => Contains(t) && !IsInterior(t);
        public bool IsDoor(Tile t)
        {
            foreach (var d in Doors) if (d != null && d.Length == 2 && d[0] == t.X && d[1] == t.Y) return true;
            return false;
        }
    }

    /// <summary>맵 furniture 항목: 가구 하나의 배치.</summary>
    public sealed class FurniturePlacementDef
    {
        [JsonIgnore] public Tile? AutomaticTile { get; set; }
        public string Type { get; set; }
        public int[] Pos { get; set; }
        /// <summary>장소 ID (맵 workplaces 키).</summary>
        public string Place { get; set; }
        /// <summary>참이면 자리 오프셋의 앞뒤(y)와 방향 N↔S를 뒤집는다 (Lv3 남쪽 줄 노점, 13.6 장보기).</summary>
        public bool Flip { get; set; }
        /// <summary>
        /// 출처 (09 9.0.12): 시설·지도 가구 또는 자동 꾸밈의 고정 키. 합성 때 붙인다.
        /// </summary>
        [JsonIgnore] public string Source { get; set; }
    }
}
