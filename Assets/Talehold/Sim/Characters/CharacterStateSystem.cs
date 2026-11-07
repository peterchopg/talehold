using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;

namespace Talehold.Sim.Characters
{
    /// <summary>
    /// 틱 3단계(상태 감쇠, 08 8.4). 캐릭터마다 욕구 → 피로 → 기분 요인 → 스트레스 순서로 1분치를 갱신한다.
    /// 수치는 balance.json의 state 블록과 moodFactors.json (03 3.9).
    /// </summary>
    public sealed class CharacterStateSystem : ITickSystem
    {
        const float MinutesPerHour = SimClock.MinutesPerHour;

        readonly StateBalance _b;
        readonly Dictionary<string, TraitDef> _traits;
        readonly Dictionary<string, RaceDef> _races;
        readonly Dictionary<string, List<MoodFactorDef>> _needFactors;

        public CharacterStateSystem(GameData data)
        {
            _b = data.Balance.State;
            _traits = data.Traits.ToDictionary(t => t.Id);
            _races = data.Races.ToDictionary(r => r.Id);

            // 욕구마다 조건형 요인을 기준값 오름차순(가장 심한 것 먼저)으로 둔다.
            _needFactors = new Dictionary<string, List<MoodFactorDef>>();
            foreach (var need in NeedIds.All)
                _needFactors[need] = data.MoodFactors.Where(f => f.Need == need).OrderBy(f => f.Below).ToList();
        }

        public void Tick(World world)
        {
            long now = world.Clock.Tick;
            bool needsRunning = !world.Run.NeedsPaused; // 전투 중 욕구 정지 (02 2.8)
            foreach (var c in world.Characters.Present())
            {
                if (needsRunning) UpdateNeeds(c);
                UpdateFatigue(c);
                UpdateMood(c, now);
                UpdateStress(c);
            }
        }

        public float MoodMultiplier(Character c) => _races.TryGetValue(c.RaceId, out var r) ? r.MoodFactorMultiplier : 1f;

        void UpdateNeeds(Character c)
        {
            for (int i = 0; i < NeedIds.All.Count; i++)
            {
                string need = NeedIds.All[i];
                float delta;
                if (need == NeedIds.Sleep && c.Activity == Activity.Sleeping)
                    delta = _b.SleepRestorePerHour / MinutesPerHour;
                else if (need == NeedIds.Recreation && c.Activity == Activity.Resting)
                    delta = _b.RecreationRestorePerHour / MinutesPerHour;
                else
                    delta = -_b.NeedDecayPerHour[need] * DecayMultiplier(c, need) / MinutesPerHour;

                c.Needs[i] = Clamp(c.Needs[i] + delta, 0f, Character.NeedMax);
            }
        }

        float DecayMultiplier(Character c, string need)
        {
            float m = 1f;
            foreach (var t in c.Traits)
                if (_traits.TryGetValue(t, out var def) && def.NeedDecay.TryGetValue(need, out var v))
                    m *= v;
            return m;
        }

        void UpdateFatigue(Character c)
        {
            float perHour;
            switch (c.Activity)
            {
                case Activity.Working:
                case Activity.Training:
                case Activity.Battle:
                    perHour = _b.FatigueWorkPerHour;
                    break;
                case Activity.Resting:
                    perHour = _b.FatigueRestPerHour;
                    break;
                case Activity.Sleeping:
                    perHour = _b.FatigueSleepPerHour;
                    break;
                default:
                    perHour = 0f;
                    break;
            }
            c.Fatigue = Clamp(c.Fatigue + perHour / MinutesPerHour, 0f, 100f);
        }

        void UpdateMood(Character c, long now)
        {
            c.MoodFactors.Expire(now);

            float multiplier = MoodMultiplier(c);
            foreach (var need in NeedIds.All)
            {
                var factors = _needFactors[need];
                MoodFactorDef worst = null;
                float value = c.Need(need);
                foreach (var f in factors)
                    if (value < f.Below) { worst = f; break; }

                foreach (var f in factors)
                    if (f != worst && c.MoodFactors.Has(f.Id)) c.MoodFactors.Remove(f.Id);
                if (worst != null && !c.MoodFactors.Has(worst.Id)) c.MoodFactors.Add(worst, now, multiplier);
            }

            c.Mood = c.MoodFactors.Total(_b.MoodMin, _b.MoodMax);
        }

        /// <summary>스트레스 증가 계수 = 기본 − 의지 × 계수 (03 3.7 파생 값).</summary>
        public float StressCoefficient(Character c) => _b.StressCoefficientBase - c.Stats[StatId.Wil] * _b.StressCoefficientPerWill;

        void UpdateStress(Character c)
        {
            float perHour;
            if (c.Mood < 0)
            {
                perHour = -c.Mood * _b.StressNegativeMoodRate * StressCoefficient(c);
            }
            else
            {
                perHour = -(_b.StressRecoveryBase + c.Mood * _b.StressRecoveryMoodRate);
                if (c.Activity == Activity.Sleeping) perHour *= _b.StressSleepRecoveryMultiplier;
            }
            c.Stress = Clamp(c.Stress + perHour / MinutesPerHour, 0f, 100f);
        }

        static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
    }
}
