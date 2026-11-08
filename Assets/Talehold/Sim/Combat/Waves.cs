using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Combat
{
    /// <summary>웨이브의 적 하나: 적 정의와 진입 접근로.</summary>
    public readonly struct WaveUnit
    {
        public readonly string Enemy;
        public readonly string Approach;
        public readonly bool Fixed;

        public WaveUnit(string enemy, string approach, bool isFixed)
        {
            Enemy = enemy;
            Approach = approach;
            Fixed = isFixed;
        }
    }

    /// <summary>런 시작 때 정한 웨이브 하나의 구성 (06 6.9 구현 규칙).</summary>
    public sealed class WavePlan
    {
        public WaveDef Def { get; }
        public long Tick { get; }
        /// <summary>뽑은 방향(순서 있음). 첫째가 주 공격 방향.</summary>
        public IReadOnlyList<string> Approaches { get; }
        public string MainApproach => Approaches[0];
        public IReadOnlyList<WaveUnit> Units { get; }
        public bool Fought { get; internal set; }

        internal WavePlan(WaveDef def, long tick, List<string> approaches, List<WaveUnit> units)
        {
            Def = def;
            Tick = tick;
            Approaches = approaches;
            Units = units;
        }
    }

    /// <summary>정찰 보고서 (06 6.4 구현 규칙). 보고된 값은 틀릴 수 있다.</summary>
    public sealed class ScoutReport
    {
        public string Wave { get; internal set; }
        public CharacterId Scout { get; internal set; }
        public float Accuracy { get; internal set; }
        public string MainApproach { get; internal set; }
        public int Size { get; internal set; }
        /// <summary>특수 적 ID → 있다고 보고했나 (데이터 순서).</summary>
        public SortedDictionary<string, bool> Specials { get; } = new SortedDictionary<string, bool>(StringComparer.Ordinal);
        /// <summary>high · medium · low.</summary>
        public string Certainty { get; internal set; }
    }

    public static class Waves
    {
        public static long TickOf(int day, int hour) => (long)(day - 1) * SimClock.MinutesPerDay + hour * SimClock.MinutesPerHour;

        /// <summary>캠페인의 모든 웨이브 구성을 웨이브 순서대로 Combat 스트림으로 정한다.</summary>
        public static List<WavePlan> Roll(GameData data, CampaignDef campaign, Pcg32 rng)
        {
            var plans = new List<WavePlan>();
            var b = data.Balance.Battle.Waves;
            foreach (var w in campaign.Waves)
            {
                var variant = Weighted(w.Variants, v => v.Weight, rng);

                var pool = variant.Approaches.Distinct().ToList();
                var approaches = new List<string>();
                for (int i = 0; i < w.Directions && pool.Count > 0; i++)
                {
                    int k = rng.NextInt(pool.Count);
                    approaches.Add(pool[k]);
                    pool.RemoveAt(k);
                }

                var units = new List<WaveUnit>();
                float budget = w.Budget;
                foreach (var kv in w.Fixed.OrderBy(k => k.Key, StringComparer.Ordinal))
                    for (int i = 0; i < kv.Value; i++)
                    {
                        units.Add(new WaveUnit(kv.Key, approaches[0], true));
                        budget -= data.Enemy(kv.Key).Cost;
                    }

                var kinds = variant.Units.OrderBy(k => k.Key, StringComparer.Ordinal).ToList();
                float cheapest = kinds.Min(k => data.Enemy(k.Key).Cost);
                while (budget >= cheapest)
                {
                    var pick = Weighted(kinds, k => k.Value, rng).Key;
                    if (data.Enemy(pick).Cost > budget)
                        pick = kinds.Where(k => data.Enemy(k.Key).Cost <= budget).OrderBy(k => data.Enemy(k.Key).Cost).ThenBy(k => k.Key, StringComparer.Ordinal).First().Key;
                    budget -= data.Enemy(pick).Cost;
                    string dir = approaches[0];
                    if (approaches.Count > 1 && rng.NextDouble() >= b.MainShare) dir = approaches[1 + rng.NextInt(approaches.Count - 1)];
                    units.Add(new WaveUnit(pick, dir, false));
                }
                plans.Add(new WavePlan(w, TickOf(w.Day, w.Hour), approaches, units));
            }
            return plans;
        }

        static T Weighted<T>(IReadOnlyList<T> items, Func<T, float> weight, Pcg32 rng)
        {
            float total = 0f;
            foreach (var i in items) total += weight(i);
            double r = rng.NextDouble() * total;
            foreach (var i in items)
            {
                r -= weight(i);
                if (r < 0) return i;
            }
            return items[items.Count - 1];
        }

        /// <summary>정확도 = clamp(0.3 + max(사격, 지휘) × 0.06 + 민첩 × 0.01, 0.3, 0.95).</summary>
        public static float Accuracy(Character c, GameData data)
        {
            var s = data.Balance.Battle.Scouting;
            int skill = 0;
            foreach (var id in s.Skills) skill = Math.Max(skill, c.Skill(id)?.Level ?? 0);
            return Math.Clamp(s.Base + skill * s.PerSkill + c.Stats[StatId.Agi] * s.PerAgi, s.Min, s.Max);
        }

        /// <summary>보고 판정: 방향 → 규모 → 특수 유닛(데이터 순서). Combat 스트림.</summary>
        public static ScoutReport Report(WavePlan wave, Character scout, GameData data, IReadOnlyList<string> mapApproaches, Pcg32 rng)
        {
            var s = data.Balance.Battle.Scouting;
            float acc = Accuracy(scout, data);
            var report = new ScoutReport { Wave = wave.Def.Id, Scout = scout.Id, Accuracy = acc };

            if (rng.Chance(acc)) report.MainApproach = wave.MainApproach;
            else
            {
                var others = mapApproaches.Where(a => a != wave.MainApproach).ToList();
                report.MainApproach = others.Count == 0 ? wave.MainApproach : others[rng.NextInt(others.Count)];
            }

            float spread = (1f - acc) * s.SizeSpread;
            double u = (rng.NextDouble() * 2.0 - 1.0) * spread;
            report.Size = (int)Math.Round(wave.Units.Count * (1.0 + u), MidpointRounding.AwayFromZero);

            foreach (var e in data.Enemies.Where(e => e.Special))
            {
                bool truth = wave.Units.Any(x => x.Enemy == e.Id);
                report.Specials[e.Id] = rng.Chance(acc) ? truth : !truth;
            }
            report.Certainty = acc >= s.High ? "high" : acc >= s.Medium ? "medium" : "low";
            return report;
        }
    }

    /// <summary>
    /// 웨이브 일정 (06 6.4·6.9 구현 규칙, 틱 10 상태 전환 단계에서 배치 시스템보다 먼저):
    /// 다음 웨이브 시각, 정찰 출발·귀환과 보고.
    /// </summary>
    public sealed class WaveScheduleSystem : ITickSystem
    {
        readonly GameData _data;
        public WaveScheduleSystem(GameData data) => _data = data;

        public void Tick(World world)
        {
            if (world.Waves.Count == 0) return;
            var next = world.Waves.FirstOrDefault(w => !w.Fought);
            if (world.Run.Phase == RunPhase.Life) world.Run.NextWaveTick = next?.Tick;
            if (next == null) return;

            var s = _data.Balance.Battle.Scouting;
            long now = world.Clock.Tick;
            long depart = Waves.TickOf(next.Def.Day - s.DepartDays, s.DepartHour);
            long back = Waves.TickOf(next.Def.Day - s.ReturnDays, s.ReturnHour);
            if (now == depart) Depart(world);
            else if (now == back) Return(world, next);
        }

        List<Character> Scouts(World world, CharacterStatus status) => world.Characters.All
            .Where(c => c.Status == status && c.JobId != null && (_data.Job(c.JobId)?.Scouting ?? false))
            .OrderBy(c => c.Id.Value).ToList();

        void Depart(World world)
        {
            foreach (var c in Scouts(world, CharacterStatus.Active))
            {
                c.Status = CharacterStatus.Away;
                world.Log.Record(world.Clock.Tick, LogType.StateChange, "ScoutDepart", 2, new[] { c.Id }, textKey: "log.scout.depart", textArgs: c.Name);
            }
        }

        void Return(World world, WavePlan wave)
        {
            var back = Scouts(world, CharacterStatus.Away);
            if (back.Count == 0) return;
            var gate = world.Map.Def.Zones.Find(z => z.Kind == ZoneKinds.Gate);
            var a = _data.Balance.Battle.Aftermath;
            var rng = world.Rng[RngStream.Combat];
            var returned = new List<Character>();
            foreach (var c in back)
            {
                // 정찰의 위험 (06 6.4): 실종 3% → 아니면 경상 10%, 정확도 0.8 이상이면 절반
                float half = Waves.Accuracy(c, _data) >= _data.Balance.Battle.Scouting.High ? 0.5f : 1f;
                if (rng.Chance(a.ScoutMissing * half))
                {
                    c.Status = CharacterStatus.Active; // Kill이 Dead로 바꾼다
                    Aftermath.Kill(world, _data, c, "ScoutMissing");
                    continue;
                }
                c.Status = CharacterStatus.Active;
                if (gate?.Fallback != null) c.Position = Tile.From(gate.Fallback);
                if (rng.Chance(a.ScoutInjury * half)) Aftermath.Injure(world, _data, c, InjuryLevel.Light);
                returned.Add(c);
            }
            if (returned.Count == 0) return;
            var best = returned.OrderByDescending(c => Waves.Accuracy(c, _data)).ThenBy(c => c.Id.Value).First();
            var approaches = world.Map.Def.Approaches.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            world.Reports[wave.Def.Id] = Waves.Report(wave, best, _data, approaches, world.Rng[RngStream.Combat]);
            world.Log.Record(world.Clock.Tick, LogType.Outcome, "ScoutReport", 3, new[] { best.Id }, textKey: "log.scout.report", textArgs: best.Name);
        }
    }
}
