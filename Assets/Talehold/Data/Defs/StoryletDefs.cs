using System.Collections.Generic;

namespace Talehold.Data
{
    public static class StoryletTriggers
    {
        public const string Hourly = "hourly";
        public const string OnFact = "onFact";
        public const string Scheduled = "scheduled";

        public static readonly IReadOnlyList<string> All = new[] { Hourly, OnFact, Scheduled };
    }

    public sealed class StoryletTriggerDef
    {
        public string Type { get; set; }
        /// <summary>onFact: 반응할 사실 subType.</summary>
        public string Fact { get; set; }
        /// <summary>scheduled: 날짜·시각.</summary>
        public int Day { get; set; }
        public int Hour { get; set; }
    }

    public sealed class StoryletRoleDef
    {
        public string Name { get; set; }
        public string Filter { get; set; }
        public string Priority { get; set; }

        [Newtonsoft.Json.JsonIgnore] public Dsl.DslExpr ParsedFilter { get; set; }
        [Newtonsoft.Json.JsonIgnore] public Dsl.DslExpr ParsedPriority { get; set; }
    }

    public sealed class StoryletLogDef
    {
        public int Importance { get; set; } = 2;
    }

    /// <summary>storylets/*.json 항목 (05 5.7). decision은 성주 결정(5.11 단계 8)과 함께.</summary>
    public sealed class StoryletDef
    {
        public string Id { get; set; }
        public string Category { get; set; }
        public StoryletTriggerDef Trigger { get; set; } = new StoryletTriggerDef();
        public List<StoryletRoleDef> Roles { get; set; } = new List<StoryletRoleDef>();
        public List<string> Conditions { get; set; } = new List<string>();
        public float Weight { get; set; } = 1f;
        public float CooldownDays { get; set; }
        /// <summary>global(기본) 또는 perRole:배역.</summary>
        public string CooldownScope { get; set; } = "global";
        public bool Once { get; set; }
        public int[] DayRange { get; set; }
        public List<string> Effects { get; set; } = new List<string>();
        public StoryletLogDef Log { get; set; } = new StoryletLogDef();

        [Newtonsoft.Json.JsonIgnore] public List<Dsl.DslExpr> ParsedConditions { get; set; } = new List<Dsl.DslExpr>();
        [Newtonsoft.Json.JsonIgnore] public List<Dsl.DslEffect> ParsedEffects { get; set; } = new List<Dsl.DslEffect>();
        public string TextKey => "story." + Id;
    }

    /// <summary>스토리렛 엔진 수치 (05 5.7 구현 규칙).</summary>
    public sealed class StoryletsBalance
    {
        public float HourlyChance { get; set; } = 0.06f;
        public int BindTop { get; set; } = 3;
        public int MaxDepth { get; set; } = 3;
    }
}
