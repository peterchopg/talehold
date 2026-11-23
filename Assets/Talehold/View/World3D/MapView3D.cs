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
        public SettlementArt Art { get; set; }
        readonly List<(RectInt area, GameObject roof)> _roofs = new List<(RectInt, GameObject)>();
        readonly Dictionary<SimTile, (Transform soil, Transform crop)> _beds = new Dictionary<SimTile, (Transform, Transform)>();
        readonly List<Transform> _preview = new List<Transform>();
        World3dBalance _b;
        TileSurfaces _surfaces;
        Mesh _edgeGrass;
        Mesh _forestGrass;
        static readonly SimTile[] Neighbors =
        {
            new SimTile(0, 1), new SimTile(-1, 0), new SimTile(0, -1), new SimTile(1, 0)
        };

        void OnDestroy() => ReleaseGrass();

        void ReleaseGrass()
        {
            if (_edgeGrass != null) DestroyMesh(_edgeGrass);
            if (_forestGrass != null) DestroyMesh(_forestGrass);
            _edgeGrass = _forestGrass = null;
        }

        static void DestroyMesh(Mesh mesh)
        {
            if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
        }

        public MapScenery.Layout Layout { get; private set; }
        public int BlockCount { get; private set; }

        /// <summary>열린 건물 (15.2, 09 9.17 구현 규칙): 바닥 + 합친 벽 메시. 지붕 없음.</summary>
        public sealed class BuildingView
        {
            public string Place;
            public GameObject Walls;
            internal readonly List<(Vector3 normal, Transform panel)> Panels = new List<(Vector3, Transform)>();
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
            ReleaseGrass();
            _buildings.Clear();
            _beds.Clear();
            _roofs.Clear();
            _preview.Clear();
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
            var flats = World3dPlan.Flats(Layout);
            var paths = new HashSet<SimTile>(flats.Where(f => f.Surface == "path").Select(f => f.Tile));
            var solidGround = new HashSet<SimTile>(flats.Select(f => f.Tile));
            foreach (var group in flats.GroupBy(f => f.Surface))
                Ground(group.Key, group.Select(f => f.Tile), 0.01f, Art != null && group.Key == "path" ? solidGround : null);
            if (Art != null) BuildGrass(map, paths, solidGround);

            var blocks = World3dPlan.Blocks(map, Layout, b);
            foreach (var block in blocks) BuildBlock(block);
            BlockCount = blocks.Count;

            foreach (var p in Layout.Props.Where(p => p.Kind == "tree")) Tree(p);
            foreach (var p in Layout.Props.Where(p => p.Kind == MapScenery.RockKind))
                Prim(PrimitiveType.Sphere, "Rock", World3dPlan.ToWorld(p.X, p.Y, 0.21f),
                    new Vector3(0.82f, 0.49f, 0.75f), "897E73");
            if (furniture != null)
            {
                Furniture(map, furniture);
                if (Art != null)
                {
                    foreach (var seat in new Talehold.Sim.Fortress.SeatMap(map, furniture).All)
                    {
                        if (seat.Furniture != "crop") continue;
                        var tile = new SimTile(seat.Tile.X + seat.Facing.X, seat.Tile.Y + seat.Facing.Y);
                        if (_beds.ContainsKey(tile)) continue;
                        var soil = _surfaces.Box(transform, "Planting bed", World3dPlan.ToWorld(tile.X, tile.Y, 0.045f),
                            new Vector3(0.90f, 0.07f, 0.80f), null, Color.white);
                        soil.GetComponent<Renderer>().sharedMaterial = Art.field;
                        var crop = new GameObject("Crop").transform;
                        crop.SetParent(transform, false);
                        crop.position = World3dPlan.ToWorld(tile.X, tile.Y, 0.08f);
                        for (int i = 0; i < 6; i++)
                        {
                            var stem = _surfaces.Box(crop, "Plant", crop.position + new Vector3((i % 3 - 1) * 0.22f,
                                0.21f, (i / 3 - 0.5f) * 0.32f), new Vector3(0.07f, 0.42f, 0.08f), null, new Color(0.44f, 0.56f, 0.16f));
                            stem.localRotation = Quaternion.Euler(0, 0, (i % 3 - 1) * 10);
                        }
                        _beds.Add(tile, (soil, crop));
                    }
                }
            }
        }

        /// <summary>가구 (15.3): look 상자를 가구 칸 가운데 바닥에 세운다. 3D 모델은 실내 맵과 함께.</summary>
        void Furniture(MapDef map, IReadOnlyList<FurnitureDef> defs)
        {
            var root = new GameObject("Furniture").transform;
            root.SetParent(transform, false);
            foreach (var p in map.Furniture)
            {
                var def = defs.FirstOrDefault(d => d.Id == p.Type);
                if (def == null || p.Pos == null || (Art != null && p.Type == "crop")) continue;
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
            var entry = Talehold.View.Art.ArtRegistry.Current?.Model(id);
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
        void Ground(string surface, IEnumerable<SimTile> tiles, float y, HashSet<SimTile> adjacentSurfaces = null)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            foreach (var t in tiles)
            {
                int i = verts.Count;
                var c = World3dPlan.ToWorld(t.X, t.Y, y);
                if (adjacentSurfaces != null)
                {
                    AppendPathTile(t, c, adjacentSurfaces, verts, tris);
                    for (int v = i; v < verts.Count; v++) uvs.Add(new Vector2(verts[v].x + 0.5f, verts[v].z + 0.5f));
                    continue;
                }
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
            var material = _surfaces.Material(TileOf(surface), Tint(surface));
            if (Art != null)
            {
                if (surface == "outside" || surface == "ground") material = Art.grass;
                if (surface == "path") material = Art.path;
                if (surface == "field") material = Art.field;
            }
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        static void AppendPathTile(SimTile tile, Vector3 center, HashSet<SimTile> adjacentSurfaces,
            List<Vector3> vertices, List<int> triangles)
        {
            int hub = vertices.Count;
            vertices.Add(center);
            for (int side = 0; side < Neighbors.Length; side++)
            {
                var step = Neighbors[side];
                var outward = World3dPlan.ToWorld(step.X, step.Y);
                var along = Vector3.Cross(Vector3.up, outward);
                var corner = center + (outward - along) * 0.5f;
                vertices.Add(corner);
                var adjacent = new SimTile(tile.X + step.X, tile.Y + step.Y);
                if (adjacentSurfaces.Contains(adjacent)) continue;
                for (int point = 1; point <= 3; point++)
                {
                    float contour = 0.055f + Variation(tile.X, tile.Y, side * 4 + point) * 0.11f;
                    vertices.Add(corner + along * (point * 0.25f) - outward * contour);
                }
            }
            for (int v = hub + 1; v < vertices.Count; v++)
            {
                triangles.Add(hub);
                triangles.Add(v);
                triangles.Add(v + 1 == vertices.Count ? hub + 1 : v + 1);
            }
        }

        void BuildGrass(MapDef map, HashSet<SimTile> paths, HashSet<SimTile> paved)
        {
            var forest = new HashSet<SimTile>();
            var edge = new HashSet<SimTile>();
            var occupied = new HashSet<SimTile>(Layout.Props.Select(p => World3dPlan.ToTile(World3dPlan.ToWorld(p.X, p.Y))));
            foreach (var tree in Layout.Props.Where(p => p.Kind == "tree"))
            {
                var trunkTile = World3dPlan.ToTile(World3dPlan.ToWorld(tree.X, tree.Y));
                for (int y = -2; y <= 2; y++)
                    for (int x = -2; x <= 2; x++)
                        if (x * x + y * y <= 5) forest.Add(new SimTile(trunkTile.X + x, trunkTile.Y + y));
            }
            foreach (var tile in paths)
                foreach (var step in Neighbors)
                    edge.Add(new SimTile(tile.X + step.X, tile.Y + step.Y));

            bool Available(SimTile tile) => !paved.Contains(tile) && !occupied.Contains(tile) &&
                map.Grid.IsWalkable(tile) && !map.Buildings.Any(b => b.Contains(tile));

            _edgeGrass = GrassMesh("Short verge grass", edge.Where(Available), 0.18f, new Color(0.36f, 0.40f, 0.18f));
            _forestGrass = GrassMesh("Forest edge grass", forest.Except(edge).Where(Available), 0.32f, new Color(0.23f, 0.30f, 0.15f));
        }

        Mesh GrassMesh(string name, IEnumerable<SimTile> tiles, float height, Color color)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var tile in tiles.OrderBy(t => t.Y).ThenBy(t => t.X))
            {
                if (Variation(tile.X, tile.Y, 19) < 0.28f) continue;
                var basePoint = World3dPlan.ToWorld(tile.X + (Variation(tile.X, tile.Y, 20) - 0.5f) * 0.5f,
                    tile.Y + (Variation(tile.X, tile.Y, 21) - 0.5f) * 0.5f, 0.022f);
                for (int blade = 0; blade < 7; blade++)
                {
                    float angle = blade * 2.4f;
                    var side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    var root = basePoint + side * (0.035f + Variation(tile.X, tile.Y, blade) * 0.13f);
                    float length = height * (0.46f + Variation(tile.X, tile.Y, blade + 7) * 0.54f);
                    var width = Vector3.Cross(Vector3.up, side) * 0.023f;
                    int first = vertices.Count;
                    vertices.Add(root - width);
                    vertices.Add(root + width);
                    vertices.Add(root + side * length * 0.48f + Vector3.up * length);
                    triangles.AddRange(new[] { first, first + 1, first + 2, first + 1, first, first + 2 });
                }
            }
            if (vertices.Count == 0) return null;
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.SetNormals(Enumerable.Repeat(Vector3.up, vertices.Count).ToList());
            var grass = new GameObject(name);
            grass.transform.SetParent(transform, false);
            grass.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = grass.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _surfaces.Material(null, color);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return mesh;
        }

        // Coordinate hash is local to visual placement and gives stable results after a map rebuild.
        static float Variation(int x, int y, int salt)
        {
            unchecked
            {
                uint hash = (uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)salt * 83492791u;
                hash = (hash ^ (hash >> 16)) * 0x45d9f3bu;
                return ((hash ^ (hash >> 16)) & 1023u) / 1023f;
            }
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
            var solid = _surfaces.Box(transform, block.Surface + (block.Place != null ? " " + block.Place : ""), center, size, TileOf(block.Surface), tint);
            if (Art != null && !block.Building)
            {
                solid.GetComponent<Renderer>().sharedMaterial = Art.stone;
                bool tower = block.Surface == "tower";
                var cap = _surfaces.Box(transform, "Parapet", center + Vector3.up * (size.y * 0.5f),
                    new Vector3(size.x + 0.12f, 0.15f, size.z + 0.12f), null, Color.white);
                cap.GetComponent<Renderer>().sharedMaterial = Art.stone;
                if (tower)
                {
                    for (int corner = 0; corner < 4; corner++)
                    {
                        var offset = new Vector3((corner % 2 - 0.5f) * size.x * 0.77f, size.y * 0.5f + 0.17f,
                            (corner / 2 - 0.5f) * size.z * 0.77f);
                        var merlon = _surfaces.Box(transform, "Merlon", center + offset, new Vector3(0.24f, 0.32f, 0.24f), null, Color.white);
                        merlon.GetComponent<Renderer>().sharedMaterial = Art.stone;
                    }
                }
            }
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
                    if (Art != null)
                    {
                        var panel = new GameObject("Wall panel").transform;
                        panel.SetParent(root, false);
                        panel.position = World3dPlan.ToWorld(x, y);
                        _surfaces.Box(panel, "Plaster", panel.position + Vector3.up * block.Height * 0.5f,
                            new Vector3(1f, block.Height, 1f), null, wallTint);
                        var beam = _surfaces.Box(panel, "Wall plate", panel.position + Vector3.up * block.Height,
                            new Vector3(1.02f, 0.12f, 1.02f), null, Color.white);
                        beam.GetComponent<Renderer>().sharedMaterial = Art.timber;
                        var normal = Vector3.zero;
                        foreach (var side in outward) normal += side;
                        view.Panels.Add((normal.normalized, panel));
                        continue;
                    }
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
            if (Art != null)
            {
                var roof = new GameObject("Tiled roof");
                roof.transform.SetParent(root, false);
                var mesh = Art.roof;
                var extent = mesh.bounds.size;
                roof.transform.position = World3dPlan.ToWorld(a.center.x - 0.5f, a.center.y - 0.5f, block.Height);
                roof.transform.localScale = new Vector3((a.width + 0.5f) / extent.x,
                    Mathf.Min(a.width, a.height) * 0.32f / extent.y, (a.height + 0.5f) / extent.z);
                roof.AddComponent<MeshFilter>().sharedMesh = mesh;
                roof.AddComponent<MeshRenderer>().sharedMaterial = Art.shingles;
                _roofs.Add((a, roof));
            }
        }

        void Tree(MapScenery.Prop p)
        {
            float k = p.Scale * _b.TreeHeight;
            var at = World3dPlan.ToWorld(p.X, p.Y);
            if (Art != null)
            {
                var tree = Instantiate(Art.tree, at, Quaternion.Euler(0f, (p.X * 19 + p.Y * 11) % 360, 0f), transform);
                var parts = tree.GetComponentsInChildren<Renderer>();
                if (parts.Length > 0)
                {
                    var bounds = parts[0].bounds;
                    foreach (var part in parts) { bounds.Encapsulate(part.bounds); part.sharedMaterial = Art.leaves; }
                    tree.transform.localScale *= k / Mathf.Max(0.01f, bounds.size.y);
                }
                return;
            }
            var trunk = Prim(PrimitiveType.Cylinder, "Trunk", at + Vector3.up * k * 0.25f, new Vector3(0.18f, k * 0.25f, 0.18f) * 1f, _b.TreeTrunk);
            trunk.localScale = new Vector3(0.18f * k, k * 0.25f, 0.18f * k);
            Prim(PrimitiveType.Sphere, "Leaves", at + Vector3.up * k * 0.68f, new Vector3(0.75f, 0.65f, 0.75f) * k, _b.TreeLeaves);
        }

        public void ShowPlacement(IReadOnlyList<SimTile> tiles, bool blocked)
        {
            int count = tiles?.Count ?? 0;
            for (int i = 0; i < count; i++)
            {
                if (i == _preview.Count)
                    _preview.Add(_surfaces.Box(transform, "Placement", Vector3.zero, new Vector3(0.9f, 0.035f, 0.9f), null, Color.white));
                var tile = _preview[i];
                tile.position = World3dPlan.ToWorld(tiles[i].X, tiles[i].Y, 0.12f);
                tile.GetComponent<Renderer>().sharedMaterial = _surfaces.Material(null, blocked ? Color.red : Color.white);
            }
            for (int i = 0; i < _preview.Count; i++) _preview[i].gameObject.SetActive(i < count);
        }

        public void RefreshSettlement(Vector3 target, Vector3 forward, Talehold.Sim.Core.World world)
        {
            var tile = World3dPlan.ToTile(target);
            for (int i = 0; i < _roofs.Count; i++)
            {
                var entry = _roofs[i];
                bool open = entry.area.Contains(new Vector2Int(tile.X, tile.Y));
                entry.roof.SetActive(!open);
                foreach (var wall in _buildings[i].Panels)
                {
                    float vertical = open && Vector3.Dot(wall.normal, forward) < -0.05f ? _b.Walls.Low / _b.BuildingHeight : 1f;
                    wall.panel.localScale = new Vector3(1f, vertical, 1f);
                }
            }
            foreach (var bed in _beds)
            {
                var plot = world.Farm?.PlotAt(world, bed.Key);
                bool planted = plot != null && plot.Soil == Talehold.Sim.Economy.FarmSoil.Planted;
                var ground = bed.Value.soil.GetComponent<Renderer>();
                ground.sharedMaterial = plot == null || plot.Soil == Talehold.Sim.Economy.FarmSoil.Fallow ? Art.field :
                    _surfaces.Material(null, plot.Moisture > 0 ? new Color(0.20f, 0.12f, 0.07f) : new Color(0.37f, 0.23f, 0.12f));
                bed.Value.crop.gameObject.SetActive(planted);
                if (planted) bed.Value.crop.localScale = Vector3.one * Mathf.Lerp(0.18f, 1f, world.Farm.GrowthFraction(world, plot));
            }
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
