using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Run;

namespace Talehold.Sim.Social
{
    /// <summary>
    /// 수동 상호작용 (05 5.4, 틱 7단계). 매 정시, 같은 작업장에서 함께 일하는 쌍(ID 순)마다 함께 일한 시간 +1,
    /// Social 스트림 한 번으로 잡담·가르침·마찰·없음을 정한다. 걸어가지 않고 두 사람을 묶지도 않는다.
    /// </summary>
    public sealed class PassiveInteractionSystem : ITickSystem
    {
        readonly GameData _data;
        readonly PassiveBalance _b;
        readonly InteractionSystem _interactions;
        readonly Dictionary<string, JobDef> _jobs;
        readonly InteractionDef _chat, _teach, _friction;

        public PassiveInteractionSystem(GameData data, InteractionSystem interactions)
        {
            _data = data;
            _b = data.Balance.Passive;
            _interactions = interactions;
            _jobs = data.Jobs.ToDictionary(j => j.Id);
            _chat = data.Interaction(InteractionIds.Chat);
            _teach = data.Interaction(InteractionIds.PassiveTeach);
            _friction = data.Interaction(InteractionIds.Friction);
        }

        /// <summary>지금 작업장에서 일하는 주민의 작업장 ID. 아니면 null.</summary>
        public string WorkplaceOf(Character c)
        {
            if (c.Status != CharacterStatus.Active || c.Activity != Activity.Working || c.Move.Moving) return null;
            return _jobs.TryGetValue(c.JobId ?? JobKinds.None, out var job) ? job.Workplace : null;
        }

        public void Tick(World world)
        {
            if (world.Run.Phase != RunPhase.Life) return;
            var rng = world.Rng[RngStream.Social];
            var workers = world.Characters.Present()
                .Select(c => (c, place: WorkplaceOf(c)))
                .Where(x => x.place != null)
                .OrderBy(x => x.c.Id.Value)
                .ToList();

            for (int i = 0; i < workers.Count; i++)
            for (int j = i + 1; j < workers.Count; j++)
            {
                if (workers[i].place != workers[j].place) continue;
                var a = workers[i].c;
                var b = workers[j].c;
                world.Interactions.AddWorkedNear(a.Id, b.Id, 1);
                if (world.Interactions.Today(a.Id, b.Id) >= _data.Balance.Interactions.DailyPairCap) continue;

                double r = rng.NextDouble();
                if (r < _b.ChatChance)
                {
                    _interactions.ApplyOutcome(world, a, b, _chat, success: true);
                }
                else if (r < _b.ChatChance + _b.TeachChance)
                {
                    var (teacher, learner) = TeachPair(a, b);
                    if (teacher != null) _interactions.ApplyOutcome(world, teacher, learner, _teach, success: true);
                }
                else if (r < _b.ChatChance + _b.TeachChance + _b.FrictionChance)
                {
                    var self = FrictionStarter(world, a, b);
                    if (self != null) _interactions.ApplyOutcome(world, self, self == a ? b : a, _friction, success: true);
                }
            }
        }

        /// <summary>둘의 직무 기술이 같고 수준 차이가 teachSkillGap 이상이면 (높은 쪽, 낮은 쪽).</summary>
        (Character teacher, Character learner) TeachPair(Character a, Character b)
        {
            string skill = _jobs[a.JobId].Skill;
            if (skill == null || skill != _jobs[b.JobId].Skill) return (null, null);
            int la = a.Skill(skill)?.Level ?? 0, lb = b.Skill(skill)?.Level ?? 0;
            if (System.Math.Abs(la - lb) < _b.TeachSkillGap) return (null, null);
            return la > lb ? (a, b) : (b, a);
        }

        /// <summary>상대 호감이 frictionAffinityAtMost 이하인 쪽(ID 순으로 먼저). 없으면 null.</summary>
        Character FrictionStarter(World world, Character a, Character b)
        {
            if (Affinity(world, a, b) <= _b.FrictionAffinityAtMost) return a;
            if (Affinity(world, b, a) <= _b.FrictionAffinityAtMost) return b;
            return null;
        }

        static float Affinity(World world, Character from, Character to) => world.Relations.Get(from.Id, to.Id)?.Affinity.Value ?? 0f;

        /// <summary>
        /// 협업 계수 (05 5.4, 13.5 효율): 같은 작업장에서 지금 함께 일하는 사람 중 서로 호감이 나쁜 상대가 있으면
        /// collaborationBadFactor, 아니면 1.
        /// </summary>
        public float CollaborationFactor(World world, Character c)
        {
            string place = WorkplaceOf(c);
            if (place == null) return 1f;
            foreach (var o in world.Characters.Present())
            {
                if (o.Id == c.Id || WorkplaceOf(o) != place) continue;
                if (Affinity(world, c, o) <= _b.CollaborationBadAffinityAtMost && Affinity(world, o, c) <= _b.CollaborationBadAffinityAtMost)
                    return _b.CollaborationBadFactor;
            }
            return 1f;
        }
    }
}
