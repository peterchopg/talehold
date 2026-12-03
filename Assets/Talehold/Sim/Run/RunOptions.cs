namespace Talehold.Sim.Run
{
    /// <summary>런을 만들 때 정하는 옵션. 런 도중에는 바뀌지 않는다.</summary>
    public sealed class RunOptions
    {
        /// <summary>튜토리얼 가이드 사건 (07 7.13 구현 규칙). Sim 기본값은 꺼짐.</summary>
        public bool Tutorial { get; set; }

        public bool PreviewAllResidents { get; set; }

        public bool GenerateOldGrowth { get; set; }

        public string TerrainId { get; set; }

        internal Talehold.Data.OldGrowthLayoutDef SavedOldGrowth { get; set; }

        internal Talehold.Data.RegionalTerrainLayoutDef SavedTerrain { get; set; }

        /// <summary>0보다 크면 빠른 시험 장면: 농사 작업 시간을 이 틱 수로 고정하고 넉넉한 시작 물자를 준다 (13.5.1).</summary>
        public int TestWorkTicks { get; set; }

        /// <summary>런 준비의 다시 뽑기: 카드 번호 순서 (22.6). 없으면 뽑은 그대로.</summary>
        public System.Collections.Generic.IReadOnlyList<int> Rerolls { get; set; }

        /// <summary>시험용: 처음부터 Lv1로 둘 시설 ID (23.4 시작 상태보다 더). 저장하지 않는다. 게임은 쓰지 않는다.</summary>
        public System.Collections.Generic.IReadOnlyList<string> PrebuiltFacilities { get; set; }

        /// <summary>영주 이름 (14.4, 22.5). 규칙에는 쓰지 않고 저장·표시만.</summary>
        public string LordName { get; set; }
    }
}
