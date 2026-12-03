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
        public const string Fruit = "fruit";
        public const string Drink = "drink";
        public const string Gear = "gear";

        public static readonly IReadOnlyList<string> All = new[] { Food, Material, Meal, Drink, Gear, Fruit };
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
        /// <summary>상단 바 계절 이름 문자열 키 (07 7.3).</summary>
        public string LabelKey { get; set; }
    }

    /// <summary>생산 공식 (13.5).</summary>
    public sealed class ProductionDef
    {
        public float SkillFactorBase { get; set; } = 0.5f;
        /// <summary>가공 직무가 재료를 살 때 남기는 생활비 (날수, 하루 생활비 = 식사 횟수 × 식사 가격, 13.5 2026-11-24).</summary>
        public float InputReserveDays { get; set; } = 1f;
        public float SkillFactorPerLevel { get; set; } = 0.1f;
        /// <summary>기분 계수 = 1 + mood / 이 값.</summary>
        public float MoodDivisor { get; set; } = 500f;
        public float EfficiencyMin { get; set; } = 0.5f;
        public float EfficiencyMax { get; set; } = 1.5f;
        /// <summary>피로 계수 (03 피로, 13.5 2026-12-01): 피로가 이 값 이상이면 효율 × FatigueFactor.</summary>
        public float FatigueFrom { get; set; } = 80f;
        public float FatigueFactor { get; set; } = 0.8f;
        /// <summary>농업 계절 계수 (날짜 구간, 양 끝 포함).</summary>
        public List<SeasonDef> Seasons { get; set; } = new List<SeasonDef>();
    }

    /// <summary>economy.json 루트.</summary>
    /// <summary>시작 창고 재고 (02 2.5).</summary>
    public sealed class StartStockDef
    {
        public int Food { get; set; }
        public int Material { get; set; }
    }

    /// <summary>밭과 농부의 결정 수치 (13.5.1, economy.json farm).</summary>
    public sealed class FarmBalance
    {
        /// <summary>농장 시설 ID (facilities.json). 이 시설을 작업장으로 갖는 직무가 농부다.</summary>
        public string Facility { get; set; } = "farm";
        public float MinEfficiency { get; set; }
        public int ProximityCapTiles { get; set; }
        public float ProximityWeight { get; set; }
        public float TillFallowBonus { get; set; }
        public float PlantQuickBase { get; set; }
        public float PlantQuickGrowthMinutesPerPoint { get; set; } = 1f;
        public float PlantYieldWeight { get; set; }
        public float WaterDry { get; set; }
        public float WaterLow { get; set; }
        public float WaterBelowFraction { get; set; }
        public float HarvestNeedFood { get; set; }
        public float HarvestReady { get; set; }
        public float HarvestLastDayBonus { get; set; }
        public float PreferenceBonus { get; set; }
        public int TestClockDivisor { get; set; } = 1;
        public int WorkImportance { get; set; }
        public int HarvestImportance { get; set; }
        public float PreviousCauseWeight { get; set; }
        public float PreferenceCauseWeight { get; set; }
    }

    public sealed class CropDef
    {
        public string Id { get; set; }
        public int PlantFromDay { get; set; }
        public int PlantThroughDay { get; set; }
        public int LastGrowingDay { get; set; }
        public int GrowthMinutes { get; set; }
        public int MoistMinutes { get; set; }
        public int Yield { get; set; }
        public int StartSeeds { get; set; }
        public int ReturnSeeds { get; set; }
    }

    public sealed class EconomyDef
    {
        public FarmBalance Farm { get; set; } = new FarmBalance();
        public List<CropDef> Crops { get; set; } = new List<CropDef>();
        public TimberSearchDef TimberSearch { get; set; }
        public OutdoorGatheringDef OutdoorGathering { get; set; }
        public int TreeClearMaterial { get; set; }
        public int RockClearMaterial { get; set; }

        public int ClearingMaterial(string kind) =>
            kind == MapScenery.TreeKind ? TreeClearMaterial : kind == MapScenery.RockKind ? RockClearMaterial : 0;
        public int StartTreasury { get; set; }
        /// <summary>비축 구매 사실 StockpileBought의 중요도 (13.9).</summary>
        public int StockpileImportance { get; set; } = 1;
        /// <summary>시작 요새 창고 재고 (02 2.5, 13 시작 재고).</summary>
        public StartStockDef StartStockpile { get; set; } = new StartStockDef();
        /// <summary>시작 시장 위탁 식량. 주인은 시작 농부들.</summary>
        public int StartMarketFood { get; set; }
        public IntRange StartWallet { get; set; } = new IntRange();
        public int MealsPerDay { get; set; } = 3;
        /// <summary>품목 → 기본가. gift·gearDelivery처럼 재화가 아닌 값도 있다.</summary>
        public Dictionary<string, int> Prices { get; set; } = new Dictionary<string, int>();
        public float FoodShortageMarkupMax { get; set; } = 1f;
        /// <summary>식량 남음 할인 (13.6): 재고가 목표 × 이 배수를 넘으면 값이 내려간다.</summary>
        public float FoodSurplusStartMultiple { get; set; } = 3f;
        public float FoodSurplusDiscountMax { get; set; } = 0.5f;
        public int TargetFoodStockDays { get; set; } = 2;
        /// <summary>소득세 기본값. policies.json이 생기면 정책 기본값으로 옮긴다.</summary>
        public float DefaultTaxRate { get; set; }
        public ProductionDef Production { get; set; } = new ProductionDef();

        /// <summary>급여 지급 시각 (13.8).</summary>
        public int PayHour { get; set; } = 18;
        /// <summary>식사 방법 순서 (13.7).</summary>
        public List<MealMethodDef> MealMethods { get; set; } = new List<MealMethodDef>();
        /// <summary>밀린 기간별 효과 (13.8). fromDay 오름차순.</summary>
        public List<ArrearsStageDef> Arrears { get; set; } = new List<ArrearsStageDef>();
        public string ArrearsPaidMoodFactor { get; set; }
        public JobChangeDef JobChange { get; set; } = new JobChangeDef();
        /// <summary>빈털터리 사실 (13.11 Broke): 배고픔이 이 값 미만인데 먹을 방법이 없으면 하루 1회.</summary>
        public BrokeDef Broke { get; set; } = new BrokeDef();
        /// <summary>장터 1 (13.6 장터 단계 15): 좌판 주인·저녁 장·재료 장보기.</summary>
        public StallsDef Stalls { get; set; } = new StallsDef();
    }

    public sealed class OutdoorGatheringDef
    {
        public int ChopMinutes { get; set; }
        public int MineMinutes { get; set; }
        public int FruitMinutes { get; set; }
        public int FruitYield { get; set; }
        public int FruitTreeEvery { get; set; }
        public int FruitMarketTarget { get; set; }
        public float SoundTimberChance { get; set; }
        public float RockHerbChance { get; set; }
        /// <summary>One-way path tiles per additional silver of contract unit price.</summary>
        public int ContractDistancePerSilver { get; set; } = 40;
    }

    public sealed class TimberSearchDef
    {
        public int Minutes { get; set; }
        public float Chance { get; set; }
        public int FoodBonus { get; set; }
        public int MaterialBonus { get; set; }
        public HerbSearchDef Herbs { get; set; }
    }

    public sealed class HerbSearchDef
    {
        public int Minutes { get; set; }
        public float Chance { get; set; }
        public int Capacity { get; set; }
        public float TreatmentFactor { get; set; }
        public Dictionary<string, List<int[]>> Sites { get; set; } = new Dictionary<string, List<int[]>>();
    }

    /// <summary>economy.json stalls (13.6 장터 단계 15).</summary>
    public sealed class StallsDef
    {
        /// <summary>노점이 있는 장소(시설) ID.</summary>
        public string Place { get; set; } = "market";
        /// <summary>노점에서 파는 품목: 좌판 주인 순위에 세는 재고. 식사·술은 그 가게에서 판다.</summary>
        public List<string> Items { get; set; } = new List<string>();
        /// <summary>좌판 주인을 정하는 시각.</summary>
        public int ChooseHour { get; set; } = 16;
        /// <summary>저녁 장 [eveningFrom, eveningTo) 시: 좌판 주인이 상인 자리에 서는 시간.</summary>
        public int EveningFrom { get; set; } = 16;
        public int EveningTo { get; set; } = 21;
        /// <summary>재료 장보기 한 번에 사는 양(시간치).</summary>
        public float ShopInputHours { get; set; } = 3f;
    }

    /// <summary>빈털터리 판정 (13.11).</summary>
    public sealed class BrokeDef
    {
        public float HungerBelow { get; set; } = 30f;
        public int Importance { get; set; } = 3;
        /// <summary>빈털터리가 이어지면 며칠마다 "N일째"를 남기나 (17.14).</summary>
        public float EscalateDays { get; set; } = 3f;
        /// <summary>먹을 방법이 이만큼 이어져야 끝으로 본다(시간). 급여를 받아 바로 쓰는 날마다 끝·시작이 오가지 않게 (17.14).</summary>
        public float EndHours { get; set; } = 12f;
        public int EndImportance { get; set; } = 2;
    }

    /// <summary>식사 방법 종류 (13.7).</summary>
    public static class MealMethods
    {
        public const string Canteen = "canteen";
        public const string Ration = "ration";
        public const string Raw = "raw";
        /// <summary>자기 식량 (13.7): 자기가 맡긴 Lot 또는 가공 직무의 재료 몫에서 1, 무료.</summary>
        public const string Own = "own";
        public const string Starve = "starve";

        public static readonly IReadOnlyList<string> All = new[] { Canteen, Ration, Own, Raw, Starve };
    }

    public sealed class MealMethodDef
    {
        public string Method { get; set; }
        /// <summary>사는 품목 (식당 식사·날식량).</summary>
        public string Item { get; set; }
        public string MoodFactor { get; set; }
    }

    public sealed class ArrearsStageDef
    {
        public int FromDay { get; set; }
        public string MoodFactor { get; set; }
        public float LoyaltyPerDay { get; set; }
    }

    /// <summary>직무 변경 (13.4).</summary>
    public sealed class JobChangeDef
    {
        public int AdaptHours { get; set; } = 24;
        public float AdaptProductionFactor { get; set; } = 0.7f;
        public int ChurnDays { get; set; } = 3;
        public string ChurnMoodFactor { get; set; }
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
        public string AlternateInput { get; set; }
        public float InputPerOutput { get; set; }
        /// <summary>그 품목 시장 재고 총량 상한. 0이면 없음.</summary>
        public int StockCap { get; set; }
        /// <summary>기술 계수 대신 쓰는 능력치 계수 (채집꾼).</summary>
        public StatFactorDef StatFactor { get; set; }
        /// <summary>제작 주문이 있을 때만 만든다 (대장장이).</summary>
        public bool RequiresOrder { get; set; }
    }
}
