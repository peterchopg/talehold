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

        [Test]
        public void SwordIsGrippedAcrossThePalm()
        {
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            var sword = cfg.HeldOfItem("sword");
            Assert.IsTrue(sword.fist, "모델마다 손 뼈가 달리 비틀려 고정 회전 대신 주먹 축으로 쥔다");
            Assert.Greater(sword.palm, 0f, "손목이 아니라 손바닥 가운데");
            // 자루 축은 엄지 쪽(손가락과 직각)으로, 날 면은 손가락 쪽으로
            var thumb = new Vector3(0.3f, 0.2f, 0.9f);
            var fingers = Vector3.up;
            var q = HeldItems.AimRotation(Vector3.ProjectOnPlane(thumb, fingers).normalized, fingers, sword.Axis, sword.Face);
            Assert.Less(Mathf.Abs(Vector3.Dot(q * sword.Axis, fingers)), 0.01f, "자루가 손가락과 직각");
        }
    }
}
