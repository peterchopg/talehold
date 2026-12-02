using System.Collections.Generic;

namespace Talehold.Data
{
    // 직무 정의 (docs/spec/13-economy.md 13.4, 13.14). W3 2단계는 AI에 필요한 필드만 둔다.

    public static class JobKinds
    {
        public const string Livelihood = "livelihood";
        public const string Employed = "employed";
        public const string None = "none";

        public static readonly IReadOnlyList<string> All = new[] { Livelihood, Employed, None };
    }

    /// <summary>jobs.json 항목.</summary>
    public sealed class JobDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Kind { get; set; }
        /// <summary>작업장 시설 ID. 무직은 null.</summary>
        public string Workplace { get; set; }
        /// <summary>배치 화면을 열 때 미리 들어가 있는 방어 구역 (06 6.5). 없으면 배치하지 않는다.</summary>
        public string DefaultZone { get; set; }
        /// <summary>웨이브 전 정찰을 나간다 (정찰병, 06 6.4).</summary>
        public bool Scouting { get; set; }
        /// <summary>일하는 시간이 시설 공사 작업량이 된다 (인부, 16.6 단계 5).</summary>
        public bool Builds { get; set; }
        /// <summary>이 직무가 먼저 쓰는 침상 시설 (16.5 단계 8c: 병사·기사 → 병영). exec.jobBeds인 행동만 본다.</summary>
        public string Beds { get; set; }
        /// <summary>기본 일 (13.4, 23.6): 시설 없이 언제나 배치할 수 있다. 시작 직무의 일터가 없을 때 고르는 후보(목록 순).</summary>
        public bool Basic { get; set; }
        /// <summary>근무 시간의 일이 나르기다 (잡역, 13.4·20장). 나르기가 직무 행동이 되고, L1 직무(작업장에 서 있기)는 고르지 않는다.</summary>
        public bool Hauls { get; set; }
        public bool SearchesTimber { get; set; }
        /// <summary>주 기술 ID. 기술이 없는 직무(채집꾼, 무직)는 null.</summary>
        public string Skill { get; set; }
        /// <summary>생업 직무의 산출 (13.5). 고용 직무·무직은 null.</summary>
        public JobOutputDef Output { get; set; }
        /// <summary>고용 직무의 하루 급여 (13.4). 생업은 0.</summary>
        public int Wage { get; set; }
        /// <summary>일할 때 동작 (09 9.18.3). 없으면 대기.</summary>
        public string WorkMotion { get; set; }
        /// <summary>공사 현장에서 일할 때의 동작과 현장으로 가는 길의 동작 (09 9.18.3, 16.6 단계 9b). 없으면 workMotion·걷기.</summary>
        public string SiteMotion { get; set; }
        public string SiteMoveMotion { get; set; }
    }
}
