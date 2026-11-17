using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.World3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>지붕 걷기 1차: 가림 걷기 (09 9.17 구현 규칙, 15.2).</summary>
    public class CutawayTests
    {
        static GameData _data;
        static World3dBalance B => _data.Balance.World3d;
        static Vector3 Forward => Quaternion.Euler(B.Pitch, B.Yaw, 0f) * Vector3.forward;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        // 타일 (18..21, 29..32) 건물: 숙소 (first_winter)
        static readonly RectInt Quarters = new RectInt(18, 29, 4, 4);

        [Test]
        public void BoxCoversTilesFromGroundToRidge()
        {
            var box = CutawayPlan.BoxOf(Quarters, 3f);
            Assert.AreEqual(new Vector3(17.5f, 0f, -32.5f), box.min);
            Assert.AreEqual(new Vector3(21.5f, 3f, -28.5f), box.max);
        }

        [Test]
        public void ResidentBehindBuildingIsHiddenButInFrontIsNot()
        {
            var box = CutawayPlan.BoxOf(Quarters, 1.6f + 1.4f);
            var probes = B.Cutaway.ProbeHeights;
            Assert.IsTrue(CutawayPlan.Occludes(box, World3dPlan.ToWorld(21, 28), probes, Forward), "숙소 일터 점(건물 북쪽)은 남서쪽 카메라에서 가려진다");
            Assert.IsFalse(CutawayPlan.Occludes(box, World3dPlan.ToWorld(21, 33), probes, Forward), "건물 남쪽은 가리지 않는다");
            Assert.IsFalse(CutawayPlan.Occludes(box, World3dPlan.ToWorld(16, 30), probes, Forward), "건물 서쪽은 가리지 않는다");
            Assert.IsFalse(CutawayPlan.Occludes(box, World3dPlan.ToWorld(21, 14), probes, Forward), "멀리 북쪽이면 광선이 지붕 위로 지나간다");
            Assert.IsTrue(CutawayPlan.Occludes(box, World3dPlan.ToWorld(19, 30), probes, Forward), "건물 안이면 가린다");
        }

        [Test]
        public void SouthAndWestWallsFaceTheDefaultCamera()
        {
            Assert.IsTrue(CutawayPlan.FacesCamera(Vector3.back, Forward), "남쪽(−Z) 벽");
            Assert.IsTrue(CutawayPlan.FacesCamera(Vector3.left, Forward), "서쪽(−X) 벽");
            Assert.IsFalse(CutawayPlan.FacesCamera(Vector3.forward, Forward), "북쪽 벽은 안쪽 벽");
            Assert.IsFalse(CutawayPlan.FacesCamera(Vector3.right, Forward), "동쪽 벽은 안쪽 벽");
        }

        [Test]
        public void OpenRules()
        {
            Assert.IsFalse(CutawayPlan.Open(false, false, false, true, false), "기본은 덮임");
            Assert.IsTrue(CutawayPlan.Open(true, false, false, true, false), "마우스");
            Assert.IsTrue(CutawayPlan.Open(false, true, false, false, false), "고른 주민은 가림 설정과 상관없이");
            Assert.IsTrue(CutawayPlan.Open(false, false, true, true, false), "주민 가림");
            Assert.IsFalse(CutawayPlan.Open(false, false, true, false, false), "가림 걷기를 끄면 주민 가림은 무시");
            Assert.IsTrue(CutawayPlan.Open(false, false, false, false, true), "실내 보기");
        }

        [Test]
        public void MapBuildsSplitBuildingsAndCutsThem()
        {
            var host = new GameObject("Cutaway Test");
            try
            {
                var map = _data.Maps[0];
                var view = host.AddComponent<MapView3D>();
                view.Build(map, B, _data.Balance.PlaceholderArt);
                Assert.AreEqual(view.Layout.Buildings.Count, view.Buildings.Count, "건물마다 하나");
                Assert.IsTrue(view.Buildings.All(b => b.Walls.Count > 0 && b.Roof != null));

                view.UpdateCutaway(Forward, null, new List<Vector3>(), null, false);
                Assert.IsTrue(view.Buildings.All(b => !b.Open && b.Roof.activeSelf), "아무도 가리지 않으면 덮여 있다");

                var quarters = view.Buildings.First(b => b.Place == "quarters");
                view.UpdateCutaway(Forward, null, new List<Vector3> { World3dPlan.ToWorld(21, 28) }, null, false);
                Assert.IsTrue(quarters.Open, "가려진 주민이 있으면 걷힌다");
                Assert.IsFalse(quarters.Roof.activeSelf, "지붕을 숨긴다");
                foreach (var (outward, full, low) in quarters.Walls)
                {
                    bool facing = outward.Any(n => CutawayPlan.FacesCamera(n, Forward));
                    Assert.AreEqual(!facing, full.activeSelf, $"{outward}: 카메라 쪽 벽만 낮춘다");
                    Assert.AreEqual(facing, low.activeSelf);
                }
                Assert.AreEqual(1, view.Buildings.Count(b => b.Open), "가리는 건물만 걷는다");

                view.UpdateCutaway(Forward, null, new List<Vector3>(), null, true);
                Assert.IsTrue(view.Buildings.All(b => b.Open), "실내 보기는 모두 걷는다");

                var ray = new Ray(quarters.Box.center + Forward * -50f, Forward);
                view.UpdateCutaway(Forward, ray, new List<Vector3>(), null, false);
                Assert.IsTrue(quarters.Open, "마우스 광선이 닿으면 걷힌다");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }
    }
}
