using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Run;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Talehold.Tools
{
    /// <summary>
    /// 헤드리스 러너 진입점 (08 8.9). 화면 없이 시드 N개 × D일을 돌려 runs.csv와 summary.md를 쓴다.
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.HeadlessRunner.Run -seeds 20 -days 90 -bot idle -quit
    /// </summary>
    public static class HeadlessRunner
    {
        [MenuItem("Talehold/Headless Run (시드 5 × 10일)")]
        public static void RunFromMenu() => Execute(5, 10, "idle", null, "first_winter");

        /// <summary>배치모드용. 인자: -seeds N · -days D · -bot idle|basic · -campaign ID|none (기본 first_winter) · -out 폴더 · -facts 1(사실 실측 facts.jsonl, 18.5).</summary>
        public static void Run()
        {
            int seeds = int.TryParse(Arg("-seeds"), out var s) ? s : 20;
            int days = int.TryParse(Arg("-days"), out var d) ? d : 90;
            string campaign = Arg("-campaign") ?? "first_winter"; // 08 8.9 v2
            Execute(seeds, days, Arg("-bot") ?? "idle", Arg("-out"), campaign == "none" ? null : campaign, Arg("-facts") == "1");
        }

        static void Execute(int seeds, int days, string botName, string outDir, string campaign, bool facts = false)
        {
            var load = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            if (!load.IsValid)
            {
                foreach (var e in load.Errors) Debug.LogError($"[Headless] {e}");
                throw new InvalidOperationException("데이터 오류로 헤드리스 런을 시작하지 않습니다 (08 8.6)");
            }

            outDir = outDir ?? Path.Combine("HeadlessResults", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(outDir);

            var runs = new List<RunMetrics>();
            var watch = Stopwatch.StartNew();
            using var factsOut = facts ? new StreamWriter(Path.Combine(outDir, "facts.jsonl"), false, new System.Text.UTF8Encoding(false)) : null;
            if (factsOut != null) factsOut.WriteLine($"{{\"meta\":1,\"seeds\":{seeds},\"days\":{days},\"bot\":{Json(botName)},\"campaign\":{Json(campaign ?? "-")}}}");
            for (int i = 1; i <= seeds; i++)
            {
                int seed = i;
                Action<Talehold.Sim.Log.LogEntry> sink = factsOut == null ? null : e => factsOut.WriteLine(FactLine(load.Data, seed, e));
                var m = HeadlessRun.Run(load.Data, (ulong)i, days, Bots.Create(botName, load.Data), HeadlessRun.DefaultMap, campaign, sink);
                runs.Add(m);
                Debug.Log($"[Headless] 시드 {i}/{seeds} 완료 · {m.FinalPhase} {m.EndDay}일 · 함락 웨이브 {m.FallWave} · 해시 {m.StateHash} · {watch.Elapsed.TotalSeconds:0.0}s");
            }

            File.WriteAllText(Path.Combine(outDir, "runs.csv"), HeadlessRun.Csv(runs));
            File.WriteAllText(Path.Combine(outDir, "summary.md"), HeadlessRun.Summary(runs));
            Debug.Log($"[Headless] {seeds}개 × {days}일 완료 ({watch.Elapsed.TotalSeconds:0.0}s): {Path.GetFullPath(outDir)}");
        }

        /// <summary>사실 한 줄 (18.5 사건 실측): 시드·ID·시각·종류·중요도·배우·원인(ID, 종류)·문장 키·문장.</summary>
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

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
