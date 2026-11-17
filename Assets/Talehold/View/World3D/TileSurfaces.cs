using System.Collections.Generic;
using UnityEngine;

namespace Talehold.View.World3D
{
    /// <summary>
    /// 타일 텍스처를 입힌 상자 (09 9.16·9.17). 면마다 UV = 면의 실제 크기(유닛)라 늘어나지 않고 반복된다.
    /// 타일 그림은 ArtRegistry의 Tiles/{tileId}. 없으면 색만 칠한다.
    /// </summary>
    public sealed class TileSurfaces
    {
        readonly Dictionary<Vector3, Mesh> _meshes = new Dictionary<Vector3, Mesh>();
        readonly Dictionary<string, Material> _mats = new Dictionary<string, Material>();
        readonly Shader _lit = Shader.Find("Universal Render Pipeline/Lit");

        public Material Material(string tileId, Color tint)
        {
            string key = (tileId ?? "") + "|" + ColorUtility.ToHtmlStringRGBA(tint);
            if (_mats.TryGetValue(key, out var m)) return m;
            m = new Material(_lit) { name = "World3D " + key };
            var tex = Art.ArtRegistry.Current?.Tile(tileId);
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", 0f);
            _mats[key] = m;
            return m;
        }

        /// <summary>바닥 가운데 기준이 아니라 상자 가운데를 center에 놓는다.</summary>
        public Transform Box(Transform parent, string name, Vector3 center, Vector3 size, string tileId, Color tint)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.AddComponent<MeshFilter>().sharedMesh = Mesh(size);
            go.AddComponent<MeshRenderer>().sharedMaterial = Material(tileId, tint);
            return go.transform;
        }

        /// <summary>크기 size인 상자 메시. 면마다 UV = 면의 가로·세로(유닛), 0에서 시작.</summary>
        public Mesh Mesh(Vector3 size)
        {
            if (_meshes.TryGetValue(size, out var mesh)) return mesh;
            mesh = BuildBox(size);
            _meshes[size] = mesh;
            return mesh;
        }

        public static Mesh BuildBox(Vector3 size)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            AppendBox(verts, norms, uvs, tris, Vector3.zero, size);
            return ToMesh("Tile Box " + size, verts, norms, uvs, tris);
        }

        /// <summary>가운데 center, 크기 size인 상자를 목록에 덧붙인다. 면마다 UV = 면의 가로·세로(유닛), 0에서 시작.</summary>
        public static void AppendBox(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris, Vector3 center, Vector3 size)
        {
            var h = size / 2f;
            void Face(Vector3 n, Vector3 u, Vector3 v, float uLen, float vLen)
            {
                var c = center + Vector3.Scale(n, h);
                int i = verts.Count;
                verts.Add(c - u * uLen / 2f - v * vLen / 2f); uvs.Add(new Vector2(0, 0));
                verts.Add(c - u * uLen / 2f + v * vLen / 2f); uvs.Add(new Vector2(0, vLen));
                verts.Add(c + u * uLen / 2f + v * vLen / 2f); uvs.Add(new Vector2(uLen, vLen));
                verts.Add(c + u * uLen / 2f - v * vLen / 2f); uvs.Add(new Vector2(uLen, 0));
                for (int k = 0; k < 4; k++) norms.Add(n);
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            Face(Vector3.up, Vector3.right, Vector3.forward, size.x, size.z);
            Face(Vector3.down, Vector3.right, Vector3.back, size.x, size.z);
            Face(Vector3.forward, Vector3.left, Vector3.up, size.x, size.y);
            Face(Vector3.back, Vector3.right, Vector3.up, size.x, size.y);
            Face(Vector3.right, Vector3.forward, Vector3.up, size.z, size.y);
            Face(Vector3.left, Vector3.back, Vector3.up, size.z, size.y);
        }

        public static Mesh ToMesh(string name, List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris)
        {
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>양면 삼각형(박공). UV = 벽 평면의 가로(x 또는 z)와 높이(y), 유닛.</summary>
        public static Mesh Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            bool xPlane = Mathf.Abs(a.x - b.x) > Mathf.Abs(a.z - b.z);
            Vector2 Uv(Vector3 v) => new Vector2(xPlane ? v.x : v.z, v.y);
            var m = new Mesh { vertices = new[] { a, b, c, a, c, b }, uv = new[] { Uv(a), Uv(b), Uv(c), Uv(a), Uv(c), Uv(b) } };
            m.triangles = new[] { 0, 1, 2, 3, 4, 5 };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
