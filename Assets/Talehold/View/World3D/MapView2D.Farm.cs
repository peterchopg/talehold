using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.View.World3D
{
    public sealed partial class MapView2D
    {
        const string Farm = "farm";
        const float ReactionSeconds = 0.36f;

        sealed class FarmBed
        {
            public Tile Direction;
            public Vector3 Ground, CropBase;
            public SpriteRenderer Soil, Crop, Reaction;
            public string SoilSprite, CropSprite;
            public float EffectTime, SwayTime, SwayDirection;
        }

        internal readonly struct FarmPose
        {
            public readonly Vector3 Facing;
            public readonly string Motion;
            public readonly float Progress;

            public FarmPose(Vector3 facing, string motion, float progress)
            {
                Facing = facing;
                Motion = motion;
                Progress = progress;
            }
        }

        static readonly Tile[] FarmDirections =
            { new Tile(0, 1), new Tile(1, 0), new Tile(-1, 0), new Tile(0, -1) };
        readonly Dictionary<Tile, FarmBed> _farmBeds = new Dictionary<Tile, FarmBed>();
        readonly Dictionary<Tile, FarmBed> _farmPlants = new Dictionary<Tile, FarmBed>();
        readonly Dictionary<CharacterId, FarmPose> _farmWorkers = new Dictionary<CharacterId, FarmPose>();

        // Crop furnishings already define the stand tile and the direction of the worker.
        void BuildFarm(MapDef map, IReadOnlyList<FurnitureDef> furniture)
        {
            _farmBeds.Clear();
            _farmPlants.Clear();
            _farmWorkers.Clear();
            if (!map.Workplaces.ContainsKey(Farm)) return;
            foreach (var seat in new SeatMap(map, furniture).All)
            {
                if (seat.Furniture != "crop" || !seat.Serves(Farm, nameof(Activity.Working))) continue;
                var work = seat.Tile;
                var dir = seat.Facing;
                var tile = new Tile(work.X + dir.X, work.Y + dir.Y);
                if (_farmBeds.ContainsKey(work) || _farmPlants.ContainsKey(tile)) continue;
                var floor = World2dPlan.ToWorld(work.X + 0.82f * dir.X, work.Y + 0.82f * dir.Y);
                float depth = floor.y * _p.ZPerY;
                var cropBase = new Vector3(floor.x, floor.y - 18f / World2dPlan.PixelsPerUnit, depth);
                var bed = new FarmBed
                {
                    Direction = dir,
                    Ground = new Vector3(floor.x - 0.20f * (dir.X + dir.Y), floor.y, depth - 0.003f),
                    CropBase = cropBase,
                    Soil = FarmSprite("Soil", new Vector3(floor.x, floor.y - 12f / World2dPlan.PixelsPerUnit, _p.FloorZ - 0.01f)),
                    Crop = FarmSprite("Wheat", cropBase),
                    Reaction = FarmSprite("Reaction", floor),
                };
                _farmBeds.Add(work, bed);
                _farmPlants.Add(tile, bed);
                bed.Soil.sprite = Load("Props", "farm_fallow");
            }
        }

        SpriteRenderer FarmSprite(string name, Vector3 at) =>
            Place("Farm " + name, null, at, Color.white).GetComponent<SpriteRenderer>();

        internal void RefreshFarm(World world, float elapsed)
        {
            _farmWorkers.Clear();
            foreach (var entry in _farmPlants)
            {
                var bed = entry.Value;
                var plot = world.Farm?.PlotAt(world, entry.Key);
                UpdateFarmSprites(world, bed, plot);
                bed.EffectTime = Mathf.Max(0f, bed.EffectTime - elapsed);
                if (bed.SwayTime > 0f)
                {
                    bed.SwayTime = Mathf.Max(0f, bed.SwayTime - elapsed);
                    float remaining = bed.SwayTime / ReactionSeconds;
                    float pixels = Mathf.Round(3f * remaining * Mathf.Sin(remaining * 8f)) * bed.SwayDirection;
                    bed.Crop.transform.position = bed.CropBase + new Vector3(pixels / World2dPlan.PixelsPerUnit, 0f, 0f);
                }
                if (bed.Reaction.sprite != null)
                {
                    if (bed.EffectTime <= 0f) bed.Reaction.sprite = null;
                    else
                    {
                        float k = 1f - bed.EffectTime / ReactionSeconds;
                        bed.Reaction.transform.position = bed.Ground + new Vector3(0.13f * k, 0.08f + 0.34f * k * (1f - k), 0f);
                        bed.Reaction.color = new Color(1f, 1f, 1f, 1f - k);
                    }
                }
            }
            if (world.Farm == null || world.Run.Phase != RunPhase.Life) return;
            foreach (var c in world.Characters.All)
            {
                var action = c.Action;
                if (c.Status != CharacterStatus.Active || c.Move.Moving || action == null || !action.Performing ||
                    action.Completed || !(action.FarmTask is FarmTask task) || !_farmBeds.TryGetValue(task.Stand, out var bed))
                    continue;
                float duration = world.Farm.WorkMinutes(world, c, action.Def.Exec.DurationMinutes);
                var facing = World2dPlan.Direction3d(bed.Direction.X, bed.Direction.Y);
                _farmWorkers[c.Id] = new FarmPose(facing, action.Def.Motion,
                    Mathf.Clamp01((world.Clock.Tick - action.PerformStartTick) / duration));
            }
        }

        void UpdateFarmSprites(World world, FarmBed bed, FarmPlot plot)
        {
            string soil = plot == null || plot.Soil == FarmSoil.Fallow ? "farm_fallow" :
                plot.Moisture > 0 && plot.Soil == FarmSoil.Planted ? "farm_wet" : "farm_tilled";
            string crop = null;
            if (plot != null && plot.Soil == FarmSoil.Planted)
            {
                float growth = world.Farm.GrowthFraction(world, plot);
                string shape = plot.Crop == "turnip" ? "farm_turnip_" : "farm_";
                if (growth > 0f) crop = shape + (growth >= 1f ? "ripe" : growth >= 0.50f ? "leaf" : "sprout");
                else if (plot.Moisture == 0) soil = "farm_seeded";
            }
            else if (plot != null && (plot.Soil == FarmSoil.Stubble || plot.Soil == FarmSoil.Withered))
                crop = "farm_stubble";

            if (soil != bed.SoilSprite)
            {
                bed.SoilSprite = soil;
                bed.Soil.sprite = Load("Props", soil);
            }
            if (crop != bed.CropSprite)
            {
                bed.CropSprite = crop;
                bed.Crop.sprite = crop == null ? null : Load("Props", crop);
            }
        }

        internal void BrushFarmCrop(Tile tile, float screenDelta)
        {
            foreach (var dir in FarmDirections)
                if (_farmPlants.TryGetValue(new Tile(tile.X + dir.X, tile.Y + dir.Y), out var bed) &&
                    bed.CropSprite != null && bed.CropSprite != "farm_stubble")
                {
                    bed.SwayTime = ReactionSeconds;
                    bed.SwayDirection = Mathf.Sign(screenDelta);
                }
        }

        internal FarmPose? PoseForFarmer(Character c) =>
            _farmWorkers.TryGetValue(c.Id, out var pose) ? pose : (FarmPose?)null;

        internal void FarmWorkEffect(FarmWorked work)
        {
            if (!_farmBeds.TryGetValue(work.Task.Stand, out var bed)) return;
            string effect = work.Task.Work switch
            {
                FarmWork.Till => "farm_dirt",
                FarmWork.Water => "farm_water",
                FarmWork.Harvest => "farm_grain",
                _ => null,
            };
            if (effect != null) FarmReaction(bed, effect);
        }

        void FarmReaction(FarmBed bed, string resource)
        {
            bed.Reaction.sprite = Load("Props", resource);
            bed.Reaction.transform.position = bed.Ground;
            bed.Reaction.color = Color.white;
            bed.EffectTime = ReactionSeconds;
        }
    }
}
