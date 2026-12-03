using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Economy
{
    /// <summary>비축 구매 (13.9, 07 7.11 OrderStockpile): 금고가 시장 위탁 재고에서 식량·자재를 사서 요새 창고로 옮긴다.</summary>
    public sealed class OrderStockpileCommand : Command
    {
        public string Item { get; }
        public int Quantity { get; }
        public int Received { get; internal set; }
        public CharacterId? Seller { get; }
        public OrderStockpileCommand(string item, int quantity, CharacterId? seller = null) { Item = item; Quantity = quantity; Seller = seller; }
    }

    /// <summary>
    /// 비축 구매 처리 (13.9 구현 규칙, 2026-12-02): 생활 단계에서만. 시장 가격(13.6)으로 오래 맡긴 것부터 사고, 판매 대금은
    /// 맡긴 주민의 지갑으로(세금은 금고). 살 수 있는 만큼만 산다. 사실 StockpileBought(원인 = 명령 사실), 금고 장부에 −대금.
    /// </summary>
    public static class StockpileOrders
    {
        public const string BoughtKind = "StockpileBought";

        public static void RegisterCommands(World world, GameData data)
        {
            world.Commands.Register<OrderStockpileCommand>((w, cmd) =>
            {
                string error = Check(w, cmd.Item, cmd.Quantity);
                if (error != null) return CommandResult.Reject(error);
                if (cmd.Seller.HasValue && w.Economy.Market.StockOf(cmd.Seller.Value, cmd.Item) == 0) return CommandResult.Reject("err.no_stock");
                var eco = w.Economy;
                int before = eco.Treasury.Balance;
                var p = eco.Buy(w, eco.Treasury, cmd.Item, cmd.Quantity, cmd.Seller);
                if (p.Quantity <= 0) return CommandResult.Reject("err.no_silver");
                eco.Stockpile.Receive(cmd.Item, p.Quantity);
                cmd.Received = p.Quantity;
                int spent = before - eco.Treasury.Balance;
                var fact = w.Log.Record(w.Clock.Tick, LogType.Economy, BoughtKind, data.Economy.StockpileImportance, null,
                    new[] { new CauseCandidate(w.CommandFact(cmd), CauseKind.Command, 1f) },
                    textKey: "log.economy.StockpileBought",
                    textArgs: new[] { p.Quantity.ToString(), data.Strings != null && data.Strings.Has("item." + cmd.Item) ? data.Strings.Get("item." + cmd.Item) : cmd.Item, spent.ToString() });
                if (spent > 0) eco.Treasury.Ledger.Add(fact.Id, -spent, w.Clock.Tick);
                return CommandResult.Ok();
            });
        }

        /// <summary>받을 수 있는지: 거절 키, 받을 수 있으면 null. 화면이 미리 볼 때도 쓴다.</summary>
        public static string Check(World w, string item, int quantity)
        {
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            if (w.Economy == null || string.IsNullOrEmpty(item) || !w.Economy.Def.Prices.TryGetValue(item, out int price) || price <= 0) return "err.unknown_item";
            if (quantity <= 0) return "err.bad_quantity";
            if (w.Economy.Market.Stock(item) <= 0) return "err.no_stock";
            if (w.Economy.Treasury.Balance < w.Economy.Price(w, item)) return "err.no_silver";
            return null;
        }
    }
}
