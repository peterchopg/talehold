using System.IO;
using NUnit.Framework;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>양손 연장 겨누기 (09-resident-motion-3d 밭 갈기·물주기, 2026-11-26 사용자 플레이).</summary>
    public class HeldAimTests
    {
        [Test]
        public void AimTurnsTheShaftAlongTheHandsAndTheBladeForward()
        {
            var dir = new Vector3(0.2f, -0.8f, 0.5f);
            var q = HeldItems.AimRotation(dir, Vector3.forward, Vector3.down, Vector3.forward);
            Assert.Less(Vector3.Angle(q * Vector3.down, dir), 0.5f, "자루 축이 두 손을 잇는다");
            Assert.Greater(Vector3.Dot(q * Vector3.forward, Vector3.forward), 0f, "날은 앞쪽을 본다");
        }

        [Test]
        public void FarmToolsAimFromData()
        {
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            var dig = cfg.HeldOf("dig");
            Assert.AreEqual("left", dig.aimAt, "삽은 왼손을 지난다");
            Assert.IsTrue(dig.Aims);
            Assert.Greater(dig.aimMaxSide, 0f);
            Assert.Less(dig.aimMaxSide, 1f);
            var water = cfg.HeldOf("water");
            Assert.IsTrue(water.Aims, "물뿌리개는 앞·아래로 기운다");
            Assert.AreEqual(0f, water.aimDir[1]);
            Assert.Less(water.pourDir[1], 0f);
            Assert.AreEqual("FarmWater", cfg.Clips["water"]);
            Assert.IsTrue(cfg.HeldOf("harvest").fist);
            Assert.AreEqual("harvest_pull", cfg.farmPlots.HarvestMotion("turnip", "harvest"));
            Assert.IsNull(cfg.HeldOf("harvest_pull"));
            Assert.AreNotEqual("Serve", cfg.Clips["water"], "건네기 동작은 손이 배 앞이라 물뿌리개가 몸에 묻힌다");
        }
    }
}
