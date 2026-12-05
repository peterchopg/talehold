using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Fortress
{
    /// <summary>
    /// 수요 성장 (16.7 구현 규칙 단계 7): 매일 00:00 전날의 지표로 붐빈 날·한산한 날을 세고,
    /// 연속 일수가 차면 한 단계 커지거나 줄어든다. 시설 ID로 나누지 않고 demand.metric으로 나눈다.
    /// </summary>
    public sealed class FacilityDemandSystem
    {
        readonly GameData _data;

        public FacilityDemandSystem(GameData data) => _data = data;

        public void Run(World world)
        {
            var facilities = world.Map?.Facilities;
            if (facilities == null) return;
            facilities.CloseSalesDay(world.Economy?.SalesTotal ?? 0);
            bool life = world.Run.Phase == RunPhase.Life;

            foreach (var e in facilities.All)
            {
                int turnedAway = e.TurnedAwayToday.Count;
                e.TurnedAwayToday.Clear();
                var d = e.Def.Demand;
                if (d == null || !facilities.IsOperating(e.Def.Id) || !life) continue;

                float metric = d.Metric == FacilityMetrics.MarketSales ? facilities.MarketSales7
                    : d.Metric == FacilityMetrics.Stressed ? Stressed(world)
                    : turnedAway;
                bool busy = e.Level - 1 < d.Grow.Count && metric >= d.Grow[e.Level - 1];
                bool quiet = !busy && d.ShrinkDays > 0 && e.Level > 1
                    && (d.ShrinkRatio.HasValue ? metric < d.ShrinkRatio.Value * d.Grow[e.Level - 2] : metric <= (d.ShrinkAtMost ?? 0f));
                string name = FacilityOrders.PlaceName(_data, e.Def.Id);
                string value = ((int)metric).ToString();
                long now = world.Clock.Tick;

                if (busy)
                {
                    e.QuietDays = 0; e.QuietFacts.Clear();
                    e.BusyDays++;
                    e.BusyFacts.Add(world.Log.Record(now, LogType.Economy, "FacilityBusy", 1, null, textKey: "log.facility.Busy", textArgs: new[] { name, value }).Id);
                    if (e.BusyDays >= d.GrowDays) Change(world, e, +1, e.BusyFacts, "FacilityGrew", "log.facility.Grew", name);
                }
                else if (quiet)
                {
                    e.BusyDays = 0; e.BusyFacts.Clear();
                    e.QuietDays++;
                    e.QuietFacts.Add(world.Log.Record(now, LogType.Economy, "FacilityQuiet", 1, null, textKey: "log.facility.Quiet", textArgs: new[] { name, value }).Id);
                    if (e.QuietDays >= d.ShrinkDays) Change(world, e, -1, e.QuietFacts, "FacilityShrank", "log.facility.Shrank", name);
                }
                else
                {
                    e.BusyDays = 0; e.BusyFacts.Clear();
                    e.QuietDays = 0; e.QuietFacts.Clear();
                }
            }
        }

        /// <summary>지금 스트레스가 기준 이상인 활동 중 주민 수.</summary>
        int Stressed(World world)
        {
            int n = 0;
            float at = _data.Balance.Facilities.StressedAt;
            foreach (var c in world.Characters.Present())
                if (c.Status == Characters.CharacterStatus.Active && c.Stress >= at) n++;
            return n;
        }

        void Change(World world, FacilityLevels.Entry e, int step, List<EntryId> streak, string subType, string textKey, string name)
        {
            long now = world.Clock.Tick;
            if (world.Map.Facilities.Pending(e.Def.Id) != null)
            {
                world.Log.Record(now, LogType.Economy, "FacilityGrowthBlocked", 1, null, textKey: "log.facility.GrowthBlocked", textArgs: name);
                return; // 연속 일수는 그대로: 공사가 끝나면 다시 본다
            }
            int target = e.Level + step;
            if (step > 0 && ConstructionSite.Obstructed(world.Map, e, target))
            {
                world.Log.Record(now, LogType.Economy, "FacilityGrowthBlocked", 1, null,
                    textKey: "log.facility.SiteObstructed", textArgs: name);
                e.BusyDays = 0;
                e.BusyFacts.Clear();
                return;
            }
            bool changed = e.Def.Level(target) != null && target >= 1;
            if (changed)
            {
                world.Map.Facilities.SetLevel(e, target);
                FacilityChange.Apply(world, _data);
                // 원인: 연속된 날 가운데 최근 것부터 저장 한도(12.8 maxCausesStored)만큼, 같은 비중.
                int take = System.Math.Min(streak.Count, _data.Balance.Log.MaxCausesStored);
                var causes = new List<CauseCandidate>();
                for (int i = streak.Count - take; i < streak.Count; i++) causes.Add(new CauseCandidate(streak[i], CauseKind.Trigger, 1f / take));
                var fact = world.Log.Record(now, LogType.Economy, subType, 2, null, causes, textKey: textKey, textArgs: new[] { name, target.ToString() });
                if (step > 0) e.LastChangeFact = fact.Id; // 함께 먹는 자리의 원인 (05 5.4)
            }
            e.BusyDays = 0; e.BusyFacts.Clear();
            e.QuietDays = 0; e.QuietFacts.Clear();
        }
    }
}
