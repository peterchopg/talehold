using System;
using System.Linq;
using Talehold.Sim.Fortress;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Run;

namespace Talehold.Sim.Economy
{
    public sealed class SetGatherAreaCommand : Command
    {
        public string AreaId { get; }
        public SetGatherAreaCommand(string areaId) => AreaId = areaId;
    }

    public sealed partial class OutdoorGathering
    {
        void RegisterAreaPreference(World world)
        {
            world.Commands.Register<SetGatherAreaCommand>((w, cmd) =>
            {
                if (w.Run.Phase != RunPhase.Life) return CommandResult.Reject("err.wrong_phase");
                if (!Areas.Any(area => area.Id == cmd.AreaId) || RemainingInArea(w, cmd.AreaId) <= 0)
                    return CommandResult.Reject("err.outdoor_empty");
                PreferredArea = cmd.AreaId;
                return CommandResult.Ok();
            });
        }

        public int? MinutesToContractDropoff(World world)
        {
            if (!ContractTrip || !Returning || !Worker.HasValue) return null;
            var c = world.Characters.Get(Worker.Value);
            if (c == null || !c.Move.Moving || c.Move.Destination != ContractDropoff(world)) return null;
            var previous = c.Position;
            var movement = _data.Balance.Movement;
            float distance = 0f;
            for (int i = c.Move.Next; i < c.Move.Path.Count; i++)
            {
                var next = c.Move.Path[i];
                float length = next.X != previous.X && next.Y != previous.Y ? movement.DiagonalStepLength : 1f;
                distance += length * (i == c.Move.Next ? 1f - c.Move.Progress : 1f);
                previous = next;
            }
            float speed = new MovementSystem(_data).SpeedOf(c) * _data.Balance.Haul.CarrySpeed;
            return speed > 0 ? (int?)Math.Ceiling(distance / speed) : null;
        }

        public string ContractAreaFor(World w, Tile tile) =>
            w.Map.ResourceAt(tile) == MapScenery.TreeKind
                ? Areas.FirstOrDefault(a => a.Trees.Any(p => Tile.From(p) == tile))?.Id : null;
    }
}
