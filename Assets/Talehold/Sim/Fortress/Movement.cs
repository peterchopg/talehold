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
            foreach (var c in world.Characters.Present())
            {
                if (c.Status != CharacterStatus.Active) continue;
                Add(c.Position);
                if (Reserved(c) is Tile tile) Add(tile);
            }
            foreach (var c in world.Characters.Present())
            {
                if (c.Status != CharacterStatus.Active || !c.Move.Moving) continue;
                Remove(c.Position);
                if (Reserved(c) is Tile reserved) Remove(reserved);
                Advance(world, c, occupied.ContainsKey);
                Add(c.Position);
                if (Reserved(c) is Tile next) Add(next);
            }
        }

        void Advance(World world, Character c, System.Predicate<Tile> occupied)
        {
            var move = c.Move;
            float budget = SpeedOf(c);
            while (budget > 0f && move.Moving)
            {
                var next = move.Path[move.Next];
                var from = c.Position;
                bool diagonal = next.X != from.X && next.Y != from.Y;
                bool Free(Tile t) => world.Map.Grid.IsWalkable(t) && !occupied(t);
                if (!Free(next) || (diagonal && (!Free(new Tile(next.X, from.Y)) || !Free(new Tile(from.X, next.Y)))))
                {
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
