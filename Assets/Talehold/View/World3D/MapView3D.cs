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

        public MapScenery.Layout Layout { get; private set; }
        public int BlockCount { get; private set; }

        /// <summary>열린 건물 (15.2, 09 9.17 구현 규칙): 바닥 + 합친 벽 메시. 지붕 없음.</summary>
        public sealed class BuildingView
        {
            public string Place;
            public GameObject Walls;
            /// <summary>낮은 앞벽 칸 수 · 높은 벽 칸 수.</summary>
            public int LowTiles, HighTiles;
            /// <summary>칸막이 칸 수.</summary>
            public int InnerTiles;
        }

        readonly List<BuildingView> _buildings = new List<BuildingView>();
        public IReadOnlyList<BuildingView> Buildings => _buildings;

        /// <summary>시설 레벨이 바뀐 뒤 그린 것을 지우고 다시 그린다 (16.11 단계 9a).</summary>
        public void Rebuild(MapDef map, World3dBalance b, PlaceholderArtBalance art, IReadOnlyList<FurnitureDef> furniture = null)
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(child); else DestroyImmediate(child);
            }
            transform.DetachChildren();
            _buildings.Clear();
            ModelCount = 0;
            Build(map, b, art, furniture);
        }

        public void Build(MapDef map, World3dBalance b, PlaceholderArtBalance art, IReadOnlyList<FurnitureDef> furniture = null)
        {
            _b = b;
            _surfaces = new TileSurfaces();
            Layout = MapScenery.Analyze(map, art);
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
            foreach (var p in Layout.Props.Where(p => p.Kind == MapScenery.RockKind))
                Prim(PrimitiveType.Sphere, "Rock", World3dPlan.ToWorld(p.X, p.Y, 0.21f),
                    new Vector3(0.82f, 0.49f, 0.75f), "897E73");
            if (furniture != null) Furniture(map, furniture);
        }

        /// <summary>가구 (15.3): look 상자를 가구 칸 가운데 바닥에 세운다. 3D 모델은 실내 맵과 함께.</summary>
        void Furniture(MapDef map, IReadOnlyList<FurnitureDef> defs)
        {
            var root = new GameObject("Furniture").transform;
            root.SetParent(transform, false);
            foreach (var p in map.Furniture)
            {
                var def = defs.FirstOrDefault(d => d.Id == p.Type);
                if (def == null || p.Pos == null) continue;
                var size = new Vector3(def.Look.Size[0], def.Look.Size[1], def.Look.Size[2]);
                var floor = World3dPlan.ToWorld(p.Pos[0], p.Pos[1]);
                if (!Model(root, def.Look.Model, floor, size, def.Look.Yaw, def.Id + " " + p.Place))
                    _surfaces.Box(root, def.Id + " " + p.Place, floor + Vector3.up * size.y / 2f, size, null, PlaceholderArt.Hex(def.Look.Color));
                if (def.Look.SeatModel == null || def.Look.SeatSize == null || def.Look.SeatSize.Length != 3) continue;
                var seatSize = new Vector3(def.Look.SeatSize[0], def.Look.SeatSize[1], def.Look.SeatSize[2]);
                foreach (var seat in def.Seats) // 의자: 자리 칸마다
                    Model(root, def.Look.SeatModel, World3dPlan.ToWorld(p.Pos[0] + seat.Offset[0], p.Pos[1] + seat.Offset[1]), seatSize, 0f, "seat " + def.Id);
            }
        }

        readonly Dictionary<Texture, Material> _modelMats = new Dictionary<Texture, Material>();
        public int ModelCount { get; private set; }

        /// <summary>
        /// 3D 가구 모델 (09 9.15): 모델 경계를 size에 맞춰 늘이고, 바닥 가운데를 floor에 놓는다.
        /// 바깥 틀은 월드 축으로 늘이고 안쪽 모델만 yaw로 돌린다. 재질은 점 필터 텍스처의 Lit, 텍스처마다 하나.
        /// </summary>
        bool Model(Transform parent, string id, Vector3 floor, Vector3 size, float yaw, string name)
        {
            var entry = Art.ArtRegistry.Current?.Model(id);
            if (entry == null) return false;
            var frame = new GameObject("Model " + name).transform;
            frame.SetParent(parent, false);
            var model = Instantiate(entry.Prefab, frame);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var rs = model.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) { Kill(frame.gameObject); return false; }
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            var local = new Vector3(b.center.x, b.min.y, b.center.z) - frame.position;
            frame.localScale = new Vector3(size.x / Mathf.Max(0.01f, b.size.x), size.y / Mathf.Max(0.01f, b.size.y), size.z / Mathf.Max(0.01f, b.size.z));
            frame.position = floor - Vector3.Scale(local, frame.localScale);
            foreach (var r in rs)
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var tex = mats[i] != null && mats[i].mainTexture != null ? mats[i].mainTexture : entry.Texture;
                    mats[i] = ModelMaterial(tex);
                }
                r.sharedMaterials = mats;
            }
            ModelCount++;
            return true;
        }

        Material ModelMaterial(Texture tex)
        {
            var key = tex != null ? tex : Texture2D.whiteTexture;
            if (_modelMats.TryGetValue(key, out var m)) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Prop " + key.name };
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetFloat("_Smoothness", 0f);
            _modelMats[key] = m;
            return m;
        }

        static void Kill(GameObject go)
        {
            if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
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
            if (block.Def != null) { BuildBuilding(block); return; }
            var a = block.Area;
            // 타일 (x0..x1−1, y0..y1−1)를 덮는 월드 상자: 가운데 = 칸 가운데들의 가운데. 옛 맵의 건물도 지붕 없는 상자
            var center = World3dPlan.ToWorld(a.x + (a.width - 1) / 2f, a.y + (a.height - 1) / 2f, block.Height / 2f);
            var size = new Vector3(a.width, block.Height, a.height);
            var (_, wallHex) = World3dPlan.PlaceLook(_b, block.Place);
            var tint = wallHex != null ? PlaceholderArt.Hex(wallHex) : Tint(block.Surface);
            _surfaces.Box(transform, block.Surface + (block.Place != null ? " " + block.Place : ""), center, size, TileOf(block.Surface), tint);
        }

        /// <summary>
        /// 열린 건물: 실내 바닥 한 판 + 테두리 칸(문 제외)마다 한 칸 벽을 합친 메시 하나.
        /// 바깥 방향이 모두 카메라 쪽인 칸은 낮은 벽(walls.low), 나머지는 buildingHeight.
        /// </summary>
        void BuildBuilding(World3dPlan.Block block)
        {
            var a = block.Area;
            var d = block.Def;
            var root = new GameObject("Building " + block.Place).transform;
            root.SetParent(transform, false);
            var (floorTile, wallHex) = World3dPlan.PlaceLook(_b, block.Place);
            var wallTint = wallHex != null ? PlaceholderArt.Hex(wallHex) : Tint(block.Surface);
            var inner = new RectInt(a.x + 1, a.y + 1, a.width - 2, a.height - 2);
            var floorCenter = World3dPlan.ToWorld(inner.x + (inner.width - 1) / 2f, inner.y + (inner.height - 1) / 2f, 0.01f);
            _surfaces.Box(root, "Floor", floorCenter, new Vector3(inner.width, 0.02f, inner.height), floorTile, Tint("buildingFloor"));

            var forward = World3dPlan.CameraForward(_b);
            var view = new BuildingView { Place = block.Place };
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            var outward = new List<Vector3>(2);
            for (int y = a.y; y < a.yMax; y++)
                for (int x = a.x; x < a.xMax; x++)
                {
                    var t = new SimTile(x, y);
                    if (!d.IsBorder(t) || d.IsDoor(t)) continue;
                    outward.Clear();
                    if (x == a.x) outward.Add(Vector3.left);
                    if (x == a.xMax - 1) outward.Add(Vector3.right);
                    if (y == a.y) outward.Add(Vector3.forward); // 북쪽(y 감소) = +Z
                    if (y == a.yMax - 1) outward.Add(Vector3.back);
                    float h = World3dPlan.WallHeight(outward, forward, block.Height, _b.Walls.Low);
                    if (h < block.Height) view.LowTiles++; else view.HighTiles++;
                    TileSurfaces.AppendBox(verts, norms, uvs, tris, World3dPlan.ToWorld(x, y, h / 2f), new Vector3(1f, h, 1f));
                }
            for (int y = inner.y; y < inner.yMax; y++) // 칸막이 (15.3 단계 6 2차)
                for (int x = inner.x; x < inner.xMax; x++)
                {
                    var t = new SimTile(x, y);
                    if (!d.IsPartition(t) || d.IsDoor(t)) continue;
                    float h = _b.Walls.Inner;
                    view.InnerTiles++;
                    TileSurfaces.AppendBox(verts, norms, uvs, tris, World3dPlan.ToWorld(x, y, h / 2f), new Vector3(1f, h, 1f));
                }
            var walls = new GameObject("Walls");
            walls.transform.SetParent(root, false);
            walls.AddComponent<MeshFilter>().sharedMesh = TileSurfaces.ToMesh("Walls " + block.Place, verts, norms, uvs, tris);
            walls.AddComponent<MeshRenderer>().sharedMaterial = _surfaces.Material(TileOf(block.Surface), wallTint);
            view.Walls = walls;
            _buildings.Add(view);
        }

        void Tree(MapScenery.Prop p)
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
