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
    public class ResidentBattleAITests
    {
        static GameData _data;
        static World _world;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
            _world = NewRun.Create(_data, 5UL, "first_winter", RunPhase.Life);
        }

        static Character C(int index) => _world.Characters.All.OrderBy(x => x.Id.Value).ElementAt(index);
        static ZoneDef North => _world.Map.Def.Zones.First(z => z.Id == "north_wall");

        static BattleUnit Put(BattleSim battle, int index, Tile at, params string[] traits)
        {
            var c = C(index);
            c.Position = at;
            if (traits.Length > 0) { c.Traits.Clear(); c.Traits.AddRange(traits); }
            return battle.AddResident(c);
        }

        // ---------- 공포 (06 6.7) ----------

        [Test]
        public void FearGrowsWithNearbyEnemiesTimesTraitMultiplier()
        {
            foreach (var trait in new[] { "coward", "brave" })
            {
                var battle = new BattleSim(_world.Map, _data, new Rng(1)[RngStream.Combat]);
                var slot = Tile.From(North.Slots[1]);
                var u = Put(battle, 0, slot, trait);
                for (int i = 0; i < 5; i++) battle.AddEnemy(new Tile(slot.X - 2 + i, slot.Y + 2), BattleSimTests.Enemy(0.01f));
                float momentum = battle.Momentum();
                battle.Step();
                var f = _data.Balance.Battle.Fear;
                float mult = _data.Traits.Find(t => t.Id == trait).FearGainMultiplier;
                float gain = 5 * f.PerEnemy * mult;
                float decay = f.DecayBase + u.Profile.Stat("wil") * f.DecayPerWil + momentum * f.Momentum;
                Assert.AreEqual(Mathf.Max(0f, (gain - decay) * battle.Balance.StepSeconds), u.Fear, 1e-4, trait);
            }
        }

        [Test]
        public void AllyDownAndHitsAddInstantFear()
        {
            var battle = new BattleSim(_world.Map, _data, new Rng(1)[RngStream.Combat]);
            var slot = Tile.From(North.Slots[1]);
            var u = Put(battle, 0, slot);
            var ally = Put(battle, 1, new Tile(slot.X + 3, slot.Y + 2));
            var foe = battle.AddEnemy(new Tile(ally.Tile.X + 1, ally.Tile.Y), BattleSimTests.Enemy(0.01f, "axe"));
            foe.Profile.Skills["melee"] = 20;
            ally.Hp = 1f;
            foe.Target = ally.Key;
            for (int i = 0; i < 40 && !ally.Down; i++) battle.Step();
            Assert.IsTrue(ally.Down);
            Assert.GreaterOrEqual(u.MaxFear, _data.Balance.Battle.Fear.AllyDown - 0.5f, "8타일 안 아군이 쓰러지면 +10");

            float before = u.Fear;
            foe.Target = u.Key;
            foe.Position = new Vec2(slot.X + 1, slot.Y);
            for (int i = 0; i < 40 && !battle.LastAttacks.Any(r => r.Hit && r.Target == u.Key); i++) battle.Step();
            Assert.Greater(u.Fear, before, "피격 +2");
        }

        [Test]
        public void FearStageSetsAgitatedAndInterrupts()
        {
            var battle = new BattleSim(_world.Map, _data, new Rng(1)[RngStream.Combat]);
            var u = Put(battle, 0, Tile.From(North.Slots[1]));
            u.Fear = 45f;
            battle.Step();
            Assert.AreEqual(1, u.FearStage);
            Assert.IsTrue(u.Agitated, "40 이상은 동요 (명중 −0.10)");
            Assert.AreEqual(3, BattleFear.StageOf(_data.Balance.Battle.Fear, 95f));
        }

        // ---------- 주민 전투 행동 (04 4.7) ----------

        [Test]
        public void UnassignedResidentsDoNotDecide()
        {
            var battle = new BattleSim(_world.Map, _data, new Rng(1)[RngStream.Combat]);
            var u = Put(battle, 0, Tile.From(North.Slots[1]));
            for (int i = 0; i < 20; i++) battle.Step();
            Assert.IsNull(u.ActionId, "배치되지 않은 주민은 대피(6.5): 스스로 고르지 않는다");
        }

        [Test]
        public void CalmGuardHoldsSlotAndShootsEnemyInRange()
        {
            var battle = new BattleSim(_world.Map, _data, new Rng(2)[RngStream.Combat]);
            var spawn = _world.Map.Spawn;
            var u = Put(battle, 0, spawn);
            battle.Assign(u.Key, "north_wall", 1);
            for (int i = 0; i < 2000 && Vec2.Distance(u.Position, Vec2.Of(u.Slot.Value)) > 0.01f; i++) battle.Step();
            Assert.AreEqual("B1_Hold", u.ActionId);
            Assert.AreEqual(Vec2.Of(u.Slot.Value), u.Position, "배치 슬롯으로 간다");

            var foe = battle.AddEnemy(new Tile(u.Slot.Value.X + 1, u.Slot.Value.Y), BattleSimTests.Enemy(0.01f));
            battle.Step();
            battle.Step();
            Assert.IsTrue(u.ActionId == "B1_Hold" || u.ActionId == "B2_Engage");
            Assert.AreEqual(foe.Key, u.Target, "사거리 안 적을 친다");
        }

        [Test]
        public void HitInterruptsDecisionNextStep()
        {
            var battle = new BattleSim(_world.Map, _data, new Rng(3)[RngStream.Combat]);
            var slot = Tile.From(North.Slots[1]);
            var u = Put(battle, 0, slot);
            battle.Assign(u.Key, "north_wall", 1);
            battle.Step();
            var before = u.Character.Traces.Latest;
            var foe = battle.AddEnemy(new Tile(slot.X + 1, slot.Y), BattleSimTests.Enemy(0.01f));
            foe.Profile.Skills["melee"] = 20;
            foe.Target = u.Key;
            for (int i = 0; i < 3; i++) battle.Step();
            Assert.AreNotSame(before, u.Character.Traces.Latest, "0.5초(10스텝)를 기다리지 않고 다시 고른다");
        }

        /// <summary>충성 10인 겁쟁이(공포 88)가 위험한 아군 옆에서 무엇을 고르는지. crisis면 아군이 쓰러져 있다.
        /// 구역 방어 명령 압력이 있으므로 충성이 낮아야 위기 없을 때 도주가 이긴다.</summary>
        static string CowardChoice(int seed, bool crisis)
        {
            var battle = new BattleSim(_world.Map, _data, new Rng((ulong)seed)[RngStream.Combat]);
            var slot = Tile.From(North.Slots[1]);
            var coward = Put(battle, 0, slot, "coward");
            battle.Assign(coward.Key, "north_wall", 1);
            var ally = Put(battle, 1, new Tile(slot.X + 3, slot.Y + 3));
            battle.Assign(ally.Key, "north_wall", 2);
            if (crisis) { ally.Hp = 0f; ally.Down = true; }
            battle.AddEnemy(new Tile(slot.X + 12, slot.Y + 14), BattleSimTests.Enemy(0.01f));
            coward.Character.LoyaltyTrack.SetInitial(10f);
            coward.Character.StressTrack.SetInitial(0f);
            coward.Fear = 88f;
            battle.Step();
            return coward.ActionId;
        }

        [Test]
        public void CowardRescuesInCrisisButFleesWithout()
        {
            const int trials = 200;
            int rescue = 0, fleeInCrisis = 0, fleeWithout = 0, rescueWithout = 0;
            for (int i = 0; i < trials; i++)
            {
                var brave = CowardChoice(i, true);
                if (brave == "B4_Rescue") rescue++;
                if (brave == "B7_Flee") fleeInCrisis++;
                var calm = CowardChoice(i, false);
                if (calm == "B7_Flee") fleeWithout++;
                if (calm == "B4_Rescue") rescueWithout++;
            }
            Debug.Log($"[겁쟁이] 위기에서 구원 {rescue}·도주 {fleeInCrisis}, 위기 없을 때 도주 {fleeWithout}·구원 {rescueWithout} (/{trials})");
            Assert.AreEqual(0, rescueWithout, "위험한 아군이 없으면 구원은 후보가 아니다");
            Assert.Greater(rescue, trials * 0.6, "공포 88인 겁쟁이도 쓰러진 아군 앞에서는 대부분 구원한다");
            Assert.Greater(fleeWithout, trials * 0.5, "위기가 없으면 공포 88·충성 10인 겁쟁이는 대부분 도주한다");
            Assert.Less(fleeInCrisis, trials * 0.2, "친구가 쓰러져 있으면 도주가 줄어든다");
            // 04 4.15 단계 5: "겁쟁이 + 위기" 구원 비율과 "겁쟁이 + 위기 없음" 도주 비율이 둘 다 다수라서, 같은 겁쟁이가 상황에 따라 다르게 움직인다.
        }

        [Test]
        public void DecisionsGoIntoTraceBuffer()
        {
            var battle = new BattleSim(_world.Map, _data, new Rng(4)[RngStream.Combat]);
            var u = Put(battle, 0, Tile.From(North.Slots[1]));
            battle.Assign(u.Key, "north_wall", 1);
            battle.Step();
            var t = u.Character.Traces.Latest;
            Assert.AreEqual(u.ActionId, t.Chosen.ActionId);
            Assert.IsTrue(_data.Actions.Find(a => a.Id == t.Chosen.ActionId).Category == ActionCategories.Battle);
        }

        static List<ulong> Battle(ulong seed)
        {
            var world = NewRun.Create(_data, 9UL, "first_winter", RunPhase.Life);
            var battle = new BattleSim(world, _data);
            var residents = world.Characters.All.OrderBy(c => c.Id.Value).Take(4).ToList();
            for (int i = 0; i < residents.Count; i++)
            {
                residents[i].Position = Tile.From(world.Map.Def.Zones.First(z => z.Id == "north_wall").Slots[i]);
                var u = battle.AddResident(residents[i]);
                battle.Assign(u.Key, "north_wall", i);
            }
            for (int i = 0; i < 4; i++) battle.SpawnEnemy(_data.Enemy("raider"), "north");
            var hashes = new List<ulong>();
            for (int i = 0; i < 2400; i++) { battle.Step(); hashes.Add(battle.Hash()); }
            return hashes;
        }

        [Test]
        public void SameInputSameBattleWithResidentDecisions()
        {
            CollectionAssert.AreEqual(Battle(1), Battle(1));
        }
    }
}
