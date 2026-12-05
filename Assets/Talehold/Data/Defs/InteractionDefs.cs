using System.Collections.Generic;

namespace Talehold.Data
{
    // 상호작용 정의 (docs/spec/05-social-events.md 5.3, 구현 규칙).

    /// <summary>코드가 직접 부르는 상호작용 (05 5.4 수동 상호작용). 데이터에 반드시 있어야 한다.</summary>
    public static class InteractionIds
    {
        public const string Chat = "chat";
        public const string PassiveTeach = "passive_teach";
        public const string Friction = "friction";

        public static readonly IReadOnlyList<string> Required = new[] { Chat, PassiveTeach, Friction };
    }

    public static class EffectWho
    {
        public const string Both = "both";
        public const string Self = "self";
        public const string Target = "target";
        public const string SelfToTarget = "selfToTarget";
        public const string TargetToSelf = "targetToSelf";

        public static readonly IReadOnlyList<string> All = new[] { Both, Self, Target, SelfToTarget, TargetToSelf };
    }

    /// <summary>
    /// 결과 효과 하나. axis+delta(관계) · moodFactor · stress · need+delta · memory 중 하나.
    /// 관계에서 both는 두 방향, target은 대상→시도자, self는 시도자→대상.
    /// </summary>
    public sealed class InteractionEffectDef
    {
        public string Who { get; set; }
        public string Axis { get; set; }
        public float Delta { get; set; }
        public string MoodFactor { get; set; }
        public float? Stress { get; set; }
        public string Need { get; set; }
        /// <summary>남길 기억 타입 (03 3.12). 대상 인물은 상대.</summary>
        public string Memory { get; set; }
        /// <summary>부상 (05 5.3.1): InjuryIds 단계. 영향받는 사람마다 chance로 따로 판정 (Social 스트림).</summary>
        public string Injury { get; set; }
        /// <summary>효과가 일어날 확률(0~1). 없으면 항상.</summary>
        public float? Chance { get; set; }
        /// <summary>영향을 받는 쪽(관계면 관찰자)의 특성 배수.</summary>
        public Dictionary<string, float> TraitMultipliers { get; set; } = new Dictionary<string, float>();
    }

    public sealed class TendencyDef
    {
        public float Base { get; set; }
        /// <summary>시도자 사교 결핍(0~1) × 이 값을 더한다.</summary>
        public float SocialDeficit { get; set; }
        public Dictionary<string, float> TraitMultipliers { get; set; } = new Dictionary<string, float>();
    }

    public sealed class EscalateDef
    {
        public string To { get; set; }
        public float Chance { get; set; }
        public string Condition { get; set; }
        public Dictionary<string, float> TraitMultipliers { get; set; } = new Dictionary<string, float>();
        /// <summary>동기 → 계수 (05 5.3, 2026-11-30): 확률 × (1 + 계수 × 강도/최대 강도). 강도는 두 사람이 서로에게 가진 것 중 큰 값.</summary>
        public Dictionary<string, float> MotiveMultipliers { get; set; } = new Dictionary<string, float>();
        /// <summary>true면 성공했을 때 번진다(폭발). 기본은 실패했을 때(언쟁).</summary>
        public bool OnSuccess { get; set; }
        public float PreviousFailureHours { get; set; }

        [Newtonsoft.Json.JsonIgnore] public Dsl.DslExpr ParsedCondition { get; set; }
    }

    /// <summary>상호작용이 만들 수 있는 부상 단계 (05 5.3.1, Sim InjuryLevel 이름).</summary>
    public static class InjuryIds
    {
        public const string Light = "Light";
        public const string Severe = "Severe";
        public static readonly System.Collections.Generic.IReadOnlyList<string> All = new[] { Light, Severe };
    }

    /// <summary>interactions.json 항목.</summary>
    public sealed class InteractionDef
    {
        public string Id { get; set; }
        public int Importance { get; set; }
        /// <summary>이 상호작용을 겪으면 보이는 감정 (03 3.9, 예: anger). 없으면 null.</summary>
        public string Emotion { get; set; }
        public int DurationMinutes { get; set; }
        public float CooldownHours { get; set; }
        /// <summary>false면 직접 고르지 않는다(주먹다짐: 악화로만).</summary>
        public bool Selectable { get; set; } = true;
        /// <summary>
        /// true면 차려진 자리의 손님 쌍 판정(24.5 식탁의 대화, InteractAtOccasion)에서만 후보다. L7 추첨·찾아가기에서는 후보가 아니다.
        /// Selectable과 다른 필드다: 둘 다 켠 정의(occasionOnly + selectable false)는 검증기 오류.
        /// </summary>
        public bool OccasionOnly { get; set; }
        /// <summary>시도자·대상의 동작 (09 9.18.3). View만 읽는다.</summary>
        public string Motion { get; set; }
        public string TargetMotion { get; set; }
        /// <summary>화면 이름 (말풍선 아이콘 자리, 로그). 없으면 ID.</summary>
        public string Name { get; set; }
        /// <summary>DSL 조건식. 없으면 항상 가능.</summary>
        public string Condition { get; set; }
        public TendencyDef Tendency { get; set; } = new TendencyDef();
        /// <summary>기본 성공 확률. 없으면 자동 성공.</summary>
        public float? SuccessChance { get; set; }
        /// <summary>true면 5.3 성공 판정 보정을 하지 않는다 (언쟁의 해결 확률).</summary>
        public bool FixedChance { get; set; }
        /// <summary>받는 쪽 특성마다 성공 확률에 더하는 값 (사과를 받아 줄지: 다정 +, 자존심 −).</summary>
        public Dictionary<string, float> TargetTraitChance { get; set; } = new Dictionary<string, float>();
        /// <summary>
        /// 이 상호작용을 할 이유가 있는 사람을 사교 대상으로 찾아가는 기울기 (사과·화해): 사교 대상 점수 + 시도 경향 × 이 값.
        /// 시도 경향에 비례하므로 온화한 사람이 먼저 다가간다.
        /// </summary>
        public float SeekBias { get; set; }
        public bool CalmsOnSuccess { get; set; }
        public bool RepairsOnSuccess { get; set; }
        public float CalmHours { get; set; }
        public float OffenseRequiredHours { get; set; }
        public bool OffendsOnSuccess { get; set; }
        public bool BothOffendOnSuccess { get; set; }
        public bool BothOffendOnFailure { get; set; }
        public bool RestoresSocialOnSuccess { get; set; } = true;
        public bool TargetSpeaksOnFailure { get; set; }
        /// <summary>다른 대화가 이 상호작용을 실제로 인용할 때 넣을 화제 구절.</summary>
        public string TopicTextKey { get; set; }
        public List<InteractionEffectDef> Success { get; set; } = new List<InteractionEffectDef>();
        public List<InteractionEffectDef> Failure { get; set; } = new List<InteractionEffectDef>();
        public EscalateDef Escalate { get; set; }

        [Newtonsoft.Json.JsonIgnore] public Dsl.DslExpr ParsedCondition { get; set; }
    }

    /// <summary>balance.json의 passive 블록 (05 5.4).</summary>
    public sealed class PassiveBalance
    {
        public float ChatChance { get; set; } = 0.3f;
        /// <summary>이웃 일터(16.3·23.3)에서 함께 일하는 쌍의 확률 배수. 같은 일터의 절반.</summary>
        public float NeighborFactor { get; set; } = 0.5f;
        public float TeachChance { get; set; } = 0.1f;
        public int TeachSkillGap { get; set; } = 3;
        public float FrictionChance { get; set; } = 0.1f;
        public float FrictionAffinityAtMost { get; set; } = -10f;
        /// <summary>원인이 이끄는 확률 (05 5.4, 2026-11-30): 잡담 × (1 + 이 값 × 평균 호감/100).</summary>
        public float ChatAffinityWeight { get; set; }
        /// <summary>가르침 × (1 + 이 값 × 배우는 쪽→가르치는 쪽 존경/100).</summary>
        public float TeachRespectWeight { get; set; }
        /// <summary>마찰 × (1 + 이 값 × 시작하는 쪽→상대 앙금 강도/100).</summary>
        public float FrictionGrudgeWeight { get; set; }
        public float CollaborationBadAffinityAtMost { get; set; } = -20f;
        /// <summary>협업 계수의 사람마다 몫 (05 5.4 구현 2026-12-01). 계수 = 1 + Σ몫, Min~Max로 제한.</summary>
        public float CollaborationBadPenalty { get; set; } = 0.1f;
        public float CollaborationGoodAffinityAtLeast { get; set; } = 30f;
        public float CollaborationGoodBonus { get; set; } = 0.05f;
        public float CollaborationTrustAtLeast { get; set; } = 30f;
        public float CollaborationTrustBonus { get; set; } = 0.03f;
        public float CollaborationReconciledBonus { get; set; } = 0.15f;
        /// <summary>화해 기억 종류 (memories.json ID).</summary>
        public string CollaborationReconciledMemory { get; set; } = "Reconciled";
        public float CollaborationMin { get; set; } = 0.8f;
        public float CollaborationMax { get; set; } = 1.2f;
        // 함께 일하며 믿게 됨 (05 5.4, 2026-11-25)
        public int TrustEveryHours { get; set; } = 6;
        public float TrustDelta { get; set; } = 1f;
        public float TrustMinAffinity { get; set; } = 0f;
        /// <summary>믿는 쪽(관찰자) 특성 배수.</summary>
        public Dictionary<string, float> TrustTraitMultipliers { get; set; } = new Dictionary<string, float>();
        // 곁에 있기만 해도 (05 5.4, 2026-11-25): 친구와 같은 곳에서 같은 일을 하면 정시마다 사교가 찬다.
        public float CompanySocialPerFriend { get; set; }
        /// <summary>친구 라벨은 아니지만 자기→상대 호감이 companyAcquaintanceMinAffinity 이상인 아는 사이 1명당.</summary>
        public float CompanySocialPerAcquaintance { get; set; }
        public float CompanyAcquaintanceMinAffinity { get; set; }
        public float CompanySocialMax { get; set; }
        /// <summary>곁 판정에 드는 Activity 이름 (걷지 않을 때). 곁은 행동 장소(공간)가 같으면, 걷거나 장소가 없으면 companyDistance 이하.</summary>
        public List<string> CompanyActivities { get; set; } = new List<string>();
        /// <summary>자기→상대 라벨이 이 중 하나인 상대만 센다.</summary>
        public List<string> CompanyLabels { get; set; } = new List<string>();
        public float CompanyDistance { get; set; } = 4f;
        // 함께 먹는 자리 (05 5.4, 2026-12-05): 같은 가구의 자리에서 먹는 두 사람.
        /// <summary>밥상머리 이야기 상호작용 ID (interactions.json, selectable:false). 없으면 함께 먹는 자리를 판정하지 않는다.</summary>
        public string MealTalkInteraction { get; set; }
        /// <summary>이야기 = 이 값 × (1 + chatAffinityWeight × 평균 호감/100).</summary>
        public float MealTalkChance { get; set; }
        /// <summary>마찰 = 이 값 × 앙금 계수. 한쪽 호감이 frictionAffinityAtMost 이하일 때만.</summary>
        public float MealFrictionChance { get; set; }
        /// <summary>먹는 중으로 치는 Activity 이름.</summary>
        public List<string> MealActivities { get; set; } = new List<string>();
    }

    /// <summary>balance.json의 interactions 블록.</summary>
    public sealed class InteractionsBalance
    {
        public List<string> InterruptibleActivities { get; set; } = new List<string> { "Idle", "Resting", "Socializing" };
        /// <summary>상호작용 1회의 사교 욕구 회복 (03 3.9).</summary>
        public float SocialRestore { get; set; } = 10f;
        /// <summary>관계 라벨별 사교 회복 (05 5.3, 2026-11-25). 각자 상대를 향한 라벨로 정한다. 없는 라벨은 SocialRestore.</summary>
        public Dictionary<string, float> SocialRestoreByLabel { get; set; } = new Dictionary<string, float>();
        public int DailyPairCap { get; set; } = 6;
        public float ApproachDistance { get; set; } = 2f;
        public float TargetRange { get; set; } = 20f;
        public float SamePlaceDistance { get; set; } = 4f;
        // 성공 판정 (5.3)
        public float CharismaBase { get; set; } = 10f;
        public float SuccessPerCharisma { get; set; } = 0.02f;
        public float SuccessPerAffinity { get; set; } = 0.002f;
        public float SuccessPerMood { get; set; } = 0.001f;
        public float SuccessMin { get; set; } = 0.05f;
        public float SuccessMax { get; set; } = 0.95f;
        // 사교 대상 점수 (04 4.8)
        public float TargetAffinityWeight { get; set; } = 0.4f;
        public float TargetSamePlaceWeight { get; set; } = 0.2f;
        public float TargetDistanceWeight { get; set; } = 0.2f;
        public float TargetTalkableWeight { get; set; } = 0.2f;
        public float ComfortStressThreshold { get; set; } = 0.6f;
        /// <summary>사교 대상 점수의 동기 기울기 무게 (04 4.15 단계 11): + targetBias × 강도/100 × 이 값.</summary>
        public float TargetMotiveWeight { get; set; } = 1f;
    }
}
