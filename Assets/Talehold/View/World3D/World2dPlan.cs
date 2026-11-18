using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.World3D
{
    /// <summary>
    /// 등각 도트 2D 비교 시험의 계산 (09 9.19). 순수 함수라 씬 없이 시험한다.
    /// 칸 (x, y) → 화면 평면 (x + y, (x − y)/2): 3D 화면(9.17, 방위 45°)과 같은 방향이다(+x는 오른쪽 위, +y는 오른쪽 아래,
    /// 남·서쪽 벽이 화면 앞). 칸 하나 = 64×32 px 마름모 = 2×1 유닛(1 px = 1/32 유닛).
    /// </summary>
    public static class World2dPlan
    {
        public readonly struct WallRun
        {
            public readonly SimTile Start;
            public readonly SimTile End;
            public readonly bool AlongX;
            public int Length => AlongX ? End.X - Start.X : End.Y - Start.Y;

            public WallRun(SimTile start, SimTile end, bool alongX)
            {
                Start = start;
                End = end;
                AlongX = alongX;
            }
        }

        public const float PixelsPerUnit = 32f;

        /// <summary>칸 가운데의 화면 평면 좌표.</summary>
        public static Vector3 ToWorld(float x, float y) => new Vector3(x + y, (x - y) * 0.5f, 0f);

        public static SimTile ToTile(Vector3 world)
        {
            float x = (world.x + 2f * world.y) / 2f, y = (world.x - 2f * world.y) / 2f;
            return new SimTile(Mathf.RoundToInt(x), Mathf.RoundToInt(y));
        }

        /// <summary>앞뒤 그리기 순서: 화면 아래(앞)일수록 크다. 바닥 점의 y로 정한다.</summary>
        public static int Order(float worldY, int bias = 0) => 10000 + Mathf.RoundToInt(-worldY * 64f) + bias;

        /// <summary>3D 방향(월드 x·z)을 2D 화면 평면 방향으로: 칸 증가량 (dx, dy=−dz)을 그대로 옮긴다.</summary>
        public static Vector3 Direction3d(float dx, float dy) => new Vector3(dx, 0f, -dy);

        /// <summary>인접한 벽 칸의 중심을 잇는 구간. 문 칸에서는 끊고, 모서리에서는 두 방향이 한 점에서 만난다.</summary>
        public static IEnumerable<(SimTile a, SimTile b)> WallEdges(BuildingDef building)
        {
            if (building == null || !building.Valid) yield break;
            int x0 = building.Rect[0], y0 = building.Rect[1];
            int x1 = x0 + building.Rect[2] - 1, y1 = y0 + building.Rect[3] - 1;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var a = new SimTile(x, y);
                    if (!building.IsWall(a)) continue;
                    var right = new SimTile(x + 1, y);
                    if (x < x1 && building.IsWall(right) &&
                        (y == y0 || y == y1 || building.IsPartition(a) && building.IsPartition(right)))
                        yield return (a, right);
                    var down = new SimTile(x, y + 1);
                    if (y < y1 && building.IsWall(down) &&
                        (x == x0 || x == x1 || building.OnVerticalPartition(a) && building.OnVerticalPartition(down)))
                        yield return (a, down);
                }
        }

        /// <summary>문에서 끊긴 일직선 벽 구간. 건물 부품은 이 길이와 방향으로 배치한다.</summary>
        public static IEnumerable<WallRun> WallRuns(BuildingDef building)
        {
            var edges = WallEdges(building).ToList();
            foreach (bool alongX in new[] { true, false })
            {
                var groups = edges.Where(e => (e.a.Y == e.b.Y) == alongX)
                    .GroupBy(e => alongX ? e.a.Y : e.a.X).OrderBy(g => g.Key);
                foreach (var group in groups)
                {
                    var ordered = alongX ? group.OrderBy(e => e.a.X) : group.OrderBy(e => e.a.Y);
                    bool hasRun = false;
                    SimTile start = default, end = default;
                    foreach (var edge in ordered)
                    {
                        if (!hasRun) { start = edge.a; end = edge.b; hasRun = true; }
                        else if (edge.a == end) end = edge.b;
                        else { yield return new WallRun(start, end, alongX); start = edge.a; end = edge.b; }
                    }
                    if (hasRun) yield return new WallRun(start, end, alongX);
                }
            }
        }
    }
}
