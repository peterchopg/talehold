using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.View.Front
{
    /// <summary>
    /// 장 카드와 캠페인 띠 (22.8). 순수 C#: 세계와 캠페인 데이터를 읽기만 한다.
    /// </summary>
    public static class ChapterModel
    {
        public sealed class Highlight
        {
            public EntryId Fact;
            public CharacterId? Face;
            public string Text;
            public float Score;
        }

        public sealed class Card
        {
            public int Index;
            public string Title;
            public List<Highlight> Past = new List<Highlight>();
            public string Next;
        }

        public enum WaveMark { Ahead, Defended, Fallen }

        public sealed class Strip
        {
            public int Days, Today, Current;
            public List<(int Index, string Title, int FromDay, int ToDay)> Chapters = new List<(int, string, int, int)>();
            public List<(int Day, WaveMark Mark)> Waves = new List<(int, WaveMark)>();
        }

        public static string Title(GameData data, CampaignDef campaign, int index) =>
            data.Strings.Get("chapter.label", (index + 1).ToString(), data.Strings.Get(campaign.ChapterKey(campaign.Chapters[index])));

        /// <summary>
        /// 장 i의 틱 범위 [from, to]: 장이 바뀐 순간(afterWave 웨이브의 보고서를 확인해 Life로 돌아온 단계 사실)부터 다음 장이 바뀐 순간까지.
        /// 그래서 장을 끝내는 전투의 사실(막아 냄·뚫림)은 그 장에 든다. 첫 장은 0부터, 아직 오지 않은 경계는 끝없이.
        /// </summary>
        public static (long From, long To) Range(World world, CampaignDef campaign, int index)
        {
            long Start(int i)
            {
                if (i <= 0) return 0;
                if (i >= campaign.Chapters.Count) return long.MaxValue;
                var plan = world.Waves.FirstOrDefault(w => w.Def.Id == campaign.Chapters[i].AfterWave);
                if (plan == null || !plan.Fought) return long.MaxValue;
                var back = world.Log.Permanent.Concat(world.Log.Volatile)
                    .Where(e => e.Type == LogType.Phase && e.SubType == nameof(RunPhase.Life) && e.Tick >= plan.Tick)
                    .OrderBy(e => e.Id.Value).FirstOrDefault();
                return back?.Tick ?? long.MaxValue;
            }
            return (Start(index), Start(index + 1));
        }

        /// <summary>장 index에 들어설 때 보여 줄 카드: 지난 장(index−1)의 하이라이트와 다음 웨이브.</summary>
        public static Card For(World world, GameData data, CampaignDef campaign, int index)
        {
            var card = new Card { Index = index, Title = Title(data, campaign, index) };
            if (index > 0)
            {
                var (from, to) = Range(world, campaign, index - 1);
                card.Past = Highlights(world, data, from, to);
            }
            card.Next = NextLine(world, data, campaign, index);
            return card;
        }

        public static string NextLine(World world, GameData data, CampaignDef campaign, int index)
        {
            var s = data.Strings;
            var next = world.Waves.Where(w => !w.Fought).OrderBy(w => w.Tick).FirstOrDefault();
            if (next == null) return s.Get("chapterCard.next.none");
            int days = Math.Max(0, next.Def.Day - world.Clock.Day);
            return s.Get("chapterCard.next.line", next.Def.Day.ToString(), days.ToString(), s.Get(campaign.ChapterKey(campaign.Chapters[index]) + ".ahead"));
        }

        /// <summary>
        /// 12.9 연대기 하이라이트 점수로 고른 사실(최대 Count개). 후보 = 범위 안 영구 사실, 중요도 MinImportance 이상, 주민이 걸림.
        /// 같은 인과 사슬에서는 하나만: 이미 고른 사실의 원인 사슬(MaxDepth)에 든 사실, 또는 원인 사슬에 이미 고른 사실이 있는 사실은 건너뛴다.
        /// </summary>
        public static List<Highlight> Highlights(World world, GameData data, long from, long to)
        {
            var b = data.Balance.Front.Highlight;
            var scored = world.Log.Permanent
                .Where(e => e.Tick >= from && e.Tick <= to && e.Importance >= b.MinImportance && e.Actors.Count > 0 && e.Type != LogType.Phase
                    && e.SubType != RunSetupModel.BackstoryKind) // 시작 관계는 시작 상태지 그 장에 일어난 일이 아니다
                .Select(e => (e, score: Score(world, e, b)))
                .OrderByDescending(x => x.score).ThenBy(x => x.e.Id.Value)
                .ToList();
            var picked = new List<Highlight>();
            var chained = new HashSet<EntryId>();
            var kinds = new HashSet<string>();
            var arcs = new HashSet<string>();
            foreach (var (e, score) in scored)
            {
                if (picked.Count >= b.Count) break;
                var ancestors = Ancestors(world, e, b.MaxDepth);
                if (chained.Contains(e.Id) || ancestors.Overlaps(picked.Select(p => p.Fact))) continue;
                if (!kinds.Add(e.SubType ?? "")) continue; // 같은 종류는 한 번만: 세 줄이 서로 다른 일을 말하게
                if (e.ArcId != null && !arcs.Add(e.ArcId)) continue; // 같은 줄기에서 하나만 (12.9)
                picked.Add(new Highlight
                {
                    Fact = e.Id, Face = Subject(world, e), Score = score,
                    Text = data.Strings.Get(e.TextKey ?? "", (e.TextArgs ?? Array.Empty<string>()).ToArray()),
                });
                chained.UnionWith(ancestors);
            }
            return picked.OrderBy(p => world.Log.Get(p.Fact).Tick).ToList(); // 보여 주기는 일어난 순서
        }

        /// <summary>
        /// 줄의 초상화 = 문장의 주어 (2026-12-01 플레이 점검): 문구의 첫 인자({0})와 이름이 같은 주민. 없으면 첫 주민.
        /// "엘라는 리엘에게 들은 말을 곱씹었다"에 리엘 얼굴이 붙던 것.
        /// </summary>
        public static CharacterId Subject(World world, LogEntry e)
        {
            string first = e.TextArgs != null && e.TextArgs.Count > 0 ? e.TextArgs[0] : null;
            if (first != null)
                foreach (var id in e.Actors)
                    if (world.Characters.Get(id)?.Name == first) return id;
            return e.Actors[0];
        }

        public static float Score(World world, LogEntry e, HighlightBalance b)
        {
            float score = e.Importance * b.Importance + Math.Min(b.MaxDepth, Depth(world, e, b.MaxDepth)) * b.Depth;
            if ((e.Flags & (LogFlags.Refusal | LogFlags.CounterTrait | LogFlags.Heroic)) != 0) score += b.Unexpected;
            if ((e.Flags & LogFlags.Underdog) != 0) score += b.Underdog;
            if ((e.Flags & LogFlags.PlayerDecision) != 0) score += b.Decision;
            if (e.ArcFinal) score += b.ArcFinal; // 줄기의 마지막 단계 (12.9)
            return score;
        }

        /// <summary>원인 사슬 깊이(가장 깊은 쪽, 최대 max).</summary>
        static int Depth(World world, LogEntry e, int max)
        {
            if (max <= 0 || e.Causes.Count == 0) return 0;
            int best = 0;
            foreach (var c in e.Causes)
            {
                var cause = world.Log.Get(c.Entry);
                if (cause != null) best = Math.Max(best, 1 + Depth(world, cause, max - 1));
            }
            return best;
        }

        static HashSet<EntryId> Ancestors(World world, LogEntry e, int max)
        {
            var set = new HashSet<EntryId>();
            var frontier = new List<LogEntry> { e };
            for (int d = 0; d < max && frontier.Count > 0; d++)
            {
                var nextFrontier = new List<LogEntry>();
                foreach (var f in frontier)
                    foreach (var c in f.Causes)
                        if (set.Add(c.Entry) && world.Log.Get(c.Entry) is LogEntry cause) nextFrontier.Add(cause);
                frontier = nextFrontier;
            }
            return set;
        }

        /// <summary>캠페인 띠: 장 칸(날 범위), 웨이브(치른 것은 결과), 오늘.</summary>
        public static Strip StripOf(World world, GameData data, CampaignDef campaign)
        {
            var strip = new Strip { Days = campaign.Days, Today = world.Clock.Day, Current = Chapters.Index(world, campaign) };
            int Day(int i)
            {
                if (i <= 0) return 1;
                if (i >= campaign.Chapters.Count) return campaign.Days + 1;
                var w = campaign.Waves.Find(x => x.Id == campaign.Chapters[i].AfterWave);
                return w == null ? campaign.Days + 1 : w.Day + 1; // 웨이브 다음 날부터 새 장 (표의 "날")
            }
            for (int i = 0; i < campaign.Chapters.Count; i++)
                strip.Chapters.Add((i, data.Strings.Get(campaign.ChapterKey(campaign.Chapters[i])), Day(i), Day(i + 1) - 1));

            // 결과 사실은 치른 순서대로 웨이브에 맞춘다
            var results = world.Log.Permanent.Where(e => e.SubType == "WaveDefended" || e.SubType == "WaveFallen").OrderBy(e => e.Id.Value).ToList();
            int r = 0;
            foreach (var w in world.Waves.OrderBy(w => w.Tick))
            {
                var mark = WaveMark.Ahead;
                if (w.Fought && r < results.Count) mark = results[r++].SubType == "WaveDefended" ? WaveMark.Defended : WaveMark.Fallen;
                strip.Waves.Add((w.Def.Day, mark));
            }
            return strip;
        }
    }
}
