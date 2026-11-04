namespace Talehold.Sim.Core
{
    /// <summary>
    /// 생활 시뮬레이션 시계. 1틱 = 게임 1분, 하루 1440틱. (docs/spec/08-tech-architecture.md 8.4)
    /// 틱 0은 1일 00:00이다.
    /// </summary>
    public sealed class SimClock
    {
        public const int MinutesPerHour = 60;
        public const int MinutesPerDay = 24 * MinutesPerHour;

        public long Tick { get; private set; }

        public SimClock(long startTick = 0)
        {
            Tick = startTick;
        }

        /// <summary>1부터 시작하는 날짜.</summary>
        public int Day => (int)(Tick / MinutesPerDay) + 1;

        public int MinuteOfDay => (int)(Tick % MinutesPerDay);

        public int Hour => MinuteOfDay / MinutesPerHour;

        public int Minute => MinuteOfDay % MinutesPerHour;

        public void Advance() => Tick++;

        public override string ToString() => $"{Day}일 {Hour:00}:{Minute:00}";
    }
}
