using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>병영: 병사 침상과 배치 슬롯 (16.5 구현 규칙 단계 8c, 16.14 단계 8).</summary>
    public class BarracksTests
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
        static ActionDef Sleep => _data.Actions.Find(a => a.Id == "L4_Sleep");

        static void BuildBarracks(World w)
        {
            w.Map.Facilities.Find("barracks").Level = 1;
            FacilityChange.Apply(w);
        }

        [Test]
        public void SoldiersSleepInBarracksUntilBedsRunOut()
        {
            var w = NewWorld();
            var people = w.Characters.Present().OrderBy(c => c.Id.Value).ToList();
            int beds = _data.FacilitiesOf("first_winter").First(f => f.Id == "barracks").Level(1).Furniture.Count(f => f.Type == "bedroll");
            Assert.Greater(people.Count, beds + 1, "시험에 주민이 넉넉해야 한다");
            foreach (var c in people) c.JobId = "farmer";
            for (int i = 0; i <= beds; i++) people[i].JobId = "soldier";
            var farmer = people[beds + 1];

            Assert.AreEqual("quarters", LifeActionSystem.PlaceOf(w, Sleep.Exec, people[0], _data), "병영이 없으면 숙소");

            BuildBarracks(w);
            for (int i = 0; i < beds; i++)
            {
                Assert.AreEqual("barracks", LifeActionSystem.PlaceOf(w, Sleep.Exec, people[i], _data), $"병사 {i + 1}은 병영");
                LifeActionSystem.Start(w, people[i], Sleep, _data);
                Assert.AreEqual("barracks", w.Map.Seats.Of(people[i].Id).Place, "병영 침상을 쥔다");
            }
            Assert.AreEqual("quarters", LifeActionSystem.PlaceOf(w, Sleep.Exec, people[beds], _data), "병영 침상이 차면 숙소");
            LifeActionSystem.Start(w, people[beds], Sleep, _data);
            Assert.AreEqual("quarters", w.Map.Seats.Of(people[beds].Id).Place);
            Assert.AreEqual("quarters", LifeActionSystem.PlaceOf(w, Sleep.Exec, farmer, _data), "농부는 침상 시설이 없다");
        }

        [Test]
        public void BarracksAddsReserveSlots()
        {
            var w = NewWorld();
            int before = w.Map.Def.Zones.Find(z => z.Id == "keep_front").Slots.Count;
            var extra = _data.FacilitiesOf("first_winter").First(f => f.Id == "barracks").Level(1).ZoneSlots["keep_front"];

            BuildBarracks(w);
            var slots = w.Map.Def.Zones.Find(z => z.Id == "keep_front").Slots;
            Assert.AreEqual(before + extra.Count, slots.Count, "병영이 성채 앞 슬롯을 늘린다");
            CollectionAssert.AreEqual(extra[0], slots[before], "맵 파일 슬롯 뒤에 붙는다");
            Assert.AreEqual(before, _data.Map("first_winter").Zones.Find(z => z.Id == "keep_front").Slots.Count, "공유 맵 정의는 그대로");
            Assert.AreEqual(before, NewWorld().Map.Def.Zones.Find(z => z.Id == "keep_front").Slots.Count, "다른 런은 그대로");
        }

        [Test]
        public void ValidatorChecksZoneSlotsAndJobBeds()
        {
            var good = _data.FacilitiesOf("first_winter").First(f => f.Id == "barracks");
            var lv = new FacilityLevelDef { Building = good.Levels[0].Building, Cost = good.Levels[0].Cost, Requires = good.Levels[0].Requires };
            lv.ZoneSlots["moon_gate"] = new List<int[]> { new[] { 31, 38 } };
            lv.ZoneSlots["keep_front"] = new List<int[]> { new[] { 99, 99 } };
            var bad = new FacilityDef { Id = good.Id, Zone = good.Zone, Kind = good.Kind, Growth = good.Growth, Plot = good.Plot, Levels = { lv } };
            var jobs = new List<JobDef>(_data.Jobs) { new JobDef { Id = "monk", Name = "수도사", Kind = JobKinds.Employed, Workplace = "keep", Wage = 5, Beds = "monastery" } };
            var data = new GameData { Balance = new BalanceDef(), Furniture = _data.Furniture, Jobs = jobs, Skills = _data.Skills };
            data.Maps.Add(_data.Map("first_winter"));
            data.Facilities["first_winter"] = new List<FacilityDef> { bad };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors);
            StringAssert.Contains("zoneSlots 구역 'moon_gate'", all);
            StringAssert.Contains("zoneSlots 'keep_front' 좌표가", all);
            StringAssert.Contains("침상 시설 'monastery'", all);
        }
    }
}
