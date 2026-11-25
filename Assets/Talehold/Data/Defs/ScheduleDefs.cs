using System.Collections.Generic;

namespace Talehold.Data
{
    // 하루 일과 정의 (docs/spec/02-game-structure.md 2.4, 04 4.4).

    public static class SlotIds
    {
        public const string Meal = "meal";
        public const string Work = "work";
        public const string Train = "train";
        public const string Free = "free";
        public const string Sleep = "sleep";

        public static readonly IReadOnlyList<string> All = new[] { Meal, Work, Train, Free, Sleep };
    }

    /// <summary>일과의 한 구간. from 이상 to 미만(시). to가 24를 넘으면 다음 날로 이어진다 (예: 22~30 = 22시~06시).</summary>
    public sealed class ScheduleBlockDef
    {
        public int From { get; set; }
        public int To { get; set; }
        public string Slot { get; set; }
    }

    /// <summary>schedule.json 루트.</summary>
    public sealed class ScheduleDef
    {
        /// <summary>노동 시간 정책 선택지별 일과표 (13.9). 키: short, default, long.</summary>
        public Dictionary<string, List<ScheduleBlockDef>> Variants { get; set; } = new Dictionary<string, List<ScheduleBlockDef>>();

        public string DefaultVariant { get; set; } = "default";

        /// <summary>
        /// 직무 일과표 (02 2.4, 13.4, 2026-11-25). 직무 ID → 변형 → 일과표. 그 직무·변형의 표가 있으면 Variants 대신 쓴다.
        /// </summary>
        public Dictionary<string, Dictionary<string, List<ScheduleBlockDef>>> Jobs { get; set; } = new Dictionary<string, Dictionary<string, List<ScheduleBlockDef>>>();

        /// <summary>훈련 방침이 있으면 마지막 근무 구간의 끝에서 이만큼이 훈련 칸이 된다.</summary>
        public int TrainingHours { get; set; } = 2;

        /// <summary>이 특성이 있으면 수면 칸이 늦춰진다.</summary>
        public string LateSleeperTrait { get; set; } = "night_owl";
        public int LateSleeperShiftHours { get; set; } = 2;

        /// <summary>schedule.* 입력값 (04 4.4). 입력 이름 → 칸 → 값(0~1).</summary>
        public Dictionary<string, Dictionary<string, float>> Inputs { get; set; } = new Dictionary<string, Dictionary<string, float>>();
    }
}
