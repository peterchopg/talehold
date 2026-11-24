using System;
using System.Collections.Generic;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;

namespace Talehold.Sim.AI
{
    /// <summary>점수 요인의 종류 (04 4.11). 곱셈 항목은 leave-one-out, 가산 항목은 값 자체가 Delta다.</summary>
    public enum FactorKind
    {
        Base,
        Consideration,
        Trait,
        Value,
        Relation,
        Memory,
        Order,
        Momentum,
        Noise,
        /// <summary>동기 가산 (04 4.15 단계 11).</summary>
        Motive,
    }

    /// <summary>
    /// 점수 분해의 한 줄. SourceRef(12.7 경로 B)는 인과 기록(W3 EventLog)이 생기면 사실 ID로 바뀐다.
    /// 지금은 출처를 문자열로 둔다(입력 이름, 특성 ID, 가치관 ID 등).
    /// </summary>
    public readonly struct ScoreFactor
    {
        public readonly FactorKind Kind;
        public readonly string LabelKey;
        public readonly float Delta;
        /// <summary>표시용 출처 이름(입력 이름, 특성 ID, 가치관 ID).</summary>
        public readonly string Source;
        /// <summary>원인 사실로 바꿀 출처 (12.7 경로 B).</summary>
        public readonly Log.SourceRef Ref;

        public ScoreFactor(FactorKind kind, string labelKey, float delta, string source, Log.SourceRef sourceRef = default)
        {
            Kind = kind;
            LabelKey = labelKey;
            Delta = delta;
            Source = source;
            Ref = sourceRef;
        }

        public override string ToString() => $"{LabelKey} {Delta:+0.0;-0.0}";
    }

    [Flags]
    public enum DecisionFlags
    {
        None = 0,
        Refusal = 1,
        CounterTrait = 2,
        Heroic = 4,
    }

    /// <summary>후보 하나의 점수와 분해.</summary>
    public sealed class ActionScore
    {
        public string ActionId { get; }
        public CharacterId? Target { get; }
        public float Score { get; }
        public IReadOnlyList<ScoreFactor> Factors { get; }
        public FarmTask? FarmTask { get; }

        public ActionScore(string actionId, CharacterId? target, float score, IReadOnlyList<ScoreFactor> factors, FarmTask? farmTask = null)
        {
            ActionId = actionId;
            Target = target;
            Score = score;
            Factors = factors;
            FarmTask = farmTask;
        }

        public override string ToString() => $"{ActionId} {Score:0.0}";
    }

    /// <summary>한 번의 결정 기록 (04 4.11).</summary>
    public sealed class DecisionTrace
    {
        public long Tick { get; }
        public CharacterId Character { get; }
        public ActionScore Chosen { get; }
        public ActionScore RunnerUp { get; }
        public ActionScore BestCompliant { get; set; }
        public DecisionFlags Flags { get; set; }
        /// <summary>이 결정으로 쥔 자리와 그 이유 (15.3). 자리가 없으면 null.</summary>
        public Fortress.SeatChoice Seat { get; internal set; }

        public DecisionTrace(long tick, CharacterId character, ActionScore chosen, ActionScore runnerUp)
        {
            Tick = tick;
            Character = character;
            Chosen = chosen;
            RunnerUp = runnerUp;
        }
    }

    /// <summary>캐릭터마다 최근 DecisionTrace N개 (04 4.11). 가장 오래된 것부터 밀려난다.</summary>
    public sealed class DecisionTraceBuffer
    {
        readonly DecisionTrace[] _items;
        int _start;

        public int Count { get; private set; }
        public int Capacity => _items.Length;

        public DecisionTraceBuffer(int capacity)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            _items = new DecisionTrace[capacity];
        }

        public void Add(DecisionTrace trace)
        {
            if (Count < _items.Length)
            {
                _items[(_start + Count) % _items.Length] = trace;
                Count++;
            }
            else
            {
                _items[_start] = trace;
                _start = (_start + 1) % _items.Length;
            }
        }

        /// <summary>오래된 것부터 i번째.</summary>
        public DecisionTrace this[int i]
        {
            get
            {
                if (i < 0 || i >= Count) throw new ArgumentOutOfRangeException(nameof(i));
                return _items[(_start + i) % _items.Length];
            }
        }

        public DecisionTrace Latest => Count == 0 ? null : this[Count - 1];
    }
}
