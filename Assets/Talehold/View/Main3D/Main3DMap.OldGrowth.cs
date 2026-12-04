using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.Main3D
{
    public sealed partial class Main3DMap
    {
        const int ClearingRadius = 2;
        readonly Dictionary<SimTile, GameObject> _oldGrowthHerbs = new Dictionary<SimTile, GameObject>();
        readonly Dictionary<SimTile, (int amount, GameObject pile)> _oldGrowthTimber = new Dictionary<SimTile, (int, GameObject)>();
        Transform _oldGrowthTimberRoot;

        static void FollowOldGrowthHaulRoutes(World world, MapScenery.Layout layout)
        {
            if (!(OutdoorGathering.Dropoff(world) is SimTile dropoff)) return;
            var grove = world.Map.Def.OldGrowth;
            // 길 그림도 작업 명령과 같은 이동 격자를 사용한다.
            var finder = new Pathfinder(world.Map.Grid);
            var routes = new HashSet<SimTile>();
            foreach (var area in grove.Areas)
            {
                var access = SimTile.From(area.Access);
                var outbound = finder.FindPath(dropoff, access);
                var inbound = finder.FindPath(access, dropoff);
                if (outbound == null || inbound == null) return;
                routes.UnionWith(outbound);
                routes.UnionWith(inbound);
            }
            layout.Path.ExceptWith(grove.Trails.Select(SimTile.From).Where(t => !layout.Inside.Contains(t)));
            layout.Path.UnionWith(routes);
            layout.Path.UnionWith(world.Map.Def.GatePassage.Select(SimTile.From));
        }

        static Dictionary<SimTile, int> OldGrowthGround(MapDef map, MapScenery.Layout layout)
        {
            var paint = new Dictionary<SimTile, int>();
            var grove = map.OldGrowth;
            var gate = new HashSet<SimTile>(map.GatePassage.Select(SimTile.From));
            var trails = new HashSet<SimTile>(layout.Path.Where(t => !layout.Inside.Contains(t)));
            var ridge = new HashSet<SimTile>(grove.Ridge.Select(SimTile.From));
            var access = grove.Areas.Select(a => SimTile.From(a.Access)).ToArray();
            int cobble = System.Array.IndexOf(Main3DPlan.GroundNames, "cobble");
            for (int y = 0; y < map.Grid.Height; y++)
                for (int x = 0; x < map.Grid.Width; x++)
                {
                    var t = new SimTile(x, y);
                    if (!map.Grid.IsWalkable(t) || layout.Yards.ContainsKey(t) || layout.Field.Contains(t)) continue;
                    if (gate.Contains(t) || (layout.Path.Contains(t) && NearTile(t, gate, 1)))
                        paint[t] = cobble;
                    else if (trails.Contains(t))
                        paint[t] = Main3DPlan.Dirt;
                    else if (!layout.Inside.Contains(t))
                    {
                        if (NearTile(t, access, ClearingRadius))
                            paint[t] = NearTile(t, access, 1) || Hash(x, y, 61) > 0.55f ? Main3DPlan.Dirt : Main3DPlan.Grass;
                        else if (ridge.Contains(t))
                            paint[t] = Hash(x, y, 62) > 0.6f ? Main3DPlan.Dirt : Main3DPlan.Soil;
                        else if (Nearby(t, trails) || Mathf.PerlinNoise(x * 0.15f + 17f, y * 0.15f + 113f) > 0.56f)
                            paint[t] = Main3DPlan.Grass;
                    }
                }
            return paint;
        }

        static bool NearTile(SimTile tile, IEnumerable<SimTile> points, int radius)
        {
            foreach (var point in points)
                if (ManhattanDistance(tile, point) <= radius) return true;
            return false;
        }

        static int ManhattanDistance(SimTile a, SimTile b) => Mathf.Abs(a.X - b.X) + Mathf.Abs(a.Y - b.Y);

        static bool Nearby(SimTile t, HashSet<SimTile> tiles)
        {
            for (int i = 0; i < WalkableGrid.StraightDirections; i++)
            {
                var d = WalkableGrid.Directions[i];
                if (tiles.Contains(new SimTile(t.X + d.X, t.Y + d.Y))) return true;
            }
            return false;
        }

        string OldGrowthTree(MapScenery.Prop p, string[] fallback, bool narrowCrown)
        {
            float cover = Mathf.PerlinNoise(p.X * 0.17f + 31f, p.Y * 0.17f + 67f);
            float choice = Hash(p.X, p.Y, 65);
            float pineShare = narrowCrown ? 0.88f : Mathf.Lerp(0.56f, 0.87f, cover);
            string model = choice < pineShare ? "pine"
                : choice < 0.89f ? "oak" : choice < 0.96f ? "maple_b" : "maple";
            return _art.Find(model) != null ? model : fallback[0];
        }

        static float OldGrowthTreeHeight(MapScenery.Prop p, string model, float height)
        {
            float age = Hash(p.X, p.Y, 63);
            return height * Mathf.Lerp(0.78f, model == "oak" ? 1.46f : 1.22f, age);
        }

        HashSet<SimTile> BuildOldGrowthGate(MapDef map, MapScenery.Layout layout)
        {
            var wall = _art.Find("wall");
            if (wall == null || map.GatePassage.Count == 0) return null;
            var passage = new HashSet<SimTile>(map.GatePassage.Select(SimTile.From));
            var candidates = passage.OrderBy(t => t.Y).ThenBy(t => t.X);
            var piers = new HashSet<SimTile>();
            foreach (var center in candidates)
            {
                if (BuildAcross(center, 1, 0) || BuildAcross(center, 0, 1)) break;
            }
            return piers;

            bool BuildAcross(SimTile center, int dx, int dy)
            {
                var a = Step(center, -1);
                while (passage.Contains(a)) a = Step(a, -1);
                var b = Step(center, 1);
                while (passage.Contains(b)) b = Step(b, 1);
                if (!layout.Walls.Contains(a) || !layout.Walls.Contains(b)) return false;
                piers.Add(a);
                piers.Add(b);

                var root = Group(_static, "Gatehouse");
                var start = WorldAt(a);
                var end = WorldAt(b);
                var middle = (start + end) * 0.5f;
                var across = (end - start).normalized;
                float span = Vector3.Distance(start, end);
                var normal = new Vector3(-across.z, 0, across.x);
                var test = TileAt(middle + normal * 2f);
                if (layout.Inside.Contains(test)) normal = -normal;
                float face = Mathf.Atan2(-normal.x, -normal.z) * Mathf.Rad2Deg;

                Place(root, "tower", start, face, TowerHeight + 0.6f);
                Place(root, "tower", end, face, TowerHeight + 0.6f);
                PlaceStretched(root, wall, middle + Vector3.up * 2.4f, dx != 0, span, 1.35f);
                Place(root, "piece_banner", middle + normal * 0.41f + Vector3.up * 2.53f, face, 0.9f);

                foreach (int side in new[] { -1, 1 })
                {
                    var pier = side < 0 ? start : end;
                    Place(root, "piece_lantern", pier + normal * 0.66f + Vector3.up * 2f, face, 0.54f);
                    // 열린 문짝은 돌기둥에 붙여 통과 폭이 드러나게 한다.
                    Place(root, "piece_door_leaf", pier - across * (side * 0.35f) - normal * 0.41f, face + side * 90f, 2.27f);
                }
                return true;

                SimTile Step(SimTile from, int step) => new SimTile(from.X + dx * step, from.Y + dy * step);
            }
        }

        void BuildOldGrowthLandscape(MapDef map, MapScenery.Layout layout)
        {
            var grove = map.OldGrowth;
            var root = Group(_static, "Woodland floor");
            var trails = new HashSet<SimTile>(grove.Trails.Select(SimTile.From));
            var trees = new HashSet<SimTile>(layout.Props.Where(p => p.Kind == MapScenery.TreeKind).Select(p => p.Tile));
            foreach (var area in grove.Areas) trees.UnionWith(area.Trees.Select(SimTile.From));
            var herbs = new HashSet<SimTile>(grove.Herbs.Select(SimTile.From));
            var rock = new HashSet<SimTile>(layout.Props.Where(p => p.Kind == MapScenery.RockKind).Select(p => p.Tile));
            rock.UnionWith(grove.Ridge.Select(SimTile.From));
            var work = grove.Areas.Select(a => SimTile.From(a.Access)).ToArray();
            bool Free(SimTile t) => map.Grid.InBounds(t) && map.Grid.IsWalkable(t) && !layout.Inside.Contains(t)
                && !layout.Path.Contains(t) && !trails.Contains(t) && !layout.Walls.Contains(t)
                && !trees.Contains(t) && !herbs.Contains(t) && !rock.Contains(t);

            foreach (var access in work)
            {
                // 표시와 수레는 작업 정점이나 통행 칸을 점유하지 않는다.
                var verge = new List<SimTile>();
                for (int y = -ClearingRadius; y <= ClearingRadius; y++)
                    for (int x = -ClearingRadius; x <= ClearingRadius; x++)
                    {
                        var t = new SimTile(access.X + x, access.Y + y);
                        if (!NearTile(t, work, 1) && Free(t)) verge.Add(t);
                    }
                var props = verge.OrderBy(t => !Nearby(t, layout.Path)).ThenBy(t => ManhattanDistance(t, access))
                    .ThenBy(t => Hash(t.X, t.Y, 73)).Take(2).ToArray();
                if (props.Length > 0)
                {
                    Place(root, "plot_sign", WorldAt(props[0]), 25f, 0.85f);
                    rock.Add(props[0]);
                }
                if (props.Length > 1)
                {
                    Place(root, "cart", WorldAt(props[1]), 35f, 0.92f);
                    rock.Add(props[1]);
                }
            }

            for (int y = 0; y < map.Grid.Height; y++)
                for (int x = 0; x < map.Grid.Width; x++)
                {
                    var t = new SimTile(x, y);
                    if (!Free(t) || NearTile(t, work, 1)) continue;
                    float cover = Mathf.PerlinNoise(x * 0.23f + 49f, y * 0.23f + 83f);
                    float density = Nearby(t, trails) ? 0.28f : 0.15f;
                    if (cover < 0.47f || Hash(x, y, 74) > density) continue;
                    Place(root, "grass_tuft", ScatterAt(t, 74), Hash(x, y, 75) * 360f,
                        Mathf.Lerp(0.19f, 0.49f, Hash(x, y, 76)), false);
                }
        }

        void BuildOldGrowthScenery(MapDef map)
        {
            _oldGrowthHerbs.Clear();
            _oldGrowthTimber.Clear();
            if (map.OldGrowth == null) return;
            _oldGrowthTimberRoot = Group(_dynamic, "Loose timber");
            foreach (var t in map.OldGrowth.Areas.SelectMany(a => a.Trees).Select(SimTile.From))
                _oldGrowthTimber[t] = (0, null);
            var root = Group(_dynamic, "Herb colonies");
            foreach (var t in map.OldGrowth.Herbs.Select(SimTile.From))
            {
                var colony = Group(root, $"Herbs {t.X},{t.Y}");
                var at = WorldAt(t);
                var color = new MaterialPropertyBlock();
                color.SetTexture(Shader.PropertyToID("_BaseMap"), Texture2D.whiteTexture);
                color.SetColor(BaseColorId, new Color(0.57f, 0.35f, 0.57f));
                for (int i = 0; i < 3; i++)
                {
                    float angle = (i * 120f + Hash(t.X, t.Y, 77) * 360f) * Mathf.Deg2Rad;
                    var offset = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * 0.36f;
                    var tuft = Place(colony, "grass_tuft", at + offset, i * 110f, 0.37f + i * 0.06f, false);
                    if (tuft != null && i != 0)
                        foreach (var renderer in tuft.GetComponentsInChildren<Renderer>()) renderer.SetPropertyBlock(color);
                }
                _oldGrowthHerbs[t] = colony.gameObject;
            }
        }

        public void UpdateOldGrowth(World world)
        {
            UpdateFruit(world);
            foreach (var entry in _oldGrowthHerbs)
            {
                bool available = OutdoorGathering.HerbAvailable(world, entry.Key);
                if (entry.Value.activeSelf != available) entry.Value.SetActive(available);
            }
            if (_oldGrowthTimber.Count == 0 || world.Outdoor == null) return;
            foreach (var point in world.Map.Def.OldGrowth.Areas.SelectMany(a => a.Trees))
            {
                var t = SimTile.From(point);
                int amount = world.Outdoor.LooseTimberAt(t);
                var shown = _oldGrowthTimber[t];
                if (shown.amount == amount) continue;
                if (shown.pile != null) Main3DPlan.Kill(shown.pile);
                var pile = amount > 0
                    ? Place(_oldGrowthTimberRoot, "woodpile", WorldAt(t), Hash(t.X, t.Y, 78) * 360f, Mathf.Min(0.26f + amount * 0.055f, 0.61f))
                    : null;
                _oldGrowthTimber[t] = (amount, pile);
            }
        }

        static Vector3 ScatterAt(SimTile t, int seed) => WorldAt(t) +
            new Vector3(Hash(t.X, t.Y, seed + 1) - 0.5f, 0, Hash(t.X, t.Y, seed + 2) - 0.5f) * 0.6f;

        static Vector3 WorldAt(SimTile t) => new Vector3(t.X, 0, -t.Y);
    }
}
