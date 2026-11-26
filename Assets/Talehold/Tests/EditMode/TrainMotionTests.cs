using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>훈련장 검 연습 동작 (09-resident-motion-3d L2_Train, 2026-11-26 사용자 플레이).</summary>
    public class TrainMotionTests
    {
        [Test]
        public void PracticeUsesTheComboButBattleKeepsItsOwnClip()
        {
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            Assert.AreEqual("SwordCombo", cfg.Clips["practice"], "훈련은 연속 베기");
            Assert.AreEqual("SwordPractice", cfg.Clips["attack"], "전투 공격은 팀원 몫이라 그대로");
            var combo = cfg.motionClips.First(m => m.state == "SwordCombo");
            Assert.Greater(combo.end, combo.start, "앞으로 뛰어드는 뒤쪽을 잘라 쓴다");
            Assert.IsTrue(combo.loop);
        }
    }
}
