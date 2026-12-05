using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;

namespace Talehold.Sim.Social
{
    /// <summary>
    /// 함께 먹는 자리 (05 5.4, 2026-12-05): 같은 가구(식탁)의 자리에서 나중에 온 사람이 먹기 시작한 틱에, 이미 그 가구에서
    /// 먹고 있는 사람마다(ID 순) Social 스트림 한 번으로 밥상머리 이야기·마찰·없음을 정한다. 걷거나 묶지 않는다.
    /// 부르는 곳은 행동 진행(08 8.4 단계 4)의 도착 처리(LifeActionSystem)다.
    /// </summary>
    public sealed class MealCompany
    {
        readonly GameData _data;
        readonly PassiveBalance _b;
        readonly InteractionSystem _interactions;
        readonly InteractionDef _talk, _friction;
        readonly HashSet<Activity> _activities;
        readonly List<Character> _others = new List<Character>();

        public MealCompany(GameData data, InteractionSystem interactions)
        {
            _data = data;
            _b = data.Balance.Passive;
            _interactions = interactions;
            _talk = _b.MealTalkInteraction != null ? data.Interaction(_b.MealTalkInteraction) : null;
            _friction = data.Interaction(InteractionIds.Friction);
            _activities = new HashSet<Activity>((_b.MealActivities ?? new List<string>()).Select(AI.LifeActionSystem.ParseActivity));
        }

        /// <summary>
        /// c가 seat에서 방금 수행을 시작했다. 먹는 중이고 그 가구에 먹고 있는 다른 사람이 있으면 쌍마다 판정한다.
        /// </summary>
        public void OnSeated(World world, Character c, Seat seat)
        {
            if (_talk == null || seat == null || seat.FurnitureIndex < 0 || world.Map == null || !Eating(c, seat)) return;
            _others.Clear();
            foreach (var s in world.Map.Seats.All)
            {
                if (s == seat || s.FurnitureIndex != seat.FurnitureIndex || !s.Occupant.HasValue) continue;
                var o = world.Characters.Get(s.Occupant.Value);
                if (o != null && o != c && Eating(o, s)) _others.Add(o);
            }
            if (_others.Count == 0) return;
            _others.Sort((x, y) => x.Id.Value.CompareTo(y.Id.Value));

            var cause = FacilityFact(world, seat.Place);
            var rng = world.Rng[RngStream.Social];
            int cap = _data.Balance.Interactions.DailyPairCap;
            foreach (var o in _others)
            {
                if (world.Interactions.Today(c.Id, o.Id) >= cap) continue;
                var (talk, friction) = Chances(world, c, o);
                if (talk <= 0f && friction <= 0f) continue;
                double r = rng.NextDouble();
                if (r < talk)
                    _interactions.ApplyOutcome(world, c, o, _talk, success: true, trigger: cause);
                else if (r < talk + friction)
                {
                    var self = FrictionStarter(world, c, o);
                    _interactions.ApplyOutcome(world, self, self == c ? o : c, _friction, success: true, trigger: cause);
                }
            }
            _others.Clear();
        }

        /// <summary>먹는 중: 활동 중이고 걷지 않으며, 그 자리를 쥔 행동을 수행하고 있고, 활동이 mealActivities 가운데 하나.</summary>
        bool Eating(Character c, Seat s)
        {
            var a = c.Action;
            return c.Status == CharacterStatus.Active && !c.Move.Moving && _activities.Contains(c.Activity)
                   && a != null && !a.Completed && a.Performing && a.Seat?.Seat == s;
        }

        /// <summary>
        /// 이야기·마찰 확률 (05 5.4 함께 먹는 자리). 이야기 = mealTalkChance × (1 + chatAffinityWeight × 평균 호감/100), 쿨다운 중이면 0.
        /// 마찰 = 근거(한쪽 호감 ≤ frictionAffinityAtMost)가 있을 때만 mealFrictionChance × 앙금 계수. 합이 1을 넘으면 비례로 줄인다.
        /// </summary>
        public (float talk, float friction) Chances(World world, Character a, Character b)
        {
            if (_talk == null) return (0f, 0f);
            float ab = Affinity(world, a, b), ba = Affinity(world, b, a);
            float talk = Math.Max(0f, _b.MealTalkChance * (1f + _b.ChatAffinityWeight * (ab + ba) / 2f / 100f));
            long last = world.Interactions.LastTick(a.Id, b.Id, _talk.Id);
            if (last != long.MinValue && world.Clock.Tick - last < (long)(_talk.CooldownHours * SimClock.MinutesPerHour)) talk = 0f;

            float friction = 0f;
            var self = FrictionStarter(world, a, b);
            if (self != null)
            {
                var other = self == a ? b : a;
                float grudge = self.Motives.Find("grudge", other.Id)?.Intensity ?? 0f;
                friction = _b.MealFrictionChance * (1f + _b.FrictionGrudgeWeight * grudge / Math.Max(1f, _data.Balance.Motives.MaxIntensity));
            }
            float sum = talk + friction;
            if (sum > 1f) { talk /= sum; friction /= sum; }
            return (talk, friction);
        }

        /// <summary>상대 호감이 frictionAffinityAtMost 이하인 쪽(ID가 작은 쪽 먼저). 없으면 null.</summary>
        Character FrictionStarter(World world, Character a, Character b)
        {
            var (lo, hi) = a.Id.Value < b.Id.Value ? (a, b) : (b, a);
            if (Affinity(world, lo, hi) <= _b.FrictionAffinityAtMost) return lo;
            if (Affinity(world, hi, lo) <= _b.FrictionAffinityAtMost) return hi;
            return null;
        }

        /// <summary>그 장소 시설의 가장 최근 시설 사실(지음·강화·옮김·수요 성장)이 기록에 남아 있으면 그 ID. 없으면 null.</summary>
        public static EntryId? FacilityFact(World world, string place)
        {
            var e = place == null ? null : world.Map?.Facilities?.Find(place);
            if (e == null || !e.LastChangeFact.IsValid || world.Log.Get(e.LastChangeFact) == null) return null;
            return e.LastChangeFact;
        }

        static float Affinity(World world, Character from, Character to) => world.Relations.Get(from.Id, to.Id)?.Affinity.Value ?? 0f;
    }
}
