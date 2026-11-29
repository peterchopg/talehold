namespace Talehold.Sim.Run
{
    /// <summary>런을 만들 때 정하는 옵션. 런 도중에는 바뀌지 않는다.</summary>
    public sealed class RunOptions
    {
        /// <summary>튜토리얼 가이드 사건 (07 7.13 구현 규칙). Sim 기본값은 꺼짐.</summary>
        public bool Tutorial { get; set; }

        public bool PreviewAllResidents { get; set; }

        /// <summary>0보다 크면 빠른 시험 장면: 농사 작업 시간을 이 틱 수로 고정하고 넉넉한 시작 물자를 준다 (13.5.1).</summary>
        public int TestWorkTicks { get; set; }
    }
}
