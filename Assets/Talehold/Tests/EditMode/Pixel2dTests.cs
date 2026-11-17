using System.IO;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.World3D;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.Tests
{
    /// <summary>등각 도트 2D 비교 시험 (09 9.19): 좌표와 앞뒤 순서.</summary>
    public class Pixel2dTests
    {
        [Test]
        public void DefaultGameViewUsesPixel2d()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid);
            Assert.IsTrue(result.Data.Balance.World3d.Enabled);
            Assert.IsTrue(result.Data.Balance.World3d.Pixel2d.Enabled);
        }

        [Test]
        public void TileAndScreenRoundTrip()
        {
            for (int y = 0; y < 6; y++)
                for (int x = 0; x < 6; x++)
                    Assert.AreEqual(new SimTile(x, y), World2dPlan.ToTile(World2dPlan.ToWorld(x, y)));
        }

        [Test]
        public void SameOrientationAs3dCamera()
        {
            var o = World2dPlan.ToWorld(10, 10);
            var east = World2dPlan.ToWorld(11, 10) - o;
            var south = World2dPlan.ToWorld(10, 11) - o;
            Assert.Greater(east.x, 0f); Assert.Greater(east.y, 0f); // +x: 오른쪽 위
            Assert.Greater(south.x, 0f); Assert.Less(south.y, 0f);   // +y(남쪽): 오른쪽 아래 → 남쪽 벽이 화면 앞
            Assert.AreEqual(2f, (World2dPlan.ToWorld(1, 1) - World2dPlan.ToWorld(0, 0)).x, 1e-5f, "화면 가로로 이웃한 칸 사이 = 64 px = 2 유닛");
        }

        [Test]
        public void LowerOnScreenDrawsInFront()
        {
            Assert.Greater(World2dPlan.Order(-3f), World2dPlan.Order(2f));
        }
    }
}
