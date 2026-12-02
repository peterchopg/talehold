using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.View.Front
{
    /// <summary>
    /// 연대기 책 1차 (07 7.10, 22.10 구현 규칙 단계 9). 순수 C#: 로그와 세계로 쪽 목록을 만든다. 같은 로그 → 같은 책.
    /// 줄기 장·삽화·내보내기·보관소는 다음 작업.
    /// </summary>
    public static class ChronicleBook
    {
        public sealed class Page
        {
            public string Title;
            public List<(string Text, CharacterId? Face)> Lines = new List<(string, CharacterId?)>();
            /// <summary>삽화 칸에 둘 배역 (07 7.10 구현 규칙): 이야기·큰 일 쪽만, 2~3명.</summary>
            public List<CharacterId> Cast = new List<CharacterId>();
        }

        /// <summary>
        /// 이야기들 (07 7.10 구현 규칙): 줄기마다 한 장, 줄기가 없으면 두 사람의 사연(스토리렛·상호작용, 중요도 2 이상, 3개 이상)을 쌍별로.
        /// 많은 순 최대 ChronicleStories장, 장마다 일어난 순 최대 ChronicleStoryLines줄.
        /// </summary>
        public static List<Page> Stories(World world, GameData data)
        {
            var s = data.Strings;
            var b = data.Balance.Front;
            var facts = world.Log.Permanent.Where(e => e.TextKey != null && e.Importance >= 2).ToList();
            var groups = new List<(string key, List<LogEntry> facts)>();
            foreach (var arc in facts.Where(e => e.ArcId != null).GroupBy(e => e.ArcId).OrderBy(g => g.Key, System.StringComparer.Ordinal))
                groups.Add(("arc:" + arc.Key, arc.OrderBy(e => e.ArcStep).ThenBy(e => e.Id.Value).ToList()));
            var pairs = facts.Where(e => e.ArcId == null && e.Actors.Count == 2 && (e.Type == LogType.Storylet || e.Type == LogType.Interaction))
                .GroupBy(e => e.Actors[0].Value < e.Actors[1].Value ? (e.Actors[0].Value, e.Actors[1].Value) : (e.Actors[1].Value, e.Actors[0].Value))
                .Where(g => g.Count() >= 3)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Item1).ThenBy(g => g.Key.Item2);
            foreach (var g in pairs) groups.Add(("pair", g.OrderBy(e => e.Id.Value).ToList()));

            var pages = new List<Page>();
            foreach (var (_, list) in groups.Take(b.ChronicleStories))
            {
                var cast = list.SelectMany(e => e.Actors).Distinct().Take(3).ToList();
                var names = cast.Select(id => world.Characters.Get(id)?.Name ?? "-").ToList();
                string who = names.Count >= 3 ? s.Get("chronicle.story.cast3", names[0], names[1], names[2])
                    : names.Count == 2 ? s.Get("chronicle.story.cast2", names[0], names[1]) : names.FirstOrDefault() ?? "-";
                var page = new Page { Title = s.Get("chronicle.story.title", who), Cast = cast };
                // 연달아 같은 문장은 한 줄로 접는다 (17.14 인생 기록과 같은 규칙): "… (3번)"
                var folded = new List<(string text, int count)>();
                foreach (var e in list)
                {
                    string text = s.Get(e.TextKey, (e.TextArgs ?? new string[0]).ToArray());
                    if (folded.Count > 0 && folded[folded.Count - 1].text == text) folded[folded.Count - 1] = (text, folded[folded.Count - 1].count + 1);
                    else folded.Add((text, 1));
                }
                foreach (var (text, count) in folded.Take(b.ChronicleStoryLines))
                    page.Lines.Add((count > 1 ? s.Get("chronicle.story.repeat", text, count.ToString()) : text, null));
                pages.Add(page);
            }
            return pages;
        }

        /// <summary>함락으로 끝났나: 단계 사실에 Fallen이 있으면.</summary>
        public static bool Fallen(World world) =>
            world.Log.Permanent.Concat(world.Log.Volatile).Any(e => e.Type == LogType.Phase && e.SubType == nameof(RunPhase.Fallen));

        public static string Fortress(World world, GameData data) => RunSetupModel.FortressName(data, world.Setup?.LordName);

        public static int ResultDays(World world, bool fallen) => fallen ? world.Clock.Day : world.Clock.Day - 1;

        /// <summary>결말 한 줄: "덴마 스트롱홀드는 23일째 무너졌다" / "…20일을 버텨 냈다".</summary>
        public static string Result(World world, GameData data)
        {
            bool fallen = Fallen(world);
            return data.Strings.Get(fallen ? "chronicle.result.fallen" : "chronicle.result.survived",
                Fortress(world, data), ResultDays(world, fallen).ToString());
        }

        /// <summary>엔딩 판정 (02 2.7): 함락이 아니고 캠페인에 엔딩이 있으면.</summary>
        public static EndingJudge.Result Ending(World world, GameData data)
        {
            if (Fallen(world)) return null;
            var campaign = string.IsNullOrEmpty(world.Setup?.Campaign) ? null : data.Campaign(world.Setup.Campaign);
            return world.Run.FinalBattleDone ? EndingJudge.Judge(world, data, campaign) : null; // 엔딩은 최종전 승리 뒤에만
        }

        /// <summary>끝까지 지킨 자리 (02 2.7): 마지막 전투에서 쓰러지지 않은 주민을 구역별로. "성문: 가론, 브론". 전투가 없으면 빈 목록.</summary>
        public static List<string> HeldPlaces(World world, GameData data)
        {
            var battle = world.Battle;
            if (battle == null) return new List<string>();
            return battle.Units.Where(u => u.Character != null && u.Zone != null && !u.Down)
                .GroupBy(u => u.Zone).OrderBy(g => g.Key, System.StringComparer.Ordinal)
                .Select(g => data.Strings.Get("chronicle.held.zone", data.Strings.Get("place." + g.Key),
                    string.Join(", ", g.OrderBy(u => u.Character.Id.Value).Select(u => u.Character.Name))))
                .ToList();
        }

        /// <summary>떠난 사람과 이유 (02 2.7): Deserted 주민마다, 이유 = 그 사람의 Deserted 사실의 첫 원인 문장.</summary>
        public static List<(CharacterId Id, string Line)> Fled(World world, GameData data)
        {
            var s = data.Strings;
            var lines = new List<(CharacterId, string)>();
            foreach (var c in world.Characters.All.Where(c => c.Status == CharacterStatus.Deserted).OrderBy(c => c.Id.Value))
            {
                var fact = world.Log.Permanent.LastOrDefault(e => e.SubType == Talehold.Sim.AI.Desertion.Kind && e.Actors.Count > 0 && e.Actors[0] == c.Id);
                var cause = fact == null || fact.Causes.Count == 0 ? null : world.Log.Get(fact.Causes[0].Entry);
                string why = cause?.TextKey == null ? null : s.Get(cause.TextKey, (cause.TextArgs ?? new string[0]).ToArray());
                lines.Add((c.Id, why == null ? s.Get("chronicle.fled.plain", c.Name) : s.Get("chronicle.fled.line", c.Name, why)));
            }
            return lines;
        }

        public static List<Character> Survivors(World world) =>
            world.Characters.All.Where(c => c.Status == CharacterStatus.Active).OrderBy(c => c.Id.Value).ToList();

        public static List<Page> Build(World world, GameData data)
        {
            var s = data.Strings;
            var pages = new List<Page>();
            var campaign = string.IsNullOrEmpty(world.Setup?.Campaign) ? null : data.Campaign(world.Setup.Campaign);

            // 표지
            var cover = new Page { Title = s.Get("chronicle.cover.title", Fortress(world, data)) };
            string lord = string.IsNullOrEmpty(world.Setup?.LordName) ? RunSetupModel.DefaultLordName(data) : world.Setup.LordName;
            cover.Lines.Add((s.Get("chronicle.cover.lord", lord), null));
            cover.Lines.Add((Result(world, data), null));
            var ending = Ending(world, data);
            var endingCampaign = ending == null ? null : data.Campaign(world.Setup.Campaign);
            if (ending != null) cover.Lines.Add((s.Get("chronicle.ending", s.Get(endingCampaign.EndingKey(ending.Ending) + ".name")), null));
            cover.Lines.Add((s.Get("chronicle.cover.seed", (world.Setup?.Seed ?? world.Rng.Seed).ToString()), null));
            pages.Add(cover);

            // 장들
            var chapters = new List<(string title, long from, long to)>();
            int reached = Chapters.Index(world, campaign);
            if (reached < 0) chapters.Add((s.Get("chronicle.whole"), 0, long.MaxValue));
            else
                for (int i = 0; i <= reached; i++)
                {
                    var (from, to) = ChapterModel.Range(world, campaign, i);
                    chapters.Add((ChapterModel.Title(data, campaign, i), from, to));
                }
            var stories = Stories(world, data);
            var toc = new Page { Title = s.Get("chronicle.toc") };
            foreach (var st in stories) toc.Lines.Add((st.Title, null));
            foreach (var ch in chapters) toc.Lines.Add((ch.title, null));
            toc.Lines.Add((s.Get("chronicle.people"), null));
            toc.Lines.Add((s.Get("chronicle.last"), null));
            pages.Add(toc);
            pages.AddRange(stories);

            foreach (var ch in chapters)
            {
                var page = new Page { Title = ch.title };
                var picked = ChapterModel.Highlights(world, data, ch.from, ch.to);
                if (picked.Count == 0) page.Lines.Add((s.Get("chronicle.chapter.none"), null));
                foreach (var h in picked) page.Lines.Add((h.Text, h.Face));
                page.Cast = picked.Where(h => h.Face.HasValue).Select(h => h.Face.Value).Distinct().Take(3).ToList(); // 삽화
                pages.Add(page);
            }

            // 사람들
            var people = new Page { Title = s.Get("chronicle.people") };
            foreach (var c in world.Characters.All.OrderBy(c => c.Id.Value))
            {
                string fate = s.Get("chronicle.fate." + c.Status);
                var closest = Closest(world, c);
                string line = closest == null ? s.Get("chronicle.person.alone", c.Name, fate) : s.Get("chronicle.person", c.Name, fate, closest.Name);
                var moment = Moment(world, data, c);
                if (moment != null) line += "\n" + s.Get("chronicle.moment", moment);
                people.Lines.Add((line, c.Id));
            }
            pages.Add(people);

            // 마지막 장
            var last = new Page { Title = s.Get("chronicle.last") };
            last.Lines.Add((Result(world, data), null));
            if (ending != null)
            {
                last.Lines.Add((s.Get("chronicle.ending", s.Get(endingCampaign.EndingKey(ending.Ending) + ".name")), null));
                last.Lines.Add((s.Get(endingCampaign.EndingKey(ending.Ending) + ".text"), null));
                foreach (var e in ending.Epilogues) last.Lines.Add((s.Get(endingCampaign.EndingKey(e) + ".epilogue"), null)); // 에필로그 문장
            }
            var survivors = Survivors(world);
            last.Lines.Add((survivors.Count == 0 ? s.Get("chronicle.survivors.none") : s.Get("chronicle.survivors", string.Join(", ", survivors.Select(c => c.Name))), null));
            if (Fallen(world)) // 함락 연대기를 엔딩만큼 (02 2.7)
            {
                var held = HeldPlaces(world, data);
                if (held.Count > 0) last.Lines.Add((s.Get("chronicle.held") + " — " + string.Join(" · ", held), null));
                foreach (var (id, line) in Fled(world, data)) last.Lines.Add((line, id));
            }
            pages.Add(last);
            return pages;
        }

        /// <summary>가장 가까웠던 사람: 이 사람이 가진 호감이 가장 큰 상대, 같으면 ID 순. 호감이 0 이하면 없음.</summary>
        static Character Closest(World world, Character c)
        {
            var best = world.Relations.All.Where(r => r.From == c.Id && r.Affinity.Value > 0)
                .OrderByDescending(r => r.Affinity.Value).ThenBy(r => r.To.Value).FirstOrDefault();
            return best == null ? null : world.Characters.Get(best.To);
        }

        /// <summary>결정적 순간: 이 사람이 걸린 영구 사실 가운데 하이라이트 점수 최고(같으면 먼저 일어난 것). 시작 관계·단계 사실은 뺀다.</summary>
        static string Moment(World world, GameData data, Character c)
        {
            var b = data.Balance.Front.Highlight;
            var best = world.Log.Permanent
                .Where(e => e.Actors.Contains(c.Id) && e.Type != LogType.Phase && e.SubType != RunSetupModel.BackstoryKind && e.TextKey != null)
                .Select(e => (e, score: ChapterModel.Score(world, e, b)))
                .OrderByDescending(x => x.score).ThenBy(x => x.e.Id.Value).Select(x => x.e).FirstOrDefault();
            return best == null ? null : data.Strings.Get(best.TextKey, (best.TextArgs ?? new string[0]).ToArray());
        }
    }
}
