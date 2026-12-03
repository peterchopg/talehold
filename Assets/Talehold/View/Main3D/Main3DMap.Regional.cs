using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.Main3D
{
    public sealed partial class Main3DMap
    {
        const float SeaLevel = -1.65f;
        const float RiverLow = -0.42f;
        const float RiverHigh = -0.025f;
        readonly List<UnityEngine.Object> _regionalAssets = new List<UnityEngine.Object>();
        Transform _regionalWater, _regionalBoat;
        Material _regionalFoam;
        GameObject _regionalDock, _regionalAnchorage, _regionalSupports, _regionalClosure, _regionalGoods;
        GameObject _riverLowBanks, _riverHighBanks;
        Vector3 _boatAtDock, _boatAtSea, _boatDirection;
        Vector3 _regionalSite, _regionalApproach;
        RegionalRelief _regionalRelief;

        sealed class RegionalRelief
        {
            readonly Dictionary<SimTile, (string kind, float height)> _features =
                new Dictionary<SimTile, (string kind, float height)>();
            readonly int _w, _h;
            readonly string _id;

            public RegionalRelief(MapDef map)
            {
                _w = map.Grid.Width;
                _h = map.Grid.Height;
                _id = map.Terrain.Id;
                foreach (var feature in map.Terrain.Features)
                    foreach (var point in feature.Tiles)
                    {
                        var tile = SimTile.From(point);
                        _features[tile] = (feature.Kind, feature.Height);
                    }
            }

            SimTile InMap(SimTile tile) => new SimTile(Mathf.Clamp(tile.X, 0, _w - 1), Mathf.Clamp(tile.Y, 0, _h - 1));

            public string WaterKind(SimTile tile)
            {
                if (_features.TryGetValue(InMap(tile), out var feature) &&
                    (feature.kind == "water" || feature.kind == "shallows"))
                    return feature.kind;
                return null;
            }

            float At(SimTile tile)
            {
                if (!_features.TryGetValue(InMap(tile), out var f)) return 0f;
                if (f.kind == "water") return Mathf.Min(f.height, _id == "coast" ? -3.1f : -1.15f);
                if (f.kind == "shallows") return Mathf.Clamp(f.height, -0.34f, -0.12f);
                return f.height;
            }

            public float Height(float x, float y)
            {
                float originalX = x, originalY = y;
                if (_id == "coast")
                {
                    // Break up the rectangular source contours without moving the walkable tile centers.
                    float inland = Mathf.Clamp01((x + 20f) / 20f);
                    float jitterX = Mathf.Sin(x * Mathf.PI), jitterY = Mathf.Sin(y * Mathf.PI);
                    x += (Mathf.PerlinNoise(x * 0.43f + 14.2f, y * 0.43f + 39.8f) - 0.5f) * jitterX * jitterX * 0.94f;
                    y += (Mathf.PerlinNoise(x * 0.35f + 43.1f, y * 0.35f + 4.6f) - 0.5f) * jitterY * jitterY * 1.05f;
                    y = Mathf.Lerp((_h - 1) * 0.86f + (y - (_h - 1) * 0.86f) * 0.28f, y, inland);
                }
                else if (_id == "ford")
                {
                    float bend = Mathf.Sin(y * Mathf.PI);
                    y += (Mathf.PerlinNoise(x * 0.17f + 19f, y * 0.26f + 3f) - 0.5f) * bend * bend * 0.94f;
                }
                int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
                float fx = Mathf.SmoothStep(0, 1, x - x0), fy = Mathf.SmoothStep(0, 1, y - y0);
                float a = Mathf.Lerp(At(new SimTile(x0, y0)), At(new SimTile(x0 + 1, y0)), fx);
                float b = Mathf.Lerp(At(new SimTile(x0, y0 + 1)), At(new SimTile(x0 + 1, y0 + 1)), fx);
                float h = Mathf.Lerp(a, b, fy);
                var t = new SimTile(Mathf.RoundToInt(x), Mathf.RoundToInt(y));
                if (t == InMap(t) || WaterKind(t) != null) return h;
                return h + GroundY(originalX, originalY, _w, _h);
            }

            public int GroundLayer(SimTile t, MapScenery.Layout layout, HashSet<SimTile> built)
            {
                int layer = Main3DPlan.GroundOf(t, layout, _w, _h, built);
                if (layout.Yards.ContainsKey(t) || layout.Field.Contains(t) || built.Contains(t))
                    return layer;
                string water = WaterKind(t);
                if (water != null) return water == "shallows" || _id == "coast" ? 4 : 5;
                if (!_features.TryGetValue(InMap(t), out var f)) return layer;
                if (f.kind == "cliff" || f.kind == "rock") return Hash(t.X, t.Y, 95) < 0.7f ? 5 : Main3DPlan.Dirt;
                if (f.kind == "beach") return 4;
                if (f.kind == "meadow" && !layout.Path.Contains(t)) return Main3DPlan.Grass;
                return f.kind == "high_ground" ? 5 : layer;
            }
        }

        static RegionalRelief RegionalGround(MapDef map) => map.Terrain == null ? null : new RegionalRelief(map);

        public Vector3 RegionalSite => _regionalSite;
        public Vector3 RegionalApproach => _regionalApproach;
        public Vector3 RegionalBoatPosition => _regionalBoat == null ? _regionalSite : _regionalBoat.position;
        public Vector3 RegionalBoatHeading => _regionalBoat == null ? Vector3.forward : _regionalBoat.forward;
        public Vector3 RegionalViewDirection => _mapDef?.Terrain?.Id == "coast" && _boatDirection != Vector3.zero
            ? -_boatDirection : -_regionalApproach;

        public Vector3 RegionalPosition(SimTile tile)
        {
            var at = WorldAt(tile);
            at.y = SurfaceY(at);
            return at;
        }

        public float SurfaceY(Vector3 at)
        {
            if (_mapDef?.Terrain == null || _terrain == null) return 0;
            var local = at - _terrain.transform.position;
            var td = _terrain.terrainData;
            return td.GetInterpolatedHeight(local.x / td.size.x, local.z / td.size.z) + _terrain.transform.position.y;
        }

        void ReleaseRegionalAssets()
        {
            foreach (var asset in _regionalAssets) Main3DPlan.Kill(asset);
            _regionalAssets.Clear();
        }

        void BuildRegionalScenery(MapDef map)
        {
            _regionalWater = _regionalBoat = null;
            _regionalFoam = null;
            _regionalDock = _regionalAnchorage = _regionalSupports = _regionalClosure = _regionalGoods = null;
            _riverLowBanks = _riverHighBanks = null;
            _regionalSite = _regionalApproach = Vector3.zero;
            _regionalRelief = RegionalGround(map);
            if (_regionalRelief == null || map.Terrain.Sites.Count == 0) return;

            var region = map.Terrain;
            var site = region.Sites[0];
            var access = SimTile.From(site.Access);
            _regionalSite = RegionalPosition(access);
            var trail = region.Trails.Select(path => path.Select(SimTile.From).ToArray())
                .FirstOrDefault(path => path.Length > 1 && (path[0] == access || path[path.Length - 1] == access));
            if (trail != null)
            {
                var facing = WorldAt(trail[0] == access ? trail[Mathf.Min(3, trail.Length - 1)] : trail[Mathf.Max(0, trail.Length - 4)]) - WorldAt(access);
                _regionalApproach = facing.normalized;
            }
            if (_regionalApproach == Vector3.zero && map.Spawn?.Length >= 2)
                _regionalApproach = (WorldAt(SimTile.From(map.Spawn)) - WorldAt(access)).normalized;
            if (_regionalApproach == Vector3.zero) _regionalApproach = Vector3.back;

            var root = Group(_static, "Regional landscape");
            if (region.Id == "coast" || region.Id == "ford") BuildRegionalWater(root, map);
            if (region.Id == "coast") BuildCoast(root, map, access);
            else if (region.Id == "cave") BuildCave(root, map, site.Resources.Select(SimTile.From));
            else if (region.Id == "ford") BuildFord(root, map, site.Resources.Select(SimTile.From));
        }

        Material RegionalMaterial(string name, Color color, float smoothness = 0, bool emission = false)
        {
            if (_art.placeholder == null) return null;
            var mat = new Material(_art.placeholder) { name = name };
            mat.SetColor(BaseColorId, color);
            mat.SetFloat("_Smoothness", smoothness);
            if (emission)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * 0.22f);
            }
            _regionalAssets.Add(mat);
            return mat;
        }

        void BuildRegionalWater(Transform root, MapDef map)
        {
            bool sea = map.Terrain.Id == "coast";
            _regionalWater = Group(root, sea ? "Open sea" : "River");
            _regionalWater.position = Vector3.up * (sea ? SeaLevel : RiverLow);
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            var foamVertices = new List<Vector3>();
            var foamIndices = new List<int>();
            var shallowVertices = new List<Vector3>();
            var shallowIndices = new List<int>();
            var surfVertices = new List<Vector3>();
            var surfIndices = new List<int>();
            int margin = _cfg.forestMargin + 3;
            if (sea)
                Quad(vertices, indices, new Vector3(map.Grid.Width * 0.5f, 0, -map.Grid.Height * 0.5f), 260f, 260f);
            for (int y = -margin; y < map.Grid.Height + margin; y++)
                for (int x = -margin; x < map.Grid.Width + margin; x++)
                {
                    var t = new SimTile(x, y);
                    if (_regionalRelief.WaterKind(t) == null) continue;
                    bool edge = _regionalRelief.WaterKind(new SimTile(x - 1, y)) == null ||
                        _regionalRelief.WaterKind(new SimTile(x + 1, y)) == null ||
                        _regionalRelief.WaterKind(new SimTile(x, y + 1)) == null ||
                        _regionalRelief.WaterKind(new SimTile(x, y - 1)) == null;
                    var p = WorldAt(t);
                    float lip = !sea && edge ? 0.42f : 0.008f;
                    if (!sea) Quad(vertices, indices, p, 0.5f + lip, 0.5f + lip);
                    if (Hash(x, y, 90) < (edge ? 0.43f : 0.12f))
                    {
                        var tip = p + new Vector3((Hash(x, y, 91) - 0.5f) * 0.8f, 0.013f, (Hash(x, y, 92) - 0.5f) * 0.76f);
                        if (sea) Quad(foamVertices, foamIndices, tip, 0.022f, 0.17f + Hash(x, y, 94) * 0.33f);
                        else Quad(foamVertices, foamIndices, tip, 0.13f + Hash(x, y, 94) * 0.25f, 0.04f);
                    }
                }
            if (sea)
            {
                float startX = _terrain.transform.position.x;
                float startZ = _terrain.transform.position.z;
                Vector3 seaBound = _terrain.terrainData.size;
                const float stride = 0.42f;
                for (float z = startZ; z < startZ + seaBound.z - stride; z += stride)
                    for (float x = startX; x < startX + seaBound.x - stride; x += stride)
                    {
                        var a = SampleSea(x, z);
                        var b = SampleSea(x, z + stride);
                        var c = SampleSea(x + stride, z + stride);
                        var d = SampleSea(x + stride, z);
                        if (Mathf.Max(a.y, b.y, c.y, d.y) < -1.0f || Mathf.Min(a.y, b.y, c.y, d.y) > 0.05f) continue;
                        var first = new[] { a, b, c };
                        var second = new[] { a, c, d };
                        AddBand(first, -0.94f, 0.04f, 0.009f, shallowVertices, shallowIndices);
                        AddBand(second, -0.94f, 0.04f, 0.009f, shallowVertices, shallowIndices);
                        if (Mathf.PerlinNoise(x * 0.8f + 71f, z * 0.8f + 41f) < 0.42f) continue;
                        AddBand(first, -0.19f, -0.06f, 0.02f, surfVertices, surfIndices);
                        AddBand(second, -0.19f, -0.06f, 0.02f, surfVertices, surfIndices);
                    }
            }
            else
            {
                var riverCells = map.Terrain.Cells("water").ToArray();
                if (riverCells.Length > 0)
                {
                    var fordTint = RegionalMaterial("River edges", new Color(0.22f, 0.42f, 0.40f), 0.42f, true);
                    _riverLowBanks = RiverBanks(RiverLow, fordTint);
                    _riverHighBanks = RiverBanks(RiverHigh, fordTint);
                    if (_riverHighBanks != null) _riverHighBanks.SetActive(false);
                }

                GameObject RiverBanks(float level, Material mat)
                {
                    var v = new List<Vector3>();
                    var i = new List<int>();
                    float near = -riverCells.Min(t => t.Y) + 1.5f;
                    float far = -riverCells.Max(t => t.Y) - 1.5f;
                    const float stride = 0.45f;
                    for (float z = far; z < near; z += stride)
                        for (float x = -margin; x < map.Grid.Width + margin; x += stride)
                        {
                            var a = At(x, z); var b = At(x, z + stride);
                            var c = At(x + stride, z + stride); var d = At(x + stride, z);
                            if (Mathf.Max(a.y, b.y, c.y, d.y) < -0.42f || Mathf.Min(a.y, b.y, c.y, d.y) > 0.015f) continue;
                            AddBand(new[] { a, b, c }, -0.42f, 0.012f, 0.01f, v, i);
                            AddBand(new[] { a, c, d }, -0.42f, 0.012f, 0.01f, v, i);
                        }
                    return RegionalMesh(_regionalWater, "River shelves", v, i, mat, false);

                    Vector3 At(float x, float z) => new Vector3(x, SurfaceY(new Vector3(x, 0, z)) - level, z);
                }
            }
            Color water = sea ? new Color(0.11f, 0.29f, 0.36f) : new Color(0.16f, 0.38f, 0.41f);
            RegionalMesh(_regionalWater, "Surface", vertices, indices, RegionalMaterial("Water", water, 0.7f, true), false);
            RegionalMesh(_regionalWater, "Coastal shallows", shallowVertices, shallowIndices,
                RegionalMaterial("Coastal shallows", new Color(0.23f, 0.46f, 0.44f), 0.49f, true), false);
            RegionalMesh(_regionalWater, "Breakers", surfVertices, surfIndices,
                RegionalMaterial("Breakers", new Color(0.65f, 0.76f, 0.63f), 0.42f, true), false);
            _regionalFoam = RegionalMaterial("Ripples", new Color(0.38f, 0.61f, 0.59f), 0.45f, true);
            RegionalMesh(_regionalWater, "Ripples", foamVertices, foamIndices, _regionalFoam, false);

            Vector3 SampleSea(float x, float z)
            {
                var p = new Vector3(x, 0, z);
                return new Vector3(x, SurfaceY(p) - SeaLevel, z);
            }

            static void Quad(List<Vector3> v, List<int> i, Vector3 p, float w, float d)
            {
                int k = v.Count;
                v.Add(p + new Vector3(-w, 0, -d)); v.Add(p + new Vector3(-w, 0, d));
                v.Add(p + new Vector3(w, 0, d)); v.Add(p + new Vector3(w, 0, -d));
                i.Add(k); i.Add(k + 1); i.Add(k + 2); i.Add(k); i.Add(k + 2); i.Add(k + 3);
            }
        }

        static void AddBand(IReadOnlyList<Vector3> triangle, float bottom, float top, float lift,
            List<Vector3> vertices, List<int> triangles)
        {
            var polygon = Clip(Clip(triangle, bottom, true), top, false);
            if (polygon.Count < 3) return;
            int first = vertices.Count;
            foreach (var p in polygon) vertices.Add(new Vector3(p.x, lift, p.z));
            for (int i = 1; i < polygon.Count - 1; i++)
            {
                triangles.Add(first); triangles.Add(first + i); triangles.Add(first + i + 1);
            }

            static List<Vector3> Clip(IReadOnlyList<Vector3> input, float boundary, bool above)
            {
                var output = new List<Vector3>(5);
                for (int i = 0; i < input.Count; i++)
                {
                    var a = input[i];
                    var b = input[(i + 1) % input.Count];
                    bool keepA = above ? a.y >= boundary : a.y <= boundary;
                    bool keepB = above ? b.y >= boundary : b.y <= boundary;
                    if (keepA) output.Add(a);
                    if (keepA != keepB) output.Add(Vector3.Lerp(a, b, (boundary - a.y) / (b.y - a.y)));
                }
                return output;
            }
        }

        GameObject RegionalMesh(Transform root, string name, List<Vector3> v, List<int> i, Material mat, bool shadows)
        {
            if (v.Count == 0 || mat == null) return null;
            var mesh = new Mesh { name = name, indexFormat = v.Count > ushort.MaxValue
                ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(v);
            mesh.SetTriangles(i, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _regionalAssets.Add(mesh);
            return AddMeshObject(root, name, mesh, mat, shadows);
        }

        void BuildCoast(Transform root, MapDef map, SimTile access)
        {
            foreach (var t in map.Terrain.Cells("cliff"))
            {
                if (ManhattanDistance(t, access) <= 3 || Hash(t.X, t.Y, 107) < 0.32f) continue;
                var p = RegionalPosition(t) - Vector3.up * 0.54f;
                Place(root, "rock", p, Hash(t.X, t.Y, 108) * 360f, Mathf.Lerp(0.77f, 2.65f, Hash(t.X, t.Y, 109)));
            }
            var waterCells = map.Terrain.Cells("water").ToArray();
            if (waterCells.Length == 0) return;
            var wet = waterCells.OrderBy(t => ManhattanDistance(t, access)).ThenBy(t => t.Y).ThenBy(t => t.X).First();
            Vector3 water = WorldAt(wet) + Vector3.up * SeaLevel;
            _boatDirection = (water - _regionalSite);
            _boatDirection.y = 0;
            _boatDirection = _boatDirection.sqrMagnitude > 0.01f ? _boatDirection.normalized : -_regionalApproach;
            var pier = Group(root, "Landing");
            pier.position = _regionalSite;
            pier.rotation = Quaternion.LookRotation(_boatDirection);
            var wood = RegionalMaterial("Weathered landing", new Color(0.39f, 0.24f, 0.14f));
            var endGrain = RegionalMaterial("Pier supports", new Color(0.25f, 0.16f, 0.11f));
            float length = Vector3.Distance(WorldAt(wet), WorldAt(access));
            float pierFloor = SeaLevel + 0.35f;
            float pierDrop = pierFloor - _regionalSite.y;
            int steps = Mathf.Max(5, Mathf.CeilToInt((length + 0.35f) / 0.27f));
            for (int i = 0; i < steps; i++)
            {
                float t = (i + 1f) / steps;
                var pos = new Vector3(0, Mathf.Lerp(-0.09f, pierDrop, Mathf.Clamp01(t * 1.3f)), t * length);
                RegionalBlock(pier, "Landing tread", pos, new Vector3(1.2f, 0.14f, length / steps + 0.035f),
                    i % 3 == 0 ? endGrain : wood);
            }
            var dock = Group(pier, "Completed pier");
            _regionalDock = dock.gameObject;
            _regionalDock.SetActive(false);
            for (int i = 0; i < 12; i++)
            {
                float z = length + i * 0.19f;
                RegionalBlock(dock, "Pier plank", new Vector3(0, pierDrop, z),
                    new Vector3(1.42f, 0.11f, 0.18f), i % 3 == 0 ? endGrain : wood);
                if (i % 4 != 0) continue;
                RegionalBlock(dock, "Pier post", new Vector3(-0.57f, pierDrop - 0.18f, z), new Vector3(0.18f, 1.28f, 0.18f), endGrain);
                RegionalBlock(dock, "Pier post", new Vector3(0.57f, pierDrop - 0.18f, z), new Vector3(0.18f, 1.28f, 0.18f), endGrain);
            }
            Place(root, "barrel", _regionalSite + Vector3.Cross(Vector3.up, _boatDirection) * 0.79f, 40f, 0.58f);
            var chart = Group(root, "Anchorage marker");
            _regionalAnchorage = chart.gameObject;
            Place(chart, "plot_sign", _regionalSite - Vector3.Cross(Vector3.up, _boatDirection) * 0.82f, 26f, 1.06f);
            _regionalAnchorage.SetActive(false);
            _boatAtDock = pier.TransformPoint(new Vector3(1.28f, pierDrop - 0.19f, length + 1.08f));
            _boatAtSea = waterCells.Select(t => WorldAt(t) + Vector3.up * (SeaLevel + 0.16f))
                .Where(p => Vector3.Distance(p, _boatAtDock) > 4f &&
                    Vector3.Distance(p, _boatAtDock) < 11f && Vector3.Dot(_boatDirection, (p - _boatAtDock).normalized) > 0.45f)
                .OrderByDescending(p => Vector3.Distance(p, _boatAtDock)).DefaultIfEmpty(_boatAtDock).First();
            BuildBoat(root, wood, endGrain);
        }

        void BuildBoat(Transform root, Material wood, Material trim)
        {
            _regionalBoat = Group(root, "Scouting boat");
            _regionalBoat.gameObject.SetActive(false);
            _regionalBoat.position = _boatAtDock;
            _regionalBoat.rotation = Quaternion.LookRotation(_boatDirection);
            var outline = new[] { new Vector3(0, 0.43f, 1.31f), new Vector3(-0.48f, 0.37f, 0.61f),
                new Vector3(-0.54f, 0.33f, -0.6f), new Vector3(-0.24f, 0.38f, -1.06f),
                new Vector3(0.24f, 0.38f, -1.06f), new Vector3(0.54f, 0.33f, -0.6f), new Vector3(0.48f, 0.37f, 0.61f) };
            var v = new List<Vector3>();
            var i = new List<int>();
            for (int k = 0; k < outline.Length; k++)
            {
                Vector3 a = outline[k], b = outline[(k + 1) % outline.Length];
                Vector3 c = new Vector3(a.x * 0.71f, -0.13f, a.z * 0.89f), d = new Vector3(b.x * 0.71f, -0.13f, b.z * 0.89f);
                int n = v.Count;
                v.Add(a); v.Add(b); v.Add(d); v.Add(c);
                i.Add(n); i.Add(n + 1); i.Add(n + 2); i.Add(n); i.Add(n + 2); i.Add(n + 3);
                n = v.Count;
                v.Add(a); v.Add(b); v.Add(d); v.Add(c);
                i.Add(n); i.Add(n + 2); i.Add(n + 1); i.Add(n); i.Add(n + 3); i.Add(n + 2);
                Vector3 edge = b - a;
                RegionalBlock(_regionalBoat, "Gunwale", (a + b) * 0.5f, new Vector3(0.075f, 0.085f, edge.magnitude),
                    trim).transform.localRotation = Quaternion.LookRotation(edge);
            }
            RegionalMesh(_regionalBoat, "Clinker hull", v, i, wood, true);
            RegionalBlock(_regionalBoat, "Floorboards", new Vector3(0, 0.09f, 0), new Vector3(0.69f, 0.08f, 1.55f), wood);
            foreach (float z in new[] { -0.53f, 0.18f })
                RegionalBlock(_regionalBoat, "Thwart", new Vector3(0, 0.24f, z), new Vector3(0.88f, 0.09f, 0.21f), trim);
            RegionalBlock(_regionalBoat, "Oar", new Vector3(-0.57f, 0.33f, -0.04f), new Vector3(0.072f, 0.048f, 1.56f), wood)
                .transform.localRotation = Quaternion.Euler(5f, 46f, 0f);
            RegionalBlock(_regionalBoat, "Oar", new Vector3(0.57f, 0.33f, -0.04f), new Vector3(0.072f, 0.048f, 1.56f), wood)
                .transform.localRotation = Quaternion.Euler(5f, -46f, 0f);
        }

        void BuildCave(Transform root, MapDef map, IEnumerable<SimTile> resources)
        {
            var entry = Group(root, "Rock gallery entrance");
            entry.position = _regionalSite;
            entry.rotation = Quaternion.LookRotation(_regionalApproach);
            var wood = RegionalMaterial("Pit props", new Color(0.29f, 0.17f, 0.085f));
            var dark = RegionalMaterial("Gallery shadow", new Color(0.025f, 0.021f, 0.022f));
            var closure = RegionalMaterial("Closed gallery", new Color(0.56f, 0.31f, 0.14f));
            var a = new Vector3(-1.2f, 0.09f, 0.34f);
            var b = new Vector3(1.2f, 0.09f, 0.34f);
            var c = new Vector3(1.03f, 1.73f, -0.76f);
            var d = new Vector3(0.45f, 2.48f, -1.28f);
            var e = new Vector3(-0.58f, 2.35f, -1.25f);
            var f = new Vector3(-1.11f, 1.57f, -0.65f);
            RegionalMesh(entry, "Dark recess", new List<Vector3> { a, b, c, d, e, f },
                new List<int> { 0, 1, 2, 0, 2, 3, 0, 3, 4, 0, 4, 5 }, dark, false);
            var floor = new List<Vector3> { new Vector3(-1.14f, 0.035f, 0.36f), new Vector3(-0.83f, 0.038f, 1.02f),
                new Vector3(0.72f, 0.038f, 1.08f), new Vector3(1.04f, 0.035f, 0.36f) };
            RegionalMesh(entry, "Shadow under the overhang", floor, new List<int> { 0, 1, 2, 0, 2, 3 }, dark, false);
            var slate = new Color(0.33f, 0.32f, 0.29f);
            var shale = new Color(0.41f, 0.39f, 0.35f);
            TintRock(root, entry.TransformPoint(new Vector3(-1.81f, -0.21f, -0.82f)), 84f, 2.65f, slate);
            TintRock(root, entry.TransformPoint(new Vector3(1.79f, -0.2f, -0.78f)), 153f, 2.47f, shale);
            TintRock(root, entry.TransformPoint(new Vector3(-0.47f, 1.98f, -1.94f)), 72f, 1.22f, shale);
            TintRock(root, entry.TransformPoint(new Vector3(0.72f, 2.06f, -1.86f)), 165f, 1.13f, slate);
            Place(root, "piece_lantern", entry.TransformPoint(new Vector3(-1.24f, 1.31f, 0.37f)), entry.eulerAngles.y, 0.52f);
            Place(root, "wheelbarrow", entry.TransformPoint(new Vector3(1.13f, 0.01f, 1.93f)), entry.eulerAngles.y + 28f, 0.67f);
            var support = Group(entry, "Gallery timbering");
            _regionalSupports = support.gameObject;
            _regionalSupports.SetActive(false);
            var beam = RegionalMaterial("New pine timbering", new Color(0.58f, 0.37f, 0.18f));
            RegionalBlock(support, "Pit prop", new Vector3(-0.98f, 1.11f, 0.35f), new Vector3(0.23f, 2.22f, 0.24f), beam);
            RegionalBlock(support, "Pit prop", new Vector3(0.98f, 1.11f, 0.35f), new Vector3(0.23f, 2.22f, 0.24f), beam);
            RegionalBlock(support, "Lintel", new Vector3(0, 2.16f, 0.35f), new Vector3(2.24f, 0.24f, 0.28f), beam);
            var barrier = Group(entry, "Blocked gallery");
            _regionalClosure = barrier.gameObject;
            RegionalBlock(barrier, "Barricade", new Vector3(0, 0.49f, 0.2f), new Vector3(1.82f, 0.17f, 0.16f), closure)
                .transform.localRotation = Quaternion.Euler(0, 0, 24f);
            RegionalBlock(barrier, "Barricade", new Vector3(0, 0.49f, 0.23f), new Vector3(1.82f, 0.17f, 0.16f), wood)
                .transform.localRotation = Quaternion.Euler(0, 0, -24f);
            Place(barrier, "rock", entry.TransformPoint(new Vector3(0.24f, 0.04f, 0.18f)), 53f, 0.65f);
            _regionalClosure.SetActive(false);
            foreach (var t in resources)
            {
                var at = RegionalPosition(t) - Vector3.up * 0.09f;
                if (Vector3.Distance(at, _regionalSite) < 2.1f)
                    at += Vector3.Cross(Vector3.up, _regionalApproach) * (Hash(t.X, t.Y, 120) > 0.5f ? 0.74f : -0.74f);
                TintRock(root, at, Hash(t.X, t.Y, 123) * 360f, 0.51f, new Color(0.54f, 0.50f, 0.43f));
            }
            foreach (var t in map.Terrain.Cells("rock"))
            {
                float strata = Mathf.PerlinNoise(t.X * 0.27f + 16f, t.Y * 0.38f + 77f);
                if (strata < 0.54f || Hash(t.X, t.Y, 124) < 0.76f ||
                    Vector3.Distance(RegionalPosition(t), _regionalSite) < 4.8f) continue;
                float height = Mathf.Lerp(0.48f, 1.43f, Hash(t.X, t.Y, 126));
                TintRock(root, RegionalPosition(t) - Vector3.up * (height * 0.32f),
                    Hash(t.X, t.Y, 125) * 360f, height, Color.Lerp(slate, shale, strata));
            }
        }

        void TintRock(Transform root, Vector3 pos, float yaw, float height, Color tone)
        {
            var rock = Place(root, "rock", pos, yaw, height);
            if (rock == null) return;
            var color = new MaterialPropertyBlock();
            color.SetTexture(Shader.PropertyToID("_BaseMap"), Texture2D.whiteTexture);
            color.SetColor(BaseColorId, tone);
            foreach (var renderer in rock.GetComponentsInChildren<Renderer>()) renderer.SetPropertyBlock(color);
        }

        void BuildFord(Transform root, MapDef map, IEnumerable<SimTile> resources)
        {
            var paths = new HashSet<SimTile>(map.Terrain.Trails.SelectMany(p => p).Select(SimTile.From));
            var highGround = new HashSet<SimTile>(map.Terrain.Cells("high_ground"));
            var river = new HashSet<SimTile>(map.Terrain.Cells("water"));
            var bank = new HashSet<SimTile>();
            foreach (var t in river)
            {
                bank.Add(new SimTile(t.X, t.Y - 1));
                bank.Add(new SimTile(t.X, t.Y + 1));
            }
            bank.ExceptWith(river);
            foreach (var t in bank.OrderBy(t => t.Y).ThenBy(t => t.X))
            {
                if (!map.Grid.InBounds(t) || !map.Grid.IsWalkable(t) || NearTile(t, paths, 1) ||
                    highGround.Contains(t) || _regionalRelief.WaterKind(t) != null || Hash(t.X, t.Y, 136) > 0.83f) continue;
                var at = RegionalPosition(t);
                float fringe = river.Contains(new SimTile(t.X, t.Y - 1)) ? 1f : -1f;
                var rush = at + new Vector3((Hash(t.X, t.Y, 139) - 0.5f) * 0.65f, 0f, fringe * 0.27f);
                rush.y = SurfaceY(rush);
                Place(root, "grass_tuft", rush, Hash(t.X, t.Y, 138) * 360f, 0.36f + Hash(t.X, t.Y, 140) * 0.43f, false);
                if (Hash(t.X, t.Y, 142) > 0.73f)
                    TintRock(root, rush + Vector3.down * 0.06f, Hash(t.X, t.Y, 141) * 360f, 0.24f, new Color(0.37f, 0.39f, 0.32f));
            }
            foreach (var t in map.Terrain.Cells("shallows"))
            {
                if (Hash(t.X, t.Y, 130) > 0.66f) continue;
                Vector3 at = RegionalPosition(t);
                at.y = Mathf.Min(-0.235f, at.y);
                TintRock(root, at, Hash(t.X, t.Y, 131) * 360f, 0.15f, new Color(0.48f, 0.45f, 0.37f));
            }
            foreach (var t in highGround.OrderBy(t => t.Y).ThenBy(t => t.X))
            {
                int side = highGround.Contains(new SimTile(t.X - 1, t.Y)) ? 1 : -1;
                if (highGround.Contains(new SimTile(t.X + side, t.Y)) || Hash(t.X, t.Y, 132) > 0.85f) continue;
                var off = new Vector3(0.39f * side, -0.30f, (Hash(t.X, t.Y, 133) - 0.5f) * 0.44f);
                TintRock(root, RegionalPosition(t) + off, Hash(t.X, t.Y, 144) * 360f, 0.52f,
                    new Color(0.42f, 0.40f, 0.31f));
            }

            var harvest = resources.ToArray();
            var meadow = Group(root, "Far-bank field");
            foreach (var t in map.Terrain.Cells("meadow"))
            {
                if (paths.Contains(t) || harvest.Contains(t) || t.X % 2 == 0) continue;
                var at = RegionalPosition(t);
                Place(meadow, "plot_tilled", at - Vector3.up * 0.035f, 90f, 0.08f, false);
                Place(meadow, "crop_barley", at + Vector3.forward * 0.24f, Hash(t.X, t.Y, 134) * 360f, 0.42f, false);
                Place(meadow, "crop_barley", at - Vector3.forward * 0.24f, Hash(t.X, t.Y, 135) * 360f, 0.34f, false);
            }
            var goods = Group(root, "Far-bank harvest");
            _regionalGoods = goods.gameObject;
            foreach (var t in harvest)
            {
                var at = RegionalPosition(t);
                Place(goods, "produce_cart", at + Vector3.right * 0.26f, 35f, 0.82f);
                Place(goods, "crate_stack", at + Vector3.left * 0.46f, 72f, 0.57f);
            }
        }

        static GameObject RegionalBlock(Transform root, string name, Vector3 center, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Main3DPlan.Kill(go.GetComponent<Collider>());
            go.transform.SetParent(root, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        public void UpdateRegionalScenery(World world, float alpha)
        {
            var work = world?.TerrainWork;
            if (work == null) return;
            if (_regionalDock != null) _regionalDock.SetActive(work.DockBuilt);
            if (_regionalAnchorage != null) _regionalAnchorage.SetActive(work.AnchorageFound);
            if (_regionalSupports != null) _regionalSupports.SetActive(work.Reinforced);
            if (_regionalClosure != null) _regionalClosure.SetActive(work.CaveClosed);
            if (_regionalGoods != null) _regionalGoods.SetActive(work.FordGoodsRemaining > 0);
            if (_regionalWater != null && _mapDef.Terrain.Id == "ford")
            {
                _regionalWater.position = Vector3.up * (work.WaterHigh ? RiverHigh : RiverLow);
                if (_riverLowBanks != null) _riverLowBanks.SetActive(!work.WaterHigh);
                if (_riverHighBanks != null) _riverHighBanks.SetActive(work.WaterHigh);
            }
            bool rough = _mapDef.Terrain.Id == "ford" ? work.WaterHigh : work.WindHigh;
            if (_regionalFoam != null)
                _regionalFoam.SetColor(BaseColorId, rough ? new Color(0.59f, 0.72f, 0.68f) : new Color(0.38f, 0.61f, 0.59f));

            if (_regionalBoat == null) return;
            _regionalBoat.gameObject.SetActive(work.DockBuilt);
            if (!work.DockBuilt) return;
            bool sailing = work.Current == TerrainJob.ScoutCoast && work.Stage == TerrainWorkStage.Away;
            float progress = sailing ? Mathf.Clamp01(((float)work.Progress + alpha) / Mathf.Max(1f, work.Required)) : 0f;
            float distance = Mathf.Sin(progress * Mathf.PI);
            if (sailing && work.WindHigh && progress > 0.5f) distance = Mathf.Max(distance, 0.62f);
            _regionalBoat.position = Vector3.Lerp(_boatAtDock, _boatAtSea, distance);
            _regionalBoat.rotation = Quaternion.LookRotation(progress <= 0.5f ? _boatDirection : -_boatDirection);
        }

        public Vector3? BoatDeck(World world, CharacterId id)
        {
            var work = world.TerrainWork;
            if (_regionalBoat == null || !_regionalBoat.gameObject.activeSelf || work?.Worker != id ||
                work.Current != TerrainJob.ScoutCoast || work.Stage != TerrainWorkStage.Away)
                return null;
            return _regionalBoat.TransformPoint(new Vector3(0, 0.16f, -0.12f));
        }
    }
}
