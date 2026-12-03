using System;
using System.Collections.Generic;
using Talehold.Sim.Core;

namespace Talehold.Sim.Economy
{
    /// <summary>위탁 묶음 (13.6). 주인은 캐릭터.</summary>
    public sealed class Lot
    {
        public LotId Id { get; }
        public string Item { get; }
        public CharacterId Owner { get; }
        public int Quantity { get; internal set; }
        public long DepositTick { get; }

        internal Lot(LotId id, string item, CharacterId owner, int quantity, long depositTick)
        {
            Id = id;
            Item = item;
            Owner = owner;
            Quantity = quantity;
            DepositTick = depositTick;
        }
    }

    /// <summary>한 번의 구매 결과.</summary>
    public readonly struct Purchase
    {
        public readonly int Quantity;
        public readonly int Paid;
        public readonly int Tax;
        /// <summary>요새 위탁 몫이 팔려 금고로 간 값(세금 뺀 나머지, 13 시작 재고).</summary>
        public readonly int ToTreasury;

        public Purchase(int quantity, int paid, int tax, int toTreasury = 0)
        {
            ToTreasury = toTreasury;
            Quantity = quantity;
            Paid = paid;
            Tax = tax;
        }
    }

    /// <summary>
    /// 고정 가격 위탁 판매소 (13.6). 시장은 돈을 갖지 않는다. 오래된 Lot부터(동률이면 주인 ID 순) 판다.
    /// 대금의 floor(대금 × 세율)은 금고로, 나머지는 주인 지갑으로.
    /// </summary>
    public sealed class Market
    {
        /// <summary>요새가 위탁 주인인 Lot의 주인 ID (13 시작 재고). 주민 ID는 1부터라 겹치지 않는다.</summary>
        public static readonly CharacterId Fortress = new CharacterId(0);

        readonly List<Lot> _lots = new List<Lot>();

        public IReadOnlyList<Lot> Lots => _lots;

        public int Stock(string item)
        {
            int n = 0;
            foreach (var l in _lots)
                if (l.Item == item) n += l.Quantity;
            return n;
        }

        public Lot Deposit(World world, CharacterId owner, string item, int quantity)
        {
            if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
            var lot = new Lot(world.Ids.NextLot(), item, owner, quantity, world.Clock.Tick);
            _lots.Add(lot);
            return lot;
        }

        /// <summary>
        /// buyer가 item을 최대 quantity개 산다. 돈이 모자라면 살 수 있는 만큼만. 판매자 지갑은 resolveOwner로 찾는다.
        /// </summary>
        public Purchase Buy(Account buyer, string item, int quantity, int unitPrice, float taxRate, Treasury treasury,
            Func<CharacterId, Account> resolveOwner, CharacterId? owner = null)
        {
            if (quantity <= 0 || unitPrice <= 0) return default;
            int affordable = Math.Min(quantity, buyer.Balance / unitPrice);
            int bought = 0, paid = 0, tax = 0, toTreasury = 0;

            while (bought < affordable)
            {
                var lot = Oldest(item, owner);
                if (lot == null) break;
                int take = Math.Min(lot.Quantity, affordable - bought);
                int amount = take * unitPrice;
                int t = (int)Math.Floor(amount * (double)taxRate);
                var seller = resolveOwner(lot.Owner);

                Silver.Transfer(buyer, treasury, t);
                if (seller != buyer) Silver.Transfer(buyer, seller, amount - t);
                if (seller == treasury) toTreasury += amount - t;
                lot.Quantity -= take;
                if (lot.Quantity == 0) _lots.Remove(lot);

                bought += take;
                paid += amount;
                tax += t;
            }
            return new Purchase(bought, paid, tax, toTreasury);
        }

        /// <summary>owner가 맡긴 item 수량.</summary>
        public int StockOf(CharacterId owner, string item)
        {
            int n = 0;
            foreach (var l in _lots)
                if (l.Item == item && l.Owner == owner) n += l.Quantity;
            return n;
        }

        /// <summary>자기 식량 (13.7): owner가 맡긴 item 1개를 가장 오래된 자기 Lot에서 꺼낸다. 은화는 움직이지 않는다.</summary>
        internal bool TakeOwn(CharacterId owner, string item)
        {
            Lot oldest = null;
            foreach (var l in _lots)
                if (l.Item == item && l.Owner == owner && (oldest == null || l.DepositTick < oldest.DepositTick || (l.DepositTick == oldest.DepositTick && l.Id.Value < oldest.Id.Value)))
                    oldest = l;
            if (oldest == null) return false;
            oldest.Quantity -= 1;
            if (oldest.Quantity == 0) _lots.Remove(oldest);
            return true;
        }

        /// <summary>약탈 (06 6.10): 오래된 Lot부터 quantity개를 없앤다. 없앤 수를 돌려준다.</summary>
        internal int Remove(string item, int quantity)
        {
            int removed = 0;
            while (removed < quantity)
            {
                var lot = Oldest(item);
                if (lot == null) break;
                int take = Math.Min(lot.Quantity, quantity - removed);
                lot.Quantity -= take;
                if (lot.Quantity == 0) _lots.Remove(lot);
                removed += take;
            }
            return removed;
        }

        Lot Oldest(string item, CharacterId? owner = null)
        {
            Lot best = null;
            foreach (var l in _lots)
            {
                if (l.Item != item || (owner.HasValue && l.Owner != owner.Value)) continue;
                if (best == null || l.DepositTick < best.DepositTick || (l.DepositTick == best.DepositTick && l.Owner.Value < best.Owner.Value))
                    best = l;
            }
            return best;
        }
    }
}
