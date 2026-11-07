using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;

namespace Talehold.Sim.Characters
{
    /// <summary>
    /// 일과 칸 계산 (02 2.4). 칸은 행동을 강제하지 않고 04 4.4의 schedule.* 입력으로만 쓰인다.
    /// 반영 순서: 노동 시간 정책의 일과표 → 훈련 칸(훈련 방침) → 늦잠 특성의 수면 이동.
    /// 직무별 근무 시간(13.4)은 jobs.json을 구현할 때 이 앞에 끼운다.
    /// </summary>
    public sealed class Schedule
    {
        readonly ScheduleDef _def;
        readonly Dictionary<string, string[]> _byHour; // 변형 → 시(0~23)별 칸
        readonly Dictionary<string, int> _trainStart;  // 변형 → 훈련 칸 시작 시

        /// <summary>노동 시간 정책 (13.9). 정책 시스템이 바꾼다.</summary>
        public string Variant { get; set; }

        public Schedule(ScheduleDef def)
        {
            _def = def ?? throw new ArgumentNullException(nameof(def));
            Variant = def.DefaultVariant;
            _byHour = new Dictionary<string, string[]>();
            _trainStart = new Dictionary<string, int>();

            foreach (var pair in def.Variants)
            {
                var hours = new string[24];
                foreach (var block in pair.Value)
                    for (int h = block.From; h < block.To; h++)
                        hours[h % 24] = block.Slot;
                _byHour[pair.Key] = hours;

                var lastWork = pair.Value.Where(b => b.Slot == SlotIds.Work).OrderBy(b => b.To).Last();
                _trainStart[pair.Key] = Math.Max(lastWork.From, lastWork.To - def.TrainingHours);
            }
        }

        /// <summary>이 캐릭터의 그 시각 일과 칸.</summary>
        public string SlotAt(Character c, int minuteOfDay)
        {
            int hour = (minuteOfDay / SimClock.MinutesPerHour) % 24;
            var hours = _byHour[Variant];

            if (!string.IsNullOrEmpty(_def.LateSleeperTrait) && c.HasTrait(_def.LateSleeperTrait))
            {
                int shifted = (hour - _def.LateSleeperShiftHours + 24) % 24;
                if (hours[shifted] == SlotIds.Sleep) return SlotIds.Sleep;   // 늦춰진 수면
                if (hours[hour] == SlotIds.Sleep) return SlotIds.Free;       // 비워진 앞부분은 자유
            }

            // 훈련 칸 시작은 마지막 근무 구간 안에 있으므로, 그 시각 이후의 근무 칸은 곧 마지막 구간의 끝부분이다.
            string slot = hours[hour];
            if (slot == SlotIds.Work && c.TrainingSkill != null && hour >= _trainStart[Variant])
                return SlotIds.Train;
            return slot;
        }

        /// <summary>04 4.4 schedule.* 입력. input: work, train, meal, free, sleep.</summary>
        public float Input(Character c, int minuteOfDay, string input) => _def.Inputs[input][SlotAt(c, minuteOfDay)];
    }
}
