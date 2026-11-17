using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>무기고: 출전 지급 (16.5 구현 규칙 단계 8d, 16.14 단계 8).</summary>
    public class ArmoryTests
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
        static bool Issued(World w) => w.Log.Permanent.Concat(w.Log.Volatile).Any(e => e.SubType == "GearIssued");

        [Test]
        public void ArmoryArmsTheUnarmedAtBattleStart()
        {
            var w = NewWorld();
            var plan = DeploymentSystem.DefaultPlan(w, _data);
            var baseline = DeploymentSystem.StartBattle(w, _data, plan).Units
                .Where(u => u.Key.Side == BattleSide.Resident).OrderBy(u => u.Character.Id.Value).ToList();
            Assert.IsFalse(Issued(w), "무기고가 없으면 지급하지 않는다");
            string bare = _data.Weapons.DefaultWeapon;
            var unarmed = baseline.Where(u => u.Profile.Weapon.Id == bare).Select(u => u.Character.Id).ToList();
            var noArmor = baseline.Where(u => u.Profile.Armor == null).Select(u => u.Character.Id).ToList();
            Assert.Greater(unarmed.Count, 0, "시드 41에 맨손 주민이 있어야 시험이 된다");

            w.Map.Facilities.Find("armory").Level = 1;
            FacilityChange.Apply(w);
            var issue = w.Map.Facilities.Find("armory").Def.Level(1).Issue;
            var units = DeploymentSystem.StartBattle(w, _data, plan).Units
                .Where(u => u.Key.Side == BattleSide.Resident).ToDictionary(u => u.Character.Id);

            var gotWeapon = unarmed.Take(issue.Count).ToList();
            foreach (var id in unarmed)
                Assert.AreEqual(gotWeapon.Contains(id) ? issue.Weapon : bare, units[id].Profile.Weapon.Id, $"{id}: 맨손은 ID 순으로 {issue.Count}명까지 무기를 받는다");
            var gotArmor = noArmor.Take(issue.Count).ToList();
            foreach (var id in noArmor)
                Assert.AreEqual(gotArmor.Contains(id) ? issue.Armor : null, units[id].Profile.Armor?.Id, $"{id}: 방어구");
            foreach (var u in baseline.Where(u => u.Profile.Weapon.Id != bare))
                Assert.AreEqual(u.Profile.Weapon.Id, units[u.Character.Id].Profile.Weapon.Id, "제 무기가 있는 주민은 그대로");

            var fact = w.Log.Permanent.Concat(w.Log.Volatile).Last(e => e.SubType == "GearIssued");
            CollectionAssert.AreEquivalent(gotWeapon.Union(gotArmor), fact.Actors, "사실의 행위자 = 받은 주민");
        }

        [Test]
        public void ValidatorChecksIssue()
        {
            var good = _data.FacilitiesOf("first_winter").First(f => f.Id == "armory");
            var lv = new FacilityLevelDef { Building = good.Levels[0].Building, Cost = good.Levels[0].Cost, Issue = new FacilityIssueDef { Weapon = "laser", Armor = "leather", Count = 0 } };
            var bad = new FacilityDef { Id = good.Id, Zone = good.Zone, Kind = good.Kind, Growth = good.Growth, Plot = good.Plot, Levels = { lv } };
            var data = new GameData { Balance = new BalanceDef(), Furniture = _data.Furniture, Jobs = _data.Jobs, Skills = _data.Skills, Weapons = _data.Weapons };
            data.Maps.Add(_data.Map("first_winter"));
            data.Facilities["first_winter"] = new List<FacilityDef> { bad };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors);
            StringAssert.Contains("issue.weapon 'laser'", all);
            StringAssert.Contains("양수 count", all);
        }
    }
}
