using System;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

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
        readonly GameData _data;
        readonly World _world;

        /// <param name="data">직무 기술(self.interest의 job 인자)을 찾을 때 쓴다. 없으면 job 인자는 지원하지 않는다.</param>
        public CharacterInputs(Character c, Schedule schedule, int minuteOfDay, AiBalance balance, GameData data = null, World world = null)
        {
            _c = c;
            _schedule = schedule;
            _minuteOfDay = minuteOfDay;
            _b = balance;
            _data = data;
            _world = world;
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
                case "self.burden": return Curves.Clamp01(Burden.Value(_c) / _data.Balance.Grievance.BurdenInputMax); // 17.2 N1
                case "self.injury": return Treatment.InjuryInput(_c.Injury); // 04 4.4 (단계 9b)
                case "self.arrears": return Curves.Clamp01(ArrearsDays() / _b.ArrearsInputDays); // 밀린 급여 일수 / 7 (04 4.4, 13.8)
                case InputIds.Motive: // 그 동기의 가장 큰 강도 (04 4.15 단계 12)
                    foreach (var m in _c.Motives.Items) if (m.Type == cons.Arg) return Curves.Clamp01(m.Intensity / 100f);
                    return 0f;
                case InputIds.Interest: return Interest(cons.Arg);
                case InputIds.Skill:
                    var skill = _c.Skill(SkillOf(cons.Arg));
                    return skill == null ? 0f : Curves.Clamp01(skill.Level / _b.SkillInputMax);
                default:
                    throw new NotSupportedException($"입력 '{input}'은 아직 제공하지 않습니다 (해당 시스템 구현 때 추가)");
            }
        }

        /// <summary>가장 오래 밀린 급여의 일수 (13.8). 경제가 없거나 밀리지 않았으면 0.</summary>
        float ArrearsDays()
        {
            var list = _world?.Economy?.Arrears;
            if (list == null) return 0f;
            int since = int.MaxValue;
            foreach (var w in list) if (w.Who == _c.Id && w.Amount > 0 && w.SinceDay < since) since = w.SinceDay;
            return since == int.MaxValue ? 0f : _world.Clock.Day - since + 1;
        }

        /// <summary>입력의 출처 (04 4.11): 스트레스·충성은 장부, 욕구·피로·일과는 Need, 나머지는 None.</summary>
        public SourceRef SourceOf(ConsiderationDef cons)
        {
            int owner = _c.Id.Value;
            switch (cons.Input)
            {
                case "self.stress": return new SourceRef(SourceType.Ledger, owner, LedgerKind.Stress);
                case "self.loyalty": return new SourceRef(SourceType.Ledger, owner, LedgerKind.Loyalty);
                case "self.fatigue": return new SourceRef(SourceType.Need, owner, 0);
                case InputIds.Motive:
                    foreach (var m in _c.Motives.Items) if (m.Type == cons.Arg) return MotiveEffects.SourceOf(_c, m);
                    return SourceRef.None;
                case "self.burden":
                    var (_, index) = Burden.Heaviest(_c);
                    return index < 0 ? SourceRef.None : new SourceRef(SourceType.MoodFactor, owner, index);
                case "self.arrears": // 밀린 급여 기분 요인 (원인 = 급여가 밀리기 시작한 사실)
                    if (_data == null) return SourceRef.None;
                    for (int i = 0; i < _c.MoodFactors.Items.Count; i++)
                        foreach (var stage in _data.Economy.Arrears)
                            if (_c.MoodFactors.Items[i].DefId == stage.MoodFactor) return new SourceRef(SourceType.MoodFactor, owner, i);
                    return SourceRef.None;
            }
            if (cons.Input.StartsWith(NeedPrefix, StringComparison.Ordinal) || cons.Input.StartsWith(SchedulePrefix, StringComparison.Ordinal))
                return new SourceRef(SourceType.Need, owner, 0);
            return SourceRef.None;
        }

        float Interest(string arg)
        {
            var skillId = SkillOf(arg);
            if (skillId == null) return _b.InterestInputs[0];
            var skill = _c.Skill(skillId);
            return skill == null ? _b.InterestInputs[0] : _b.InterestInputs[(int)skill.Interest];
        }

/// <summary>arg를 기술 ID로. training은 훈련 방침(없으면 열정 기술, 04 L2), job은 직무의 주 기술(jobs.json).</summary>
        string SkillOf(string arg)
        {
            if (arg == InputIds.ArgTraining)
                return _c.TrainingSkill ?? _c.Skills.Find(s => s.Interest == InterestLevel.Passion)?.Id;
            if (arg == InputIds.ArgJob)
            {
                if (_data == null) throw new NotSupportedException("직무 기술을 찾으려면 GameData가 필요합니다");
                return _data.Job(_c.JobId ?? JobKinds.None)?.Skill;
            }
            return arg;
        }
    }
}
