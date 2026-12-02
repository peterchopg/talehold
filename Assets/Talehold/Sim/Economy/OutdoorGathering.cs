using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Economy
{
    public sealed class OrderOutdoorGatherCommand : Command
    {
        public Tile Tile { get; }
        public OrderOutdoorGatherCommand(Tile tile) => Tile = tile;
    }

    public sealed class OutdoorGathering : ITickSystem
    {
        readonly GameData _data;
        EntryId _cause;
        public CharacterId? Worker { get; private set; }
        public Tile Resource { get; private set; }
        public Tile Stand { get; private set; }
        public string Kind { get; private set; }
        public int Progress { get; private set; }
        public int Load { get; private set; }
        public int Required => Kind == MapScenery.TreeKind ? _data.Economy.OutdoorGathering.ChopMinutes : _data.Economy.OutdoorGathering.MineMinutes;
        public bool Returning => Load > 0;
        internal EntryId Cause => _cause;

        public OutdoorGathering(World world, GameData data)
        {
            _data = data;
            world.Commands.Register<OrderOutdoorGatherCommand>(Order);
        }

        public bool IsReturning(CharacterId id) => Worker == id && Returning;
        public bool IsWorking(Character c) => Worker == c.Id && !Returning && c.Position == Stand && !c.Move.Moving;
        public static bool IsExterior(FortressMap map, Tile t) => map.Grid.InBounds(t) && !map.IsInside(t) &&
            !map.Def.GatePassage.Any(g => Tile.From(g) == t);

        bool Eligible(Character c) => c != null && c.Status == CharacterStatus.Active && c.Injury != InjuryLevel.Dying &&
            _data.Job(c.JobId ?? JobKinds.None)?.SearchesTimber == true;

        bool Available(World w, Character c) => Eligible(c) && w.Timber?.Worker != c.Id && c.Carrying == null &&
            c.BusyUntilTick <= w.Clock.Tick;

        public string Check(World w, Tile tile)
        {
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            if (!IsExterior(w.Map, tile) || w.Map.ResourceAt(tile) == null) return "err.no_scenery";
            if (Worker.HasValue) return "err.outdoor_busy";
            if (!Dropoff(w).HasValue) return "err.outdoor_path";
            return w.Characters.Present().Any(c => Available(w, c)) ? null : "err.timber_worker";
        }

        CommandResult Order(World w, OrderOutdoorGatherCommand command)
        {
            var tile = command.Tile;
            var error = Check(w, tile);
            if (error != null) return CommandResult.Reject(error);
            var map = w.Map;
            var stands = WalkableGrid.Directions.Take(WalkableGrid.StraightDirections)
                .Select(d => new Tile(tile.X + d.X, tile.Y + d.Y)).Where(t => IsExterior(map, t) && map.Grid.IsWalkable(t));
            var dropoff = Dropoff(w).Value;
            var reachable = stands.Where(t => map.Pathfinder.FindPath(t, dropoff) != null).ToArray();
            var assignment = (from c in w.Characters.Present()
                              where Available(w, c)
                              from stand in reachable
                              let path = map.Pathfinder.FindPath(c.Move.NextTile ?? c.Position, stand)
                              where path != null
                              orderby path.Count, c.Id.Value, stand.Y, stand.X
                              select (character: c, stand)).FirstOrDefault();
            var worker = assignment.character;
            if (worker == null || !MovementSystem.StartMove(w, worker, assignment.stand)) return CommandResult.Reject("err.outdoor_path");
            Worker = worker.Id;
            Resource = tile;
            Stand = assignment.stand;
            Kind = map.ResourceAt(tile);
            if (worker.Action != null) worker.Action.Completed = true;
            w.Map.Seats.Release(worker.Id);
            worker.Activity = Activity.Idle;
            _cause = w.CommandFact(command);
            Record(w, worker, "OutdoorGatherOrdered", CauseKind.Command);
            return CommandResult.Ok();
        }

        public void Tick(World w)
        {
            if (!Worker.HasValue) return;
            var c = w.Characters.Get(Worker.Value);
            if (w.Run.Phase != RunPhase.Life || !Eligible(c) || (!Returning && w.Map.ResourceAt(Resource) != Kind))
            {
                Finish(w, c, "OutdoorGatherInterrupted");
                return;
            }
            if (Returning)
            {
                var home = Dropoff(w);
                if (!home.HasValue) return;
                if (!c.Move.Moving && c.Position == home.Value)
                {
                    w.Economy.Stockpile.Material += Load;
                    Finish(w, c, "OutdoorGatherDelivered");
                }
                else if (!c.Move.Moving || c.Move.Destination != home.Value)
                    MovementSystem.StartMove(w, c, home.Value);
                return;
            }
            if (c.Move.Moving) return;
            if (c.Position != Stand)
            {
                if (!MovementSystem.StartMove(w, c, Stand)) Finish(w, c, "OutdoorGatherInterrupted");
                return;
            }
            if (++Progress < Required) return;
            Load = _data.Economy.ClearingMaterial(Kind);
            w.Map.ClearResource(Resource);
            w.Raise(new SceneryCleared(Resource));
            Record(w, c, "OutdoorGatherHarvested");
            if (!Returning) Finish(w, c, "OutdoorGatherDelivered");
        }

        static Tile? Dropoff(World w)
        {
            var store = HaulSystem.StoreOf(w);
            if (store.HasValue && w.Map.Facilities.IsOperating(store.Value.facility) &&
                !w.DamagedFacilities.Contains(store.Value.facility) && w.Map.IsInside(store.Value.tile) &&
                w.Map.Grid.IsWalkable(store.Value.tile)) return store.Value.tile;
            var entrance = w.Map.Def.Workplaces.TryGetValue("keep", out var keep) && keep.Count > 0 ? Tile.From(keep[0]) : w.Map.Spawn;
            var fallback = w.Map.NearestWalkable(entrance);
            return fallback.HasValue && w.Map.IsInside(fallback.Value) ? fallback : null;
        }

        void Finish(World w, Character c, string kind)
        {
            if (c != null && w.Run.Phase == RunPhase.Life) c.Move.Clear();
            Record(w, c, kind);
            Worker = null;
            Progress = 0;
            Load = 0;
            Kind = null;
        }

        void Record(World w, Character c, string kind, CauseKind causeKind = CauseKind.Trigger)
        {
            _cause = w.Log.Record(w.Clock.Tick, LogType.Economy, kind, 2, c == null ? null : new[] { c.Id },
                new[] { new CauseCandidate(_cause, causeKind, 1f) }, textKey: "log.economy." + kind,
                textArgs: new[] { c?.Name ?? "", _data.Strings.Get("scenery." + Kind), Load.ToString() }).Id;
        }
    }
}
