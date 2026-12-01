using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using Talehold.View.Ui;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>공사가 멈춘 이유 (07 시설 카드 경고 한 줄, 2026-11-26 2차 플레이 시험).</summary>
    public class StallWhyTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World Ordered(params string[] facilities)
        {
            var w = ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            foreach (var f in facilities)
            {
                w.Enqueue(new OrderUpgradeCommand(f));
                w.Tick();
                Assert.IsTrue(w.Commands.History.Last().Result.Accepted, f + " 주문");
            }
            return w;
        }

        static string Builders() => string.Join("·", _data.Jobs.Where(j => j.Builds).Select(j => j.Name));

        [Test]
        public void NoBuildersIsTheReason()
        {
            var w = Ordered("smithy");
            foreach (var c in w.Characters.Present()) if (_data.Jobs.Any(j => j.Builds && j.Id == c.JobId)) c.JobId = null;
            Assert.AreEqual(" · " + _data.Strings.Get("hud.fac.why.no_builders", Builders()), GameHud.StallWhy(w, _data, "smithy"));
        }

        [Test]
        public void MaterialStillOnTheWayIsTheReason()
        {
            var w = Ordered("smithy");
            w.Characters.Present().OrderBy(c => c.Id.Value).First().JobId = "laborer";
            var site = w.Map.Facilities.Queue[0];
            Assert.AreEqual(" · " + _data.Strings.Get("hud.fac.why.material", "0", site.MaterialNeeded.ToString()), GameHud.StallWhy(w, _data, "smithy"));
            site.MaterialDelivered = site.MaterialNeeded;
            Assert.AreEqual("", GameHud.StallWhy(w, _data, "smithy"), "일손과 자재가 있으면 이유 없음");
        }

        [Test]
        public void LaterOrdersWaitTheirTurn()
        {
            var w = ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            w.Economy.Stockpile.Material = 100; // 두 공사를 함께 주문할 만큼
            w.Enqueue(new OrderUpgradeCommand("smithy"));
            w.Tick();
            w.Enqueue(new OrderUpgradeCommand("infirmary"));
            w.Tick();
            Assert.IsTrue(w.Commands.History.Last().Result.Accepted, "둘째 주문");
            Assert.AreEqual(" · " + _data.Strings.Get("hud.fac.why.queued", "1"), GameHud.StallWhy(w, _data, "infirmary"));
        }
    }
}
