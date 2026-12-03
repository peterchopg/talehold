using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>이웃 일터(거리)와 옮긴 일터 (05 5.4, 16.3, 23.10 단계 5).</summary>
    public class NeighborWorkplaceTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World Classic(RunOptions options = null) => ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life, options: options);

        static PassiveInteractionSystem Passive() => new PassiveInteractionSystem(_data, new InteractionSystem(_data, new RelationSystem(_data)));

        static CommandResult Send(World w, Command cmd)
        {
            w.Enqueue(cmd);
            w.Tick();
            return w.Commands.History.Last().Result;
        }

        [Test]
        public void Neighbors_AreBuiltFacilitiesWithinDistance()
        {
            var w = Classic();
            var p = Passive();
            Assert.IsTrue(p.AreNeighbors(w, "smithy", "storehouse"), "대장간과 창고는 2칸 사이");
            Assert.IsTrue(p.AreNeighbors(w, "farm", "canteen"), "밭과 식당은 4칸 사이");
            Assert.IsFalse(p.AreNeighbors(w, "smithy", "farm"), "멀다");
            Assert.IsFalse(p.AreNeighbors(w, "farm", "gather_site"), "시설이 아닌 장소");
            Assert.IsFalse(p.AreNeighbors(w, "workshop", "smithy"), "아직 짓지 않은 시설");
            Assert.IsFalse(p.AreNeighbors(w, "smithy", "smithy"));
        }

        static int RunNeighborPair(float factor)
        {
            float old = _data.Balance.Passive.NeighborFactor;
            _data.Balance.Passive.NeighborFactor = factor;
            try
            {
                var w = Classic();
                var people = w.Characters.Present().OrderBy(c => c.Id.Value).ToList();
                var cook = people.FirstOrDefault(c => c.JobId == "cook");
                if (cook == null) { cook = people.First(c => c.JobId != "farmer"); Assert.IsTrue(Send(w, new AssignJobCommand(cook.Id, "cook")).Accepted); }
                var farmer = people.First(c => c.Id != cook.Id && c.JobId != "farmer");
                Assert.IsTrue(Send(w, new AssignJobCommand(farmer.Id, "farmer")).Accepted);
                // Exercise a shared shift explicitly so unrelated residents' schedules cannot prevent the pair meeting.
                var passive = Passive();
                foreach (var person in new[] { farmer, cook })
                {
                    person.Move.Clear();
                    person.Position = Tile.From(w.Map.Def.Workplaces[_data.Job(person.JobId).Workplace][0]);
                    person.Activity = Activity.Working;
                }
                for (int hour = 0; hour < 6 * SimClock.MinutesPerDay / SimClock.MinutesPerHour; hour++) passive.Tick(w);
                return w.Log.Permanent.Concat(w.Log.Volatile).Count(e =>
                    (e.SubType == InteractionIds.Chat || e.SubType == InteractionIds.PassiveTeach || e.SubType == InteractionIds.Friction)
                    && e.Actors.Contains(farmer.Id) && e.Actors.Contains(cook.Id)
                    && e.Causes.Any(c => w.Log.Get(c.Entry)?.Type == Talehold.Sim.Log.LogType.Command));
            }
            finally { _data.Balance.Passive.NeighborFactor = old; }
        }

        [Test]
        public void NeighborWorkplaces_HavePassiveInteractions()
        {
            Assert.AreEqual(0, RunNeighborPair(0f), "이웃 배수 0이면 다른 일터 사이엔 수동 상호작용이 없다");
            Assert.Greater(RunNeighborPair(_data.Balance.Passive.NeighborFactor), 0, "밭 농부와 이웃 식당 요리사가 일하며 말을 섞는다");
        }

        [Test]
        public void MovedSmithy_TakesItsWorkplaceAlong()
        {
            var w = Classic(new RunOptions { TestWorkTicks = 1 });
            var smithy = w.Map.Facilities.Find("smithy");
            var anchor = Enumerable.Range(0, w.Map.Grid.Width * w.Map.Grid.Height).Select(w.Map.Grid.At)
                .First(a => FacilityOrders.CheckMove(w, "smithy", a) == null);
            Assert.IsTrue(Send(w, new OrderMoveFacilityCommand("smithy", anchor)).Accepted);
            var people = w.Characters.Present().OrderBy(c => c.Id.Value).ToList();
            if (!people.Any(c => c.JobId == "laborer")) Send(w, new AssignJobCommand(people.First(c => c.JobId != "smith").Id, "laborer"));
            long limit = w.Clock.Tick + 3L * SimClock.MinutesPerDay;
            while (w.Clock.Tick < limit && w.Map.Facilities.Queue.Count > 0) w.Tick();
            Assert.AreEqual(0, w.Map.Facilities.Queue.Count, "옮기기 완공");

            var rect = w.Map.Def.Buildings.First(b => b.Place == "smithy").Rect;
            var spot = Tile.From(w.Map.Def.Workplaces["smithy"][0]);
            Assert.IsTrue(spot.X >= rect[0] - 1 && spot.X <= rect[0] + rect[2] && spot.Y >= rect[1] - 1 && spot.Y <= rect[1] + rect[3], "일터 지점이 새 건물에 붙어 있다");

            var smith = w.Characters.Present().FirstOrDefault(c => c.JobId == "smith")
                ?? people.First(c => c.JobId != "laborer");
            if (smith.JobId != "smith") Assert.IsTrue(Send(w, new AssignJobCommand(smith.Id, "smith")).Accepted);
            bool atWork = false;
            for (int i = 0; i < 2 * SimClock.MinutesPerDay && !atWork; i++)
            {
                w.Tick();
                atWork = smith.Activity == Activity.Working && !smith.Move.Moving
                    && smith.Position.X >= rect[0] - 1 && smith.Position.X <= rect[0] + rect[2]
                    && smith.Position.Y >= rect[1] - 1 && smith.Position.Y <= rect[1] + rect[3];
            }
            Assert.IsTrue(atWork, "대장장이가 옮긴 대장간에서 일한다");
        }
    }
}
