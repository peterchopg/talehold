using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.World3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>화면에 도구 얹기 (09 9.18.11 구현 규칙 단계 ②).</summary>
    public class ToolOverlayTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [Test]
        public void ToolChoiceFollowsMotionAndWeapon()
        {
            Assert.AreEqual("hammer", ToolOverlay.ToolFor(_data.Motions.Motion("strike"), null, _data).Id);
            Assert.AreEqual("hoe", ToolOverlay.ToolFor(_data.Motions.Motion("dig"), null, _data).Id);
            Assert.IsNull(ToolOverlay.ToolFor(_data.Motions.Motion("stir"), null, _data), "국자는 아직 그림이 없다");
            Assert.IsNull(ToolOverlay.ToolFor(_data.Motions.Motion("talk"), null, _data), "대화는 얹지 않는다");
            var attack = _data.Motions.Motion("attack");
            Assert.AreEqual("spear", ToolOverlay.ToolFor(attack, "spear", _data).Id, "weapon = 든 무기");
            Assert.IsNull(ToolOverlay.ToolFor(attack, _data.Weapons.DefaultWeapon, _data), "맨손은 얹지 않는다");
            Assert.AreEqual("pitchfork", ToolOverlay.WeaponOf("garon", _data), "가론의 대표 무기");
        }

        [Test]
        public void HandAndGripLineUpAndMirror()
        {
            const float u = 1f / 32f;
            var feet = new Vector2(10f, 5f);
            var hand = new[] { 24, 13 };
            var h = ToolOverlay.HandWorld(feet, hand, false, 32, 48, u);
            Assert.AreEqual(10f + (24.5f - 16f) * u, h.x, 1e-5f);
            Assert.AreEqual(5f + (48f - 13.5f) * u, h.y, 1e-5f);
            var hf = ToolOverlay.HandWorld(feet, hand, true, 32, 48, u);
            Assert.AreEqual(feet.x - (h.x - feet.x), hf.x, 1e-5f, "뒤집으면 칸 가운데를 축으로 거울");

            var grip = new[] { 4, 10 };
            var p = ToolOverlay.ToolPivot(h, grip, false, u);
            Assert.AreEqual(h.x - 4.5f * u, p.x, 1e-5f, "왼쪽 위 기준점에서 쥐는 점만큼");
            Assert.AreEqual(h.y + 10.5f * u, p.y, 1e-5f);
            var pf = ToolOverlay.ToolPivot(hf, grip, true, u);
            Assert.AreEqual(hf.x + 4.5f * u, pf.x, 1e-5f, "뒤집으면 기준점을 축으로 거울");
        }

        [Test]
        public void FistRectMirrorsLikeTheBody()
        {
            var r = ToolOverlay.FistLocal(new[] { 21, 10, 6, 6 }, false, 32, 48);
            Assert.AreEqual(21f / 32f, r.x, 1e-5f);
            Assert.AreEqual(27f / 32f, r.y, 1e-5f);
            Assert.AreEqual(1f - 16f / 48f, r.z, 1e-5f);
            Assert.AreEqual(1f - 10f / 48f, r.w, 1e-5f);
            var rf = ToolOverlay.FistLocal(new[] { 21, 10, 6, 6 }, true, 32, 48);
            Assert.AreEqual(5f / 32f, rf.x, 1e-5f, "뒤집으면 왼쪽에서 5픽셀");
        }

        [Test]
        public void TrialWiringForGaron()
        {
            Assert.IsTrue(_data.Anchors.ContainsKey("garon"), "가론 시험 기준점");
            Assert.IsNull(_data.Anchors["garon"].At("base", 0, 0), "광장 대기·이동 중에는 쇠스랑을 들지 않는다");
            Assert.IsNotNull(_data.Anchors["garon"].At("battle", 0, 2), "전투 공격 칸에도 무기 기준점이 있다");
            for (int row = 0; row <= 1; row++)
                for (int col = 3; col <= 5; col++)
                    Assert.IsNotNull(_data.Anchors["garon"].At("work", row, col), $"가론 훈련 찌르기 기준점 {row}/{col}");
            var a = _data.Anchors["garon"].At("work", 0, 0);
            Assert.IsNotNull(a);
            Assert.AreEqual("work", _data.Motions.Motion("strike").Sheet);
            Assert.AreEqual("strike_baked", _data.Motions.Motion("strike").Fallback, "work 시트가 없는 인물은 옛 그림");
            foreach (var t in _data.Tools.Tools.Where(t => t.Angles.Count == 3))
                foreach (var angle in t.Angles)
                {
                    var s = Resources.Load<Sprite>("Pixel2D/Tools/" + angle.Sprite);
                    Assert.IsNotNull(s, angle.Sprite);
                    Assert.AreEqual(new Vector2(0f, s.rect.height), s.pivot, $"{angle.Sprite}: 기준점 왼쪽 위");
                }
        }
    }
}
