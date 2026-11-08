using System.Collections.Generic;

namespace Talehold.Data
{
    /// <summary>특성 변화 규칙의 연속 조건: condition이 매일 검사에서 days일 연속 참 (03 3.10 구현 규칙).</summary>
    public sealed class TraitStreakDef
    {
        public string Condition { get; set; }
        public int Days { get; set; }
        [Newtonsoft.Json.JsonIgnore] public Dsl.DslExpr Parsed { get; set; }
    }

    /// <summary>
    /// 특성 변화의 증거 하나 (03 3.10 구현 규칙). memories(기억) 또는 ledger(장부) 중 하나를 쓴다.
    /// </summary>
    public sealed class TraitEvidenceDef
    {
        /// <summary>기억 타입들.</summary>
        public List<string> Memories { get; set; }
        /// <summary>오늘 − N일 이후의 기억만.</summary>
        public int? WithinDays { get; set; }
        /// <summary>기억을 만든 사실의 표시(LogFlags 이름, 예 Heroic).</summary>
        public string CauseFlag { get; set; }
        /// <summary>관련 인물의 나이대.</summary>
        public string SubjectAge { get; set; }

        /// <summary>장부: loyalty·stress.</summary>
        public string Ledger { get; set; }
        /// <summary>장부 항목 사실의 종류(LogType 이름, 예 Command).</summary>
        public string CauseType { get; set; }
        /// <summary>장부 항목 부호: 1 또는 -1.</summary>
        public int Sign { get; set; } = -1;

        public int Min { get; set; } = 1;
    }

    /// <summary>증거가 가리킬 수 있는 이름 (Sim의 LogFlags·LogType 이름과 같다).</summary>
    public static class TraitRuleNames
    {
        public static readonly IReadOnlyList<string> CauseFlags = new[] { "Refusal", "CounterTrait", "Heroic", "Underdog", "PlayerDecision" };
        public static readonly IReadOnlyList<string> CauseTypes = new[] { "Command", "Decision", "Interaction", "Outcome", "StateChange", "Threshold", "Storylet", "Battle", "Death", "Hero", "Economy", "Phase" };
        public static readonly IReadOnlyList<string> Ledgers = new[] { "loyalty", "stress" };
    }

    /// <summary>traitRules.json 항목 (03 3.10 구현 규칙).</summary>
    public sealed class TraitRuleDef
    {
        public string Id { get; set; }
        public List<string> Requires { get; set; } = new List<string>();
        public List<string> Remove { get; set; } = new List<string>();
        public string Add { get; set; }
        public string Condition { get; set; }
        public TraitStreakDef Streak { get; set; }
        /// <summary>하나라도 충족하면 된다.</summary>
        public List<TraitEvidenceDef> Evidence { get; set; } = new List<TraitEvidenceDef>();
        public int Importance { get; set; } = 3;

        [Newtonsoft.Json.JsonIgnore] public Dsl.DslExpr ParsedCondition { get; set; }
        public string LogKey => "log.trait." + Id;
    }
}
