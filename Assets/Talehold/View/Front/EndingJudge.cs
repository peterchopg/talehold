using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;

namespace Talehold.View.Front
{
    /// <summary>
    /// 엔딩 판정 (02 2.7 구현 규칙). 순수 C#: 최종전 승리 뒤 세계를 읽기만 한다.
    /// 위에서부터 처음 맞는 하나가 엔딩, 맞는 나머지는 에필로그.
    /// </summary>
    public static class EndingJudge
    {
        public sealed class Result
        {
            public EndingDef Ending;
            public List<EndingDef> Epilogues = new List<EndingDef>();
        }

        public static Result Judge(World world, GameData data, CampaignDef campaign)
        {
            if (campaign == null || campaign.Endings.Count == 0) return null;
            var matched = campaign.Endings.Where(e => Matches(world, data, e)).ToList();
            if (matched.Count == 0) return null;
            return new Result { Ending = matched[0], Epilogues = matched.Skip(1).ToList() };
        }

        public static bool Matches(World world, GameData data, EndingDef e) =>
            e.Any == null || e.Any.Count == 0 || e.Any.Any(c => Matches(world, data, c));

        public static bool Matches(World world, GameData data, EndingConditionDef c)
        {
            var survivors = world.Characters.All.Where(x => x.Status == CharacterStatus.Active).ToList();
            int everyone = world.Characters.All.Count;
            float survival = everyone == 0 ? 0f : survivors.Count / (float)everyone;

            if (c.Facts != null && c.Facts.Count > 0)
            {
                long after = (long)System.Math.Max(0, c.FactsAfterDay - 1) * SimClock.MinutesPerDay;
                if (!world.Log.Permanent.Any(f => f.Tick >= after && c.Facts.Contains(f.SubType))) return false;
            }
            if (c.LoyaltyBelow.HasValue)
            {
                if (survivors.Count == 0) return false;
                int low = survivors.Count(x => x.Loyalty < c.LoyaltyBelow.Value);
                if (low < c.LoyaltyBelowShare * survivors.Count) return false;
            }
            if (c.SurvivalBelow.HasValue && !(survival < c.SurvivalBelow.Value)) return false;
            if (c.SurvivalAtLeast.HasValue && !(survival >= c.SurvivalAtLeast.Value)) return false;
            if (c.LegendAlive && !survivors.Any(x => x.Fame >= data.Balance.Fame.Legend)) return false;
            if (c.AvgLoyaltyAtLeast.HasValue && (survivors.Count == 0 || survivors.Average(x => x.Loyalty) < c.AvgLoyaltyAtLeast.Value)) return false;
            return true;
        }
    }
}
