using System;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Lord
{
    /// <summary>
    /// 성주의 짬 (24.3). 세 번째 자원이고 장부는 없다(12.6). 바꾸는 함수는 모두 사실 ID를 받는다:
    /// 쓰기 = HoldOccasion 명령 사실, 돌려받기 = OccasionCancelled, 06:00 차기 = AttentionRefilled, 전투 뒤 = 단계 전환 사실.
    /// </summary>
    public sealed class LordState
    {
        public int Attention { get; private set; }

        /// <summary>런 시작값 (24.11 lord.attentionStart). 변화가 아니라 처음 값이라 사실이 없다.</summary>
        internal void Initialize(int start)
        {
            if (start < 0) throw new ArgumentOutOfRangeException(nameof(start));
            Attention = start;
        }

        /// <summary>짬이 찬다. 상한을 넘는 몫은 버린다. 실제로 찬 양을 돌려준다.</summary>
        internal int Gain(int amount, int max, EntryId fact)
        {
            if (!fact.IsValid) throw new ArgumentException("짬 변화에는 원인 사실이 필요합니다", nameof(fact));
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            int gained = Math.Max(0, Math.Min(amount, max - Attention));
            Attention += gained;
            return gained;
        }

        /// <summary>짬을 쓴다. 모자라면 예외(호출하는 쪽이 먼저 확인한다).</summary>
        internal void Spend(int amount, EntryId fact)
        {
            if (!fact.IsValid) throw new ArgumentException("짬 변화에는 원인 사실이 필요합니다", nameof(fact));
            if (amount < 0 || amount > Attention) throw new ArgumentOutOfRangeException(nameof(amount));
            Attention -= amount;
        }
    }

    /// <summary>
    /// 성주의 손잡이를 런에 붙인다 (24장 단계 1a): 시작 짬, 06:00 짬 차기, 단계 전환의 걸이(전투 뒤 짬·경보 때 자리 접기),
    /// HoldOccasion 처리기. 상태는 World.Lord·World.Occasions에 있고 이 객체는 정의만 쥔다.
    /// </summary>
    public sealed class LordSystem
    {
        public const string RefilledKind = "AttentionRefilled";

        readonly GameData _data;
        readonly Social.InteractionSystem _interactions;
        LordBalance B => _data.Balance.Lord;

        /// <param name="interactions">식탁의 대화가 쓰는 상호작용 시스템(런의 것과 같은 인스턴스). 없으면 새로 만든다.</param>
        public LordSystem(GameData data, Social.InteractionSystem interactions = null)
        {
            _data = data;
            _interactions = interactions;
        }

        public void Register(World world)
        {
            world.Lord.Initialize(B.AttentionStart);
            world.Daily.At(B.AttentionHour, 0, "lord-attention", Refill); // 시설 열림 판정 뒤에 붙인다 (02 2.4, 24.3)
            var previous = world.Run.OnTransition;
            world.Run.OnTransition = (w, from, to, fact) =>
            {
                previous?.Invoke(w, from, to, fact);
                OnTransition(w, from, to, fact);
            };
            Occasions.Register(world, _data);
            world.Occasions.SetHostileLabels(B.HostileLabels);
            new OccasionProgress(_data, _interactions).Register(world); // 모이기·차려짐·끝, 바탕 효과 (24.4, 단계 1b)
        }

        /// <summary>06:00 짬 차기 (24.3). 찬 양이 0이면(이미 상한) 사실을 남기지 않는다.</summary>
        internal void Refill(World world)
        {
            int amount = Math.Min(B.AttentionPerDay, B.AttentionMax - world.Lord.Attention);
            if (amount <= 0) return;
            var fact = world.Log.Record(world.Clock.Tick, LogType.Outcome, RefilledKind, B.RefilledImportance, null,
                textKey: "log.lord." + RefilledKind, textArgs: amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            world.Lord.Gain(amount, B.AttentionMax, fact.Id);
        }

        /// <summary>
        /// 단계 전환의 걸이 (24.3·24.4, 11 Q89): 경보가 되면 잡힌 자리를 접고, 전투 보고서에서 생활로 돌아오면 전투 뒤 짬.
        /// 프롤로그에서 생활로 가는 첫 전환에는 주지 않는다.
        /// </summary>
        void OnTransition(World world, RunPhase from, RunPhase to, EntryId phaseFact)
        {
            if (to == RunPhase.WaveAlert) Occasions.FoldOpen(world, _data, phaseFact);
            if (from == RunPhase.BattleResult && to == RunPhase.Life && B.AttentionAfterWave > 0)
                world.Lord.Gain(B.AttentionAfterWave, B.AttentionMax, phaseFact);
        }
    }
}
