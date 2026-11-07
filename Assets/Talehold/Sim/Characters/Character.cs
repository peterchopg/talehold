using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Core;

namespace Talehold.Sim.Characters
{
    // 캐릭터 데이터 모델 (docs/spec/03-characters.md 3.3). 이번 단계는 생성에 필요한 부분만 둔다.
    // 욕구·기분·기억·관계·경제 상태는 각 시스템을 구현할 때 추가한다.

    public enum StatId { Str = 0, Agi = 1, Int = 2, Wil = 3, Cha = 4, Dex = 5 }

    public enum InterestLevel { None = 0, Interest = 1, Passion = 2 }

    public enum PotentialGrade { Normal = 0, Gifted = 1, Exceptional = 2 }

    public enum CharacterStatus { Active, Away, Dead, Deserted, Exiled }

    /// <summary>능력치 6개 묶음. 순서는 08 8.6 정식 ID 표(str, agi, int, wil, cha, dex).</summary>
    public sealed class StatBlock
    {
        public const int Count = 6;

        readonly int[] _values = new int[Count];

        public int this[StatId stat]
        {
            get => _values[(int)stat];
            set => _values[(int)stat] = value;
        }

        public int Total
        {
            get
            {
                int sum = 0;
                foreach (var v in _values) sum += v;
                return sum;
            }
        }

        public StatBlock Clone()
        {
            var copy = new StatBlock();
            Array.Copy(_values, copy._values, Count);
            return copy;
        }

        public static StatId Parse(string id)
        {
            for (int i = 0; i < FixedIds.Stats.Count; i++)
                if (FixedIds.Stats[i] == id) return (StatId)i;
            throw new ArgumentException($"Unknown stat id '{id}'", nameof(id));
        }

        public static string IdOf(StatId stat) => FixedIds.Stats[(int)stat];
    }

    public sealed class SkillState
    {
        public string Id { get; }
        public int Level { get; set; }
        public float Xp { get; set; }
        public InterestLevel Interest { get; set; }

        public SkillState(string id, int level)
        {
            Id = id;
            Level = level;
        }
    }

    public sealed class Character
    {
        public CharacterId Id { get; }
        public string ArchetypeId { get; }
        public string Name { get; }
        public string RaceId { get; }
        public string AgeId { get; }

        public StatBlock Stats { get; } = new StatBlock();
        /// <summary>잠재 능력치. 숨김 값 (03 3.7).</summary>
        public StatBlock PotentialStats { get; } = new StatBlock();
        public PotentialGrade Potential { get; set; }

        /// <summary>skills.json 순서.</summary>
        public List<SkillState> Skills { get; } = new List<SkillState>();

        /// <summary>첫 번째가 핵심 특성.</summary>
        public List<string> Traits { get; } = new List<string>();

        /// <summary>가치관 0~3. FixedIds.Values 순서.</summary>
        public int[] Values { get; } = new int[FixedIds.Values.Count];

        /// <summary>충성 0~100. 인과 장부는 W3에서 붙인다 (12.6).</summary>
        public int Loyalty { get; set; }

        public string JobId { get; set; }
        public CharacterStatus Status { get; set; } = CharacterStatus.Active;

        public Character(CharacterId id, string archetypeId, string name, string raceId, string ageId)
        {
            Id = id;
            ArchetypeId = archetypeId;
            Name = name;
            RaceId = raceId;
            AgeId = ageId;
        }

        public string CoreTrait => Traits.Count > 0 ? Traits[0] : null;

        public bool HasTrait(string traitId) => Traits.Contains(traitId);

        public SkillState Skill(string skillId)
        {
            foreach (var skill in Skills)
                if (skill.Id == skillId) return skill;
            return null;
        }

        public int ValueOf(string valueId)
        {
            for (int i = 0; i < FixedIds.Values.Count; i++)
                if (FixedIds.Values[i] == valueId) return Values[i];
            throw new ArgumentException($"Unknown value id '{valueId}'", nameof(valueId));
        }
    }
}
