using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Run;

namespace Talehold.Sim.Fortress
{
    /// <summary>캐릭터의 이동 상태. 지금 칸(Character.Position)에서 Path[Next]로 Progress(0~1)만큼 가 있다.</summary>
    public sealed class MoveState
    {
        public List<Tile> Path { get; private set; }
        public int Next { get; private set; }
        public float Progress { get; private set; }
        internal int Waiting { get; set; }
        internal bool ClearingPassage { get; set; }
        internal Tile? BlockedGoal { get; set; }
        internal long RetryTick { get; set; }
        internal bool RetryLater(Tile goal, long now) => BlockedGoal == goal && now < RetryTick;
        /// <summary>비킨 칸과 그 칸에서 더 기다릴 틱.</summary>
        internal Tile? PauseAt { get; set; }
        internal int PauseTicks { get; set; }

        public bool Moving => Path != null && Next < Path.Count;
        public Tile? NextTile => Moving ? Path[Next] : (Tile?)null;
        public Tile? Destination => Moving ? Path[Path.Count - 1] : (Tile?)null;

        internal void Set(List<Tile> path)
        {
            Path = path;
            Next = 0;
            Waiting = 0;
        }

        internal void Advance(float progress) => Progress = progress;

        internal void StepDone()
        {
            Next++;
            Progress = 0f;
            Waiting = 0;
        }

        internal void Clear()
        {
            ClearingPassage = false;
            PauseAt = null;
            Path = null;
            Next = 0;
            Progress = 0f;
            Waiting = 0;
        }
    }

    /// <summary>캐릭터가 목적지에 닿았다.</summary>
    public sealed class CharacterArrived : SimEvent
    {
        public CharacterId Character { get; }
        public Tile At { get; }

        public CharacterArrived(CharacterId character, Tile at)
        {
            Character = character;
            At = at;
        }
    }

    /// <summary>개발용: 주민을 목적지로 걷게 한다 (08 8.10). AI(W3) 전 화이트박스용.</summary>
    public sealed class DebugMoveCommand : Command
    {
        /// <summary>디버그 Command는 명령 사실을 남기지 않는다. 대신 런에 디버그 사용 표시 (08 8.10).</summary>
        public override int LogImportance => 0;

        public CharacterId Character { get; }
        public Tile Destination { get; }

        public DebugMoveCommand(CharacterId character, Tile destination)
        {
            Character = character;
            Destination = destination;
        }
    }

    /// <summary>
    /// 틱 6단계: 생활 이동 (08 8.4). 한 틱에 생활 이동 속도(타일/게임분)만큼 경로를 따라간다.
    /// 전투 단계에서는 전투 시뮬레이션이 이동을 맡으므로 쉰다.
    /// </summary>
    public sealed class MovementSystem : ITickSystem
    {
        readonly MovementBalance _b;

        readonly float _carrySpeed;

        public MovementSystem(GameData data) { _b = data.Balance.Movement; _carrySpeed = data.Balance.Haul.CarrySpeed; }

        /// <summary>생활 걸음. 짐을 들면 × carrySpeed (20.4 2단계).</summary>
        public float SpeedOf(Character c) => (_b.LifeSpeedBase + c.Stats[StatId.Agi] * _b.LifeSpeedPerAgi) * (c.Carrying != null ? _carrySpeed : 1f);

        public void RegisterCommands(World world)
        {
            world.Commands.Register<DebugMoveCommand>((w, cmd) =>
            {
                if (w.Run.Phase != RunPhase.Life && w.Run.Phase != RunPhase.Muster) return CommandResult.Reject("err.wrong_phase");
                var c = w.Characters.Get(cmd.Character);
                if (c == null || c.Status != CharacterStatus.Active) return CommandResult.Reject("err.no_character");
                if (!StartMove(w, c, cmd.Destination)) return CommandResult.Reject("err.unreachable");
                w.Run.MarkDebugUsed();
                return CommandResult.Ok();
            });
        }

        /// <summary>
        /// 목적지로 가는 경로를 잡는다. 가던 칸이 있으면 그 칸까지 마저 가고 거기서 잇는다.
        /// 닿을 수 없으면 false이고 지금 이동은 그대로 둔다.
        /// </summary>
        public static bool StartMove(World world, Character c, Tile goal)
        {
            if (world.Map == null) return false;
            var move = c.Move;
            if (move.Moving && move.Destination == goal) return true;
            if (move.RetryLater(goal, world.Clock.Tick)) return false;
            bool midStep = move.Progress > 0 && move.NextTile.HasValue;
            var from = midStep ? move.NextTile.Value : c.Position;
            var path = world.Map.Pathfinder.FindPath(from, goal);
            if (path == null) return false;
            move.ClearingPassage = false;
            move.PauseAt = null;

            if (midStep)
            {
                // 진행 중인 한 칸은 유지한다: [가던 칸] + 새 경로.
                float progress = move.Progress;
                path.Insert(0, from);
                move.Set(path);
                move.Advance(progress);
            }
            else if (path.Count == 0)
            {
                move.Clear();
                world.Raise(new CharacterArrived(c.Id, c.Position));
            }
            else
            {
                move.Set(path);
            }
            return true;
        }

        public void Tick(World world)
        {
            if (world.Run.Phase == RunPhase.Battle || world.Map == null) return;
            var occupied = new Dictionary<Tile, int>();
            void Add(Tile t) => occupied[t] = occupied.TryGetValue(t, out int count) ? count + 1 : 1;
            void Remove(Tile t) { if (occupied[t] == 1) occupied.Remove(t); else occupied[t]--; }
            Tile? Reserved(Character c) => c.Move.Progress > 0f ? c.Move.NextTile : null;
            var standing = new Dictionary<Tile, Character>(); // 칸에 선 사람 (마주쳐 비키기, 15)
            foreach (var c in world.Characters.Present())
            {
                if (c.Status != CharacterStatus.Active) continue;
                Add(c.Position);
                if (Reserved(c) is Tile tile) Add(tile);
                if (!standing.ContainsKey(c.Position)) standing[c.Position] = c;
            }
            foreach (var c in world.Characters.Present())
            {
                if (c.Status != CharacterStatus.Active || !c.Move.Moving) continue;
                Remove(c.Position);
                if (Reserved(c) is Tile reserved) Remove(reserved);
                var before = c.Position;
                Advance(world, c, occupied.ContainsKey, standing);
                if (before != c.Position && standing.TryGetValue(before, out var s) && s == c) standing.Remove(before);
                if (!standing.ContainsKey(c.Position)) standing[c.Position] = c;
                Add(c.Position);
                if (Reserved(c) is Tile next) Add(next);
            }
        }

        void Advance(World world, Character c, System.Predicate<Tile> occupied, Dictionary<Tile, Character> standing = null)
        {
            var move = c.Move;
            float budget = SpeedOf(c);
            if (c.Carrying == null && (world.Timber?.IsReturning(c.Id) == true || world.Outdoor?.IsReturning(c.Id) == true)) budget *= _carrySpeed;
            // 비킨 칸에서 상대가 지나가길 기다린다 (15 마주쳐 비키기)
            if (move.PauseAt.HasValue && c.Position == move.PauseAt.Value && move.Progress <= 0f)
            {
                if (move.PauseTicks-- > 0) return;
                move.PauseAt = null;
            }
            while (budget > 0f && move.Moving)
            {
                var next = move.Path[move.Next];
                var from = c.Position;
                bool diagonal = next.X != from.X && next.Y != from.Y;
                bool Free(Tile t) => world.Map.Grid.IsWalkable(t) && !occupied(t);
                if (move.Progress == 0f && move.PauseAt == null && !move.ClearingPassage &&
                    ExitTraffic(world.Map.Grid, c, standing) is Character leaving)
                {
                    var bay = Escape(world, c, leaving, occupied);
                    if (bay != null)
                    {
                        Yield(world, c, bay);
                        return;
                    }
                }
                if (!world.Map.Grid.CanMove(from, next) || !Free(next) || (move.Progress == 0f && diagonal && (!Free(new Tile(next.X, from.Y)) || !Free(new Tile(from.X, next.Y)))))
                {
                    var detour = world.Map.Pathfinder.FindPath(from, move.Destination.Value, occupied, _b.DetourSearchLimit);
                    if (detour != null && detour.Count > 0)
                    {
                        move.Clear();
                        move.Set(detour);
                        continue;
                    }
                    if (standing != null && standing.TryGetValue(next, out var other) && other != c &&
                        move.PauseAt == null && !move.ClearingPassage && other.Move.Progress == 0f)
                    {
                        bool headOn = other.Move.NextTile == from && other.Move.PauseAt == null;
                        if (headOn)
                        {
                            // The resident with the shorter escape route yields. Waiting time breaks ties.
                            var myBay = Escape(world, c, other, occupied);
                            var theirBay = Escape(world, other, c, occupied);
                            if (myBay != null && (theirBay == null || myBay.Count < theirBay.Count ||
                                (myBay.Count == theirBay.Count && (move.Waiting < other.Move.Waiting ||
                                (move.Waiting == other.Move.Waiting && c.Id.Value > other.Id.Value)))))
                            {
                                Yield(world, c, myBay);
                                return;
                            }
                            if (theirBay != null)
                            {
                                Yield(world, other, theirBay);
                                return;
                            }
                        }
                        else if (!other.Move.Moving && other.Activity == Activity.Idle &&
                            (other.Action == null || other.Action.Completed || other.Action.Performing &&
                             (other.Action.Def.Exec.Kind == ExecKinds.Wander || other.Action.Def.Exec.Kind == ExecKinds.Stay)) &&
                            other.Carrying == null &&
                            other.BusyUntilTick <= world.Clock.Tick && other.Injury != InjuryLevel.Dying &&
                            world.Outdoor?.WorkOf(other.Id) == null && world.TerrainWork?.Worker != other.Id &&
                            world.Timber?.Worker != other.Id && world.Map.Seats.Of(other.Id) == null)
                        {
                            var bay = Escape(world, other, c, occupied);
                            if (bay != null)
                            {
                                if (other.Action != null) other.Action.Completed = true;
                                other.Move.Set(bay);
                                other.Move.ClearingPassage = true;
                                return;
                            }
                        }
                    }
                    if (++move.Waiting >= _b.BlockedGiveUpTicks)
                    {
                        // Delivery owns the load until arrival. Keep its destination during congestion.
                        if (c.Carrying != null || world.Outdoor?.IsReturning(c.Id) == true || world.Outdoor?.IsRecalled(c.Id) == true || world.Timber?.IsReturning(c.Id) == true ||
                            (world.TerrainWork?.Worker == c.Id && world.TerrainWork.Load > 0))
                        {
                            move.Waiting = _b.BlockedGiveUpTicks;
                            return;
                        }
                        move.BlockedGoal = move.Destination;
                        move.RetryTick = world.Clock.Tick + _b.BlockedGiveUpTicks;
                        move.Clear();
                        if (c.Action != null && !c.Action.Performing) c.Action.Completed = true;
                        world.Map.Seats.Release(c.Id);
                        c.Activity = Activity.Idle;
                    }
                    return;
                }
                move.Waiting = 0;
                float length = diagonal ? _b.DiagonalStepLength : 1f;
                float remaining = (1f - move.Progress) * length;
                if (budget >= remaining)
                {
                    budget -= remaining;
                    c.Position = next;
                    move.StepDone();
                    world.Outdoor?.StepTaken(c.Id);
                    world.TerrainWork?.StepTaken(c.Id, from, next);
                    if (move.PauseAt.HasValue && c.Position == move.PauseAt.Value) break; // 비킨 칸에 닿았다: 여기서 기다린다
                }
                else
                {
                    move.Advance(move.Progress + budget / length);
                    budget = 0f;
                }
            }

            if (!move.Moving)
            {
                move.Clear();
                world.Raise(new CharacterArrived(c.Id, c.Position));
            }
        }

        static int Exits(WalkableGrid grid, Tile tile)
        {
            int count = 0;
            for (int dir = 0; dir < WalkableGrid.StraightDirections; dir++)
                if (grid.CanStep(tile, dir)) count++;
            return count;
        }

        static Character ExitTraffic(WalkableGrid grid, Character entrant, Dictionary<Tile, Character> standing)
        {
            var move = entrant.Move;
            if (standing == null || Exits(grid, entrant.Position) < 3 || Exits(grid, move.NextTile.Value) > 2) return null;
            var previous = entrant.Position;
            for (int i = move.Next; i < move.Path.Count; i++)
            {
                var tile = move.Path[i];
                if (Exits(grid, tile) > 2) break;
                if (standing.TryGetValue(tile, out var resident) && resident.Move.NextTile == previous)
                    return resident;
                previous = tile;
            }
            return null;
        }

        // Search along the hall as well as to either side. A bay must be off the passing resident's route.
        List<Tile> Escape(World world, Character resident, Character passing, System.Predicate<Tile> occupied)
        {
            var grid = world.Map.Grid;
            var start = resident.Position;
            if (resident.Move.Destination.HasValue && resident.Move.Destination == passing.Move.Destination &&
                resident.Move.NextTile != passing.Position) return null;
            var lane = new HashSet<Tile> { passing.Position };
            for (int i = passing.Move.Next; i < passing.Move.Path.Count; i++) lane.Add(passing.Move.Path[i]);
            var todo = new Queue<Tile>();
            var parent = new Dictionary<Tile, Tile> { [start] = start };
            todo.Enqueue(start);
            while (todo.Count > 0 && (_b.DetourSearchLimit == 0 || parent.Count <= _b.DetourSearchLimit))
            {
                var at = todo.Dequeue();
                for (int dir = 0; dir < WalkableGrid.StraightDirections; dir++)
                {
                    var d = WalkableGrid.Directions[dir];
                    var next = new Tile(at.X + d.X, at.Y + d.Y);
                    if (!grid.CanStep(at, dir) || parent.ContainsKey(next) || occupied(next) || next == passing.Position) continue;
                    // Do not retreat into an approaching third resident's next step.
                    bool claimed = false;
                    foreach (var other in world.Characters.Present())
                        if (other != resident && other != passing && other.Status == CharacterStatus.Active && other.Move.NextTile == next)
                        { claimed = true; break; }
                    if (claimed) continue;
                    parent.Add(next, at);
                    if (!lane.Contains(next))
                    {
                        if (resident.Move.Destination is Tile goal &&
                            world.Map.Pathfinder.FindPath(next, goal, t => t == passing.Move.Destination, _b.DetourSearchLimit) == null)
                            continue;
                        var path = new List<Tile>();
                        for (var t = next; t != start; t = parent[t]) path.Add(t);
                        path.Reverse();
                        return path;
                    }
                    todo.Enqueue(next);
                }
            }
            return null;
        }

        void Yield(World world, Character resident, List<Tile> path)
        {
            var move = resident.Move;
            var bay = path[path.Count - 1];
            var rest = world.Map.Pathfinder.FindPath(bay, move.Destination.Value);
            if (rest == null) return;
            path.AddRange(rest);
            move.Clear();
            move.Set(path);
            move.PauseAt = bay;
            move.PauseTicks = _b.YieldWaitTicks;
        }

        /// <summary>보간 없이 Sim이 아는 연속 좌표(타일 단위). View는 틱 사이를 이것으로 보간한다.</summary>
        public static (float x, float y) ContinuousPosition(Character c)
        {
            var p = c.Position;
            var next = c.Move.NextTile;
            if (!next.HasValue) return (p.X, p.Y);
            float t = c.Move.Progress;
            return (p.X + (next.Value.X - p.X) * t, p.Y + (next.Value.Y - p.Y) * t);
        }
    }
}
