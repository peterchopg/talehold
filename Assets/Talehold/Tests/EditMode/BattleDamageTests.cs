using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    public class BattleDamageTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static CombatProfile P(string weapon = "sword", string armor = null, int str = 10, int agi = 10, int melee = 0, int ranged = 0, float hp = 30f)
        {
            var p = new CombatProfile { MaxHp = hp, BaseSpeed = 1f, Weapon = _data.Weapons.Weapon(weapon), Armor = armor == null ? null : _data.Weapons.Armor(armor) };
            p.Stats["str"] = str;
            p.Stats["agi"] = agi;
            p.Stats["int"] = 10;
            p.Skills["melee"] = melee;
            p.Skills["ranged"] = ranged;
            return p;
        }

        [Test]
        public void HitChanceFollowsFormula()
        {
            var h = _data.Balance.Battle.Hit;
            Assert.AreEqual(h.Base, CombatMath.HitChance(_data, P(), P(), false, false), 1e-5);
            Assert.AreEqual(h.Base + 3 * h.PerSkill - 2 * h.PerSkill + 4 * h.PerAgi,
                CombatMath.HitChance(_data, P(melee: 3, agi: 14), P(melee: 2, agi: 10), false, false), 1e-5, "근접은 대상 근접전으로 회피");
            Assert.AreEqual(h.Base + 3 * h.PerSkill,
                CombatMath.HitChance(_data, P("bow", ranged: 3), P(melee: 9), false, false), 1e-5, "원거리는 회피 기술 0");
            Assert.AreEqual(h.Base - h.Agitated - h.Cover, CombatMath.HitChance(_data, P(), P(), true, true), 1e-5);
            Assert.AreEqual(h.Max, CombatMath.HitChance(_data, P(melee: 20), P(), false, false), 1e-5);
            Assert.AreEqual(h.Min, CombatMath.HitChance(_data, P(), P(melee: 20), false, false), 1e-5);
        }

        [Test]
        public void DamageFollowsFormulaWithMinimumOne()
        {
            var d = _data.Balance.Battle.Damage;
            Assert.AreEqual(8f, CombatMath.Damage(_data, P(), P()), 1e-4, "검 8, 기본");
            Assert.AreEqual(8f * (1f + 5 * 0.03f) * (1f + 5 * d.PerSkill), CombatMath.Damage(_data, P(str: 15, melee: 5), P()), 1e-4, "근력·기술 계수");
            Assert.AreEqual(8f - 6f, CombatMath.Damage(_data, P(), P(armor: "plate")), 1e-4, "판금 방어 6");
            Assert.AreEqual(d.Min, CombatMath.Damage(_data, P("unarmed"), P(armor: "plate")), 1e-4, "피해 최소 1 (6.14 단계 3)");

            var fine = P();
            fine.WeaponQuality = _data.Weapons.Quality("fine").Factor;
            Assert.AreEqual(8f * 1.2f, CombatMath.Damage(_data, fine, P()), 1e-4, "품질 계수");
            var bow = P("bow", agi: 20);
            Assert.AreEqual(7f * (1f + 10 * 0.02f), CombatMath.Damage(_data, bow, P()), 1e-4, "원거리는 민첩 계수");
        }

        [Test]
        public void ResidentProfileUsesArchetypeGear()
        {
            var world = NewRun.Create(_data, 1UL, "first_winter", RunPhase.Life);
            var hp = _data.Balance.Battle.Hp;
            foreach (var c in world.Characters.All)
            {
                var p = CombatProfile.ForResident(c, _data);
                var gear = _data.Archetypes.Find(a => a.Id == c.ArchetypeId).DefaultGear;
                Assert.AreEqual(gear.TryGetValue("weapon", out var w) ? w : _data.Weapons.DefaultWeapon, p.Weapon.Id);
                Assert.AreEqual(gear.TryGetValue("armor", out var a) ? a : null, p.Armor?.Id);
                Assert.AreEqual(hp.Base + c.Stats[StatId.Str] * hp.PerStr + c.Stats[StatId.Wil] * hp.PerWil, p.MaxHp, 1e-4, "03 3.7 최대 체력");
                Assert.AreEqual(c.Skill("melee")?.Level ?? 0, p.Skill("melee"));
            }
        }

        static (BattleSim battle, BattleUnit a, BattleUnit b) Duel(CombatProfile pa, CombatProfile pb, int gap = 1)
        {
            var world = NewRun.Create(_data, 7UL, "first_winter", RunPhase.Life);
            var battle = new BattleSim(world.Map, _data, world.Rng[RngStream.Combat]);
            var at = world.Map.Spawn;
            var a = battle.AddEnemy(at, pa);
            var b = battle.AddEnemy(new Tile(at.X + gap, at.Y), pb);
            Assume.That(world.Map.Grid.IsWalkable(b.Tile));
            a.Target = b.Key;
            return (battle, a, b);
        }

        [Test]
        public void AttacksRespectIntervalAndApplyDamageInOrder()
        {
            var (battle, a, b) = Duel(P(melee: 20), P(hp: 1000f));
            int steps = Mathf.RoundToInt(10f / battle.Balance.StepSeconds);
            var results = new List<AttackResult>();
            for (int i = 0; i < steps; i++)
            {
                battle.Step();
                results.AddRange(battle.LastAttacks);
            }
            float interval = a.Profile.Weapon.Interval;
            int expected = Mathf.FloorToInt((steps - 1) * battle.Balance.StepSeconds / interval + 1e-4f) + 1;
            Assert.AreEqual(expected, results.Count, "간격마다 한 번");
            Assert.IsTrue(results.All(r => r.Attacker == a.Key && r.Target == b.Key));
            float dealt = results.Where(r => r.Hit).Sum(r => r.Damage);
            Assert.AreEqual(1000f - dealt, b.Hp, 1e-3);
            Assert.Greater(results.Count(r => r.Hit), results.Count / 2, "명중률 0.95");
        }

        [Test]
        public void ZeroHpMeansDownAndStopsActing()
        {
            var (battle, a, b) = Duel(P(melee: 20), P(hp: 5f));
            b.Target = a.Key;
            for (int i = 0; i < 400 && !b.Down; i++) battle.Step();
            Assert.IsTrue(b.Down);
            Assert.AreEqual(0f, b.Hp);
            Assert.IsNull(b.Target);
            var at = b.Position;
            battle.MoveTo(b.Key, battle.Map.Spawn);
            for (int i = 0; i < 100; i++)
            {
                battle.Step();
                Assert.IsFalse(battle.LastAttacks.Any(r => r.Attacker == b.Key || r.Target == b.Key), "쓰러진 유닛은 공격하지도 맞지도 않는다");
            }
            Assert.AreEqual(at, b.Position, "쓰러진 유닛은 움직이지 않는다");
        }

        [Test]
        public void OutOfRangeDoesNotAttack()
        {
            var (battle, a, _) = Duel(P("sword"), P(), gap: 2);
            Assert.Greater(2f, a.Profile.Weapon.Range - 0.5f);
            for (int i = 0; i < 40; i++) battle.Step();
            Assert.IsFalse(battle.LastAttacks.Any());
        }

        [Test]
        public void CoverOnWallSlots()
        {
            var world = NewRun.Create(_data, 1UL, "first_winter", RunPhase.Life);
            var battle = new BattleSim(world.Map, _data, world.Rng[RngStream.Combat]);
            var wall = world.Map.Def.Zones.First(z => z.Kind == ZoneKinds.Wall);
            Assert.IsTrue(battle.InCover(Tile.From(wall.Slots[0])));
            Assert.IsFalse(battle.InCover(world.Map.Spawn));
        }

        [Test]
        public void ValidatorChecksGearReferences()
        {
            var bad = new ArchetypeDef { Id = "bad", DefaultGear = new Dictionary<string, string> { ["weapon"] = "laser" } };
            var data = new GameData
            {
                Balance = _data.Balance, Skills = _data.Skills, Weapons = _data.Weapons,
                Archetypes = new List<ArchetypeDef> { bad },
            };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            StringAssert.Contains("laser", string.Join("\n", errors));
        }
    }
}
