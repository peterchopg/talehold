using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 성능 측정용 개발 빌드(09 9.0.11 합격 기준 라). 디오라마 장면 하나만 담는다.
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.BuildPlayer -quit
    ///   Builds/Diorama3D/Diorama3D.exe -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -dioramaPerf
    /// 결과: Builds/Diorama3D/diorama_perf.txt, diorama_perf.png
    /// </summary>
    public static partial class DioramaTools
    {
        /// <summary>
        /// VARCO 3D 모델 정리(9.0.9): Art3D/Props/{id}/{id}.fbx의 내장 텍스처를 Textures/로 꺼낸다.
        /// 그다음 docs/art/tools/palette3d.py recolor로 base_color를 {id}_pal.png로 재칠하고 장면 만들기를 다시 돌린다.
        /// </summary>
        [MenuItem("Talehold/디오라마 시험/VARCO 텍스처 꺼내기")]
        public static void ExtractVarco()
        {
            foreach (var dir in AssetDatabase.GetSubFolders(VarcoDir))
            {
                string id = Path.GetFileName(dir);
                string fbx = dir + "/" + id + ".fbx";
                var imp = AssetImporter.GetAtPath(fbx) as ModelImporter;
                if (imp == null) continue;
                if (!imp.bakeAxisConversion) { imp.bakeAxisConversion = true; imp.SaveAndReimport(); }
                string tex = dir + "/Textures";
                if (!AssetDatabase.IsValidFolder(tex)) AssetDatabase.CreateFolder(dir, "Textures");
                imp.ExtractTextures(tex);
                AssetDatabase.Refresh();
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                int tris = 0;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>()) tris += mf.sharedMesh.triangles.Length / 3;
                foreach (var sm in go.GetComponentsInChildren<SkinnedMeshRenderer>()) tris += sm.sharedMesh.triangles.Length / 3;
                var b = new Bounds();
                foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                Debug.Log($"[Diorama] VARCO {id}: 크기 {b.size} 삼각형 {tris}, 텍스처 {string.Join(", ", Directory.GetFiles(tex, "*.png"))}");
            }
        }

        [MenuItem("Talehold/디오라마 시험/개발 빌드")]
        public static void BuildPlayer()
        {
            string dir = "Builds/Diorama3D";
            Directory.CreateDirectory(dir);
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = dir + "/Diorama3D.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
            };
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log($"[Diorama] 빌드 {report.summary.result} {report.summary.totalSize / 1048576f:F0}MB {report.summary.totalTime}");
            if (report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
