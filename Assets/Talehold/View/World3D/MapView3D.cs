using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.View.Map;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.World3D
{
    /// <summary>
    /// 도트 3D 맵 (09 9.17 1단계): 도형 아트의 맵 해석(Analyze)을 그대로 3D로 짓는다.
    /// 땅은 면별로 한 메시(칸마다 사각형, UV = 월드 x·z), 성벽·탑·건물은 타일 상자, 건물에는 박공지붕.
    /// </summary>
    public sealed class MapView3D : MonoBehaviour
    {
        World3dBalance _b;
        TileSurfaces _surfaces;

        public PlaceholderArt.Layout Layout { get; private set; }
        public int BlockCount { get; private set; }

        public void Build(MapDef map, World3dBalance b, PlaceholderArtBalance art)
        {
            _b = b;
            _surfaces = new TileSurfaces();
            Layout = PlaceholderArt.Analyze(map, art);
            var grid = map.Grid;
            int margin = Mathf.Max(0, art.Props.Margin);

            // 땅: 성 밖(여백 포함) → 성 안 → 길·돌바닥·밭
            var outside = new List<SimTile>();
            for (int y = -margin; y < grid.Height + margin; y++)
                for (int x = -margin; x < grid.Width + margin; x++)
                {
                    var t = new SimTile(x, y);
                    if (!Layout.Inside.Contains(t)) outside.Add(t);
                }
            Ground("outside", outside, 0f);
            Ground("ground", Layout.Inside.OrderBy(t => t.Y).ThenBy(t => t.X), 0f);
            foreach (var group in World3dPlan.Flats(Layout).GroupBy(f => f.Surface))
                Ground(group.Key, group.Select(f => f.Tile), 0.01f);

            var blocks = World3dPlan.Blocks(map, Layout, b);
            foreach (var block in blocks) BuildBlock(block);
            BlockCount = blocks.Count;

            foreach (var p in Layout.Props.Where(p => p.Kind == "tree")) Tree(p);
        }

        Color Tint(string surface) => _b.Tints.TryGetValue(surface, out var hex) ? PlaceholderArt.Hex(hex) : Color.white;
        string TileOf(string surface) => _b.Tiles.TryGetValue(surface, out var id) ? id : null;

        /// <summary>칸 사각형을 모은 땅 메시 하나. UV = 월드 x·z라 칸 사이가 이어진다.</summary>
        void Ground(string surface, IEnumerable<SimTile> tiles, float y)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            foreach (var t in tiles)
            {
                int i = verts.Count;
                var c = World3dPlan.ToWorld(t.X, t.Y, y);
                verts.Add(c + new Vector3(-0.5f, 0, -0.5f));
                verts.Add(c + new Vector3(-0.5f, 0, 0.5f));
                verts.Add(c + new Vector3(0.5f, 0, 0.5f));
                verts.Add(c + new Vector3(0.5f, 0, -0.5f));
                foreach (var v in verts.Skip(i)) uvs.Add(new Vector2(v.x + 0.5f, v.z + 0.5f));
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            if (verts.Count == 0) return;
            var mesh = new Mesh { name = "Ground " + surface, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject("Ground " + surface);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = _surfaces.Material(TileOf(surface), Tint(surface));
        }

        void BuildBlock(World3dPlan.Block block)
        {
            var a = block.Area;
            // 타일 (x0..x1−1, y0..y1−1)를 덮는 월드 상자: 가운데 = 칸 가운데들의 가운데
            var center = World3dPlan.ToWorld(a.x + (a.width - 1) / 2f, a.y + (a.height - 1) / 2f, block.Height / 2f);
            var size = new Vector3(a.width, block.Height, a.height);
            _surfaces.Box(transform, block.Surface + (block.Place != null ? " " + block.Place : ""), center, size, TileOf(block.Surface), Tint(block.Surface));
            if (block.Roof) Roof(block, center);
        }

        /// <summary>박공지붕: 긴 변을 따라 용마루, 처마는 roofOverhang만큼 나온다.</summary>
        void Roof(World3dPlan.Block block, Vector3 boxCenter)
        {
            var root = new GameObject("Roof " + block.Place).transform;
            root.SetParent(transform, false);
            string tile = World3dPlan.RoofTile(_b, block.Place);
            float pitch = _b.RoofPitch * Mathf.Deg2Rad, over = _b.RoofOverhang, h = block.Height;
            bool alongX = block.Area.width >= block.Area.height;
            float span = (alongX ? block.Area.height : block.Area.width) / 2f;
            float length = (alongX ? block.Area.width : block.Area.height) + over * 2f;
            float rise = span * Mathf.Tan(pitch);
            float slope = (span + over) / Mathf.Cos(pitch);
            var c = new Vector3(boxCenter.x, 0f, boxCenter.z);
            for (int side = -1; side <= 1; side += 2)
            {
                var outward = alongX ? new Vector3(0, 0, side) : new Vector3(side, 0, 0);
                float run = (span + over) / 2f;
                var pos = c + outward * run + Vector3.up * (h + rise - run * Mathf.Tan(pitch));
                var size = alongX ? new Vector3(length, 0.12f, slope) : new Vector3(slope, 0.12f, length);
                var panel = _surfaces.Box(root, "Roof Panel", pos, size, tile, Color.white);
                panel.rotation = alongX ? Quaternion.Euler(side * _b.RoofPitch, 0, 0) : Quaternion.Euler(0, 0, -side * _b.RoofPitch);

                var endAxis = alongX ? Vector3.right : Vector3.forward;
                var across = alongX ? Vector3.forward : Vector3.right;
                var end = c + endAxis * side * (alongX ? block.Area.width : block.Area.height) / 2f;
                var gable = new GameObject("Gable");
                gable.transform.SetParent(root, false);
                gable.AddComponent<MeshFilter>().sharedMesh = TileSurfaces.Triangle(end + Vector3.up * h - across * span, end + Vector3.up * h + across * span, end + Vector3.up * (h + rise));
                gable.AddComponent<MeshRenderer>().sharedMaterial = _surfaces.Material(TileOf(block.Surface), Tint(block.Surface) * 0.92f);
            }
        }

        void Tree(PlaceholderArt.Prop p)
        {
            float k = p.Scale * _b.TreeHeight;
            var at = World3dPlan.ToWorld(p.X, p.Y);
            var trunk = Prim(PrimitiveType.Cylinder, "Trunk", at + Vector3.up * k * 0.25f, new Vector3(0.18f, k * 0.25f, 0.18f) * 1f, _b.TreeTrunk);
            trunk.localScale = new Vector3(0.18f * k, k * 0.25f, 0.18f * k);
            Prim(PrimitiveType.Sphere, "Leaves", at + Vector3.up * k * 0.68f, new Vector3(0.75f, 0.65f, 0.75f) * k, _b.TreeLeaves);
        }

        Transform Prim(PrimitiveType type, string name, Vector3 pos, Vector3 scale, string hex)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = _surfaces.Material(null, PlaceholderArt.Hex(hex));
            return go.transform;
        }
    }
}
