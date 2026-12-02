using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Talehold.Sim.Run;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;

namespace Talehold.View.Fortress
{
    /// <summary>시설 보드 한 줄 (16.11 구현 규칙 단계 9a).</summary>
    public sealed class FacilityRow
    {
        public FacilityDef Def { get; set; }
        public int Level { get; set; }
        public int MaxLevel { get; set; }
        /// <summary>공사 중이면 목표 레벨, 아니면 null.</summary>
        public int? Building { get; set; }
        /// <summary>공사 진행 0~100.</summary>
        public int Progress { get; set; }
        public string WorkSummary { get; set; }
        /// <summary>보낼 명령: 레벨 0이면 짓기, 아니면 강화. 최고 레벨·수요 성장만이면 null.</summary>
        public bool? Build { get; set; }
        /// <summary>다음 레벨 비용. 없으면 null.</summary>
        public FacilityCostDef NextCost { get; set; }
        /// <summary>지금 명령을 받을 수 없는 사유(문자열 키). 받을 수 있으면 null.</summary>
        public string Blocked { get; set; }
        public bool SiteObstructed { get; set; }
    }

    /// <summary>
    /// 시설 보드 모델 (16.11 구현 규칙 단계 9a, 07 7.5 요새 현황의 건설·강화). 순수 C#이고 Sim 상태는 읽기만 한다.
    /// 거절 사유는 Sim의 명령 검사(FacilityOrders.Check)를 그대로 쓴다.
    /// </summary>
    public static class FacilityBoardModel
    {
        public static (int Warehouse, int Market) MaterialStock(World world) =>
            (world.Economy?.Stockpile.Material ?? 0, world.Economy?.Market.Stock(ItemIds.Material) ?? 0);

        public static (int Quantity, long Price, string Blocked) MaterialPurchase(World world, int required)
        {
            var (warehouse, market) = MaterialStock(world);
            int shortage = required - warehouse;
            if (shortage <= 0) return (0, 0, null);
            if (market < shortage) return (0, 0, "facilities.material_market_short");
            string blocked = StockpileOrders.Check(world, ItemIds.Material, shortage);
            if (blocked != null) return (0, 0, blocked);
            long price = (long)shortage * world.Economy.Price(world, ItemIds.Material);
            return price <= world.Economy.Treasury.Balance
                ? (shortage, price, null)
                : (0, 0, "err.no_silver");
        }

        /// <summary>facilities.json 순서. 지어진 시설이 먼저, 그다음 빈 부지.</summary>
        public static List<FacilityRow> Rows(World world, GameData data = null)
        {
            var facilities = world.Map?.Facilities;
            if (facilities == null) return new List<FacilityRow>();
            return facilities.All
                .Select((e, i) => (e, i))
                .OrderBy(p => p.e.Level >= 1 ? 0 : 1).ThenBy(p => p.i)
                .Select(p => Row(world, p.e, data)).ToList();
        }

        static FacilityRow Row(World world, FacilityLevels.Entry e, GameData data)
        {
            var row = new FacilityRow { Def = e.Def, Level = e.Level, MaxLevel = e.Def.Levels.Count };
            var site = world.Map.Facilities.Pending(e.Def.Id);
            if (site != null)
            {
                row.Building = site.TargetLevel;
                if (data != null) row.WorkSummary = WorkSummary(world, data, site);
                row.Progress = site.RequiredMinutes <= 0 ? 100 : (int)System.Math.Min(100f, site.WorkMinutes * 100f / site.RequiredMinutes);
            }
            var next = e.Def.Level(e.Level + 1);
            if (next != null && e.Def.Growth != FacilityGrowths.Demand)
            {
                row.Build = e.Level == 0;
                row.NextCost = next.Cost;
                row.Blocked = FacilityOrders.Check(world, e.Def.Id, row.Build.Value);
                row.SiteObstructed = site == null && (row.Blocked == ConstructionSite.PlacementError ||
                    (row.Blocked != null && ConstructionSite.Obstructed(world.Map, e, e.Level + 1)));
            }
            return row;
        }

        static string WorkSummary(World world, GameData data, FacilityLevels.Construction site)
        {
            var strings = data.Strings;
            var (workers, rate) = FacilityConstructionSystem.WorkRate(world, data, site);
            bool testSpeed = world.Options.TestWorkTicks > 0;
            string work = strings.Get("facilities.work_amount",
                site.WorkMinutes.ToString("0.#", CultureInfo.InvariantCulture), site.RequiredMinutes.ToString());
            string status;
            if (world.Map.Facilities.Queue[0] != site)
                status = strings.Get("facilities.work_queued");
            else if (world.Run.Phase != RunPhase.Life)
                status = strings.Get("facilities.work_phase");
            else if (!testSpeed && site.WaitingMaterial)
                status = strings.Get("facilities.work_material", site.MaterialDelivered.ToString(), site.MaterialNeeded.ToString());
            else if (rate <= 0f)
                status = strings.Get("facilities.work_no_workers");
            else
            {
                status = testSpeed ? strings.Get("facilities.work_test_speed") : strings.Get("facilities.work_speed",
                    workers.ToString(), (rate * SimClock.MinutesPerHour).ToString("0.#", CultureInfo.InvariantCulture));
                if (!testSpeed && site.MaterialDelivered < site.MaterialNeeded)
                    status += " · " + strings.Get("facilities.work_material_incoming", site.MaterialDelivered.ToString(), site.MaterialNeeded.ToString());
                else
                {
                    double minutes = System.Math.Max(0d, System.Math.Ceiling((site.RequiredMinutes - site.WorkMinutes) / (double)rate));
                    double hours = System.Math.Floor(minutes / SimClock.MinutesPerHour);
                    string time = hours > 0
                        ? strings.Get("facilities.work_hours_minutes", hours.ToString("0"), (minutes % SimClock.MinutesPerHour).ToString("0"))
                        : strings.Get("facilities.work_minutes", minutes.ToString("0"));
                    status += " · " + strings.Get("facilities.work_eta", time);
                }
            }
            return work + "\n" + status;
        }

        /// <summary>
        /// 자리 고르기의 이웃 (23.3 화면): rect에 놓으면 이웃이 될 지어진 시설 ID(목록 순). 자기 자신은 뺀다.
        /// 거리 규칙은 수동 상호작용과 같다(05 5.4, facilities.neighborDistance).
        /// </summary>
        public static List<string> NeighborsAt(World world, GameData data, string facility, int[] rect)
        {
            var list = new List<string>();
            if (world.Map == null || rect == null || rect.Length != 4) return list;
            foreach (var e in world.Map.Facilities.All)
            {
                if (e.Def.Id == facility) continue;
                var shape = Talehold.Sim.Social.PassiveInteractionSystem.ShapeOf(world, e.Def.Id);
                if (shape != null && Talehold.Sim.Social.PassiveInteractionSystem.RectGap(rect, shape) <= data.Balance.Facilities.NeighborDistance)
                    list.Add(e.Def.Id);
            }
            return list;
        }

        /// <summary>잠긴 시설의 열림 조건 한 줄 (23.5 "조건은 보인다"). 조건이 없으면 null.</summary>
        public static string UnlockText(GameData data, FacilityDef def)
        {
            if (def.Unlock.Count == 0) return null;
            var s = data.Strings;
            var parts = new List<string>();
            foreach (var u in def.Unlock)
            {
                string skill = u.Skill == null ? null : data.Skills.Find(k => k.Id == u.Skill)?.Name ?? u.Skill;
                switch (u.Type)
                {
                    case UnlockTypes.Interest:
                        parts.Add(s.Get(u.Min >= 2 ? "facility.unlock.passion" : "facility.unlock.interest", skill, u.Count.ToString()));
                        break;
                    case UnlockTypes.Skill:
                        parts.Add(s.Get("facility.unlock.skill", skill, ((int)u.Min).ToString(), u.Count.ToString()));
                        break;
                    case UnlockTypes.Fact:
                        string kind = u.FactKinds.FirstOrDefault();
                        string key = "facility.unlock.fact." + kind;
                        parts.Add(s.Get("facility.unlock.fact", s.Has(key) ? s.Get(key) : kind, u.Count.ToString()));
                        break;
                    case UnlockTypes.Metric:
                        string mkey = "facility.unlock.metric." + u.Metric;
                        parts.Add(s.Get("facility.unlock.metric", s.Has(mkey) ? s.Get(mkey) : u.Metric, ((int)u.Min).ToString(), u.Days.ToString()));
                        break;
                }
            }
            return s.Get("facility.unlock.any", string.Join(" · ", parts));
        }

        /// <summary>판을 다시 지을지 정하는 열쇠.</summary>
        public static string Signature(IReadOnlyList<FacilityRow> rows, string status) =>
            string.Join(";", rows.Select(r => r.Def.Id + "=" + r.Level + "/" + (r.Building?.ToString() ?? "-") + "/" + r.Progress + "/" + (r.Blocked ?? "ok") + "/" + r.SiteObstructed + "/" + r.WorkSummary))
            + "|" + status;
    }
}
