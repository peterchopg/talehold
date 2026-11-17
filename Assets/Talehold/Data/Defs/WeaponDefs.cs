using System.Collections.Generic;

namespace Talehold.Data
{
    /// <summary>공격 종류 (06 6.6 구현 규칙): 공격 기술·능력치 계수·회피 기술.</summary>
    public sealed class AttackKindDef
    {
        public string Id { get; set; }
        public string Skill { get; set; }
        /// <summary>능력치 계수 = 1 + (능력치 − statBase) × StatPer.</summary>
        public string Stat { get; set; }
        public float StatPer { get; set; }
        /// <summary>이 공격을 받을 때 대상이 회피에 쓰는 기술. 없으면 0.</summary>
        public string EvadeSkill { get; set; }
    }

    public sealed class WeaponDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Kind { get; set; }
        public float Damage { get; set; }
        /// <summary>공격 간격(초).</summary>
        public float Interval { get; set; }
        /// <summary>사거리(타일, 중심 거리).</summary>
        public float Range { get; set; }
        /// <summary>쓰는 동사 swing·thrust·shoot (09 9.18.11). 손에 얹는 그림은 같은 ID의 tools.json 항목.</summary>
        public string Verb { get; set; } = WeaponVerbs.Swing;
    }

    public sealed class ArmorDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public float Defense { get; set; }
        /// <summary>전투 이동 속도 배율.</summary>
        public float Speed { get; set; } = 1f;
    }

    public sealed class QualityDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public float Factor { get; set; } = 1f;
    }

    /// <summary>weapons.json 루트 (06 6.6, 03 3.15).</summary>
    public sealed class WeaponsDef
    {
        public List<AttackKindDef> AttackKinds { get; set; } = new List<AttackKindDef>();
        public List<WeaponDef> Weapons { get; set; } = new List<WeaponDef>();
        public List<ArmorDef> Armors { get; set; } = new List<ArmorDef>();
        public List<QualityDef> Qualities { get; set; } = new List<QualityDef>();
        public string DefaultWeapon { get; set; }
        public string DefaultQuality { get; set; }

        public WeaponDef Weapon(string id) => Weapons.Find(w => w.Id == id);
        public ArmorDef Armor(string id) => Armors.Find(a => a.Id == id);
        public AttackKindDef Kind(string id) => AttackKinds.Find(k => k.Id == id);
        public QualityDef Quality(string id) => Qualities.Find(q => q.Id == id);
    }
}
