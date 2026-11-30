using System;

namespace Talehold.Sim.Log
{
    /// <summary>출처의 종류 (docs/spec/12-causality.md 12.3).</summary>
    public enum SourceType { None, Memory, MoodFactor, Trait, Ledger, Command, Need, Motive, ValueGap, Fact, FactBasis } // Fact: 작음(최근·모자람)을 요구할 때 원인인 사실, FactBasis: 큼·있음을 요구할 때 원인인 사실. Key = 사실 ID (12.7 경로 E)

    /// <summary>
    /// 상태 조각이 어디서 왔는지 가리키는 참조 (12.3). 결정 요인(04)과 조건식(05 5.7)이 원인을 가리킬 때 쓴다.
    /// EventLog(12)가 이 참조를 원인 사실 ID로 바꾼다.
    /// </summary>
    public readonly struct SourceRef : IEquatable<SourceRef>
    {
        public readonly SourceType Type;
        /// <summary>소유자(캐릭터 ID 등).</summary>
        public readonly int OwnerId;
        /// <summary>기억 ID, 기분 요인 번호, 관계 대상 ID 등. 종류마다 뜻이 다르다.</summary>
        public readonly int Key;

        public SourceRef(SourceType type, int ownerId, int key)
        {
            Type = type;
            OwnerId = ownerId;
            Key = key;
        }

        public static readonly SourceRef None = default;

        public bool Equals(SourceRef o) => Type == o.Type && OwnerId == o.OwnerId && Key == o.Key;
        public override bool Equals(object obj) => obj is SourceRef s && Equals(s);
        public override int GetHashCode() => ((int)Type * 397 ^ OwnerId) * 397 ^ Key;
        public override string ToString() => $"{Type}({OwnerId}:{Key})";
    }
}
