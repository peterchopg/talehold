using System.Collections.Generic;

namespace Talehold.Data
{
    // 캐릭터 상태(욕구·피로·기분·스트레스) 정의 (docs/spec/03-characters.md 3.9).

    public static class NeedIds
    {
        public const string Hunger = "hunger";
        public const string Sleep = "sleep";
        public const string Recreation = "recreation";
        public const string Social = "social";

        /// <summary>Needs 배열의 순서.</summary>
        public static readonly IReadOnlyList<string> All = new[] { Hunger, Sleep, Recreation, Social };
    }

    /// <summary>moodFactors.json 항목.</summary>
    /// <summary>memories.json 항목 (03 3.12).</summary>
    public sealed class MemoryDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Emotion { get; set; }
        /// <summary>대상이 친구 이상일 때의 감정(죽음 목격). 없으면 Emotion.</summary>
        public int? EmotionFriend { get; set; }
        public float Strength { get; set; } = 100f;
    }

    public sealed class MoodFactorDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Value { get; set; }

        /// <summary>지속 시간(게임 시간). 0이면 조건이 사라지거나 제거할 때까지 유지된다.</summary>
        public float DurationHours { get; set; }

        /// <summary>true면 같은 id가 대상마다 따로 쌓인다 (예: "친구가 죽음"은 사람마다).</summary>
        public bool Stackable { get; set; }
        public int MaxStacks { get; set; } = 1;

        /// <summary>이 요인을 가지면 보이는 감정 (03 3.9, 예: sorrow). 없으면 null.</summary>
        public string Emotion { get; set; }

        /// <summary>욕구 조건형 요인: 이 욕구가 Below 미만이면 붙는다. 같은 욕구의 요인 중 가장 심한 것 하나만 붙는다.</summary>
        public string Need { get; set; }
        public float Below { get; set; }

        /// <summary>관계 조건형 요인 (03 3.9, 2026-11-25): 자기→상대 라벨이 이 중 하나인 상대 수가 범위 안이면 붙는다.</summary>
        public List<string> RelationLabels { get; set; }
        public int? CountAtLeast { get; set; }
        public int? CountAtMost { get; set; }
        /// <summary>관계 조건형 요인이 이 날(1부터)부터 붙는다.</summary>
        public int FromDay { get; set; } = 1;

        /// <summary>
        /// 일 조건형 요인 (03 3.8, 2026-11-30): 직무 행동(작업장·Working)을 하는 동안 직무 기술의 관심도가
        /// 이 단계("interest"·"passion") 이상이면 붙는다. 없으면 null.
        /// </summary>
        public string WorkInterest { get; set; }

        /// <summary>
        /// 참이면 성주의 부름 "듣는다"에서 근심으로 말할 수 있다 (24.6 근심 고르기, 03 3.9). 지금 켜진 음수 요인만 후보가 된다. 기본 거짓.
        /// </summary>
        public bool Concern { get; set; }
    }

    /// <summary>balance.json의 state 블록.</summary>
    public sealed class StateBalance
    {
        /// <summary>깨어 있을 때 시간당 욕구 감소 (03 3.9).</summary>
        public Dictionary<string, float> NeedDecayPerHour { get; set; } = new Dictionary<string, float>();
        /// <summary>잠든(Sleeping) 동안 욕구 감소 배율 (03 3.9, 2026-11-24: 식사 0.5). 없으면 1.</summary>
        public Dictionary<string, float> SleepNeedDecayMultiplier { get; set; } = new Dictionary<string, float>();
        public float SleepRestorePerHour { get; set; } = 12f;
        /// <summary>욕구가 이 값 미만이면 위급. 떨어지는 순간 결정 인터럽트 (04 4.2).</summary>
        public float CriticalNeedBelow { get; set; } = 10f;

        /// <summary>휴식(Resting) 중 휴식 욕구 회복 (03 3.9).</summary>
        public float RecreationRestorePerHour { get; set; } = 20f;

        public float FatigueWorkPerHour { get; set; } = 6f;
        public float FatigueRestPerHour { get; set; } = -8f;
        public float FatigueSleepPerHour { get; set; } = -15f;

        public int MoodMin { get; set; } = -100;
        public int MoodMax { get; set; } = 100;

        // 스트레스 (03 3.9)
        public float StressNegativeMoodRate { get; set; } = 0.03f;
        public float StressRecoveryBase { get; set; } = 0.5f;
        public float StressRecoveryMoodRate { get; set; } = 0.01f;
        public float StressSleepRecoveryMultiplier { get; set; } = 1.5f;
        public float StressCoefficientBase { get; set; } = 1.2f;
        public float StressCoefficientPerWill { get; set; } = 0.02f;
    }
}
