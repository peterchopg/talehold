using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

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
        readonly List<MoodFactorDef> _relationFactors;
        readonly List<MoodFactorDef> _workFactors;
        readonly Dictionary<string, JobDef> _jobs;

        public CharacterStateSystem(GameData data)
        {
            _b = data.Balance.State;
            _traits = data.Traits.ToDictionary(t => t.Id);
            _races = data.Races.ToDictionary(r => r.Id);

            // 욕구마다 조건형 요인을 기준값 오름차순(가장 심한 것 먼저)으로 둔다.
            _needFactors = new Dictionary<string, List<MoodFactorDef>>();
            foreach (var need in NeedIds.All)
                _needFactors[need] = data.MoodFactors.Where(f => f.Need == need).OrderBy(f => f.Below).ToList();
            _relationFactors = data.MoodFactors.Where(f => f.RelationLabels != null && f.RelationLabels.Count > 0).ToList();
            _workFactors = data.MoodFactors.Where(f => !string.IsNullOrEmpty(f.WorkInterest)).ToList();
            _jobs = data.Jobs.ToDictionary(j => j.Id);
        }

        public void Tick(World world)
        {
            long now = world.Clock.Tick;
            bool needsRunning = !world.Run.NeedsPaused; // 전투 중 욕구 정지 (02 2.8)
            foreach (var c in world.Characters.Present())
            {
                if (needsRunning) UpdateNeeds(c);
                UpdateFatigue(c);
                UpdateMood(world, c, now);
                UpdateStress(c, now);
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
                {
                    float sleepFactor = c.Activity == Activity.Sleeping && _b.SleepNeedDecayMultiplier.TryGetValue(need, out var sm) ? sm : 1f;
                    delta = -_b.NeedDecayPerHour[need] * DecayMultiplier(c, need) * sleepFactor / MinutesPerHour;
                }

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

        void UpdateMood(World world, Character c, long now)
        {
            c.MoodFactors.Expire(now);

            float multiplier = MoodMultiplier(c);
            UpdateRelationFactors(world, c, now, multiplier);
            UpdateWorkFactors(c, now, multiplier);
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

        /// <summary>
        /// 일 기분 요인 (03 3.8, 2026-11-30): 직무 행동(실행 장소가 작업장, 활동 Working)을 수행하는 동안
        /// 직무 기술의 관심도가 요인의 workInterest 이상이면 붙이고, 아니면 뗀다. 나르기·치료는 직무 행동이 아니다.
        /// </summary>
        void UpdateWorkFactors(Character c, long now, float multiplier)
        {
            if (_workFactors.Count == 0) return;
            int level = WorkInterestLevel(c);
            foreach (var f in _workFactors)
            {
                bool on = level >= InterestRank(f.WorkInterest);
                bool has = c.MoodFactors.Has(f.Id);
                if (on && !has) c.MoodFactors.Add(f, now, multiplier);
                else if (!on && has) c.MoodFactors.Remove(f.Id);
            }
        }

        /// <summary>지금 직무 행동 중이면 직무 기술의 관심도(0 없음·1 관심·2 열정), 아니면 −1.</summary>
        int WorkInterestLevel(Character c)
        {
            var a = c.Action;
            if (c.Activity != Activity.Working || c.Move.Moving || a == null || a.Completed || a.Def.Exec?.Place != ExecPlaces.Workplace) return -1;
            if (c.JobId == null || !_jobs.TryGetValue(c.JobId, out var job) || string.IsNullOrEmpty(job.Skill)) return -1;
            return (int)(c.Skill(job.Skill)?.Interest ?? InterestLevel.None);
        }

        static int InterestRank(string id) => id == "passion" ? (int)InterestLevel.Passion : id == "interest" ? (int)InterestLevel.Interest : int.MaxValue;

        /// <summary>
        /// 관계 기분 요인 (03 3.9, 2026-11-25): 자기→상대 라벨이 요인의 라벨 중 하나인, 지금 요새에 있는 상대 수가
        /// 범위 안이고 fromDay 이후면 붙이고, 벗어나면 뗀다. 수를 세기만 하므로 순회 순서는 결과에 영향이 없다.
        /// </summary>
        void UpdateRelationFactors(World world, Character c, long now, float multiplier)
        {
            if (_relationFactors.Count == 0) return;
            int day = world.Clock.Day;
            foreach (var f in _relationFactors)
            {
                int count = 0;
                foreach (var other in world.Characters.Present())
                {
                    if (other == c) continue;
                    string label = world.Relations.Get(c.Id, other.Id)?.Label;
                    if (label != null && f.RelationLabels.Contains(label)) count++;
                }
                bool on = day >= f.FromDay
                    && count >= (f.CountAtLeast ?? 0)
                    && count <= (f.CountAtMost ?? int.MaxValue);
                bool has = c.MoodFactors.Has(f.Id);
                if (on && !has) c.MoodFactors.Add(f, now, multiplier);
                else if (!on && has) c.MoodFactors.Remove(f.Id);
            }
        }

        /// <summary>스트레스 증가 계수 = 기본 − 의지 × 계수 (03 3.7 파생 값).</summary>
        public float StressCoefficient(Character c) => _b.StressCoefficientBase - c.Stats[StatId.Wil] * _b.StressCoefficientPerWill;

        /// <summary>기분 때문에 생기는 1분의 스트레스 변화 (03 3.9 공식, 끝값 자르기 전). 헤드리스 스트레스 예산도 쓴다 (18.4).</summary>
        public float MoodStressPerMinute(Character c)
        {
            if (c.Mood >= 0)
            {
                float recovery = -(_b.StressRecoveryBase + c.Mood * _b.StressRecoveryMoodRate);
                if (c.Activity == Activity.Sleeping) recovery *= _b.StressSleepRecoveryMultiplier;
                return recovery / MinutesPerHour;
            }
            return -c.Mood * _b.StressNegativeMoodRate * StressCoefficient(c) / MinutesPerHour;
        }

        void UpdateStress(Character c, long now)
        {
            if (c.Mood >= 0)
            {
                c.StressTrack.ChangeWithoutCause(MoodStressPerMinute(c), SourceType.None); // 시간이 지나 풀림 (12.6)
                return;
            }

            // 기분이 음수면 오른다. 오른 양을 음수 기분 요인들의 값 비율로 나눠 각 요인의 출처 사실에 적는다 (12.6).
            float delta = MoodStressPerMinute(c);
            float negativeSum = 0f;
            foreach (var f in c.MoodFactors.Items)
                if (f.Value < 0) negativeSum += f.Value;
            if (negativeSum >= 0f)
            {
                c.StressTrack.ChangeWithoutCause(delta, SourceType.Need);
                return;
            }
            foreach (var f in c.MoodFactors.Items)
            {
                if (f.Value >= 0) continue;
                float part = delta * (f.Value / negativeSum);
                if (f.Source.IsValid) c.StressTrack.Change(f.Source, part, now);
                else c.StressTrack.ChangeWithoutCause(part, SourceType.Need); // 욕구 결핍 등 출처 없는 요인
            }
        }

        static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
    }
}
