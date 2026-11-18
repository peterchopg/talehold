using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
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
        /// <summary>facilities.json 순서. 지어진 시설이 먼저, 그다음 빈 부지.</summary>
        public static List<FacilityRow> Rows(World world)
        {
            var facilities = world.Map?.Facilities;
            if (facilities == null) return new List<FacilityRow>();
            return facilities.All
                .Select((e, i) => (e, i))
                .OrderBy(p => p.e.Level >= 1 ? 0 : 1).ThenBy(p => p.i)
                .Select(p => Row(world, p.e)).ToList();
        }

        static FacilityRow Row(World world, FacilityLevels.Entry e)
        {
            var row = new FacilityRow { Def = e.Def, Level = e.Level, MaxLevel = e.Def.Levels.Count };
            var site = world.Map.Facilities.Pending(e.Def.Id);
            if (site != null)
            {
                row.Building = site.TargetLevel;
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

        /// <summary>판을 다시 지을지 정하는 열쇠.</summary>
        public static string Signature(IReadOnlyList<FacilityRow> rows, string status) =>
            string.Join(";", rows.Select(r => r.Def.Id + "=" + r.Level + "/" + (r.Building?.ToString() ?? "-") + "/" + r.Progress + "/" + (r.Blocked ?? "ok") + "/" + r.SiteObstructed))
            + "|" + status;
    }
}
