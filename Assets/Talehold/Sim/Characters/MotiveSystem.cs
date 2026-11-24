using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Characters
{
    /// <summary>
    /// 동기 (04 4.15, 4.16 단계 10): 생김·커짐(사실·기억이 기록되는 그 자리, 08 8.4 단계 9 주석)·감쇠(00:00)·풀림(정시·사실·기억)·바뀜.
    /// 강도 변화는 모두 사실 ID를 원인으로 장부에 남는다(감쇠만 원인 없이).
    /// </summary>
    public sealed class MotiveSystem
    {
        readonly GameData _data;
        readonly MotivesBalance _b;
        readonly Dictionary<string, MotiveDef> _defs;

        public MotiveSystem(GameData data)
        {
            _data = data;
            _b = data.Balance.Motives;
            _defs = data.Motives.ToDictionary(m => m.Id);
        }

        public void Register(World world)
        {
            world.Log.Recorded += e => OnFact(world, e);
            world.MemoryAdded += (list, m) => OnMemory(world, list, m);
            world.Daily.At(0, 0, "motive-decay", Decay);
            world.Pipeline.Register(TickStage.Hourly, new HourlyStep(this));
        }

        sealed class HourlyStep : ITickSystem
        {
            readonly MotiveSystem _s;
            public HourlyStep(MotiveSystem s) => _s = s;
            public void Tick(World world) { if (world.Clock.Minute == 0) _s.ResolveByState(world); }
        }

        // ───────── 생김·커짐·바뀜·사건 풀림 ─────────

        void OnFact(World world, LogEntry e)
        {
            if (e.SubType == FormedKind || e.SubType == ResolvedKind) return;
            CharacterId? actor = e.Actors.Count > 0 ? e.Actors[0] : (CharacterId?)null;
            CharacterId? target = e.Actors.Count > 1 ? e.Actors[1] : (CharacterId?)null;

            foreach (var def in _data.Motives)
            {
                foreach (var src in def.Sources)
                {
                    if (src.Fact == null || src.Fact != e.SubType || !actor.HasValue) continue;
                    foreach (var (who, subject) in Holders(world, src, actor.Value, target))
                        Strengthen(world, who, def, subject, src.Intensity, e.Id);
                }
            }

            // 바뀜: 대상에게 사실이 생기면 (걱정 → 슬픔)
            if (actor.HasValue)
                foreach (var c in world.Characters.All.OrderBy(c => c.Id.Value))
                    foreach (var m in c.Motives.Items.ToList())
                    {
                        if (m.Subject != actor || !_defs.TryGetValue(m.Type, out var def)) continue;
                        foreach (var esc in def.Escalate)
                        {
                            if (esc.Fact != e.SubType || !_defs.TryGetValue(esc.Becomes, out var next)) continue;
                            float keep = m.Intensity;
                            c.Motives.Remove(m);
                            var existing = c.Motives.Find(next.Id, m.Subject);
                            float delta = Math.Max(0f, keep - (existing?.Intensity ?? 0f));
                            if (delta > 0f || existing == null) Strengthen(world, c, next, m.Subject, delta, e.Id);
                            break;
                        }
                    }

            // 사건 풀림: 내가 배우 0인 사실
            if (actor.HasValue)
            {
                var self = world.Characters.Get(actor.Value);
                if (self != null)
                    foreach (var m in self.Motives.Items.ToList())
                        if (_defs.TryGetValue(m.Type, out var def) && def.Resolve.Facts.Contains(e.SubType))
                            Resolve(world, self, m, e.Id);
            }
        }

        void OnMemory(World world, MemoryList list, Memory mem)
        {
            var holder = world.Characters.All.FirstOrDefault(c => c.Memories == list);
            if (holder == null) return;
            foreach (var def in _data.Motives)
                foreach (var src in def.Sources)
                    if (src.Memory != null && src.Memory == mem.Type)
                        Strengthen(world, holder, def, def.Subject == MotiveSubjects.None ? null : mem.Subject, src.Intensity, mem.CauseEntry);

            foreach (var m in holder.Motives.Items.ToList())
            {
                if (!_defs.TryGetValue(m.Type, out var def)) continue;
                bool aboutSubject = m.Subject == null || m.Subject == mem.Subject;
                if (aboutSubject && def.Resolve.Memories.Contains(mem.Type)) { Resolve(world, holder, m, mem.CauseEntry); continue; }
                if (aboutSubject && def.Relief.TryGetValue(mem.Type, out var relief) && relief > 0f)
                {
                    m.IntensityTrack.Change(mem.CauseEntry, -relief, world.Clock.Tick);
                    if (m.Intensity <= 0f) Resolve(world, holder, m, mem.CauseEntry);
                    else holder.Motives.Sort();
                }
            }
        }

        /// <summary>사실의 배우에서 동기를 가질 사람과 대상을 고른다 (CharacterId 순).</summary>
        IEnumerable<(Character who, CharacterId? subject)> Holders(World world, MotiveSourceDef src, CharacterId actor, CharacterId? target)
        {
            CharacterId? SubjectFor(CharacterId holder)
            {
                switch (src.SubjectOf)
                {
                    case MotiveWho.Target: return target;
                    case MotiveWho.Other: return holder == actor ? target : actor;
                    default: return actor;
                }
            }
            switch (src.Who)
            {
                case MotiveWho.Target:
                    if (target.HasValue && world.Characters.Get(target.Value) is Character t) yield return (t, SubjectFor(t.Id));
                    break;
                case MotiveWho.Both:
                    foreach (var id in new[] { actor, target ?? actor }.Distinct().OrderBy(x => x.Value))
                        if (world.Characters.Get(id) is Character b && SubjectFor(id) != id) yield return (b, SubjectFor(id));
                    break;
                case MotiveWho.FriendsOfActor:
                    foreach (var c in world.Characters.All.OrderBy(c => c.Id.Value))
                    {
                        if (c.Id == actor || c.Status == CharacterStatus.Dead) continue;
                        var label = world.Relations.Get(c.Id, actor)?.Label;
                        if (label != null && _b.FriendLabels.Contains(label)) yield return (c, SubjectFor(c.Id));
                    }
                    break;
                case MotiveWho.CoworkersOfActor:
                {
                    var actorChar = world.Characters.Get(actor);
                    string place = actorChar == null ? null : _data.Job(actorChar.JobId ?? JobKinds.None)?.Workplace;
                    if (place == null) break;
                    foreach (var c in world.Characters.All.OrderBy(c => c.Id.Value))
                        if (c.Id != actor && c.Status == CharacterStatus.Active && _data.Job(c.JobId ?? JobKinds.None)?.Workplace == place)
                            yield return (c, SubjectFor(c.Id));
                    break;
                }
                default:
                    if (world.Characters.Get(actor) is Character a) yield return (a, SubjectFor(actor));
                    break;
            }
        }

        /// <summary>
        /// 동기를 만들거나 강도를 더한다 (04 4.15 규칙): 같은 종류·대상이면 더하고(최대 maxIntensity), 아니면 새로.
        /// 최대 maxPerCharacter개(강도 순)를 넘으면 가장 약한 것을 사실 없이 놓는다. 문턱을 처음 넘으면 MotiveFormed.
        /// </summary>
        public Motive Strengthen(World world, Character c, MotiveDef def, CharacterId? subject, float intensity, EntryId cause)
        {
            if (c == null || c.Status == CharacterStatus.Dead || !cause.IsValid) return null;
            if (def.Subject == MotiveSubjects.None) subject = null;
            else if (!subject.HasValue || subject == c.Id) return null;
            long now = world.Clock.Tick;
            var m = c.Motives.Find(def.Id, subject);
            if (m == null)
            {
                var track = new TrackedValue(0f, _b.MaxIntensity, _data.Balance.Log.LedgerSizes.TryGetValue("motive", out int n) ? n : _data.Balance.Log.LedgerSizes["stress"], _data.Balance.Log);
                m = new Motive(def.Id, subject, track, world.Clock.Day, cause);
                track.Change(cause, intensity, now);
                c.Motives.Add(m);
            }
            else
            {
                m.IntensityTrack.Change(cause, intensity, now);
                c.Motives.Sort();
            }
            while (c.Motives.Items.Count > _b.MaxPerCharacter) c.Motives.Remove(c.Motives.Items[c.Motives.Items.Count - 1]);
            if (c.Motives.Find(def.Id, subject) == null) return null; // 셋 안에 들지 못했다
            if (!m.Announced && m.Intensity >= _b.FormedFactAt)
            {
                m.Announced = true;
                var actors = subject.HasValue ? new[] { c.Id, subject.Value } : new[] { c.Id };
                world.Log.Record(now, LogType.StateChange, FormedKind, _b.FormedImportance, actors,
                    new[] { new CauseCandidate(cause, CauseKind.Trigger, 1f) },
                    textKey: "log.motive.formed." + def.Id, textArgs: new[] { c.Name, Name(world, subject) });
            }
            return m;
        }

        // ───────── 감쇠·상태 풀림 ─────────

        void Decay(World world)
        {
            foreach (var c in world.Characters.All.OrderBy(c => c.Id.Value))
            {
                foreach (var m in c.Motives.Items.ToList())
                {
                    if (!_defs.TryGetValue(m.Type, out var def)) continue;
                    m.IntensityTrack.ChangeWithoutCause(-def.DecayPerDay, SourceType.None);
                    if (m.Intensity <= 0f) c.Motives.Remove(m); // 시간이 지워 준다: 사실 없이 (04 4.15)
                }
                c.Motives.Sort();
            }
        }

        void ResolveByState(World world)
        {
            foreach (var c in world.Characters.All.OrderBy(c => c.Id.Value))
                foreach (var m in c.Motives.Items.ToList())
                {
                    if (!_defs.TryGetValue(m.Type, out var def) || !m.Subject.HasValue) continue;
                    var r = def.Resolve;
                    var subject = world.Characters.Get(m.Subject.Value);
                    bool healed = r.SubjectHealthy && subject != null && subject.Injury == InjuryLevel.None
                                  && (!r.SubjectStressBelow.HasValue || subject.Stress < r.SubjectStressBelow.Value);
                    bool reconciled = r.AffinityAtLeast.HasValue && (world.Relations.Get(c.Id, m.Subject.Value)?.Affinity.Value ?? 0f) >= r.AffinityAtLeast.Value;
                    if (healed || reconciled) Resolve(world, c, m, default);
                }
        }

        /// <summary>풀림: MotiveResolved 사실(원인 = 풀리게 한 사실이 있으면 그것)을 남기고 지운다.</summary>
        void Resolve(World world, Character c, Motive m, EntryId cause)
        {
            c.Motives.Remove(m);
            if (!m.Announced) return; // 문턱을 넘지 않은 작은 동기는 조용히 풀린다
            var actors = m.Subject.HasValue ? new[] { c.Id, m.Subject.Value } : new[] { c.Id };
            var causes = cause.IsValid ? new[] { new CauseCandidate(cause, CauseKind.Trigger, 1f) } : null;
            world.Log.Record(world.Clock.Tick, LogType.StateChange, ResolvedKind, _b.ResolvedImportance, actors, causes,
                textKey: "log.motive.resolved." + m.Type, textArgs: new[] { c.Name, Name(world, m.Subject) });
        }

        static string Name(World world, CharacterId? id) => id.HasValue ? world.Characters.Get(id.Value)?.Name ?? "" : "";

        public const string FormedKind = "MotiveFormed";
        public const string ResolvedKind = "MotiveResolved";
    }
}
