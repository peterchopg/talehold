using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.AI;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    public class LootTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>창고 식량 100·자재 40, 시장 식량 두 묶음(30 오래된 것, 20)인 런의 전투.</summary>
        static (World world, BattleSim battle) Stocked()
        {
            var world = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var eco = world.Economy;
            eco.Stockpile.Food = 100;
            eco.Stockpile.Material = 40;
            foreach (var lot in eco.Market.Lots.ToList()) eco.Market.Remove(lot.Item, lot.Quantity);
            var ids = world.Characters.All.OrderBy(c => c.Id.Value).Select(c => c.Id).ToList();
            eco.Market.Deposit(world, ids[1], ItemIds.Food, 30);
            world.Tick();
            eco.Market.Deposit(world, ids[0], ItemIds.Food, 20);
            return (world, new BattleSim(world, _data));
        }

        static LootFacilityDef Market => _data.Balance.Battle.Loot.Facilities.First(f => f.Id == "market");
        static Tile MarketTile(World w) => Tile.From(w.Map.Def.Workplaces["market"][0]);

        /// <summary>시장 옆에 서 있는, 성 안에 들어온 약탈병.</summary>
        static BattleUnit RaiderInside(World world, BattleSim battle)
        {
            var raider = battle.SpawnEnemy(_data.Enemy("raider"), "north");
            raider.StopMoving();
            var at = MarketTile(world);
            raider.Position = new Vec2(at.X + 3, at.Y);
            raider.Enemy.State = EnemyState.Inside;
            return raider;
        }

        [Test]
        public void RaiderLootsMarketForTenPercentAfterTenSeconds()
        {
            var (world, battle) = Stocked();
            var raider = RaiderInside(world, battle);
            long arrive = -1, raided = -1;
            for (int i = 0; i < 2000 && raided < 0; i++)
            {
                battle.Step();
                if (arrive < 0 && raider.Enemy.State == EnemyState.Loot) arrive = battle.StepCount;
                if (battle.Loot.Raids.ContainsKey("market")) raided = battle.StepCount;
            }
            Assert.AreEqual("market", raider.Enemy.LootFacility, "성채보다 약탈이 먼저");
            Assert.AreEqual(battle.StepsFor(10f), raided - arrive, "10초 동안 약탈");
            var eco = world.Economy;
            Assert.AreEqual(90, eco.Stockpile.Food);
            Assert.AreEqual(36, eco.Stockpile.Material);
            Assert.AreEqual(45, eco.Market.Stock(ItemIds.Food), "시장 식량 50의 10%");
            Assert.AreEqual(10, battle.LootLost["stockpile:food"]);
        }

        [Test]
        public void MarketLotsShrinkOldestFirst()
        {
            var (world, battle) = Stocked();
            battle.Loot.Raid(Market);
            var lots = world.Economy.Market.Lots.Where(l => l.Item == ItemIds.Food).ToList();
            Assert.AreEqual(25, lots[0].Quantity, "오래된 묶음(30)부터 5개");
            Assert.AreEqual(20, lots[1].Quantity);
        }

        [Test]
        public void WaveLossNeverExceedsHalfOfStartingStock()
        {
            var (world, battle) = Stocked();
            for (int i = 0; i < 30; i++) battle.Loot.Raid(Market);
            var eco = world.Economy;
            Assert.AreEqual(50, battle.LootLost["stockpile:food"], "재고별 50% 상한 (6.14 단계 8)");
            Assert.AreEqual(50, eco.Stockpile.Food);
            Assert.AreEqual(20, battle.LootLost["stockpile:material"]);
            Assert.AreEqual(25, battle.LootLost["market:food"]);
            Assert.AreEqual(0, battle.Loot.Remaining("stockpile:food"));
        }

        [Test]
        public void ThirdRaidDamagesFacilityAndClosesIt()
        {
            var (world, battle) = Stocked();
            for (int i = 0; i < _data.Balance.Battle.Loot.DamageAfter - 1; i++) battle.Loot.Raid(Market);
            Assert.IsFalse(world.DamagedFacilities.Contains("market"));
            battle.Loot.Raid(Market);
            Assert.IsTrue(world.DamagedFacilities.Contains("market"), "같은 시설 3번 → 파손");
            Assert.IsFalse(battle.Loot.Lootable(Market), "파손된 시설은 더 약탈하지 않는다");

            var c = world.Characters.All.First();
            var gates = new LifeGateContext(world, c, _data);
            Assert.IsFalse(gates.Call("facilityOpen", new[] { DslValue.Of("market") }, null, new List<SourceRef>()).Bool, "수리 전까지 쓸 수 없다");
            Assert.IsTrue(gates.Call("facilityOpen", new[] { DslValue.Of("canteen") }, null, new List<SourceRef>()).Bool);
            StringAssert.Contains("damaged market", StateHasher.Dump(world));
        }

        [Test]
        public void LooterFightsResidentWhoComesNear()
        {
            var (world, battle) = Stocked();
            var raider = RaiderInside(world, battle);
            for (int i = 0; i < 2000 && raider.Enemy.State != EnemyState.Loot; i++) battle.Step();
            Assert.AreEqual(EnemyState.Loot, raider.Enemy.State);
            var c = world.Characters.All.First();
            c.Position = raider.Tile;
            var guard = battle.AddResident(c);
            battle.Step();
            Assert.AreEqual(guard.Key, raider.Target, "약탈 중에도 4타일 안 주민과 싸운다");
            Assert.AreNotEqual(EnemyState.Loot, raider.Enemy.State);
        }

        [Test]
        public void NothingToLootMeansKeep()
        {
            var (world, battle) = Stocked();
            foreach (var f in _data.Balance.Battle.Loot.Facilities) world.DamagedFacilities.Add(f.Id);
            var raider = RaiderInside(world, battle);
            battle.Step();
            Assert.IsNull(raider.Enemy.LootFacility);
            Assert.AreEqual(Tile.From(world.Map.Def.Workplaces["keep"][0]), raider.Destination, "약탈할 곳이 없으면 성채로");
        }

        [Test]
        public void ValidatorChecksLootKeys()
        {
            var bad = new BalanceDef { Battle = new BattleBalance() };
            bad.Battle.Loot.Facilities.Add(new LootFacilityDef { Id = "market", Stocks = { "barn:food", "stockpile:meal" } });
            var data = new GameData { Balance = bad, Maps = _data.Maps, Skills = _data.Skills, Weapons = _data.Weapons };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors);
            StringAssert.Contains("barn:food", all);
            StringAssert.Contains("stockpile:meal", all);
        }
    }
}
