using System;

namespace Talehold.Sim.Core
{
    /// <summary>
    /// 용도별 난수 스트림. 한 시스템을 고쳐도 다른 시스템의 난수 흐름이 밀리지 않게 분리한다.
    /// (docs/spec/08-tech-architecture.md 8.5)
    /// </summary>
    public enum RngStream
    {
        AI = 0,
        Social = 1,
        Events = 2,
        Combat = 3,
        Generation = 4,
    }

    /// <summary>
    /// PCG32 (XSH RR). 런타임·플랫폼과 무관하게 같은 시드에서 같은 수열을 낸다.
    /// </summary>
    public sealed class Pcg32
    {
        const ulong Multiplier = 6364136223846793005UL;

        ulong _state;
        readonly ulong _increment;

        public Pcg32(ulong seed, ulong sequence)
        {
            _state = 0UL;
            _increment = (sequence << 1) | 1UL;
            NextUInt();
            _state = unchecked(_state + seed);
            NextUInt();
        }

        Pcg32(ulong state, ulong increment, bool _)
        {
            _state = state;
            _increment = increment;
        }

        /// <summary>저장용 내부 상태.</summary>
        public (ulong State, ulong Increment) Snapshot => (_state, _increment);

        public static Pcg32 FromSnapshot(ulong state, ulong increment) => new Pcg32(state, increment, true);

        public uint NextUInt()
        {
            ulong old = _state;
            _state = unchecked(old * Multiplier + _increment);
            uint xorShifted = (uint)(((old >> 18) ^ old) >> 27);
            int rot = (int)(old >> 59);
            return (xorShifted >> rot) | (xorShifted << ((-rot) & 31));
        }

        /// <summary>[0, bound) 범위의 편향 없는 정수.</summary>
        public int NextInt(int bound)
        {
            if (bound <= 0) throw new ArgumentOutOfRangeException(nameof(bound), bound, "bound must be positive");
            uint b = (uint)bound;
            uint threshold = unchecked(0u - b) % b;
            while (true)
            {
                uint r = NextUInt();
                if (r >= threshold) return (int)(r % b);
            }
        }

        /// <summary>[minInclusive, maxExclusive) 범위의 정수.</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) throw new ArgumentException("maxExclusive must be greater than minInclusive");
            return minInclusive + NextInt(maxExclusive - minInclusive);
        }

        /// <summary>[0, 1) 범위의 실수.</summary>
        public double NextDouble() => NextUInt() * (1.0 / 4294967296.0);

        /// <summary>확률 p(0~1)로 true.</summary>
        public bool Chance(double p) => NextDouble() < p;
    }

    /// <summary>
    /// 시뮬레이션의 모든 무작위는 이 클래스를 거친다. System.Random / UnityEngine.Random 직접 사용 금지.
    /// </summary>
    public sealed class Rng
    {
        static readonly int StreamCount = Enum.GetValues(typeof(RngStream)).Length;

        readonly Pcg32[] _streams;

        public ulong Seed { get; }

        public Rng(ulong seed)
        {
            Seed = seed;
            _streams = new Pcg32[StreamCount];
            for (int i = 0; i < StreamCount; i++)
                _streams[i] = new Pcg32(seed, (ulong)i + 1UL);
        }

        public Pcg32 this[RngStream stream] => _streams[(int)stream];
    }
}
