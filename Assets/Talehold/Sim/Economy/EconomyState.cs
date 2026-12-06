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

        readonly SortedDictionary<string, int> _goods = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public IReadOnlyDictionary<string, int> Goods => _goods;
        public int Count(string item) => item == ItemIds.Food ? Food : item == ItemIds.Material ? Material
            : _goods.TryGetValue(item, out int quantity) ? quantity : 0;

        internal void Receive(string item, int quantity)
        {
            if (item == ItemIds.Food) Food += quantity;
            else if (item == ItemIds.Material) Material += quantity;
            else _goods[item] = Count(item) + quantity;
        }

        /// <summary>
        /// 원인 사실을 받는 창고 변화 (12.6, 24.12): 자리의 식량 차감·돌려받기 등. 사실이 없으면 바꿀 수 없다.
        /// 줄이는 양이 재고보다 많으면 예외(호출하는 쪽이 먼저 확인한다).
        /// </summary>
        internal void Change(string item, int amount, EntryId fact)
        {
            if (!fact.IsValid) throw new ArgumentException("창고 변동에는 원인 사실이 필요합니다", nameof(fact));
            if (string.IsNullOrEmpty(item)) throw new ArgumentException("품목이 필요합니다", nameof(item));
            if (Count(item) + amount < 0) throw new InvalidOperationException($"창고의 {item}이(가) 모자랍니다");
            Receive(item, amount);
        }

        internal void ChangeForTerrainWork(string item, int amount, EntryId fact)
        {
            if (!fact.IsValid) throw new ArgumentException("지형 자원 변동에는 원인 사실이 필요합니다", nameof(fact));
            if (item == ItemIds.Food) Food += amount;
            else if (item == ItemIds.Material) Material += amount;
            else throw new ArgumentOutOfRangeException(nameof(item));
        }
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
        public Market Canteen { get; } = new Market();
        public Market SalesCounter(string item) => item == ItemIds.Meal ? Canteen : Market;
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
        /// <summary>좌판 주인과 저녁 장 (13.6 장터 단계 15).</summary>
        public MarketStalls Stalls { get; }

        /// <summary>직무 ID → 직무 종류(고용·생업·없음). 배급 대상(13.9)을 가른다. 없으면 배급 employed 대상이 없다.</summary>
        readonly Func<string, string> _jobKind;

        public EconomyState(EconomyDef def, LogBalance log, Func<string, string> jobKind = null)
        {
            _def = def;
            _jobKind = jobKind;
            Stalls = new MarketStalls(def.Stalls, jobKind);
            Treasury = new Treasury(0, log);
            TaxRate = def.DefaultTaxRate;
        }

        /// <summary>
        /// 품목 가격 (13.6). 식량만 부족 할증: 목표 = 인구 × 하루 식사 수 × 목표 일수,
        /// 가격 = floor(기본가 × (1 + min(할증 상한, max(0, (목표 − 재고) / 목표)))).
        /// </summary>
        /// <summary>식량 목표 재고 = 인구 × 하루 식사 수 × 목표 일수 (13.6, 가격판 툴팁).</summary>
        public int FoodTarget(World world) => Population(world) * _def.MealsPerDay * _def.TargetFoodStockDays;

        public int Price(World world, string item)
        {
            int basePrice = _def.Prices[item];
            if (item != ItemIds.Food) return basePrice;
            int target = FoodTarget(world);
            if (target <= 0) return basePrice;
            int stock = Market.Stock(ItemIds.Food);
            double shortage = Math.Max(0, (target - stock) / (double)target);
            if (shortage > 0) return (int)Math.Floor(basePrice * (1 + Math.Min(_def.FoodShortageMarkupMax, shortage)));
            // 식량 남음 할인 (13.6, 2026-11-24): 재고가 목표 × 배수를 넘으면 값이 내려간다. 최소 1.
            double start = target * (double)_def.FoodSurplusStartMultiple;
            double discount = Math.Min(_def.FoodSurplusDiscountMax, Math.Max(0, (stock - start) / start));
            return Math.Max(1, (int)Math.Floor(basePrice * (1 - discount) + 0.5));
        }

        /// <summary>런 시작부터 시장에서 오간 은화 누계 (16.7 marketSales).</summary>
        public long SalesTotal { get; private set; }

        /// <summary>시장에서 산다. 세금은 오늘 세수에 더한다.</summary>
        public Purchase Buy(World world, Account buyer, string item, int quantity, CharacterId? owner = null, int? offeredPrice = null)
        {
            var p = Market.Buy(buyer, item, quantity, offeredPrice ?? Price(world, item), TaxRate, Treasury,
                id => id == Market.Fortress ? Treasury : world.Characters.Get(id)?.Wallet, owner);
            TaxToday += p.Tax;
            StockSalesToday += p.ToTreasury;
            SalesTotal += p.Paid;
            return p;
        }

        /// <summary>하루 마감 (00:00): 오늘 세수를 임시 사실 하나로 묶어 금고 장부에 적는다 (13.11).</summary>
        /// <summary>오늘 요새 위탁 몫을 판 값(13 시작 재고). 00:00에 하루치 사실로 묶는다.</summary>
        public int StockSalesToday { get; private set; }

        public void CloseDay(World world)
        {
            if (StockSalesToday > 0)
            {
                var sales = world.Log.Record(world.Clock.Tick, LogType.Economy, "DailyStockSales", 1, null,
                    textKey: "log.economy.DailyStockSales", textArgs: StockSalesToday.ToString());
                Treasury.Ledger.Add(sales.Id, StockSalesToday, world.Clock.Tick);
                StockSalesToday = 0;
            }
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

        /// <summary>시장 재고에서 거친 식사에 쓸 싼 재료를 고른다. 가격이 같으면 일반 식량을 쓴다.</summary>
        string RawIngredient(World world, string usual)
        {
            if (Market.Stock(ItemIds.Fruit) > 0 &&
                (Market.Stock(usual) == 0 || Price(world, ItemIds.Fruit) < Price(world, usual)))
                return ItemIds.Fruit;
            return usual;
        }

        bool Possible(World world, Character c, MealMethodDef m)
        {
            switch (m.Method)
            {
                case MealMethods.Canteen:
                    int mealPrice = Price(world, m.Item);
                    if (Canteen.Stock(m.Item) == 0 || c.Wallet.Balance < mealPrice) return false;
                    if (c.Wallet.Balance - mealPrice >= Price(world, ItemIds.Food)) return true;
                    bool uncertainIncome = c.JobId == null || c.JobId == JobKinds.None || c.RequestedJob != null
                        || Arrears.Any(a => a.Who == c.Id);
                    if (!uncertainIncome && c.Need(NeedIds.Hunger) >= _def.Broke.HungerBelow) return true;
                    string cheaper = RawIngredient(world, ItemIds.Food);
                    bool ownsFood = c.InputCredit >= 1 || Market.StockOf(c.Id, ItemIds.Food) > 0 || Market.StockOf(c.Id, ItemIds.Fruit) > 0;
                    return !ownsFood && (Market.Stock(cheaper) == 0 || Price(world, cheaper) >= mealPrice);
                case MealMethods.Raw:
                    string raw = RawIngredient(world, m.Item);
                    return Market.Stock(raw) > 0 && c.Wallet.Balance >= Price(world, raw);
                case MealMethods.Starve:
                    return true;
                case MealMethods.Ration:
                    return Stockpile.Food > 0 && RationTarget(world, c);
                case MealMethods.Own:
                    return c.InputCredit >= 1f || Market.StockOf(c.Id, m.Item) > 0 || Market.StockOf(c.Id, ItemIds.Fruit) > 0;
                default:
                    return false; // ration: 배급 정책 대상이 생기면
            }
        }

        /// <summary>배급 대상인가 (13.9 배급 구현 규칙): employed = 고용 직무, all = 모두.</summary>
        public bool RationTarget(World world, Character c)
        {
            string option = world.Policies.Get(PolicyIds.Ration, RationOptions.None);
            if (option == RationOptions.All) return true;
            if (option == RationOptions.Employed) return _jobKind?.Invoke(c.JobId ?? JobKinds.None) == JobKinds.Employed;
            return false;
        }

        /// <summary>지금 먹으면 쓸 식사 방법 ID (13.7 순서의 처음 가능한 것). 노점에서 먹을지 고를 때 쓴다 (13.6 장보기).</summary>
        public string MealMethodFor(World world, Character c)
        {
            foreach (var m in _def.MealMethods)
                if (Possible(world, c, m)) return m.Method;
            return null;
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
                bool ate;
                if (m.Method == MealMethods.Starve) ate = true;
                else if (m.Method == MealMethods.Ration) { Stockpile.Food -= 1; ate = true; } // 창고 식량 1, 무료 (13.7 순서 2)
                else if (m.Method == MealMethods.Own) // 자기 식량 (13.7 순서 3): 재료 몫 → 맡긴 Lot, 무료
                {
                    if (c.InputCredit >= 1f) { c.InputCredit -= 1f; ate = true; }
                    else ate = Market.TakeOwn(c.Id, m.Item) || Market.TakeOwn(c.Id, ItemIds.Fruit);
                }
                else if (m.Method == MealMethods.Canteen)
                {
                    var sale = Canteen.Buy(c.Wallet, m.Item, 1, Price(world, m.Item), TaxRate, Treasury,
                        id => id == Market.Fortress ? Treasury : world.Characters.Get(id)?.Wallet);
                    TaxToday += sale.Tax;
                    ate = sale.Quantity == 1;
                }
                else ate = Buy(world, c.Wallet, RawIngredient(world, m.Item), 1).Quantity == 1;
                if (!ate) continue;
                if (m.Method == MealMethods.Starve)
                {
                    bool anyFood = Market.Stock(ItemIds.Fruit) > 0 || _def.MealMethods.Any(x => x.Item != null && SalesCounter(x.Item).Stock(x.Item) > 0);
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
            long total = (long)Treasury.Balance + (world.Outdoor?.Contract?.Escrow ?? 0);
            foreach (var c in world.Characters.All) total += c.Wallet.Balance;
            return total;
        }
    }
}
