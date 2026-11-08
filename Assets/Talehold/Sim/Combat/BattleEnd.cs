using System;
using Talehold.Data;
using Talehold.Sim.Characters;

namespace Talehold.Sim.Combat
{
    public enum BattleOutcome { None, Defended, Fallen }

    /// <summary>
    /// 적 사기 · 퇴각 · 종료 판정 (06 6.9 구현 규칙, EndCheck 단계).
    /// </summary>
    public sealed class BattleEnd : IBattleSystem
    {
        public void Step(BattleSim battle)
        {
            if (battle.Over) return;
            var m = battle.Balance.Morale;

            battle.Morale = Morale(battle);
            if (battle.Morale < m.RetreatBelow)
                foreach (var u in battle.Units)
                    if (u.Enemy != null && !u.Down && u.Enemy.State != EnemyState.Retreat) EnemyAI.StartRetreat(battle, u);

            if (battle.KeepFallen || CombatCapable(battle) == 0) Finish(battle, BattleOutcome.Fallen);
            else if (battle.EnemiesSpawned > 0 && battle.PendingSpawns == 0 && EnemiesLeft(battle) == 0) Finish(battle, BattleOutcome.Defended);
        }

        static void Finish(BattleSim battle, BattleOutcome outcome)
        {
            battle.Outcome = outcome;
            battle.Over = true;
        }

        /// <summary>적 사기 = 100 − 사망 비율 × 120 − Σ moraleOnDeath − max(0, 경과초 − 300) × 0.5.</summary>
        public static float Morale(BattleSim battle)
        {
            var m = battle.Balance.Morale;
            int dead = 0;
            float onDeath = 0f;
            foreach (var u in battle.Units)
            {
                if (u.Enemy == null || !u.Down || u.Escaped) continue;
                dead++;
                onDeath += u.Enemy.Def.MoraleOnDeath;
            }
            float ratio = battle.EnemiesSpawned == 0 ? 0f : (float)dead / battle.EnemiesSpawned;
            return m.Base - ratio * m.PerDeathRatio - onDeath - Math.Max(0f, battle.Time - m.FatigueAfter) * m.PerSecond;
        }

        public static int EnemiesLeft(BattleSim battle)
        {
            int n = 0;
            foreach (var u in battle.Units) if (u.Key.Side == BattleSide.Enemy && !u.Down) n++;
            return n;
        }

        /// <summary>전투 가능한 주민 수 (02 2.7): Active 주민 중 유닛이 아니거나, 쓰러지지 않았고 중상(체력 25% 미만)이 아닌 유닛.</summary>
        public static int CombatCapable(BattleSim battle)
        {
            float severe = battle.Balance.Morale.SevereHpRatio;
            if (battle.World == null)
            {
                int units = 0;
                foreach (var u in battle.Units)
                    if (u.Key.Side == BattleSide.Resident && !u.Down && u.HpRatio >= severe) units++;
                // 런이 없는 단위 테스트에서 주민 유닛이 하나도 없으면 판정하지 않는다
                return HasResidents(battle) ? units : int.MaxValue;
            }
            int n = 0;
            foreach (var c in battle.World.Characters.All)
            {
                if (c.Status != CharacterStatus.Active) continue;
                var u = battle.Unit(UnitKey.Resident(c.Id));
                if (u == null || (!u.Down && u.HpRatio >= severe)) n++;
            }
            return n;
        }

        static bool HasResidents(BattleSim battle)
        {
            foreach (var u in battle.Units) if (u.Key.Side == BattleSide.Resident) return true;
            return false;
        }
    }
}
