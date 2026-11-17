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

        /// <summary>바닥·벽 네 면·지붕으로 나눠 지은 건물 (지붕 걷기, 09 9.17 구현 규칙).</summary>
        public sealed class BuildingView
        {
            public string Place;
            public Bounds Box;
            public GameObject Roof;
            /// <summary>벽 조각: 바깥 방향들(모서리 칸은 둘), 높은 벽, 낮은 벽(없으면 null).</summary>
            public readonly List<(Vector3[] outward, GameObject full, GameObject low)> Walls = new List<(Vector3[], GameObject, GameObject)>();
            public bool Open { get; internal set; }
        }

        readonly List<BuildingView> _buildings = new List<BuildingView>();
        public IReadOnlyList<BuildingView> Buildings => _buildings;

        public void Build(MapDef map, World3dBalance b, PlaceholderArtBalance art, IReadOnlyList<FurnitureDef> furniture = null)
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
            if (block.Roof) { BuildBuilding(block); return; }
            var a = block.Area;
            // 타일 (x0..x1−1, y0..y1−1)를 덮는 월드 상자: 가운데 = 칸 가운데들의 가운데
            var center = World3dPlan.ToWorld(a.x + (a.width - 1) / 2f, a.y + (a.height - 1) / 2f, block.Height / 2f);
            var size = new Vector3(a.width, block.Height, a.height);
            _surfaces.Box(transform, block.Surface + (block.Place != null ? " " + block.Place : ""), center, size, TileOf(block.Surface), Tint(block.Surface));
        }

        /// <summary>건물: 바닥 + 벽 네 면(높은 벽·낮은 벽 한 쌍) + 지붕. 걷기는 UpdateCutaway.</summary>
        void BuildBuilding(World3dPlan.Block block)
        {
            var a = block.Area;
            var cut = _b.Cutaway;
            float h = block.Height, t = cut.WallThickness, low = cut.LowWall;
            var root = new GameObject("Building " + block.Place).transform;
            root.SetParent(transform, false);
            float x0 = a.x - 0.5f, x1 = a.x + a.width - 0.5f, z0 = -(a.y + a.height - 0.5f), z1 = -(a.y - 0.5f);
            float cx = (x0 + x1) / 2f, cz = (z0 + z1) / 2f, w = x1 - x0, d = z1 - z0;
            var view = new BuildingView { Place = block.Place };
            if (block.Def != null) { TileWalls(block, root, view); FinishBuilding(block, view); return; }
            _surfaces.Box(root, "Floor", new Vector3(cx, 0.01f, cz), new Vector3(w, 0.02f, d), TileOf("buildingFloor"), Tint("buildingFloor"));

            var walls = new[]
            {
                ("North", Vector3.forward, new Vector3(cx, 0f, z1 - t / 2f), new Vector2(w, t)),
                ("South", Vector3.back, new Vector3(cx, 0f, z0 + t / 2f), new Vector2(w, t)),
                ("East", Vector3.right, new Vector3(x1 - t / 2f, 0f, cz), new Vector2(t, d - 2f * t)),
                ("West", Vector3.left, new Vector3(x0 + t / 2f, 0f, cz), new Vector2(t, d - 2f * t)),
            };
            foreach (var (name, outward, at, size) in walls)
            {
                var full = _surfaces.Box(root, "Wall " + name, at + Vector3.up * h / 2f, new Vector3(size.x, h, size.y), TileOf(block.Surface), Tint(block.Surface)).gameObject;
                GameObject lowWall = null;
                if (low > 0f)
                {
                    lowWall = _surfaces.Box(root, "Wall " + name + " Low", at + Vector3.up * low / 2f, new Vector3(size.x, low, size.y), TileOf(block.Surface), Tint(block.Surface)).gameObject;
                    lowWall.SetActive(false);
                }
                view.Walls.Add((new[] { outward }, full, lowWall));
            }
            FinishBuilding(block, view);
        }

        void FinishBuilding(World3dPlan.Block block, BuildingView view)
        {
            var a = block.Area;
            var center = World3dPlan.ToWorld(a.x + (a.width - 1) / 2f, a.y + (a.height - 1) / 2f, block.Height / 2f);
            var (roof, rise) = Roof(block, center);
            view.Roof = roof.gameObject;
            view.Box = CutawayPlan.BoxOf(a, block.Height + rise);
            _buildings.Add(view);
        }

        /// <summary>건물 정의(15.3 단계 6): 테두리 칸마다 한 칸 벽(문 칸은 비움), 실내에 바닥.</summary>
        void TileWalls(World3dPlan.Block block, Transform root, BuildingView view)
        {
            var a = block.Area;
            var d = block.Def;
            float h = block.Height, low = _b.Cutaway.LowWall;
            var inner = new RectInt(a.x + 1, a.y + 1, a.width - 2, a.height - 2);
            var floorCenter = World3dPlan.ToWorld(inner.x + (inner.width - 1) / 2f, inner.y + (inner.height - 1) / 2f, 0.01f);
            _surfaces.Box(root, "Floor", floorCenter, new Vector3(inner.width, 0.02f, inner.height), TileOf("buildingFloor"), Tint("buildingFloor"));
            for (int y = a.y; y < a.yMax; y++)
                for (int x = a.x; x < a.xMax; x++)
                {
                    var t = new SimTile(x, y);
                    if (!d.IsBorder(t) || d.IsDoor(t)) continue;
                    var normals = new List<Vector3>();
                    if (x == a.x) normals.Add(Vector3.left);
                    if (x == a.xMax - 1) normals.Add(Vector3.right);
                    if (y == a.y) normals.Add(Vector3.forward); // 북쪽(y 감소) = +Z
                    if (y == a.yMax - 1) normals.Add(Vector3.back);
                    var full = _surfaces.Box(root, $"Wall {x},{y}", World3dPlan.ToWorld(x, y, h / 2f), new Vector3(1f, h, 1f), TileOf(block.Surface), Tint(block.Surface)).gameObject;
                    GameObject lowWall = null;
                    if (low > 0f)
                    {
                        lowWall = _surfaces.Box(root, $"Wall {x},{y} Low", World3dPlan.ToWorld(x, y, low / 2f), new Vector3(1f, low, 1f), TileOf(block.Surface), Tint(block.Surface)).gameObject;
                        lowWall.SetActive(false);
                    }
                    view.Walls.Add((normals.ToArray(), full, lowWall));
                }
        }

        /// <summary>
        /// 지붕 걷기 (09 9.17 구현 규칙): 마우스 광선이 닿거나, 고른 주민·그려지는 주민을 가리거나, 실내 보기면
        /// 지붕을 숨기고 카메라를 향한 벽을 낮은 벽으로 바꾼다.
        /// </summary>
        public void UpdateCutaway(Vector3 cameraForward, Ray? hover, List<Vector3> feet, Vector3? selected, bool interiorView)
        {
            if (_b == null) return;
            var cut = _b.Cutaway;
            foreach (var bld in _buildings)
            {
                bool hovered = hover.HasValue && bld.Box.IntersectRay(hover.Value);
                bool selectedHidden = selected.HasValue && CutawayPlan.Occludes(bld.Box, selected.Value, cut.ProbeHeights, cameraForward);
                bool anyHidden = false;
                if (cut.Occluders)
                    for (int k = 0; k < feet.Count && !anyHidden; k++)
                        anyHidden = CutawayPlan.Occludes(bld.Box, feet[k], cut.ProbeHeights, cameraForward);
                bool open = CutawayPlan.Open(hovered, selectedHidden, anyHidden, cut.Occluders, interiorView);
                bld.Open = open;
                bld.Roof.SetActive(!open);
                foreach (var (outward, full, low) in bld.Walls)
                {
                    bool lowered = false;
                    if (open && low != null)
                        for (int k = 0; k < outward.Length && !lowered; k++) lowered = CutawayPlan.FacesCamera(outward[k], cameraForward);
                    full.SetActive(!lowered);
                    if (low != null) low.SetActive(lowered);
                }
            }
        }

        /// <summary>박공지붕: 긴 변을 따라 용마루, 처마는 roofOverhang만큼 나온다.</summary>
        (Transform root, float rise) Roof(World3dPlan.Block block, Vector3 boxCenter)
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
            return (root, rise);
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
