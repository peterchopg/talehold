using System.Collections.Generic;

namespace Talehold.Data
{
    // 캐릭터 생성에 쓰는 정의 데이터 (docs/spec/03-characters.md). ID는 08 8.6 정식 ID 표를 따른다.

    /// <summary>코드가 구조로 아는 고정 ID. 데이터 파일이 아니라 명세 표에서 정해진다.</summary>
    public static class FixedIds
    {
        public static readonly IReadOnlyList<string> Stats = new[] { "str", "agi", "int", "wil", "cha", "dex" };
        public static readonly IReadOnlyList<string> Values = new[] { "honor", "survival", "bond", "order", "freedom" };
        public static readonly IReadOnlyList<string> PotentialGrades = new[] { "normal", "gifted", "exceptional" };
    }

    /// <summary>races.json 항목 (03 3.5).</summary>
    public sealed class RaceDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public Dictionary<string, int> StatModifiers { get; set; } = new Dictionary<string, int>();
        public float TrustGainMultiplier { get; set; } = 1f;
        public float MoodFactorMultiplier { get; set; } = 1f;
        public float NegativeMemoryDecayMultiplier { get; set; } = 1f;
        /// <summary>다른 종족에 대한 기본 태도 (편견).</summary>
        public Dictionary<string, int> Attitudes { get; set; } = new Dictionary<string, int>();
    }

    /// <summary>ages.json 항목 (03 3.6, 3.7).</summary>
    public sealed class AgeDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public Dictionary<string, int> StatModifiers { get; set; } = new Dictionary<string, int>();
        public float LearningMultiplier { get; set; } = 1f;
        public float GrowthMultiplier { get; set; } = 1f;
        /// <summary>잠재력 등급별 확률. 합이 1이어야 한다.</summary>
        public Dictionary<string, float> PotentialChances { get; set; } = new Dictionary<string, float>();
    }

    /// <summary>skills.json 항목 (03 3.8).</summary>
    public sealed class SkillDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>이 기술을 훈련할 때 동작 (09 9.18.3).</summary>
        public string TrainMotion { get; set; }
    }

    /// <summary>traits.json 항목 (03 3.10). 특성이 영향을 줄 수 있는 지점은 이 필드들로 고정된다.</summary>
    /// <summary>영구 부상 특성의 정의 (03 3.9).</summary>
    public sealed class PermanentInjuryDef
    {
        public string Stat { get; set; }
    }

    public sealed class TraitDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Opposite { get; set; }
        /// <summary>false면 런 생성 때 뽑지 않는다 (극복한 자 등 런 중에 생기는 특성).</summary>
        public bool Generated { get; set; } = true;
        public List<string> Tags { get; set; } = new List<string>();
        public Dictionary<string, float> ActionMultipliers { get; set; } = new Dictionary<string, float>();
        public float FearGainMultiplier { get; set; } = 1f;
        public float OrderObedience { get; set; } = 1f;
        /// <summary>걸음 동작 (09 9.18.3, 예: 영구 부상 limp). 없으면 보통 걸음.</summary>
        public string Gait { get; set; }
        /// <summary>영구 부상 특성 (03 3.9): 이 특성이 붙을 때 떨어지는 능력치. 없으면 영구 부상으로 생기지 않는다.</summary>
        public PermanentInjuryDef PermanentInjury { get; set; }
        /// <summary>종족 태도 배수 (03 3.5: 개방적 0.5, 편협 1.5).</summary>
        public float RaceAttitudeMultiplier { get; set; } = 1f;
        /// <summary>사교 대상 점수의 위로 동기 (04 4.8: 다정함 0.3). 대상 스트레스가 높을 때 더한다.</summary>
        public float ComfortMotive { get; set; }
        public Dictionary<string, float> NeedDecay { get; set; } = new Dictionary<string, float>();
        /// <summary>첫인상 궁합 (05 5.2). 상대 특성 ID → 보정.</summary>
        public Dictionary<string, int> Compat { get; set; } = new Dictionary<string, int>();
        /// <summary>인정 욕구 (24.11, 단계 2a). 스토리렛 경로 .recognition = 가진 특성의 합. 0 이상(검증기).</summary>
        public float Recognition { get; set; }
    }

    /// <summary>archetypes.json 항목 (03 3.4).</summary>
    public sealed class ArchetypeDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Race { get; set; }
        public string Age { get; set; }
        public string Gender { get; set; }
        public string CoreTrait { get; set; }
        public Dictionary<string, int> BaseStats { get; set; } = new Dictionary<string, int>();
        public Dictionary<string, int> BaseSkills { get; set; } = new Dictionary<string, int>();
        public string DefaultJob { get; set; }
        public Dictionary<string, string> DefaultGear { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, int> TraitPool { get; set; } = new Dictionary<string, int>();
        public List<string> BannedTraits { get; set; } = new List<string>();
        public Dictionary<string, int> ValueBias { get; set; } = new Dictionary<string, int>();
        /// <summary>지정하면 잠재력 등급을 고정한다. 비우면 나이대 확률로 뽑는다.</summary>
        public string Potential { get; set; }
        public string Portrait { get; set; }
        public string SpriteRig { get; set; }
    }

    public static class GenderIds
    {
        public const string Male = "male";
        public const string Female = "female";
        public const string Unspecified = "unspecified";

        public static bool IsValid(string id) => id == Male || id == Female || id == Unspecified;
    }

    /// <summary>heroes.json의 분야 항목 (03 3.13).</summary>
    public sealed class HeroFieldDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>분야의 기술. 여러 개면 그중 최고 레벨을 쓴다 (무용).</summary>
        public List<string> Skills { get; set; } = new List<string>();
        /// <summary>대표 능력치 2개.</summary>
        public List<string> Stats { get; set; } = new List<string>();
    }

    /// <summary>혼자 남은 방어 순간 (03 3.13 구현 규칙).</summary>
    public sealed class SoloDefenseDef
    {
        public int MinSquad { get; set; } = 2;
        public int MinKills { get; set; } = 3;
        /// <summary>이 순간이 속하는 분야.</summary>
        public string Field { get; set; } = "valor";
    }

    /// <summary>heroes.json 루트 (03 3.13).</summary>
    public sealed class HeroesDef
    {
        public List<HeroFieldDef> Fields { get; set; } = new List<HeroFieldDef>();
        /// <summary>조건 1 역량: 능력치 총합 하한.</summary>
        public int CapableStatTotal { get; set; } = 72;
        /// <summary>조건 1 역량: 대표 분야 기술 하한.</summary>
        public int CapableFieldSkill { get; set; } = 7;
        public SoloDefenseDef SoloDefense { get; set; } = new SoloDefenseDef();
        /// <summary>Heroic 구원이 속하는 분야 (03 3.13).</summary>
        public string RescueField { get; set; } = "valor";
    }
}
