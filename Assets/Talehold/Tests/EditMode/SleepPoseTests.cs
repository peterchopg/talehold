using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>잠자기: 침구에 맞추기·두 자세 (09-resident-motion-3d L4_Sleep, 2026-11-26 사용자 플레이).</summary>
    public class SleepPoseTests
    {
        static Main3DConfig Cfg() => Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));

        [Test]
        public void BodyAxisTurnsToTheBedHeadAndCentres()
        {
            // 루트 기준으로 머리가 +x, 발이 −x에 누운 몸을 머리가 북(+z)을 보게
            var (yaw, center) = Main3DPlan.BedFit(new Vector3(0.8f, 0.2f, 0.3f), new Vector3(-0.8f, 0.1f, 0.3f), Vector3.forward);
            var rot = Quaternion.Euler(0, yaw, 0);
            Assert.Less(Vector3.Angle(rot * Vector3.right, Vector3.forward), 0.5f, "몸 축이 침구 머리 쪽");
            Assert.AreEqual(new Vector3(0f, 0f, 0.3f), center, "몸 중심(수평)");
            Assert.IsTrue(float.IsNaN(Main3DPlan.BedFit(Vector3.zero, Vector3.zero, Vector3.forward).yaw), "축이 없으면 돌리지 않는다");
        }

        [Test]
        public void EachNightPicksOnePoseAndBothAppear()
        {
            var cfg = Cfg();
            Assert.AreEqual(2, cfg.sleepPoses.Length, "엎드림·똑바로");
            Assert.AreEqual("Sleep", cfg.Clips["lie"], "lie의 기본 클립이 첫 자세");
            const long day = 24 * 60;
            Assert.AreEqual(cfg.SleepPose(3, 5 * day - 60), cfg.SleepPose(3, 5 * day + 5 * 60), "같은 밤(자정 앞뒤)은 같은 자세");
            var seen = new HashSet<string>();
            for (int id = 1; id <= 12; id++)
                for (int night = 1; night <= 6; night++) seen.Add(cfg.SleepPose(id, night * day));
            CollectionAssert.AreEquivalent(cfg.sleepPoses, seen, "주민·밤에 따라 두 자세가 다 나온다");
            CollectionAssert.Contains(cfg.beds, "bedroll");
        }
    }
}
