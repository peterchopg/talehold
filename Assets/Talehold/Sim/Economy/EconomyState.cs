using System;
using System.Collections.Generic;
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

        // ---- 급여 (13.8) ----

        /// <summary>열린 밀린 급여 기록. 주민마다 하나.</summary>
        public List<WageArrears> Arrears { get; } = new List<WageArrears>();
        /// <summary>금고 부족 상태. 켜져 있는 동안에는 TreasuryLow 사실을 다시 만들지 않는다.</summary>
        public bool TreasuryLowActive { get; internal set; }
        public EntryId TreasuryLowFact { get; internal set; }
        /// <summary>처음 급여가 밀린 날 (헤드리스 지표).</summary>
        public int? FirstArrearsDay { get; internal set; }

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

        /// <summary>런 시작부터 시장에서 오간 은화 누계 (16.7 marketSales).</summary>
        public long SalesTotal { get; private set; }

        /// <summary>시장에서 산다. 세금은 오늘 세수에 더한다.</summary>
        public Purchase Buy(World world, Account buyer, string item, int quantity)
        {
            var p = Market.Buy(buyer, item, quantity, Price(world, item), TaxRate, Treasury, id => world.Characters.Get(id)?.Wallet);
            TaxToday += p.Tax;
            SalesTotal += p.Paid;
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

        // ---------- 식사 (13.7) ----------

        /// <summary>식사 방법별 횟수 (헤드리스 지표).</summary>
        public SortedDictionary<string, int> MealsByMethod { get; } = new SortedDictionary<string, int>(StringComparer.Ordinal);

        /// <summary>굶은 끼니의 까닭 (헤드리스 지표): 시장에 먹을 것이 없었다 / 있었지만 돈이 없었다.</summary>
        public int StarvedNoFood { get; private set; }
        public int StarvedNoMoney { get; private set; }

        /// <summary>방법이 지금 가능한가. 배급은 정책(단계 6) 전까지 항상 불가.</summary>
        bool Possible(World world, Character c, MealMethodDef m)
        {
            switch (m.Method)
            {
                case MealMethods.Canteen:
                case MealMethods.Raw:
                    return Market.Stock(m.Item) > 0 && c.Wallet.Balance >= Price(world, m.Item);
                case MealMethods.Starve:
                    return true;
                default:
                    return false; // ration: 배급 정책 대상이 생기면
            }
        }

        /// <summary>gate canEat: 굶음이 아닌 방법 중 하나가 지금 가능하다 (13.12).</summary>
        public bool CanEat(World world, Character c)
        {
            foreach (var m in _def.MealMethods)
                if (m.Method != MealMethods.Starve && Possible(world, c, m)) return true;
            return false;
        }

        /// <summary>
        /// 식사 (13.7): 순서대로 처음 가능한 방법으로 먹는다. 먹었으면 true, 굶었으면 false.
        /// 방법의 기분 요인은 출처 없는 요인(생리 상태)이다.
        /// </summary>
        public bool Eat(World world, Character c, IReadOnlyList<MoodFactorDef> moodFactors)
        {
            foreach (var m in _def.MealMethods)
            {
                if (!Possible(world, c, m)) continue;
                bool ate = m.Method == MealMethods.Starve || Buy(world, c.Wallet, m.Item, 1).Quantity == 1;
                if (!ate) continue;
                if (m.Method == MealMethods.Starve)
                {
                    bool anyFood = _def.MealMethods.Any(x => x.Item != null && Market.Stock(x.Item) > 0);
                    if (anyFood) StarvedNoMoney++;
                    else StarvedNoFood++;
                }
                MealsByMethod[m.Method] = (MealsByMethod.TryGetValue(m.Method, out var n) ? n : 0) + 1;
                if (m.MoodFactor != null)
                {
                    var def = FindFactor(moodFactors, m.MoodFactor);
                    if (def != null) c.MoodFactors.Add(def, world.Clock.Tick);
                }
                return m.Method != MealMethods.Starve;
            }
            return false;
        }

        /// <summary>품목 소비 횟수 (헤드리스 지표).</summary>
        public SortedDictionary<string, int> Consumed { get; } = new SortedDictionary<string, int>(StringComparer.Ordinal);

        /// <summary>행동 완료 때의 품목 소비 (04 4.13 exec.consume): 시장에서 1개를 산다. 못 사면 false.</summary>
        public bool Consume(World world, Character c, string item)
        {
            if (Buy(world, c.Wallet, item, 1).Quantity != 1) return false;
            Consumed[item] = (Consumed.TryGetValue(item, out var n) ? n : 0) + 1;
            return true;
        }

        static MoodFactorDef FindFactor(IReadOnlyList<MoodFactorDef> defs, string id)
        {
            foreach (var d in defs)
                if (d.Id == id) return d;
            return null;
        }

        public static int Population(World world) => world.Characters.Present().Count();

        /// <summary>바깥에서 들어온 은화(시작 자금·노획·상인·사건)와 바깥으로 나간 은화(약탈·사건) 누계 (13.3 보존 법칙).</summary>
        public long Minted { get; private set; }
        public long Burned { get; private set; }

        /// <summary>바깥에서 은화가 들어온다. 보존 법칙의 예외는 이것과 Burn뿐이다.</summary>
        public void Mint(Account to, int amount)
        {
            Silver.Mint(to, amount);
            Minted += amount;
        }

        /// <summary>은화가 바깥으로 나간다. 잔액이 모자라면 false.</summary>
        public bool Burn(Account from, int amount)
        {
            if (!Silver.Burn(from, amount)) return false;
            Burned += amount;
            return true;
        }

        /// <summary>보존 법칙: 금고 + 지갑 = 들어온 은화 − 나간 은화 (13.13).</summary>
        public bool Conserved(World world) => TotalSilver(world) == Minted - Burned;

        /// <summary>금고 + 모든 캐릭터 지갑. 내부 거래로는 변하지 않는다 (13.3 보존 법칙).</summary>
        public long TotalSilver(World world)
        {
            long total = Treasury.Balance;
            foreach (var c in world.Characters.All) total += c.Wallet.Balance;
            return total;
        }
    }
}
