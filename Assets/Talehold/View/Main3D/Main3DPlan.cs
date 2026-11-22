using System;
using System.Collections.Generic;
using Talehold.Data;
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
        /// <summary>땅 층 순서: 짧은 풀, 짙은 풀, 흙, 밭흙.</summary>
        public const int Grass = 0, DarkGrass = 1, Dirt = 2, Soil = 3;

        /// <summary>한 칸의 땅 층(섞기 전). 맵 밖·성 밖은 짙은 풀.</summary>
        public static int GroundOf(SimTile t, MapScenery.Layout layout, int width, int height, ICollection<SimTile> built = null)
        {
            if (t.X < 0 || t.Y < 0 || t.X >= width || t.Y >= height) return DarkGrass;
            if (layout.Field.Contains(t)) return Soil;
            if (layout.Path.Contains(t) || layout.Paving.Contains(t)) return Dirt;
            if (layout.Inside.Contains(t)) return Grass;
            if (built != null && built.Contains(t)) return Grass; // 건물 벽 칸(막힌 칸)은 성 안 마당과 같은 땅
            return DarkGrass;
        }

        /// <summary>표에서 찾고 없으면 기본값. 시설→외관, 동작→클립, 종족→모델 표는 view3d.json(9.0.12).</summary>
        public static string Lookup(IReadOnlyDictionary<string, string> table, string key, string fallback)
            => key != null && table != null && table.TryGetValue(key, out var v) ? v : fallback;

        /// <summary>원형 → 모델 ID. 원형 모델이 없으면 종족 대표 모델(9.0.12).</summary>
        public static string ModelOf(string archetype, string species, Func<string, bool> has, IReadOnlyDictionary<string, string> speciesModel, string fallback)
            => !string.IsNullOrEmpty(archetype) && has(archetype) ? archetype : Lookup(speciesModel, species, fallback);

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

        public static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }

        /// <summary>등불·창이 켜지는 시각(9.0.3, 18시~6시).</summary>
        public static bool LampsOn(float hour) => hour >= 18f || hour < 6f;
    }
}
