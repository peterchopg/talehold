using System.Collections.Generic;
using System.Globalization;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;

namespace Talehold.Sim.Log
{
    /// <summary>
    /// 틱 8단계(임계값 검사, 08 8.4): 추적 값이 경계를 넘으면 사실을 만든다 (12.7 경로 D).
    /// 지금은 스트레스(오름, 70·90)와 충성(내림, 30·20). 들어갈 때만 사실, 나올 때는 히스테리시스 폭만큼 지나야 한다.
    /// 원인 = 그 값 장부의 상위 기여자 3개 (Condition).
    /// </summary>
    public sealed class ThresholdSystem : ITickSystem
    {
        readonly ThresholdBalance _b;
        /// <summary>캐릭터마다 지금 들어가 있는 단계 수. 처음 본 캐릭터는 사실 없이 현재 단계로 맞춘다(런 시작 상태는 통과가 아니다).</summary>
        readonly Dictionary<CharacterId, (int stress, int loyalty)> _levels = new Dictionary<CharacterId, (int, int)>();

        public ThresholdSystem(GameData data) => _b = data.Balance.Log.Thresholds;

        public void Tick(World world)
        {
            long now = world.Clock.Tick;
            foreach (var c in world.Characters.Present())
            {
                if (!_levels.TryGetValue(c.Id, out var level))
                {
                    _levels[c.Id] = (Entered(c.Stress, _b.Stress, rising: true), Entered(c.Loyalty, _b.LoyaltyBelow, rising: false));
                    continue;
                }

                int stress = Step(world, c, c.StressTrack, _b.Stress, rising: true, level.stress, "Stress", now);
                int loyalty = Step(world, c, c.LoyaltyTrack, _b.LoyaltyBelow, rising: false, level.loyalty, "LoyaltyBelow", now);
                _levels[c.Id] = (stress, loyalty);
            }
        }

        /// <summary>rising이면 value ≥ 경계, 아니면 value &lt; 경계인 단계 수.</summary>
        static int Entered(float value, float[] thresholds, bool rising)
        {
            int n = 0;
            while (n < thresholds.Length && (rising ? value >= thresholds[n] : value < thresholds[n])) n++;
            return n;
        }

        int Step(World world, Character c, TrackedValue value, float[] thresholds, bool rising, int level, string prefix, long now)
        {
            int entered = Entered(value.Value, thresholds, rising);
            if (entered > level)
            {
                for (int k = level; k < entered; k++) Record(world, c, value, rising, prefix + Format(thresholds[k]), now);
                return entered;
            }
            // 나오기: 경계에서 히스테리시스 폭만큼 반대로 지나야 한 단계 내려온다.
            while (level > 0 && (rising ? value.Value < thresholds[level - 1] - _b.Hysteresis : value.Value >= thresholds[level - 1] + _b.Hysteresis))
                level--;
            return level;
        }

        void Record(World world, Character c, TrackedValue value, bool rising, string subType, long now)
        {
            var causes = new List<CauseCandidate>();
            foreach (var (entry, share) in value.Ledger.TopContributors(3, rising ? 1 : -1, now))
                causes.Add(new CauseCandidate(entry, CauseKind.Condition, share));
            world.Log.Record(now, LogType.Threshold, subType, _b.Importance, new[] { c.Id }, causes,
                textKey: "log.threshold." + subType, textArgs: c.Name);
        }

        static string Format(float v) => v.ToString("0", CultureInfo.InvariantCulture);
    }
}
