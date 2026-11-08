using System;
using System.Collections.Generic;
using System.Text;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;

namespace Talehold.Sim.Combat
{
    /// <summary>타일 단위 연속 좌표 (06 6.6). 타일 (x, y)의 중심이 (x, y).</summary>
    public readonly struct Vec2 : IEquatable<Vec2>
    {
        public readonly float X;
        public readonly float Y;

        public Vec2(float x, float y)
        {
            X = x;
            Y = y;
        }

        public static Vec2 Of(Tile t) => new Vec2(t.X, t.Y);
        public Tile Tile => new Tile((int)MathF.Round(X, MidpointRounding.AwayFromZero), (int)MathF.Round(Y, MidpointRounding.AwayFromZero));
        public float Length => MathF.Sqrt(X * X + Y * Y);

        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
        public static Vec2 operator *(Vec2 a, float k) => new Vec2(a.X * k, a.Y * k);
        public static float Distance(Vec2 a, Vec2 b) => (a - b).Length;

        public bool Equals(Vec2 o) => X.Equals(o.X) && Y.Equals(o.Y);
        public override bool Equals(object obj) => obj is Vec2 v && Equals(v);
        public override int GetHashCode() => X.GetHashCode() * 397 ^ Y.GetHashCode();
        public override string ToString() => $"({X:0.00}, {Y:0.00})";
    }

    public enum BattleSide { Resident = 0, Enemy = 1 }

    /// <summary>유닛 식별: 주민은 CharacterId 값, 적은 전투마다 1부터 매긴 ID. 정렬은 주민 먼저, 그다음 ID 오름차순.</summary>
    public readonly struct UnitKey : IEquatable<UnitKey>, IComparable<UnitKey>
    {
        public readonly BattleSide Side;
        public readonly int Id;

        public UnitKey(BattleSide side, int id)
        {
            Side = side;
            Id = id;
        }

        public static UnitKey Resident(CharacterId id) => new UnitKey(BattleSide.Resident, id.Value);
        public static UnitKey Enemy(int id) => new UnitKey(BattleSide.Enemy, id);

        public int CompareTo(UnitKey o) => Side != o.Side ? Side.CompareTo(o.Side) : Id.CompareTo(o.Id);
        public bool Equals(UnitKey o) => Side == o.Side && Id == o.Id;
        public override bool Equals(object obj) => obj is UnitKey k && Equals(k);
        public override int GetHashCode() => (int)Side * 397 ^ Id;
        public static bool operator ==(UnitKey a, UnitKey b) => a.Equals(b);
        public static bool operator !=(UnitKey a, UnitKey b) => !a.Equals(b);
        public override string ToString() => (Side == BattleSide.Resident ? "R" : "E") + Id;
    }

    /// <summary>전투 유닛 하나: 이동·체력·공격 상태.</summary>
    public sealed class BattleUnit
    {
        public UnitKey Key { get; }
        public CombatProfile Profile { get; }
        public Vec2 Position { get; internal set; }
        /// <summary>타일/초 (방어구 배율 적용).</summary>
        public float Speed { get; }
        public float Hp { get; internal set; }
        /// <summary>체력 0 = 빈사(03 3.9). 움직이지도 공격하지도 않는다.</summary>
        public bool Down { get; internal set; }
        /// <summary>동요(공포 단계 5). 명중 −0.10.</summary>
        public bool Agitated { get; set; }
        /// <summary>공격 대상. 주민·적 결정 단계가 고른다.</summary>
        public UnitKey? Target { get; set; }
        /// <summary>이 스텝부터 다시 공격할 수 있다(간격은 스텝 수로 올림, 실수 시각 오차가 쌓이지 않게).</summary>
        public long NextAttackStep { get; internal set; }
        /// <summary>남은 경로(다음 칸부터). 비었으면 서 있다.</summary>
        internal readonly List<Tile> Path = new List<Tile>();
        internal int PathIndex;
        public Tile? Destination { get; internal set; }
        public bool Moving => PathIndex < Path.Count;
        public Tile Tile => Position.Tile;

        internal BattleUnit(UnitKey key, Vec2 position, CombatProfile profile)
        {
            Key = key;
            Position = position;
            Profile = profile;
            Speed = profile.Speed;
            Hp = profile.MaxHp;
        }
    }

    /// <summary>전투 스텝 단계 (06 6.6 처리 순서).</summary>
    public enum BattleStage { Commands, ResidentDecisions, EnemyDecisions, Movement, Attacks, Damage, Fear, EndCheck }

    /// <summary>한 번의 공격 판정 결과 (06 6.6 구현 규칙).</summary>
    public readonly struct AttackResult
    {
        public readonly UnitKey Attacker;
        public readonly UnitKey Target;
        public readonly bool Hit;
        public readonly float Damage;
        public readonly float Chance;

        public AttackResult(UnitKey attacker, UnitKey target, bool hit, float damage, float chance)
        {
            Attacker = attacker;
            Target = target;
            Hit = hit;
            Damage = damage;
            Chance = chance;
        }
    }

    public interface IBattleSystem
    {
        void Step(BattleSim battle);
    }

    /// <summary>
    /// 전투 한 번의 상태와 고정 스텝 (06 6.6 구현 규칙). 순수 C#, 결정론.
    /// 단계마다 처리기를 등록하고, Step()이 BattleStage 순서대로 부른다.
    /// </summary>
    public sealed class BattleSim
    {
        public static readonly IReadOnlyList<BattleStage> Order = (BattleStage[])Enum.GetValues(typeof(BattleStage));

        readonly List<BattleUnit> _units = new List<BattleUnit>(); // 늘 UnitKey 순
        readonly List<IBattleSystem>[] _systems;
        int _nextEnemy = 1;

        readonly HashSet<Tile> _cover = new HashSet<Tile>();
        internal readonly List<AttackResult> PendingAttacks = new List<AttackResult>();

        public GameData Data { get; }
        public Pcg32 Rng { get; }
        public BattleBalance Balance { get; }
        public FortressMap Map { get; }
        public WalkableGrid Grid => Map.Grid;
        public Pathfinder Pathfinder { get; }
        public long StepCount { get; private set; }
        public float Time => StepCount * Balance.StepSeconds;
        public IReadOnlyList<BattleUnit> Units => _units;
        /// <summary>이번 스텝의 공격 판정 결과(판정 순서). 다음 스텝의 공격 단계에서 비운다.</summary>
        public IReadOnlyList<AttackResult> LastAttacks => PendingAttacks;
        /// <summary>엄폐 칸: 성벽 구역 슬롯과 망루 칸.</summary>
        public bool InCover(Tile t) => _cover.Contains(t);

        /// <summary>테스트·디버그: 이번 스텝에 돈 단계(처리기가 없어도 기록).</summary>
        public event Action<BattleStage> StageRan;

        /// <param name="rng">Combat 스트림 (world.Rng[RngStream.Combat]).</param>
        public BattleSim(FortressMap map, GameData data, Pcg32 rng)
        {
            Map = map;
            Data = data;
            Rng = rng;
            Balance = data.Balance.Battle ?? new BattleBalance();
            Pathfinder = new Pathfinder(map.Grid);
            _systems = new List<IBattleSystem>[Order.Count];
            for (int i = 0; i < _systems.Length; i++) _systems[i] = new List<IBattleSystem>();
            foreach (var z in map.Def.Zones)
                if (z.Kind == ZoneKinds.Wall) foreach (var s in z.Slots) _cover.Add(Tile.From(s));
            foreach (var t in map.Def.Towers) _cover.Add(Tile.From(t.Pos));
            Register(BattleStage.Movement, new BattleMovement());
            Register(BattleStage.Attacks, new BattleAttacks());
            Register(BattleStage.Damage, new BattleDamage());
        }

        /// <summary>초 → 스텝 수(올림). 0.05초의 배수는 정확히 맞춘다.</summary>
        public long StepsFor(float seconds) => Math.Max(1L, (long)Math.Ceiling(seconds / Balance.StepSeconds - 1e-4));

        public void Register(BattleStage stage, IBattleSystem system) => _systems[(int)stage].Add(system);

        public BattleUnit AddResident(Character c) =>
            Insert(new BattleUnit(UnitKey.Resident(c.Id), Vec2.Of(c.Position), CombatProfile.ForResident(c, Data)));

        public BattleUnit AddEnemy(Tile at, CombatProfile profile) => Insert(new BattleUnit(UnitKey.Enemy(_nextEnemy++), Vec2.Of(at), profile));

        BattleUnit Insert(BattleUnit unit)
        {
            if (Unit(unit.Key) != null) throw new InvalidOperationException($"유닛 {unit.Key}가 이미 있습니다");
            int i = 0;
            while (i < _units.Count && _units[i].Key.CompareTo(unit.Key) < 0) i++;
            _units.Insert(i, unit);
            return unit;
        }

        public BattleUnit Unit(UnitKey key)
        {
            foreach (var u in _units) if (u.Key == key) return u;
            return null;
        }

        /// <summary>목적지를 정한다. 선 칸에서 닿지 않으면 false(무시).</summary>
        public bool MoveTo(UnitKey key, Tile goal)
        {
            var u = Unit(key);
            if (u == null) return false;
            var path = Pathfinder.FindPath(u.Tile, goal);
            if (path == null) return false;
            u.Path.Clear();
            u.Path.AddRange(path);
            u.PathIndex = 0;
            u.Destination = goal;
            return true;
        }

        public void Step()
        {
            foreach (var stage in Order)
            {
                foreach (var s in _systems[(int)stage]) s.Step(this);
                StageRan?.Invoke(stage);
            }
            StepCount++;
        }

        /// <summary>위치 기록 해시 (6.14 단계 2 완료 기준).</summary>
        public ulong Hash()
        {
            var sb = new StringBuilder();
            sb.Append(StepCount).Append('|');
            foreach (var u in _units)
                sb.Append(u.Key).Append(':')
                  .Append(BitConverter.SingleToInt32Bits(u.Position.X).ToString("x8"))
                  .Append(BitConverter.SingleToInt32Bits(u.Position.Y).ToString("x8"))
                  .Append(u.PathIndex).Append('/').Append(u.Path.Count)
                  .Append('h').Append(BitConverter.SingleToInt32Bits(u.Hp).ToString("x8"))
                  .Append(u.Down ? 'D' : '-')
                  .Append('a').Append(u.NextAttackStep).Append(';');
            return Run.StateHasher.Fnv1a64(Encoding.UTF8.GetBytes(sb.ToString()));
        }
    }
}
