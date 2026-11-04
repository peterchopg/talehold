namespace Talehold.Sim.Core
{
    /// <summary>
    /// 시뮬레이션 전체 상태의 루트. View는 이 객체를 읽기만 하고, 변경은 Command로 전달한다.
    /// </summary>
    public sealed class World
    {
        public SimClock Clock { get; }
        public Rng Rng { get; }

        public World(ulong seed, long startTick = 0)
        {
            Rng = new Rng(seed);
            Clock = new SimClock(startTick);
        }

        /// <summary>게임 1분 진행.</summary>
        public void Tick()
        {
            Clock.Advance();
        }
    }
}
