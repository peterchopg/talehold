using Talehold.Sim.Characters;

namespace Talehold.Sim.AI
{
    /// <summary>
    /// 마음의 짐 (17.2 N1): 지금 가장 무거운 부정 기분 요인. 스트레스가 쌓인 "구체적인 이유"다(03 3.9: 스트레스는 부정 기분 요인에서 쌓인다).
    /// 붕괴 행동(폭음·은둔·혼자 화풀이)의 근거와 [왜?]에 쓴다.
    /// </summary>
    public static class Burden
    {
        /// <summary>가장 무거운 부정 기분 요인과 그 목록 순번. 없으면 (null, -1). 같으면 먼저 붙은 것.</summary>
        public static (MoodFactor factor, int index) Heaviest(Character c)
        {
            MoodFactor best = null;
            int bestIndex = -1;
            var items = c.MoodFactors.Items;
            for (int i = 0; i < items.Count; i++)
            {
                var f = items[i];
                if (f.Value >= 0) continue;
                if (best == null || f.Value < best.Value) { best = f; bestIndex = i; }
            }
            return (best, bestIndex);
        }

        /// <summary>짐의 크기 (가장 무거운 부정 기분 요인의 절댓값, 없으면 0).</summary>
        public static float Value(Character c)
        {
            var (f, _) = Heaviest(c);
            return f == null ? 0f : -f.Value;
        }
    }
}
