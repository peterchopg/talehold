using System;
namespace Talehold.Sim.Combat
{
    /// <summary>
    /// 공격 판정 (06 6.6 구현 규칙, Attacks 단계). 유닛 순서대로, 사거리·간격이 맞으면 Combat 스트림으로 명중을 굴린다.
    /// 피해는 Damage 단계에서 판정 순서대로 적용한다.
    /// </summary>
    public sealed class BattleAttacks : IBattleSystem
    {
        public void Step(BattleSim battle)
        {
            battle.PendingAttacks.Clear();
            battle.PendingStructureHits.Clear();
            long now = battle.StepCount;
            foreach (var a in battle.Units)
            {
                if (a.Down || now < a.NextAttackStep || (a.Enemy != null && a.Enemy.Busy)) continue;
                var structure = a.Enemy?.Structure ?? Structure.None;
                if (structure != Structure.None)
                {
                    float amount = structure == Structure.Gate
                        ? a.Enemy.Def.GateDamage ?? battle.Balance.Enemy.GateDamage
                        : a.Enemy.Def.KeepDamage ?? battle.Balance.Enemy.KeepDamage; // 성채도 공성 피해 (06 6.3)
                    a.NextAttackStep = now + battle.StepsFor(a.Profile.Weapon.Interval);
                    battle.PendingStructureHits.Add(new StructureHit(a.Key, structure, amount));
                    continue;
                }
                if (!a.Target.HasValue) continue;
                var t = battle.Unit(a.Target.Value);
                if (t == null || t.Down) continue;
                if (Vec2.Distance(a.Position, t.Position) > a.Profile.Weapon.Range) continue;

                float chance = CombatMath.HitChance(battle.Data, a.Profile, t.Profile, a.Agitated, battle.InCover(t.Tile),
                    t.Enemy != null && t.Enemy.State == EnemyState.Climb);
                bool hit = battle.Rng.Chance(chance);
                float damage = hit ? CombatMath.Damage(battle.Data, a.Profile, t.Profile) : 0f;
                a.NextAttackStep = now + battle.StepsFor(a.Profile.Weapon.Interval);
                battle.PendingAttacks.Add(new AttackResult(a.Key, t.Key, hit, damage, chance));
            }
        }
    }

    /// <summary>피해 적용 (Damage 단계). 체력 0 이하 → 0, 쓰러짐. 맞은 유닛·쓰러진 대상을 노리던 유닛은 인터럽트.</summary>
    public sealed class BattleDamage : IBattleSystem
    {
        public void Step(BattleSim battle)
        {
            battle.DownedThisStep.Clear();
            foreach (var h in battle.PendingStructureHits)
            {
                if (h.Target == Structure.Gate) battle.DamageGate(h.Damage);
                else battle.DamageKeep(h.Damage);
            }
            foreach (var r in battle.PendingAttacks)
            {
                if (!r.Hit) continue;
                var t = battle.Unit(r.Target);
                if (t == null || t.Down) continue;
                float before = t.HpRatio;
                t.DamageTaken += Math.Min(r.Damage, t.Hp);
                t.Hp -= r.Damage;
                t.Interrupt = true; // 피격 (04 4.2)
                if (t.Hp <= 0f)
                {
                    t.Hp = 0f;
                    t.Down = true;
                    t.Target = null;
                    battle.DownedThisStep.Add(t.Key);
                    var killer = battle.Unit(r.Attacker);
                    if (killer != null) killer.Kills++;
                }
                else if ((before > 0.5f && t.HpRatio <= 0.5f) || (before > 0.3f && t.HpRatio <= 0.3f)) t.Interrupt = true;
            }
            foreach (var down in battle.DownedThisStep)
            {
                foreach (var squad in battle.Squads)
                    if (squad.TargetEnemy == down) squad.TargetEnemy = null; // 지정한 적이 쓰러지면 풀린다
                var d = battle.Unit(down);
                foreach (var u in battle.Units)
                {
                    if (u.Down) continue;
                    if (u.Target == down || u.ActionTarget == down) u.Interrupt = true; // 목표가 쓰러짐
                    if (u.Key.Side == d.Key.Side && Vec2.Distance(u.Position, d.Position) <= battle.Balance.Fear.AllyDownRange) u.Interrupt = true;
                }
            }
        }
    }
}
