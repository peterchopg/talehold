using System.Collections.Generic;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 3D 자리 고르기 윤곽 (23.3 화면, 23.10 단계 7): 시설이 놓일 칸을 바닥 위 반투명 판으로 보인다.
    /// 지을 수 있으면 초록, 없으면 빨강. View 전용이며 Sim 상태를 바꾸지 않는다.
    /// </summary>
    public sealed class PlacementGhost3D : MonoBehaviour
    {
        static readonly Color Ok = new Color(0.35f, 0.85f, 0.4f, 0.45f);
        static readonly Color Bad = new Color(0.9f, 0.3f, 0.25f, 0.5f);
        const float Lift = 0.06f;
        const float Inset = 0.04f;

        MeshFilter _filter;
        Mesh _mesh;

        void EnsureMesh()
        {
            if (_mesh != null) return;
            _filter = gameObject.AddComponent<MeshFilter>();
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _mesh = new Mesh { name = "PlacementGhost" };
            _filter.sharedMesh = _mesh;
        }

        /// <summary>칸 목록을 보인다. null이거나 비면 숨긴다.</summary>
        public void Show(IReadOnlyList<SimTile> tiles, bool blocked)
        {
            if (tiles == null || tiles.Count == 0) { gameObject.SetActive(false); return; }
            EnsureMesh();
            gameObject.SetActive(true);
            var verts = new List<Vector3>(tiles.Count * 4);
            var colors = new List<Color>(tiles.Count * 4);
            var tris = new List<int>(tiles.Count * 6);
            var color = blocked ? Bad : Ok;
            foreach (var t in tiles)
            {
                int i = verts.Count;
                float h = 0.5f - Inset;
                var c = World3D.World3dPlan.ToWorld(t.X, t.Y, Lift);
                verts.Add(c + new Vector3(-h, 0f, -h));
                verts.Add(c + new Vector3(-h, 0f, h));
                verts.Add(c + new Vector3(h, 0f, h));
                verts.Add(c + new Vector3(h, 0f, -h));
                for (int k = 0; k < 4; k++) colors.Add(color);
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            _mesh.Clear();
            _mesh.SetVertices(verts);
            _mesh.SetColors(colors);
            _mesh.SetTriangles(tris, 0);
            _mesh.RecalculateBounds();
        }
    }
}
