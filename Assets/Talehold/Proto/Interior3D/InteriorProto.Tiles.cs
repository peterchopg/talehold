using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Talehold.Proto
{
    /// <summary>
    /// 바닥·벽·지붕·땅 타일 텍스처 (09 9.16). 한 장 = 1 유닛 = 32×32 px, 상자 면 UV를 면의 실제 크기(유닛)로 줘서 늘이지 않고 반복한다.
    /// </summary>
    public sealed partial class InteriorProto
    {
        const string TilesDir = "Assets/Art/Tiles";

        string _wallTex, _roofTex;
        readonly Dictionary<string, Texture2D> _tiles = new Dictionary<string, Texture2D>();
        readonly Dictionary<string, Material> _tileMats = new Dictionary<string, Material>();
        readonly Dictionary<Vector3, Mesh> _boxMeshes = new Dictionary<Vector3, Mesh>();

        /// <summary>타일 텍스처. 이름이 비었거나 파일이 없으면 null(도형 색으로 짓는다).</summary>
        Texture2D TileTex(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (_tiles.TryGetValue(id, out var tex)) return tex;
            string path = Path.Combine(Application.dataPath, "..", TilesDir, id + ".png");
            if (File.Exists(path))
            {
                // 밉맵: 쿼터뷰에서 세로로 눌린 면이 도트를 건너뛰며 깨지지 않게 (점 필터는 유지)
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
                tex.LoadImage(File.ReadAllBytes(path));
                tex.Apply(true);
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Repeat;
            }
            _tiles[id] = tex;
            return tex;
        }

        Material TileMat(string id, Color tint)
        {
            string key = id + "|" + ColorUtility.ToHtmlStringRGBA(tint);
            if (_tileMats.TryGetValue(key, out var m)) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Tile " + key };
            m.SetTexture("_BaseMap", TileTex(id));
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", 0f);
            _tileMats[key] = m;
            return m;
        }

        /// <summary>타일 텍스처를 입힌 상자. 텍스처가 없으면 색 상자.</summary>
        Transform Surface(Transform parent, string name, Vector3 pos, Vector3 size, string texId, string color)
        {
            if (TileTex(texId) == null) return Box(parent, name, pos, size, color);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.AddComponent<MeshFilter>().sharedMesh = BoxMesh(size);
            go.AddComponent<MeshRenderer>().sharedMaterial = TileMat(texId, Hex(color));
            return go.transform;
        }

        /// <summary>크기가 size인 상자 메시. 면마다 UV = 면의 가로·세로(유닛), 0에서 시작.</summary>
        Mesh BoxMesh(Vector3 size)
        {
            if (_boxMeshes.TryGetValue(size, out var mesh)) return mesh;
            var h = size / 2f;
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            void Face(Vector3 n, Vector3 u, Vector3 v, float uLen, float vLen)
            {
                // 면 가운데 = n·h, 네 꼭짓점 = 가운데 ± u·uLen/2 ± v·vLen/2 (바깥에서 볼 때 시계 방향)
                var c = Vector3.Scale(n, h);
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
            mesh = new Mesh { name = "Tile Box " + size };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            _boxMeshes[size] = mesh;
            return mesh;
        }
    }
}
