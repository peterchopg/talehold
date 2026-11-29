using System;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Combat
{
    /// <summary>
    /// 영구 부상 (03 3.9, 2026-11-30): 중상이 24시간 넘게 치료되지 않았거나 빈사에서 살아났을 때 확률로(Combat 스트림)
    /// permanentInjury가 있는 특성 하나(아직 없는 것)가 붙고 그 특성이 정한 능력치가 1~3 떨어진다. 원인 = 그 부상 사실.
    /// </summary>
    public static class PermanentInjury
    {
        public const string Kind = "PermanentInjury";

        /// <summary>확률 판정 뒤 영구 부상을 남긴다. 남겼으면 그 사실.</summary>
        public static LogEntry Roll(World world, GameData data, Character c, float chance, EntryId cause)
        {
            var rng = world.Rng[RngStream.Combat];
            if (chance <= 0f || !rng.Chance(chance)) return null;
            var options = data.Traits.Where(t => t.PermanentInjury != null && !c.HasTrait(t.Id)).OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
            if (options.Count == 0) return null;
            var trait = options[rng.NextInt(options.Count)];
            var b = data.Balance.Treatment;
            int drop = rng.Range(b.PermanentStatDropMin, b.PermanentStatDropMax + 1);
            var stat = StatBlock.Parse(trait.PermanentInjury.Stat);
            c.Stats[stat] = Math.Max(data.Balance.Generation.StatMin, c.Stats[stat] - drop);
            c.Traits.Add(trait.Id);
            var causes = cause.IsValid ? new[] { new CauseCandidate(cause, CauseKind.Trigger, 1f) } : null;
            return world.Log.Record(world.Clock.Tick, LogType.StateChange, Kind, b.PermanentImportance, new[] { c.Id }, causes,
                textKey: "log.injury." + Kind, textArgs: new[] { c.Name, trait.Name });
        }
    }
}
