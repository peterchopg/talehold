using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Talehold.Tools
{
    /// <summary>
    /// 제출용 Windows 빌드 (10.5). 빌드 설정(File > Build Profiles)에 켜 둔 장면을 그 순서로 담는다. 0번이 시작 장면이다.
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.BuildTools.BuildWindows -buildOut 폴더 [-buildDev 1] [-buildScenes "a.unity;b.unity"] -quit
    /// 결과: 폴더/Talehold.exe 와 폴더/build-report.txt. 실패하면 끝 코드 1.
    /// 도우미: python Tools/agent/unity.py build
    /// </summary>
    public static class BuildTools
    {
        public const string ExeName = "Talehold.exe";
        public const string DefaultDir = "Builds/Talehold";
        public const string ReportName = "build-report.txt";

        [MenuItem("Talehold/빌드/Windows 빌드 (Builds/Talehold)")]
        public static void BuildWindowsFromMenu() => Build(DefaultDir, false, null);

        /// <summary>배치모드용. 인자: -buildOut 폴더 (기본 Builds/Talehold) · -buildDev 1 (개발 빌드) · -buildScenes 경로;경로 (기본: 빌드 설정에 켜 둔 장면).</summary>
        public static void BuildWindows()
        {
            string scenes = Arg("-buildScenes");
            bool ok = Build(Arg("-buildOut") ?? DefaultDir, Arg("-buildDev") == "1",
                string.IsNullOrEmpty(scenes) ? null : scenes.Split(';').Where(s => s.Length > 0).ToArray());
            if (!ok) EditorApplication.Exit(1);
        }

        static bool Build(string dir, bool development, string[] scenes)
        {
            scenes = scenes ?? EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0)
            {
                Debug.LogError("[Build] 담을 장면이 없다. 빌드 설정에 장면을 켜거나 -buildScenes로 준다");
                return false;
            }
            string missing = scenes.FirstOrDefault(s => !File.Exists(s));
            if (missing != null)
            {
                Debug.LogError($"[Build] 장면 파일이 없다: {missing}");
                return false;
            }

            Directory.CreateDirectory(dir);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(dir, ExeName),
                target = BuildTarget.StandaloneWindows64,
                options = development ? BuildOptions.Development : BuildOptions.None,
            });

            var summary = report.summary;
            var text = new StringBuilder();
            text.Append("결과: ").Append(summary.result).Append('\n');
            text.Append("종류: ").Append(development ? "개발 빌드" : "배포 빌드").Append('\n');
            text.Append("Unity: ").Append(Application.unityVersion).Append('\n');
            text.Append("제품 이름·판: ").Append(PlayerSettings.productName).Append(' ').Append(PlayerSettings.bundleVersion).Append('\n');
            text.Append("크기: ").Append((summary.totalSize / 1048576f).ToString("F0")).Append("MB\n");
            text.Append("걸린 시간: ").Append(summary.totalTime.TotalSeconds.ToString("F0")).Append("초\n");
            text.Append("오류 ").Append(summary.totalErrors).Append(", 경고 ").Append(summary.totalWarnings).Append('\n');
            text.Append("장면:\n");
            for (int i = 0; i < scenes.Length; i++) text.Append("  ").Append(i).Append(": ").Append(scenes[i]).Append('\n');
            File.WriteAllText(Path.Combine(dir, ReportName), text.ToString(), new UTF8Encoding(false));

            Debug.Log($"[Build] {summary.result} · {summary.totalSize / 1048576f:F0}MB · {summary.totalTime.TotalSeconds:F0}초 · {Path.GetFullPath(dir)}");
            return summary.result == BuildResult.Succeeded;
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
