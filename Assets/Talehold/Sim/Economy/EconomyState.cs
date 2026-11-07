using System;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Economy
{
    /// <summary>요새 창고 (13.2). 식량·자재. 장부는 비축 구매(단계 6)와 함께 붙인다.</summary>
    public sealed class Stockpile
    {
        public int Food { get; internal set; }
        public int Material { get; internal set; }
    }

    /// <summary>
    /// 요새 경제 상태 (13): 금고, 시장, 창고, 세율, 오늘 세수. NewRun이 만든다.
    /// 지갑은 캐릭터마다(Character.Wallet).
    /// </summary>
    public sealed class EconomyState
    {
        readonly EconomyDef _def;

        public Treasury Treasury { get; }
        public Market Market { get; } = new Market();
        public Stockpile Stockpile { get; } = new Stockpile();
        /// <summary>소득세율. 정책(13.9)이 생기면 SetPolicy가 바꾼다.</summary>
        public float TaxRate { get; set; }
        /// <summary>오늘 원천징수한 세금. 00:00에 하루치 사실로 묶는다.</summary>
        public int TaxToday { get; private set; }

        public EconomyDef Def => _def;

        public EconomyState(EconomyDef def, LogBalance log)
        {
            _def = def;
            Treasury = new Treasury(0, log);
            TaxRate = def.DefaultTaxRate;
        }

        /// <summary>
        /// 품목 가격 (13.6). 식량만 부족 할증: 목표 = 인구 × 하루 식사 수 × 목표 일수,
        /// 가격 = floor(기본가 × (1 + min(할증 상한, max(0, (목표 − 재고) / 목표)))).
        /// </summary>
        public int Price(World world, string item)
        {
            int basePrice = _def.Prices[item];
            if (item != ItemIds.Food) return basePrice;
            int target = Population(world) * _def.MealsPerDay * _def.TargetFoodStockDays;
            if (target <= 0) return basePrice;
            double shortage = Math.Max(0, (target - Market.Stock(ItemIds.Food)) / (double)target);
            return (int)Math.Floor(basePrice * (1 + Math.Min(_def.FoodShortageMarkupMax, shortage)));
        }

        /// <summary>시장에서 산다. 세금은 오늘 세수에 더한다.</summary>
        public Purchase Buy(World world, Account buyer, string item, int quantity)
        {
            var p = Market.Buy(buyer, item, quantity, Price(world, item), TaxRate, Treasury, id => world.Characters.Get(id)?.Wallet);
            TaxToday += p.Tax;
            return p;
        }

        /// <summary>하루 마감 (00:00): 오늘 세수를 임시 사실 하나로 묶어 금고 장부에 적는다 (13.11).</summary>
        public void CloseDay(World world)
        {
            if (TaxToday <= 0) return;
            var fact = world.Log.Record(world.Clock.Tick, LogType.Economy, "DailyTax", 1, null,
                textKey: "log.economy.DailyTax", textArgs: TaxToday.ToString());
            Treasury.Ledger.Add(fact.Id, TaxToday, world.Clock.Tick);
            TaxToday = 0;
        }

        public static int Population(World world) => world.Characters.Present().Count();

        /// <summary>금고 + 모든 캐릭터 지갑. 내부 거래로는 변하지 않는다 (13.3 보존 법칙).</summary>
        public long TotalSilver(World world)
        {
            long total = Treasury.Balance;
            foreach (var c in world.Characters.All) total += c.Wallet.Balance;
            return total;
        }
    }
}
