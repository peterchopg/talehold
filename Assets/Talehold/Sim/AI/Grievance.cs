using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.AI
{
    /// <summary>직무 불만 항목 하나: 라벨, 값(0 이상), 출처 사실(없으면 0).</summary>
    public readonly struct GrievanceItem
    {
        public readonly string Label;
        public readonly float Value;
        public readonly EntryId Source;

        public GrievanceItem(string label, float value, EntryId source)
        {
            Label = label;
            Value = value;
            Source = source;
        }
    }

    /// <summary>
    /// 직무 불만과 반발 (04 4.9 생활 명령과 태업, 단계 14a). 저장하지 않고 상태·사실에서 계산한다.
    /// 수치는 balance.grievance, 복종도 식은 전투 명령(balance.battle.orders)과 같다.
    /// </summary>
    public static class Grievance
    {
        public const string Misfit = "grievance.misfit";
        public const string Uprooted = "grievance.uprooted";
        public const string Overwork = "grievance.overwork";

        /// <summary>복종도 O = (기본 + 충성 비율) × 특성 orderObedience 곱 × (1 + 질서 가치관 × k) × 상태(스트레스).</summary>
        public static float Obedience(Character c, GameData data)
        {
            var o = data.Balance.Battle.Orders;
            float trait = 1f;
            foreach (var t in c.Traits) trait *= data.Traits.Find(x => x.Id == t)?.OrderObedience ?? 1f;
            float state = Math.Max(o.StateFactorMin, 1f - o.StateFactorPer * c.Stress / 100f);
            return (o.ObedienceBase + o.ObedienceLoyalty * c.Loyalty / 100f) * trait * (1f + o.OrderValuePer * c.ValueOf("order")) * state;
        }

        /// <summary>반발 계수 R = 1/O, [resistMin, resistMax].</summary>
        public static float Resist(Character c, GameData data)
        {
            var g = data.Balance.Grievance;
            float o = Obedience(c, data);
            return o <= 0f ? g.ResistMax : Math.Max(g.ResistMin, Math.Min(g.ResistMax, 1f / o));
        }

        /// <summary>지금의 불만 항목 (못하는 일·떼임·녹초). 값이 0인 항목은 넣지 않는다.</summary>
        public static List<GrievanceItem> Items(World world, Character c, GameData data)
        {
            var g = data.Balance.Grievance;
            var list = new List<GrievanceItem>(3);
            var job = data.Job(c.JobId ?? JobKinds.None);

            // 직무를 바꾼 적이 없으면(런 시작 직무) 못하는 일·떼임은 없다. 바꾼 뒤에는 적응한 만큼 줄어든다.
            if (job != null && c.JobChangedTick >= 0)
            {
                float days = (world.Clock.Tick - c.JobChangedTick) / (float)SimClock.MinutesPerDay;
                float adaptDays = g.AdaptDays / Math.Max(0.01f, Obedience(c, data));
                float adapt = Math.Max(0f, 1f - days / Math.Max(0.01f, adaptDays));
                if (adapt > 0f)
                {
                    if (job.Skill != null && !job.Basic) // 기본 일은 "못하는 일"이 아니다 (13.4, Q48)
                    {
                        int best = 0;
                        foreach (var s in c.Skills) best = Math.Max(best, s.Level);
                        var mine = c.Skill(job.Skill);
                        int gap = best - (mine?.Level ?? 0);
                        if (gap >= g.MisfitGap)
                        {
                            float v = Math.Min(g.MisfitMax, (gap - g.MisfitGap + 1) * g.MisfitPerLevel);
                            if ((mine?.Interest ?? InterestLevel.None) == InterestLevel.None) v += g.NoInterest;
                            list.Add(new GrievanceItem(Misfit, v * adapt, c.JobChangeFact));
                        }
                    }
                    var prev = c.PreviousJobId != null && c.PreviousJobId != c.JobId ? data.Job(c.PreviousJobId) : null;
                    if (prev?.Skill != null && c.PreviousJobDays >= g.UprootDays)
                    {
                        var skill = c.Skill(prev.Skill);
                        if (skill != null && (skill.Level >= g.UprootSkill || skill.Interest == InterestLevel.Passion))
                            list.Add(new GrievanceItem(Uprooted, g.UprootBase * adapt, c.JobChangeFact));
                    }
                }
            }

            if (c.Fatigue >= g.OverworkFrom && g.OverworkFrom < 100f)
                list.Add(new GrievanceItem(Overwork, (c.Fatigue - g.OverworkFrom) / (100f - g.OverworkFrom) * g.OverworkMax, default));
            return list;
        }

        public static float Total(List<GrievanceItem> items)
        {
            float sum = 0f;
            foreach (var i in items) sum += i.Value;
            return sum;
        }
    }
}
