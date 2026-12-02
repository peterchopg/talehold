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
        /// <summary>이번 이동에서 비킨 횟수 (15 마주쳐 비키기). 새 이동(StartMove)에서 0.</summary>
        internal int Yields { get; set; }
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
            var from = move.NextTile ?? c.Position;
            var path = world.Map.Pathfinder.FindPath(from, goal);
            if (path == null) return false;
            move.Yields = 0;
            move.PauseAt = null;

            if (move.NextTile.HasValue)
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
                if (!world.Map.Grid.CanMove(from, next) || !Free(next) || (diagonal && (!Free(new Tile(next.X, from.Y)) || !Free(new Tile(from.X, next.Y)))))
                {
                    // 마주쳐 비키기 (15): 다음 칸의 사람이 내 칸으로 오고 있으면 옆으로 빠질 칸이 많은 쪽이 비킨다
                    if (standing != null && standing.TryGetValue(next, out var other) && other != c && other.Move.Moving && other.Move.NextTile == from)
                    {
                        int mine = SideRoom(world, from, occupied), theirs = SideRoom(world, next, occupied);
                        var yielder = mine > theirs ? c : theirs > mine ? other : (world.Rng[RngStream.AI].NextInt(2) == 0 ? c : other);
                        var stay = yielder == c ? other : c;
                        if (StepAside(world, yielder, stay, occupied, _b.YieldWaitTicks))
                        {
                            if (yielder == c) continue; // 비킨 칸으로 걷는다
                            return; // 상대가 비켰다: 이번 틱은 기다린다
                        }
                    }
                    var detour = world.Map.Pathfinder.FindPath(from, move.Destination.Value, occupied, _b.DetourSearchLimit);
                    if (detour != null && detour.Count > 0)
                    {
                        move.Clear();
                        move.Set(detour);
                        continue;
                    }
                    if (++move.Waiting >= _b.BlockedGiveUpTicks)
                    {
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

        /// <summary>칸 t에서 걸어 들어갈 수 있는 빈 직선 이웃 수(좁은 곳일수록 적다).</summary>
        static int SideRoom(World world, Tile t, System.Predicate<Tile> occupied)
        {
            int n = 0;
            for (int dir = 0; dir < WalkableGrid.StraightDirections; dir++)
            {
                var d = WalkableGrid.Directions[dir];
                var nb = new Tile(t.X + d.X, t.Y + d.Y);
                if (world.Map.Grid.CanStep(t, dir) && !occupied(nb)) n++;
            }
            return n;
        }

        /// <summary>
        /// 비키기: 진행 방향의 왼쪽·오른쪽, 없으면 뒤의 빈 칸으로 한 칸 옮긴 뒤 거기서 목적지까지 길을 다시 잡는다.
        /// 상대가 선 칸·상대가 곧 지날 칸은 피한다. 비킬 칸이 없으면 false.
        /// </summary>
        static bool StepAside(World world, Character y, Character stay, System.Predicate<Tile> occupied, int waitTicks)
        {
            var move = y.Move;
            if (!move.Moving || !move.Destination.HasValue || move.Yields >= MaxYields) return false;
            var at = y.Position;
            var head = move.NextTile.Value;
            int hx = System.Math.Sign(head.X - at.X), hy = System.Math.Sign(head.Y - at.Y);
            var avoid = new HashSet<Tile> { stay.Position };
            if (stay.Move.Path != null)
                for (int i = stay.Move.Next; i < stay.Move.Path.Count && i < stay.Move.Next + 3; i++) avoid.Add(stay.Move.Path[i]);
            // 왼쪽·오른쪽(진행 방향에 수직), 그다음 뒤
            var options = new[] { new Tile(at.X - hy, at.Y + hx), new Tile(at.X + hy, at.Y - hx), new Tile(at.X - hx, at.Y - hy) };
            foreach (var side in options)
            {
                if (side == at || avoid.Contains(side) || occupied(side) || !world.Map.Grid.CanMove(at, side)) continue;
                var rest = world.Map.Pathfinder.FindPath(side, move.Destination.Value);
                if (rest == null) continue;
                var path = new List<Tile>(rest.Count + 1) { side };
                path.AddRange(rest);
                int yields = move.Yields;
                move.Clear();
                move.Set(path);
                move.Yields = yields + 1;
                move.PauseAt = side;
                move.PauseTicks = waitTicks;
                return true;
            }
            return false;
        }

        /// <summary>한 이동에서 비키는 최대 횟수(막다른 통로에서 끝없이 물러서지 않게).</summary>
        const int MaxYields = 2;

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
