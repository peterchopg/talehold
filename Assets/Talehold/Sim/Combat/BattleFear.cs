using System;
using System.Collections.Generic;
using Talehold.Data;

namespace Talehold.Sim.Combat
{
    /// <summary>
    /// 전투 공포 (06 6.7 구현 규칙, Fear 단계). 주민 유닛 순서대로 (증가 − 감소) × 스텝 + 순간 증가.
    /// 단계가 바뀌면 인터럽트, 동요(40+)면 Agitated.
    /// </summary>
    public sealed class BattleFear : IBattleSystem
    {
        readonly Dictionary<string, float> _gain = new Dictionary<string, float>(StringComparer.Ordinal);

        public void Step(BattleSim battle)
        {
            var f = battle.Balance.Fear;
            float dt = battle.Balance.StepSeconds;
            float momentum = battle.Momentum();
            float cohesion = battle.World?.Metrics.Cohesion ?? 0f;

            foreach (var u in battle.Units)
            {
                if (u.Key.Side != BattleSide.Resident || u.Down) continue;

                int enemies = 0;
                foreach (var o in battle.Units)
                    if (o.Key.Side == BattleSide.Enemy && !o.Down && Vec2.Distance(u.Position, o.Position) <= f.EnemyRange) enemies++;
                float gain = Math.Min(enemies, f.MaxEnemies) * f.PerEnemy + (u.HpRatio <= f.InjuredHpRatio ? f.Injured : 0f);
                gain *= GainMultiplier(battle.Data, u);

                float decay = f.DecayBase + u.Profile.Stat("wil") * f.DecayPerWil
                              + FriendsNear(battle, u) * f.PerFriend
                              + cohesion / f.CohesionDivisor
                              + momentum * f.Momentum;

                float instant = 0f;
                foreach (var r in battle.PendingAttacks)
                    if (r.Hit && r.Target == u.Key) instant += f.Hit;
                foreach (var down in battle.DownedThisStep)
                {
                    var d = battle.Unit(down);
                    if (d == u || d.Key.Side != BattleSide.Resident || Vec2.Distance(u.Position, d.Position) > f.AllyDownRange) continue;
                    instant += AllyDownFear(battle, u, d);
                }

                u.Fear = Math.Clamp(u.Fear + (gain - decay) * dt + instant, 0f, 100f);
                if (u.Fear > u.MaxFear) u.MaxFear = u.Fear;
                int stage = StageOf(f, u.Fear);
                if (stage != u.FearStage)
                {
                    u.FearStage = stage;
                    u.Interrupt = true;
                }
                u.Agitated = stage >= 1;
            }
        }

        public static int StageOf(FearBalance f, float fear)
        {
            int stage = 0;
            for (int i = 0; i < f.Stages.Length; i++) if (fear >= f.Stages[i]) stage = i + 1;
            return stage;
        }

        /// <summary>특성 정의의 fearGainMultiplier를 모두 곱한다 (특성 ID로 분기하지 않는다).</summary>
        float GainMultiplier(GameData data, BattleUnit u)
        {
            if (u.Character == null) return 1f;
            float m = 1f;
            foreach (var t in u.Character.Traits)
            {
                if (!_gain.TryGetValue(t, out var g))
                {
                    g = data.Traits.Find(x => x.Id == t)?.FearGainMultiplier ?? 1f;
                    _gain[t] = g;
                }
                m *= g;
            }
            return m;
        }

        static int FriendsNear(BattleSim battle, BattleUnit u)
        {
            if (battle.World == null || u.Character == null) return 0;
            var f = battle.Balance.Fear;
            int n = 0;
            foreach (var o in battle.Units)
            {
                if (o == u || o.Key.Side != BattleSide.Resident || o.Down || o.Character == null) continue;
                if (Vec2.Distance(u.Position, o.Position) > f.FriendRange) continue;
                var label = battle.World.Relations.Get(u.Character.Id, o.Character.Id)?.Label;
                if (label != null && f.FriendLabels.Contains(label)) n++;
            }
            return n;
        }

        static float AllyDownFear(BattleSim battle, BattleUnit u, BattleUnit downed)
        {
            var f = battle.Balance.Fear;
            if (battle.World != null && u.Character != null && downed.Character != null)
            {
                var label = battle.World.Relations.Get(u.Character.Id, downed.Character.Id)?.Label;
                if (label != null && f.AllyDownByLabel.TryGetValue(label, out var v)) return v;
            }
            return f.AllyDown;
        }
    }
}
