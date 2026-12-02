using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.View.World3D;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// Main3D(09 9.0.12)의 보는 규칙. 순수 함수만 둔다(EditMode 시험).
    /// 좌표는 9.17과 같다: 1칸 = 1유닛, ToWorld(x, y) = (x, 0, −y).
    /// </summary>
    public static class Main3DPlan
    {
        /// <summary>땅 층 순서: 짧은 풀, 짙은 풀, 흙, 밭흙, 그 뒤 마당 땅(GroundNames 순, 09 9.0.6 야외 장소).</summary>
        public const int Grass = 0, DarkGrass = 1, Dirt = 2, Soil = 3;
        /// <summary>지형 층 이름(장면 만들기가 Layer_{이름}을 이 순서로 싣는다). 마당 땅 종류는 이 이름으로 찾는다.</summary>
        public static readonly string[] GroundNames = { "grass", "darkgrass", "dirt", "soil", "sand", "cobble" };

        /// <summary>한 칸의 땅 층(섞기 전). 맵 밖·성 밖은 짙은 풀.</summary>
        public static int GroundOf(SimTile t, MapScenery.Layout layout, int width, int height, ICollection<SimTile> built = null)
        {
            if (t.X < 0 || t.Y < 0 || t.X >= width || t.Y >= height) return DarkGrass;
            if (layout.Field.Contains(t)) return layout.Path.Contains(t) ? Dirt : Soil;
            if (layout.Yards.TryGetValue(t, out var yard)) { int i = Array.IndexOf(GroundNames, yard); if (i >= 0) return i; }
            if (layout.Path.Contains(t) || layout.Paving.Contains(t)) return Dirt;
            if (layout.Inside.Contains(t)) return Grass;
            if (built != null && built.Contains(t)) return Grass; // 건물 벽 칸(막힌 칸)은 성 안 마당과 같은 땅
            return DarkGrass;
        }

        /// <summary>
        /// 좌판 위 물건 (13.6 장터 단계 16): 품목별 재고에서 칸마다 놓을 소품. 단계 낮은 것부터 품목을 번갈아 채운다
        /// (식량 40·자재 3이면 양배추·판자·빵 바구니). 칸이 다 차면 멈춘다. 재고가 없으면 빈 좌판.
        /// </summary>
        public static List<(int slot, string model, float height)> StallGoods(Main3DConfig.StallGoodsLook look, IReadOnlyDictionary<string, int> stock)
        {
            var list = new List<(int, string, float)>();
            if (look?.items == null || look.slots == null) return list;
            int maxSteps = 0;
            foreach (var it in look.items) maxSteps = Mathf.Max(maxSteps, it.steps.Length);
            for (int level = 0; level < maxSteps; level++)
                foreach (var it in look.items)
                {
                    if (list.Count >= look.slots.Length) return list;
                    if (level >= it.steps.Length) continue;
                    var step = it.steps[level];
                    int have = stock != null && stock.TryGetValue(it.item, out var n) ? n : 0;
                    if (have >= step.min && step.min > 0) list.Add((list.Count, step.model, step.height));
                }
            return list;
        }

        /// <summary>
        /// 가격판 글자 (13.6 장터 단계 16): 제목 "오늘 식량 N닢", 본문 기본가 대비 "▲ ×1.5 모자람" / "▼ ×0.5 넘침" / "제값".
        /// hover면 "재고 S / 목표 T"를 더한다.
        /// </summary>
        public static (string title, string body) PriceBoardText(string itemName, int price, int basePrice, int stock, int target, bool hover)
        {
            string title = $"오늘 {itemName} {price}닢";
            string body;
            if (basePrice <= 0 || price == basePrice) body = "제값";
            else
            {
                float ratio = price / (float)basePrice;
                string r = ratio.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                body = price > basePrice ? $"▲ ×{r} 모자람" : $"▼ ×{r} 넘침";
            }
            if (hover) body += $"\n재고 {stock} / 목표 {target}";
            return (title, body);
        }

        /// <summary>
        /// 누운 몸 맞추기(09-resident-motion-3d L4_Sleep): 루트 기준 머리·발 위치에서, 몸 축(발 → 머리)이 headDir을 보게 하는
        /// 루트 방향(도)과 루트 기준 몸 중심(수평). 축이 너무 짧으면 방향이 NaN.
        /// </summary>
        public static (float yaw, Vector3 center) BedFit(Vector3 headLocal, Vector3 feetLocal, Vector3 headDir)
        {
            var axis = headLocal - feetLocal;
            axis.y = 0;
            var center = (headLocal + feetLocal) * 0.5f;
            center.y = 0;
            if (axis.sqrMagnitude < 1e-4f) return (float.NaN, center);
            float yaw = Mathf.Atan2(headDir.x, headDir.z) * Mathf.Rad2Deg - Mathf.Atan2(axis.x, axis.z) * Mathf.Rad2Deg;
            return (yaw, center);
        }

        /// <summary>공사 진행(0~1)이 넘은 문턱 수 = 드러난 단계(0 기단·허리 벽, 1 위 벽, 2 지붕). 09 9.0.6 공사.</summary>
        public static int ConstructionStage(float progress, float[] stages)
        {
            int s = 0;
            if (stages != null) foreach (var t in stages) if (progress >= t) s++;
            return s;
        }

        /// <summary>
        /// 비계 자리: 사각형 rect(x, y, w, h) 둘레 칸 중 모서리와 every 칸마다, 바깥을 보는 방향(남 0, 북 180, 동 270, 서 90).
        /// 모서리는 남·북 변의 방향을 쓴다.
        /// </summary>
        public static List<(SimTile tile, float yaw)> ScaffoldSpots(int[] rect, int every)
        {
            var list = new List<(SimTile, float)>();
            if (rect == null || rect.Length != 4 || every <= 0) return list;
            int x0 = rect[0], y0 = rect[1], x1 = x0 + rect[2] - 1, y1 = y0 + rect[3] - 1;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    bool border = x == x0 || x == x1 || y == y0 || y == y1;
                    if (!border) continue;
                    bool corner = (x == x0 || x == x1) && (y == y0 || y == y1);
                    int along = (y == y0 || y == y1) ? x - x0 : y - y0;
                    if (!corner && along % every != 0) continue;
                    float yaw = y == y1 ? 0f : y == y0 ? 180f : x == x1 ? 270f : 90f;
                    list.Add((new SimTile(x, y), yaw));
                }
            return list;
        }

        /// <summary>표에서 찾고 없으면 기본값. 시설→외관, 동작→클립, 종족→모델 표는 view3d.json(9.0.12).</summary>
        public static string Lookup(IReadOnlyDictionary<string, string> table, string key, string fallback)
            => key != null && table != null && table.TryGetValue(key, out var v) ? v : fallback;

        /// <summary>원형 → 모델 ID. 원형 모델이 없으면 종족 대표 모델(9.0.12).</summary>
        public static string ModelOf(string archetype, string species, Func<string, bool> has, IReadOnlyDictionary<string, string> speciesModel, string fallback)
            => !string.IsNullOrEmpty(archetype) && has(archetype) ? archetype : Lookup(speciesModel, species, fallback);

        /// <summary>생활 화면에서 다친 주민의 이동과 가만히 서 있는 모습을 구분한다.</summary>
        public static string ResidentLifeMotion(MotionState state, MotionsDef motions, Func<string, bool> has)
        {
            if (state.Walking && state.Injury >= motions.InjuredWalkFrom)
                state.MoveMotion = motions.Defaults.InjuredWalk;
            else if (!state.Walking && state.Injury == (int)InjuryLevel.Severe &&
                     (state.Action == null || state.Action == motions.Defaults.Idle))
                state.Action = motions.Defaults.Hurt;
            return MotionPlan.Choose(state, motions, has);
        }

        public static string InjuryBadgeLabel(InjuryLevel injury, Main3DConfig config)
        {
            switch (injury)
            {
                case InjuryLevel.Severe: return config.severeInjuryLabel;
                case InjuryLevel.Dying: return config.dyingInjuryLabel;
                default: return null;
            }
        }

        /// <summary>성벽 칸을 곧은 줄(가로·세로)로 묶는다. 각 줄은 시작 칸, 길이(칸), 가로 여부. 길이 2 미만은 기둥처럼 남긴다.</summary>
        public static List<(SimTile start, int length, bool horizontal)> WallRuns(ICollection<SimTile> walls)
        {
            var runs = new List<(SimTile, int, bool)>();
            var used = new HashSet<SimTile>();
            var sorted = new List<SimTile>(walls);
            sorted.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X)); // ID(좌표) 순, Dictionary 순서에 기대지 않는다
            // 가로 줄 먼저
            foreach (var t in sorted)
            {
                if (used.Contains(t) || walls.Contains(new SimTile(t.X - 1, t.Y))) continue;
                int n = 0;
                while (walls.Contains(new SimTile(t.X + n, t.Y))) n++;
                if (n < 3) continue;
                for (int i = 0; i < n; i++) used.Add(new SimTile(t.X + i, t.Y));
                runs.Add((t, n, true));
            }
            foreach (var t in sorted)
            {
                if (used.Contains(t) || (walls.Contains(new SimTile(t.X, t.Y - 1)) && !used.Contains(new SimTile(t.X, t.Y - 1)))) continue;
                int n = 0;
                while (walls.Contains(new SimTile(t.X, t.Y + n)) && !used.Contains(new SimTile(t.X, t.Y + n))) n++;
                if (n == 0) continue;
                for (int i = 0; i < n; i++) used.Add(new SimTile(t.X, t.Y + i));
                runs.Add((t, n, false));
            }
            return runs;
        }

        /// <summary>칸 목록의 바닥 사각형(양 끝 포함 아님).</summary>
        public static RectInt Bounds(IReadOnlyList<SimTile> tiles)
        {
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
            foreach (var t in tiles) { x0 = Math.Min(x0, t.X); y0 = Math.Min(y0, t.Y); x1 = Math.Max(x1, t.X); y1 = Math.Max(y1, t.Y); }
            return tiles.Count == 0 ? new RectInt() : new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        }

        /// <summary>칸 사각형의 3D 중심(칸 중심이 정수 좌표).</summary>
        public static Vector3 CenterOf(RectInt r) => new Vector3(r.x + (r.width - 1) * 0.5f, 0f, -(r.y + (r.height - 1) * 0.5f));

        /// <summary>시각(0~24)의 해 높이·방위(도). 9.0.3: 늦가을이라 한낮에도 45°를 넘지 않는다. 밤에는 달빛.</summary>
        public static (float elevation, float azimuth, bool day) Sun(float hour)
        {
            bool day = hour > 5.5f && hour < 19.5f;
            float t = Mathf.Clamp01(Mathf.InverseLerp(6f, 18.5f, hour));
            return day ? (Mathf.Lerp(8f, 45f, Mathf.Sin(t * Mathf.PI)), Mathf.Lerp(90f, 270f, t) - 35f, true) : (35f, 200f, false);
        }

        /// <summary>실행 중이면 Destroy, 에디트 모드(스냅샷 도구)면 DestroyImmediate.</summary>
        /// <summary>바닥에 눕힌 고리(XZ 평면, 위를 본다): 선택 표시(09 9.0.12). 안·바깥 반지름, 조각 수.</summary>
        public static Mesh RingMesh(float inner, float outer, int segments)
        {
            var v = new Vector3[segments * 2];
            var tri = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v[i * 2] = d * inner;
                v[i * 2 + 1] = d * outer;
                int n = (i + 1) % segments;
                int t = i * 6;
                tri[t] = i * 2; tri[t + 1] = n * 2; tri[t + 2] = i * 2 + 1;     // 위에서 보아 시계 방향 = 위를 본다
                tri[t + 3] = i * 2 + 1; tri[t + 4] = n * 2; tri[t + 5] = n * 2 + 1;
            }
            var m = new Mesh { name = "SelectionRing", vertices = v, triangles = tri };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// 고른 시설 바닥 둘레의 테(07 7.3 Main3D 2층 시설): 칸 사각형 area(xMax·yMax는 다음 칸)의 바깥 가장자리에서
        /// 안쪽으로 width만큼. 월드 좌표(ToWorld: x, −y), 위를 본다.
        /// </summary>
        public static Mesh FrameMesh(RectInt area, float width)
        {
            float x0 = area.xMin - 0.5f, x1 = area.xMax - 0.5f;
            float z0 = -(area.yMin - 0.5f), z1 = -(area.yMax - 0.5f); // z0 > z1
            float w = Mathf.Min(width, Mathf.Min(x1 - x0, z0 - z1) * 0.5f);
            // 바깥 4점, 안쪽 4점 (위에서 보아 시계 방향: 북서 → 북동 → 남동 → 남서)
            var v = new[]
            {
                new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), new Vector3(x0, 0, z1),
                new Vector3(x0 + w, 0, z0 - w), new Vector3(x1 - w, 0, z0 - w), new Vector3(x1 - w, 0, z1 + w), new Vector3(x0 + w, 0, z1 + w),
            };
            var tri = new int[24];
            for (int i = 0; i < 4; i++)
            {
                int n = (i + 1) % 4, t = i * 6;
                tri[t] = i; tri[t + 1] = n; tri[t + 2] = i + 4;
                tri[t + 3] = i + 4; tri[t + 4] = n; tri[t + 5] = n + 4;
            }
            var m = new Mesh { name = "FacilityFrame", vertices = v, triangles = tri };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// 가구 정면 방향(도): 첫 자리 칸(가구 기준 Sim 오프셋) 쪽을 본다. 모델 정면은 yaw 0에서 남쪽(Sim +y = 월드 −Z).
        /// 자리가 없으면 남쪽(카메라 쪽).
        /// </summary>
        /// <summary>
        /// 자리의 가구에 의자 모델이 놓이면(seatModels) 그 자리에서 재생할 동작을 의자용으로 바꾼다(chairClips: 동작 → 클립). 아니면 그대로.
        /// </summary>
        public static string ChairClip(string motion, string clip, string seatFurniture, IReadOnlyDictionary<string, string> seatModels, IReadOnlyDictionary<string, string> chairClips)
        {
            if (motion == null || seatFurniture == null || !seatModels.ContainsKey(seatFurniture)) return clip;
            return chairClips.TryGetValue(motion, out var c) ? c : clip;
        }

        /// <summary>
        /// 자리 없는 가구가 벽에 붙어 있으면(09 9.0.6): 벽을 등진 방향과 벽 쪽으로 붙인 위치 보정. 벽이 없으면 null.
        /// 벽 = 4방향 이웃의 벽 칸(테두리·칸막이), 둘 이상이면 그 합의 방향.
        /// </summary>
        public static (float yaw, Vector3 offset)? DecorLean(BuildingDef def, Talehold.Data.Tile t, float inset)
        {
            if (def == null || !def.Valid) return null;
            int sx = 0, sy = 0;
            if (def.IsWall(new Talehold.Data.Tile(t.X + 1, t.Y))) sx++;
            if (def.IsWall(new Talehold.Data.Tile(t.X - 1, t.Y))) sx--;
            if (def.IsWall(new Talehold.Data.Tile(t.X, t.Y + 1))) sy++;
            if (def.IsWall(new Talehold.Data.Tile(t.X, t.Y - 1))) sy--;
            if (sx == 0 && sy == 0) return null;
            return (FurnitureYaw(new[] { -sx, -sy }), new Vector3(Mathf.Sign(sx) * (sx != 0 ? inset : 0), 0, -Mathf.Sign(sy) * (sy != 0 ? inset : 0)));
        }

        public static float FurnitureYaw(int[] seatOffset)
        {
            if (seatOffset == null || seatOffset.Length < 2) return 0f;
            int dx = seatOffset[0], dy = seatOffset[1];
            if (Mathf.Abs(dx) > Mathf.Abs(dy)) return dx > 0 ? 270f : 90f;
            if (dy < 0) return 180f;
            return 0f;
        }

        /// <summary>
        /// 열린 건물의 허리 벽(15.2 3D 보기 규칙): 벽 칸(테두리·칸막이, 문 제외)마다 높이 height의 상자를 하나의 메시로.
        /// 월드 좌표(ToWorld: x, −y), 바닥 y = 0. 아래면은 만들지 않는다.
        /// </summary>
        public static Mesh ShellMesh(BuildingDef def, float height, float thickness)
        {
            var v = new List<Vector3>();
            var tri = new List<int>();
            var uv = new List<Vector2>();
            if (def != null && def.Valid)
            {
                float h = thickness * 0.5f;
                for (int y = def.Rect[1]; y < def.Rect[1] + def.Rect[3]; y++)
                    for (int x = def.Rect[0]; x < def.Rect[0] + def.Rect[2]; x++)
                    {
                        var t = new Tile(x, y);
                        if (!def.IsWall(t)) continue;
                        // 벽 칸을 이웃 벽 칸 쪽으로만 잇는다: 가운데 기둥 + 이웃 방향 팔
                        AddBox(v, tri, uv, new Vector3(x - h, 0, -y - h), new Vector3(x + h, height, -y + h));
                        if (def.IsWall(new Tile(x + 1, y))) AddBox(v, tri, uv, new Vector3(x + h, 0, -y - h), new Vector3(x + 1 - h, height, -y + h));
                        if (def.IsWall(new Tile(x, y + 1))) AddBox(v, tri, uv, new Vector3(x - h, 0, -y - 1 + h), new Vector3(x + h, height, -y - h));
                    }
            }
            var m = new Mesh { name = "Shell" };
            m.indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>열린 건물 바닥판: 건물 칸 사각형 전체(벽 칸 포함), y = lift. 위를 본다. UV는 칸 단위(1칸 = 1).</summary>
        public static Mesh FloorMesh(BuildingDef def, float lift)
        {
            var m = new Mesh { name = "Floor" };
            if (def == null || !def.Valid) return m;
            float x0 = def.Rect[0] - 0.5f, x1 = def.Rect[0] + def.Rect[2] - 0.5f;
            float z0 = -(def.Rect[1] - 0.5f), z1 = -(def.Rect[1] + def.Rect[3] - 0.5f);
            m.vertices = new[] { new Vector3(x0, lift, z0), new Vector3(x1, lift, z0), new Vector3(x1, lift, z1), new Vector3(x0, lift, z1) };
            m.uv = new[] { new Vector2(0, def.Rect[3]), new Vector2(def.Rect[2], def.Rect[3]), new Vector2(def.Rect[2], 0), new Vector2(0, 0) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>상자 하나(위 + 네 옆면). UV는 월드 좌표 투영(1유닛 = 텍스처 한 장): 위는 x·z, 옆은 가로·높이.</summary>
        static void AddBox(List<Vector3> v, List<int> tri, List<Vector2> uv, Vector3 a, Vector3 b)
        {
            // 위 + 네 옆면 (아래 없음). 면마다 따로 꼭짓점(평평한 음영)
            Vector3[] c =
            {
                new Vector3(a.x, a.y, a.z), new Vector3(b.x, a.y, a.z), new Vector3(b.x, a.y, b.z), new Vector3(a.x, a.y, b.z),
                new Vector3(a.x, b.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(b.x, b.y, b.z), new Vector3(a.x, b.y, b.z),
            };
            int[][] faces =
            {
                new[] { 4, 7, 6, 5 }, // 위
                new[] { 0, 4, 5, 1 }, // −z
                new[] { 2, 6, 7, 3 }, // +z
                new[] { 3, 7, 4, 0 }, // −x
                new[] { 1, 5, 6, 2 }, // +x
            };
            foreach (var f in faces)
            {
                int s = v.Count;
                var n = Vector3.Cross(c[f[1]] - c[f[0]], c[f[2]] - c[f[0]]);
                foreach (var i in f)
                {
                    var p = c[i];
                    v.Add(p);
                    uv.Add(Mathf.Abs(n.y) > 0.5f ? new Vector2(p.x, p.z) : Mathf.Abs(n.x) > 0.5f ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y));
                }
                tri.Add(s); tri.Add(s + 1); tri.Add(s + 2);
                tri.Add(s); tri.Add(s + 2); tri.Add(s + 3);
            }
        }

        public static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }

        /// <summary>등불·창이 켜지는 시각(9.0.3, 18시~6시).</summary>
        public static bool LampsOn(float hour) => hour >= 18f || hour < 6f;
    }
}
