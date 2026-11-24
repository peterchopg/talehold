using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.AI
{
    /// <summary>
    /// 동기의 기울기 (04 4.15 단계 11): 행동 가산(actionBonus), 대상 기울기(targetBias: 사교 대상·자리), 대화 경향 배수(interactionTendency).
    /// 모두 강도/100만큼 적용하고, 출처는 그 동기를 처음 만든 사실이라 [왜?]에 동기와 원인 사실이 나온다.
    /// </summary>
    public static class MotiveEffects
    {
        /// <summary>동기 요인의 출처: 동기를 만든 사실.</summary>
        public static SourceRef SourceOf(Character c, Motive m) => new SourceRef(SourceType.Motive, c.Id.Value, m.CauseEntry.Value);

        /// <summary>
        /// 행동 가산: 동기마다 actionBonus[행동] × 강도/100. 대상 있는 동기는 대상 행동이면 그 대상일 때만, 대상 없는 행동이면 늘.
        /// </summary>
        public static List<ScoreFactor> ActionBonus(GameData data, Character c, ActionDef def, CharacterId? target)
        {
            List<ScoreFactor> list = null;
            foreach (var m in c.Motives.Items)
            {
                var md = data.Motive(m.Type);
                if (md == null || !md.ActionBonus.TryGetValue(def.Id, out float bonus) || bonus == 0f) continue;
                if (m.Subject.HasValue && target.HasValue && m.Subject != target) continue;
                if (m.Subject.HasValue && def.Target != null && !target.HasValue) continue;
                (list ??= new List<ScoreFactor>()).Add(new ScoreFactor(FactorKind.Motive, "motive." + m.Type, bonus * m.Intensity / 100f,
                    m.Subject?.Value.ToString(), SourceOf(c, m)));
            }
            return list;
        }

        /// <summary>동기를 덜어 준다 (원인 사실 필수). 0 이하가 되면 조용히 지운다.</summary>
        public static void Ease(Character c, string type, CharacterId? subject, float amount, EntryId cause, long now)
        {
            var m = c.Motives.Find(type, subject);
            if (m == null || amount <= 0f) return;
            m.IntensityTrack.Change(cause, -amount, now);
            if (m.Intensity <= 0f) c.Motives.Remove(m);
            else c.Motives.Sort();
        }

        /// <summary>대상 기울기: 그 사람을 대상으로 한 동기들의 targetBias × 강도/100의 합과, 가장 크게 기여한 동기.</summary>
        public static (float bias, Motive strongest) TargetBias(GameData data, Character c, CharacterId target)
        {
            float sum = 0f, best = 0f;
            Motive strongest = null;
            foreach (var m in c.Motives.Items)
            {
                if (m.Subject != target) continue;
                var md = data.Motive(m.Type);
                if (md == null || md.TargetBias == 0f) continue;
                float v = md.TargetBias * m.Intensity / 100f;
                sum += v;
                if (System.Math.Abs(v) > System.Math.Abs(best)) { best = v; strongest = m; }
            }
            return (sum, strongest);
        }

        /// <summary>대화 경향 배수 (05 5.3 구현 규칙 "동기 배수"): Π (1 + (배수 − 1) × 강도/100), 그 사람을 대상으로 한 동기만.</summary>
        public static float Tendency(GameData data, Character self, CharacterId target, string interaction)
        {
            float mult = 1f;
            foreach (var m in self.Motives.Items)
            {
                if (m.Subject != target) continue;
                var md = data.Motive(m.Type);
                if (md == null || !md.InteractionTendency.TryGetValue(interaction, out float t)) continue;
                mult *= 1f + (t - 1f) * m.Intensity / 100f;
            }
            return mult < 0f ? 0f : mult;
        }
    }
}
