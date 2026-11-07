using System;
using Talehold.Data;
using Talehold.Sim.Characters;

namespace Talehold.Sim.AI
{
    /// <summary>
    /// 생활 중 자기 상태와 일과 입력 (04 4.4). 아직 시스템이 없는 입력(체력·부상·공포·지갑·밀린 급여·대상·전투)은
    /// 그 시스템을 만들 때 채운다. 그 전에 부르면 NotSupportedException.
    /// </summary>
    public sealed class CharacterInputs : IInputSource
    {
        const string SchedulePrefix = "schedule.";
        const string NeedPrefix = "self.need.";

        readonly Character _c;
        readonly Schedule _schedule;
        readonly int _minuteOfDay;
        readonly AiBalance _b;

        public CharacterInputs(Character c, Schedule schedule, int minuteOfDay, AiBalance balance)
        {
            _c = c;
            _schedule = schedule;
            _minuteOfDay = minuteOfDay;
            _b = balance;
        }

        public float Get(ConsiderationDef cons)
        {
            string input = cons.Input;
            if (input.StartsWith(NeedPrefix, StringComparison.Ordinal))
                return Curves.Clamp01(1f - _c.Need(input.Substring(NeedPrefix.Length)) / Character.NeedMax); // 결핍도
            if (input.StartsWith(SchedulePrefix, StringComparison.Ordinal))
                return _schedule.Input(_c, _minuteOfDay, input.Substring(SchedulePrefix.Length));

            switch (input)
            {
                case "self.fatigue": return Curves.Clamp01(_c.Fatigue / 100f);
                case "self.stress": return Curves.Clamp01(_c.Stress / 100f);
                case "self.loyalty": return Curves.Clamp01(_c.Loyalty / 100f);
                case "self.mood": return Curves.Clamp01((_c.Mood + 100f) / 200f);
                case InputIds.Interest: return Interest(cons.Arg);
                case InputIds.Skill:
                    var skill = _c.Skill(SkillOf(cons.Arg));
                    return skill == null ? 0f : Curves.Clamp01(skill.Level / _b.SkillInputMax);
                default:
                    throw new NotSupportedException($"입력 '{input}'은 아직 제공하지 않습니다 (해당 시스템 구현 때 추가)");
            }
        }

        float Interest(string arg)
        {
            var skillId = SkillOf(arg);
            if (skillId == null) return _b.InterestInputs[0];
            var skill = _c.Skill(skillId);
            return skill == null ? _b.InterestInputs[0] : _b.InterestInputs[(int)skill.Interest];
        }

        /// <summary>arg를 기술 ID로. training은 훈련 방침, job은 직무 기술(직무 정의가 생기면).</summary>
        string SkillOf(string arg)
        {
            if (arg == InputIds.ArgTraining) return _c.TrainingSkill;
            if (arg == InputIds.ArgJob)
                throw new NotSupportedException("직무 기술은 jobs.json(W3 경제)과 함께 추가합니다");
            return arg;
        }
    }
}
