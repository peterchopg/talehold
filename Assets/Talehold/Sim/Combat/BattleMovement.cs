using System;

namespace Talehold.Sim.Combat
{
    /// <summary>
    /// 전투 이동 (06 6.6 구현 규칙): 경로를 따라 속도 × 스텝만큼 직선으로 가고, 이어서 겹친 유닛을 분리한다.
    /// 유닛은 UnitKey 순으로 처리한다.
    /// </summary>
    public sealed class BattleMovement : IBattleSystem
    {
        public void Step(BattleSim battle)
        {
            float dt = battle.Balance.StepSeconds;
            var before = new Vec2[battle.Units.Count];
            for (int i = 0; i < battle.Units.Count; i++) before[i] = battle.Units[i].Position;
            foreach (var u in battle.Units) if (!u.Down) Advance(u, u.Speed * dt);
            for (int pass = 0; pass < battle.Balance.SeparationPasses; pass++) Separate(battle);
            Unstick(battle, before);
        }

        static void Advance(BattleUnit u, float budget)
        {
            while (budget > 0f && u.Moving)
            {
                var target = Vec2.Of(u.Path[u.PathIndex]);
                var delta = target - u.Position;
                float dist = delta.Length;
                if (dist <= budget)
                {
                    u.Position = target;
                    budget -= dist;
                    u.PathIndex++;
                }
                else
                {
                    u.Position += delta * (budget / dist);
                    budget = 0f;
                }
            }
            if (!u.Moving && u.Path.Count > 0)
            {
                u.Path.Clear();
                u.PathIndex = 0;
                u.Destination = null;
            }
        }

        /// <summary>밀려서 막힌 유닛: 지금 경로 칸 중심 2r 안이면 그 칸을 지난 것으로 본다 (06 6.6 구현 규칙).</summary>
        static void Unstick(BattleSim battle, Vec2[] before)
        {
            long limit = battle.StepsFor(battle.Balance.StuckSeconds);
            float near = battle.Balance.UnitRadius * 2f;
            for (int i = 0; i < battle.Units.Count; i++)
            {
                var u = battle.Units[i];
                if (u.Down || !u.Moving || Vec2.Distance(before[i], u.Position) >= 0.01f) { u.StuckSteps = 0; continue; }
                if (++u.StuckSteps < limit) continue;
                u.StuckSteps = 0;
                if (Vec2.Distance(u.Position, Vec2.Of(u.Path[u.PathIndex])) > near) continue;
                u.PathIndex++;
                if (!u.Moving) u.StopMoving(); // 마지막 칸이면 도착
            }
        }

        static void Separate(BattleSim battle)
        {
            float min = battle.Balance.UnitRadius * 2f;
            var units = battle.Units;
            for (int i = 0; i < units.Count; i++)
            {
                for (int j = i + 1; j < units.Count; j++)
                {
                    var a = units[i];
                    var b = units[j];
                    var d = b.Position - a.Position;
                    float dist = d.Length;
                    if (dist >= min) continue;
                    var dir = dist > 0f ? d * (1f / dist) : new Vec2(1f, 0f); // 같은 자리면 뒤 유닛을 +x로
                    float push = (min - dist) / 2f;
                    TryMove(battle, a, a.Position - dir * push);
                    TryMove(battle, b, b.Position + dir * push);
                }
            }
        }

        static void TryMove(BattleSim battle, BattleUnit u, Vec2 to)
        {
            if (battle.Grid.IsWalkable(to.Tile)) u.Position = to;
        }
    }
}
