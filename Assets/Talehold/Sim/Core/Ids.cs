using System;

namespace Talehold.Sim.Core
{
    // 런 안의 개체 ID. 타입마다 따로 1부터 증가하고 재사용하지 않는다.
    // (docs/spec/08-tech-architecture.md 8.6 "ID")

    public readonly struct CharacterId : IEquatable<CharacterId>, IComparable<CharacterId>
    {
        public readonly int Value;
        public CharacterId(int value) => Value = value;
        public bool IsValid => Value > 0;
        public bool Equals(CharacterId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is CharacterId other && Equals(other);
        public override int GetHashCode() => Value;
        public int CompareTo(CharacterId other) => Value.CompareTo(other.Value);
        public static bool operator ==(CharacterId a, CharacterId b) => a.Value == b.Value;
        public static bool operator !=(CharacterId a, CharacterId b) => a.Value != b.Value;
        public override string ToString() => $"C{Value}";
    }

    public readonly struct EntryId : IEquatable<EntryId>, IComparable<EntryId>
    {
        public readonly int Value;
        public EntryId(int value) => Value = value;
        public bool IsValid => Value > 0;
        public bool Equals(EntryId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is EntryId other && Equals(other);
        public override int GetHashCode() => Value;
        public int CompareTo(EntryId other) => Value.CompareTo(other.Value);
        public static bool operator ==(EntryId a, EntryId b) => a.Value == b.Value;
        public static bool operator !=(EntryId a, EntryId b) => a.Value != b.Value;
        public override string ToString() => $"#{Value}";
    }

    public readonly struct MemoryId : IEquatable<MemoryId>, IComparable<MemoryId>
    {
        public readonly int Value;
        public MemoryId(int value) => Value = value;
        public bool IsValid => Value > 0;
        public bool Equals(MemoryId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is MemoryId other && Equals(other);
        public override int GetHashCode() => Value;
        public int CompareTo(MemoryId other) => Value.CompareTo(other.Value);
        public static bool operator ==(MemoryId a, MemoryId b) => a.Value == b.Value;
        public static bool operator !=(MemoryId a, MemoryId b) => a.Value != b.Value;
        public override string ToString() => $"M{Value}";
    }

    public readonly struct EnemyId : IEquatable<EnemyId>, IComparable<EnemyId>
    {
        public readonly int Value;
        public EnemyId(int value) => Value = value;
        public bool IsValid => Value > 0;
        public bool Equals(EnemyId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is EnemyId other && Equals(other);
        public override int GetHashCode() => Value;
        public int CompareTo(EnemyId other) => Value.CompareTo(other.Value);
        public static bool operator ==(EnemyId a, EnemyId b) => a.Value == b.Value;
        public static bool operator !=(EnemyId a, EnemyId b) => a.Value != b.Value;
        public override string ToString() => $"E{Value}";
    }

    public readonly struct LotId : IEquatable<LotId>, IComparable<LotId>
    {
        public readonly int Value;
        public LotId(int value) => Value = value;
        public bool IsValid => Value > 0;
        public bool Equals(LotId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is LotId other && Equals(other);
        public override int GetHashCode() => Value;
        public int CompareTo(LotId other) => Value.CompareTo(other.Value);
        public static bool operator ==(LotId a, LotId b) => a.Value == b.Value;
        public static bool operator !=(LotId a, LotId b) => a.Value != b.Value;
        public override string ToString() => $"L{Value}";
    }

    /// <summary>성주가 연 자리 (24.4). 런 안 순번.</summary>
    public readonly struct OccasionId : IEquatable<OccasionId>, IComparable<OccasionId>
    {
        public readonly int Value;
        public OccasionId(int value) => Value = value;
        public bool IsValid => Value > 0;
        public bool Equals(OccasionId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is OccasionId other && Equals(other);
        public override int GetHashCode() => Value;
        public int CompareTo(OccasionId other) => Value.CompareTo(other.Value);
        public static bool operator ==(OccasionId a, OccasionId b) => a.Value == b.Value;
        public static bool operator !=(OccasionId a, OccasionId b) => a.Value != b.Value;
        public override string ToString() => $"O{Value}";
    }

    /// <summary>성주의 약속 (24.7). 단계 5 전까지는 발급기만 있다.</summary>
    public readonly struct PromiseId : IEquatable<PromiseId>, IComparable<PromiseId>
    {
        public readonly int Value;
        public PromiseId(int value) => Value = value;
        public bool IsValid => Value > 0;
        public bool Equals(PromiseId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is PromiseId other && Equals(other);
        public override int GetHashCode() => Value;
        public int CompareTo(PromiseId other) => Value.CompareTo(other.Value);
        public static bool operator ==(PromiseId a, PromiseId b) => a.Value == b.Value;
        public static bool operator !=(PromiseId a, PromiseId b) => a.Value != b.Value;
        public override string ToString() => $"P{Value}";
    }

    /// <summary>
    /// 개체 종류마다 하나씩 두는 ID 발급기. 1부터 증가하고 재사용하지 않는다. 저장 시 Last를 기록한다.
    /// </summary>
    public sealed class IdSequence
    {
        public int Last { get; private set; }

        public IdSequence(int last = 0)
        {
            if (last < 0) throw new ArgumentOutOfRangeException(nameof(last));
            Last = last;
        }

        public int Next() => ++Last;
    }

    /// <summary>World가 가진 ID 발급기 묶음.</summary>
    public sealed class IdSequences
    {
        public IdSequence Characters { get; } = new IdSequence();
        public IdSequence Entries { get; } = new IdSequence();
        public IdSequence Memories { get; } = new IdSequence();
        public IdSequence Enemies { get; } = new IdSequence();
        public IdSequence Lots { get; } = new IdSequence();
        /// <summary>성주의 자리·약속 (24.14).</summary>
        public IdSequence Occasions { get; } = new IdSequence();
        public IdSequence Promises { get; } = new IdSequence();

        public CharacterId NextCharacter() => new CharacterId(Characters.Next());
        public EntryId NextEntry() => new EntryId(Entries.Next());
        public MemoryId NextMemory() => new MemoryId(Memories.Next());
        public EnemyId NextEnemy() => new EnemyId(Enemies.Next());
        public LotId NextLot() => new LotId(Lots.Next());
        public OccasionId NextOccasion() => new OccasionId(Occasions.Next());
        public PromiseId NextPromise() => new PromiseId(Promises.Next());
    }
}
