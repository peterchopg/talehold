namespace Talehold.Sim.Run
{
    /// <summary>런을 만들 때 정하는 옵션. 런 도중에는 바뀌지 않는다.</summary>
    public sealed class RunOptions
    {
        /// <summary>튜토리얼 가이드 사건 (07 7.13 구현 규칙). Sim 기본값은 꺼짐.</summary>
        public bool Tutorial { get; set; }

        /// <summary>When positive, use a fixed work duration and ample starting supplies in the test scene.</summary>
        public int TestWorkTicks { get; set; }
    }
}
