using System.Collections.Generic;

namespace Talehold.Data
{
    // 경제 정의 (docs/spec/13-economy.md 13.2, 13.5, 13.6, 13.14).

    /// <summary>재화 ID (08 8.6 정식 ID 표). 은화는 계좌 잔액이라 재화 목록에 없다.</summary>
    public static class ItemIds
    {
        public const string Food = "food";
        public const string Material = "material";
        public const string Meal = "meal";
        public const string Drink = "drink";
        public const string Gear = "gear";

        public static readonly IReadOnlyList<string> All = new[] { Food, Material, Meal, Drink, Gear };
    }

    public sealed class IntRange
    {
        public int Min { get; set; }
        public int Max { get; set; }
    }

    public sealed class SeasonDef
    {
        public int FromDay { get; set; }
        public int ToDay { get; set; }
        public float Factor { get; set; } = 1f;
    }

    /// <summary>생산 공식 (13.5).</summary>
    public sealed class ProductionDef
    {
        public float SkillFactorBase { get; set; } = 0.5f;
        public float SkillFactorPerLevel { get; set; } = 0.1f;
        /// <summary>기분 계수 = 1 + mood / 이 값.</summary>
        public float MoodDivisor { get; set; } = 500f;
        public float EfficiencyMin { get; set; } = 0.5f;
        public float EfficiencyMax { get; set; } = 1.5f;
        /// <summary>농업 계절 계수 (날짜 구간, 양 끝 포함).</summary>
        public List<SeasonDef> Seasons { get; set; } = new List<SeasonDef>();
    }

    /// <summary>economy.json 루트.</summary>
    public sealed class EconomyDef
    {
        public int StartTreasury { get; set; }
        public IntRange StartWallet { get; set; } = new IntRange();
        public int MealsPerDay { get; set; } = 3;
        /// <summary>품목 → 기본가. gift·gearDelivery처럼 재화가 아닌 값도 있다.</summary>
        public Dictionary<string, int> Prices { get; set; } = new Dictionary<string, int>();
        public float FoodShortageMarkupMax { get; set; } = 1f;
        public int TargetFoodStockDays { get; set; } = 2;
        /// <summary>소득세 기본값. policies.json이 생기면 정책 기본값으로 옮긴다.</summary>
        public float DefaultTaxRate { get; set; }
        public ProductionDef Production { get; set; } = new ProductionDef();
    }

    public sealed class StatFactorDef
    {
        public string Stat { get; set; }
        public float Base { get; set; }
        public float PerPoint { get; set; }
    }

    /// <summary>jobs.json의 산출 (13.5).</summary>
    public sealed class JobOutputDef
    {
        public string Item { get; set; }
        public float PerHour { get; set; }
        /// <summary>계절 계수를 받는가 (농업).</summary>
        public bool Seasonal { get; set; }
        /// <summary>가공 직무의 재료. 없으면 원료 직무.</summary>
        public string Input { get; set; }
        public float InputPerOutput { get; set; }
        /// <summary>그 품목 시장 재고 총량 상한. 0이면 없음.</summary>
        public int StockCap { get; set; }
        /// <summary>기술 계수 대신 쓰는 능력치 계수 (채집꾼).</summary>
        public StatFactorDef StatFactor { get; set; }
        /// <summary>제작 주문이 있을 때만 만든다 (대장장이).</summary>
        public bool RequiresOrder { get; set; }
    }
}
