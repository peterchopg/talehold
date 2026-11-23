using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>시작 창고·시장 재고 (02 2.5, 13 시작 재고).</summary>
    public class StartStockTests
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
        public void NewRunHasStockpileAndFarmersMarketFood()
        {
            var def = _data.Economy;
            Assert.AreEqual(40, def.StartStockpile.Food);
            Assert.AreEqual(30, def.StartStockpile.Material);
            Assert.AreEqual(24, def.StartMarketFood);

            for (ulong seed = 1; seed <= 5; seed++)
            {
                var w = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
                var eco = w.Economy;
                var producers = w.Characters.All.Where(c => c.Status == CharacterStatus.Active && _data.Job(c.JobId ?? JobKinds.None)?.Output?.Item == ItemIds.Food)
                    .OrderBy(c => c.Id.Value).ToList();
                if (producers.Count == 0)
                {
                    Assert.AreEqual(def.StartStockpile.Food, eco.Stockpile.Food, "식량을 만드는 주민이 없으면 요새가 위탁 (13 시작 재고, 2026-11-23)");
                    Assert.AreEqual(def.StartMarketFood, eco.Market.Stock(ItemIds.Food));
                    Assert.IsTrue(eco.Market.Lots.All(l => l.Owner.Equals(Talehold.Sim.Economy.Market.Fortress)));
                    continue;
                }
                Assert.AreEqual(def.StartStockpile.Food, eco.Stockpile.Food, $"시드 {seed}");
                Assert.AreEqual(def.StartStockpile.Material, eco.Stockpile.Material);
                Assert.AreEqual(def.StartMarketFood, eco.Market.Stock(ItemIds.Food), "시장 위탁 식량 24");
                var lots = eco.Market.Lots.Where(l => l.Item == ItemIds.Food).ToList();
                CollectionAssert.AreEquivalent(producers.Select(c => c.Id), lots.Select(l => l.Owner), "주인은 식량을 만드는 주민들");
                int min = lots.Min(l => l.Quantity), max = lots.Max(l => l.Quantity);
                Assert.LessOrEqual(max - min, 1, "똑같이 나눈다(나머지는 1씩)");
            }
        }
    }
}
