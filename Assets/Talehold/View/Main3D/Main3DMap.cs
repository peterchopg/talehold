using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.View.World3D;
using UnityEngine;
using UnityEngine.Rendering;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 맵 정의 → 칠한 디오라마(09 9.0.12 표): 섞임 지도 지형, 숲 띠, 성벽·탑, 시설 외관, 소품.
    /// 시설이 바뀌면 Rebuild로 건물·소품만 다시 놓는다(지형은 그대로).
    /// </summary>
    public sealed partial class Main3DMap : MonoBehaviour
    {
        Main3DArt _art;
        Main3DConfig _cfg;
        Main3DCamera _cam;
        Transform _static, _dynamic;
        readonly List<(string place, RectInt area)> _places = new List<(string, RectInt)>();

        /// <summary>그 칸에 놓인 건물의 장소 ID(07 7.3 Main3D 2층 시설 고르기). 없으면 null.</summary>
        public string PlaceAt(SimTile t)
        {
            foreach (var (place, area) in _places)
                if (t.X >= area.xMin && t.X < area.xMax && t.Y >= area.yMin && t.Y < area.yMax) return place;
            return null;
        }

        /// <summary>가구 정의(furniture.json). 부트스트랩이 Build 전에 넣는다.</summary>
        public IReadOnlyList<FurnitureDef> FurnitureDefs = new FurnitureDef[0];
        readonly Dictionary<string, Transform> _interiors = new Dictionary<string, Transform>();
        readonly Dictionary<string, GameObject> _facadeObjects = new Dictionary<string, GameObject>();
        /// <summary>조립 건물 장소(09 9.0.6): 열린 단면 벽 대신 조립 건물의 허리 아래 벽이 늘 보인다.</summary>
        readonly HashSet<string> _modular = new HashSet<string>();
        /// <summary>여닫는 문짝들(09 9.0.6). 다시 지을 때 새로 모은다.</summary>
        public readonly List<ModularBuilding.Door> Doors = new List<ModularBuilding.Door>();
        MapDef _mapDef;

        /// <summary>
        /// 건물을 연다/닫는다(15.2 3D 보기 규칙): 열면 외관을 숨기고 실내(바닥·허리벽·가구)를 보인다.
        /// 상태가 바뀔 때만 부른다.
        /// </summary>
        public void SetOpen(string place, bool open)
        {
            if (place == null) return;
            if (_interiors.TryGetValue(place, out var inside) && inside != null) inside.gameObject.SetActive(open);
            if (_facadeObjects.TryGetValue(place, out var facade) && facade != null) facade.SetActive(!open);
        }

        public RectInt? AreaOf(string place)
        {
            foreach (var (p, area) in _places) if (p == place) return area;
            return null;
        }
        MapScenery.Layout _groundLayout;
        TerrainData _runtimeTerrainData;
        Terrain _borrowedTerrain;
        TerrainData _borrowedTerrainData;

        const float WallHeight = 2.4f, TowerHeight = 4.0f, BuildingHeight = 3.8f, AlphaPerTile = 4f;

        /// <param name="baked">에디터 도구가 장면에 구워 둔 지형(같은 맵이면 그대로 쓴다). 빌드에서는 장면에 지형이 있어야 지형 셰이더가 빠지지 않는다.</param>
        public void Build(MapDef map, PlaceholderArtBalance art, World3dBalance w3, Main3DArt look, Main3DConfig cfg, Main3DCamera cam, Terrain baked = null, World world = null)
        {
            _art = look; _cfg = cfg; _cam = cam;
            _wallKinds = new HashSet<string>(art?.Props?.WallKinds ?? new List<string>()); // 울타리 종류 (15 울타리)
            Rebuild(map, art, w3, baked, world);
        }

        void BuildStatic(MapDef map, MapScenery.Layout layout, Terrain baked)
        {
            if (_static != null)
            {
                _cam.NightSwaps.RemoveAll(s => s.r == null || s.r.transform.IsChildOf(_static));
                _static.gameObject.SetActive(false);
                Main3DPlan.Kill(_static.gameObject);
                ReleaseTerrain();
            }
            _static = new GameObject("Static").transform; _static.SetParent(transform, false);
            if (baked != null && (map.OldGrowth != null || map.Terrain != null))
            {
                baked.gameObject.SetActive(false);
                baked = null;
            }
            _terrain = baked != null ? baked : CreateTerrain(map, layout, _art, _cfg, _static, null);
            if (baked != null)
            {
                _borrowedTerrain = baked;
                _borrowedTerrainData = baked.terrainData;
                _runtimeTerrainData = Instantiate(_borrowedTerrainData);
                _terrain.terrainData = _runtimeTerrainData;
                baked.gameObject.SetActive(true);
            }
            else
            {
                _runtimeTerrainData = _terrain.terrainData;
                _groundLayout = layout;
            }
            BuildForest(map);
            var gatePiers = map.OldGrowth == null ? null : BuildOldGrowthGate(map, layout);
            BuildWalls(map, layout, gatePiers);
            if (map.OldGrowth != null) BuildOldGrowthLandscape(map, layout);
            BuildRegionalScenery(map);
        }

        // ───────── 공사 표시 (09 9.0.6 공사) ─────────

        Transform _construction;
        int _constructionKey = int.MinValue;

        /// <summary>
        /// 공사 층: 공사 줄의 현장마다 비계·자재 더미·손수레, 새로 짓는 조립 건물은 진행 단계만큼(기단·허리 벽 → 위 벽 → 지붕),
        /// 빈 부지에는 표지. 단계가 바뀔 때만 다시 짓는다(매 프레임 부름, 할당 없음).
        /// </summary>
        public void UpdateConstruction(Talehold.Sim.Core.World world)
        {
            if (world?.Map == null || _cfg == null) return;
            var fac = world.Map.Facilities;
            int key = 17;
            for (int i = 0; i < fac.Queue.Count; i++)
            {
                var s = fac.Queue[i];
                float p = s.RequiredMinutes > 0 ? s.WorkMinutes / s.RequiredMinutes : 1f;
                key = key * 31 + s.Def.Id.GetHashCode() * 7 + s.TargetLevel * 3 + Main3DPlan.ConstructionStage(p, _cfg.construction.stages);
                key = key * 31 + PileBundles(s); // 받은 자재 (20.4 3단계)
            }
            for (int i = 0; i < fac.All.Count; i++) key = key * 31 + fac.All[i].Level;
            if (key == _constructionKey && _construction != null) return;
            _constructionKey = key;
            BuildConstruction(world);
        }

        void BuildConstruction(Talehold.Sim.Core.World world)
        {
            if (_construction != null) Main3DPlan.Kill(_construction.gameObject);
            _construction = new GameObject("Construction").transform;
            _construction.SetParent(transform, false);
            var c = _cfg.construction;
            var map = world.Map;
            foreach (var site in map.Facilities.Queue)
            {
                var entry = map.Facilities.Find(site.Def.Id);
                if (entry == null) continue;
                var target = site.Def.Level(site.TargetLevel)?.Building;
                int[] rect = MapComposer.ShiftRect(target != null && target.Valid ? target.Rect : site.Def.Plot, site.PlacementOffset ?? entry.Offset);
                float progress = site.RequiredMinutes > 0 ? site.WorkMinutes / site.RequiredMinutes : 1f;
                int stage = Main3DPlan.ConstructionStage(progress, c.stages);
                // 새로 짓는 건물(레벨 0): 조립 건물이 단계만큼 드러난다
                if (entry.Level == 0 && target != null && target.Valid && _cfg.IsModular(site.Def.Id))
                {
                    var def = MapComposer.Translate(target, site.Def.Id, site.PlacementOffset ?? entry.Offset);
                    var built = ModularBuilding.Build(_construction, def, _cfg.modular, _cfg.LookOf(site.Def.Id), _art, new List<SimTile>(),
                        (parent, id, pos, yaw, height) => Place(parent, id, pos, yaw, height), _cfg.wainscotThickness);
                    built.Upper.gameObject.SetActive(stage >= 1);
                    if (stage == 1)
                        foreach (Transform child in built.Upper)
                            if (IsRoofPart(child.name)) child.gameObject.SetActive(false);
                }
                // 비계: 목표 범위 둘레(바깥 쪽으로 반 칸)
                if (_art.Find(c.scaffold) != null)
                    foreach (var (t, yaw) in Main3DPlan.ScaffoldSpots(rect, c.scaffoldEvery))
                    {
                        var outward = Quaternion.Euler(0, yaw, 0) * Vector3.back * 0.62f;
                        Place(_construction, c.scaffold, new Vector3(t.X, 0, -t.Y) + outward, yaw, c.scaffoldHeight);
                    }
            }
            // 자재 더미·손수레·빈 부지 표지: 2D와 같은 자리 규칙(SiteMarks)
            var look = new World3dPixel2dConstruction { Pile = "pile", Barrow = "barrow", Sign = "sign" };
            var marks = World3D.SiteMarks.From(world, look);
            var siteAt = new Dictionary<SimTile, Talehold.Sim.Fortress.FacilityLevels.Construction>();
            foreach (var s in map.Facilities.Queue)
            {
                var spots = Talehold.Sim.Fortress.ConstructionSite.Spots(map, s);
                if (spots.Count > 0) siteAt[spots[spots.Count - 1]] = s;
            }
            foreach (var (t, kind) in marks.Props)
            {
                // 현장 자재 더미: 받은 자재 비율만큼 판재 묶음, 다 받으면 더미 하나 (20.4 3단계)
                if (kind == "pile" && siteAt.TryGetValue(t, out var pileSite) && pileSite.MaterialNeeded > 0)
                {
                    int n = PileBundles(pileSite);
                    if (n > c.bundles) { if (_art.Find(c.pile) != null) Place(_construction, c.pile, new Vector3(t.X, 0, -t.Y), Hash(t.X, t.Y, 5) * 360f, c.pileHeight); continue; }
                    for (int i = 0; i < n && _art.Find(c.bundle) != null; i++)
                        Place(_construction, c.bundle, new Vector3(t.X + (i - (n - 1) * 0.5f) * 0.3f, 0, -t.Y + (i % 2 == 0 ? 0.1f : -0.1f)), 90f + i * 7f, c.bundleHeight);
                    continue;
                }
                string model = kind == "pile" ? c.pile : kind == "barrow" ? c.barrow : c.sign;
                float h = kind == "pile" ? c.pileHeight : kind == "barrow" ? c.barrowHeight : c.signHeight;
                if (_art.Find(model) != null) Place(_construction, model, new Vector3(t.X, 0, -t.Y), Hash(t.X, t.Y, 5) * 360f, h);
            }
        }

        /// <summary>현장 자재 더미에 놓을 판재 묶음 수: 받은 비율 × bundles(올림), 다 받으면 bundles + 1(더미 모델).</summary>
        int PileBundles(Talehold.Sim.Fortress.FacilityLevels.Construction s)
        {
            if (s.MaterialNeeded <= 0) return 0;
            if (s.MaterialDelivered >= s.MaterialNeeded) return _cfg.construction.bundles + 1;
            return Mathf.CeilToInt(s.MaterialDelivered / (float)s.MaterialNeeded * _cfg.construction.bundles);
        }

        /// <summary>조립 건물 위 묶음 중 지붕 부분(1단계에서는 숨긴다).</summary>
        static bool IsRoofPart(string name) =>
            name == "Roof" || name == "RoofAnnex" || name == "RoofTrim" || name == "FlatRoof" || name == "Parapet" || name == "Towers";

        public void Rebuild(MapDef map, PlaceholderArtBalance art, World3dBalance w3, Terrain baked = null, World world = null)
        {
            _constructionKey = int.MinValue; // 맵을 다시 그리면 공사 층도 다시
            if (_dynamic != null)
            {
                _cam.NightSwaps.RemoveAll(s => s.r == null || s.r.transform.IsChildOf(_dynamic));
                _dynamic.gameObject.SetActive(false);
                Main3DPlan.Kill(_dynamic.gameObject);
            }
            _dynamic = new GameObject("Facilities").transform; _dynamic.SetParent(transform, false);
            _places.Clear();
            _interiors.Clear();
            _racks.Clear();
            _stock.Clear();
            _stockShown.Clear();
            _facadeObjects.Clear();
            _modular.Clear();
            Doors.Clear();
            var layout = MapScenery.Analyze(map, art);
            if (world != null && map.OldGrowth != null) FollowOldGrowthHaulRoutes(world, layout);
            bool newStage = _mapDef == null || _mapDef.Id != map.Id || _mapDef.Grid.Width != map.Grid.Width ||
                _mapDef.Grid.Height != map.Grid.Height || !ReferenceEquals(_mapDef.OldGrowth, map.OldGrowth) ||
                !ReferenceEquals(_mapDef.Terrain, map.Terrain);
            _mapDef = map;
            if (newStage) BuildStatic(map, layout, baked);
            RefreshGround(map, layout);
            foreach (var b in World3dPlan.Blocks(map, layout, w3).Where(b => b.Building))
                PlaceBuilding(b);
            PlaceProps(map, layout, world);
            BuildOldGrowthScenery(map);
            PlaceShells(map);
            PlaceFurniture(map);
            PlaceDressing(map);
            // Open-air stalls have a facility plot but no building shell to register for picking.
            string marketId = world?.Economy?.Def.Stalls.Place;
            var market = marketId == null ? null : world.Map.Facilities.Find(marketId);
            if (market != null && market.Level > 0 && market.Def.Plot is { Length: 4 } plot)
                _places.Add((marketId, new RectInt(plot[0] + market.Offset.X, plot[1] + market.Offset.Y, plot[2], plot[3])));
        }

        /// <summary>실내 꾸밈(09 9.0.6, View 전용): 건물마다 의자·깔개·소품을 실내 묶음에 넣는다(열릴 때만 보인다).</summary>
        void PlaceDressing(MapDef map)
        {
            foreach (var def in map.Buildings)
            {
                if (!def.Valid || def.Place == null || !_interiors.TryGetValue(def.Place, out var parent)) continue;
                var inside = new List<(string, SimTile)>();
                foreach (var f in map.Furniture)
                    if (f.Pos != null && f.Pos.Length >= 2 && def.Contains(new SimTile(f.Pos[0], f.Pos[1]))) inside.Add((f.Type, new SimTile(f.Pos[0], f.Pos[1])));
                var plan = InteriorDressing.Build(def, inside, FurnitureDefs, _cfg);
                var counts = new Dictionary<string, int>(System.StringComparer.Ordinal);
                foreach (var it in plan.Items)
                {
                    var tile = TileAt(it.Pos);
                    string key = FixedKey($"interior:{def.Place}:{it.Kind}", it.Model, tile, def.LayoutOffset, counts);
                    AttachFixed(map, Place(parent, it.Model, it.Pos, it.Yaw, it.Height), key, it.Kind, def.Place, it.Model,
                        tile, it.Pos, it.Height, t => DecorPlanner.IsFloor(def, t));
                }
                if (plan.Rug is Rect rect)
                {
                    var pos = new Vector3(rect.center.x, _cfg.rugLift, rect.center.y);
                    var tile = TileAt(pos);
                    string key = FixedKey($"interior:{def.Place}:rug", "rug", tile, def.LayoutOffset, counts);
                    var go = AddMeshObject(parent, "Rug", InteriorDressing.RugMesh(rect, _cfg.rugLift), _art.interiorRug, false);
                    AttachFixed(map, go, key, "깔개", def.Place, "rug", tile, pos, 1f, t => DecorPlanner.IsFloor(def, t));
                }
            }
        }

        /// <summary>
        /// 열린 건물의 단면(15.2 3D 보기 규칙): 바닥판 + 허리 벽(문 칸은 비움) · 칸막이. 실내 묶음에 넣고 닫아 둔다.
        /// </summary>
        void PlaceShells(MapDef map)
        {
            foreach (var def in map.Buildings)
            {
                if (!def.Valid || def.Place == null || !_facadeObjects.ContainsKey(def.Place)) continue;
                if (!_interiors.TryGetValue(def.Place, out var parent))
                {
                    parent = Group(_dynamic, "Interior_" + def.Place);
                    parent.gameObject.SetActive(false);
                    _interiors[def.Place] = parent;
                }
                AddMeshObject(parent, "Floor", Main3DPlan.FloorMesh(def, 0.03f), _art.interiorFloor, false);
                if (!_modular.Contains(def.Place))
                    AddMeshObject(parent, "Walls", Main3DPlan.ShellMesh(def, _cfg.interiorWallHeight, _cfg.interiorWallThickness), _art.interiorWall, true);
            }
        }

        static GameObject AddMeshObject(Transform parent, string name, Mesh mesh, Material mat, bool shadows)
        {
            if (mat == null) return null;
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        // ───────── 지형 ─────────

        /// <summary>맵 → 섞임 지도 지형. 에디터 도구는 terrainAsset 저장 함수를 넘겨 자산으로 굽는다.</summary>
        public static Terrain CreateTerrain(MapDef map, MapScenery.Layout layout, Main3DArt _art, Main3DConfig _cfg, Transform parent, System.Action<TerrainData> saveAsset)
        {
            int W = map.Grid.Width, H = map.Grid.Height, m = _cfg.forestMargin;
            int tw = W + 2 * m, th = H + 2 * m;
            int res = Mathf.NextPowerOfTwo(Mathf.CeilToInt(Mathf.Max(tw, th) * AlphaPerTile));
            int heightRes = map.Terrain == null ? 129 : 257;
            float datum = map.Terrain == null ? 0.6f : 5f;
            float verticalSize = map.Terrain == null ? 8f : 16f;
            var td = new TerrainData { heightmapResolution = heightRes, alphamapResolution = res, baseMapResolution = 512 };
            td.SetDetailResolution(128, 16);
            td.size = new Vector3(tw, verticalSize, th);
            saveAsset?.Invoke(td); // 섞임 지도는 자산이 된 뒤에 넣어야 하위 자산으로 저장된다(2차 시험)
            td.terrainLayers = _art.groundLayers;
            // 높이: 맵 안 평평, 밖은 완만한 언덕
            var regional = RegionalGround(map);
            var h = new float[heightRes, heightRes];
            float intervals = heightRes - 1;
            for (int z = 0; z < heightRes; z++)
                for (int x = 0; x < heightRes; x++)
                {
                    float tx = -m - 0.5f + x / intervals * tw;
                    float ty = -m - 0.5f + (1 - z / intervals) * th;
                    float hill = regional == null ? GroundY(tx, ty, W, H) : regional.Height(tx, ty);
                    h[z, x] = Mathf.Clamp01((datum + hill) / verticalSize);
                }
            td.SetHeights(0, 0, h);
            PaintGround(td, map, layout, m);
            td.SyncHeightmap();
            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "Terrain";
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(-m - 0.5f, -datum, m + 0.5f - th);
            var t = go.GetComponent<Terrain>();
            if (_art.terrainMaterial != null) t.materialTemplate = _art.terrainMaterial;
            t.drawInstanced = true;
            t.heightmapPixelError = 3f;
            Main3DPlan.Kill(go.GetComponent<TerrainCollider>());
            return t;
        }

        static float GroundY(float tx, float ty, int W, int H)
        {
            float d = Mathf.Max(0, Mathf.Max(Mathf.Max(-tx, tx - (W - 1)), Mathf.Max(-ty, ty - (H - 1))) - 1.5f);
            return d <= 0 ? 0 : Mathf.SmoothStep(0, 1, d / 9f) * (0.5f + 0.9f * Mathf.PerlinNoise(tx * 0.09f + 3, ty * 0.09f + 7)) * 2f;
        }

        // ───────── 숲 띠 ─────────

        void BuildForest(MapDef map)
        {
            int W = map.Grid.Width, H = map.Grid.Height, m = _cfg.forestMargin;
            var root = Group(_static, "Forest");
            var regional = RegionalGround(map);
            var counts = new Dictionary<string, int>(System.StringComparer.Ordinal);
            bool InTerrain(SimTile t) => t.X >= -m && t.X < W + m && t.Y >= -m && t.Y < H + m;
            string[] kinds = map.OldGrowth == null
                ? new[] { "pine", "pine", "maple", "pine", "maple_b", "pine" }
                : new[] { "pine", "pine", "pine", "maple_b", "pine", "pine" };
            for (float y = -m + 1; y < H + m - 1; y += 2.1f)
                for (float x = -m + 1; x < W + m - 1; x += 2.1f)
                {
                    float px = x + (Hash(x, y, 1) - 0.5f) * 1.8f, py = y + (Hash(x, y, 2) - 0.5f) * 1.8f;
                    float d = Mathf.Max(Mathf.Max(-px, px - (W - 1)), Mathf.Max(-py, py - (H - 1)));
                    if (d < 0.6f) continue;
                    if (Hash(x, y, 3) > Mathf.Lerp(0.31f, 0.76f, Mathf.Clamp01(d / 6f))) continue;
                    string kind = kinds[(int)(Hash(x, y, 4) * kinds.Length) % kinds.Length];
                    if (_art.Find(kind) == null) kind = "pine";
                    float hgt = (kind == "pine" ? 4.4f : 3.8f) * (0.8f + Hash(x, y, 5) * 0.5f);
                    AddForestProp("tree", kind, px, py, -0.05f, Hash(x, y, 6) * 360f, hgt, d < 8f);
                }
            for (int i = 0; i < 30; i++)
            {
                float px = -m + Hash(i, 91, 7) * (W + 2 * m), py = -m + Hash(i, 92, 8) * (H + 2 * m);
                float d = Mathf.Max(Mathf.Max(-px, px - (W - 1)), Mathf.Max(-py, py - (H - 1)));
                if (d < 2f) continue;
                AddForestProp("rock", "rock", px, py, -0.1f, i * 47f, 0.9f + Hash(i, 93, 9) * 1.2f, true);
            }

            void AddForestProp(string role, string model, float x, float y, float lift, float yaw, float height, bool shadows)
            {
                var pos = new Vector3(x, 0f, -y);
                if (regional?.WaterKind(TileAt(pos)) != null) return;
                float Floor(Vector3 at) => (regional == null ? GroundY(at.x, -at.z, W, H) : SurfaceY(at)) + lift;
                pos.y = Floor(pos);
                var tile = TileAt(pos);
                string key = FixedKey("forest:" + role, model, tile, default, counts);
                AttachFixed(map, Place(root, model, pos, yaw, height, shadows), key, role, "경계 숲", model,
                    tile, pos, height, InTerrain, floorHeight: Floor);
            }
        }

        static void PaintGround(TerrainData td, MapDef map, MapScenery.Layout layout, int m)
        {
            int W = map.Grid.Width, H = map.Grid.Height, res = td.alphamapResolution;
            int L = td.alphamapLayers;
            if (L == 0) return;
            float width = td.size.x, depth = td.size.z;
            var built = new HashSet<SimTile>();
            foreach (var (tiles, _) in layout.Buildings) foreach (var bt in tiles) built.Add(bt);
            foreach (var d in map.Buildings.Where(d => d.Valid))
                for (int by = d.Rect[1]; by < d.Rect[1] + d.Rect[3]; by++)
                    for (int bx = d.Rect[0]; bx < d.Rect[0] + d.Rect[2]; bx++) built.Add(new SimTile(bx, by));
            var oldGrowth = map.OldGrowth == null ? null : OldGrowthGround(map, layout);
            var regional = RegionalGround(map);
            var a = new float[res, res, L];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    float tx = -m - 0.5f + (x + 0.5f) / res * width, ty = -m - 0.5f + (1 - (z + 0.5f) / res) * depth;
                    // 칸 경계를 흐린다: 잡음으로 흔든 점 주변 칸을 쌍선형으로 섞는다
                    float jx = tx + (Mathf.PerlinNoise(tx * 0.7f, ty * 0.7f) - 0.5f) * 0.9f, jy = ty + (Mathf.PerlinNoise(tx * 0.7f + 31, ty * 0.7f + 17) - 0.5f) * 0.9f;
                    int x0 = Mathf.FloorToInt(jx), y0 = Mathf.FloorToInt(jy);
                    float fx = jx - x0, fy = jy - y0;
                    for (int k = 0; k < 4; k++)
                    {
                        int dx = k & 1, dy = k >> 1;
                        float wgt = (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy);
                        var tile = new SimTile(x0 + dx, y0 + dy);
                        int layer = regional?.GroundLayer(tile, layout, built) ??
                            (oldGrowth != null && oldGrowth.TryGetValue(tile, out int special)
                                ? special : Main3DPlan.GroundOf(tile, layout, W, H, built));
                        if (layer >= L) layer = Main3DPlan.Dirt < L ? Main3DPlan.Dirt : 0;
                        a[z, x, layer] += wgt;
                    }
                }
            td.SetAlphamaps(0, 0, a);
        }

        void RefreshGround(MapDef map, MapScenery.Layout layout)
        {
            if (_groundLayout != null && _groundLayout.Field.SetEquals(layout.Field) &&
                _groundLayout.Path.SetEquals(layout.Path) && _groundLayout.Yards.Count == layout.Yards.Count &&
                _groundLayout.Yards.All(entry => layout.Yards.TryGetValue(entry.Key, out var ground) && ground == entry.Value))
                return;

            var td = _terrain.terrainData;
            PaintGround(td, map, layout, _cfg.forestMargin);
            _groundLayout = layout;
            if (_paintData != null)
                _paintBase = td.GetAlphamaps(0, 0, td.alphamapWidth, td.alphamapHeight);
            ClearShownFarmPlots();
        }

        void ClearShownFarmPlots()
        {
            foreach (var shown in _plotShown.Values)
                if (shown.go != null) Main3DPlan.Kill(shown.go);
            _plotShown.Clear();
        }

        void OnDestroy()
        {
            ReleaseTerrain();
        }

        void ReleaseTerrain()
        {
            ReleaseRegionalAssets();
            if (_borrowedTerrain != null)
            {
                _borrowedTerrain.gameObject.SetActive(false);
                _borrowedTerrain.terrainData = _borrowedTerrainData;
                _borrowedTerrain = null;
                _borrowedTerrainData = null;
            }
            if (_runtimeTerrainData != null) Main3DPlan.Kill(_runtimeTerrainData);
            _runtimeTerrainData = null;
            _groundLayout = null;
            _paintData = null;
            _paintBase = null;
            _layerNames = null;
            ClearShownFarmPlots();
        }

        // ───────── 성벽 ─────────

        void BuildWalls(MapDef map, MapScenery.Layout layout, HashSet<SimTile> gatePiers)
        {
            var root = Group(_static, "Walls");
            var towers = new HashSet<SimTile>(map.Towers.Select(t => SimTile.From(t.Pos)));
            var model = _art.Find("wall");
            if (model != null)
            {
                foreach (var (start, n, horizontal) in Main3DPlan.WallRuns(layout.Walls))
                {
                    var center = horizontal ? new Vector3(start.X + (n - 1) * 0.5f, 0, -start.Y) : new Vector3(start.X, 0, -(start.Y + (n - 1) * 0.5f));
                    PlaceStretched(root, model, center, horizontal, n + (map.OldGrowth == null ? 0.15f : 0.32f), WallHeight);
                }
            }
            foreach (var t in towers.OrderBy(t => t.Y).ThenBy(t => t.X))
                if (gatePiers == null || !gatePiers.Contains(t))
                    Place(root, "tower", new Vector3(t.X, 0, -t.Y), 0, TowerHeight);
        }

        /// <summary>긴 줄은 모델의 제 길이 토막으로 나눠 잇는다(한 토막을 길게 늘이면 텍스처가 늘어난다). 긴 축을 감지해 줄 방향에 맞춘다(2차 시험 2b).</summary>
        void PlaceStretched(Transform parent, Main3DArt.Model model, Vector3 center, bool alongX, float length, float height)
        {
            var probe = Spawn(parent, model);
            var b0 = BoundsOf(probe);
            Main3DPlan.Kill(probe);
            bool longZ = b0.size.z > b0.size.x;
            float s = height / Mathf.Max(0.001f, b0.size.y);
            float natural = Mathf.Max(b0.size.x, b0.size.z) * s;
            int n = Mathf.Max(1, Mathf.RoundToInt(length / Mathf.Max(0.5f, natural)));
            float seg = length / n, k = seg / Mathf.Max(0.01f, natural) * 1.03f;
            var dir = alongX ? Vector3.right : Vector3.forward;
            for (int i = 0; i < n; i++)
            {
                var go = Spawn(parent, model);
                go.transform.localScale = longZ ? new Vector3(s, s, s * k) : new Vector3(s * k, s, s);
                float yaw = (alongX ? 0f : 90f) + (longZ ? 90f : 0f) + (i % 2 == 0 ? 0f : 180f);
                Settle(go, center + dir * ((i + 0.5f) * seg - length * 0.5f), yaw);
            }
        }

        // ───────── 시설 ─────────

        void PlaceBuilding(World3dPlan.Block b)
        {
            if (b.Place != null) _places.Add((b.Place, b.Area));
            if (b.Place != null && b.Def != null && b.Def.Valid && _cfg.IsModular(b.Place))
            {
                // 조립 건물(09 9.0.6): 열면 Upper(지붕·위 벽·부품)만 숨긴다
                var look = _cfg.LookOf(b.Place);
                var built = ModularBuilding.Build(_dynamic, b.Def, _cfg.modular, look, _art, ChimneyTiles(look, b.Area),
                    (parent, id, pos, yaw, height) => Place(parent, id, pos, yaw, height), _cfg.wainscotThickness);
                built.Root.name = "Facility_" + b.Place;
                Doors.AddRange(built.Doors);
                _facadeObjects[b.Place] = built.Upper.gameObject;
                _modular.Add(b.Place);
                return;
            }
            string facade = Main3DPlan.Lookup(_cfg.Facades, b.Place, _cfg.defaultFacade);
            var model = _art.Find(facade) ?? _art.Find(_cfg.defaultFacade); // 아직 모델이 없는 시설은 기본 외관
            if (model == null) return;
            var r = b.Area;
            float yaw = FacingYaw(b.Def, r);
            var go = Spawn(_dynamic, model);
            go.name = "Facility_" + b.Place;
            if (b.Place != null) _facadeObjects[b.Place] = go;
            FitFacade(go, r, yaw, _cfg);
        }

        /// <summary>
        /// 굴뚝 자리(09 9.0.6): look.chimneyOver 종류 가구가 놓인 칸(건물 범위 안). 종류는 데이터(view3d.json)가 정한다.
        /// </summary>
        List<SimTile> ChimneyTiles(Main3DConfig.BuildingLook look, RectInt area)
        {
            var list = new List<SimTile>();
            if (look == null || string.IsNullOrEmpty(look.chimneyOver) || _mapDef == null) return list;
            foreach (var f in _mapDef.Furniture)
                if (f.Type == look.chimneyOver && f.Pos != null && f.Pos.Length >= 2 && area.Contains(new Vector2Int(f.Pos[0], f.Pos[1])))
                    list.Add(new SimTile(f.Pos[0], f.Pos[1]));
            return list;
        }

        /// <summary>문 여닫기(09 9.0.6): near(문 칸 바닥 가운데, 반지름) = 그 근처에 주민 발이 있는가.</summary>
        public void UpdateDoors(System.Func<Vector3, float, bool> near, float dt)
        {
            var c = _cfg.modular;
            foreach (var d in Doors)
            {
                if (d.Pivot == null) continue;
                float open = ModularBuilding.StepDoor(d.Open, near(d.Center, c.doorOpenRadius), c.doorOpenAngle, c.doorSpeed, dt);
                if (open == d.Open) continue;
                d.Open = open;
                d.Pivot.localRotation = ModularBuilding.DoorRotation(d.Closed, open, c.doorOpenAngle);
            }
        }

        /// <summary>통짜 외관을 건물 칸 사각형에 맞춘다(비교 도구도 쓴다).</summary>
        public static void FitFacade(GameObject go, RectInt r, float yaw, Main3DConfig _cfg)
        {
            bool swap = Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 1f || Mathf.Abs(Mathf.DeltaAngle(yaw, 270f)) < 1f;
            go.transform.localScale = Vector3.one;
            go.transform.rotation = Quaternion.identity;
            var bb = BoundsOf(go);
            float fw = swap ? r.height : r.width, fh = swap ? r.width : r.height;
            // 칸 사각형을 채운다(15.2: 열린 단면의 벽과 같은 자리). 가로·세로를 따로 맞추되 비율 차이는 facadeMaxStretch까지,
            // 높이는 두 축의 평균 배율(최대 facadeMaxHeight)
            float sx = fw * _cfg.facadeFill / Mathf.Max(0.01f, bb.size.x), sz = fh * _cfg.facadeFill / Mathf.Max(0.01f, bb.size.z);
            if (sx > sz * _cfg.facadeMaxStretch) sx = sz * _cfg.facadeMaxStretch;
            if (sz > sx * _cfg.facadeMaxStretch) sz = sx * _cfg.facadeMaxStretch;
            float sy = Mathf.Min((sx + sz) * 0.5f, _cfg.facadeMaxHeight / Mathf.Max(0.01f, bb.size.y));
            go.transform.localScale = new Vector3(sx, sy, sz);
            Settle(go, Main3DPlan.CenterOf(r), yaw);
        }

        /// <summary>문이 있는 변을 정면으로(모델 정면은 yaw 0에서 남쪽 = Sim +y). 문이 없으면 남쪽.</summary>
        public static float FacingYaw(BuildingDef d, RectInt r)
        {
            if (d == null || d.Doors == null || d.Doors.Count == 0) return 0f;
            var door = d.Doors[0];
            int dx = door[0], dy = door[1];
            if (dy >= r.yMax - 1) return 0f;    // 남
            if (dy <= r.yMin) return 180f;      // 북
            if (dx >= r.xMax - 1) return 270f;  // 동
            if (dx <= r.xMin) return 90f;       // 서
            return 0f;
        }

        // ───────── 소품 ─────────

        HashSet<string> _wallKinds = new HashSet<string>();

        readonly Dictionary<SimTile, GameObject[]> _fruitClusters = new Dictionary<SimTile, GameObject[]>();

        void PlaceProps(MapDef map, MapScenery.Layout layout, World world)
        {
            _fruitClusters.Clear();
            var root = Group(_dynamic, "Props");
            var counts = new Dictionary<string, int>(System.StringComparer.Ordinal);
            var ridge = map.OldGrowth == null ? null : new HashSet<SimTile>(map.OldGrowth.Ridge.Select(SimTile.From));
            var workAccess = map.OldGrowth?.Areas.Select(a => SimTile.From(a.Access)).ToArray();
            foreach (var p in layout.Props)
            {
                var rule = _cfg.PropOf(p.Kind);
                if (rule == null || rule.models.Length == 0) continue;
                string id = rule.models[(int)(Hash(p.X, p.Y, 12) * rule.models.Length) % rule.models.Length];
                if (_art.Find(id) == null) id = rule.models[0];
                float yaw = rule.alongDir ? (p.Dir % 2 == 0 ? 0f : 90f) : Hash(p.X, p.Y, 11) * 360f;
                var tile = TileAt(new Vector3(p.X, 0, -p.Y));
                var pos = new Vector3(p.X, 0, -p.Y);
                pos.y = SurfaceY(pos);
                if (_wallKinds.Contains(p.Kind)) pos += EdgeOffset(p.Dir); // 울타리는 칸 사이 변 위 (15 울타리)
                float height = rule.height * Mathf.Max(0.6f, p.Scale);
                bool narrowCrown = false;
                if (map.OldGrowth != null && p.Kind == MapScenery.TreeKind && !layout.Inside.Contains(tile))
                {
                    narrowCrown = NearTile(tile, workAccess, 3) || Nearby(tile, layout.Path);
                    id = OldGrowthTree(p, rule.models, narrowCrown);
                    height = OldGrowthTreeHeight(p, id, height);
                    if (narrowCrown) height *= 0.81f;
                    pos.y = GroundY(pos.x, -pos.z, map.Grid.Width, map.Grid.Height);
                }
                bool fruitTree = p.Kind == MapScenery.TreeKind && world?.Outdoor?.IsFruitTree(tile) == true;
                if (fruitTree && _art.Find("oak") != null) id = "oak";
                if (p.Kind == MapScenery.RockKind && ridge?.Contains(tile) == true)
                    height *= Mathf.Lerp(0.85f, 1.65f, Hash(tile.X, tile.Y, 72));
                string key = FixedKey("outdoor", p.Kind, tile, default, counts);
                if (p.Kind == "crop" && _cfg.farmPlots != null) continue; // 밭은 Sim 밭 칸 보기만 그린다(고정 작물 장식 없음, 21.5 묶음 2)
                // 세우지 않은 울타리 변은 입구라 그리지 않는다 (15 울타리). 고정 키 순서는 그대로 둔다.
                if (map.OpenFences != null && map.OpenFences.Contains((Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Y), p.Dir)) && _wallKinds.Contains(p.Kind)) continue;
                var stock = StockOfProp(map, p.Kind, tile);
                var go = stock.look != null
                    ? PlaceStock(root, stock.look, stock.holder, StockPlace(map, stock.look.place), tile, pos, yaw, height, rule.shadows)
                    : Place(root, id, pos, yaw, height, rule.shadows);
                if (narrowCrown && go != null)
                {
                    go.transform.localScale = Vector3.Scale(go.transform.localScale, new Vector3(0.76f, 1f, 0.76f));
                    Settle(go, pos, yaw + _cfg.ModelYawFix(id));
                }
                AttachFixed(map, go, key, p.Kind, "바깥", id,
                    tile, pos, height, map.Grid.InBounds);
                if (fruitTree && go != null)
                    BuildFruitClusters(go, tile, world.Outdoor.FruitAt(world, tile),
                        world.Outdoor.FruitTreeCapacity);
            }
        }

        // The groups follow the existing tree model and its placement edits.
        // Each visible group represents one unit still on the tree.
        void BuildFruitClusters(GameObject tree, SimTile tile, int available, int capacity)
        {
            if (_art.placeholder == null || capacity <= 0) return;
            var bounds = BoundsOf(tree);
            var color = new MaterialPropertyBlock();
            color.SetTexture(Shader.PropertyToID("_BaseMap"), Texture2D.whiteTexture);
            color.SetColor(BaseColorId, new Color(0.9f, 0.055f, 0.025f));
            var clusters = new GameObject[capacity];
            float size = Mathf.Clamp(bounds.size.y * 0.08f, 0.12f, 0.25f);
            for (int i = 0; i < capacity; i++)
            {
                float angle = (i * 360f / capacity + Hash(tile.X, tile.Y, 93) * 360f) * Mathf.Deg2Rad;
                var radial = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
                var tangent = new Vector3(radial.z, 0, -radial.x);
                var pos = new Vector3(bounds.center.x + radial.x * bounds.extents.x * 0.82f,
                    bounds.min.y + bounds.size.y * (0.69f + (i % 2) * 0.14f),
                    bounds.center.z + radial.z * bounds.extents.z * 0.82f);
                var cluster = new GameObject("Fruit " + (i + 1));
                cluster.transform.SetParent(tree.transform, false);
                cluster.transform.position = pos;
                for (int j = 0; j < 2; j++)
                {
                    var berry = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Main3DPlan.Kill(berry.GetComponent<Collider>());
                    berry.name = "Red fruit";
                    berry.transform.position = pos + tangent * ((j - 0.5f) * size * 0.88f) +
                        Vector3.up * (j * size * 0.28f);
                    berry.transform.localScale = Vector3.one * size;
                    berry.transform.SetParent(cluster.transform, true);
                    var renderer = berry.GetComponent<Renderer>();
                    renderer.sharedMaterial = _art.placeholder;
                    renderer.SetPropertyBlock(color);
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                }
                cluster.SetActive(i < available);
                clusters[i] = cluster;
            }
            _fruitClusters[tile] = clusters;
        }

        void UpdateFruit(World world)
        {
            foreach (var pair in _fruitClusters)
            {
                int available = world.Outdoor?.FruitAt(world, pair.Key) ?? 0;
                for (int i = 0; i < pair.Value.Length; i++)
                    if (pair.Value[i] != null && pair.Value[i].activeSelf != (i < available))
                        pair.Value[i].SetActive(i < available);
            }
        }

        static SimTile TileAt(Vector3 pos) => new SimTile(Mathf.RoundToInt(pos.x), Mathf.RoundToInt(-pos.z));

        /// <summary>
        /// 칸 가운데 → 그 칸의 변(북·동·남·서, MapScenery 방향 순서) 가운데까지의 3D 거리. 반 칸.
        /// Sim y는 3D −z라 북(y−1)은 +z다.
        /// </summary>
        public static Vector3 EdgeOffset(int dir)
        {
            switch (dir)
            {
                case 0: return new Vector3(0, 0, 0.5f);
                case 1: return new Vector3(0.5f, 0, 0);
                case 2: return new Vector3(0, 0, -0.5f);
                case 3: return new Vector3(-0.5f, 0, 0);
                default: return Vector3.zero;
            }
        }

        static string FixedKey(string role, string type, SimTile tile, SimTile offset, Dictionary<string, int> counts)
        {
            var local = new SimTile(tile.X - offset.X, tile.Y - offset.Y);
            var root = PlacementOverride.Key(role, type, local, 0);
            counts.TryGetValue(root, out int ordinal);
            counts[root] = ordinal + 1;
            return ordinal == 0 ? root : PlacementOverride.Key(role, type, local, ordinal);
        }

        static void AttachFixed(MapDef map, GameObject go, string source, string type, string place, string model,
            SimTile tile, Vector3 anchor, float height, System.Func<SimTile, bool> validTile, SimTile? composed = null,
            System.Func<Vector3, float> floorHeight = null)
        {
            if (go == null) return;
            var edit = map.OverrideFor(source);
            if (edit?.IsValid != true) edit = null;
            if (composed is SimTile actual)
                edit = new PlacementOverride { Dx = actual.X - tile.X, Dy = actual.Y - tile.Y,
                    Yaw = edit?.Yaw ?? 0, Scale = edit?.Scale ?? 1f };
            else if (edit?.Moves == true && !validTile(edit.Move(tile))) edit = null;
            var handle = AddHandle(go, source, type, place, model, tile, height);
            handle.InitFixed(anchor, edit, validTile, floorHeight);
        }

        // ───────── 가구 (09 9.0.12, 15.3) ─────────

        /// <summary>
        /// 맵의 가구 배치를 종류 → 모델 표로 놓는다. 높이 = look.size[1], 정면 = 첫 자리 쪽(없으면 남).
        /// 모델이 없으면 look 크기·색의 상자(임시). 건물 안 가구는 그 건물의 실내 묶음에 넣고 닫아 둔다.
        /// </summary>
        readonly Dictionary<int, Transform> _cookingPots = new Dictionary<int, Transform>();
        readonly Dictionary<int, (GameObject table, Renderer[] surfaces)> _diningTables = new Dictionary<int, (GameObject, Renderer[])>();

        public Transform CookingPot(int index) => _cookingPots.TryGetValue(index, out var pot) ? pot : null;

        public GameObject ServeBowl(int index, Vector3 diner)
        {
            if (!_diningTables.TryGetValue(index, out var setting) || setting.table == null || setting.surfaces.Length == 0) return null;
            var table = setting.table;
            var bounds = setting.surfaces[0].bounds;
            foreach (var surface in setting.surfaces) bounds.Encapsulate(surface.bounds);
            var toward = diner - bounds.center;
            toward.y = 0;
            var pos = bounds.center + toward.normalized * Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.68f;
            pos.y = bounds.max.y;
            var bowl = Place(table.transform.parent, "hand_bowl", pos, 0, 0.14f);
            if (bowl != null) bowl.transform.SetParent(table.transform, true);
            return bowl;
        }

        void PlaceFurniture(MapDef map)
        {
            _cookingPots.Clear();
            _diningTables.Clear();
            var outdoor = Group(_dynamic, "Furniture");
            int furnitureIndex = -1;
            foreach (var f in map.Furniture)
            {
                furnitureIndex++; // Sim 자리의 FurnitureIndex와 같은 맵 가구 순서 (13.6 좌판 주인)
                if (f.Pos == null || f.Pos.Length < 2) continue;
                FurnitureDef def = null;
                foreach (var d in FurnitureDefs) if (d.Id == f.Type) { def = d; break; }
                if (def == null) continue;
                if (def.Plot && _cfg.farmPlots != null) continue; // 밭고랑은 밭 칸 보기가 그린다 (21.5 묶음 2)
                var tile = new SimTile(f.Pos[0], f.Pos[1]);
                string place = null;
                foreach (var (p, area) in _places)
                    if (tile.X >= area.xMin && tile.X < area.xMax && tile.Y >= area.yMin && tile.Y < area.yMax) { place = p; break; }
                Transform parent = outdoor;
                if (place != null && !_interiors.TryGetValue(place, out parent))
                {
                    parent = Group(_dynamic, "Interior_" + place);
                    parent.gameObject.SetActive(false);
                    _interiors[place] = parent;
                }
                var origin = f.AutomaticTile ?? tile;
                var pos = new Vector3(origin.X, 0, -origin.Y);
                BuildingDef room = null;
                var first = def.Seats.Count > 0 ? def.Seats[0].Offset : null;
                if (first != null && f.Flip) first = new[] { first[0], -first[1] }; // 뒤집은 노점 (13.6 장보기)
                float yaw = Main3DPlan.FurnitureYaw(first);
                if (def.Seats.Count == 0 && place != null) // 꾸밈 가구: 벽에 붙이고 벽을 등진다 (09 9.0.6)
                {
                    foreach (var bd in map.Buildings) if (bd.Place == place) { room = bd; break; }
                    if (Main3DPlan.DecorLean(room, origin, _cfg.decorInset) is var lean && lean.HasValue) { yaw = lean.Value.yaw; pos += lean.Value.offset; }
                }
                var size = def.Look?.Size ?? new[] { 0.8f, 0.4f, 0.8f };
                string id = Main3DPlan.Lookup(_cfg.FurnitureModels, f.Type, null);
                // 도구 걸이(20.3 1b단계): 빈 걸이 모델에 남은 도구를 꽂아 그린다(UpdateRacks)
                var rackLook = def.Holds != null ? _cfg.RackOf(def.Holds.Item) : null;
                if (rackLook != null && _art.Find(rackLook.empty) != null)
                {
                    var rackGo = Place(parent, rackLook.empty, pos, yaw, _cfg.FurnitureHeight(f.Type, size[1]));
                    AddHandle(rackGo, f.Source, f.Type, f.Place, rackLook.empty, tile, _cfg.FurnitureHeight(f.Type, size[1]));
                    var rb = BoundsOf(rackGo);
                    var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                    float width = Mathf.Abs(Vector3.Dot(rb.size, new Vector3(Mathf.Abs(right.x), 0, Mathf.Abs(right.z))));
                    // 꽂힌 도구는 걸이의 자식으로 둔다(배치 편집에서 걸이를 옮기거나 돌리면 함께 움직인다)
                    var rt = rackGo.transform;
                    _racks.Add(new RackView { Tile = tile, Holds = def.Holds, Look = rackLook, Rack = rt,
                        CenterLocal = rt.InverseTransformPoint(new Vector3(rb.center.x, 0, rb.center.z)), RightLocal = rt.InverseTransformDirection(right), Width = width });
                    continue;
                }
                float height = _cfg.FurnitureHeight(f.Type, size[1]);
                // 좌판(13.6 장터 단계 16): 빈 노점 모델에 그 노점 좌판 주인의 물건을 얹는다(UpdateStalls)
                var goods = _cfg.stallGoods;
                if (goods != null && goods.furniture == f.Type && goods.emptyModel != null && _art.Find(goods.emptyModel) != null)
                {
                    var stallGo = Place(parent, goods.emptyModel, pos, yaw, height);
                    AddHandle(stallGo, f.Source, f.Type, f.Place, goods.emptyModel, tile, height);
                    _stalls.Add(new StallView { FurnitureIndex = furnitureIndex, Root = stallGo.transform, Yaw = yaw, Pos = pos });
                    continue;
                }
                if (_cfg.priceBoard != null && _cfg.priceBoard.furniture == f.Type) _priceBoardAt = pos;
                var stockLook = StockOfFurniture(f.Type, f.Place);
                var go = stockLook != null
                    ? PlaceStock(parent, stockLook, stockLook.HolderOf(f.Type), StockPlace(map, f.Place), tile, pos, yaw, height, true)
                    : id != null && _art.Find(id) != null
                    ? Place(parent, id, pos, yaw, height)
                    : PlaceBox(parent, f.Type, pos, yaw + _cfg.ModelYawFix(id ?? f.Type),
                        new[] { size[0], height, size[2] }, def.Look?.Color);
                if (f.Type == "table" && go != null)
                    _diningTables[furnitureIndex] = (go, go.GetComponentsInChildren<Renderer>(true));
                if (f.Type == "stove" && first != null && go != null)
                {
                    var potPos = pos + new Vector3(first[0], 0, -first[1]).normalized * 0.58f;
                    var pot = Place(parent, "cauldron", potPos, yaw, 0.75f);
                    if (pot != null)
                    {
                        pot.transform.SetParent(go.transform, true);
                        var rim = BoundsOf(pot);
                        var aim = new GameObject("Pot rim").transform;
                        aim.position = new Vector3(rim.center.x, rim.max.y - 0.06f, rim.center.z);
                        aim.SetParent(pot.transform, true);
                        _cookingPots[furnitureIndex] = aim;
                    }
                }
                if (f.AutomaticTile.HasValue)
                    AttachFixed(map, go, f.Source, f.Type, f.Place, id, origin, pos, height,
                        t => room != null && DecorPlanner.IsFloor(room, t), tile);
                else AddHandle(go, f.Source, f.Type, f.Place, id ?? f.Type, tile, height);
            }
        }

        // ───────── 좌판·가격판 (13.6 장터 단계 16) ─────────

        sealed class StallView
        {
            public int FurnitureIndex;
            public Transform Root;
            public float Yaw;
            public Vector3 Pos;
            public string Shown;
            public readonly List<GameObject> Items = new List<GameObject>();
        }
        readonly List<StallView> _stalls = new List<StallView>();
        Vector3? _priceBoardAt;
        int? _stallPreview;

        /// <summary>가격판 글자판을 띄울 세계 위치(가격판 가구 위 lift). 가격판이 없으면 null.</summary>
        public Vector3? PriceBoardAnchor => _priceBoardAt.HasValue && _cfg.priceBoard != null ? _priceBoardAt.Value + Vector3.up * _cfg.priceBoard.lift : (Vector3?)null;

        /// <summary>캡처 도구 전용: 모든 좌판이 품목마다 이 재고를 가진 것처럼 보이게 한다(null이면 Sim). Sim은 바꾸지 않는다.</summary>
        public void PreviewStalls(int? amount) { _stallPreview = amount; foreach (var s in _stalls) s.Shown = null; }

        /// <summary>노점마다 오늘 좌판 주인이 맡긴 노점 품목 재고에 맞춰 판매대 소품을 놓는다. 바뀐 노점만 다시 놓는다.</summary>
        public void UpdateStalls(Talehold.Sim.Core.World world)
        {
            var look = _cfg?.stallGoods;
            var econ = world?.Economy;
            if (look == null || econ == null || _stalls.Count == 0) return;
            foreach (var s in _stalls)
            {
                var stock = new Dictionary<string, int>();
                Talehold.Sim.Core.CharacterId? owner = null;
                foreach (var o in econ.Stalls.Owners) if (o.Furniture == s.FurnitureIndex) owner = o.Owner;
                foreach (var it in look.items)
                    stock[it.item] = _stallPreview ?? (owner.HasValue ? econ.Market.StockOf(owner.Value, it.item) : 0);
                var goods = Main3DPlan.StallGoods(look, stock);
                string key = string.Join(",", goods.ConvertAll(g => g.model));
                if (key == s.Shown || s.Root == null) continue;
                s.Shown = key;
                foreach (var go in s.Items) if (go != null) Main3DPlan.Kill(go);
                s.Items.Clear();
                var rot = Quaternion.Euler(0, s.Yaw, 0);
                foreach (var (slot, model, height) in goods)
                {
                    var local = new Vector3(look.slots[slot], 0f, look.depth);
                    var p = s.Pos + rot * local + Vector3.up * look.counterHeight;
                    var go = Place(s.Root.parent, model, p, s.Yaw, height);
                    if (go == null) continue;
                    go.transform.SetParent(s.Root, true);
                    s.Items.Add(go);
                }
            }
        }

        // ───────── 도구 걸이 (20.3 1b단계) ─────────

        sealed class RackView
        {
            public SimTile Tile;
            public HoldsDef Holds;
            public Main3DConfig.ToolRackLook Look;
            public Transform Rack;
            public Vector3 CenterLocal, RightLocal;
            public float Width;
            public int Shown = -1;
            public readonly List<GameObject> Items = new List<GameObject>();
        }
        readonly List<RackView> _racks = new List<RackView>();

        /// <summary>걸이마다 남은 도구 수(Sim: 칸 수 − 든 사람)만큼 꽂아 그린다. 수가 바뀔 때만 다시 놓는다.</summary>
        public void UpdateRacks(Talehold.Sim.Core.World world)
        {
            if (world?.Map == null) return;
            foreach (var r in _racks)
            {
                int n = Talehold.Sim.Fortress.ToolRacks.Free(world, r.Tile, r.Holds);
                if (n == r.Shown) continue;
                r.Shown = n;
                foreach (var go in r.Items) if (go != null) Main3DPlan.Kill(go);
                r.Items.Clear();
                int slots = Mathf.Max(1, r.Holds.Count);
                if (r.Rack == null) continue;
                var center = r.Rack.TransformPoint(r.CenterLocal);
                var right = r.Rack.TransformDirection(r.RightLocal).normalized;
                float yaw = Quaternion.LookRotation(Vector3.Cross(right, Vector3.up)).eulerAngles.y;
                for (int i = 0; i < n; i++)
                {
                    float t = slots == 1 ? 0f : (i / (float)(slots - 1) - 0.5f);
                    var p = new Vector3(center.x, 0f, center.z) + right * (t * r.Width * r.Look.spread) + Vector3.up * r.Look.lift;
                    var go = Place(r.Rack.parent, r.Look.model, p, yaw, r.Look.height);
                    if (go == null) break;
                    go.transform.SetParent(r.Rack, true); // 세계 위치·크기를 지킨 채 걸이 밑으로
                    r.Items.Add(go);
                }
            }
        }

        // ───────── 밭 칸 (21.5 묶음 2) ─────────

        Transform _farmRoot;
        readonly Dictionary<SimTile, (string key, GameObject go)> _plotShown = new Dictionary<SimTile, (string, GameObject)>();
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>밭 칸마다 Sim 상태(흙·작물·자람·물기)에 맞는 모델을 놓는다. 상태 키가 바뀐 칸만 다시 놓는다.</summary>
        public void UpdateFarm(Talehold.Sim.Core.World world)
        {
            var look = _cfg?.farmPlots;
            var farm = world?.Farm;
            if (look == null || farm == null || world.Map?.Def.OutdoorFacilityPlots?.ContainsKey(farm.Place) != true) return;
            if (_farmRoot == null) { _farmRoot = new GameObject("FarmPlots").transform; _farmRoot.SetParent(transform, false); }
            if (look.style == "terrain") { UpdateFarmPaint(world, look, farm); return; }
            foreach (var kv in farm.Plots)
            {
                var plot = kv.Value;
                var tile = farm.PlotTile(world, kv.Key);
                float growth = plot.Soil == Talehold.Sim.Economy.FarmSoil.Planted ? farm.GrowthFraction(world, plot) : 0f;
                string model; float height; Color? tint = null;
                switch (plot.Soil)
                {
                    case Talehold.Sim.Economy.FarmSoil.Tilled: model = look.tilled; height = look.plotHeight; break;
                    case Talehold.Sim.Economy.FarmSoil.Planted:
                        if (growth < look.sproutUntil) { model = look.sprout; height = look.plotHeight; }
                        else
                        {
                            model = look.CropModel(plot.Crop) ?? look.sprout;
                            float t = Mathf.InverseLerp(look.sproutUntil, 1f, growth);
                            height = look.cropHeight * Mathf.Lerp(look.minScale, 1f, t);
                        }
                        if (plot.Moisture > 0) tint = Hex(look.wetTint);
                        break;
                    case Talehold.Sim.Economy.FarmSoil.Withered: model = look.CropModel(plot.Crop) ?? look.stubble; height = look.cropHeight * look.minScale; tint = Hex(look.witheredTint); break;
                    case Talehold.Sim.Economy.FarmSoil.Stubble: model = look.stubble; height = look.plotHeight; break;
                    default: model = null; height = 0f; break; // 묵은 땅: 아무것도 없다
                }
                // 키: 모델·크기 단계(10%)·색 — 바뀔 때만 다시 놓는다
                string key = model + "|" + Mathf.RoundToInt(height * 10f) + "|" + (tint.HasValue ? ColorUtility.ToHtmlStringRGB(tint.Value) : "-");
                if (_plotShown.TryGetValue(tile, out var shown) && shown.key == key) continue;
                if (shown.go != null) Main3DPlan.Kill(shown.go);
                GameObject go = null;
                if (model != null && _art.Find(model) != null)
                {
                    var at = RegionalPosition(tile);
                    bool crop = model != look.tilled && model != look.sprout && model != look.stubble;
                    go = Place(_farmRoot, model, at, Hash(tile.X, tile.Y, 21) * 360f, height);
                    // 땅에 심기(21): 흙 블록은 고랑 윗면만, 작물은 붙은 흙만 묻힌다
                    float plotDepth = look.plotHeight * look.plotSink;
                    if (go != null) go.transform.position += Vector3.down * (crop ? height * look.cropSink : plotDepth);
                    // 작물 모델에는 흙 블록이 붙어 있어 키우면 흙도 작아진다: 간 흙을 밑에 깐다
                    GameObject soil = null;
                    if (go != null && crop && _art.Find(look.tilled) != null)
                    {
                        soil = Place(_farmRoot, look.tilled, at + Vector3.down * plotDepth, 0f, look.plotHeight);
                        if (soil != null) soil.transform.SetParent(go.transform, true);
                    }
                    // 색: 젖은 흙은 흙(밑에 깐 흙, 없으면 칸 모델)에만, 시든 작물은 작물에
                    var tinted = plot.Soil == Talehold.Sim.Economy.FarmSoil.Withered ? go : soil ?? (crop ? null : go);
                    if (tinted != null && tint.HasValue)
                    {
                        var block = new MaterialPropertyBlock();
                        block.SetColor(BaseColorId, tint.Value);
                        foreach (var r in tinted.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(block);
                    }
                }
                _plotShown[tile] = (key, go);
            }
        }

        Terrain _terrain;
        TerrainData _paintData;
        float[,,] _paintBase;
        string[] _layerNames;

        /// <summary>
        /// 지형 칠하기 준비(style terrain): 구운 지형 자산을 건드리지 않게 사본을 쓰고, paintLayers를 기존 층 질감 × 색으로 만들어 덧붙인다.
        /// </summary>
        bool PreparePaint(Main3DConfig.FarmPlotLook look)
        {
            if (_paintData != null) return true;
            if (_terrain == null || _terrain.terrainData == null) return false;
            var td = _terrain.terrainData;
            var layers = td.terrainLayers.ToList();
            var names = Main3DPlan.GroundNames.Take(layers.Count).ToList();
            foreach (var pl in look.paintLayers)
            {
                int from = names.IndexOf(pl.from);
                if (from < 0) continue;
                var src = layers[from];
                var tint = Hex(pl.tint) ?? Color.white;
                var layer = new TerrainLayer
                {
                    name = "Plot_" + pl.name, diffuseTexture = TintedCopy(src.diffuseTexture, tint), normalMapTexture = src.normalMapTexture,
                    normalScale = src.normalScale, tileSize = src.tileSize, tileOffset = src.tileOffset, smoothness = 0f, metallic = 0f, // 알파 = 매끈함: 0이어야 하늘을 비추지 않는다
                };
                layers.Add(layer);
                names.Add(pl.name);
            }
            td.terrainLayers = layers.ToArray();
            _paintData = td;
            _layerNames = names.ToArray();
            _paintBase = td.GetAlphamaps(0, 0, td.alphamapWidth, td.alphamapHeight);
            return true;
        }

        /// <summary>질감 사본 × 색(GPU로 읽어 오므로 원본이 읽기 불가여도 된다).</summary>
        static Texture2D TintedCopy(Texture2D src, Color tint)
        {
            if (src == null) return null;
            if (src.isReadable) // 읽을 수 있으면 그대로 곱한다(그래픽 장치로 읽어 오면 빨강·파랑이 뒤바뀐 적이 있다)
            {
                var copy = new Texture2D(src.width, src.height, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
                var sp = src.GetPixels();
                for (int i = 0; i < sp.Length; i++) sp[i] = new Color(sp[i].r * tint.r, sp[i].g * tint.g, sp[i].b * tint.b, 0f);
                copy.SetPixels(sp);
                copy.Apply(true);
                return copy;
            }
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(src.width, src.height, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
            tex.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels();
            for (int i = 0; i < px.Length; i++) px[i] = new Color(px[i].r * tint.r, px[i].g * tint.g, px[i].b * tint.b, 0f);
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        /// <summary>밭 칸 하나의 지형을 칠한다. mix가 null이면 원래 칠로 되돌린다. 칸에 꼭 맞게(가장자리 흐림 없음).</summary>
        void PaintPlot(SimTile tile, string[] mix)
        {
            var td = _paintData;
            int res = td.alphamapResolution, L = td.alphamapLayers, m = _cfg.forestMargin;
            float width = td.size.x, depth = td.size.z;
            int x0 = Mathf.FloorToInt((tile.X + m) / width * res), x1 = Mathf.CeilToInt((tile.X + m + 1) / width * res);
            int z0 = Mathf.FloorToInt((1 - (tile.Y + m + 1) / depth) * res), z1 = Mathf.CeilToInt((1 - (tile.Y + m) / depth) * res);
            x0 = Mathf.Clamp(x0, 0, res); x1 = Mathf.Clamp(x1, 0, res); z0 = Mathf.Clamp(z0, 0, res); z1 = Mathf.Clamp(z1, 0, res);
            if (x1 <= x0 || z1 <= z0) return;
            var w = new float[L];
            if (mix != null)
                foreach (var part in mix)
                {
                    var kv = part.Split(':');
                    int i = System.Array.IndexOf(_layerNames, kv[0]);
                    if (i >= 0 && i < L) w[i] += kv.Length > 1 && float.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : 1f;
                }
            float sum = w.Sum();
            var a = new float[z1 - z0, x1 - x0, L];
            for (int z = z0; z < z1; z++)
                for (int x = x0; x < x1; x++)
                    for (int l = 0; l < L; l++)
                        a[z - z0, x - x0, l] = mix == null || sum <= 0 ? (l < _paintBase.GetLength(2) ? _paintBase[z, x, l] : 0f) : w[l] / sum;
            td.SetAlphamaps(x0, z0, a);
        }

        /// <summary>
        /// 땅 칠하기(21 밭 칸 보기, style terrain): 밭 칸 자리의 지형을 상태별로 원래 땅 질감으로 다시 칠하고(칸에 꼭 맞게),
        /// 작물만 심는다(붙은 흙은 다 묻는다). 새싹·그루터기는 그 칸 모델을 깊이 묻어 싹·짚 끝만 낸다.
        /// </summary>
        void UpdateFarmPaint(Talehold.Sim.Core.World world, Main3DConfig.FarmPlotLook look, Talehold.Sim.Economy.FarmSystem farm)
        {
            bool paint = PreparePaint(look);
            foreach (var kv in farm.Plots)
            {
                var plot = kv.Value;
                var tile = farm.PlotTile(world, kv.Key);
                var soilState = plot.Soil;
                bool planted = soilState == Talehold.Sim.Economy.FarmSoil.Planted;
                bool withered = soilState == Talehold.Sim.Economy.FarmSoil.Withered;
                bool fallow = !planted && !withered && soilState != Talehold.Sim.Economy.FarmSoil.Tilled && soilState != Talehold.Sim.Economy.FarmSoil.Stubble;
                float growth = planted ? farm.GrowthFraction(world, plot) : 0f;
                bool sprout = planted && growth < look.sproutUntil;
                bool stubble = soilState == Talehold.Sim.Economy.FarmSoil.Stubble;
                // 새싹·그루터기: 그 칸 모델을 깊이 묻어 싹·짚 끝만 낸다. 자란 작물: 작물 모델에 붙은 흙만 묻는다.
                string crop = sprout ? look.sprout : stubble ? look.stubble : planted || withered ? look.CropModel(plot.Crop) : null;
                bool tip = sprout || stubble;
                float height = tip ? look.plotHeight
                    : crop != null ? look.cropHeight * Mathf.Lerp(look.minScale, 1f, Mathf.InverseLerp(look.sproutUntil, 1f, growth)) : 0f;
                string key = "g|" + (fallow ? "-" : "f") + "|" + crop + "|" + Mathf.RoundToInt(height * 20f) + "|"
                    + (plot.Moisture > 0 ? "w" : "-") + "|" + soilState;
                if (_plotShown.TryGetValue(tile, out var shown) && shown.key == key) continue;
                if (shown.go != null) Main3DPlan.Kill(shown.go);
                GameObject go = null;
                var at = new Vector3(tile.X, 0, -tile.Y);
                if (paint)
                {
                    string state = fallow ? null : withered ? "withered" : stubble ? "stubble" : plot.Moisture > 0 ? "wet" : sprout ? "sprout" : planted ? "planted" : "tilled";
                    PaintPlot(tile, state == null ? null : look.PaintOf(state) ?? look.PaintOf("tilled"));
                }
                if (crop != null && _art.Find(crop) != null)
                {
                    at.y = SurfaceY(at);
                    go = Place(_farmRoot, crop, at, Hash(tile.X, tile.Y, 21) * 360f, height);
                    if (go != null) go.transform.position += Vector3.down * (height * (tip ? look.tipSink : look.cropSinkGround));
                    if (go != null && withered && Hex(look.witheredTint) is Color wc)
                    {
                        var block = new MaterialPropertyBlock();
                        block.SetColor(BaseColorId, wc);
                        foreach (var rr in go.GetComponentsInChildren<Renderer>()) rr.SetPropertyBlock(block);
                    }
                }
                _plotShown[tile] = (key, go);
            }
        }

        static Color? Hex(string hex) => hex != null && ColorUtility.TryParseHtmlString("#" + hex, out var c) ? c : (Color?)null;

        /// <summary>밭 칸(밭고랑 가구 칸)인가: 밭 칸 보기가 그리므로 고정 작물 장식·밭고랑 모델을 그리지 않는다.</summary>
        bool IsPlotTile(MapDef map, SimTile t)
        {
            if (_cfg?.farmPlots == null) return false;
            foreach (var f in map.Furniture)
            {
                if (f.Pos == null || f.Pos.Length < 2 || f.Pos[0] != t.X || f.Pos[1] != t.Y) continue;
                foreach (var d in FurnitureDefs) if (d.Id == f.Type && d.Plot) return true;
            }
            return false;
        }

        // ───────── 산출 더미 (20.4 2단계) ─────────

        Transform _pileRoot;
        readonly Dictionary<string, int> _pileShown = new Dictionary<string, int>();

        /// <summary>더미마다 양 비율만큼 모델을 쌓아 그린다(가득이면 목록 전부). 개수가 바뀔 때만 다시 놓는다.</summary>
        public void UpdatePiles(Talehold.Sim.Core.World world)
        {
            if (world?.Haul == null || _cfg?.piles == null) return;
            foreach (var look in _cfg.piles)
            {
                var pile = Talehold.Sim.Economy.HaulSystem.PileOf(world, look.facility);
                int n = 0;
                if (pile.HasValue && look.models.Length > 0)
                {
                    float fill = world.Haul.Total(look.facility) / (float)Mathf.Max(1, pile.Value.def.Capacity);
                    n = Mathf.Clamp(Mathf.CeilToInt(fill * look.models.Length), 0, look.models.Length);
                }
                int key = n * 100000 + (pile.HasValue ? pile.Value.tile.X * 300 + pile.Value.tile.Y : 0);
                if (_pileShown.TryGetValue(look.facility, out var shown) && shown == key) continue;
                _pileShown[look.facility] = key;
                var old = transform.Find("Pile_" + look.facility);
                if (old != null) Main3DPlan.Kill(old.gameObject);
                if (n == 0 || !pile.HasValue) continue;
                var root = new GameObject("Pile_" + look.facility).transform;
                root.SetParent(transform, false);
                var t = pile.Value.tile;
                for (int i = 0; i < n; i++)
                {
                    // 칸 안 3×2 자리에 차례로(두 번째 줄은 조금 뒤)
                    float ox = ((i % 3) - 1) * 0.5f * look.spread, oz = (i / 3 == 0 ? 0.18f : -0.18f) * look.spread;
                    Place(root, look.models[i], new Vector3(t.X + ox, 0, -t.Y + oz), Hash(t.X + i, t.Y, 9) * 360f, look.height);
                }
            }
        }

        // ───────── 재고 그릇 (21.5 묶음 3) ─────────

        sealed class StockView
        {
            public Main3DConfig.StockLook Look;
            public Main3DConfig.StockHolder Holder;
            public SimTile Tile;
            public float Order;
            public GameObject[] Steps;
            public int Shown = -1;
        }
        readonly List<StockView> _stock = new List<StockView>();
        readonly Dictionary<Main3DConfig.StockLook, int> _stockShown = new Dictionary<Main3DConfig.StockLook, int>();

        /// <summary>장소의 기준 칸(첫 작업 지점). 없으면 null.</summary>
        static SimTile? StockPlace(MapDef map, string place)
        {
            if (place == null || map.Workplaces == null || !map.Workplaces.TryGetValue(place, out var pts) || pts.Count == 0) return null;
            return SimTile.From(pts[0]);
        }

        /// <summary>바깥 꾸밈 소품이 어느 재고 그릇인지: 종류가 맞고 장소 작업 지점 둘레 radius 칸 안.</summary>
        (Main3DConfig.StockLook look, Main3DConfig.StockHolder holder) StockOfProp(MapDef map, string kind, SimTile tile)
        {
            if (_cfg.stockLooks == null) return (null, null);
            foreach (var look in _cfg.stockLooks)
            {
                var holder = look.HolderOf(kind);
                if (holder == null || !(StockPlace(map, look.place) is SimTile c)) continue;
                if (Mathf.Abs(tile.X - c.X) <= look.radius && Mathf.Abs(tile.Y - c.Y) <= look.radius) return (look, holder);
            }
            return (null, null);
        }

        /// <summary>시설 가구가 어느 재고 그릇인지: 종류와 가구의 장소가 맞음.</summary>
        Main3DConfig.StockLook StockOfFurniture(string type, string place)
        {
            if (_cfg.stockLooks == null || place == null) return null;
            foreach (var look in _cfg.stockLooks) if (look.place == place && look.HolderOf(type) != null) return look;
            return null;
        }

        /// <summary>그릇 한 개: 단계 모델을 모두 같은 자리에 놓고 하나만 켠다(배치 편집은 묶음을 옮긴다).</summary>
        GameObject PlaceStock(Transform parent, Main3DConfig.StockLook look, Main3DConfig.StockHolder holder, SimTile? center,
            SimTile tile, Vector3 pos, float yaw, float height, bool shadows)
        {
            var box = new GameObject("Stock_" + holder.kind).transform;
            box.SetParent(parent, false);
            box.position = pos;
            var steps = new GameObject[holder.steps.Length];
            for (int i = 0; i < steps.Length; i++)
            {
                var step = holder.steps[i];
                var go = Place(parent, step.model, pos, yaw, height * (step.heightScale > 0 ? step.heightScale : 1f), shadows);
                if (go == null) continue;
                go.transform.SetParent(box, true);
                go.SetActive(i == 0);
                steps[i] = go;
            }
            float order = 0f;
            if (center is SimTile c) order = (tile.X - c.X) * (tile.X - c.X) + (tile.Y - c.Y) * (tile.Y - c.Y);
            _stock.Add(new StockView { Look = look, Holder = holder, Tile = tile, Order = order, Steps = steps });
            _stockShown.Remove(look);
            return box.gameObject;
        }

        readonly Dictionary<string, int> _stockPreview = new Dictionary<string, int>();

        /// <summary>캡처 도구 전용: 품목 재고를 이 값으로 보이게 한다(null이면 Sim 값으로 돌아감). Sim은 바꾸지 않는다.</summary>
        public void PreviewStock(string item, int? amount)
        {
            if (amount.HasValue) _stockPreview[item] = amount.Value; else _stockPreview.Remove(item);
            _stockShown.Clear();
        }

        /// <summary>품목 재고(시장 위탁 수량)만큼 가까운 그릇부터 찬 모델로 바꾼다. 재고가 바뀔 때만 다시 고른다.</summary>
        public void UpdateStock(Talehold.Sim.Core.World world)
        {
            var market = world?.Economy?.Market;
            if (market == null || _stock.Count == 0 || _cfg.stockLooks == null) return;
            foreach (var look in _cfg.stockLooks)
            {
                int stock = _stockPreview.TryGetValue(look.item, out var forced) ? forced : market.Stock(look.item);
                if (_stockShown.TryGetValue(look, out var shown) && shown == stock) continue;
                _stockShown[look] = stock;
                var mine = new List<StockView>();
                foreach (var v in _stock) if (v.Look == look) mine.Add(v);
                mine.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : a.Tile.Y != b.Tile.Y ? a.Tile.Y.CompareTo(b.Tile.Y) : a.Tile.X.CompareTo(b.Tile.X));
                for (int i = 0; i < mine.Count; i++)
                {
                    var v = mine[i];
                    int step = Main3DConfig.StockLook.StepIndex(v.Holder.steps, stock, i, look.perHolder);
                    if (step == v.Shown) continue;
                    v.Shown = step;
                    for (int k = 0; k < v.Steps.Length; k++) if (v.Steps[k] != null) v.Steps[k].SetActive(k == step);
                }
            }
        }

        /// <summary>배치 편집기 손잡이 (09 9.0.12): 가구 모델에 출처·칸·지은 때 위치를 적어 둔다.</summary>
        static PlacementHandle AddHandle(GameObject go, string source, string type, string place, string model, SimTile tile, float height)
        {
            if (go == null) return null;
            var h = go.AddComponent<PlacementHandle>();
            h.source = source; h.type = type; h.place = place; h.model = model;
            h.tileX = tile.X; h.tileY = tile.Y;
            h.originalPosition = go.transform.position; h.originalScale = go.transform.localScale; h.originalHeight = height;
            _ = h.Renderers; // 걸이의 도구처럼 나중에 붙는 물건은 고르기 범위에서 뺀다.
            return h;
        }

        /// <summary>실내 묶음이 있는 장소들 (배치 편집기: 실내 모두 열기).</summary>
        public IEnumerable<string> InteriorPlaces => _interiors.Keys;

        /// <summary>모델이 아직 없는 가구: look 크기·색의 상자(임시, 09 9.0.12).</summary>
        GameObject PlaceBox(Transform parent, string type, Vector3 pos, float yaw, float[] size, string hex)
        {
            if (_art.placeholder == null) return null;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Main3DPlan.Kill(go.GetComponent<Collider>());
            go.name = "Box_" + type;
            go.transform.SetParent(parent, false);
            go.transform.localScale = new Vector3(size[0], size[1], size[2]);
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            go.transform.position = pos + new Vector3(0, size[1] * 0.5f, 0);
            var mat = new Material(_art.placeholder);
            if (hex != null && ColorUtility.TryParseHtmlString("#" + hex, out var c)) mat.SetColor("_BaseColor", c);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        // ───────── 공통 ─────────

        GameObject Place(Transform parent, string id, Vector3 pos, float yaw, float height, bool shadows = true)
        {
            var model = _art.Find(id);
            if (model == null) return null;
            var go = Spawn(parent, model);
            var b = BoundsOf(go);
            go.transform.localScale = Vector3.one * (height / Mathf.Max(0.001f, b.size.y));
            Settle(go, pos, yaw + _cfg.ModelYawFix(id));
            if (!shadows) foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        GameObject Spawn(Transform parent, Main3DArt.Model model)
        {
            var go = Instantiate(model.prefab, parent);
            go.name = model.id;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (model.material != null) r.sharedMaterials = r.sharedMaterials.Select(_ => model.material).ToArray();
                if (model.night != null) _cam.NightSwaps.Add((r, model.material, model.night));
            }
            return go;
        }

        public static Bounds BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>회전을 정하고 바닥 가운데가 pos에 오게 옮긴다(피벗이 어디든).</summary>
        public static void Settle(GameObject go, Vector3 pos, float yaw)
        {
            var t = go.transform;
            t.rotation = Quaternion.Euler(0, yaw, 0);
            t.position = Vector3.zero;
            var b = BoundsOf(go);
            t.position = pos + new Vector3(-b.center.x, -b.min.y, -b.center.z);
        }

        static Transform Group(Transform parent, string name)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            return g;
        }

        /// <summary>좌표 고정 해시(같은 맵이면 같은 자리). System.Random을 쓰지 않는다.</summary>
        static float Hash(float x, float y, int seed)
        {
            unchecked
            {
                uint h = (uint)(Mathf.RoundToInt(x * 10) * 73856093) ^ (uint)(Mathf.RoundToInt(y * 10) * 19349663) ^ (uint)(seed * 83492791);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }
    }
}
