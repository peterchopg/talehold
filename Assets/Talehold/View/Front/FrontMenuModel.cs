using System.Linq;
using Talehold.Data;


namespace Talehold.View.Front
{
    /// <summary>메인 메뉴 문구 (22.3). 순수 C#: 저장 파일과 데이터만 읽는다.</summary>
    public static class FrontMenuModel
    {
        /// <summary>날짜로 어림한 장 번호(0부터): 그 날짜 전에 있던 웨이브를 끝난 것으로 본다. 장이 없으면 −1.</summary>
        public static int ChapterByDay(CampaignDef campaign, int day)
        {
            if (campaign == null || campaign.Chapters.Count == 0) return -1;
            int index = 0;
            for (int i = 1; i < campaign.Chapters.Count; i++)
            {
                var wave = campaign.Waves.Find(w => w.Id == campaign.Chapters[i].AfterWave);
                if (wave != null && wave.Day < day) index = i;
            }
            return index;
        }

        /// <summary>저장을 이 데이터로 이어할 수 있나 (08 8.8: 버전·데이터 해시). 안 되면 이유 문구 키.</summary>
        public static string Incompatible(GameData data, SaveData save) =>
            save.Version != Talehold.Sim.Save.SaveBuilder.Version ? "front.continue.stale.version"
            : save.DataHash != data.ContentHashHex ? "front.continue.stale.data" : null;

        /// <summary>이어하기 아래 한 줄: "스트롱홀드 · 1장 부임 · 5일 · 다음 웨이브 D-2".</summary>
        public static string ContinueLine(GameData data, SaveData save)
        {
            var s = data.Strings;
            string fortress = RunSetupModel.FortressName(data, save.LordName);
            var campaign = string.IsNullOrEmpty(save.Campaign) ? null : data.Campaign(save.Campaign);
            // 저장에 적힌 장·다음 웨이브가 있으면 그것(22.3), 없으면(이전 저장) 날짜로 어림한다
            int chapter = campaign == null ? -1 : save.Chapter >= 0 && save.Chapter < campaign.Chapters.Count ? save.Chapter : ChapterByDay(campaign, save.Day);
            if (chapter < 0) return s.Get("front.continue.line.plain", fortress, save.Day.ToString());
            string title = s.Get(campaign.ChapterKey(campaign.Chapters[chapter]));
            int nextDay = save.NextWaveDay > 0 ? save.NextWaveDay
                : campaign.Waves.Where(w => w.Day >= save.Day).OrderBy(w => w.Day).ThenBy(w => w.Hour).Select(w => w.Day).FirstOrDefault();
            return nextDay <= 0
                ? s.Get("front.continue.line.nowave", fortress, (chapter + 1).ToString(), title, save.Day.ToString())
                : s.Get("front.continue.line", fortress, (chapter + 1).ToString(), title, save.Day.ToString(), (nextDay - save.Day).ToString());
        }
    }
}
