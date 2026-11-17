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
    }
}
