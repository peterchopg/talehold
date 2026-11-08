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
            long now = battle.StepCount;
            foreach (var a in battle.Units)
            {
                if (a.Down || !a.Target.HasValue || now < a.NextAttackStep) continue;
                var t = battle.Unit(a.Target.Value);
                if (t == null || t.Down) continue;
                if (Vec2.Distance(a.Position, t.Position) > a.Profile.Weapon.Range) continue;

                float chance = CombatMath.HitChance(battle.Data, a.Profile, t.Profile, a.Agitated, battle.InCover(t.Tile));
                bool hit = battle.Rng.Chance(chance);
                float damage = hit ? CombatMath.Damage(battle.Data, a.Profile, t.Profile) : 0f;
                a.NextAttackStep = now + battle.StepsFor(a.Profile.Weapon.Interval);
                battle.PendingAttacks.Add(new AttackResult(a.Key, t.Key, hit, damage, chance));
            }
        }
    }

    /// <summary>피해 적용 (Damage 단계). 체력 0 이하 → 0, 쓰러짐.</summary>
    public sealed class BattleDamage : IBattleSystem
    {
        public void Step(BattleSim battle)
        {
            foreach (var r in battle.PendingAttacks)
            {
                if (!r.Hit) continue;
                var t = battle.Unit(r.Target);
                if (t == null || t.Down) continue;
                t.Hp -= r.Damage;
                if (t.Hp <= 0f)
                {
                    t.Hp = 0f;
                    t.Down = true;
                    t.Target = null;
                }
            }
        }
    }
}
