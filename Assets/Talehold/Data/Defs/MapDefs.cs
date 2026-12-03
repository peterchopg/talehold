using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace Talehold.Data
{
    // 요새 맵 정의 (docs/spec/06-defense.md 6.2). 좌표는 [x, y], 원점 왼쪽 위, y는 아래로 증가.

    /// <summary>타일 좌표.</summary>
    public readonly struct Tile : IEquatable<Tile>
    {
        public readonly int X;
        public readonly int Y;

        public Tile(int x, int y)
        {
            X = x;
            Y = y;
        }

        public static Tile From(int[] p) => new Tile(p[0], p[1]);

        public bool Equals(Tile other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is Tile t && Equals(t);
        public override int GetHashCode() => X * 397 ^ Y;
        public static bool operator ==(Tile a, Tile b) => a.Equals(b);
        public static bool operator !=(Tile a, Tile b) => !a.Equals(b);
        public override string ToString() => $"[{X},{Y}]";
    }

    public static class ZoneKinds
    {
        public const string Wall = "wall";
        public const string Gate = "gate";
        public const string Reserve = "reserve";

        public static readonly IReadOnlyList<string> All = new[] { Wall, Gate, Reserve };
    }

    public sealed class ZoneDef
    {
        public string Id { get; set; }
        public string Kind { get; set; }
        public List<int[]> Slots { get; set; } = new List<int[]>();
        /// <summary>유연 방어의 후퇴 지점. 예비대는 없다.</summary>
        public int[] Fallback { get; set; }
        /// <summary>성문 구역만.</summary>
        public int? GateHp { get; set; }
    }

    public sealed class TowerDef
    {
        public string Id { get; set; }
        public int[] Pos { get; set; }
        public int Slots { get; set; }
    }

    public sealed class KeepDef
    {
        /// <summary>두 모서리 [왼쪽 위, 오른쪽 아래], 양 끝 포함.</summary>
        public List<int[]> Area { get; set; } = new List<int[]>();
        public int Hp { get; set; }
    }

    public sealed class OldGrowthWorkAreaDef
    {
        public string Id { get; set; }
        public int[] Access { get; set; }
        public List<int[]> Trees { get; set; } = new List<int[]>();
    }

    /// <summary>19.5: 확정 지형. 이 좌표는 이후의 벌목이나 시설 건설로 바뀌지 않는다.</summary>
    public sealed class OldGrowthLayoutDef
    {
        public const int CurrentVersion = 1;
        public int Version { get; set; }
        public string Variant { get; set; }
        public int[] Size { get; set; }
        public string Walkable { get; set; }
        public int WorkClearRadius { get; set; }
        public int TrailClearRadius { get; set; }
        public List<string> BuiltFacilities { get; set; } = new List<string>();
        public List<string> FoodSources { get; set; } = new List<string>();
        public List<int[]> Walls { get; set; } = new List<int[]>();
        public List<int[]> Trails { get; set; } = new List<int[]>();
        public List<int[]> Herbs { get; set; } = new List<int[]>();
        public List<int[]> Ridge { get; set; } = new List<int[]>();
        public List<OldGrowthWorkAreaDef> Areas { get; set; } = new List<OldGrowthWorkAreaDef>();
    }

    public sealed class OldGrowthVariantDef
    {
        public string Id { get; set; }
        /// <summary>기존 성벽에서 열 부분과 새로 놓을 부분 [x, y, 가로, 세로].</summary>
        public List<int[]> OpenWall { get; set; } = new List<int[]>();
        public List<int[]> Wall { get; set; } = new List<int[]>();
        /// <summary>성문부터 일터로 잇는 직교 경로의 꺾이는 점(작업 구역과 같은 순서).</summary>
        public List<List<int[]>> Trail { get; set; } = new List<List<int[]>>();
        public List<int[]> Herbs { get; set; } = new List<int[]>();
        public List<int[]> Ridge { get; set; } = new List<int[]>();
        public List<OldGrowthWorkAreaDef> Areas { get; set; } = new List<OldGrowthWorkAreaDef>();
    }

    public sealed class OldGrowthDef
    {
        public const string FileName = "old-growth.json";
        public string Map { get; set; }
        public List<string> Campaigns { get; set; } = new List<string>();
        public int[] Size { get; set; }
        public int WorkClearRadius { get; set; }
        public int TrailClearRadius { get; set; }
        public List<string> BuiltFacilities { get; set; } = new List<string>();
        public List<string> FoodSources { get; set; } = new List<string>();
        public List<int[]> WorkOffsets { get; set; } = new List<int[]>();
        public string Fallback { get; set; }
        public List<OldGrowthVariantDef> Variants { get; set; } = new List<OldGrowthVariantDef>();
        public Dictionary<string, Dictionary<string, string>> Strings { get; set; } =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
    }

    /// <summary>maps/*.json 하나.</summary>
    public sealed class MapDef
    {
        public string Id { get; set; }
        public int[] Size { get; set; }
        public string Walkable { get; set; }
        public List<ZoneDef> Zones { get; set; } = new List<ZoneDef>();
        public List<TowerDef> Towers { get; set; } = new List<TowerDef>();
        public Dictionary<string, List<int[]>> LadderPoints { get; set; } = new Dictionary<string, List<int[]>>();
        public Dictionary<string, List<int[]>> Approaches { get; set; } = new Dictionary<string, List<int[]>>();
        public Dictionary<string, List<int[]>> Workplaces { get; set; } = new Dictionary<string, List<int[]>>();
        public KeepDef Keep { get; set; } = new KeepDef();
        /// <summary>런 시작 때 주민이 서는 곳 (06 6.2).</summary>
        public int[] Spawn { get; set; }
        /// <summary>성문 통로 칸. 막고 성채에서 닿는 칸이 성 안 (06 6.2).</summary>
        public List<int[]> GatePassage { get; set; } = new List<int[]>();
        public Dictionary<string, int[]> Outside { get; set; } = new Dictionary<string, int[]>();
        /// <summary>가구 배치 (15.3). 순서가 자리 번호를 정한다.</summary>
        public List<FurniturePlacementDef> Furniture { get; set; } = new List<FurniturePlacementDef>();
        /// <summary>건물 (15.3 단계 6). 없으면 막힌 덩어리를 건물로 본다(옛 맵).</summary>
        public List<BuildingDef> Buildings { get; set; } = new List<BuildingDef>();
        public List<int[]> RockTiles { get; set; } = new List<int[]>();
        /// <summary>짓는 땅 [x, y, 가로, 세로] 목록 (16.6 자리 고르기, 23.3). 시설의 Lv3 모양이 이 안이어야 짓는다. 비면 성 안이면 된다.</summary>
        public List<int[]> BuildArea { get; set; } = new List<int[]>();
        /// <summary>맵 파일의 지형 격자(시설 건물을 찍기 전, 16.4 맵 합치기).</summary>
        [JsonIgnore] public WalkableGrid BaseGrid { get; set; }
        /// <summary>맵 파일에 직접 적힌 건물·가구(시설 것이 아닌 것).</summary>
        [JsonIgnore] public List<BuildingDef> OwnBuildings { get; set; }
        [JsonIgnore] public List<FurniturePlacementDef> OwnFurniture { get; set; }
        /// <summary>세우지 않은 울타리 변(입구): (x, y, 방향). Sim이 정하고 View는 그리지 않는다 (15 울타리).</summary>
        [JsonIgnore] public HashSet<(int x, int y, int dir)> OpenFences { get; set; } = new HashSet<(int x, int y, int dir)>();
        /// <summary>시설 슬롯을 더하기 전 맵 파일의 구역 슬롯 (Zones와 같은 순서).</summary>
        [JsonIgnore] public List<List<int[]>> OwnZoneSlots { get; set; }

        /// <summary>walkable을 풀어 둔 격자. 로더가 채운다.</summary>
        [JsonIgnore] public WalkableGrid Grid { get; set; }
        [JsonIgnore] public OldGrowthLayoutDef OldGrowth { get; set; }
        [JsonIgnore] public RegionalTerrainLayoutDef Terrain { get; set; }
        [JsonIgnore] public IReadOnlyList<MapScenery.Prop> Trees { get; set; }
        [JsonIgnore] public IReadOnlyList<Tile> Rocks { get; set; }
        [JsonIgnore] public Dictionary<string, List<int[]>> OwnWorkplaces { get; set; }
        /// <summary>자동 꾸밈 규칙과 가구 종류 (15.3). 로더가 넣고, 맵을 합칠 때 쓴다.</summary>
        [JsonIgnore] public IReadOnlyList<DecorRuleDef> DecorRules { get; set; }
        [JsonIgnore] public IReadOnlyList<FurnitureDef> FurnitureTypes { get; set; }
        [JsonIgnore] public IReadOnlyDictionary<string, PlacementOverride> PlacementOverrides { get; set; }
        /// <summary>이 맵의 시설 ID (facilities.json). 작업장 곁 소품은 지어진 시설에만 둔다 (MapScenery, 23.4).</summary>
        [JsonIgnore] public IReadOnlyCollection<string> FacilityIds { get; set; }
        /// <summary>현재 완성된 야외 시설의 부지. 이전 중에는 목록에서 뺀다.</summary>
        [JsonIgnore] public IReadOnlyDictionary<string, int[]> OutdoorFacilityPlots { get; set; }

        public PlacementOverride OverrideFor(string source) =>
            source != null && PlacementOverrides != null && PlacementOverrides.TryGetValue(source, out var edit) ? edit : null;

        /// <summary>런 전용 사본 (16.6 단계 5): 건물·가구 목록은 새로 만들고, 바뀌지 않는 것(지형 격자·구역)은 나눠 쓴다.</summary>
        public MapDef CloneForRun()
        {
            var m = (MapDef)MemberwiseClone();
            m.OpenFences = new HashSet<(int x, int y, int dir)>(); // 런마다 따로 (15 울타리)
            m.Buildings = new List<BuildingDef>(Buildings);
            m.Furniture = new List<FurniturePlacementDef>(Furniture);
            if (OwnBuildings != null) m.OwnBuildings = new List<BuildingDef>(OwnBuildings);
            if (OwnFurniture != null) m.OwnFurniture = new List<FurniturePlacementDef>(OwnFurniture);
            // 구역은 시설 레벨로 슬롯이 바뀌므로 런마다 따로 둔다
            m.Zones = new List<ZoneDef>();
            foreach (var z in Zones) m.Zones.Add(new ZoneDef { Id = z.Id, Kind = z.Kind, Slots = new List<int[]>(z.Slots), Fallback = z.Fallback, GateHp = z.GateHp });
            return m;
        }
    }

    /// <summary>자동 배치 한 개에 적용할 상대 변경 (09 9.0.12).</summary>
    public sealed class PlacementOverride
    {
        public const string FileName = "placement-overrides.json";
        public int Dx { get; set; }
        public int Dy { get; set; }
        public int Yaw { get; set; }
        public float Scale { get; set; } = 1f;
        public bool Removed { get; set; }

        [JsonIgnore] public bool Moves => Dx != 0 || Dy != 0;
        [JsonIgnore] public bool IsValid => Scale > 0 && !float.IsInfinity(Scale) && Yaw % 90 == 0;
        [JsonIgnore] public bool IsDefault => !Moves && Yaw % 360 == 0 && Scale == 1f && !Removed;

        public Tile Move(Tile tile) => new Tile(tile.X + Dx, tile.Y + Dy);

        public static string Key(string role, string type, Tile tile, int ordinal) =>
            FormattableString.Invariant($"{role}:{type}:{tile.X}:{tile.Y}:{ordinal}");
    }

    /// <summary>
    /// 걸을 수 있는 칸 격자와 이동 규칙(08 8.4). 검증기의 도달 가능성 검사와 Sim의 A*가 같은 규칙을 쓴다.
    /// </summary>
    public sealed class WalkableGrid
    {
        /// <summary>이웃 순서: 북 · 동 · 남 · 서 · 북동 · 남동 · 남서 · 북서. 앞의 4개가 직선.</summary>
        public static readonly IReadOnlyList<Tile> Directions = new[]
        {
            new Tile(0, -1), new Tile(1, 0), new Tile(0, 1), new Tile(-1, 0),
            new Tile(1, -1), new Tile(1, 1), new Tile(-1, 1), new Tile(-1, -1),
        };

        public const int StraightDirections = 4;

        readonly bool[] _cells;
        /// <summary>칸마다 직선 4방향 벽(비트 0 북·1 동·2 남·3 서). 울타리 (15 울타리, 21.5 묶음 1). 없으면 null.</summary>
        readonly byte[] _walls;

        public int Width { get; }
        public int Height { get; }

        public WalkableGrid(int width, int height, bool[] cells) : this(width, height, cells, null) { }

        WalkableGrid(int width, int height, bool[] cells, byte[] walls)
        {
            if (cells.Length != width * height) throw new ArgumentException("cells 길이가 폭 × 높이와 다릅니다");
            Width = width;
            Height = height;
            _cells = (bool[])cells.Clone();
            _walls = walls == null ? null : (byte[])walls.Clone();
        }

        /// <summary>칸 from과 dir(직선 0~3) 이웃 사이에 벽이 있는가.</summary>
        public bool HasWall(Tile from, int dir) => _walls != null && InBounds(from) && (_walls[Index(from)] & (1 << dir)) != 0;

        public bool HasWalls => _walls != null;

        /// <summary>벽을 더한 새 격자. 벽은 (칸, 직선 방향)이고 양쪽 칸 모두에 적는다.</summary>
        public WalkableGrid WithWalls(IEnumerable<(Tile tile, int dir)> walls)
        {
            var w = _walls == null ? new byte[_cells.Length] : (byte[])_walls.Clone();
            foreach (var (t, dir) in walls)
            {
                if (dir < 0 || dir >= StraightDirections) continue;
                var d = Directions[dir];
                var n = new Tile(t.X + d.X, t.Y + d.Y);
                if (InBounds(t)) w[Index(t)] |= (byte)(1 << dir);
                if (InBounds(n)) w[Index(n)] |= (byte)(1 << ((dir + 2) % 4));
            }
            return new WalkableGrid(Width, Height, _cells, w);
        }

        /// <summary>이웃 칸으로 한 걸음(직선·대각선) 갈 수 있는가. 이웃이 아니면 false.</summary>
        public bool CanMove(Tile from, Tile to)
        {
            for (int dir = 0; dir < Directions.Count; dir++)
                if (from.X + Directions[dir].X == to.X && from.Y + Directions[dir].Y == to.Y) return CanStep(from, dir);
            return false;
        }

        /// <summary>base64 비트맵을 푼다. 형식이 틀리면 InvalidDataException.</summary>
        public static WalkableGrid Decode(int width, int height, string base64)
        {
            if (width <= 0 || height <= 0) throw new InvalidDataException($"맵 크기 {width}×{height}가 잘못됐습니다");
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(base64 ?? "");
            }
            catch (FormatException)
            {
                throw new InvalidDataException("walkable이 base64가 아닙니다");
            }

            int expected = (width * height + 7) / 8;
            if (bytes.Length != expected)
                throw new InvalidDataException($"walkable이 {bytes.Length}바이트입니다 ({expected}바이트여야 함)");

            var cells = new bool[width * height];
            for (int i = 0; i < cells.Length; i++) cells[i] = (bytes[i / 8] & (1 << (i % 8))) != 0;
            return new WalkableGrid(width, height, cells);
        }

        public string Encode()
        {
            var bytes = new byte[(_cells.Length + 7) / 8];
            for (int i = 0; i < _cells.Length; i++)
                if (_cells[i]) bytes[i / 8] |= (byte)(1 << (i % 8));
            return Convert.ToBase64String(bytes);
        }

        public int Index(Tile t) => t.Y * Width + t.X;
        public Tile At(int index) => new Tile(index % Width, index / Width);

        public bool InBounds(Tile t) => t.X >= 0 && t.Y >= 0 && t.X < Width && t.Y < Height;
        public bool IsWalkable(Tile t) => InBounds(t) && _cells[Index(t)];

        public WalkableGrid WithObstacles(IEnumerable<Tile> obstacles)
        {
            var cells = (bool[])_cells.Clone();
            foreach (var tile in obstacles)
                if (InBounds(tile)) cells[Index(tile)] = false;
            return new WalkableGrid(Width, Height, cells, _walls);
        }

        /// <summary>
        /// from에서 dir 방향으로 한 칸 갈 수 있는가. 대각선은 양옆 직선 칸이 둘 다 걸을 수 있어야 한다.
        /// 벽(울타리)은 넘지 못한다: 대각선은 지나는 네 변 중 어느 것에도 벽이 없어야 한다.
        /// </summary>
        public bool CanStep(Tile from, int dir)
        {
            var d = Directions[dir];
            if (!IsWalkable(new Tile(from.X + d.X, from.Y + d.Y))) return false;
            if (dir < StraightDirections) return !HasWall(from, dir);
            if (!IsWalkable(new Tile(from.X + d.X, from.Y)) || !IsWalkable(new Tile(from.X, from.Y + d.Y))) return false;
            if (_walls == null) return true;
            int h = d.X > 0 ? 1 : 3, v = d.Y > 0 ? 2 : 0; // 가로(동·서)·세로(남·북) 방향
            return !HasWall(from, h) && !HasWall(from, v) &&
                   !HasWall(new Tile(from.X + d.X, from.Y), v) && !HasWall(new Tile(from.X, from.Y + d.Y), h);
        }

        /// <summary>start에서 걸어서 닿는 칸 표시. start가 막혀 있으면 모두 false.</summary>
        public bool[] Reachable(Tile start) => Reachable(start, null);

        /// <summary>blocked 칸을 막힌 것으로 치고 start에서 닿는 칸 표시 (성문을 닫은 성 안 계산 등).</summary>
        public bool[] Reachable(Tile start, ICollection<Tile> blocked)
        {
            var seen = new bool[_cells.Length];
            if (!IsWalkable(start) || (blocked != null && blocked.Contains(start))) return seen;
            if (blocked != null)
                foreach (var b in blocked)
                    if (InBounds(b)) seen[Index(b)] = true; // 이미 본 것으로 표시해 들어가지 않게 하고, 끝에서 지운다
            var queue = new Queue<Tile>();
            seen[Index(start)] = true;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var t = queue.Dequeue();
                for (int dir = 0; dir < Directions.Count; dir++)
                {
                    if (!CanStep(t, dir)) continue;
                    var n = new Tile(t.X + Directions[dir].X, t.Y + Directions[dir].Y);
                    int i = Index(n);
                    if (seen[i]) continue;
                    seen[i] = true;
                    queue.Enqueue(n);
                }
            }
            if (blocked != null)
                foreach (var b in blocked)
                    if (InBounds(b)) seen[Index(b)] = false;
            return seen;
        }
    }
}
