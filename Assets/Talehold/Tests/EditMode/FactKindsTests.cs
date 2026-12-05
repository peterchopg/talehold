using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Talehold.Data;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>
    /// 알려진 사실 종류 표(17.4 검사기 1판, F1)가 낡지 않게 지킨다.
    /// 소스를 훑는 시험이다: Sim·Data의 Log.Record 셋째 인자의 문자열 리터럴이 표에 있어야 한다.
    /// 둘 곳을 check_rules.py가 아니라 여기로 고른 까닭: 표가 C#이라 그대로 비교할 수 있고, Command·RunPhase 이름은 타입에서 읽어 맞출 수 있다.
    /// </summary>
    public class FactKindsTests
    {
        static readonly string[] SourceDirs = { "Sim", "Data" };

        [Test]
        public void FactKinds_LogRecordLiterals_AreInTable()
        {
            var known = new HashSet<string>(FactKinds.Code, StringComparer.Ordinal);
            var missing = new List<string>();
            int calls = 0, literals = 0;
            foreach (var dir in SourceDirs)
            {
                string root = Path.Combine(Application.dataPath, "Talehold", dir);
                foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
                {
                    string text = File.ReadAllText(file);
                    foreach (var arg in LogRecordSubTypeArgs(text))
                    {
                        calls++;
                        var (lits, prefix) = Literals(arg);
                        foreach (var lit in lits)
                        {
                            literals++;
                            bool ok = prefix ? known.Any(k => k.StartsWith(lit, StringComparison.Ordinal) && k.Length > lit.Length) : known.Contains(lit);
                            if (!ok) missing.Add($"{Path.GetFileName(file)}: {(prefix ? lit + "…" : lit)}");
                        }
                    }
                }
            }
            Assert.Greater(calls, 50, "Log.Record 호출을 찾지 못했다. 소스 경로를 확인한다");
            Assert.Greater(literals, 40);
            CollectionAssert.IsEmpty(missing, "FactKinds.CodeBySystem에 없는 코드 사실 이름 (17.4 F1). 표에 더한다");
        }

        [Test]
        public void FactKinds_CommandAndPhaseNames_AreInTable()
        {
            var known = new HashSet<string>(FactKinds.Code, StringComparer.Ordinal);
            var sim = typeof(Talehold.Sim.Core.Command).Assembly;
            var bases = new[] { typeof(Talehold.Sim.Core.Command), typeof(Talehold.Sim.Combat.BattleCommand) };
            var names = sim.GetTypes()
                .Where(t => !t.IsAbstract && bases.Any(b => b.IsAssignableFrom(t)))
                .Select(t => t.Name.EndsWith("Command", StringComparison.Ordinal) ? t.Name.Substring(0, t.Name.Length - "Command".Length) : t.Name)
                .Concat(Enum.GetNames(typeof(Talehold.Sim.Run.RunPhase)))
                .OrderBy(n => n, StringComparer.Ordinal).ToList();
            Assert.Greater(names.Count, 20);
            CollectionAssert.IsEmpty(names.Where(n => !known.Contains(n)).ToList(), "명령·단계 사실 이름이 FactKinds에 없다 (17.4 F1)");
        }

        [Test]
        public void FactKinds_Known_UnionsDataSources()
        {
            var data = new GameData
            {
                Balance = new BalanceDef(),
                Interactions = { new InteractionDef { Id = "insult" } },
                Storylets = { new StoryletDef { Id = "my_story" } },
                Actions = { new ActionDef { Id = "logged_act", LogImportance = 2 }, new ActionDef { Id = "quiet_act", LogImportance = 0 } },
            };
            data.Balance.Log.Thresholds.Stress = new[] { 70f, 90f };
            data.Balance.Log.Thresholds.LoyaltyBelow = new[] { 30f };
            var known = FactKinds.Known(data);
            foreach (var n in new[] { "insult", "my_story", "logged_act", "Stress70", "Stress90", "LoyaltyBelow30", "WaveDefended", "Life", "SetPolicy" })
                Assert.IsTrue(known.Contains(n), n);
            Assert.IsFalse(known.Contains("quiet_act"), "사실을 남기지 않는 행동(logImportance 0)은 사실 종류가 아니다");
            Assert.IsFalse(known.Contains("Stress80"));
        }

        // ---------- 소스 훑기 ----------

        /// <summary>"Log.Record(" 호출마다 셋째 인자의 원문. 괄호·문자열을 세며 최상위 쉼표로 가른다.</summary>
        static IEnumerable<string> LogRecordSubTypeArgs(string text)
        {
            const string token = "Log.Record(";
            int at = 0;
            while ((at = text.IndexOf(token, at, StringComparison.Ordinal)) >= 0)
            {
                int i = at + token.Length, depth = 0;
                var args = new List<string>();
                var cur = new StringBuilder();
                for (; i < text.Length; i++)
                {
                    char ch = text[i];
                    if (ch == '"')
                    {
                        int end = i + 1;
                        while (end < text.Length && text[end] != '"') end += text[end] == '\\' ? 2 : 1;
                        cur.Append(text, i, end - i + 1);
                        i = end;
                        continue;
                    }
                    if (ch == '(' || ch == '[' || ch == '{') depth++;
                    else if (ch == ')' || ch == ']' || ch == '}')
                    {
                        if (depth == 0) break;
                        depth--;
                    }
                    else if (ch == ',' && depth == 0)
                    {
                        args.Add(cur.ToString());
                        cur.Clear();
                        if (args.Count == 3) break;
                        continue;
                    }
                    cur.Append(ch);
                }
                if (args.Count < 3 && cur.Length > 0) args.Add(cur.ToString());
                if (args.Count >= 3) yield return args[2].Trim();
                at = i;
            }
        }

        /// <summary>
        /// 인자 안의 문자열 리터럴. 삼항식이면 양쪽 모두. "X" + 무엇 꼴(이어 붙임)이면 앞부분 하나와 prefix = 참.
        /// 리터럴이 없으면(상수·변수) 빈 목록 — FactKinds에 손으로 적는다.
        /// </summary>
        static (List<string> lits, bool prefix) Literals(string arg)
        {
            var lits = new List<string>();
            bool concat = false;
            for (int i = 0; i < arg.Length; i++)
            {
                if (arg[i] == '"')
                {
                    int end = arg.IndexOf('"', i + 1);
                    if (end < 0) break;
                    lits.Add(arg.Substring(i + 1, end - i - 1));
                    string after = arg.Substring(end + 1).TrimStart();
                    if (after.StartsWith("+", StringComparison.Ordinal)) concat = true;
                    i = end;
                }
            }
            if (concat && lits.Count == 1) return (lits, true);
            return (lits, false);
        }
    }
}
