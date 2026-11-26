using System.IO;
using NUnit.Framework;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>카메라 거리·밤 밝기 (09 9.0.2 거리·밤, 2026-11-26 플레이 시험).</summary>
    public class CameraLookTests
    {
        [Test]
        public void CameraReadsWiderZoomAndBrighterNightFromData()
        {
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            var c = cfg.camera;
            Assert.Less(c.distNear, c.distDefault);
            Assert.Less(c.distDefault, c.distFar);
            Assert.GreaterOrEqual(c.distFar, 80f, "멀리는 요새 전체가 한 화면");
            Assert.Greater(c.nightSun, 0.35f, "밤 해가 예전(0.35)보다 밝다");
            Assert.Greater(c.nightAmbient, 1f, "밤 환경광 배율");
        }
    }
}
