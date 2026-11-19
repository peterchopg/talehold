using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 디오라마 시험 에셋 점검: 동작 클립 이름·길이, 캐릭터 뼈대, 모델 크기·삼각형 수를 텍스트로 뽑는다(9.0.9 검수 자동 항목).
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaInspect.Dump -quit
    /// 결과: Logs/diorama_inspect.txt (Temp는 종료 때 지워진다)
    /// </summary>
    public static class DioramaInspect
    {
        [MenuItem("Talehold/디오라마 시험/에셋 점검")]
        public static void Dump()
        {
            AssetDatabase.Refresh();
            var sb = new StringBuilder();
            foreach (var path in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art3D" })
                         .Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(p => p, System.StringComparer.Ordinal))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) continue;
                int tris = 0;
                var b = new Bounds();
                bool first = true;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    tris += mf.sharedMesh.triangles.Length / 3;
                    var wb = TransformBounds(mf.transform, mf.sharedMesh.bounds);
                    if (first) { b = wb; first = false; } else b.Encapsulate(wb);
                }
                foreach (var sm in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (sm.sharedMesh == null) continue;
                    tris += sm.sharedMesh.triangles.Length / 3;
                    var wb = TransformBounds(sm.transform, sm.sharedMesh.bounds);
                    if (first) { b = wb; first = false; } else b.Encapsulate(wb);
                }
                sb.AppendLine($"MODEL {path} tris={tris} size={b.size.x:F2}x{b.size.y:F2}x{b.size.z:F2} min=({b.min.x:F2},{b.min.y:F2},{b.min.z:F2})");
                var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToArray();
                foreach (var c in clips) sb.AppendLine($"  CLIP {c.name} len={c.length:F2} loop={c.isLooping}");
                if (path.Contains("/Characters/") && path.EndsWith("Barbarian.fbx"))
                    DumpBones(go.transform, 0, sb);
                if (path.Contains("/Characters/"))
                    foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        sb.AppendLine($"  PART {Path(go.transform, r.transform)} cells={Cells(r.sharedMesh)} root={(r.rootBone ? r.rootBone.name : "-")} meshBounds={r.sharedMesh.bounds.min}..{r.sharedMesh.bounds.max}");
                        var bw = r.sharedMesh.boneWeights;
                        var use = new System.Collections.Generic.Dictionary<string, int>();
                        foreach (var w in bw) { var n = r.bones[w.boneIndex0].name; use.TryGetValue(n, out int c); use[n] = c + 1; }
                        sb.AppendLine("    weights " + string.Join(" ", use.OrderByDescending(p => p.Value).Take(4).Select(p => p.Key + ":" + p.Value)));
                    }
                if (path.EndsWith("Barbarian.fbx"))
                {
                    var head = go.GetComponentsInChildren<Transform>().First(t => t.name == "head");
                    sb.AppendLine($"  HEAD rot={head.rotation.eulerAngles} local={head.localRotation.eulerAngles} up={head.up} fwd={head.forward}");
                }
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/diorama_inspect.txt", sb.ToString());
            Debug.Log("[Diorama] 점검 결과 Logs/diorama_inspect.txt");
        }

        /// <summary>KayKit 아틀라스(8×4 칸)에서 이 부품의 삼각형이 쓰는 칸(열,행 위에서부터)과 비율.</summary>
        public static string Cells(Mesh mesh)
        {
            if (mesh == null) return "";
            var uv = mesh.uv;
            var tri = mesh.triangles;
            var count = new System.Collections.Generic.SortedDictionary<int, int>();
            for (int i = 0; i < tri.Length; i += 3)
            {
                var u = (uv[tri[i]] + uv[tri[i + 1]] + uv[tri[i + 2]]) / 3f;
                int c = Mathf.Clamp((int)(Mathf.Repeat(u.x, 1f) * 8), 0, 7);
                int r = Mathf.Clamp((int)((1f - Mathf.Repeat(u.y, 1f)) * 4), 0, 3);
                int key = r * 8 + c;
                count.TryGetValue(key, out int n);
                count[key] = n + 1;
            }
            int total = tri.Length / 3;
            return string.Join(" ", count.OrderByDescending(p => p.Value).Select(p => $"{p.Key % 8},{p.Key / 8}:{100 * p.Value / total}%"));
        }

        static Bounds TransformBounds(Transform t, Bounds local)
        {
            var c = t.TransformPoint(local.center);
            var e = local.extents;
            var ax = t.TransformVector(new Vector3(e.x, 0, 0));
            var ay = t.TransformVector(new Vector3(0, e.y, 0));
            var az = t.TransformVector(new Vector3(0, 0, e.z));
            var ext = new Vector3(
                Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
            return new Bounds(c, ext * 2f);
        }

        static void DumpBones(Transform t, int depth, StringBuilder sb)
        {
            sb.AppendLine("  BONE " + new string(' ', depth * 2) + t.name + $" pos={t.position.x:F2},{t.position.y:F2},{t.position.z:F2}");
            for (int i = 0; i < t.childCount; i++) DumpBones(t.GetChild(i), depth + 1, sb);
        }

        static string Path(Transform root, Transform t)
        {
            var s = t.name;
            while (t.parent != null && t.parent != root) { t = t.parent; s = t.name + "/" + s; }
            return s;
        }
    }
}
