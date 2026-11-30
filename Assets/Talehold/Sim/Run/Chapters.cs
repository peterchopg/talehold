using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;

namespace Talehold.Sim.Run
{
    /// <summary>
    /// 장 (22.8): 90일을 웨이브마다 나눈 이름표. 새 규칙이 아니라 웨이브 일정에 붙인 이름이다.
    /// 지금 장 = afterWave가 끝난 마지막 장. 끝났다 = 치렀고(Fought) 지금 그 웨이브의 전투·보고서 중이 아니다.
    /// 그래서 보고서를 확인하는 순간 장이 바뀐다.
    /// </summary>
    public static class Chapters
    {
        /// <summary>지금 장 번호(0부터). 장이 없는 캠페인이면 −1.</summary>
        public static int Index(World world, CampaignDef campaign) =>
            campaign == null ? -1 : Index(campaign, world.Waves, world.Run.Phase);

        public static int Index(CampaignDef campaign, IEnumerable<WavePlan> waves, RunPhase phase)
        {
            if (campaign.Chapters.Count == 0) return -1;
            var fought = waves.Where(w => w.Fought).OrderBy(w => w.Tick).ToList();
            if (fought.Count > 0 && (phase == RunPhase.Battle || phase == RunPhase.BattleResult))
                fought.RemoveAt(fought.Count - 1); // 지금 치르는 웨이브는 보고서를 확인해야 끝난다
            var done = new HashSet<string>(fought.Select(w => w.Def.Id));
            int index = 0;
            for (int i = 1; i < campaign.Chapters.Count; i++)
                if (done.Contains(campaign.Chapters[i].AfterWave)) index = i;
            return index;
        }
    }
}
