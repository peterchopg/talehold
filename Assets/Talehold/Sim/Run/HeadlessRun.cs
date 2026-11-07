using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Run
{
    /// <summary>성주 대신 Command를 보내는 봇 (08 8.9). View와 같은 경로(World.Enqueue)만 쓴다.</summary>
    public interface IBot
    {
        string Name { get; }
        /// <summary>매 틱 시작 전에 불린다. 판단 시각(06:00, 경보)인지는 봇이 본다.</summary>
        void BeforeTick(World world);
    }

    /// <summary>방치: 아무 Command도 보내지 않는다. 하한선.</summary>
    public sealed class IdleBot : IBot
    {
        public string Name => "idle";
        public void BeforeTick(World world) { }
    }

    /// <summary>
    /// 기본 봇 (08 8.9 basic). 규칙에 필요한 Command(AssignJob 등)가 생길 때마다 규칙을 켠다.
    /// v1에는 보낼 수 있는 규칙 Command가 없어 idle과 같다.
    /// </summary>
    public sealed class BasicBot : IBot
    {
        public string Name => "basic";
        public void BeforeTick(World world) { }
    }

    public static class Bots
    {
        public static IBot Create(string name)
        {
            switch (name)
            {
                case "idle": return new IdleBot();
                case "basic": return new BasicBot();
                default: throw new ArgumentException($"알 수 없는 봇 '{name}' (idle, basic)", nameof(name));
            }
        }
    }

    /// <summary>시드 하나의 결과 (08 8.9 v1 지표).</summary>
    public sealed class RunMetrics
    {
        public ulong Seed;
        public int Days;
        public string Bot;
        public string FinalPhase;
        public string StateHash;
        public int Residents;
        /// <summary>행동 ID → 주민·분 합. "-"는 행동 없음. 키 서수 순.</summary>
        public SortedDictionary<string, long> ActionMinutes = new SortedDictionary<string, long>(StringComparer.Ordinal);
        /// <summary>욕구별(NeedIds 순서) 위급 상태였던 주민·분.</summary>
        public long[] CriticalNeedMinutes = new long[NeedIds.All.Count];
        public double StressAverage;
        public float StressMax;
        public SortedDictionary<string, int> FactsByType = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public int ImportantFacts;
        public SortedDictionary<string, int> Decisions = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public int ThresholdFacts;

        public double ImportantPerDay => Days == 0 ? 0 : (double)ImportantFacts / Days;

        public double ActionShare(string action)
        {
            long total = ActionMinutes.Values.Sum();
            return total == 0 ? 0 : ActionMinutes.TryGetValue(action, out var m) ? (double)m / total : 0;
        }
    }

    /// <summary>
    /// 헤드리스 러너 핵심 (08 8.9). 화면 없이 새 런을 생활 단계로 시작해 D일 돌리고 지표를 모은다.
    /// 순수 C#이라 EditMode 테스트(골든 시드)와 에디터 진입점이 같은 코드를 쓴다.
    /// </summary>
    public static class HeadlessRun
    {
        public const string DefaultMap = "first_winter";

        public static World Create(GameData data, ulong seed, string mapId = DefaultMap) =>
            NewRun.Create(data, seed, mapId, RunPhase.Life);

        public static RunMetrics Run(GameData data, ulong seed, int days, IBot bot, string mapId = DefaultMap)
        {
            var world = Create(data, seed, mapId);
            var m = new RunMetrics { Seed = seed, Days = days, Bot = bot.Name, Residents = world.Characters.All.Count };

            world.Events.Subscribe(batch =>
            {
                foreach (var e in batch.OfType<FactRecorded>().Select(f => f.Entry))
                {
                    Increment(m.FactsByType, e.Type.ToString());
                    if (e.Importance >= 3) m.ImportantFacts++;
                    if (e.Type == LogType.Decision) Increment(m.Decisions, e.SubType);
                    if (e.Type == LogType.Threshold) m.ThresholdFacts++;
                }
            });

            float critical = data.Balance.State.CriticalNeedBelow;
            double stressSum = 0;
            long stressSamples = 0;
            long ticks = (long)days * SimClock.MinutesPerDay;
            for (long t = 0; t < ticks; t++)
            {
                bot.BeforeTick(world);
                world.Tick();

                foreach (var c in world.Characters.Present())
                {
                    if (c.Status != CharacterStatus.Active) continue;
                    string action = c.Action == null || c.Action.Completed ? "-" : c.Action.Def.Id;
                    m.ActionMinutes[action] = (m.ActionMinutes.TryGetValue(action, out var v) ? v : 0) + 1;
                    for (int i = 0; i < c.Needs.Length; i++)
                        if (c.Needs[i] < critical) m.CriticalNeedMinutes[i]++;
                    stressSum += c.Stress;
                    stressSamples++;
                    if (c.Stress > m.StressMax) m.StressMax = c.Stress;
                }
            }

            m.StressAverage = stressSamples == 0 ? 0 : stressSum / stressSamples;
            m.FinalPhase = world.Run.Phase.ToString();
            m.StateHash = StateHasher.HashText(world);
            return m;
        }

        static void Increment(SortedDictionary<string, int> d, string key) => d[key] = (d.TryGetValue(key, out var v) ? v : 0) + 1;

        // ---------- 출력 (08 8.9) ----------

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>runs.csv. 행동·사실 열은 모든 런에 나온 키의 합집합(서수 순).</summary>
        public static string Csv(IReadOnlyList<RunMetrics> runs)
        {
            var actions = runs.SelectMany(r => r.ActionMinutes.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
            var facts = runs.SelectMany(r => r.FactsByType.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
            var decisions = runs.SelectMany(r => r.Decisions.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();

            var sb = new StringBuilder();
            var header = new List<string> { "seed", "bot", "days", "residents", "final_phase", "state_hash", "stress_avg", "stress_max", "important_per_day", "threshold_facts" };
            header.AddRange(NeedIds.All.Select(n => "critical_min_" + n));
            header.AddRange(actions.Select(a => "share_" + a));
            header.AddRange(facts.Select(f => "facts_" + f));
            header.AddRange(decisions.Select(d => "decision_" + d));
            sb.Append(string.Join(",", header)).Append('\n');

            foreach (var r in runs)
            {
                var row = new List<string>
                {
                    r.Seed.ToString(Inv), r.Bot, r.Days.ToString(Inv), r.Residents.ToString(Inv), r.FinalPhase, r.StateHash,
                    r.StressAverage.ToString("0.###", Inv), r.StressMax.ToString("0.###", Inv), r.ImportantPerDay.ToString("0.###", Inv),
                    r.ThresholdFacts.ToString(Inv),
                };
                row.AddRange(r.CriticalNeedMinutes.Select(v => v.ToString(Inv)));
                row.AddRange(actions.Select(a => r.ActionShare(a).ToString("0.####", Inv)));
                row.AddRange(facts.Select(f => (r.FactsByType.TryGetValue(f, out var v) ? v : 0).ToString(Inv)));
                row.AddRange(decisions.Select(d => (r.Decisions.TryGetValue(d, out var v) ? v : 0).ToString(Inv)));
                sb.Append(string.Join(",", row)).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>summary.md: 지표별 평균·중앙값·최소·최대.</summary>
        public static string Summary(IReadOnlyList<RunMetrics> runs)
        {
            var sb = new StringBuilder();
            sb.Append("# 헤드리스 결과\n\n");
            if (runs.Count == 0) return sb.Append("런 없음\n").ToString();
            sb.Append($"- 시드 {runs.Count}개 ({runs.Min(r => r.Seed)}~{runs.Max(r => r.Seed)}) · {runs[0].Days}일 · 봇 `{runs[0].Bot}` · 주민 {runs[0].Residents}명\n\n");

            sb.Append("| 지표 | 평균 | 중앙값 | 최소 | 최대 |\n|------|------|--------|------|------|\n");
            void Row(string name, Func<RunMetrics, double> f)
            {
                var v = runs.Select(f).OrderBy(x => x).ToList();
                double median = v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
                sb.Append($"| {name} | {v.Average().ToString("0.###", Inv)} | {median.ToString("0.###", Inv)} | {v[0].ToString("0.###", Inv)} | {v[v.Count - 1].ToString("0.###", Inv)} |\n");
            }

            Row("평균 스트레스", r => r.StressAverage);
            Row("최대 스트레스", r => r.StressMax);
            Row("하루 중요도 3+ 사실", r => r.ImportantPerDay);
            Row("임계 사실", r => r.ThresholdFacts);
            for (int i = 0; i < NeedIds.All.Count; i++)
            {
                int idx = i;
                Row($"위급 {NeedIds.All[i]} (주민·분/일)", r => (double)r.CriticalNeedMinutes[idx] / Math.Max(1, r.Days));
            }
            foreach (var d in runs.SelectMany(r => r.Decisions.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal))
                Row($"결정 {d}", r => r.Decisions.TryGetValue(d, out var v) ? v : 0);

            sb.Append("\n## 행동별 시간 비율\n\n| 행동 | 평균 | 최소 | 최대 |\n|------|------|------|------|\n");
            foreach (var a in runs.SelectMany(r => r.ActionMinutes.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal))
            {
                var v = runs.Select(r => r.ActionShare(a)).ToList();
                sb.Append($"| {a} | {v.Average():P1} | {v.Min():P1} | {v.Max():P1} |\n");
            }

            var hashes = runs.Select(r => r.StateHash).Distinct().Count();
            sb.Append($"\n- 상태 해시 {hashes}종 (시드마다 달라야 정상)\n");
            return sb.ToString();
        }
    }
}
