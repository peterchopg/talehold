// Unity의 Mono(MonoBleedingEdge)로 NUnit 테스트를 돌리는 아주 작은 실행기.
// NUnit 프레임워크 안의 NUnitTestAssemblyRunner만 쓴다(따로 받는 콘솔 러너 없음).
// 왜 Unity의 64비트 Mono인가: 런타임마다 float 계산의 끝자리가 달라 같은 시드도 결과가 갈린다(README "런타임").
//
// 인자: <테스트 dll> <결과 파일> [--filter 정규식] [--workers N]
// 결과 파일: 줄마다 "상태<TAB>전체 이름<TAB>메시지(줄바꿈은 \n)". fast.py가 읽는다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;
using NUnit.Framework.Api;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

namespace Talehold.Fastloop
{
    public static class MonoRunner
    {
        public static int Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.Error.WriteLine("인자: <테스트 dll> <결과 파일> [--filter 정규식] [--workers N]");
                return 2;
            }
            string assembly = Path.GetFullPath(args[0]);
            string outFile = Path.GetFullPath(args[1]);
            string filter = null;
            int workers = Environment.ProcessorCount;
            for (int i = 2; i < args.Length - 1; i++)
            {
                if (args[i] == "--filter") filter = args[i + 1];
                else if (args[i] == "--workers") workers = int.Parse(args[i + 1]);
            }

            var settings = new Dictionary<string, object>
            {
                ["NumberOfTestWorkers"] = workers,
                ["WorkDirectory"] = Path.GetDirectoryName(outFile),
            };
            var runner = new NUnitTestAssemblyRunner(new DefaultTestAssemblyBuilder());
            runner.Load(assembly, settings);
            if (runner.LoadedTest.RunState == RunState.NotRunnable)
            {
                Console.Error.WriteLine("테스트 어셈블리를 불러오지 못했다: " + runner.LoadedTest.Properties.Get("_SKIPREASON"));
                return 2;
            }

            ITestFilter f = TestFilter.Empty;
            if (!string.IsNullOrEmpty(filter))
                f = TestFilter.FromXml("<filter><test re=\"1\">" + SecurityElement.Escape(filter) + "</test></filter>");

            ITestResult result = runner.Run(TestListener.NULL, f);

            var lines = new List<string>();
            Collect(result, lines);
            File.WriteAllLines(outFile, lines, new UTF8Encoding(false));
            return 0;
        }

        static void Collect(ITestResult r, List<string> lines)
        {
            if (!r.Test.IsSuite)
            {
                string msg = (r.Message ?? "").Replace("\r", "").Replace("\n", "\\n").Replace("\t", " ");
                lines.Add(r.ResultState.Status + "\t" + r.Test.FullName + "\t" + msg);
                return;
            }
            foreach (var child in r.Children) Collect(child, lines);
        }
    }
}
