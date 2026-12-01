using System.Collections.Generic;

namespace Talehold.Data
{
    // 요새 시설과 성장 (docs/spec/16-facilities.md 16.4). 시설 ID로 분기하지 않는다(CLAUDE.md 규칙 12).

    public static class FacilityKinds
    {
        /// <summary>필수: 처음부터 Lv1.</summary>
        public const string Core = "core";
        /// <summary>빈 부지에서 건설.</summary>
        public const string Optional = "optional";
        public static readonly IReadOnlyList<string> All = new[] { Core, Optional };
    }

    /// <summary>시작 상태 (16.4 start, 23.4): 처음부터 Lv1 · 처음부터 지을 수 있음 · 열린 뒤 지음.</summary>
    public static class FacilityStarts
    {
        public const string Built = "built";
        public const string Open = "open";
        public const string Locked = "locked";
        public static readonly IReadOnlyList<string> All = new[] { Built, Open, Locked };
    }

    public static class FacilityGrowths
    {
        public const string Command = "command";
        public const string Demand = "demand";
        public const string Both = "both";
        public static readonly IReadOnlyList<string> All = new[] { Command, Demand, Both };
    }

    /// <summary>수요 지표 종류 (16.7 단계 7).</summary>
    public static class FacilityMetrics
    {
        /// <summary>그날 자리가 다 차서 후보에서 빠진 주민 수.</summary>
        public const string TurnedAway = "turnedAway";
        /// <summary>최근 7일 시장 거래액.</summary>
        public const string MarketSales = "marketSales";
        /// <summary>00:00에 스트레스가 balance facilities.stressedAt 이상인 주민 수 (단계 8, 사당).</summary>
        public const string Stressed = "stressed";
        public static readonly IReadOnlyList<string> All = new[] { TurnedAway, MarketSales, Stressed };
    }

    /// <summary>출전 지급 (16.5 단계 8d): 맨손인 주민에게 weapon, 방어구가 없는 주민에게 armor를 각각 count벌까지.</summary>
    public sealed class FacilityIssueDef
    {
        public string Weapon { get; set; }
        public string Armor { get; set; }
        public int Count { get; set; }
    }

    /// <summary>열림 조건 종류 (23.5).</summary>
    public static class UnlockTypes
    {
        /// <summary>skill 관심도가 min(1 흥미 · 2 열정) 이상인 함께 사는 주민이 count명 이상.</summary>
        public const string Interest = "interest";
        /// <summary>skill 레벨이 min 이상인 주민이 count명 이상.</summary>
        public const string Skill = "skill";
        /// <summary>kind 사실이 count번 이상 기록됨.</summary>
        public const string Fact = "fact";
        /// <summary>마을 지표 metric이 min 이상인 날이 days일 이어짐 (06:00 판정).</summary>
        public const string Metric = "metric";
        public static readonly IReadOnlyList<string> All = new[] { Interest, Skill, Fact, Metric };
    }

    /// <summary>열림 조건에 쓰는 마을 지표 (23.5).</summary>
    public static class UnlockMetrics
    {
        /// <summary>함께 사는 주민의 평균 스트레스.</summary>
        public const string StressAvg = "stressAvg";
        public static readonly IReadOnlyList<string> All = new[] { StressAvg };
    }

    /// <summary>facilities.json unlock 항목 하나 (23.5). 하나라도 맞으면 열린다.</summary>
    public sealed class UnlockConditionDef
    {
        public string Type { get; set; }
        public string Skill { get; set; }
        public string Kind { get; set; }
        /// <summary>fact 조건이 함께 세는 사실 종류들 (예: 부상 InjuryLight·InjurySevere·InjuryDying). kind와 합친다.</summary>
        public List<string> Kinds { get; set; } = new List<string>();
        public IEnumerable<string> FactKinds { get { if (!string.IsNullOrEmpty(Kind)) yield return Kind; foreach (var k in Kinds) yield return k; } }
        public string Metric { get; set; }
        public float Min { get; set; }
        public int Count { get; set; } = 1;
        public int Days { get; set; } = 1;
    }

    /// <summary>수요 성장 (16.7 구현 규칙 단계 7).</summary>
    public sealed class FacilityDemandDef
    {
        public string Metric { get; set; }
        /// <summary>grow[L−1] = Lv L에서 커지는 기준.</summary>
        public List<float> Grow { get; set; } = new List<float>();
        public int GrowDays { get; set; } = 3;
        /// <summary>지표가 이 값 이하인 날이 한산한 날. ShrinkRatio가 있으면 그쪽을 쓴다.</summary>
        public float? ShrinkAtMost { get; set; }
        /// <summary>지표가 grow[L−2] × 이 값 미만인 날이 한산한 날.</summary>
        public float? ShrinkRatio { get; set; }
        /// <summary>0이면 줄지 않는다.</summary>
        public int ShrinkDays { get; set; }
    }

    /// <summary>레벨 효과 이름 (16.8).</summary>
    public static class FacilityEffects
    {
        /// <summary>생업 산출의 시설 계수.</summary>
        public const string Facility = "facility";
        /// <summary>공사 속도 배수 (16.5 단계 8b, 목공소). 지어진 시설들의 값을 곱한다.</summary>
        public const string BuildSpeed = "buildSpeed";
    }

    public static class FacilityZones
    {
        public static readonly IReadOnlyList<string> All = new[] { "center", "living", "food", "craft", "social", "military" };
    }

    public sealed class FacilityCostDef
    {
        public int Silver { get; set; }
        public int Material { get; set; }
        /// <summary>인부 작업량(인·시간).</summary>
        public int Work { get; set; }
    }

    public sealed class FacilityFurnitureDef
    {
        public string Type { get; set; }
        public int[] Pos { get; set; }
        /// <summary>참이면 자리의 앞뒤를 뒤집는다 (Lv3 남쪽 줄 노점, 13.6 장보기).</summary>
        public bool Flip { get; set; }
    }

    /// <summary>시설 레벨의 산출 더미 (20.4 2단계).</summary>
    public sealed class PileDef
    {
        public int[] Pos { get; set; }
        public int Capacity { get; set; }
    }

    public sealed class FacilityLevelDef
    {
        /// <summary>건물(장소는 시설 ID). 밭·훈련소처럼 바깥 시설은 null.</summary>
        public BuildingDef Building { get; set; }
        public List<FacilityFurnitureDef> Furniture { get; set; } = new List<FacilityFurnitureDef>();
        /// <summary>직무 ID → 정원.</summary>
        public Dictionary<string, int> Jobs { get; set; } = new Dictionary<string, int>();
        /// <summary>효과 이름 → 값 (16.8: facility, stockCap, quality, learn, teachChance …).</summary>
        public Dictionary<string, float> Effects { get; set; } = new Dictionary<string, float>();
        /// <summary>이 레벨이 맵 방어 구역에 더하는 배치 슬롯 (구역 ID → 좌표 목록, 16.5 단계 8c 병영).</summary>
        public Dictionary<string, List<int[]>> ZoneSlots { get; set; } = new Dictionary<string, List<int[]>>();
        /// <summary>출전 때 지급하는 장비 (16.5 단계 8d 무기고). 없으면 null.</summary>
        public FacilityIssueDef Issue { get; set; }
        public FacilityCostDef Cost { get; set; } = new FacilityCostDef();
        /// <summary>산출 더미 (20.4 2단계): 생산물이 쌓이는 칸과 정원. 없으면 null(곧장 입고).</summary>
        public PileDef Pile { get; set; }
        /// <summary>나른 짐을 내려놓는 칸 (20.4 2단계). 없으면 null.</summary>
        public int[] Dropoff { get; set; }
        /// <summary>창고 칸 (20.4 3단계): 공사 자재를 꺼내는 칸. 없으면 null.</summary>
        public int[] Store { get; set; }
        /// <summary>상인 마차 자리 (13.6 장터 단계 16, 단계 18 상인 방문에서 쓴다). 없으면 null.</summary>
        public int[] Merchant { get; set; }
        /// <summary>선행 조건 "시설:레벨".</summary>
        public List<string> Requires { get; set; } = new List<string>();
    }

    /// <summary>facilities.json의 시설 하나.</summary>
    public sealed class FacilityDef
    {
        /// <summary>시설 ID = 장소 ID.</summary>
        public string Id { get; set; }
        public string Zone { get; set; }
        public string Kind { get; set; } = FacilityKinds.Core;
        public string Growth { get; set; } = FacilityGrowths.Command;
        /// <summary>시작 상태 (16.4, 23.4). FacilityStarts 값.</summary>
        public string Start { get; set; }
        /// <summary>true면 견본 자리에서 옮기지 않는다(성·시장 광장, 16.4 fixed).</summary>
        public bool Fixed { get; set; }
        /// <summary>열림 조건 (start가 locked일 때, 23.5). 하나라도 맞으면 열린다.</summary>
        public List<UnlockConditionDef> Unlock { get; set; } = new List<UnlockConditionDef>();
        /// <summary>부지 [x, y, 가로, 세로]. 모든 레벨이 이 안.</summary>
        public int[] Plot { get; set; }
        public List<FacilityLevelDef> Levels { get; set; } = new List<FacilityLevelDef>();
        /// <summary>수요 성장 지표 (growth가 demand·both일 때, 16.7).</summary>
        public FacilityDemandDef Demand { get; set; }

        /// <summary>게임 시작 레벨: start가 built면 1, 아니면 0(없음) (16.4, 23.4).</summary>
        public int StartLevel => Start == FacilityStarts.Built ? 1 : 0;
        /// <summary>처음부터 지을 수 있다(built·open). locked는 열림 판정(23.5) 뒤.</summary>
        public bool StartsUnlocked => Start != FacilityStarts.Locked;

        /// <summary>레벨 정의 (1부터). 0이나 범위 밖이면 null.</summary>
        public FacilityLevelDef Level(int level) => level >= 1 && level <= Levels.Count ? Levels[level - 1] : null;

        public bool PlotValid => Plot != null && Plot.Length == 4 && Plot[2] > 0 && Plot[3] > 0;
        public bool InPlot(int x, int y) => PlotValid && x >= Plot[0] && y >= Plot[1] && x < Plot[0] + Plot[2] && y < Plot[1] + Plot[3];
    }
}
