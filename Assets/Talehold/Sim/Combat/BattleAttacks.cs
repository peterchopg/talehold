using System;
using System.Collections.Generic;
using Talehold.Data;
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
                    if (killer?.Character != null && t.Enemy != null) Rescued(battle, killer, t); // 구원 성공 (06 6.11)
                    if (t.Character != null) ResidentDown(battle, t);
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

        /// <summary>구원 중인 주민이 대상 아군 근처의 적을 쓰러뜨렸고 대상이 서 있으면 구원 성공. 같은 짝은 한 번.</summary>
        internal static void Rescued(BattleSim battle, BattleUnit killer, BattleUnit enemy)
        {
            if (battle.ExecOf(killer) != BattleExecKinds.Rescue || !killer.ActionTarget.HasValue) return;
            var ally = battle.Unit(killer.ActionTarget.Value);
            if (ally?.Character == null || ally.Down) return;
            if (Vec2.Distance(enemy.Position, ally.Position) > battle.Balance.Decisions.RescueReach + 0.5f) return;
            foreach (var r in battle.Rescues)
                if (r.rescuer == killer.Character.Id && r.rescued == ally.Character.Id) return;
            battle.Rescues.Add((killer.Character.Id, ally.Character.Id, killer.ActionHeroic));
        }

        /// <summary>주민이 쓰러진 순간의 목격자(서 있는 주민)와 근처에서 도주 중이던 주민.</summary>
        internal static void ResidentDown(BattleSim battle, BattleUnit down)
        {
            var a = battle.Balance.Aftermath;
            var witnesses = new List<Talehold.Sim.Core.CharacterId>();
            var fleers = new List<Talehold.Sim.Core.CharacterId>();
            foreach (var o in battle.Units)
            {
                if (o == down || o.Character == null || o.Down) continue;
                float d = Vec2.Distance(o.Position, down.Position);
                if (d <= a.WitnessRange) witnesses.Add(o.Character.Id);
                if (d <= a.AbandonRange && battle.ExecOf(o) == BattleExecKinds.Flee) fleers.Add(o.Character.Id);
            }
            battle.ResidentDowns.Add((down.Character.Id, witnesses, fleers));
        }
    }
}
