using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using Talehold.View.Fortress;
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
        public void ResidentAndFortressBuyFromTheSameListings()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var people = w.Characters.Present().Take(3).ToArray();
            var eco = w.Economy;
            eco.Market.Deposit(w, people[0].Id, ItemIds.Material, 3);
            eco.Market.Deposit(w, people[1].Id, ItemIds.Material, 2);
            Assert.AreEqual(1, eco.Buy(w, people[2].Wallet, ItemIds.Material, 1, people[1].Id).Quantity);
            var order = new OrderStockpileCommand(ItemIds.Material, 2, people[1].Id);
            Assert.IsTrue(Send(w, order).Accepted);
            Assert.AreEqual(1, order.Received);
            Assert.AreEqual(3, eco.Market.StockOf(people[0].Id, ItemIds.Material));
            Assert.AreEqual("err.no_stock", Send(w, new OrderStockpileCommand(ItemIds.Material, 1, people[1].Id)).ErrorKey);
        }

        [Test]
        public void MarketCommissionWaitsForResidentsAndRefundsOnlyUnfilledUnits()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var eco = w.Economy;
            var owner = w.Characters.Present().First();
            int price = eco.Price(w, ItemIds.Meal);
            eco.Market.Deposit(w, Market.Fortress, ItemIds.Meal, 2);
            eco.Market.Deposit(w, owner.Id, ItemIds.Meal, 1);
            Assert.IsTrue(Send(w, new PostTimberContractCommand(OutdoorGathering.MarketOrderArea, 3, price - 1, ItemIds.Meal)).Accepted);
            Assert.AreEqual(0, w.Outdoor.Contract.Delivered);
            Assert.IsTrue(Send(w, new CancelTimberContractCommand()).Accepted);
            int wallet = owner.Wallet.Balance;
            Assert.IsTrue(Send(w, new PostTimberContractCommand(OutdoorGathering.MarketOrderArea, 3, price + 1, ItemIds.Meal)).Accepted);
            Assert.AreEqual(1, w.Outdoor.Contract.Delivered);
            Assert.AreEqual(1, eco.Stockpile.Count(ItemIds.Meal));
            Assert.AreEqual(2 * (price + 1), w.Outdoor.Contract.Escrow);
            Assert.Greater(owner.Wallet.Balance, wallet);
            int treasury = eco.Treasury.Balance;
            Assert.IsTrue(Send(w, new CancelTimberContractCommand()).Accepted);
            Assert.AreEqual(treasury + 2 * (price + 1), eco.Treasury.Balance);
            Assert.AreEqual(2, eco.Market.StockOf(Market.Fortress, ItemIds.Meal));
        }

        [Test]
        public void ListedGoods_ReceiveOnlyFilledQuantityUnderTheirOwnItem()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var eco = w.Economy;
            var seller = w.Characters.Present().First();
            eco.Market.Deposit(w, seller.Id, ItemIds.Meal, 2);
            int material = eco.Stockpile.Material;
            var order = new OrderStockpileCommand(ItemIds.Meal, 3);
            Assert.IsTrue(Send(w, order).Accepted);
            Assert.AreEqual(2, order.Received);
            Assert.AreEqual(2, eco.Stockpile.Count(ItemIds.Meal));
            Assert.AreEqual(material, eco.Stockpile.Material);
        }

        [Test]
        public void BuyingShortage_ChangesBuildCheckFromMissingMaterialsToAccepted()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var farm = w.Map.Facilities.Find("farm");
            int required = farm.Def.Level(1).Cost.Material;
            Assert.Greater(required, 0);
            w.Economy.Stockpile.Material = required;
            var grid = w.Map.Grid;
            var anchor = Enumerable.Range(0, grid.Width * grid.Height).Select(grid.At)
                .First(tile => FacilityOrders.Check(w, "farm", true, tile) == null);
            w.Economy.Stockpile.Material = required - 1;
            var seller = w.Characters.Present().First();
            w.Economy.Market.Deposit(w, seller.Id, ItemIds.Material, 3);
            Assert.AreEqual("err.no_material", FacilityOrders.Check(w, "farm", true, anchor));
            Assert.AreEqual(required - 1, FacilityBoardModel.MaterialStock(w).Warehouse);
            Assert.GreaterOrEqual(FacilityBoardModel.MaterialStock(w).Market, 3);
            var purchase = FacilityBoardModel.MaterialPurchase(w, required);
            Assert.AreEqual(1, purchase.Quantity);
            Assert.IsNull(purchase.Blocked);

            Assert.IsTrue(Send(w, new OrderStockpileCommand(ItemIds.Material, purchase.Quantity)).Accepted);
            Assert.IsNull(FacilityOrders.Check(w, "farm", true, anchor));
            Assert.IsTrue(Send(w, new OrderBuildCommand("farm", anchor)).Accepted);
            Assert.IsNotNull(w.Map.Facilities.Pending("farm"));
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
