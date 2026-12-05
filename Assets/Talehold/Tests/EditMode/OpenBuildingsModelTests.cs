using NUnit.Framework;
using Talehold.Sim.Core;
using Talehold.View.Main3D;

namespace Talehold.Tests
{
    /// <summary>열 건물 판정 (15.2 3D 보기 규칙, 2026-12-05 고른 주민의 건물·나갈 때 여유).</summary>
    public class OpenBuildingsModelTests
    {
        static readonly CharacterId Tor = new CharacterId(1), Hanel = new CharacterId(2);

        /// <summary>멀리(확대 1)에서 아무것도 고르지 않은 입력. 시험마다 필요한 것만 채운다.</summary>
        static OpenBuildingsInput Far(float dt = 0.1f) => new OpenBuildingsInput
        {
            Zoom01 = 1f, InteriorZoom = 0.3f, DeltaSeconds = dt, LingerSeconds = 1.5f,
        };

        static OpenBuildingsInput Picked(CharacterId who, string place, float dt = 0.1f)
        {
            var i = Far(dt);
            i.Selected = who;
            i.SelectedPlace = place;
            return i;
        }

        [Test]
        public void OpenBuildings_SelectedResidentInside_OpensThatBuilding()
        {
            var m = new OpenBuildingsModel();
            var open = m.Update(Picked(Tor, "canteen"));
            Assert.That(open, Is.EquivalentTo(new[] { "canteen" }));
        }

        [Test]
        public void OpenBuildings_SelectedResidentOutside_OpensNothing()
        {
            var m = new OpenBuildingsModel();
            Assert.That(m.Update(Picked(Tor, null)), Is.Empty);
        }

        [Test]
        public void OpenBuildings_ResidentLeaves_StaysOpenForLingerThenCloses()
        {
            var m = new OpenBuildingsModel();
            m.Update(Picked(Tor, "canteen"));
            Assert.That(m.Update(Picked(Tor, null, 0.1f)), Does.Contain("canteen"), "나간 프레임");
            Assert.That(m.Update(Picked(Tor, null, 1.3f)), Does.Contain("canteen"), "여유 1.5초 안(1.3초 지남)");
            Assert.That(m.Update(Picked(Tor, null, 0.3f)), Is.Empty, "여유가 지났다(1.6초)");
        }

        [Test]
        public void OpenBuildings_ResidentCrossesThreshold_DoesNotFlicker()
        {
            var m = new OpenBuildingsModel();
            string[] path = { "canteen", null, "canteen", null, null, "canteen", null };
            foreach (var place in path)
                Assert.That(m.Update(Picked(Tor, place, 0.2f)), Does.Contain("canteen"), "문턱을 오가는 동안 계속 열려 있다");
        }

        [Test]
        public void OpenBuildings_ResidentWalksIntoAnother_OpensNewAndLingersOld()
        {
            var m = new OpenBuildingsModel();
            m.Update(Picked(Tor, "canteen"));
            Assert.That(m.Update(Picked(Tor, "tavern", 0.1f)), Is.EquivalentTo(new[] { "canteen", "tavern" }));
            Assert.That(m.Update(Picked(Tor, "tavern", 2f)), Is.EquivalentTo(new[] { "tavern" }));
        }

        [Test]
        public void OpenBuildings_Deselect_ClosesImmediately()
        {
            var m = new OpenBuildingsModel();
            m.Update(Picked(Tor, "canteen"));
            m.Update(Picked(Tor, null, 0.1f)); // 나가서 여유 중
            Assert.That(m.Update(Far(0.1f)), Is.Empty, "선택을 풀면 여유를 버린다");
        }

        [Test]
        public void OpenBuildings_SelectOtherResident_DropsLingerOfFirst()
        {
            var m = new OpenBuildingsModel();
            m.Update(Picked(Tor, "canteen"));
            m.Update(Picked(Tor, null, 0.1f));
            Assert.That(m.Update(Picked(Hanel, "smithy", 0.1f)), Is.EquivalentTo(new[] { "smithy" }));
        }

        [Test]
        public void OpenBuildings_ZeroLinger_ClosesAsSoonAsResidentLeaves()
        {
            var m = new OpenBuildingsModel();
            var i = Picked(Tor, "canteen"); i.LingerSeconds = 0f;
            m.Update(i);
            i.SelectedPlace = null;
            Assert.That(m.Update(i), Is.Empty);
        }

        [Test]
        public void OpenBuildings_Editing_OpensAll()
        {
            var m = new OpenBuildingsModel();
            var i = Far(); i.Editing = true; i.AllPlaces = new[] { "canteen", "tavern", "smithy" };
            Assert.That(m.Update(i), Is.EquivalentTo(new[] { "canteen", "tavern", "smithy" }));
        }

        [Test]
        public void OpenBuildings_SelectedFacility_Opens()
        {
            var m = new OpenBuildingsModel();
            var i = Far(); i.SelectedFacility = "tavern";
            Assert.That(m.Update(i), Is.EquivalentTo(new[] { "tavern" }));
        }

        [Test]
        public void OpenBuildings_FollowedResidentInside_OpensRegardlessOfZoom()
        {
            var m = new OpenBuildingsModel();
            var i = Far(); i.FollowedPlace = "canteen";
            Assert.That(m.Update(i), Is.EquivalentTo(new[] { "canteen" }));
        }

        [Test]
        public void OpenBuildings_CenterTile_OpensOnlyWhenNear()
        {
            var m = new OpenBuildingsModel();
            var i = Far(); i.CenterPlace = "canteen";
            Assert.That(m.Update(i), Is.Empty, "멀리(확대 1)");
            i.Zoom01 = 0.3f;
            Assert.That(m.Update(i), Is.EquivalentTo(new[] { "canteen" }), "가까이(interiorZoom 이하)");
        }

        [Test]
        public void OpenBuildings_EveryFrame_ReusesOneSet()
        {
            var m = new OpenBuildingsModel();
            var first = m.Update(Picked(Tor, "canteen"));
            for (int k = 0; k < 10; k++)
                Assert.That(m.Update(Picked(Tor, k % 2 == 0 ? null : "canteen")), Is.SameAs(first));
            Assert.That(m.Open, Is.SameAs(first));
        }
    }
}
