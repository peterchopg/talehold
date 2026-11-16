using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Battle;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>배치 화면 1차 모델 (07 7.9 W6 배치 화면 1차).</summary>
    public class DeploymentBoardTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld() => NewRun.Create(_data, 12345UL, "first_winter", RunPhase.Life, "first_winter");

        static void AssertValid(World w, DeploymentPlan plan) =>
            Assert.IsNull(new DeploymentSystem(_data).Validate(w, plan), "고친 계획은 늘 Sim 검증을 통과한다");

        [Test]
        public void StartCopiesDefaultOrSavedPlanWithoutTouchingSim()
        {
            var w = NewWorld();
            Assert.IsNull(w.Deployment);
            var plan = DeploymentBoard.Start(w, _data);
            Assert.AreEqual(DeploymentBoard.Signature(DeploymentSystem.DefaultPlan(w, _data)), DeploymentBoard.Signature(plan), "저장한 계획이 없으면 기본 계획");
            AssertValid(w, plan);
            Assert.IsNull(w.Deployment, "열기만 해서는 Sim이 바뀌지 않는다");

            var first = DeploymentBoard.Residents(w).First();
            var edited = DeploymentBoard.Evacuate(plan, first.Id);
            w.Enqueue(new SaveDeploymentCommand(edited));
            w.Tick();
            Assert.IsNotNull(w.Deployment);
            var again = DeploymentBoard.Start(w, _data);
            Assert.AreEqual(DeploymentBoard.Signature(edited), DeploymentBoard.Signature(again), "저장한 계획을 다시 연다");
            Assert.AreNotSame(w.Deployment, again, "복사본을 고친다");
        }

        [Test]
        public void MoveTakesLowestFreeSlotThenZoneOnly()
        {
            var w = NewWorld();
            var zone = w.Map.Def.Zones.First();
            var people = DeploymentBoard.Residents(w).ToList();
            var plan = new DeploymentPlan();
            for (int i = 0; i <= zone.Slots.Count; i++) plan = DeploymentBoard.Move(w, plan, people[i].Id, zone.Id);
            for (int i = 0; i < zone.Slots.Count; i++) Assert.AreEqual(i, plan.Of(people[i].Id).Value.Slot, "빈 슬롯 중 가장 작은 번호");
            Assert.AreEqual(-1, plan.Of(people[zone.Slots.Count].Id).Value.Slot, "슬롯이 없으면 구역만");
            AssertValid(w, plan);

            var freed = DeploymentBoard.Evacuate(plan, people[1].Id);
            Assert.IsFalse(freed.Of(people[1].Id).HasValue);
            Assert.IsTrue(plan.Of(people[1].Id).HasValue, "원래 계획은 그대로");
            var refilled = DeploymentBoard.Move(w, freed, people[1].Id, zone.Id);
            Assert.AreEqual(1, refilled.Of(people[1].Id).Value.Slot, "비운 슬롯을 다시 채운다");

            var same = DeploymentBoard.Move(w, refilled, people[0].Id, zone.Id);
            Assert.AreSame(refilled, same, "이미 그 구역이면 그대로");
            Assert.AreSame(refilled, DeploymentBoard.Move(w, refilled, people[0].Id, "no_such_zone"));

            var chips = DeploymentBoard.Zones(w, _data, refilled).First(z => z.Id == zone.Id).Members;
            Assert.IsTrue(chips.Last().ZoneOnly, "구역만 받은 주민은 뒤에, (구역) 표시");
            CollectionAssert.AreEqual(Enumerable.Range(0, zone.Slots.Count).Select(i => refilled.Entries.First(e => e.Zone == zone.Id && e.Slot == i).Resident).ToList(),
                chips.Take(zone.Slots.Count).Select(c => c.Id).ToList(), "슬롯 순");
        }

        [Test]
        public void LeadersAndEngagementsFollowMembers()
        {
            var w = NewWorld();
            var zones = w.Map.Def.Zones;
            var people = DeploymentBoard.Residents(w).ToList();
            var plan = DeploymentBoard.Move(w, new DeploymentPlan(), people[0].Id, zones[0].Id);
            Assert.AreSame(plan, DeploymentBoard.SetLeader(plan, zones[1].Id, people[0].Id), "그 구역에 없으면 분대장이 될 수 없다");
            plan = DeploymentBoard.SetLeader(plan, zones[0].Id, people[0].Id);
            Assert.AreEqual(people[0].Id, plan.Leaders[zones[0].Id]);
            Assert.IsTrue(DeploymentBoard.Zones(w, _data, plan)[0].Members.Single().Leader, "★");
            AssertValid(w, plan);

            var moved = DeploymentBoard.Move(w, plan, people[0].Id, zones[1].Id);
            Assert.IsFalse(moved.Leaders.ContainsKey(zones[0].Id), "다른 구역으로 가면 분대장 지정을 지운다");
            AssertValid(w, moved);
            Assert.IsFalse(DeploymentBoard.Evacuate(plan, people[0].Id).Leaders.Any(), "대피해도 지운다");

            string def = _data.Balance.Battle.Orders.DefaultEngagement;
            Assert.IsTrue(DeploymentBoard.Zones(w, _data, plan).All(z => z.Engagement == def), "고르지 않으면 기본 방침");
            foreach (var order in _data.Balance.Battle.Orders.Engagements)
            {
                var set = DeploymentBoard.SetEngagement(plan, zones[2].Id, order.Id);
                Assert.AreEqual(order.Id, DeploymentBoard.Zones(w, _data, set)[2].Engagement);
                AssertValid(w, set);
                Assert.IsTrue(_data.Strings.Has("deploy.order." + order.Id), order.Id);
            }
        }

        [Test]
        public void EvacueesAreEveryoneNotInPlanAndSignatureTracksEdits()
        {
            var w = NewWorld();
            var plan = DeploymentBoard.Start(w, _data);
            var zones = DeploymentBoard.Zones(w, _data, plan);
            var evac = DeploymentBoard.Evacuees(w, plan);
            Assert.AreEqual(DeploymentBoard.Residents(w).Count(), zones.Sum(z => z.Members.Count) + evac.Count, "모든 주민이 구역 한 곳이나 대피에");
            CollectionAssert.IsOrdered(evac.Select(c => c.Id.Value).ToList());
            Assert.AreEqual(w.Map.Def.Zones.Select(z => z.Id).ToList(), zones.Select(z => z.Id).ToList(), "맵 데이터 순서");
            Assert.IsTrue(zones.All(z => !z.Name.Contains("‹")));

            string sig = DeploymentBoard.Signature(plan);
            Assert.AreEqual(sig, DeploymentBoard.Signature(DeploymentBoard.Copy(plan)));
            var who = zones.First(z => z.Members.Count > 0).Members[0].Id;
            Assert.AreNotEqual(sig, DeploymentBoard.Signature(DeploymentBoard.Evacuate(plan, who)));
            Assert.AreNotEqual(sig, DeploymentBoard.Signature(DeploymentBoard.SetEngagement(plan, zones[0].Id, "hold")));
        }
    }
}
