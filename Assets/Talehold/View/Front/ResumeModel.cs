using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Info;

namespace Talehold.View.Front
{
    /// <summary>지난 이야기 카드 (22.9). 순수 C#: 이어한 세계를 읽기만 한다.</summary>
    public static class ResumeModel
    {
        public sealed class Card
        {
            public string Title;
            public List<ChapterModel.Highlight> Recent = new List<ChapterModel.Highlight>();
            public string Next;
            public List<(CharacterId Id, string Line)> Worried = new List<(CharacterId, string)>();
        }

        public static Card For(World world, GameData data)
        {
            var s = data.Strings;
            var campaign = string.IsNullOrEmpty(world.Setup?.Campaign) ? null : data.Campaign(world.Setup.Campaign);
            string fortress = RunSetupModel.FortressName(data, world.Setup?.LordName);
            int chapter = Chapters.Index(world, campaign);
            int day = world.Clock.Day;
            var card = new Card
            {
                Title = chapter < 0
                    ? s.Get("resume.title.plain", fortress, day.ToString())
                    : s.Get("resume.title", fortress, (chapter + 1).ToString(), s.Get(campaign.ChapterKey(campaign.Chapters[chapter])), day.ToString()),
            };
            long now = world.Clock.Tick;
            long from = now - (long)data.Balance.Front.ResumeDays * SimClock.MinutesPerDay;
            card.Recent = ChapterModel.Highlights(world, data, from, now);
            if (chapter >= 0) card.Next = ChapterModel.NextLine(world, data, campaign, chapter);
            card.Worried = Worried(world, data, data.Balance.Front.ResumeWorried);
            return card;
        }

        /// <summary>마음에 걸리는 주민: 고민 줄이 있는 사람 가운데 스트레스 + 가장 큰 고민 값 순, 같으면 ID 순.</summary>
        public static List<(CharacterId Id, string Line)> Worried(World world, GameData data, int count)
        {
            var rows = new List<(Character c, float score, string concern)>();
            foreach (var c in world.Characters.All.Where(c => c.Status == CharacterStatus.Active))
            {
                var info = ResidentInfo.Build(world, data, c.Id);
                if (info == null || info.Concerns.Count == 0) continue;
                var top = info.Concerns.OrderByDescending(x => x.value).First();
                rows.Add((c, c.Stress + top.value, top.label));
            }
            return rows.OrderByDescending(r => r.score).ThenBy(r => r.c.Id.Value).Take(count)
                .Select(r => (r.c.Id, data.Strings.Get("resume.worried", r.c.Name, ((int)r.c.Stress).ToString(), r.concern))).ToList();
        }
    }
}
