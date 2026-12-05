using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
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
        readonly HashSet<Activity> _companyActivities;

        public PassiveInteractionSystem(GameData data, InteractionSystem interactions)
        {
            _data = data;
            _b = data.Balance.Passive;
            _interactions = interactions;
            _jobs = data.Jobs.ToDictionary(j => j.Id);
            _chat = data.Interaction(InteractionIds.Chat);
            _teach = data.Interaction(InteractionIds.PassiveTeach);
            _friction = data.Interaction(InteractionIds.Friction);
            _companyActivities = new HashSet<Activity>(_b.CompanyActivities.Select(AI.LifeActionSystem.ParseActivity));
        }

        /// <summary>
        /// 지금 일하는 중(Working 수행 중, 또는 직무 행동 exec.place workplace·activity Working 중)인 주민의 작업장 ID. 아니면 null.
        /// 일감 사이나 작업장으로 걷는 중도 일하는 중이다 (05 5.4, 2026-11-25 같은 일터로 인정).
        /// 성 밖 채집 근무(13 "성밖 채집 근무와 구역 지정") 중인 주민은 그 근무의 구역 ID가 일하는 곳이다: 직무 행동이 시작 즉시
        /// OutdoorGathering에 넘겨져 끝난 상태가 되므로, 근무가 이어지는 동안(가는 길·작업·귀환)을 일하는 중으로 본다.
        /// 같은 구역으로 나간 사람끼리만 같은 일터다. 구역 없이 나간 단독 채집은 null (05 5.4 구현 2026-12-05).
        /// </summary>
        public string WorkplaceOf(World world, Character c)
        {
            if (c.Status != CharacterStatus.Active) return null;
            var outdoor = world.Outdoor?.WorkOf(c.Id);
            if (outdoor != null) return outdoor.AreaId;
            bool performing = c.Activity == Activity.Working && !c.Move.Moving;
            var a = c.Action;
            bool onDuty = a != null && !a.Completed && a.Def.Exec != null
                          && a.Def.Exec.Place == ExecPlaces.Workplace && a.Def.Exec.Activity == nameof(Activity.Working);
            if (!performing && !onDuty) return null;
            return _jobs.TryGetValue(c.JobId ?? JobKinds.None, out var job) ? job.Workplace : null;
        }

        public void Tick(World world)
        {
            if (world.Run.Phase != RunPhase.Life) return;
            var rng = world.Rng[RngStream.Social];
            var workers = world.Characters.Present()
                .Select(c => (c, place: WorkplaceOf(world, c)))
                .Where(x => x.place != null)
                .OrderBy(x => x.c.Id.Value)
                .ToList();

            var neighbors = new Dictionary<(string, string), bool>();
            for (int i = 0; i < workers.Count; i++)
            for (int j = i + 1; j < workers.Count; j++)
            {
                bool same = workers[i].place == workers[j].place;
                if (!same)
                {
                    var key = string.CompareOrdinal(workers[i].place, workers[j].place) < 0 ? (workers[i].place, workers[j].place) : (workers[j].place, workers[i].place);
                    if (!neighbors.TryGetValue(key, out bool near)) neighbors[key] = near = AreNeighbors(world, key.Item1, key.Item2);
                    if (!near) continue;
                }
                var a = workers[i].c;
                var b = workers[j].c;
                if (same)
                {
                    world.Interactions.AddWorkedNear(a.Id, b.Id, 1);
                    if (_b.TrustEveryHours > 0 && world.Interactions.HoursWorkedNear(a.Id, b.Id) % _b.TrustEveryHours == 0)
                        TrustFromWork(world, a, b);
                }
                if (world.Interactions.Today(a.Id, b.Id) >= _data.Balance.Interactions.DailyPairCap) continue;

                var (chat, teach, friction) = Chances(world, a, b);
                if (!same) { chat *= _b.NeighborFactor; teach *= _b.NeighborFactor; friction *= _b.NeighborFactor; } // 이웃 일터 (05 5.4)
                var placed = Placement(a, b); // 같은 곳에 둔 성주의 명령 (12.7 경로 A, 18.5 실측: 원인 없음 100%)
                double r = rng.NextDouble();
                if (r < chat)
                {
                    _interactions.ApplyOutcome(world, a, b, _chat, success: true, trigger: placed);
                }
                else if (r < chat + teach)
                {
                    var (teacher, learner) = TeachPair(a, b);
                    var taught = _interactions.ApplyOutcome(world, teacher, learner, _teach, success: true, trigger: placed);
                    string skill = _data.Job(teacher.JobId ?? JobKinds.None)?.Skill; // 가르침 경험치 (03 3.8 구현 규칙)
                    if (skill != null && taught != null)
                        Characters.SkillGrowthSystem.AddXp(world, _data, learner, skill, _data.Balance.Skills.TeachXp, taught.Id, CauseKind.Trigger);
                }
                else if (r < chat + teach + friction)
                {
                    var self = FrictionStarter(world, a, b);
                    _interactions.ApplyOutcome(world, self, self == a ? b : a, _friction, success: true, trigger: placed);
                }
            }

            FriendCompany(world);
        }

        /// <summary>
        /// 곁에 있기만 해도 (05 5.4): 같은 곳에서 같은 일을 하는 친구(자기→상대 라벨) 1명당 사교 +companySocialPerFriend,
        /// 싫어하지 않는 아는 사이 1명당 +companySocialPerAcquaintance, 합쳐 최대 companySocialMax. 말을 걸지 않으므로 사실·관계 변화가 없다. 각자 세기만 하므로 순서는 결과에 영향이 없다.
        /// </summary>
        void FriendCompany(World world)
        {
            if (_b.CompanySocialPerFriend <= 0f && _b.CompanySocialPerAcquaintance <= 0f) return;
            foreach (var c in world.Characters.Present().OrderBy(c => c.Id.Value))
            {
                var (friends, acquaintances) = CompanyCount(world, c);
                if (friends == 0 && acquaintances == 0) continue;
                float add = System.Math.Min(_b.CompanySocialMax,
                    friends * _b.CompanySocialPerFriend + acquaintances * _b.CompanySocialPerAcquaintance);
                int i = NeedIndex(NeedIds.Social);
                c.Needs[i] = System.Math.Min(Character.NeedMax, c.Needs[i] + add);
            }
        }

        /// <summary>
        /// c와 같은 곳에서 같은 일을 하는 사람 중 c가 친구로 여기는 사람 수와, 친구는 아니지만 c→상대 호감이
        /// companyAcquaintanceMinAffinity 이상인 아는 사이 수. c가 곁 활동 중이 아니면 (0, 0).
        /// </summary>
        internal (int friends, int acquaintances) CompanyCount(World world, Character c)
        {
            if (!InCompanyActivity(world, c)) return (0, 0);
            int friends = 0, acquaintances = 0;
            foreach (var o in world.Characters.Present())
            {
                if (o == c || !InCompanyActivity(world, o) || !SamePlace(world, c, o)) continue;
                var rel = world.Relations.Get(c.Id, o.Id);
                if (rel == null) continue;
                if (rel.Label != null && _b.CompanyLabels.Contains(rel.Label)) friends++;
                else if (rel.Affinity.Value >= _b.CompanyAcquaintanceMinAffinity) acquaintances++;
            }
            return (friends, acquaintances);
        }

        /// <summary>걷지 않고 곁 활동 중이거나, 직무 행동 중(일감 사이를 걷는 중 포함)이면 곁 판정에 든다.</summary>
        bool InCompanyActivity(World world, Character c)
        {
            if (c.Status != CharacterStatus.Active) return false;
            if (_companyActivities.Contains(Activity.Working) && WorkplaceOf(world, c) != null) return true;
            return !c.Move.Moving && _companyActivities.Contains(c.Activity);
        }

        /// <summary>
        /// 곁 판정 (05 5.4): 둘 다 공간이 있으면 공간이 같을 때, 한쪽이라도 걷는 중이거나 장소 없는 행동이면 칸 거리 companyDistance 이하.
        /// </summary>
        bool SamePlace(World world, Character a, Character b)
        {
            string sa = SpaceOf(world, a), sb = SpaceOf(world, b);
            if (sa != null && sb != null) return sa == sb;
            return InteractionSystem.Distance(a, b) <= _b.CompanyDistance;
        }

        /// <summary>
        /// 걷지 않는 주민의 공간: 지금 행동의 장소(04 exec.place를 푼 시설 ID, 직무 행동이면 작업장).
        /// 행동이 없는데 일하는 중이면 직무의 작업장. 걷는 중이거나 장소 없는 행동(제자리)이면 null.
        /// 성 밖 채집 근무 중이면 시설 공간이 없으므로 null(칸 거리로 판정. 같은 구역이라도 멀리 떨어진 채집꾼끼리는 곁이 아니다).
        /// </summary>
        internal string SpaceOf(World world, Character c)
        {
            if (c.Move.Moving || world.Outdoor?.WorkOf(c.Id) != null) return null;
            var a = c.Action;
            if (a != null && !a.Completed && a.Def.Exec != null)
            {
                string place = AI.LifeActionSystem.PlaceOf(world, a.Def.Exec, c, _data);
                return place == ExecPlaces.SubjectWorkplace ? null : place;
            }
            return WorkplaceOf(world, c);
        }

        static int NeedIndex(string need)
        {
            for (int i = 0; i < NeedIds.All.Count; i++)
                if (NeedIds.All[i] == need) return i;
            return -1;
        }

        /// <summary>둘의 직무 기술이 같고 수준 차이가 teachSkillGap 이상이면 (높은 쪽, 낮은 쪽).</summary>
        /// <summary>두 사람을 같은 작업장에 둔 명령: 둘의 직무 배치 사실 가운데 나중 것. 없으면 null (05 5.4, 2026-11-30).</summary>
        /// <summary>
        /// 이웃 일터 (16.3·23.3, 2026-12-02): 두 장소가 지어진 시설이고, 모양(건물 사각형, 건물이 없으면 옮긴 부지 견본) 사이
        /// 빈 칸 수(체비셰프)가 facilities.neighborDistance 이하. 시설이 아닌 장소(성 밖 등)는 이웃이 없다.
        /// </summary>
        public bool AreNeighbors(World world, string a, string b)
        {
            if (a == null || b == null || a == b) return false;
            var ra = ShapeOf(world, a);
            var rb = ShapeOf(world, b);
            if (ra == null || rb == null) return false;
            return RectGap(ra, rb) <= _data.Balance.Facilities.NeighborDistance;
        }

        /// <summary>두 사각형 [x, y, 가로, 세로] 사이 빈 칸 수 (체비셰프). 닿거나 겹치면 0.</summary>
        public static int RectGap(int[] ra, int[] rb)
        {
            int dx = Math.Max(0, Math.Max(ra[0] - (rb[0] + rb[2]), rb[0] - (ra[0] + ra[2])));
            int dy = Math.Max(0, Math.Max(ra[1] - (rb[1] + rb[3]), rb[1] - (ra[1] + ra[3])));
            return Math.Max(dx, dy);
        }

        /// <summary>지어진 시설의 지금 모양: 합친 맵의 건물 사각형, 건물이 없으면 옮긴 부지 견본. 없으면 null.</summary>
        public static int[] ShapeOf(World world, string place)
        {
            var e = world.Map?.Facilities.Find(place);
            if (e == null || e.Level <= 0) return null;
            var building = world.Map.Def.Buildings.FirstOrDefault(x => x.Place == place);
            if (building != null && building.Valid) return building.Rect;
            return e.Def.PlotValid ? MapComposer.ShiftRect(e.Def.Plot, e.Offset) : null;
        }

        static EntryId? Placement(Character a, Character b)
        {
            var x = a.JobChangeFact.Value >= b.JobChangeFact.Value ? a.JobChangeFact : b.JobChangeFact;
            return x.IsValid ? x : (EntryId?)null;
        }

        /// <summary>
        /// 함께 일하는 쌍의 잡담·가르침·마찰 확률 (05 5.4, 2026-11-30): 표의 기준 × 관계·앙금 보정.
        /// 조건이 안 맞는 결과는 0(그 몫은 '없음'). 합이 1을 넘으면 비례로 줄인다.
        /// </summary>
        public (float chat, float teach, float friction) Chances(World world, Character a, Character b)
        {
            var ab = world.Relations.Get(a.Id, b.Id);
            var ba = world.Relations.Get(b.Id, a.Id);
            float meanAffinity = ((ab?.Affinity.Value ?? 0f) + (ba?.Affinity.Value ?? 0f)) / 2f;
            float chat = Math.Max(0f, _b.ChatChance * (1f + _b.ChatAffinityWeight * meanAffinity / 100f));

            float teach = 0f;
            var (teacher, learner) = TeachPair(a, b);
            if (teacher != null)
            {
                float respect = world.Relations.Get(learner.Id, teacher.Id)?.Respect.Value ?? 0f;
                teach = Math.Max(0f, _b.TeachChance * (1f + _b.TeachRespectWeight * respect / 100f));
            }

            float friction = Friction(world, _data, a, b, _b.FrictionChance).chance;

            float sum = chat + teach + friction;
            if (sum > 1f) { chat /= sum; teach /= sum; friction /= sum; }
            return (chat, teach, friction);
        }

        (Character teacher, Character learner) TeachPair(Character a, Character b)
        {
            string skill = _jobs[a.JobId].Skill;
            if (skill == null || skill != _jobs[b.JobId].Skill) return (null, null);
            int la = a.Skill(skill)?.Level ?? 0, lb = b.Skill(skill)?.Level ?? 0;
            if (System.Math.Abs(la - lb) < _b.TeachSkillGap) return (null, null);
            return la > lb ? (a, b) : (b, a);
        }

        /// <summary>상대 호감이 frictionAffinityAtMost 이하인 쪽(ID 순으로 먼저). 없으면 null.</summary>
        Character FrictionStarter(World world, Character a, Character b) => Friction(world, _data, a, b, 0f).self;

        /// <summary>
        /// 마찰을 거는 쪽과 확률 (05 5.4). 일터의 정시 판정과 함께 먹는 자리가 같이 쓴다.
        /// 거는 쪽 = 상대 호감이 frictionAffinityAtMost 이하인 쪽, a를 먼저 본다(부르는 쪽이 ID 순으로 준다).
        /// 확률 = baseChance × (1 + frictionGrudgeWeight × 거는 쪽→상대 앙금 강도/최대 강도). 근거가 없으면 (null, 0).
        /// </summary>
        internal static (Character self, float chance) Friction(World world, GameData data, Character a, Character b, float baseChance)
        {
            var p = data.Balance.Passive;
            Character self = Affinity(world, a, b) <= p.FrictionAffinityAtMost ? a
                : Affinity(world, b, a) <= p.FrictionAffinityAtMost ? b : null;
            if (self == null) return (null, 0f);
            var other = self == a ? b : a;
            float grudge = self.Motives.Find("grudge", other.Id)?.Intensity ?? 0f;
            return (self, baseChance * (1f + p.FrictionGrudgeWeight * grudge / Math.Max(1f, data.Balance.Motives.MaxIntensity)));
        }

        /// <summary>
        /// 함께 일하며 믿게 됨 (05 5.4): 자기→상대 호감이 trustMinAffinity 이상인 쪽만 상대에 대한 신뢰 +trustDelta
        /// (믿는 쪽 특성 배수). 오르는 쪽이 있으면 사실 하나를 남겨 원인으로 쓴다.
        /// </summary>
        void TrustFromWork(World world, Character a, Character b)
        {
            var ab = world.Relations.Get(a.Id, b.Id);
            var ba = world.Relations.Get(b.Id, a.Id);
            bool aTrusts = ab != null && ab.Affinity.Value >= _b.TrustMinAffinity;
            bool bTrusts = ba != null && ba.Affinity.Value >= _b.TrustMinAffinity;
            if (!aTrusts && !bTrusts) return;
            long now = world.Clock.Tick;
            var fact = world.Log.Record(now, LogType.StateChange, WorkedTogetherTrust, 1, new[] { a.Id, b.Id },
                textKey: "log.passive.worked_together_trust", textArgs: new[] { a.Name, b.Name });
            if (aTrusts) ab.AddTrust(fact.Id, _b.TrustDelta * TraitProduct(a), now);
            if (bTrusts) ba.AddTrust(fact.Id, _b.TrustDelta * TraitProduct(b), now);
        }

        public const string WorkedTogetherTrust = "WorkedTogetherTrust";

        float TraitProduct(Character c)
        {
            float m = 1f;
            foreach (var t in c.Traits)
                if (_b.TrustTraitMultipliers.TryGetValue(t, out var v)) m *= v;
            return m;
        }

        static float Affinity(World world, Character from, Character to) => world.Relations.Get(from.Id, to.Id)?.Affinity.Value ?? 0f;

        static float Trust(World world, Character from, Character to) => world.Relations.Get(from.Id, to.Id)?.Trust.Value ?? 0f;

        /// <summary>
        /// 협업 계수 (05 5.4 구현 2026-12-01, 13.5 효율): 1 + 같은 작업장에서 지금 함께 일하는 사람마다의 관계 몫, collaborationMin~Max로 제한.
        /// 몫: 서로 사이 나쁨 −, 호감 평균이 좋음 +, 신뢰 평균이 좋음 +, 화해 기억 +. 친해지면 일이 나아진다.
        /// </summary>
        public float CollaborationFactor(World world, Character c)
        {
            string place = WorkplaceOf(world, c);
            if (place == null) return 1f;
            float sum = 0f;
            foreach (var o in world.Characters.Present())
            {
                if (o.Id == c.Id || WorkplaceOf(world, o) != place) continue;
                sum += CollaborationShare(world, c, o);
            }
            return Math.Max(_b.CollaborationMin, Math.Min(_b.CollaborationMax, 1f + sum));
        }

        /// <summary>함께 일하는 한 사람 몫 (05 5.4 구현 2026-12-01).</summary>
        public float CollaborationShare(World world, Character c, Character o)
        {
            float ab = Affinity(world, c, o), ba = Affinity(world, o, c);
            float share = 0f;
            if (ab <= _b.CollaborationBadAffinityAtMost && ba <= _b.CollaborationBadAffinityAtMost) share -= _b.CollaborationBadPenalty;
            if ((ab + ba) / 2f >= _b.CollaborationGoodAffinityAtLeast) share += _b.CollaborationGoodBonus;
            if ((Trust(world, c, o) + Trust(world, o, c)) / 2f >= _b.CollaborationTrustAtLeast) share += _b.CollaborationTrustBonus;
            foreach (var m in c.Memories.About(o.Id))
                if (m.Type == _b.CollaborationReconciledMemory && m.EffectiveStrength > 0f) { share += _b.CollaborationReconciledBonus; break; }
            return share;
        }
    }
}
