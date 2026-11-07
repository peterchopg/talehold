using System.Collections.Generic;

namespace Talehold.Data
{
    /// <summary>
    /// 전역 튜닝값. StreamingAssets/Data/balance.json과 1:1 대응.
    /// </summary>
    public sealed class BalanceDef
    {
        /// <summary>1× 속도에서 게임 하루가 걸리는 실제 초. (docs/spec/02-game-structure.md 2.4)</summary>
        public float SecondsPerGameDay { get; set; } = 90f;

        /// <summary>배속 단계. 일시정지는 별도.</summary>
        public int[] SpeedMultipliers { get; set; } = { 1, 2, 4 };

        /// <summary>런 시작 시각(시).</summary>
        public int StartHour { get; set; } = 6;

        /// <summary>캐릭터 생성 규칙 (03 3.4, 3.7).</summary>
        public GenerationBalance Generation { get; set; } = new GenerationBalance();

        /// <summary>욕구·피로·기분·스트레스 (03 3.9).</summary>
        public StateBalance State { get; set; } = new StateBalance();

        /// <summary>생활 이동 (03 3.7, 08 8.4).</summary>
        public MovementBalance Movement { get; set; } = new MovementBalance();

        /// <summary>Utility AI 점수·선택 (04 4.2, 4.3).</summary>
        public AiBalance Ai { get; set; } = new AiBalance();
    }

    public sealed class MovementBalance
    {
        /// <summary>생활 이동 속도(타일/게임분) = 기본 + 민첩 × 계수.</summary>
        public float LifeSpeedBase { get; set; } = 0.2f;
        public float LifeSpeedPerAgi { get; set; } = 0.01f;

        /// <summary>대각선 한 칸의 길이(직선 한 칸 = 1).</summary>
        public float DiagonalStepLength { get; set; } = 1.4f;
    }

    public sealed class GenerationBalance
    {
        public int StartingResidents { get; set; } = 8;
        public int StartingRerolls { get; set; } = 2;
        public int StatMin { get; set; } = 1;
        public int StatMax { get; set; } = 20;
        public int StatJitter { get; set; } = 2;
        public float SecondExtraTraitChance { get; set; } = 0.3f;
        public int PassionCount { get; set; } = 1;
        public int InterestCount { get; set; } = 2;
        public int ValuePointsTotal { get; set; } = 7;
        public int ValueMax { get; set; } = 3;
        public int LoyaltyBase { get; set; } = 50;
        public int LoyaltyJitter { get; set; } = 10;
        public int LoyaltyPerOrder { get; set; } = 3;

        /// <summary>잠재력 등급별 능력치 성장 여지 [최소, 최대] (03 3.7).</summary>
        public Dictionary<string, int[]> PotentialGrowth { get; set; } = new Dictionary<string, int[]>();

        /// <summary>비범 등급이 대표 분야 대표 능력치 2개에 더 받는 여지.</summary>
        public int ExceptionalFieldBonus { get; set; } = 2;

        /// <summary>비범 등급의 잠재 능력치 총합 하한 (영웅 역량 조건, 03 3.13).</summary>
        public int ExceptionalMinPotentialTotal { get; set; } = 72;
    }
}
