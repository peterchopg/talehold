using System;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Events
{
    /// <summary>
    /// 스토리텔러 (05 5.7 스토리텔러 구현 규칙): 긴장도와 시각으로 hourly 스토리렛의 확률·후보·가중치를 조절한다.
    /// onFact·scheduled는 조절하지 않는다.
    /// </summary>
    public sealed class Storyteller
    {
        /// <summary>긴장도 0~100.</summary>
        public float Tension { get; private set; }
        public long? LastWaveEnd { get; private set; }
        /// <summary>마지막 중요도 3+ 사실 시각.</summary>
        public long LastMeaningful { get; private set; }
        /// <summary>마지막으로 결정이 열린 시각.</summary>
        public long? LastDecision { get; internal set; }

        public Storyteller(long startTick = 0) => LastMeaningful = startTick;

        /// <summary>사실이 기록될 때마다.</summary>
        public void Observe(LogEntry e, StorytellerBalance b)
        {
            if (e.SubType == "WaveDefended" || e.SubType == "WaveFallen")
            {
                Tension = Clamp(Tension + b.WaveEnd);
                LastWaveEnd = e.Tick;
            }
            else if (e.Importance >= 4) Tension = Clamp(Tension + b.BigFact);
            if (e.Importance >= 3) LastMeaningful = e.Tick;
        }

        public void DailyDecay(StorytellerBalance b) => Tension = Clamp(Tension - b.DailyDecay);

        /// <summary>정시 발생 확률 배수.</summary>
        public float ChanceMultiplier(long now, StorytellerBalance b)
        {
            float m = 1f;
            if (Tension > b.CalmAbove) m *= b.TenseMultiplier;
            if (now - LastMeaningful >= (long)(b.QuietDays * SimClock.MinutesPerDay)) m *= b.QuietMultiplier;
            return m;
        }

        /// <summary>웨이브 종료 뒤 며칠 동안 중요도 4+ 스토리렛은 후보가 아니다.</summary>
        public bool Allows(StoryletDef s, long now, StorytellerBalance b) =>
            !(s.Log.Importance >= 4 && LastWaveEnd.HasValue && now - LastWaveEnd.Value < (long)(b.AfterWaveDays * SimClock.MinutesPerDay));

        /// <summary>가중치 배수: 웨이브 전날 personal ×2, 결정 사건 간격.</summary>
        public float WeightMultiplier(StoryletDef s, World world, StorytellerBalance b)
        {
            float m = 1f;
            var wave = world.Run.NextWaveTick;
            if (wave.HasValue && s.Category == b.EveCategory && world.Clock.Day == wave.Value / SimClock.MinutesPerDay + 1 - 1) m *= b.EveMultiplier;
            if (s.Decision != null)
            {
                long now = world.Clock.Tick;
                if (LastDecision.HasValue && now - LastDecision.Value < (long)(b.DecisionSoonDays * SimClock.MinutesPerDay)) m *= b.DecisionSoonMultiplier;
                else if (!LastDecision.HasValue || now - LastDecision.Value > (long)(b.DecisionLateDays * SimClock.MinutesPerDay)) m *= b.DecisionLateMultiplier;
            }
            return m;
        }

        static float Clamp(float v) => Math.Max(0f, Math.Min(100f, v));
    }
}
