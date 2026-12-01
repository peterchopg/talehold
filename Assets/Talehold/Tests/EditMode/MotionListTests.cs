using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using Talehold.View.World3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>동작 목록 v2 (09 9.18 v2): 앞을 보는 일 자리, 새 동작 연결.</summary>
    public class MotionListTests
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
        public void SoloWorkSeatsFaceTheCamera()
        {
            // 혼자 하는 동작(앞 3/4만 그림)을 쓰는 활동의 자리는 화면 앞쪽(S·W)을 본다. 식탁(둘러앉음)은 뺀다.
            foreach (var f in _data.Furniture.Where(f => f.Id != "table"))
                foreach (var s in f.Seats)
                    if (f.Activities.Any(a => a == "Working" || a == "Training" || a == "Resting"))
                        Assert.That(s.Facing, Is.EqualTo("S").Or.EqualTo("W"), $"{f.Id} 자리 facing {s.Facing}");
        }

        [Test]
        public void NewMotionsAreWired()
        {
            Assert.AreEqual("pray", _data.Actions.Find(a => a.Id == "L12_Pray").Motion);
            Assert.AreEqual("saw", _data.Job("carpenter").WorkMotion);
            foreach (var id in new[] { "pray", "saw", "build" })
                Assert.IsNotNull(_data.Motions.Motion(id), id);
            Assert.AreEqual("pray_baked", _data.Motions.Motion("pray").Fallback, "work 시트가 없는 인물은 옛 그림");
            Assert.AreEqual("strike", _data.Motions.Motion("build").Fallback, "그림이 없으면 망치질");
        }

        [Test]
        public void NewWorkMotionsKeepOldSheetsAsFallback()
        {
            foreach (var id in new[] { "stir", "serve", "tend", "pray", "saw" })
            {
                var motion = _data.Motions.Motion(id);
                Assert.AreEqual("work", motion.Sheet, id);
                Assert.AreEqual(id + "_baked", motion.Fallback, id);
                Assert.IsNotNull(_data.Motions.Motion(id + "_baked"), id);
            }
        }

        [Test]
        public void BuildersUseSiteMotionsWhileConstructionIsQueued()
        {
            var w = ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var c = w.Characters.Present().OrderBy(x => x.Id.Value).First();
            c.JobId = "laborer";
            var work = _data.Actions.Find(a => a.Id == "L1_Work");
            w.Enqueue(new OrderBuildCommand("shrine"));
            w.Tick();
            var state = LifeActionSystem.Start(w, c, work, _data);
            var walking = ResidentMotion.State(w, c, _data, true);
            Assert.AreEqual("carry", walking.MoveMotion, "현장 가는 길은 짐 지고 걷기");
            c.Move.Clear();
            state.PerformStartTick = w.Clock.Tick;
            Assert.AreEqual("build", ResidentMotion.State(w, c, _data, false).Action, "현장에서는 공사 동작");

            var other = new Talehold.Sim.Fortress.FacilityConstructionSystem(_data);
            w.Map.Facilities.Queue[0].MaterialDelivered = w.Map.Facilities.Queue[0].MaterialNeeded; // 자재는 다 닿았다고 둔다 (20.4 3단계)
            w.Map.Facilities.Queue[0].WorkMinutes = w.Map.Facilities.Queue[0].RequiredMinutes;
            c.Activity = Activity.Working;
            c.Position = ConstructionSite.SpotFor(w.Map, c.Id).Value;
            other.Tick(w);
            var again = LifeActionSystem.Start(w, c, work, _data);
            again.PerformStartTick = w.Clock.Tick;
            c.Move.Clear();
            Assert.AreEqual("strike", ResidentMotion.State(w, c, _data, false).Action, "공사가 없으면 원래 workMotion");
        }
    }
}
