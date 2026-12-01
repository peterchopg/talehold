using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Fortress;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>짓기 화면의 순수 모델 (23.3 화면, 23.5 조건은 보인다, 23.10 단계 7).</summary>
    public class PlacementUiTests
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
        public void NeighborsAt_ListsBuiltFacilitiesNearTheOutline()
        {
            var w = ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var smithy = w.Map.Def.Buildings.First(b => b.Place == "smithy").Rect;
            // 대장간 바로 아래 4×3 윤곽
            var near = FacilityBoardModel.NeighborsAt(w, _data, "workshop", new[] { smithy[0], smithy[1] + smithy[3] + 1, 4, 3 });
            CollectionAssert.Contains(near, "smithy");
            CollectionAssert.DoesNotContain(near, "workshop", "자기 자신은 빼고");
            CollectionAssert.DoesNotContain(near, "farm", "먼 시설은 이웃이 아니다");
            Assert.IsEmpty(FacilityBoardModel.NeighborsAt(w, _data, "workshop", new[] { 30, 4, 1, 1 }).Where(id => id == "farm"));
        }

        [Test]
        public void UnlockText_ShowsEveryConditionOfALockedFacility()
        {
            foreach (var def in _data.FacilitiesOf("first_winter").Where(f => f.Start == FacilityStarts.Locked))
            {
                string text = FacilityBoardModel.UnlockText(_data, def);
                Assert.IsNotNull(text, def.Id);
                StringAssert.DoesNotContain("{", text, def.Id + ": 채워지지 않은 자리표시");
                Assert.AreEqual(def.Unlock.Count, text.Split('·').Length, def.Id + ": 조건마다 한 토막");
            }
            Assert.IsNull(FacilityBoardModel.UnlockText(_data, _data.FacilitiesOf("first_winter").First(f => f.Id == "farm")));
        }

        [Test]
        public void LockedRow_ShowsItsConditionsAsTheReason()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var locked = w.Map.Facilities.All.FirstOrDefault(e => !e.Unlocked);
            Assume.That(locked, Is.Not.Null, "이 시드에 잠긴 시설이 있다");
            var row = FacilityBoardModel.Rows(w).First(r => r.Def.Id == locked.Def.Id);
            Assert.AreEqual("err.facility_locked", row.Blocked);
        }
    }
}
