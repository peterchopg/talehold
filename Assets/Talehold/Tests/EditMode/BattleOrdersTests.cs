using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class BattleOrdersTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>북벽에 주민 n명을 배치한 런 전투.</summary>
        static (World world, BattleSim battle, List<BattleUnit> units) Deployed(int n, ulong seed = 11UL)
        {
            var world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            var battle = new BattleSim(world, _data);
            var north = world.Map.Def.Zones.First(z => z.Id == "north_wall");
            var units = new List<BattleUnit>();
            foreach (var c in world.Characters.All.OrderBy(x => x.Id.Value).Take(n))
            {
                c.Position = Tile.From(north.Slots[units.Count]);
                c.StressTrack.SetInitial(0f);
                var u = battle.AddResident(c);
                battle.Assign(u.Key, "north_wall", units.Count);
                units.Add(u);
            }
            return (world, battle, units);
        }

        [Test]
        public void EmergencyOrdersSpendCommandPointsAndStopAtZero()
        {
            var (_, battle, units) = Deployed(2);
            int points = _data.Balance.Battle.Orders.CommandPoints;
            Assert.AreEqual(points, battle.CommandPoints);
            for (int i = 0; i <= points; i++) battle.Enqueue(new EmergencyOrderCommand(units[0].Character.Id, "stand"));
            battle.Step();
            var results = battle.LastCommandResults;
            Assert.AreEqual(points + 1, results.Count);
            Assert.IsTrue(results.Take(points).All(r => r.Accepted));
            Assert.AreEqual("err.no_command_points", results[points].ErrorKey, "지휘력 0이면 긴급 명령 불가 (6.14 단계 6)");
            Assert.AreEqual(0, battle.CommandPoints);
        }

        [Test]
        public void InvalidCommandsAreRejectedWithReasons()
        {
            var (_, battle, units) = Deployed(2);
            battle.Enqueue(new EmergencyOrderCommand(units[0].Character.Id, "dance"));
            battle.Enqueue(new EmergencyOrderCommand(units[0].Character.Id, "rescue"));
            battle.Enqueue(new SetEngagementCommand("west_wall", "hold"));
            battle.Enqueue(new SetEngagementCommand("north_wall", "berserk"));
            battle.Enqueue(new TargetEnemyCommand("north_wall", UnitKey.Enemy(99)));
            units[1].Hp = 0f;
            units[1].Down = true;
            battle.Enqueue(new EmergencyOrderCommand(units[1].Character.Id, "stand"));
            battle.Step();
            CollectionAssert.AreEqual(
                new[] { "err.unknown_order", "err.no_target", "err.no_squad", "err.unknown_order", "err.no_target", "err.no_character" },
                battle.LastCommandResults.Select(r => r.ErrorKey).ToArray());
            Assert.AreEqual(_data.Balance.Battle.Orders.CommandPoints, battle.CommandPoints, "거절된 명령은 지휘력을 쓰지 않는다");
            foreach (var r in battle.LastCommandResults) Assert.IsTrue(_data.Strings.Has(r.ErrorKey), r.ErrorKey);
        }

        [Test]
        public void AcceptedCommandBecomesPlayerDecisionFact()
        {
            var (world, battle, units) = Deployed(2);
            battle.Enqueue(new EmergencyOrderCommand(units[0].Character.Id, "retreat"));
            battle.Step();
            var fact = world.Log.Get(units[0].LastOrderFact);
            Assert.IsNotNull(fact);
            Assert.AreEqual(LogType.Command, fact.Type);
            Assert.AreEqual("EmergencyOrder", fact.SubType);
            Assert.IsTrue((fact.Flags & Talehold.Sim.Log.LogFlags.PlayerDecision) != 0);
            Assert.IsTrue(_data.Strings.Has(fact.TextKey));
            StringAssert.Contains(units[0].Character.Name, _data.Strings.Get(fact.TextKey, fact.TextArgs));
        }

        [Test]
        public void PressureFollowsObedienceFormula()
        {
            var (_, battle, units) = Deployed(1);
            var u = units[0];
            var c = u.Character;
            var o = _data.Balance.Battle.Orders;
            c.Traits.Clear();
            c.Traits.Add("loyal");
            c.LoyaltyTrack.SetInitial(80f);
            c.Values[FixedIds.Values.ToList().IndexOf("order")] = 2;
            u.Fear = 60f;
            float expected = o.GeneralStrength * (o.ObedienceBase + o.ObedienceLoyalty * 0.8f) * 1.3f * (1f + o.OrderValuePer * 2) * (1f - o.StateFactorPer * 0.6f);
            Assert.AreEqual(expected, BattleOrderRules.Pressure(battle, u, false), 1e-3);
            u.Fear = 100f;
            c.LoyaltyTrack.SetInitial(0f);
            Assert.AreEqual(o.EmergencyStrength * o.ObedienceBase * 1.3f * (1f + o.OrderValuePer * 2) * o.StateFactorMin,
                BattleOrderRules.Pressure(battle, u, true), 1e-3, "StateFactor 최저 0.5");
        }

        static CombatProfile Enemy() => new CombatProfile { MaxHp = 30f, BaseSpeed = 0.01f, Weapon = _data.Weapons.Weapon("sword") };

        [Test]
        public void LeaderOnSameZoneAddsCommandSkill()
        {
            var (_, battle, units) = Deployed(2);
            units[0].Profile.Skills["command"] = 6;
            units[1].Profile.Skills["command"] = 0;
            Assert.AreEqual(units[0], battle.Leader("north_wall"), "지휘 기술 최고가 분대장");
            var o = _data.Balance.Battle.Orders;
            float with = BattleOrderRules.Pressure(battle, units[1], false);
            units[0].Profile.Skills["command"] = 0;
            float without = BattleOrderRules.Pressure(battle, units[1], false);
            Assert.AreEqual((o.GeneralStrength + 6 * o.LeaderPerCommand) / o.GeneralStrength, with / without, 1e-4, "분대장 지휘 × 1");
            float selfWithout = BattleOrderRules.Pressure(battle, units[0], false);
            units[0].Profile.Skills["command"] = 6;
            Assert.AreEqual(selfWithout, BattleOrderRules.Pressure(battle, units[0], false), 1e-4, "분대장 본인에게는 보너스가 없다");
        }

        [Test]
        public void EmergencyRetreatMakesResidentRetreatThenExpires()
        {
            var (_, battle, units) = Deployed(1);
            var u = units[0];
            u.Character.LoyaltyTrack.SetInitial(90f);
            battle.Step();
            Assert.AreNotEqual("B6_Retreat", u.ActionId, "평소에는 자리를 지킨다");
            battle.Enqueue(new EmergencyOrderCommand(u.Character.Id, "retreat"));
            battle.Step();
            Assert.AreEqual("B6_Retreat", u.ActionId, "긴급 후퇴 압력 60");
            var factors = u.Character.Traces.Latest.Chosen.Factors;
            Assert.IsTrue(factors.Any(f => f.Kind == FactorKind.Order && f.LabelKey == "ai.order" && f.Delta > 0f));

            long steps = battle.StepsFor(_data.Balance.Battle.Orders.EmergencySeconds);
            for (int i = 0; i < steps + 2; i++) battle.Step();
            Assert.IsNull(u.Emergency, "10초 뒤 구역 방어로 돌아간다");
        }

        [Test]
        public void EngagementPolicyAddsScoreBonus()
        {
            var (_, battle, units) = Deployed(1);
            var u = units[0];
            battle.Enqueue(new SetEngagementCommand("north_wall", "hold"));
            battle.Step();
            Assert.AreEqual("hold", battle.Squad("north_wall").Engagement);
            var hold = _data.Actions.Find(a => a.Id == "B1_Hold");
            var retreat = _data.Actions.Find(a => a.Id == "B6_Retreat");
            Assert.AreEqual(10f, BattleOrderRules.EngagementBonus(battle, u, hold));
            Assert.AreEqual(-10f, BattleOrderRules.EngagementBonus(battle, u, retreat));
            var flexible = BattleOrderRules.Current(battle, u);
            Assert.IsFalse(BattleOrderRules.Complies(battle, u, flexible.set, false, retreat, null), "사수 방침에서 후퇴는 준수가 아니다");
        }

        [Test]
        public void FrightenedCowardFleeingIsRecordedAsRefusal()
        {
            int refusals = 0;
            for (int seed = 0; seed < 40; seed++)
            {
                var (_, battle, units) = Deployed(1, (ulong)(100 + seed));
                var u = units[0];
                u.Character.Traits.Clear();
                u.Character.Traits.Add("coward");
                u.Character.LoyaltyTrack.SetInitial(20f);
                u.Fear = 85f;
                battle.Step();
                if (u.ActionId != "B7_Flee") continue;
                refusals++;
                var t = u.Character.Traces.Latest;
                Assert.IsTrue((t.Flags & DecisionFlags.Refusal) != 0);
                Assert.IsNotNull(t.BestCompliant);
                Assert.AreEqual(u.Key, battle.Refusals.Single().unit);
            }
            Assert.Greater(refusals, 0, "공포 85 겁쟁이는 구역 방어 명령을 어기고 도주하기도 한다");
        }

        [Test]
        public void MoveSquadSendsMembersToNewSlots()
        {
            var (_, battle, units) = Deployed(2);
            battle.Enqueue(new MoveSquadCommand("north_wall", "west_wall"));
            battle.Step();
            Assert.IsNull(battle.Squad("north_wall"));
            Assert.IsNotNull(battle.Squad("west_wall"));
            var west = battle.Map.Def.Zones.First(z => z.Id == "west_wall");
            Assert.IsTrue(units.All(u => u.Zone == "west_wall" && u.MoveOrder));
            Assert.AreEqual(Tile.From(west.Slots[0]), units[0].Slot);
            Assert.AreEqual(Tile.From(west.Slots[1]), units[1].Slot);
            Assert.AreEqual("B10_MoveZone", units[0].ActionId);
            for (int i = 0; i < 4000 && units.Any(u => u.MoveOrder); i++) battle.Step();
            Assert.IsFalse(units.Any(u => u.MoveOrder), "새 슬롯에 닿으면 구역 이동이 끝난다");
            Assert.LessOrEqual(Vec2.Distance(units[0].Position, Vec2.Of(units[0].Slot.Value)), 0.5f);
        }

        [Test]
        public void TargetEnemyRaisesEngageScoreForThatEnemy()
        {
            var (_, battle, units) = Deployed(1);
            var u = units[0];
            var slot = u.Slot.Value;
            var near = battle.AddEnemy(new Tile(slot.X + 1, slot.Y), Enemy());
            var far = battle.AddEnemy(new Tile(slot.X + 3, slot.Y + 1), Enemy());
            Assert.AreEqual(near.Key, BattleSenses.EngageTarget(battle, u).enemy.Key);
            battle.Enqueue(new TargetEnemyCommand("north_wall", far.Key));
            battle.Step();
            Assert.AreEqual(far.Key, BattleSenses.EngageTarget(battle, u).enemy.Key, "지정한 적 +0.3");
        }

        [Test]
        public void ValidatorChecksOrderSets()
        {
            var keys = Validator.RequiredStringKeys(_data).ToList();
            CollectionAssert.Contains(keys, "ai.order");
            foreach (var k in new[] { "SetEngagement", "TargetEnemy", "MoveSquad", "EmergencyOrder" })
                Assert.IsTrue(_data.Strings.Has("log.command." + k), k);
        }
    }
}
