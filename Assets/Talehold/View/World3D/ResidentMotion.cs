using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using LogType = Talehold.Sim.Log.LogType;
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
            var job = data.Job(c.JobId);
            // 공사 현장 근무 (09 9.18.3): 근무 장소가 공사 현장이면 직무의 현장 동작·현장 가는 길 동작
            bool site = a != null && !a.Completed && job != null && (job.SiteMotion != null || job.SiteMoveMotion != null)
                        && Talehold.Sim.AI.LifeActionSystem.PlaceOf(world, a.Def.Exec, c, data) == Talehold.Sim.Fortress.ConstructionSite.Place;
            return new MotionState
            {
                Hidden = c.Status != CharacterStatus.Active,
                Down = c.Injury == InjuryLevel.Dying,
                DownFor = float.MaxValue, // 생활 빈사는 눕기. 쓰러지는 순간은 전투 단계에서 잇는다.
                Walking = walking,
                Injury = (int)c.Injury,
                Gait = GaitOf(c, data),
                // 짐을 들면 나르는 걸음 (20.4 2단계)
                MoveMotion = c.Carrying != null || world.Timber?.IsReturning(c.Id) == true ? data.Balance.Haul.CarryMotion
                    : a != null && !a.Completed ? (site && job.SiteMoveMotion != null ? job.SiteMoveMotion : a.Def.MoveMotion) : null,
                // 걸이 앞에서 도구를 꺼내거나 돌려놓는 동안은 손 뻗기 (20.3 1b단계)
                Action = a != null && !a.Completed && ((a.Errand != null && a.ErrandUntil >= 0) || (a.Haul.HasValue && a.HaulUntil >= 0)) ? data.Balance.Tools.HandleMotion
                    : performing ? (site && job.SiteMotion != null ? job.SiteMotion : MotionPlan.ActionMotion(a.Def, job, SkillDef(data, TrainSkill(c)))) : null,
                Interaction = Interaction(world, c, data),
                Emotion = PortraitList.EmotionOf(c, data, false),
            };
        }

        // 화면 갱신마다 주민마다 부르므로 LINQ·붙잡는 람다 없이 반복문으로 쓴다(할당 없음).

        /// <summary>특성 ID 순(서수)으로 처음 걸음(gait)이 있는 특성의 걸음.</summary>
        static string GaitOf(Character c, GameData data)
        {
            string bestTrait = null, gait = null;
            foreach (var t in c.Traits)
            {
                if (bestTrait != null && string.CompareOrdinal(t, bestTrait) >= 0) continue;
                for (int i = 0; i < data.Traits.Count; i++)
                    if (data.Traits[i].Id == t && data.Traits[i].Gait != null) { bestTrait = t; gait = data.Traits[i].Gait; break; }
            }
            return gait;
        }

        static string TrainSkill(Character c)
        {
            if (c.TrainingSkill != null) return c.TrainingSkill;
            foreach (var s in c.Skills) if (s.Interest == InterestLevel.Passion) return s.Id;
            return null;
        }

        static SkillDef SkillDef(GameData data, string id)
        {
            if (id == null) return null;
            for (int i = 0; i < data.Skills.Count; i++) if (data.Skills[i].Id == id) return data.Skills[i];
            return null;
        }

        // 묶여 있는 동안만 최근 능동 상호작용을 읽는다. 수동 마찰·가르침은 하던 동작을 바꾸지 않는다.
        // 가장 최근 사실부터(사실 ID 큰 순) 거꾸로 본다: 휘발 기록 → 영구 기록.
        static string Interaction(World world, Character c, GameData data)
        {
            if (c.BusyUntilTick <= world.Clock.Tick) return null;
            LogEntry best = null;
            Scan(world.Log.Volatile, world, c, data, ref best);
            Scan(world.Log.Permanent, world, c, data, ref best);
            return best == null ? null : MotionPlan.InteractionMotion(data.Interaction(best.SubType), best.Actors[0] == c.Id);
        }

        static void Scan(IReadOnlyList<LogEntry> entries, World world, Character c, GameData data, ref LogEntry best)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var e = entries[i];
                if (best != null && e.Id.Value <= best.Id.Value) continue;
                if (e.Type != LogType.Interaction || e.Actors.Count < 2) continue;
                bool involved = false;
                for (int k = 0; k < e.Actors.Count; k++) if (e.Actors[k] == c.Id) { involved = true; break; }
                if (!involved) continue;
                var def = data.Interaction(e.SubType);
                if (def == null || !def.Selectable) continue;
                if (world.Characters.Get(e.Actors[0])?.Action?.PerformStartTick != e.Tick) continue;
                best = e;
            }
        }
    }
}
