using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;

namespace Talehold.Sim.Combat
{
    /// <summary>
    /// 전투 유닛의 능력 (06 6.6 구현 규칙): 체력·능력치·전투 기술·장비. 주민은 ForResident, 적은 적 정의(단계 4)로 만든다.
    /// </summary>
    public sealed class CombatProfile
    {
        public float MaxHp { get; set; }
        /// <summary>능력치 ID → 값 (str, agi, int …).</summary>
        public Dictionary<string, int> Stats { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>기술 ID → 레벨 (melee, ranged, magic …). 없으면 0.</summary>
        public Dictionary<string, int> Skills { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
        public WeaponDef Weapon { get; set; }
        public float WeaponQuality { get; set; } = 1f;
        /// <summary>없으면 null(방어 0).</summary>
        public ArmorDef Armor { get; set; }
        public float ArmorQuality { get; set; } = 1f;
        /// <summary>타일/초 (방어구 속도 배율 적용 전).</summary>
        public float BaseSpeed { get; set; }

        public int Stat(string id) => Stats.TryGetValue(id, out var v) ? v : 0;
        public int Skill(string id) => id != null && Skills.TryGetValue(id, out var v) ? v : 0;
        public float Speed => BaseSpeed * (Armor?.Speed ?? 1f);
        /// <summary>방어구와 별도인 방어(적 정의).</summary>
        public float BaseDefense { get; set; }
        public float Defense => BaseDefense + (Armor?.Defense ?? 0f) * ArmorQuality;

        /// <summary>적 정의 → 능력. 능력치는 balance.battle.enemy.stat(중립), 기술은 공격 종류의 공격 기술.</summary>
        public static CombatProfile ForEnemy(EnemyDef def, GameData data)
        {
            var b = data.Balance.Battle;
            var kind = data.Weapons.Kind(def.Kind);
            var p = new CombatProfile
            {
                MaxHp = def.Hp,
                BaseSpeed = def.Speed,
                BaseDefense = def.Defense,
                Weapon = new WeaponDef { Id = def.Id, Name = def.Name, Kind = def.Kind, Damage = def.Damage, Interval = def.Interval, Range = def.Range },
            };
            foreach (var s in FixedIds.Stats) p.Stats[s] = b.Enemy.Stat;
            if (kind != null) p.Skills[kind.Skill] = def.Skill;
            return p;
        }

        public static CombatProfile ForResident(Character c, GameData data)
        {
            var b = data.Balance.Battle;
            var w = data.Weapons;
            var p = new CombatProfile();
            for (int i = 0; i < StatBlock.Count; i++) p.Stats[FixedIds.Stats[i]] = c.Stats[(StatId)i];
            foreach (var s in c.Skills) p.Skills[s.Id] = s.Level;
            p.MaxHp = b.Hp.Base + c.Stats[StatId.Str] * b.Hp.PerStr + c.Stats[StatId.Wil] * b.Hp.PerWil;
            p.BaseSpeed = b.SpeedBase + c.Stats[StatId.Agi] * b.SpeedPerAgi;

            var gear = data.Archetypes.Find(a => a.Id == c.ArchetypeId)?.DefaultGear;
            string weapon = gear != null && gear.TryGetValue("weapon", out var wid) ? wid : w.DefaultWeapon;
            p.Weapon = w.Weapon(weapon) ?? w.Weapon(w.DefaultWeapon);
            p.Armor = gear != null && gear.TryGetValue("armor", out var aid) ? w.Armor(aid) : null;
            float q = w.Quality(w.DefaultQuality)?.Factor ?? 1f;
            p.WeaponQuality = q;
            p.ArmorQuality = q;
            return p;
        }
    }

    /// <summary>명중률·피해 공식 (06 6.6 "공격과 피해"). 순수 함수.</summary>
    public static class CombatMath
    {
        public static float HitChance(GameData data, CombatProfile attacker, CombatProfile target, bool attackerAgitated, bool targetInCover, bool targetClimbing = false)
        {
            var h = data.Balance.Battle.Hit;
            var kind = data.Weapons.Kind(attacker.Weapon.Kind);
            float p = h.Base
                      + (attacker.Skill(kind.Skill) - target.Skill(kind.EvadeSkill)) * h.PerSkill
                      + (attacker.Stat("agi") - target.Stat("agi")) * h.PerAgi
                      - (attackerAgitated ? h.Agitated : 0f)
                      - (targetInCover ? h.Cover : 0f)
                      + (targetClimbing ? h.Climbing : 0f);
            return Math.Clamp(p, h.Min, h.Max);
        }

        public static float Damage(GameData data, CombatProfile attacker, CombatProfile target)
        {
            var d = data.Balance.Battle.Damage;
            var kind = data.Weapons.Kind(attacker.Weapon.Kind);
            float statFactor = 1f + (attacker.Stat(kind.Stat) - d.StatBase) * kind.StatPer;
            float raw = attacker.Weapon.Damage * attacker.WeaponQuality * statFactor * (1f + attacker.Skill(kind.Skill) * d.PerSkill) - target.Defense;
            return Math.Max(d.Min, raw);
        }
    }
}
