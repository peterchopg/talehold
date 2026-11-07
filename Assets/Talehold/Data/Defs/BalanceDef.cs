namespace Talehold.Data
{
    /// <summary>
    /// 전역 튜닝값. StreamingAssets/Data/balance.json과 1:1 대응.
    /// </summary>
    public sealed class BalanceDef
    {
        /// <summary>1× 속도에서 게임 하루가 걸리는 실제 초. (docs/spec/02-game-structure.md 2.3)</summary>
        public float SecondsPerGameDay { get; set; } = 60f;

        /// <summary>배속 단계. 일시정지는 별도.</summary>
        public int[] SpeedMultipliers { get; set; } = { 1, 2, 4 };

        /// <summary>런 시작 시각(시).</summary>
        public int StartHour { get; set; } = 6;
    }
}
