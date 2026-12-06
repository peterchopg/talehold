using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Strings = Talehold.Data.Text.Strings;

namespace Talehold.View.Info
{
    /// <summary>원인 한 줄 (12.10 "왜?" 패널, 깊이 1).</summary>
    public sealed class CauseLine
    {
        public EntryId Entry;
        public CauseKind Kind;
        public float Share;
        public string Text;
    }

    /// <summary>인생 기록 한 줄 (05 5.8).</summary>
    public sealed class LifeLine
    {
        public EntryId Entry;
        public int Day;
        public int Importance;
        public bool Star;
        public string Text;
        public List<CauseLine> Causes = new List<CauseLine>();
        /// <summary>원인이 없는 사실이면 어떤 뿌리인지 한 줄 (07 7.8 뿌리 사실, 12.7).</summary>
        public string Root;
        /// <summary>이 사실이 남긴 것: 장부 값 변화, 이 사실을 원인으로 든 뒤의 사실 (07 7.8 남긴 것).</summary>
        public List<string> Effects = new List<string>();
        /// <summary>연달아 같은 문장을 접은 줄 (17.14): 처음 날, 접힌 사실들(오래된 것부터), 그 날들. Entry·Day·원인은 가장 최근 것.</summary>
        public int FirstDay;
        public List<EntryId> Entries = new List<EntryId>();
        public List<int> Days = new List<int>();
        public int Repeats => Entries.Count;
    }

    /// <summary>관계 한 줄.</summary>
    public sealed class RelationLine
    {
        public CharacterId Other;
        public string Text;
        public string Axes;
        /// <summary>두 사람이 함께 나온 가장 최근 상호작용 문구. 없으면 null.</summary>
        public string Recent;
    }

    /// <summary>
    /// 캐릭터 정보창 v1 (07 7.8 구현 규칙): 개요·관계·인생 기록. 순수 C#, Sim 상태는 읽기만 한다.
    /// 화면에 그대로 쓸 문장을 만든다(모든 글자는 7.12 문자열 키).
    /// </summary>
    public sealed class ResidentInfo
    {
        public const LogFlags Unexpected = LogFlags.Refusal | LogFlags.CounterTrait | LogFlags.Heroic | LogFlags.Underdog;

        public CharacterId Id { get; private set; }
        public string Name { get; private set; }

        // 개요
        public string Header { get; private set; }
        public string Action { get; private set; }
        /// <summary>부상 상태 한 줄 (07, 04 단계 9b). 다치지 않았으면 null.</summary>
        public string Injury { get; private set; }
        /// <summary>
        /// 행동 [왜?]의 요인 줄 (07 7.8): 상위 요인·2위 차·(억제). 정보창에서는 접힌 [자세히]와 문장 툴팁에 쓴다.
        /// 기록이 지금 행동의 것이 아니면 비어 있다 (12.10 기록 확인).
        /// </summary>
        public List<string> ActionWhy { get; } = new List<string>();
        /// <summary>지금 행동의 이유 문장 (12.10 한 줄 요약). 하는 일이 없으면 Kind = None.</summary>
        public WhyResult Why { get; private set; }
        /// <summary>문장 줄의 툴팁: 요인 줄을 줄바꿈으로 이은 것. 요인 줄이 없으면 null.</summary>
        public string ActionWhyTip { get; private set; }
        public List<string> MoodFactors { get; } = new List<string>();
        /// <summary>
        /// 마음에 걸리는 것 (07 7.8, 04 4.15): 동기 최대 3개(강도 막대)와 직무 불만 항목(04 4.9).
        /// why는 그 동기를 만든 사실 문구(없으면 null).
        /// </summary>
        public List<(string label, float value, string why)> Concerns { get; } = new List<(string, float, string)>();
        /// <summary>기억 (03 3.12): 핵심 먼저, 그다음 강도 순.</summary>
        public List<string> Memories { get; } = new List<string>();
        public string Mood { get; private set; }
        public int MoodValue { get; private set; }
        public float Fatigue { get; private set; }
        /// <summary>(라벨, 0~100).</summary>
        public List<(string label, float value)> Needs { get; } = new List<(string, float)>();
        public string Loyalty { get; private set; }
        public float LoyaltyValue { get; private set; }
        public List<string> LoyaltyWhy { get; } = new List<string>();
        public string Stress { get; private set; }
        public float StressValue { get; private set; }
        public List<string> StressWhy { get; } = new List<string>();
        public string Wallet { get; private set; }
        public string Silver { get; private set; }
        /// <summary>밀린 급여가 없으면 null.</summary>
        public string Arrears { get; private set; }
        public List<(string label, int value, int max)> Stats { get; } = new List<(string, int, int)>();
        public List<(string label, int level, int max, float xp, float nextXp, string interest)> Skills { get; }
            = new List<(string, int, int, float, float, string)>();

        public List<RelationLine> Relations { get; } = new List<RelationLine>();
        public string LifeTitle { get; private set; }
        public List<LifeLine> Life { get; } = new List<LifeLine>();

        /// <summary>없는 주민이면 null. allLife면 인생 기록 중요도 필터를 끈다.</summary>
        public static ResidentInfo Build(World world, GameData data, CharacterId id, bool allLife = false)
        {
            var c = world.Characters.Get(id);
            if (c == null) return null;
            var s = data.Strings;
            var b = data.Balance.Info;
            long now = world.Clock.Tick;
            var info = new ResidentInfo { Id = id, Name = c.Name };

            string race = data.Races.Find(r => r.Id == c.RaceId)?.Name ?? c.RaceId;
            string age = data.Ages.Find(a => a.Id == c.AgeId)?.Name ?? c.AgeId;
            string job = c.JobId == null ? s.Get("info.no_job") : data.Job(c.JobId)?.Name ?? c.JobId;
            info.Header = s.Get("info.header", c.Name, race, age, s.Get("gender." + c.GenderId), job);

            BuildAction(info, world, c, data);

            info.Mood = s.Get("info.mood", c.Mood.ToString());
            info.MoodValue = c.Mood;
            info.Fatigue = c.Fatigue;
            foreach (var f in c.MoodFactors.Items)
            {
                string line = s.Get("info.mood_factor", MoodFactorName(data, f.DefId), Signed(f.Value));
                if (f.Source.IsValid) line += " " + s.Get("info.source", FactText(world, data, f.Source));
                else if (s.Has("mood.why." + f.DefId)) line += " " + s.Get("info.source", s.Get("mood.why." + f.DefId)); // 사실이 아닌 조건 요인의 이유 (07 7.8)
                info.MoodFactors.Add(line);
            }

            foreach (var m in c.Motives.Items) // 강도 내림차순
            {
                string subject = m.Subject.HasValue ? world.Characters.Get(m.Subject.Value)?.Name ?? "-" : null;
                string name = s.Get("motive." + m.Type);
                string label = subject == null ? s.Get("info.concern.self", name) : s.Get("info.concern", name, subject);
                info.Concerns.Add((label, m.Intensity, m.CauseEntry.IsValid ? s.Get("info.source", FactText(world, data, m.CauseEntry)) : null));
            }
            foreach (var g in Grievance.Items(world, c, data)) // 직무 불만 항목 (04 4.9)
            {
                string why = g.Source.IsValid ? s.Get("info.source", FactText(world, data, g.Source)) : null;
                info.Concerns.Add((s.Get("info.concern.grievance", s.Get(g.Label)), Math.Min(100f, g.Value * 5f), why));
            }

            foreach (var m in c.Memories.Items.OrderByDescending(m => m.IsCore).ThenByDescending(m => m.EffectiveStrength).ThenBy(m => m.Id.Value))
            {
                string who = m.Subject.HasValue ? world.Characters.Get(m.Subject.Value)?.Name ?? "-" : "-";
                info.Memories.Add(s.Get(m.IsCore ? "info.memory.core" : "info.memory", s.Get("memory." + m.Type), who, m.EffectiveStrength.ToString("0")));
            }

            foreach (var need in NeedIds.All) info.Needs.Add((s.Get("need." + need), c.Need(need)));

            info.LoyaltyValue = c.Loyalty;
            info.Loyalty = s.Get("info.loyalty", c.Loyalty.ToString("0"));
            Contributors(info.LoyaltyWhy, c.LoyaltyTrack, world, data, b.WhyContributors, now);
            info.StressValue = c.Stress;
            info.Stress = s.Get("info.stress", c.Stress.ToString("0"));
            Contributors(info.StressWhy, c.StressTrack, world, data, b.WhyContributors, now);

            info.Wallet = s.Get("info.wallet", c.Wallet.Balance.ToString());
            info.Silver = s.Get("info.detail.silver", c.Wallet.Balance.ToString());
            int owed = world.Economy?.Arrears.Where(a => a.Who == id).Sum(a => a.Amount) ?? 0;
            if (owed > 0) info.Arrears = s.Get("info.arrears", owed.ToString());

            foreach (var stat in FixedIds.Stats)
                info.Stats.Add((s.Get("info.detail.stat." + stat), c.Stats[StatBlock.Parse(stat)], data.Balance.Generation.StatMax));
            var growth = data.Balance.Skills;
            foreach (var def in data.Skills)
            {
                var skill = c.Skills.Find(x => x.Id == def.Id);
                int level = skill?.Level ?? 0;
                info.Skills.Add((def.Name, level, growth.MaxLevel, skill?.Xp ?? 0f,
                    growth.XpPerLevelStep * (level + 1), s.Get("info.detail.interest." + (skill?.Interest ?? InterestLevel.None))));
            }

            BuildRelations(info, world, data, c);

            info.LifeTitle = s.Get("info.life.title", c.Name);
            var children = Children(world);
            foreach (var e in world.Log.Permanent.Where(e => e.Actors.Contains(id) && (allLife || e.Importance >= b.LifeImportance))
                         .OrderBy(e => e.Tick).ThenBy(e => e.Id.Value))
            {
                int day = (int)(e.Tick / SimClock.MinutesPerDay) + 1;
                string text = s.Get(e.TextKey, e.TextArgs);
                var prevLine = info.Life.Count > 0 ? info.Life[info.Life.Count - 1] : null;
                LifeLine line;
                if (prevLine != null && prevLine.Text == text) // 연달아 같은 문장은 한 줄로 접는다 (07 7.8, 17.14)
                {
                    line = prevLine;
                    line.Entry = e.Id;
                    line.Day = day;
                    if (e.Importance > line.Importance) line.Importance = e.Importance;
                    line.Star |= (e.Flags & Unexpected) != 0;
                    line.Causes.Clear();
                    line.Effects.Clear();
                    line.Root = null;
                }
                else
                {
                    line = new LifeLine
                    {
                        Entry = e.Id,
                        Day = day,
                        FirstDay = day,
                        Importance = e.Importance,
                        Star = (e.Flags & Unexpected) != 0,
                        Text = text,
                    };
                    info.Life.Add(line);
                }
                line.Entries.Add(e.Id);
                if (!line.Days.Contains(day)) line.Days.Add(day);
                foreach (var cause in e.Causes)
                    line.Causes.Add(new CauseLine { Entry = cause.Entry, Kind = cause.Kind, Share = cause.Share, Text = CauseText(world, data, cause) });
                if (e.Causes.Count == 0) line.Root = RootText(s, e);
                line.Effects.AddRange(Effects(world, data, e, children));
            }
            return info;
        }

        static void BuildAction(ResidentInfo info, World world, Character c, GameData data)
        {
            var s = data.Strings;
            var b = data.Balance.Info;
            info.Injury = InjuryStatus(world, data, c);
            info.Why = new WhyResult { Kind = WhyKind.None };
            if (c.Injury == InjuryLevel.Dying) { info.Action = s.Get("info.action", s.Get("hud.card.down")); return; } // 쓰러져 결정하지 않는다
            info.Action = c.Action == null ? s.Get("info.action.none") : s.Get("info.action", NowName(world, data, c));
            info.Why = WhySentence.Build(WhySentence.ContextOf(world, data, c), s, WhyNumbers.From(data)); // 이유 문장 (12.10)
            // 기록이 지금 행동의 것이 아니면(상황·중립 문장) 지난 결정의 요인 줄도 보이지 않는다 (12.10 기록 확인)
            if (!WhySentence.HasDetail(info.Why)) return;
            var t = c.Traces?.Latest;
            if (t == null) return;
            foreach (var f in t.Chosen.Factors.OrderByDescending(f => Math.Abs(f.Delta)).Take(b.WhyFactors))
                info.ActionWhy.Add(s.Get("info.factor", FactorLabel(data, f), Signed(f.Delta)));
            if (t.RunnerUp != null)
                info.ActionWhy.Add(s.Get("info.runner_up", ActionName(data, t.RunnerUp.ActionId), Signed(t.Chosen.Score - t.RunnerUp.Score)));
            var suppress = t.Chosen.Factors.Where(f => f.Delta < 0f).OrderBy(f => f.Delta).Take(b.SuppressFactors).ToList();
            if (suppress.Count > 0)
                info.ActionWhy.Add(s.Get("info.suppress", string.Join(" · ", suppress.Select(f => s.Get("info.factor", FactorLabel(data, f), Signed(f.Delta))))));
            if (info.ActionWhy.Count > 0) info.ActionWhyTip = string.Join("\n", info.ActionWhy);
        }

        static void BuildRelations(ResidentInfo info, World world, GameData data, Character c)
        {
            var s = data.Strings;
            foreach (var r in world.Relations.All.Where(r => r.From == c.Id).OrderBy(r => r.To.Value))
            {
                var other = world.Characters.Get(r.To);
                if (other == null) continue;
                string label = s.Get(r.Label == null ? "relation.label.none" : "relation.label." + r.Label);
                var recent = LatestTogether(world, c.Id, r.To);
                info.Relations.Add(new RelationLine
                {
                    Other = r.To,
                    Text = s.Get("info.relation", other.Name, label),
                    Axes = s.Get("info.axes", r.Affinity.Value.ToString("0"), r.Trust.Value.ToString("0"), r.Respect.Value.ToString("0")),
                    Recent = recent == null ? null : s.Get("info.relation.recent", s.Get(recent.TextKey, recent.TextArgs)),
                });
            }
        }

        /// <summary>두 사람이 함께 나온 가장 최근 상호작용 사실(임시·영구 모두).</summary>
        public static LogEntry LatestTogether(World world, CharacterId a, CharacterId b)
        {
            LogEntry best = null;
            foreach (var list in new[] { world.Log.Volatile, world.Log.Permanent })
                foreach (var e in list)
                    if (e.Type == LogType.Interaction && e.Actors.Contains(a) && e.Actors.Contains(b)
                        && (best == null || e.Tick > best.Tick || (e.Tick == best.Tick && e.Id.Value > best.Id.Value)))
                        best = e;
            return best;
        }

        static void Contributors(List<string> into, TrackedValue track, World world, GameData data, int n, long now)
        {
            var s = data.Strings;
            foreach (var (entry, share) in track.Ledger.TopContributors(n, +1, now))
                into.Add(s.Get("info.contributor.up", FactText(world, data, entry), FactTime(world, s, entry), Percent(share)));
            foreach (var (entry, share) in track.Ledger.TopContributors(n, -1, now))
                into.Add(s.Get("info.contributor.down", FactText(world, data, entry), FactTime(world, s, entry), Percent(share)));
        }

        /// <summary>뿌리 사실의 종류 문구: info.root.{SubType} → info.root.{LogType} → null (07 7.8 뿌리 사실).</summary>
        public static string RootText(Strings s, LogEntry e)
        {
            string bySub = "info.root." + e.SubType, byType = "info.root." + e.Type;
            return s.Has(bySub) ? s.Get(bySub) : s.Has(byType) ? s.Get(byType) : null;
        }

        /// <summary>원인 사실 → 그 사실을 원인으로 든 사실들 (영구·임시 모두, 늦은 순).</summary>
        static Dictionary<long, List<LogEntry>> Children(World world)
        {
            var map = new Dictionary<long, List<LogEntry>>();
            foreach (var e in world.Log.Permanent.Concat(world.Log.Volatile))
                foreach (var cause in e.Causes)
                {
                    if (!map.TryGetValue(cause.Entry.Value, out var list)) map[cause.Entry.Value] = list = new List<LogEntry>();
                    list.Add(e);
                }
            return map;
        }

        /// <summary>
        /// 사실이 남긴 것 (07 7.8 남긴 것): ① 장부 값 변화(행위자 사이 관계 세 축, 각자의 충성·스트레스, ID 순)
        /// ② 이 사실을 원인으로 든 뒤의 사실(늦은 순). 합쳐 whyEffects개까지.
        /// </summary>
        public static List<string> Effects(World world, GameData data, LogEntry e, Dictionary<long, List<LogEntry>> children = null)
        {
            var s = data.Strings;
            int max = data.Balance.Info.WhyEffects;
            var lines = new List<string>();
            var actors = e.Actors.Distinct().OrderBy(a => a.Value).ToList();
            void Value(Talehold.Sim.Log.TrackedValue track, string text)
            {
                if (track == null || lines.Count >= max) return;
                float delta = 0f;
                bool found = false;
                foreach (var item in track.Ledger.Items)
                    if (item.Entry == e.Id) { delta += item.Delta; found = true; }
                if (found && Math.Abs(delta) >= 0.05f) lines.Add(s.Get("info.effect.value", text, delta.ToString("+0.#;-0.#")));
            }
            foreach (var from in actors)
                foreach (var to in actors)
                {
                    if (from == to) continue;
                    var r = world.Relations.Get(from, to);
                    if (r == null) continue;
                    string pair = s.Get("info.effect.pair", world.Characters.Get(from)?.Name ?? "?", world.Characters.Get(to)?.Name ?? "?");
                    foreach (var axis in new[] { RelationAxisIds.Affinity, RelationAxisIds.Trust, RelationAxisIds.Respect })
                        Value(r.Axis(axis), pair + " " + s.Get("relation." + axis));
                }
            foreach (var id in actors)
            {
                var who = world.Characters.Get(id);
                if (who == null) continue;
                Value(who.LoyaltyTrack, who.Name + " " + s.Get("info.effect.loyalty"));
                Value(who.StressTrack, who.Name + " " + s.Get("info.effect.stress"));
            }
            if (children == null) children = Children(world);
            if (children.TryGetValue(e.Id.Value, out var later))
                foreach (var child in later.OrderByDescending(x => x.Tick).ThenByDescending(x => x.Id.Value))
                {
                    if (lines.Count >= max) break;
                    var link = child.Causes.First(x => x.Entry == e.Id);
                    lines.Add(s.Get("info.effect.fact", s.Get("cause." + link.Kind), s.Get(child.TextKey, child.TextArgs), TimeText(s, child.Tick)));
                }
            return lines;
        }

        static string CauseText(World world, GameData data, CauseLink cause)
        {
            var s = data.Strings;
            var e = world.Log.Get(cause.Entry);
            string text = e == null ? s.Get("info.forgotten") : s.Get(e.TextKey, e.TextArgs);
            string when = e == null ? "-" : TimeText(s, e.Tick);
            return s.Get("info.cause", s.Get("cause." + cause.Kind), text, when, Percent(cause.Share));
        }

        public static string TimeText(Strings s, long tick)
        {
            long day = tick / SimClock.MinutesPerDay + 1;
            long minute = tick % SimClock.MinutesPerDay;
            return s.Get("info.time", day.ToString(), $"{minute / 60:00}:{minute % 60:00}");
        }

        static string FactTime(World world, Strings s, EntryId id)
        {
            var e = world.Log.Get(id);
            return e == null ? "-" : TimeText(s, e.Tick);
        }

        static string FactText(World world, GameData data, EntryId id)
        {
            var e = world.Log.Get(id);
            return e == null ? data.Strings.Get("info.forgotten") : data.Strings.Get(e.TextKey, e.TextArgs);
        }

        /// <summary>지금 하는 일: 대상이 있는 행동은 "치료하기 · 엘라" (07 부상 표시).</summary>
        public static string NowName(World world, GameData data, Character c)
        {
            string name = ActionName(data, c.Action.Def.Id);
            var target = c.Action.Target.HasValue ? world.Characters.Get(c.Action.Target.Value) : null;
            return target == null ? name : data.Strings.Get("action.target", name, target.Name);
        }

        /// <summary>부상 상태 한 줄 (07 부상 표시, 03 3.9). 다치지 않았으면 null.</summary>
        public static string InjuryStatus(World world, GameData data, Character c)
        {
            if (c.Injury == InjuryLevel.None || c.Status == CharacterStatus.Dead) return null;
            var s = data.Strings;
            long now = world.Clock.Tick;
            string Hours(long until) => Math.Max(1L, (until - now + SimClock.MinutesPerHour - 1) / SimClock.MinutesPerHour).ToString();
            string Days(long until) => Math.Max(1L, (until - now + SimClock.MinutesPerDay - 1) / SimClock.MinutesPerDay).ToString();
            switch (c.Injury)
            {
                case InjuryLevel.Dying:
                    var healer = world.Characters.Present().FirstOrDefault(o => o.Action != null && !o.Action.Completed && o.Action.Def.Exec?.Kind == ExecKinds.Treat && o.Action.Target == c.Id);
                    return healer != null ? s.Get("injury.dying.treating", healer.Name) : s.Get("injury.dying", Hours(c.InjuryUntil));
                case InjuryLevel.Severe:
                    if (!c.InjuryTreated) return s.Get("injury.severe.untreated", Hours(c.InjuryCheckAt));
                    return c.ComplicationPending ? s.Get("injury.severe.complication", Hours(c.InjuryCheckAt)) : s.Get("injury.severe.treated", Days(c.InjuryUntil));
                default:
                    return s.Get(c.InjuryTreated ? "injury.light.treated" : "injury.light", Days(c.InjuryUntil));
            }
        }

        internal static string ActionName(GameData data, string actionId)
        {
            var def = data.Actions.Find(a => a.Id == actionId);
            return def?.LabelKey != null ? data.Strings.Get(def.LabelKey) : actionId;
        }

        /// <summary>특성 요인은 특성 이름, 그 밖은 labelKey 문구.</summary>
        internal static string FactorLabel(GameData data, ScoreFactor f)
        {
            if (f.Kind == FactorKind.Trait)
            {
                var trait = data.Traits.Find(t => t.Id == f.Source);
                if (trait != null) return trait.Name;
            }
            return data.Strings.Get(f.LabelKey);
        }

        /// <summary>
        /// 기분 요인의 이름. 데이터 정의(mood_factors)에 있으면 그 이름, 사건·자리가 붙인 요인("event.{출처}")은
        /// 정의가 없으므로 붙일 때 쓴 문자열 키 "mood.{요인 ID}"를 읽는다. 둘 다 없으면 ID를 그대로 보인다.
        /// </summary>
        public static string MoodFactorName(GameData data, string defId)
        {
            for (int i = 0; i < data.MoodFactors.Count; i++)
                if (data.MoodFactors[i].Id == defId) return data.MoodFactors[i].Name;
            string key = "mood." + defId;
            return data.Strings.Has(key) ? data.Strings.Get(key) : defId;
        }

        static string Signed(float v) => v.ToString("+0.0;-0.0;0");
        static string Signed(int v) => v.ToString("+0;-0;0");
        static string Percent(float share) => Math.Round(share * 100f).ToString("0");
    }
}
