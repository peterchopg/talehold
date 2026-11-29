using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View;
using Talehold.View.Ui;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>3차 플레이 시험 수정 (07 식량·자재 쪽지, 창이 붙드는 멈춤, 시설 효과 줄, 2026-11-26).</summary>
    public class Playtest3Tests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld() => NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);

        [Test]
        public void RollingChangeWaitsForAFullDayThenComparesWithADayAgo()
        {
            var r = new RollingChange();
            long h = SimClock.MinutesPerHour;
            for (int i = 0; i < 23; i++) Assert.IsNull(r.Update(i * h, 100 - i), "하루치가 모이기 전 " + i);
            Assert.AreEqual(-23, r.Update(23 * h, 77));
            for (int i = 24; i < 48; i++) r.Update(i * h + 5, 77 + (i - 23) * 2);
            Assert.AreEqual(77 + 25 * 2 - (77 + 2), r.Update(48 * h, 77 + 25 * 2), "하루 전 값과 비교한다");
            Assert.IsNull(r.Update(2 * h, 50), "불러오기로 시간이 되돌아가면 다시 모은다");
        }

        [Test]
        public void FoodSlipWithoutAFullDayOnlyNamesMissingProducers()
        {
            var w = NewWorld();
            w.Characters.Present().OrderBy(c => c.Id.Value).First().JobId = "farmer";
            Assert.IsNull(GuideModel.FoodWhy(w, _data, null), "농부가 있으면 하루치를 볼 때까지 기다린다");
            foreach (var c in w.Characters.Present().Where(c => c.JobId == "farmer").ToList()) c.JobId = null;
            Assert.AreEqual(_data.Strings.Get("hud.food.why.none", "농부"), GuideModel.FoodWhy(w, _data, null));
        }

        [Test]
        public void MaterialSlipWhenNobodyGathersAndStockIsLow()
        {
            var w = NewWorld();
            foreach (var c in w.Characters.Present().Where(c => c.JobId == "gatherer").ToList()) c.JobId = null;
            int low = _data.Balance.Hud.MaterialLow;
            Assert.AreEqual(_data.Strings.Get("hud.material.why.none", "채집꾼", "5"), GuideModel.MaterialWhy(w, _data, 5));
            Assert.IsNull(GuideModel.MaterialWhy(w, _data, low), "넉넉하면 없다");
            w.Characters.Present().OrderBy(c => c.Id.Value).First().JobId = "gatherer";
            Assert.IsNull(GuideModel.MaterialWhy(w, _data, 5), "채집꾼이 있으면 없다");
        }

        [Test]
        public void EmptyEffectLevelsDescribeTheirSeats()
        {
            var training = _data.Facilities.Values.SelectMany(l => l).First(f => f.Id == "training_ground");
            Assert.AreEqual(0, training.Level(1).Effects.Count);
            string text = GameHud.FurnitureText(_data, training, 1);
            StringAssert.Contains(_data.Strings.Get("hud.fac.furniture.next", "허수아비", "5", "8"), text);
            StringAssert.DoesNotContain("허수아비 8→", GameHud.FurnitureText(_data, training, 3) ?? "", "마지막 단계는 다음이 없다");
        }

        [Test]
        public void WindowHoldsReleaseInAnyOrderAndKeepThePlayersPause()
        {
            var go = new GameObject("runner");
            try
            {
                var runner = go.AddComponent<SimRunner>();
                runner.Hold("info", true);
                runner.Hold("jobs", true);
                runner.Hold("info", false);
                Assert.IsTrue(runner.Stopped, "직무 보드가 아직 열려 있다");
                runner.Hold("jobs", false);
                Assert.IsFalse(runner.Stopped, "모두 닫으면 흐른다");
                runner.Paused = true;
                runner.Hold("jobs", true);
                runner.Hold("jobs", false);
                Assert.IsTrue(runner.Stopped, "플레이어 일시정지는 창이 풀지 않는다");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
