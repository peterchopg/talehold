using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>비축 구매 (13.9 구현 2026-12-02, 07 7.11 OrderStockpile).</summary>
    public class StockpileTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static CommandResult Send(World w, Command cmd)
        {
            w.Enqueue(cmd);
            w.Tick();
            return w.Commands.History.Last().Result;
        }

        [Test]
        public void BuyingMaterial_MovesMarketStockToTheStorehouse_AndPaysTheSeller()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var seller = w.Characters.Present().OrderBy(c => c.Id.Value).First();
            w.Economy.Market.Deposit(w, seller.Id, ItemIds.Material, 12);
            int price = w.Economy.Price(w, ItemIds.Material);
            int treasury = w.Economy.Treasury.Balance, wallet = seller.Wallet.Balance, stock = w.Economy.Stockpile.Material;
            long total = treasury + w.Characters.All.Sum(c => (long)c.Wallet.Balance);

            Assert.IsTrue(Send(w, new OrderStockpileCommand(ItemIds.Material, 10)).Accepted);
            Assert.AreEqual(stock + 10, w.Economy.Stockpile.Material);
            Assert.AreEqual(2, w.Economy.Market.Stock(ItemIds.Material));
            Assert.AreEqual(treasury - 10 * price + (int)System.Math.Floor(10 * price * (double)w.Economy.TaxRate), w.Economy.Treasury.Balance, "대금은 나가고 세금은 돌아온다");
            Assert.Greater(seller.Wallet.Balance, wallet, "맡긴 사람이 번다");
            Assert.AreEqual(total, w.Economy.Treasury.Balance + w.Characters.All.Sum(c => (long)c.Wallet.Balance), "은화는 안에서만 오간다 (13.3)");
            var fact = w.Log.Permanent.Concat(w.Log.Volatile).Last(e => e.SubType == StockpileOrders.BoughtKind);
            Assert.AreEqual(Talehold.Sim.Log.LogType.Command, w.Log.Get(fact.Causes.Single().Entry).Type);
        }

        [Test]
        public void Rejects_UnknownItemsEmptyMarketAndBadQuantity()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            Assert.AreEqual("err.unknown_item", StockpileOrders.Check(w, ItemIds.Gear, 1));
            Assert.AreEqual("err.bad_quantity", StockpileOrders.Check(w, ItemIds.Material, 0));
            if (w.Economy.Market.Stock(ItemIds.Material) == 0)
                Assert.AreEqual("err.no_stock", Send(w, new OrderStockpileCommand(ItemIds.Material, 5)).ErrorKey);
        }
    }
}
