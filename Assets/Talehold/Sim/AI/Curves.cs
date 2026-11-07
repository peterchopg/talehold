using System;
using Talehold.Data;

namespace Talehold.Sim.AI
{
    /// <summary>고려 요소 곡선(04 4.5)과 보정(4.3 Comp). 입력과 출력은 모두 0~1.</summary>
    public static class Curves
    {
        public static float Evaluate(ConsiderationDef c, float x)
        {
            x = Clamp01(x);
            switch (c.Curve)
            {
                case CurveIds.Linear: return x;
                case CurveIds.Quadratic: return x * x;
                case CurveIds.Sqrt: return (float)Math.Sqrt(x);
                case CurveIds.Inverse: return 1f - x;
                case CurveIds.Step: return x >= c.Threshold.GetValueOrDefault() ? 1f : 0f;
                case CurveIds.Logistic:
                    return (float)(1.0 / (1.0 + Math.Exp(-c.Steepness.GetValueOrDefault() * (x - c.Mid.GetValueOrDefault()))));
                case CurveIds.Range:
                    float min = c.Min.GetValueOrDefault();
                    return min + (1f - min) * x;
                default:
                    throw new ArgumentException($"알 수 없는 곡선 '{c.Curve}'", nameof(c));
            }
        }

        /// <summary>
        /// 고려 요소가 많을수록 점수가 무너지는 것을 막는 보정 (04 4.3).
        /// mod = 1 − 1/n, Comp(s) = s + (1 − s) × mod × s. n = 1이면 그대로.
        /// </summary>
        public static float Compensate(float s, int considerationCount)
        {
            if (considerationCount <= 1) return s;
            float mod = 1f - 1f / considerationCount;
            return s + (1f - s) * mod * s;
        }

        public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
