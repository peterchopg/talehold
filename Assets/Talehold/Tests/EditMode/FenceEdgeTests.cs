using NUnit.Framework;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>3D 울타리는 칸 사이 변 위에 놓는다 (15 울타리, 2026-11-26 사용자 플레이).</summary>
    public class FenceEdgeTests
    {
        [Test]
        public void FenceSitsHalfATileTowardItsEdge()
        {
            // MapScenery 방향 순서 북(y−1)·동(x+1)·남(y+1)·서(x−1). 3D z = −Sim y.
            Assert.AreEqual(new Vector3(0, 0, 0.5f), Main3DMap.EdgeOffset(0), "북");
            Assert.AreEqual(new Vector3(0.5f, 0, 0), Main3DMap.EdgeOffset(1), "동");
            Assert.AreEqual(new Vector3(0, 0, -0.5f), Main3DMap.EdgeOffset(2), "남");
            Assert.AreEqual(new Vector3(-0.5f, 0, 0), Main3DMap.EdgeOffset(3), "서");
            // 이웃한 두 칸이 같은 변을 가리키면 같은 자리
            var a = new Vector3(5, 0, -5) + Main3DMap.EdgeOffset(1);
            var b = new Vector3(6, 0, -5) + Main3DMap.EdgeOffset(3);
            Assert.AreEqual(a, b);
        }
    }
}
