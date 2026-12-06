// Unity 껍데기(Assets/Talehold/Tools/Editor/HeadlessRunner.cs)를 dotnet 콘솔로 다시 쓴 것이다.
// 시뮬레이션은 Talehold.Sim.Run.HeadlessRun을 그대로 부른다. 여기에는 껍데기 일만 있다.
// 중복: 인자 해석, 시드 반복, runs.csv·summary.md 쓰기, facts.jsonl 한 줄(FactLine)과 Json 이스케이프.
// 더한 것: -data(데이터 폴더), -jobs(시드를 나란히). 시드 하나의 계산은 같다.
// HeadlessRunner.cs를 고치면 이 파일도 같이 고친다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Run;

namespace Talehold.Fastloop
{
    public static class Program
    {
        /// <summary>인자: -data 폴더(필수) · -seeds N · -days D · -bot idle|basic|builder|lever_all · -campaign ID|none · -out 폴더 · -facts 1 · -jobs N(이 판에만 있음, 기본 1). 기본값은 HeadlessRunner.Run과 같다.</summary>
        public static int Main(string[] args)
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false); // Unity는 Debug.Log로 낸다. 여기서는 한글이 깨지지 않게 UTF-8로.
            string dataDir = Arg(args, "-data");
            if (dataDir == null)
            {
                Console.Error.WriteLine("[Headless] -data <StreamingAssets/Data 폴더>가 필요하다");
                return 2;
            }
            int seeds = int.TryParse(Arg(args, "-seeds"), out var s) ? s : 20;
            int days = int.TryParse(Arg(args, "-days"), out var d) ? d : 90;
            string campaign = Arg(args, "-campaign") ?? "first_winter"; // 08 8.9 v2
            int jobs = int.TryParse(Arg(args, "-jobs"), out var j) ? j : 1;
            return Execute(dataDir, seeds, days, Arg(args, "-bot") ?? "idle", Arg(args, "-out"), campaign == "none" ? null : campaign, Arg(args, "-facts") == "1", jobs);
        }

        static int Execute(string dataDir, int seeds, int days, string botName, string outDir, string campaign, bool facts, int jobs)
        {
            var load = DataLoader.LoadAll(dataDir);
            if (!load.IsValid)
            {
                foreach (var e in load.Errors) Console.Error.WriteLine($"[Headless] {e}");
                Console.Error.WriteLine("[Headless] 데이터 오류로 헤드리스 런을 시작하지 않습니다 (08 8.6)");
                return 2;
            }

            outDir = outDir ?? Path.Combine("HeadlessResults", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(outDir);

            var watch = Stopwatch.StartNew();
            if (jobs > 1 && !facts)
            {
                // Unity 껍데기에 없는 것: 시드를 나란히 돌린다. 일꾼마다 데이터를 따로 읽어 공유 상태가 없다.
                // 시드 하나의 결과는 차례로 돌릴 때와 같고, 결과는 시드 순으로 모은다.
                var results = new RunMetrics[seeds];
                int nextSeed = 0;
                var threads = new List<System.Threading.Thread>();
                Exception error = null;
                for (int j = 0; j < Math.Min(jobs, seeds); j++)
                {
                    var t = new System.Threading.Thread(() =>
                    {
                        try
                        {
                            var mine = DataLoader.LoadAll(dataDir).Data;
                            int i;
                            while ((i = System.Threading.Interlocked.Increment(ref nextSeed)) <= seeds)
                            {
                                var m = HeadlessRun.Run(mine, (ulong)i, days, Bots.Create(botName, mine), HeadlessRun.DefaultMap, campaign, null);
                                results[i - 1] = m;
                                lock (results) Console.WriteLine($"[Headless] 시드 {i}/{seeds} 완료 · {m.FinalPhase} {m.EndDay}일 · 함락 웨이브 {m.FallWave} · 해시 {m.StateHash} · {watch.Elapsed.TotalSeconds:0.0}s");
                            }
                        }
                        catch (Exception e) { error = e; }
                    }, 64 * 1024 * 1024);
                    threads.Add(t);
                    t.Start();
                }
                foreach (var t in threads) t.Join();
                if (error != null) throw new InvalidOperationException("헤드리스 일꾼 실패", error);
                return Write(outDir, results.ToList(), seeds, days, watch);
            }

            var runs = new List<RunMetrics>();
            using var factsOut = facts ? new StreamWriter(Path.Combine(outDir, "facts.jsonl"), false, new System.Text.UTF8Encoding(false)) : null;
            if (factsOut != null) factsOut.WriteLine($"{{\"meta\":1,\"seeds\":{seeds},\"days\":{days},\"bot\":{Json(botName)},\"campaign\":{Json(campaign ?? "-")}}}");
            for (int i = 1; i <= seeds; i++)
            {
                int seed = i;
                Action<Talehold.Sim.Log.LogEntry> sink = factsOut == null ? null : e => factsOut.WriteLine(FactLine(load.Data, seed, e));
                var m = HeadlessRun.Run(load.Data, (ulong)i, days, Bots.Create(botName, load.Data), HeadlessRun.DefaultMap, campaign, sink);
                runs.Add(m);
                Console.WriteLine($"[Headless] 시드 {i}/{seeds} 완료 · {m.FinalPhase} {m.EndDay}일 · 함락 웨이브 {m.FallWave} · 해시 {m.StateHash} · {watch.Elapsed.TotalSeconds:0.0}s");
            }

            return Write(outDir, runs, seeds, days, watch);
        }

        static int Write(string outDir, List<RunMetrics> runs, int seeds, int days, Stopwatch watch)
        {
            File.WriteAllText(Path.Combine(outDir, "runs.csv"), HeadlessRun.Csv(runs));
            File.WriteAllText(Path.Combine(outDir, "summary.md"), HeadlessRun.Summary(runs));
            Console.WriteLine($"[Headless] {seeds}개 × {days}일 완료 ({watch.Elapsed.TotalSeconds:0.0}s): {Path.GetFullPath(outDir)}");
            return 0;
        }

        /// <summary>HeadlessRunner.FactLine과 같다 (18.5 사건 실측).</summary>
        static string FactLine(GameData data, int seed, Talehold.Sim.Log.LogEntry e)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("{\"s\":").Append(seed).Append(",\"id\":").Append(e.Id.Value).Append(",\"t\":").Append(e.Tick)
              .Append(",\"ty\":").Append(Json(e.Type.ToString())).Append(",\"st\":").Append(Json(e.SubType)).Append(",\"imp\":").Append(e.Importance)
              .Append(",\"a\":[").Append(string.Join(",", e.Actors.Select(a => a.Value))).Append("],\"c\":[")
              .Append(string.Join(",", e.Causes.Select(c => $"[{c.Entry.Value},{Json(c.Kind.ToString())}]"))).Append("]");
            string text = e.TextKey == null ? null : data.Strings.Get(e.TextKey, e.TextArgs ?? Array.Empty<string>());
            if (text != null) sb.Append(",\"tk\":").Append(Json(e.TextKey)).Append(",\"tx\":").Append(Json(text));
            return sb.Append('}').ToString();
        }

        /// <summary>HeadlessRunner.Json과 같다.</summary>
        static string Json(string s)
        {
            if (s == null) return "null";
            var sb = new System.Text.StringBuilder("\"");
            foreach (char ch in s)
            {
                if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch == '\n') sb.Append("\\n");
                else if (ch < ' ') sb.Append(' ');
                else sb.Append(ch);
            }
            return sb.Append('"').ToString();
        }

        static string Arg(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
