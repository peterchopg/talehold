using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.View.Map;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.World3D
{
    /// <summary>
    /// 등각 도트 2D 비교 시험 (09 9.19): 같은 맵을 손으로 그린 도트 스프라이트로 그린다.
    /// 그림은 Resources/Pixel2D/{Floors,Blocks,Props,Buildings}. 앞뒤는 z = 바닥 점 y × zPerY(아래일수록 카메라 가까이).
    /// </summary>
    public sealed partial class MapView2D : MonoBehaviour
    {
        World3dBalance _b;
        World3dPixel2d _p;
        readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();
        readonly Dictionary<Texture, Material> _floorMats = new Dictionary<Texture, Material>();
        readonly Dictionary<SimTile, SpriteRenderer> _scenery = new Dictionary<SimTile, SpriteRenderer>();
        SimTile? _selectedScenery;
        Material _spriteMat;
        GameObject _placementPreview;
        Sprite _placementSprite;
        readonly List<(BuildingDef building, SpriteRenderer[] closed, SpriteRenderer[] open)> _cutaways =
            new List<(BuildingDef, SpriteRenderer[], SpriteRenderer[])>();

        public MapScenery.Layout Layout { get; private set; }
        public int SpriteCount { get; private set; }
        public int MissingCount { get; private set; }

        /// <summary>시설 레벨이 바뀐 뒤 그린 것을 지우고 다시 그린다 (16.11 단계 9a).</summary>
        public void Rebuild(MapDef map, World3dBalance b, PlaceholderArtBalance art, IReadOnlyList<FurnitureDef> furniture, SiteMarks marks = null)
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(child); else DestroyImmediate(child);
            }
            transform.DetachChildren();
            _placementPreview = null;
            SpriteCount = 0;
            MissingCount = 0;
            Build(map, b, art, furniture, marks);
        }

        public void Build(MapDef map, World3dBalance b, PlaceholderArtBalance art, IReadOnlyList<FurnitureDef> furniture, SiteMarks marks = null)
        {
            _cutaways.Clear();
            _scenery.Clear();
            _b = b;
            _p = b.Pixel2d;
            Layout = MapScenery.Analyze(map, art);
            var grid = map.Grid;
            int margin = Mathf.Max(0, art.Props.Margin);

            // 바닥: 칸마다 그 칸의 바닥 그림 하나, 그림마다 메시 하나로 묶는다
            var flats = World3dPlan.Flats(Layout).ToDictionary(f => f.Tile, f => f.Surface);
            var floorOf = new Dictionary<SimTile, string>();
            for (int y = -margin; y < grid.Height + margin; y++)
                for (int x = -margin; x < grid.Width + margin; x++)
                {
                    var t = new SimTile(x, y);
                    string surface = flats.TryGetValue(t, out var s) ? s : Layout.Inside.Contains(t) ? "ground" : "outside";
                    floorOf[t] = FloorSprite(b.Tiles.TryGetValue(surface, out var tile) ? tile : null);
                }
            var kits = new Dictionary<BuildingDef, (string folder, BuildingKit2D.Kit kit)>();
            var clippedFloors = new List<(string sprite, int[] rect)>();
            foreach (var d in map.Buildings.Where(d => d.Valid))
            {
                string floor = FloorSprite(World3dPlan.PlaceLook(b, d.Place).floor);
                if (floor != null && TryBuildingKit(d, out var folder, out var kit) && Load("Floors", floor) != null)
                {
                    kits.Add(d, (folder, kit));
                    if (BuildingKit2D.HasPorch(d, kit))
                    {
                        var r = d.Rect;
                        int front = BuildingKit2D.RoofFront(d, kit);
                        clippedFloors.Add((floor, new[] { r[0], r[1], r[2], kit.height }));
                        clippedFloors.Add((kit.porchFloor, new[] { r[0], front, r[2], r[3] - kit.height + 1 }));
                    }
                    else clippedFloors.Add((floor, d.Rect));
                    continue;
                }
                World3dPixel2dFoundationPreview preview = null;
                bool clipFloor = FoundationPreviewEnabled(d, out preview) &&
                    !string.IsNullOrEmpty(floor) && !string.IsNullOrEmpty(FloorSprite(preview.UnderFloor));
                if (clipFloor) clippedFloors.Add((floor, d.Rect));
                World3dPixel2dFacade facade = null;
                bool hasFacade = d.Place != null && _p.Facades.TryGetValue(d.Place, out facade);
                int porchStart = hasFacade && facade.PorchStartY > 0 ? facade.PorchStartY + d.LayoutOffset.Y : 0;
                bool porch = hasFacade &&
                    porchStart > 0 && d.Rect[1] + d.Rect[3] - 1 >= porchStart &&
                    !string.IsNullOrEmpty(facade.PorchFloor);
                for (int y = d.Rect[1]; y < d.Rect[1] + d.Rect[3]; y++)
                    for (int x = d.Rect[0]; x < d.Rect[0] + d.Rect[2]; x++)
                        floorOf[new SimTile(x, y)] = clipFloor ? FloorSprite(preview.UnderFloor) :
                            porch && y >= porchStart ? facade.PorchFloor : floor;
            }
            if (marks != null)
                foreach (var (t, sprite) in marks.Floors)
                    if (floorOf.ContainsKey(t) && !Layout.Path.Contains(t)) floorOf[t] = sprite;
            foreach (var group in floorOf.Where(kv => kv.Value != null).GroupBy(kv => kv.Value).OrderBy(g => g.Key, System.StringComparer.Ordinal))
                FloorMesh(group.Key, group.Select(kv => kv.Key));
            foreach (var (sprite, rect) in clippedFloors) ClippedFloorMesh(sprite, rect);
            BuildFarm(map, furniture);

            // 성벽·탑
            var towers = new HashSet<SimTile>(map.Towers.Select(t => SimTile.From(t.Pos)));
            foreach (var t in Layout.Walls.Where(t => !towers.Contains(t)).OrderBy(t => t.Y).ThenBy(t => t.X))
                Block(_p.Blocks.CastleWall, t, Color.white);
            foreach (var t in towers.OrderBy(t => t.Y).ThenBy(t => t.X)) Block(_p.Blocks.Tower, t, Color.white);

            // 건물: 앞벽 낮게·뒤벽 높게(열린 건물, 15.2), 칸막이 중간
            var forward = World3dPlan.CameraForward(b);
            var outward = new List<Vector3>(2);
            foreach (var d in map.Buildings.Where(d => d.Valid))
            {
                if (kits.TryGetValue(d, out var buildingKit))
                {
                    DrawBuildingKit(d, buildingKit.folder, buildingKit.kit);
                    continue;
                }
                var (_, wallHex) = World3dPlan.PlaceLook(b, d.Place);
                var tint = wallHex != null ? PlaceholderArt.Hex(wallHex) : Color.white;
                int x0 = d.Rect[0], y0 = d.Rect[1], x1 = x0 + d.Rect[2] - 1, y1 = y0 + d.Rect[3] - 1;
                World3dPixel2dFoundationPreview foundation = null;
                bool previewFoundation = FoundationPreviewEnabled(d, out foundation);
                if (_p.Blocks.DirectionalWalls && _p.Facades != null &&
                    d.Place != null && _p.Facades.TryGetValue(d.Place, out var facade))
                {
                    if (!Cutaway(d, facade)) Facade(d, facade);
                    continue;
                }
                if (_p.Blocks.DirectionalWalls)
                {
                    foreach (var (a, edgeEnd) in World2dPlan.WallEdges(d))
                    {
                        bool alongX = a.Y == edgeEnd.Y;
                        if (previewFoundation && (alongX ? a.Y == y1 : a.X == x0)) continue;
                        bool inner = alongX ? a.Y != y0 && a.Y != y1 : a.X != x0 && a.X != x1;
                        string wall;
                        if (inner) wall = _p.Blocks.Inner;
                        else
                        {
                            outward.Clear();
                            outward.Add(alongX ? (a.Y == y0 ? Vector3.forward : Vector3.back) :
                                (a.X == x0 ? Vector3.left : Vector3.right));
                            bool low = World3dPlan.WallHeight(outward, forward, 1f, 0f) < 0.5f;
                            wall = low ? _p.Blocks.Low : _p.Blocks.High;
                            int along = alongX ? a.X - x0 : a.Y - y0;
                            int last = alongX ? x1 - x0 : y1 - y0;
                            if (!low && along > 0 && along < last - 1 && _p.Blocks.WindowEvery > 0 &&
                                !string.IsNullOrEmpty(_p.Blocks.HighWindow) &&
                                along % _p.Blocks.WindowEvery == _p.Blocks.WindowEvery / 2)
                                wall = _p.Blocks.HighWindow;
                        }
                        Wall(wall + (alongX ? "_x" : "_y"), a, edgeEnd, tint);
                    }
                    if (previewFoundation) PreviewFoundation(d, foundation);
                    continue;
                }
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var t = new SimTile(x, y);
                        if (!d.IsWall(t)) continue;
                        if (d.IsInterior(t)) { Block(_p.Blocks.Inner, t, tint); continue; }
                        outward.Clear();
                        if (x == x0) outward.Add(Vector3.left);
                        if (x == x1) outward.Add(Vector3.right);
                        if (y == y0) outward.Add(Vector3.forward);
                        if (y == y1) outward.Add(Vector3.back);
                        bool low = World3dPlan.WallHeight(outward, forward, 1f, 0f) < 0.5f;
                        string wall = low ? _p.Blocks.Low : _p.Blocks.High;
                        bool corner = (x == x0 || x == x1) && (y == y0 || y == y1);
                        int along = y == y0 || y == y1 ? x - x0 : y - y0;
                        if (!low && !corner && _p.Blocks.WindowEvery > 0 &&
                            !string.IsNullOrEmpty(_p.Blocks.HighWindow) &&
                            along % _p.Blocks.WindowEvery == _p.Blocks.WindowEvery / 2)
                            wall = _p.Blocks.HighWindow;
                        Block(wall, t, tint);
                    }
            }

            // 공사 표시 (16.11 단계 9b·9c): 공사 칸 비계(그림이 없으면 나무색 블록), 현장 자재·손수레, 빈 부지 표지판
            if (marks != null)
            {
                var look = _p.Construction;
                if (!string.IsNullOrEmpty(look?.Scaffold))
                    foreach (var t in marks.Scaffold.OrderBy(t => t.Y).ThenBy(t => t.X)) Prop(look.Scaffold, t.X, t.Y, 0f);
                else if (!string.IsNullOrEmpty(_p.Blocks.Scaffold))
                {
                    var scaffoldTint = PlaceholderArt.Hex(_p.Blocks.ScaffoldTint);
                    foreach (var t in marks.Scaffold.OrderBy(t => t.Y).ThenBy(t => t.X)) Block(_p.Blocks.Scaffold, t, scaffoldTint);
                }
                foreach (var (t, prop) in marks.Props) Prop(prop, t.X, t.Y, 0f);
            }

            // 가구·의자
            if (furniture != null)
                foreach (var f in map.Furniture)
                {
                    var def = furniture.FirstOrDefault(d => d.Id == f.Type);
                    if (def == null || f.Pos == null) continue;
                    if (def.Id == "crop" && _farmPlants.ContainsKey(SimTile.From(f.Pos))) continue;
                    if (_p.Props.TryGetValue(def.Id, out var sprite)) Prop(sprite, f.Pos[0], f.Pos[1], 0f);
                    if (_p.SeatProps.TryGetValue(def.Id, out var seatSprite))
                        foreach (var s in def.Seats) Prop(seatSprite, f.Pos[0] + s.Offset[0], f.Pos[1] + s.Offset[1], 0.05f);
                }

            // 나무: 맵 해석의 나무 자리에 차례로 고른 나무 그림
            var trees = Layout.Props.Where(p => p.Kind == "tree").ToList();
            for (int i = 0; i < trees.Count && _p.Trees.Count > 0; i++)
            {
                var tree = trees[i];
                AddScenery(tree, _p.Trees[tree.Dir % _p.Trees.Count]);
            }
            foreach (var rock in Layout.Props.Where(p => p.Kind == MapScenery.RockKind))
                AddScenery(rock, RockSprite(rock.Tile));
        }

        internal static string RockSprite(SimTile tile) =>
            MapScenery.Noise(tile.X + 27, tile.Y + 53) < 0.5f ? "rock_round" : "rock_ridge";

        void AddScenery(MapScenery.Prop prop, string sprite)
        {
            var renderer = Prop(sprite, prop.X, prop.Y, 0f);
            if (renderer == null) return;
            _scenery[prop.Tile] = renderer;
            if (_selectedScenery == prop.Tile) renderer.color = new Color(1f, 0.84f, 0.55f);
        }

        public SimTile? PickScenery(Vector3 world)
        {
            SimTile? picked = null;
            float nearest = float.PositiveInfinity;
            foreach (var pair in _scenery)
            {
                var r = pair.Value;
                if (r.transform.position.z >= nearest || !r.bounds.Contains(new Vector3(world.x, world.y, r.bounds.center.z)))
                    continue;
                picked = pair.Key;
                nearest = r.transform.position.z;
            }
            return picked;
        }

        public void SelectScenery(SimTile? tile)
        {
            if (_selectedScenery.HasValue && _scenery.TryGetValue(_selectedScenery.Value, out var old))
                old.color = Color.white;
            _selectedScenery = tile;
            if (tile.HasValue && _scenery.TryGetValue(tile.Value, out var next))
                next.color = new Color(1f, 0.84f, 0.55f);
        }

        public void RemoveScenery(SimTile tile)
        {
            if (!_scenery.Remove(tile, out var renderer)) return;
            Layout.Props.RemoveAll(p => p.Tile == tile && (p.Kind == MapScenery.TreeKind || p.Kind == MapScenery.RockKind));
            renderer.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(renderer.gameObject);
            else DestroyImmediate(renderer.gameObject);
            SpriteCount--;
        }

        public void ShowPlacement(IReadOnlyList<SimTile> tiles, bool blocked)
        {
            if (tiles == null || tiles.Count == 0)
            {
                if (_placementPreview != null)
                {
                    _placementPreview.SetActive(false);
                    if (Application.isPlaying) Destroy(_placementPreview);
                    else DestroyImmediate(_placementPreview);
                    _placementPreview = null;
                }
                return;
            }

            if (_placementSprite == null)
            {
                var texture = new Texture2D(64, 32, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                var pixels = new Color32[64 * 32];
                for (int y = 0; y < 32; y++)
                    for (int x = 0; x < 64; x++)
                    {
                        int distance = Mathf.Abs(2 * x - 63) + 2 * Mathf.Abs(2 * y - 31);
                        if (distance < 64) pixels[y * 64 + x] = new Color32(255, 255, 255, distance > 55 ? (byte)235 : (byte)153);
                    }
                texture.SetPixels32(pixels);
                texture.Apply();
                _placementSprite = Sprite.Create(texture, new Rect(0, 0, 64, 32), new Vector2(0.5f, 0.5f), World2dPlan.PixelsPerUnit);
            }

            if (_placementPreview == null)
            {
                _placementPreview = new GameObject("Facility placement");
                _placementPreview.transform.SetParent(transform, false);
            }
            var root = _placementPreview.transform;
            while (root.childCount < tiles.Count)
            {
                var marker = new GameObject("Placement tile").AddComponent<SpriteRenderer>();
                marker.transform.SetParent(root, false);
                marker.sharedMaterial = _spriteMat;
                marker.sprite = _placementSprite;
            }
            for (int i = 0; i < root.childCount; i++)
            {
                var marker = root.GetChild(i).GetComponent<SpriteRenderer>();
                marker.gameObject.SetActive(i < tiles.Count);
                if (i >= tiles.Count) continue;
                var tile = tiles[i];
                var position = World2dPlan.ToWorld(tile.X, tile.Y);
                position.z = _p.FloorZ - 0.02f;
                marker.transform.position = position;
                marker.color = blocked ? new Color(1f, 0.18f, 0.15f) : Color.white;
            }
        }

        void OnDestroy()
        {
            if (_placementSprite == null) return;
            var texture = _placementSprite.texture;
            if (Application.isPlaying) { Destroy(_placementSprite); Destroy(texture); }
            else { DestroyImmediate(_placementSprite); DestroyImmediate(texture); }
        }

        string FloorSprite(string tileId) => tileId != null && _p.Floors.TryGetValue(tileId, out var s) ? s : null;

        /// <summary>승인한 Lv1 외관·실내의 Main 화면 표시 시험. 다른 단계는 기존 방향별 벽을 쓴다.</summary>
        bool Cutaway(BuildingDef building, World3dPixel2dFacade facade)
        {
            var look = facade.Cutaway;
            if (look == null || building.Rect[2] != look.RectWidth || building.Rect[3] != look.RectHeight ||
                look.Scale <= 0f || string.IsNullOrEmpty(look.Closed) || string.IsNullOrEmpty(look.Open)) return false;
            var closed = Load("Buildings", look.Closed);
            var open = Load("Buildings", look.Open);
            if (closed == null || open == null) return false;
            int x0 = building.Rect[0], y0 = building.Rect[1];
            var center = World2dPlan.ToWorld(x0 + (building.Rect[2] - 1) * 0.5f,
                y0 + (building.Rect[3] - 1) * 0.5f);
            var at = center + new Vector3(look.OffsetX, look.OffsetY);
            var closedRenderer = Place("Building closed " + building.Place, closed,
                new Vector3(at.x, at.y, look.ClosedZ), Color.white).GetComponent<SpriteRenderer>();
            var openRenderer = Place("Building open " + building.Place, open,
                new Vector3(at.x, at.y, look.OpenZ), Color.white).GetComponent<SpriteRenderer>();
            closedRenderer.transform.localScale = Vector3.one * look.Scale;
            openRenderer.transform.localScale = Vector3.one * look.Scale;
            openRenderer.enabled = false;
            _cutaways.Add((building, new[] { closedRenderer }, new[] { openRenderer }));
            return true;
        }

        public void SetCutawayTarget(Vector3 target)
        {
            var tile = World2dPlan.ToTile(target);
            foreach (var (building, closed, open) in _cutaways)
            {
                var rect = building.Rect;
                bool withinWall = tile.X >= rect[0] && tile.X < rect[0] + rect[2] &&
                    tile.Y >= rect[1] && tile.Y < rect[1] + rect[3];
                bool isOpen = !closed[0].enabled;
                bool showOpen = building.IsInterior(tile) || (isOpen && withinWall);
                if (showOpen == isOpen) continue;
                foreach (var part in closed) part.enabled = !showOpen;
                foreach (var part in open) part.enabled = showOpen;
            }
        }

        Sprite Load(string folder, string name)
        {
            string key = folder + "/" + name;
            if (_sprites.TryGetValue(key, out var s)) return s;
            s = Resources.Load<Sprite>("Pixel2D/" + key);
            if (s == null) { MissingCount++; Debug.LogWarning($"[Pixel2D] 그림 없음: {key}"); }
            _sprites[key] = s;
            return s;
        }

        /// <summary>바닥 마름모 메시: 칸 가운데마다 2×1 유닛 사각형, 그림 한 장 전체를 UV로.</summary>
        void FloorMesh(string name, IEnumerable<SimTile> tiles)
        {
            var sprite = Load("Floors", name);
            if (sprite == null) return;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            foreach (var t in tiles)
            {
                var c = World2dPlan.ToWorld(t.X, t.Y);
                c.z = _p.FloorZ;
                int i = verts.Count;
                verts.Add(c + new Vector3(-1f, -0.5f)); uvs.Add(new Vector2(0, 0));
                verts.Add(c + new Vector3(-1f, 0.5f)); uvs.Add(new Vector2(0, 1));
                verts.Add(c + new Vector3(1f, 0.5f)); uvs.Add(new Vector2(1, 1));
                verts.Add(c + new Vector3(1f, -0.5f)); uvs.Add(new Vector2(1, 0));
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            AddFloorMesh("Floor " + name, sprite, verts, uvs, tris);
        }

        void AddFloorMesh(string name, Sprite sprite, List<Vector3> verts, List<Vector2> uvs, List<int> tris)
        {
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            var go = new GameObject("Floor " + name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = FloorMaterial(sprite.texture);
        }

        bool TryBuildingKit(BuildingDef building, out string folder, out BuildingKit2D.Kit kit)
        {
            folder = null;
            kit = null;
            if (building.Place == null || _p.BuildingKits == null ||
                !_p.BuildingKits.TryGetValue(building.Place, out var id) || string.IsNullOrEmpty(id)) return false;

            string resourceFolder = "Buildings/" + id;
            folder = resourceFolder;
            var manifest = Resources.Load<TextAsset>("Pixel2D/" + resourceFolder + "/kit");
            if (manifest == null) return false;
            kit = JsonUtility.FromJson<BuildingKit2D.Kit>(manifest.text);
            if (!BuildingKit2D.Fits(building, kit) || kit.pieces == null) return false;
            var pieces = kit.pieces;
            var placements = BuildingKit2D.Place(building, kit).Concat(BuildingKit2D.Exterior(building, kit))
                .Concat(BuildingKit2D.Roofs(building, kit));
            if (kit.frontRails && !BuildingKit2D.HasPorch(building, kit))
                placements = placements.Concat(BuildingKit2D.Rails(building, kit));
            return placements.Select(p => p.id).Distinct().All(name =>
            {
                var piece = pieces.FirstOrDefault(p => p != null && p.id == name);
                return piece != null && LoadKitSprite(resourceFolder, piece) != null;
            }) && (!BuildingKit2D.HasPorch(building, kit) || Load("Floors", kit.porchFloor) != null);
        }

        Sprite LoadKitSprite(string folder, BuildingKit2D.Piece piece)
        {
            if (string.IsNullOrEmpty(piece.sprite)) return Load(folder, piece.id);
            int split = piece.sprite.LastIndexOf('/');
            return split > 0 ? Load(piece.sprite.Substring(0, split), piece.sprite.Substring(split + 1)) : null;
        }

        void DrawBuildingKit(BuildingDef building, string folder, BuildingKit2D.Kit kit)
        {
            foreach (var (id, at, end) in BuildingKit2D.Place(building, kit))
                PlaceKitPiece(folder, kit, id, at, end, "Building kit " + building.Place + " " + id);

            var closed = new List<SpriteRenderer>();
            foreach (var (id, at, end) in BuildingKit2D.Exterior(building, kit))
                closed.Add(PlaceKitPiece(folder, kit, id, at, end, "Building exterior " + building.Place + " " + id));
            foreach (var (id, at, end) in BuildingKit2D.Roofs(building, kit))
            {
                var roof = kit.pieces.First(p => p != null && p.id == id);
                string name = id.StartsWith("roof_annex") ? building.Place + " annex" : building.Place;
                closed.Add(PlaceKitRoof(name, folder, roof, at.X, at.Y, end.Y));
            }
            var open = new List<SpriteRenderer>();
            if (kit.frontRails && !BuildingKit2D.HasPorch(building, kit))
                foreach (var (id, at, end) in BuildingKit2D.Rails(building, kit))
                {
                    var rail = PlaceKitPiece(folder, kit, id, at, end, "Building open " + building.Place + " " + id);
                    rail.enabled = false;
                    open.Add(rail);
                }
            _cutaways.Add((building, closed.ToArray(), open.ToArray()));
        }

        SpriteRenderer PlaceKitRoof(string name, string folder, BuildingKit2D.Piece roof, int x, int north, int south)
        {
            var origin = World2dPlan.ToWorld(x, north);
            var front = World2dPlan.ToWorld(x, south);
            var sprite = LoadKitSprite(folder, roof);
            var offset = BuildingKit2D.PivotOffset(sprite, roof);
            // Sort each roof ahead of its interior, with the nearer hall roof covering the seam.
            return Place("Building roof " + name, sprite,
                new Vector3(origin.x + offset.x, origin.y + offset.y, (front.y - 0.5f) * _p.ZPerY),
                Color.white).GetComponent<SpriteRenderer>();
        }

        SpriteRenderer PlaceKitPiece(string folder, BuildingKit2D.Kit kit, string id, SimTile at, SimTile end, string name)
        {
            var piece = kit.pieces.First(p => p != null && p.id == id);
            var sprite = LoadKitSprite(folder, piece);
            var start = World2dPlan.ToWorld(at.X, at.Y);
            var finish = World2dPlan.ToWorld(end.X, end.Y);
            var offset = BuildingKit2D.PivotOffset(sprite, piece);
            float drop = id.StartsWith("foundation_", System.StringComparison.Ordinal)
                ? kit.foundationDrop / World2dPlan.PixelsPerUnit : 0f;
            float depth = (start.y + finish.y) * 0.5f * _p.ZPerY;
            if (id == "post") depth -= (0.25f * _p.ZPerY + 0.0001f);
            return Place(name, sprite, new Vector3(start.x + offset.x, start.y + offset.y - drop, depth),
                Color.white).GetComponent<SpriteRenderer>();
        }

        /// <summary>기단 중심선 바깥의 목재 바닥 반 칸을 잘라, 기존 지면이 그대로 보이게 한다.</summary>
        void ClippedFloorMesh(string name, int[] rect)
        {
            var sprite = Load("Floors", name);
            if (sprite == null) return;
            int x0 = rect[0], y0 = rect[1], x1 = x0 + rect[2] - 1, y1 = y0 + rect[3] - 1;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float minX = Mathf.Max(x - 0.5f, x0), maxX = Mathf.Min(x + 0.5f, x1);
                    float minY = Mathf.Max(y - 0.5f, y0), maxY = Mathf.Min(y + 0.5f, y1);
                    if (minX >= maxX || minY >= maxY) continue;
                    var c = World2dPlan.ToWorld(x, y);
                    int start = verts.Count;
                    var corners = new[] {
                        World2dPlan.ToWorld(minX, minY), World2dPlan.ToWorld(maxX, minY),
                        World2dPlan.ToWorld(maxX, maxY), World2dPlan.ToWorld(minX, maxY)
                    };
                    foreach (var p in corners)
                    {
                        verts.Add(new Vector3(p.x, p.y, _p.FloorZ - 0.001f));
                        uvs.Add(new Vector2((p.x - c.x + 1f) * 0.5f, p.y - c.y + 0.5f));
                    }
                    tris.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
                }
            AddFloorMesh("Clipped floor " + name, sprite, verts, uvs, tris);
        }

        Material FloorMaterial(Texture tex)
        {
            if (_floorMats.TryGetValue(tex, out var m)) return m;
            // 스프라이트 셰이더(빛 없음, 알파 섞기): 마름모 바깥의 투명이 이웃 칸을 덮지 않는다
            m = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")) { name = "Floor " + tex.name };
            m.SetTexture("_MainTex", tex);
            _floorMats[tex] = m;
            return m;
        }

        /// <summary>벽 블록: 그림 기준점(아래 가운데) = 칸 마름모의 아래 꼭짓점. 앞뒤는 칸 가운데 y로.</summary>
        void Block(string name, SimTile t, Color tint)
        {
            var sprite = Load("Blocks", name);
            if (sprite == null) return;
            var c = World2dPlan.ToWorld(t.X, t.Y);
            Place("Block " + name, sprite, new Vector3(c.x, c.y - 0.5f, c.y * _p.ZPerY), tint);
        }

        /// <summary>한 칸 간격의 벽 구간. 두 방향의 끝점이 같은 바닥 점에서 만나도록 놓는다.</summary>
        void Wall(string name, SimTile a, SimTile b, Color tint)
        {
            var sprite = Load("Blocks", name);
            if (sprite == null) return;
            var c = World2dPlan.ToWorld((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f);
            Place("Wall " + name, sprite, new Vector3(c.x, c.y - 0.75f, c.y * _p.ZPerY), tint);
        }

        bool FoundationPreviewEnabled(BuildingDef building, out World3dPixel2dFoundationPreview preview)
        {
            preview = null;
#if UNITY_EDITOR
            if (System.Environment.GetCommandLineArgs().Contains("-snapshotNoFoundation")) return false;
#endif
            return _p.Blocks.DirectionalWalls && _p.FoundationPreviews != null && building.Place != null &&
                _p.FoundationPreviews.TryGetValue(building.Place, out preview) &&
                preview.RectWidth == building.Rect[2] && preview.RectHeight == building.Rect[3] &&
                FoundationReady(preview);
        }

        bool FoundationReady(World3dPixel2dFoundationPreview preview) => preview != null &&
            FoundationPieceReady(preview.X) && FoundationPieceReady(preview.Y) &&
            FoundationPieceReady(preview.Corner) && FoundationPieceReady(preview.Threshold);

        bool FoundationPieceReady(World3dPixel2dFoundationPiece piece) =>
            piece != null && !string.IsNullOrEmpty(piece.Sprite) && Load("Blocks", piece.Sprite) != null;

        /// <summary>앞쪽 두 변의 1칸 부품을 늘리지 않고 놓는다. 모서리는 두 첫 구간을 대신한다.</summary>
        void PreviewFoundation(BuildingDef building, World3dPixel2dFoundationPreview preview)
        {
            int x0 = building.Rect[0], y0 = building.Rect[1];
            int x1 = x0 + building.Rect[2] - 1, y1 = y0 + building.Rect[3] - 1;
            FoundationPiece(preview.Corner, x0, y1, preview.AnchorDrop);
            for (int x = x0 + 1; x < x1; x++)
            {
                var a = new SimTile(x, y1);
                var b = new SimTile(x + 1, y1);
                bool doorway = building.Doors.Any(door => door != null && door.Length == 2 &&
                    door[1] == y1 && (door[0] == x || door[0] == x + 1));
                if (doorway) FoundationPiece(preview.Threshold, x, y1, preview.AnchorDrop);
                else if (building.IsWall(a) && building.IsWall(b))
                    FoundationPiece(preview.X, x, y1, preview.AnchorDrop);
            }
            for (int y = y0; y < y1 - 1; y++)
            {
                var a = new SimTile(x0, y);
                var b = new SimTile(x0, y + 1);
                if (building.IsWall(a) && building.IsWall(b))
                    FoundationPiece(preview.Y, x0, y, preview.AnchorDrop);
            }
        }

        void FoundationPiece(World3dPixel2dFoundationPiece piece, int x, int y, float drop)
        {
            var sprite = Load("Blocks", piece.Sprite);
            var c = World2dPlan.ToWorld(x, y);
            float ppu = World2dPlan.PixelsPerUnit;
            // PNG의 접합점은 좌상단 기준, Unity 피벗은 좌하단 기준이다.
            // 임포트 피벗이 달라도 접합점은 같은 게임 격자점에 오게 한다.
            float offsetX = (sprite.pivot.x - piece.AnchorX) / ppu;
            float offsetY = (sprite.pivot.y - (sprite.rect.height - piece.AnchorY)) / ppu;
            Place("Foundation " + piece.Sprite, sprite,
                new Vector3(c.x + offsetX, c.y - drop + offsetY, c.y * _p.ZPerY), Color.white);
        }

        /// <summary>긴 방향별 벽을 한 구간으로 그린다. 칸막이와 문은 맵의 통행 구조를 그대로 따른다.</summary>
        void Facade(BuildingDef building, World3dPixel2dFacade facade)
        {
            int porchStart = facade.PorchStartY > 0 ? facade.PorchStartY + building.LayoutOffset.Y : 0;
            int x0 = building.Rect[0], y0 = building.Rect[1];
            int x1 = x0 + building.Rect[2] - 1, y1 = y0 + building.Rect[3] - 1;
            foreach (var run in World2dPlan.WallRuns(building))
            {
                bool inner = run.AlongX ? run.Start.Y != y0 && run.Start.Y != y1 :
                    run.Start.X != x0 && run.Start.X != x1;
                if (inner)
                {
                    FacadeSpan(run.AlongX ? facade.LowX : facade.LowY, run.Start, run.End,
                        run.AlongX, facade.SpanTiles, facade.BaselinePixels, 1f);
                    continue;
                }

                // 별채의 칸막이가 뒤벽에 닿는 지점은 실제 증축 접합부다.
                var breaks = new List<int> { run.AlongX ? run.Start.X : run.Start.Y };
                if (run.AlongX)
                    foreach (var partition in building.Partitions)
                        if (partition != null && partition.Length == 4 && partition[0] == partition[2] &&
                            partition[0] > run.Start.X && partition[0] < run.End.X)
                            breaks.Add(partition[0]);
                if (!run.AlongX && porchStart > 0 && y1 >= porchStart &&
                    porchStart - 1 > run.Start.Y && porchStart - 1 < run.End.Y)
                    breaks.Add(porchStart - 1);
                breaks.Add(run.AlongX ? run.End.X : run.End.Y);
                breaks = breaks.Distinct().OrderBy(v => v).ToList();
                for (int i = 0; i < breaks.Count - 1; i++)
                {
                    var a = run.AlongX ? new SimTile(breaks[i], run.Start.Y) : new SimTile(run.Start.X, breaks[i]);
                    var b = run.AlongX ? new SimTile(breaks[i + 1], run.Start.Y) : new SimTile(run.Start.X, breaks[i + 1]);
                    bool porch = porchStart > 0 && y1 >= porchStart &&
                        (run.AlongX ? run.Start.Y >= porchStart : a.Y >= porchStart - 1);
                    bool low = porch || (run.AlongX ? run.Start.Y == y1 : run.Start.X == x0);
                    string name = run.AlongX ? (low ? facade.LowX : facade.HighX) :
                        (low ? facade.LowY : facade.HighY);
                    bool annex = run.AlongX && !low && run.Start.Y == y0 &&
                        building.Partitions.Any(p => p != null && p.Length == 4 && p[0] == p[2] && b.X <= p[0]);
                    FacadeSpan(name, a, b, run.AlongX, facade.SpanTiles, facade.BaselinePixels,
                        porch ? facade.PorchWallHeightScale : annex ? facade.AnnexHeightScale : 1f);
                }
            }
            if (porchStart > 0 && y1 >= porchStart && !string.IsNullOrEmpty(facade.PorchPost))
            {
                Block(facade.PorchPost, new SimTile(x0, porchStart - 1), Color.white);
                Block(facade.PorchPost, new SimTile(x1, porchStart - 1), Color.white);
            }
            if (!string.IsNullOrEmpty(facade.Door))
                foreach (var door in building.Doors)
                    if (door != null && door.Length == 2 && door[1] == y1 && door[0] > x0 && door[0] < x1)
                    {
                        var c = World2dPlan.ToWorld(door[0], door[1]);
                        FacadeSpan(facade.Door, new SimTile(door[0], door[1]),
                            new SimTile(door[0] + 2, door[1]), true, 2, facade.DoorBaselinePixels, 1f, c);
                    }
        }

        /// <summary>원본의 2:1 기단 기울기를 유지하며 길이만 바꾸는 사선 메시.</summary>
        void FacadeSpan(string name, SimTile a, SimTile b, bool alongX, float sourceTiles, int baselinePixels,
            float heightScale,
            Vector3? anchor = null)
        {
            var sprite = Load("Blocks", name);
            if (sprite == null || sourceTiles <= 0) return;
            var c = anchor ?? World2dPlan.ToWorld((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f);
            float width = sprite.rect.width / World2dPlan.PixelsPerUnit;
            float height = sprite.rect.height / World2dPlan.PixelsPerUnit;
            float stretch = (alongX ? b.X - a.X : b.Y - a.Y) / (float)sourceTiles;
            float shear = (alongX ? 0.5f : -0.5f) * (stretch - 1f);
            float left = -width * 0.5f, right = width * 0.5f;
            float bottom = -height * 0.5f, top = height * 0.5f;
            Vector3 Vertex(float x, float y)
            {
                float shifted = y + x * shear;
                float baseY = bottom + baselinePixels / World2dPlan.PixelsPerUnit +
                    (alongX ? 0.5f : -0.5f) * stretch * x;
                return new Vector3(x * stretch, baseY + (shifted - baseY) * heightScale);
            }
            var mesh = new Mesh { name = "Facade " + name };
            mesh.vertices = new[] {
                Vertex(left, bottom), Vertex(left, top),
                Vertex(right, top), Vertex(right, bottom)
            };
            var rect = sprite.textureRect;
            float u0 = rect.xMin / sprite.texture.width, u1 = rect.xMax / sprite.texture.width;
            float v0 = rect.yMin / sprite.texture.height, v1 = rect.yMax / sprite.texture.height;
            mesh.uv = new[] { new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            var go = new GameObject("Facade " + name);
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(c.x, c.y - 0.75f + height * 0.5f - baselinePixels / World2dPlan.PixelsPerUnit,
                c.y * _p.ZPerY);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = FloorMaterial(sprite.texture);
            SpriteCount++;
        }

        /// <summary>가구·나무: 그림 기준점(아래 가운데) = 칸 가운데에서 바닥 마름모 아래로 조금. lift는 앞뒤 순서 보정.</summary>
        SpriteRenderer Prop(string name, float x, float y, float lift)
        {
            var sprite = Load("Props", name);
            if (sprite == null) return null;
            var c = World2dPlan.ToWorld(x, y);
            return Place("Prop " + name, sprite, new Vector3(c.x, c.y - _p.PropDrop, (c.y + lift) * _p.ZPerY), Color.white)
                .GetComponent<SpriteRenderer>();
        }

        /// <summary>시설이 커지거나 줄어든 순간의 먼지 (16.11). 다시 그리기 뒤에 부른다.</summary>
        public void Dust(IEnumerable<SimTile> tiles)
        {
            var look = _p?.Construction;
            if (look == null || string.IsNullOrEmpty(look.Dust)) return;
            var sprite = Load("Props", look.Dust);
            if (sprite == null) return;
            foreach (var t in tiles)
            {
                var c = World2dPlan.ToWorld(t.X, t.Y);
                var go = Place("Dust", sprite, new Vector3(c.x, c.y - _p.PropDrop, (c.y - 0.5f) * _p.ZPerY), Color.white);
                go.AddComponent<DustPuff>().Seconds = look.DustSeconds;
            }
        }

        GameObject Place(string name, Sprite sprite, Vector3 at, Color tint)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            var sr = go.AddComponent<SpriteRenderer>();
            if (_spriteMat == null) _spriteMat = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")) { name = "Pixel2D Sprite" };
            sr.sharedMaterial = _spriteMat;
            sr.sprite = sprite;
            sr.color = tint;
            SpriteCount++;
            return go;
        }
    }
}
