namespace Talehold.Data
{
    /// <summary>enemies.json 항목 (06 6.9).</summary>
    public sealed class EnemyDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>웨이브 예산 비용.</summary>
        public float Cost { get; set; }
        public float Hp { get; set; }
        public float Defense { get; set; }
        public float Damage { get; set; }
        public float Interval { get; set; }
        public float Range { get; set; }
        /// <summary>공격 종류의 공격 기술 레벨.</summary>
        public int Skill { get; set; }
        /// <summary>타일/초.</summary>
        public float Speed { get; set; }
        /// <summary>weapons.json attackKinds ID.</summary>
        public string Kind { get; set; }
        /// <summary>false면 성벽을 넘지 않는다(궁수).</summary>
        public bool Climbs { get; set; }
        /// <summary>true면 늘 성문을 노린다(공성병).</summary>
        public bool GateOnly { get; set; }
        /// <summary>마을 안에서 시설을 약탈한다(약탈병·돌격대, 06 6.10).</summary>
        public bool Loots { get; set; }
        /// <summary>정찰 보고의 특수 유닛(공성병·돌격대·지휘관, 06 6.4).</summary>
        public bool Special { get; set; }
        /// <summary>성문 피해. 없으면 balance.battle.enemy.gateDamage.</summary>
        public float? GateDamage { get; set; }
        /// <summary>성채 피해. 없으면 balance.battle.enemy.keepDamage.</summary>
        public float? KeepDamage { get; set; }
        /// <summary>쓰러지면 적 사기에서 빼는 값 (지휘관 40, 06 6.9).</summary>
        public float MoraleOnDeath { get; set; }
    }
}
