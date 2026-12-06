using System.Collections.Generic;

namespace Talehold.Data
{
    public static class StoryletTriggers
    {
        public const string Hourly = "hourly";
        public const string OnFact = "onFact";
        public const string Scheduled = "scheduled";
        /// <summary>성주의 자리가 차려질 때 (24.4 자리 사건 엔진의 규칙).</summary>
        public const string OnOccasion = "onOccasion";

        public static readonly IReadOnlyList<string> All = new[] { Hourly, OnFact, Scheduled, OnOccasion };
    }

    public sealed class StoryletTriggerDef
    {
        public string Type { get; set; }
        /// <summary>onFact: 반응할 사실 subType.</summary>
        public string Fact { get; set; }
        /// <summary>onFact: 반응할 사실 subType 여럿. Fact와 합친 것 가운데 하나면 깬다 (05 5.7, 시설 열림의 kind·kinds와 같은 꼴).</summary>
        public List<string> Facts { get; set; } = new List<string>();
        /// <summary>Fact와 Facts를 합친 목록(적힌 차례). 검증기가 빈 이름·중복을 막는다.</summary>
        [Newtonsoft.Json.JsonIgnore]
        public IEnumerable<string> AllFacts
        {
            get
            {
                if (!string.IsNullOrEmpty(Fact)) yield return Fact;
                if (Facts == null) yield break;
                foreach (var f in Facts) yield return f;
            }
        }
        /// <summary>이 사실 subType이 계기인가.</summary>
        public bool Matches(string subType) =>
            subType != null && (Fact == subType || (Facts != null && Facts.Contains(subType)));
        /// <summary>scheduled: 날짜·시각.</summary>
        public int Day { get; set; }
        public int Hour { get; set; }
        /// <summary>onOccasion: 자리 종류 (occasions.json, 필수).</summary>
        public string Occasion { get; set; }
        /// <summary>onOccasion: 갈래 (선택). 있으면 그 갈래의 자리에서만, 없으면 갈래와 상관없이.</summary>
        public string Option { get; set; }
    }

    /// <summary>스토리렛 쿨다운 범위 (05 5.7): global(기본) 또는 perRole:배역.</summary>
    public static class StoryletCooldownScope
    {
        public const string Global = "global";
        public const string PerRolePrefix = "perRole:";

        /// <summary>perRole:배역이면 배역 이름, 아니면 null.</summary>
        public static string PerRoleName(string scope) =>
            scope != null && scope.StartsWith(PerRolePrefix, System.StringComparison.Ordinal) ? scope.Substring(PerRolePrefix.Length) : null;
    }

    /// <summary>자리 사건 배역의 후보 범위 (24.11 배역의 from).</summary>
    public static class StoryletRoleFrom
    {
        public const string Participants = "participants";
        public const string All = "all";
    }

    public sealed class StoryletRoleDef
    {
        public string Name { get; set; }
        public string Filter { get; set; }
        public string Priority { get; set; }
        /// <summary>onOccasion에서만: participants(기본, 자리에 앉은 사람) 또는 all(모든 주민) (24.11).</summary>
        public string From { get; set; }

        [Newtonsoft.Json.JsonIgnore] public Dsl.DslExpr ParsedFilter { get; set; }
        [Newtonsoft.Json.JsonIgnore] public Dsl.DslExpr ParsedPriority { get; set; }
    }

    public static class DecisionUrgency
    {
        public const string Urgent = "urgent";
        public const string Request = "request";
    }

    public sealed class DecisionChoiceDef
    {
        public string Id { get; set; }
        /// <summary>가치관 → 태그 값 (3.11).</summary>
        public Dictionary<string, int> Values { get; set; } = new Dictionary<string, int>();
        public List<string> Effects { get; set; } = new List<string>();
        [Newtonsoft.Json.JsonIgnore] public List<Dsl.DslEffect> ParsedEffects { get; set; } = new List<Dsl.DslEffect>();
    }

    /// <summary>성주 결정 (05 5.7 성주 결정 구현 규칙).</summary>
    public sealed class DecisionDef
    {
        public string Urgency { get; set; } = DecisionUrgency.Request;
        public float? ExpiresInHours { get; set; }
        public List<DecisionChoiceDef> Choices { get; set; } = new List<DecisionChoiceDef>();
        public string DefaultChoice { get; set; }
        public DecisionChoiceDef Choice(string id) => Choices.Find(c => c.Id == id);
    }

    /// <summary>결정 수치 (3.11).</summary>
    public sealed class DecisionsBalance
    {
        public float LoyaltyPerReaction { get; set; } = 1.5f;
        public float LoyaltyMax { get; set; } = 10f;
        public int MoodThreshold { get; set; } = 3;
        public string LikedMood { get; set; }
        public string DislikedMood { get; set; }
        public float DefaultExpiresHours { get; set; } = 48f;
        /// <summary>알림함·결정 창에서 남은 시간을 빨간색으로 쓰는 기준(시간 미만, 07 7.6).</summary>
        public int InboxWarnHours { get; set; } = 12;
    }

    /// <summary>줄기 단계: 같은 id의 스토리렛 3~5개, final은 영구 변화가 있는 마지막 단계 (05 5.7).</summary>
    public sealed class StoryArcDef
    {
        public string Id { get; set; }
        public int Step { get; set; }
        public bool Final { get; set; }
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
        /// <summary>튜토리얼 가이드 사건: 런 옵션 Tutorial이 켜졌을 때만 (07 7.13 구현 규칙).</summary>
        public bool Tutorial { get; set; }
        /// <summary>말하는 이(예: adjutant). 있으면 문구 키가 {speaker}.{id} (14.5).</summary>
        public string Speaker { get; set; }
        public int[] DayRange { get; set; }
        public List<string> Effects { get; set; } = new List<string>();
        public StoryletLogDef Log { get; set; } = new StoryletLogDef();
        /// <summary>성주 결정. 없으면 발생만 한다.</summary>
        public DecisionDef Decision { get; set; }
        /// <summary>이야기 장면 (17.13): 사건이 나면 배역이 잠깐 하는 행동. 비면 문장·말풍선만.</summary>
        public List<StorySceneDef> Scene { get; set; } = new List<StorySceneDef>();
        /// <summary>줄기 단계 (05 5.7 줄기, 12.9). 없으면 단발.</summary>
        public StoryArcDef Arc { get; set; }
        /// <summary>onOccasion에서만: 참이면 그 자리의 바탕 효과를 건너뛴다 (24.11).</summary>
        public bool ReplacesBase { get; set; }

        [Newtonsoft.Json.JsonIgnore] public List<Dsl.DslExpr> ParsedConditions { get; set; } = new List<Dsl.DslExpr>();
        [Newtonsoft.Json.JsonIgnore] public List<Dsl.DslEffect> ParsedEffects { get; set; } = new List<Dsl.DslEffect>();
        public string TextKey => (Speaker ?? "story") + "." + Id;
        public string SpeakerKey => Speaker == null ? null : "speaker." + Speaker;
        public string PromptKey => "story." + Id + ".prompt";
        public string ChoiceKey(string choice) => "story." + Id + "." + choice;
        public string ChoiceLogKey(string choice) => "story." + Id + "." + choice + ".log";
    }

    /// <summary>스토리텔러 수치 (05 5.7 스토리텔러 구현 규칙).</summary>
    /// <summary>이야기 장면 한 줄 (17.13): 배역 → 장면 행동(category scene), 다가갈 상대 배역, 자는 사람도 깨우는가.</summary>
    public sealed class StorySceneDef
    {
        public string Role { get; set; }
        public string Action { get; set; }
        public string Target { get; set; }
        public bool Wake { get; set; }
    }

    public sealed class StorytellerBalance
    {
        public float WaveEnd { get; set; } = 40f;
        public float BigFact { get; set; } = 15f;
        public float DailyDecay { get; set; } = 8f;
        public float CalmAbove { get; set; } = 60f;
        public float TenseMultiplier { get; set; } = 0.3f;
        public float QuietDays { get; set; } = 3f;
        public float QuietMultiplier { get; set; } = 2f;
        public float AfterWaveDays { get; set; } = 2f;
        public string EveCategory { get; set; } = "personal";
        public float EveMultiplier { get; set; } = 2f;
        public float DecisionSoonDays { get; set; } = 2f;
        public float DecisionSoonMultiplier { get; set; } = 0.3f;
        public float DecisionLateDays { get; set; } = 4f;
        public float DecisionLateMultiplier { get; set; } = 2f;
    }

    /// <summary>스토리렛 엔진 수치 (05 5.7 구현 규칙).</summary>
    public sealed class StoryletsBalance
    {
        public float HourlyChance { get; set; } = 0.06f;
        public int BindTop { get; set; } = 3;
        public int MaxDepth { get; set; } = 3;
        /// <summary>조건 항이 원인 사실을 찾아볼 기간(일). 함께 일한 사실·욕구의 까닭 (12.7 경로 E, 17.12).</summary>
        public float CauseLookbackDays { get; set; } = 3f;
        /// <summary>생활 단계가 아닐 때 난 이야기의 장면을 생활로 돌아와 할 수 있는 시간 (17.13: 전투 중 구원 → 감사 답례).</summary>
        public float ScenePendingHours { get; set; } = 12f;
        /// <summary>욕구 → 그 욕구가 모자란 까닭이 되는 사실 종류 (12.7 경로 E, 17.12). 예: hunger ← Broke.</summary>
        public System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>> NeedCauses { get; set; }
            = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>>();
    }
}
