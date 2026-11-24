using System;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;

namespace Talehold.Sim.AI
{
    /// <summary>
    /// 대상 선택기 help·outburst (04 4.6 단계 9a). 사교 선택기(social)는 InteractionSystem.SelectSocialTarget.
    /// 후보는 CharacterId 순으로 훑고, 점수가 같으면 먼저 본(ID가 작은) 사람이다 (08 8.5).
    /// </summary>
    public static class TargetSelection
    {
        /// <summary>도움이 필요한 주민: Active이고 부상(경상 이상). 치료받은 부상은 9b(Treated)에서 뺀다.</summary>
        public static bool NeedsHelp(Character c) => c.Status == CharacterStatus.Active && c.Injury >= InjuryLevel.Light && !c.InjuryTreated;

        /// <summary>정해진 상호작용의 쌍 쿨다운이 아직 남았나 (05 5.3 쿨다운). 같은 부상자를 30분마다 돌보지 않게.</summary>
        static bool OnCooldown(World world, Character self, Character t, InteractionDef kind)
        {
            if (kind == null || kind.CooldownHours <= 0f) return false;
            long last = world.Interactions.LastTick(self.Id, t.Id, kind.Id);
            return last != long.MinValue && world.Clock.Tick - last < (long)(kind.CooldownHours * SimClock.MinutesPerHour);
        }

        /// <summary>폭발 대상의 근거 (17.2 N2): 나→대상 호감 ≤ outburstBasisAffinity, 또는 대상에 대한 부정 기억(모욕당함·싸움·버려짐).</summary>
        public static bool OutburstBasis(Character self, Character t, float affinity, AiTargetsBalance b)
        {
            if (affinity <= b.OutburstBasisAffinity) return true;
            foreach (var m in self.Memories.About(t.Id))
                if (b.OutburstBasisMemories.Contains(m.Type)) return true;
            return false;
        }

        /// <summary>
        /// 동기 선택기 (04 4.6 L13·L15): 이 행동에 가산(actionBonus)을 주는 동기 가운데 강도 ≥ motiveActionMin인 가장 강한 것의 대상.
        /// 찾아가기(follow)는 대상이 Active이고 맵에 있어야 하고, 추모처럼 대상이 고인이어도 되는 행동은 상태를 묻지 않는다.
        /// </summary>
        public static (Character target, float score, float distance) MotiveSubject(World world, Character self, ActionDef def, GameData data, AiTargetsBalance b)
        {
            foreach (var m in self.Motives.Items) // 강도 내림차순
            {
                if (!m.Subject.HasValue || m.Intensity < b.MotiveActionMin) continue;
                var md = data.Motive(m.Type);
                if (md == null || !md.ActionBonus.ContainsKey(def.Id)) continue;
                var t = world.Characters.Get(m.Subject.Value);
                if (t == null) continue;
                if (def.Exec?.Kind == ExecKinds.Follow && t.Status != CharacterStatus.Active) continue;
                float d = Distance(self, t);
                return (t, m.Intensity / 100f, b.MotiveRange > 0f ? 1f - Math.Min(1f, d / b.MotiveRange) : 1f);
            }
            return (null, 0f, 0f);
        }

        static float Distance(Character a, Character b)
        {
            int dx = a.Position.X - b.Position.X, dy = a.Position.Y - b.Position.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>gate count('needsHelp'): help 선택기의 후보 수.</summary>
        public static int HelpCount(World world, Character self, AiTargetsBalance b)
        {
            int n = 0;
            foreach (var t in world.Characters.Present())
                if (t.Id != self.Id && NeedsHelp(t) && Distance(self, t) <= b.HelpRadius) n++;
            return n;
        }

        /// <summary>
        /// help: 반경 안 부상자 가운데 부상 단계 + 나→대상 호감/100 × helpAffinityWeight가 가장 큰 사람.
        /// need = 부상 단계/3, distance = 1 − 거리/반경 (04 4.4 입력, 0~1).
        /// </summary>
        public static (Character target, float need, float distance) Help(World world, Character self, AiTargetsBalance b, InteractionDef kind = null)
        {
            Character best = null;
            float bestScore = float.MinValue, bestNeed = 0f, bestDistance = 0f;
            foreach (var t in world.Characters.Present())
            {
                if (t.Id == self.Id || !NeedsHelp(t) || OnCooldown(world, self, t, kind)) continue;
                float d = Distance(self, t);
                if (d > b.HelpRadius) continue;
                float need = (int)t.Injury / (float)InjuryLevel.Dying;
                float affinity = world.Relations.Get(self.Id, t.Id)?.Affinity.Value ?? 0f;
                float score = need + affinity / 100f * b.HelpAffinityWeight;
                if (score <= bestScore) continue;
                best = t;
                bestScore = score;
                bestNeed = need;
                bestDistance = b.HelpRadius > 0f ? 1f - Math.Min(1f, d / b.HelpRadius) : 1f;
            }
            return (best, bestNeed, bestDistance);
        }

        /// <summary>
        /// outburst: 반경 안에서 다른 상호작용에 묶이지 않은 Active 주민 가운데 나→대상 호감이 가장 낮은 사람.
        /// affinity = (호감 + 100)/200.
        /// </summary>
        public static (Character target, float affinity) Outburst(World world, Character self, AiTargetsBalance b, InteractionDef kind = null)
        {
            Character best = null;
            float lowest = float.MaxValue;
            long now = world.Clock.Tick;
            foreach (var t in world.Characters.Present())
            {
                if (t.Id == self.Id || t.Status != CharacterStatus.Active || t.BusyUntilTick > now || OnCooldown(world, self, t, kind)) continue;
                if (Distance(self, t) > b.OutburstRadius) continue;
                float affinity = world.Relations.Get(self.Id, t.Id)?.Affinity.Value ?? 0f;
                if (!OutburstBasis(self, t, affinity, b)) continue; // 대상의 근거 (17.2 N2): 잘 지내던 사람에게는 터뜨리지 않는다
                if (affinity >= lowest) continue;
                best = t;
                lowest = affinity;
            }
            return (best, best == null ? 0f : Math.Max(0f, Math.Min(1f, (lowest + 100f) / 200f)));
        }
    }
}
