using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Characters
{
    /// <summary>
    /// 기술이 자란다 (03 3.8 구현 규칙 2026-12-01). 매 정시: 직무 중이면 주 기술, 훈련 중이면 훈련 기술에 경험치.
    /// 관심도 × 나이대 학습 × 교관(같은 곳에서 같은 일을 하는, 그 기술이 teacherGap 이상 높은 사람) 계수.
    /// 레벨이 오르면 SkillUp 사실(5·8은 영구).
    /// </summary>
    public sealed class SkillGrowthSystem : ITickSystem
    {
        public const string SkillUpKind = "SkillUp";

        readonly GameData _data;
        readonly SkillGrowthBalance _b;
        readonly Social.PassiveInteractionSystem _passive;

        public SkillGrowthSystem(GameData data, Social.PassiveInteractionSystem passive)
        {
            _data = data;
            _b = data.Balance.Skills;
            _passive = passive;
        }

        public void Tick(World world)
        {
            if (world.Run.Phase != RunPhase.Life) return;
            var present = world.Characters.Present().Where(c => c.Status == CharacterStatus.Active).OrderBy(c => c.Id.Value).ToList();
            // 같은 정시의 상태로 모두 판정한다(앞사람의 레벨업이 뒷사람의 교관 판정에 끼지 않게 먼저 모은다)
            var gains = new List<(Character c, string skill, float xp, EntryId cause, CauseKind kind)>();
            var places = present.ToDictionary(c => c.Id, c => _passive.WorkplaceOf(world, c));
            foreach (var c in present)
            {
                string place = places[c.Id];
                if (place != null)
                {
                    string skill = _data.Job(c.JobId ?? JobKinds.None)?.Skill;
                    if (skill == null) continue;
                    bool teacher = present.Any(o => o.Id != c.Id && places[o.Id] == place && Higher(o, c, skill));
                    gains.Add((c, skill, _b.JobXpPerHour * Factor(c, skill, teacher), c.JobChangeFact, CauseKind.Command));
                }
                else if (c.Activity == Activity.Training && !c.Move.Moving && !string.IsNullOrEmpty(c.TrainingSkill))
                {
                    string skill = c.TrainingSkill;
                    bool teacher = present.Any(o => o.Id != c.Id && o.Activity == Activity.Training && !o.Move.Moving && o.TrainingSkill == skill && Higher(o, c, skill));
                    gains.Add((c, skill, _b.TrainXpPerHour * Factor(c, skill, teacher), default, CauseKind.Condition));
                }
            }
            foreach (var g in gains) AddXp(world, _data, g.c, g.skill, g.xp, g.cause, g.kind);
        }

        bool Higher(Character teacher, Character learner, string skill) =>
            (teacher.Skill(skill)?.Level ?? 0) - (learner.Skill(skill)?.Level ?? 0) >= _b.TeacherGap;

        /// <summary>관심도 × 나이대 학습 × 교관.</summary>
        float Factor(Character c, string skill, bool teacher)
        {
            int interest = (int)(c.Skill(skill)?.Interest ?? InterestLevel.None);
            float i = interest < _b.InterestFactors.Length ? _b.InterestFactors[interest] : 1f;
            float learn = _data.Ages.Find(a => a.Id == c.AgeId)?.LearningMultiplier ?? 1f;
            return i * learn * (teacher ? _b.TeacherMultiplier : 1f);
        }

        /// <summary>경험치를 더하고 넘치면 레벨을 올린다. 레벨마다 SkillUp 사실, 원인은 경험치의 계기(있으면).</summary>
        public static void AddXp(World world, GameData data, Character c, string skillId, float amount, EntryId cause, CauseKind kind)
        {
            var b = data.Balance.Skills;
            var s = c.Skill(skillId);
            if (s == null || amount <= 0f || s.Level >= b.MaxLevel) return;
            s.Xp += amount;
            while (s.Level < b.MaxLevel && s.Xp >= b.XpPerLevelStep * (s.Level + 1))
            {
                s.Xp -= b.XpPerLevelStep * (s.Level + 1);
                s.Level++;
                int importance = b.MilestoneLevels.Contains(s.Level) ? b.MilestoneImportance : b.UpImportance;
                var causes = cause.IsValid ? new[] { new CauseCandidate(cause, kind, 1f) } : null;
                string name = data.Skills.Find(k => k.Id == skillId)?.Name ?? skillId;
                world.Log.Record(world.Clock.Tick, LogType.StateChange, SkillUpKind, importance, new[] { c.Id }, causes,
                    textKey: "log.skill.up", textArgs: new[] { c.Name, name, s.Level.ToString() });
            }
            if (s.Level >= b.MaxLevel) s.Xp = 0f;
        }
    }
}
