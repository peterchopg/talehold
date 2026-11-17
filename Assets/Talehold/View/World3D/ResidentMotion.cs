using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.View.Art;
using Talehold.View.Portraits;
using UnityEngine;

namespace Talehold.View.World3D
{
    /// <summary>생활 동작의 입력과 인물별 시트 가용성 (09 9.18 단계 3). Sim은 읽기만 한다.</summary>
    public sealed class ResidentMotion
    {
        readonly Dictionary<string, Texture2D> _sheets = new Dictionary<string, Texture2D>();
        readonly HashSet<string> _available = new HashSet<string>();

        public ResidentMotion(ArtRegistry registry, string id, MotionsDef motions, int columns)
        {
            foreach (var pair in motions.Sheets.OrderBy(p => p.Key, System.StringComparer.Ordinal))
            {
                var texture = registry.CharacterSheet(id, pair.Key);
                if (texture != null) _sheets[pair.Key] = texture;
            }
            foreach (var motion in motions.Motions)
            {
                if (motion.Like != null || !_sheets.TryGetValue(motion.Sheet, out var texture)) continue;
                int rows = motions.Sheets[motion.Sheet].Rows;
                if (!texture.isReadable) continue;
                if (CellsPresent(texture, motion.Front, motion.Frames, columns, rows)
                    && (motion.Back == null || CellsPresent(texture, motion.Back, motion.Frames, columns, rows)))
                    _available.Add(motion.Id);
            }
        }

        public Texture2D Sheet(string name) => _sheets.TryGetValue(name, out var t) ? t : null;
        public bool Has(string motion) => _available.Contains(motion);

        static bool CellsPresent(Texture2D texture, MotionCellDef cell, int frames, int columns, int rows)
        {
            if (cell == null || texture.width % columns != 0 || texture.height % rows != 0) return false;
            int w = texture.width / columns, h = texture.height / rows;
            for (int f = 0; f < frames; f++)
            {
                var pixels = texture.GetPixels((cell.Col + f) * w, (rows - cell.Row - 1) * h, w, h);
                if (!pixels.Any(p => p.a >= 0.5f)) return false;
            }
            return true;
        }

        public static MotionState State(World world, Character c, GameData data, bool walking)
        {
            var a = c.Action;
            bool performing = a != null && !a.Completed && a.Performing;
            var skill = c.TrainingSkill ?? c.Skills.Find(s => s.Interest == InterestLevel.Passion)?.Id;
            return new MotionState
            {
                Hidden = c.Status != CharacterStatus.Active,
                Down = c.Injury == InjuryLevel.Dying,
                DownFor = float.MaxValue, // 생활 빈사는 눕기. 쓰러지는 순간은 전투 단계에서 잇는다.
                Walking = walking,
                Injury = (int)c.Injury,
                Gait = c.Traits.OrderBy(t => t, System.StringComparer.Ordinal).Select(t => data.Traits.Find(d => d.Id == t)?.Gait).FirstOrDefault(g => g != null),
                MoveMotion = a != null && !a.Completed ? a.Def.MoveMotion : null,
                Action = performing ? MotionPlan.ActionMotion(a.Def, data.Job(c.JobId), data.Skills.Find(s => s.Id == skill)) : null,
                Interaction = Interaction(world, c, data),
                Emotion = PortraitList.EmotionOf(c, data, false),
            };
        }

        // 묶여 있는 동안만 최근 능동 상호작용을 읽는다. 수동 마찰·가르침은 하던 동작을 바꾸지 않는다.
        static string Interaction(World world, Character c, GameData data)
        {
            if (c.BusyUntilTick <= world.Clock.Tick) return null;
            var entry = world.Log.Permanent.Concat(world.Log.Volatile)
                .Where(e => e.Type == Talehold.Sim.Log.LogType.Interaction && e.Actors.Contains(c.Id) && e.Actors.Count >= 2)
                .OrderByDescending(e => e.Id.Value)
                .FirstOrDefault(e => data.Interaction(e.SubType)?.Selectable == true
                    && world.Characters.Get(e.Actors[0])?.Action?.PerformStartTick == e.Tick);
            return entry == null ? null : MotionPlan.InteractionMotion(data.Interaction(entry.SubType), entry.Actors[0] == c.Id);
        }
    }
}
