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
        }

        /// <summary>함락으로 끝났나: 단계 사실에 Fallen이 있으면.</summary>
        public static bool Fallen(World world) =>
            world.Log.Permanent.Concat(world.Log.Volatile).Any(e => e.Type == LogType.Phase && e.SubType == nameof(RunPhase.Fallen));

        public static string Fortress(World world, GameData data) => RunSetupModel.FortressName(data, world.Setup?.LordName);

        /// <summary>결말 한 줄: "덴마 스트롱홀드는 23일째 무너졌다" / "…20일을 버텨 냈다".</summary>
        public static string Result(World world, GameData data) =>
            data.Strings.Get(Fallen(world) ? "chronicle.result.fallen" : "chronicle.result.survived", Fortress(world, data), world.Clock.Day.ToString());

        /// <summary>엔딩 판정 (02 2.7): 함락이 아니고 캠페인에 엔딩이 있으면.</summary>
        public static EndingJudge.Result Ending(World world, GameData data)
        {
            if (Fallen(world)) return null;
            var campaign = string.IsNullOrEmpty(world.Setup?.Campaign) ? null : data.Campaign(world.Setup.Campaign);
            return world.Run.FinalBattleDone ? EndingJudge.Judge(world, data, campaign) : null; // 엔딩은 최종전 승리 뒤에만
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
            var toc = new Page { Title = s.Get("chronicle.toc") };
            foreach (var ch in chapters) toc.Lines.Add((ch.title, null));
            toc.Lines.Add((s.Get("chronicle.people"), null));
            toc.Lines.Add((s.Get("chronicle.last"), null));
            pages.Add(toc);

            foreach (var ch in chapters)
            {
                var page = new Page { Title = ch.title };
                var picked = ChapterModel.Highlights(world, data, ch.from, ch.to);
                if (picked.Count == 0) page.Lines.Add((s.Get("chronicle.chapter.none"), null));
                foreach (var h in picked) page.Lines.Add((h.Text, h.Face));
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
