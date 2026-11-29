using System;
using System.Collections.Generic;
using System.Linq;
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
        /// <summary>체력 0 = 빈사(03 3.9). 움직이지도 공격하지도 않는다. 퇴각해 빠진 적도 Down이다(Escaped).</summary>
        public bool Down { get; internal set; }
        /// <summary>퇴각해 맵에서 빠진 적 (06 6.9). 처치로 세지 않는다.</summary>
        public bool Escaped { get; internal set; }
        /// <summary>동요(공포 단계 5). 명중 −0.10.</summary>
        public bool Agitated { get; set; }
        /// <summary>공격 대상. 주민·적 결정 단계가 고른다.</summary>
        public UnitKey? Target { get; set; }
        /// <summary>적의 상태 기계. 주민은 null.</summary>
        public EnemyBrain Enemy { get; internal set; }
        /// <summary>주민 유닛의 캐릭터. 적은 null.</summary>
        public Character Character { get; internal set; }
        /// <summary>배치 구역 ID와 슬롯(주민). 없으면 null.</summary>
        public string Zone { get; internal set; }
        public Tile? Slot { get; internal set; }
        /// <summary>공포 0~100 (06 6.7). 최고값은 전투 뒤 스트레스에 쓴다.</summary>
        public float Fear { get; internal set; }
        public float MaxFear { get; internal set; }
        /// <summary>0 침착, 1 동요, 2 공황 직전, 3 붕괴.</summary>
        public int FearStage { get; internal set; }
        /// <summary>지금 전투 행동 ID (B1~B10). 없으면 null.</summary>
        public string ActionId { get; internal set; }
        public UnitKey? ActionTarget { get; internal set; }
        /// <summary>살아 있는 긴급 명령 종류(retreat·stand·rescue). 없으면 null.</summary>
        public string Emergency { get; internal set; }
        public UnitKey? EmergencyTarget { get; internal set; }
        public long EmergencyUntil { get; internal set; }
        /// <summary>분대 이동 명령을 받아 새 슬롯으로 가는 중 (self.moveOrder).</summary>
        public bool MoveOrder { get; internal set; }
        /// <summary>이 주민이 받은 마지막 명령 사실 (명령 압력 요인의 출처).</summary>
        public EntryId LastOrderFact { get; internal set; }
        /// <summary>다음 스텝에 다시 고른다 (04 4.2 인터럽트).</summary>
        public bool Interrupt { get; internal set; }
        public long NextDecisionStep { get; internal set; }
        public float HpRatio => Profile.MaxHp <= 0f ? 0f : Hp / Profile.MaxHp;

        /// <summary>이 전투에서 받은 피해 합 (경상 판정, 03 3.9).</summary>
        public float DamageTaken { get; internal set; }
        /// <summary>이 전투에서 쓰러뜨린 상대 수 (03 3.13 명성·영웅의 순간).</summary>
        public int Kills { get; internal set; }
        /// <summary>지금 행동을 Heroic 조건(12.9)에서 골랐다.</summary>
        public bool ActionHeroic { get; internal set; }
        /// <summary>이동 중 거의 움직이지 못한 연속 스텝 수.</summary>
        internal int StuckSteps;

        internal void StopMoving()
        {
            Path.Clear();
            PathIndex = 0;
            Destination = null;
        }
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

    public enum Structure { None, Gate, Keep }

    /// <summary>성문·성채 피해 한 번 (명중 판정 없음).</summary>
    public readonly struct StructureHit
    {
        public readonly UnitKey Attacker;
        public readonly Structure Target;
        public readonly float Damage;

        public StructureHit(UnitKey attacker, Structure target, float damage)
        {
            Attacker = attacker;
            Target = target;
            Damage = damage;
        }
    }

    sealed class SpawnStep : IBattleSystem
    {
        public void Step(BattleSim battle) => battle.SpawnDue();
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
        readonly HashSet<Tile> _ladders = new HashSet<Tile>();
        readonly HashSet<Tile> _keepArea = new HashSet<Tile>();
        internal readonly List<AttackResult> PendingAttacks = new List<AttackResult>();
        internal readonly List<StructureHit> PendingStructureHits = new List<StructureHit>();
        internal readonly List<UnitKey> DownedThisStep = new List<UnitKey>();

        /// <summary>구원 성공 기록 (06 6.11 기억 생성): 구원자, 대상, Heroic.</summary>
        public List<(CharacterId rescuer, CharacterId rescued, bool heroic)> Rescues { get; } = new List<(CharacterId, CharacterId, bool)>();
        /// <summary>교전 씬 판정 (06 6.15). 생긴 순서. View는 새 항목이 생기면 교전 씬을 연다.</summary>
        public List<BattleMoment> Moments { get; } = new List<BattleMoment>();
        /// <summary>주민이 쓰러진 기록: 쓰러진 주민, 목격자, 그때 근처에서 도주 중이던 주민.</summary>
        public List<(CharacterId down, List<CharacterId> witnesses, List<CharacterId> fleers)> ResidentDowns { get; } = new List<(CharacterId, List<CharacterId>, List<CharacterId>)>();

        /// <summary>그 유닛의 지금 행동의 실행 종류 (actions.json battleExec). 없으면 null.</summary>
        public string ExecOf(BattleUnit u) => u.ActionId == null ? null : Data?.Actions.Find(a => a.Id == u.ActionId)?.BattleExec;
        readonly SortedDictionary<string, Squad> _squads = new SortedDictionary<string, Squad>(StringComparer.Ordinal);
        readonly List<BattleCommand> _pendingCommands = new List<BattleCommand>();
        internal readonly List<BattleCommandResult> CommandResults = new List<BattleCommandResult>();
        readonly List<(UnitKey unit, string action, long step)> _refusals = new List<(UnitKey, string, long)>();
        int _commandSequence;
        WalkableGrid _grid;

        /// <summary>관계·결속도를 읽는 런. 없으면(단위 테스트) 관계 항은 0.</summary>
        public World World { get; }
        public GameData Data { get; }
        public Pcg32 Rng { get; }
        public BattleBalance Balance { get; }
        public FortressMap Map { get; }
        /// <summary>전투용 통행 격자: 성문이 닫혀 있으면 gatePassage가 막힌다.</summary>
        public WalkableGrid Grid => _grid;
        public Pathfinder Pathfinder { get; private set; }
        public float GateHp { get; private set; }
        public bool GateOpen { get; private set; }
        public float KeepHp { get; private set; }
        public bool KeepFallen { get; private set; }
        /// <summary>사다리 시간 배율 (성벽 보강 ×1.5, 6.3).</summary>
        public float LadderTimeMultiplier { get; set; } = 1f;
        public IReadOnlyList<StructureHit> LastStructureHits => PendingStructureHits;
        /// <summary>이번 스텝에 쓰러진 유닛.</summary>
        public IReadOnlyList<UnitKey> LastDowned => DownedThisStep;
        public bool HasLadder(Tile point) => _ladders.Contains(point);
        internal void PlaceLadder(Tile point) => _ladders.Add(point);
        public bool InKeep(Tile t) => _keepArea.Contains(t);
        /// <summary>남은 지휘력 포인트 (06 6.6). 전투마다 balance.battle.orders.commandPoints로 시작.</summary>
        public int CommandPoints { get; set; }
        /// <summary>전투가 끝났다 (종료 판정, 단계 7). 끝난 뒤의 명령은 거절한다.</summary>
        public bool Over { get; internal set; }
        public BattleOutcome Outcome { get; internal set; }
        /// <summary>적 사기 (06 6.9). EndCheck 단계에서 스텝마다 계산.</summary>
        public float Morale { get; internal set; } = 100f;
        /// <summary>지금까지 등장한 적 수 (사망 비율의 분모).</summary>
        public int EnemiesSpawned { get; private set; }
        /// <summary>이 전투의 캠페인 웨이브. 없으면 null(시스템 테스트).</summary>
        public WavePlan Wave { get; internal set; }
        readonly List<(long step, EnemyDef def, string approach)> _spawns = new List<(long, EnemyDef, string)>();
        /// <summary>아직 등장하지 않은 적 수. 남아 있으면 승리하지 않는다.</summary>
        public int PendingSpawns => _spawns.Count;

        /// <summary>웨이브 등장 (06 6.9 구현 규칙): 방향마다 데이터 순서로 2~4명씩 묶어 k번째 묶음을 k × 3초에.</summary>
        public void ScheduleWave(WavePlan wave)
        {
            Wave = wave;
            var b = Balance.Waves;
            foreach (var dir in wave.Approaches)
            {
                var units = wave.Units.Where(u => u.Approach == dir).ToList();
                int i = 0, group = 0;
                while (i < units.Count)
                {
                    int size = Rng.Range(b.GroupMin, b.GroupMax + 1);
                    long at = StepCount + group * StepsFor(b.GroupSeconds);
                    for (int k = 0; k < size && i < units.Count; k++, i++) _spawns.Add((at, Data.Enemy(units[i].Enemy), dir));
                    group++;
                }
            }
            var ordered = _spawns.OrderBy(x => x.step).ToList(); // 안정 정렬: 같은 스텝이면 방향·데이터 순서
            _spawns.Clear();
            _spawns.AddRange(ordered);
        }

        /// <summary>등장할 때가 된 적을 세운다 (Commands 단계, 명령 다음).</summary>
        internal void SpawnDue()
        {
            var due = new List<(long step, EnemyDef def, string approach)>();
            foreach (var s in _spawns) if (s.step <= StepCount) due.Add(s);
            if (due.Count == 0) return;
            foreach (var s in due) _spawns.Remove(s);
            foreach (var s in due) SpawnEnemy(s.def, s.approach);
        }

        /// <summary>약탈 상태 (06 6.10). 전투 시작 때의 재고를 기억한다.</summary>
        public BattleLoot Loot { get; private set; }
        /// <summary>재고 키 → 이번 전투에서 빼앗긴 양 (여파가 웨이브 사실로 남긴다).</summary>
        public IReadOnlyDictionary<string, int> LootLost => Loot.Lost;
        /// <summary>적이 성 안에 들어온 적이 있다 (웨이브 피해, 6.10).</summary>
        public bool EnemiesEnteredTown { get; internal set; }
        public IReadOnlyList<BattleCommandResult> LastCommandResults => CommandResults;
        /// <summary>명령 거부 (04 4.9): 유닛, 고른 행동, 스텝.</summary>
        public IReadOnlyList<(UnitKey unit, string action, long step)> Refusals => _refusals;
        internal void AddRefusal(UnitKey u, string action) => _refusals.Add((u, action, StepCount));

        public void Enqueue(BattleCommand command)
        {
            World?.RecordBattleInput(command); // 입력 기록 (08 8.8)
            command.Sequence = ++_commandSequence;
            _pendingCommands.Add(command);
        }

        internal List<BattleCommand> TakePendingCommands()
        {
            var list = new List<BattleCommand>(_pendingCommands);
            _pendingCommands.Clear();
            return list;
        }

        public Squad Squad(string zone) => zone != null && _squads.TryGetValue(zone, out var s) ? s : null;
        public IEnumerable<Squad> Squads => _squads.Values;

        /// <summary>그 구역 분대원 (유닛 순서, 쓰러진 사람 포함).</summary>
        public IEnumerable<BattleUnit> Members(string zone) => _units.Where(u => u.Key.Side == BattleSide.Resident && u.Zone == zone);

        /// <summary>분대장: 지정했고 쓰러지지 않았으면 그 사람, 아니면 지휘 기술 최고(같으면 유닛 순서).</summary>
        public BattleUnit Leader(string zone)
        {
            var squad = Squad(zone);
            if (squad == null) return null;
            if (squad.AssignedLeader.HasValue)
            {
                var l = Unit(squad.AssignedLeader.Value);
                if (l != null && !l.Down && l.Zone == zone) return l;
            }
            BattleUnit best = null;
            foreach (var u in Members(zone))
                if (!u.Down && (best == null || u.Profile.Skill("command") > best.Profile.Skill("command"))) best = u;
            return best;
        }

        public void SetLeader(string zone, UnitKey leader)
        {
            var squad = Squad(zone) ?? throw new ArgumentException($"분대 {zone}가 없습니다");
            squad.AssignedLeader = leader;
        }

        Squad EnsureSquad(string zone)
        {
            if (!_squads.TryGetValue(zone, out var s))
            {
                s = new Squad(zone, Balance.Orders.DefaultEngagement);
                _squads[zone] = s;
            }
            return s;
        }

        /// <summary>MoveSquad: 분대원을 새 구역에 넣고 슬롯을 유닛 순서대로 다시 준다. 슬롯에 닿을 때까지 moveOrder.</summary>
        internal void MoveSquad(string from, string to, List<BattleUnit> members)
        {
            var zone = Map.Def.Zones.Find(z => z.Id == to);
            var old = Squad(from);
            var squad = EnsureSquad(to);
            if (old != null && squad.Engagement == Balance.Orders.DefaultEngagement) squad.Engagement = old.Engagement;
            int used = Members(to).Count(u => u.Slot.HasValue);
            foreach (var u in members)
            {
                u.Zone = to;
                u.Slot = used < zone.Slots.Count ? Tile.From(zone.Slots[used++]) : (Tile?)null;
                u.MoveOrder = true;
            }
            if (!Members(from).Any()) _squads.Remove(from);
        }
        public long StepCount { get; private set; }
        public float Time => StepCount * Balance.StepSeconds;
        /// <summary>전투 1초 = 게임 1분 (02 2.8): 생활 1분에 해당하는 스텝 수.</summary>
        public long StepsPerGameMinute => Math.Max(1L, (long)Math.Round(1.0 / Balance.StepSeconds));
        public IReadOnlyList<BattleUnit> Units => _units;
        /// <summary>이번 스텝의 공격 판정 결과(판정 순서). 다음 스텝의 공격 단계에서 비운다.</summary>
        public IReadOnlyList<AttackResult> LastAttacks => PendingAttacks;
        /// <summary>엄폐 칸: 성벽 구역 슬롯과 망루 칸.</summary>
        public bool InCover(Tile t) => _cover.Contains(t);

        /// <summary>테스트·디버그: 이번 스텝에 돈 단계(처리기가 없어도 기록).</summary>
        public event Action<BattleStage> StageRan;

        /// <summary>런에 붙인 전투: 맵·Combat 스트림·관계를 World에서 읽는다.</summary>
        public BattleSim(World world, GameData data) : this(world.Map, data, world.Rng[RngStream.Combat])
        {
            World = world;
            Loot = new BattleLoot(this); // 런의 재고를 기억 (런이 없으면 빈 상태)
        }

        /// <param name="rng">Combat 스트림 (world.Rng[RngStream.Combat]).</param>
        public BattleSim(FortressMap map, GameData data, Pcg32 rng)
        {
            Map = map;
            Data = data;
            Rng = rng;
            Balance = data.Balance.Battle ?? new BattleBalance();
            var gate = map.Def.Zones.Find(z => z.Kind == ZoneKinds.Gate);
            GateHp = gate?.GateHp ?? 0;
            GateOpen = gate == null;
            KeepHp = map.Def.Keep.Hp;
            var area = map.Def.Keep.Area;
            if (area != null && area.Count == 2)
                for (int y = Math.Min(area[0][1], area[1][1]); y <= Math.Max(area[0][1], area[1][1]); y++)
                    for (int x = Math.Min(area[0][0], area[1][0]); x <= Math.Max(area[0][0], area[1][0]); x++)
                        _keepArea.Add(new Tile(x, y));
            CommandPoints = Balance.Orders.CommandPoints;
            Loot = new BattleLoot(this);
            BuildGrid();
            _systems = new List<IBattleSystem>[Order.Count];
            for (int i = 0; i < _systems.Length; i++) _systems[i] = new List<IBattleSystem>();
            foreach (var z in map.Def.Zones)
                if (z.Kind == ZoneKinds.Wall) foreach (var s in z.Slots) _cover.Add(Tile.From(s));
            foreach (var t in map.Def.Towers) _cover.Add(Tile.From(t.Pos));
            Register(BattleStage.Commands, new BattleCommands());
            Register(BattleStage.Commands, new SpawnStep());
            Register(BattleStage.ResidentDecisions, new ResidentBattleAI(data));
            Register(BattleStage.EnemyDecisions, new EnemyAI());
            Register(BattleStage.Movement, new BattleMovement());
            Register(BattleStage.Attacks, new BattleAttacks());
            Register(BattleStage.Damage, new BattleDamage());
            Register(BattleStage.Fear, new BattleFear());
            Register(BattleStage.Fear, new BattleMoments()); // 교전 씬 판정 (06 6.15): 공포가 갱신된 뒤
            Register(BattleStage.EndCheck, new BattleEnd());
        }

        void BuildGrid()
        {
            var src = Map.Grid;
            var cells = new bool[src.Width * src.Height];
            for (int i = 0; i < cells.Length; i++) cells[i] = src.IsWalkable(src.At(i));
            if (!GateOpen)
                foreach (var p in Map.Def.GatePassage)
                {
                    var t = Tile.From(p);
                    if (src.InBounds(t)) cells[src.Index(t)] = false;
                }
            _grid = new WalkableGrid(src.Width, src.Height, cells);
            Pathfinder = new Pathfinder(_grid);
        }

        /// <summary>성문이 열린다: 통로를 열고 이동 중인 유닛의 경로를 같은 목적지로 다시 구한다.</summary>
        internal void OpenGate()
        {
            if (GateOpen) return;
            GateOpen = true;
            GateHp = 0f;
            BuildGrid();
            foreach (var u in _units)
                if (u.Destination.HasValue) MoveTo(u.Key, u.Destination.Value);
        }

        internal void DamageGate(float amount)
        {
            if (GateOpen) return;
            GateHp -= amount;
            if (GateHp <= 0f) OpenGate();
        }

        internal void DamageKeep(float amount)
        {
            if (KeepFallen) return;
            KeepHp -= amount;
            if (KeepHp <= 0f)
            {
                KeepHp = 0f;
                KeepFallen = true;
            }
        }

        /// <summary>적을 접근로의 맵 안 첫 지점에 세우고 목표 구역을 정한다(6.9 구현 규칙).</summary>
        public BattleUnit SpawnEnemy(EnemyDef def, string approach)
        {
            if (!Map.Def.Approaches.TryGetValue(approach, out var points)) throw new ArgumentException($"접근로 '{approach}'가 없습니다");
            Tile? at = null;
            foreach (var p in points)
            {
                var t = Tile.From(p);
                if (_grid.IsWalkable(t)) { at = t; break; }
            }
            if (!at.HasValue) throw new InvalidOperationException($"접근로 {approach}에 맵 안 지점이 없습니다");
            var unit = AddEnemy(at.Value, CombatProfile.ForEnemy(def, Data));
            unit.Enemy = new EnemyBrain(def);
            EnemyAI.ChooseTarget(this, unit);
            return unit;
        }

        /// <summary>주민 유닛이 그 구역 슬롯 칸에 선 수.</summary>
        public int Deployed(ZoneDef zone)
        {
            int n = 0;
            foreach (var u in _units)
                if (u.Key.Side == BattleSide.Resident && !u.Down)
                    foreach (var s in zone.Slots)
                        if (u.Tile.X == s[0] && u.Tile.Y == s[1]) { n++; break; }
            return n;
        }

        /// <summary>초 → 스텝 수(올림). 0.05초의 배수는 정확히 맞춘다.</summary>
        public long StepsFor(float seconds) => Math.Max(1L, (long)Math.Ceiling(seconds / Balance.StepSeconds - 1e-4));

        public void Register(BattleStage stage, IBattleSystem system) => _systems[(int)stage].Add(system);

        public BattleUnit AddResident(Character c)
        {
            var unit = Insert(new BattleUnit(UnitKey.Resident(c.Id), Vec2.Of(c.Position), CombatProfile.ForResident(c, Data)));
            unit.Character = c;
            return unit;
        }

        /// <summary>주민을 배치 구역의 슬롯에 둔다 (배치 Command는 단계 6). 슬롯 번호가 없으면 구역만.</summary>
        public void Assign(UnitKey key, string zoneId, int slot = -1)
        {
            var u = Unit(key);
            var zone = Map.Def.Zones.Find(z => z.Id == zoneId);
            if (u == null || zone == null) throw new ArgumentException($"유닛 {key} 또는 구역 {zoneId}가 없습니다");
            u.Zone = zoneId;
            u.Slot = slot >= 0 && slot < zone.Slots.Count ? Tile.From(zone.Slots[slot]) : (Tile?)null;
            EnsureSquad(zoneId);
        }

        /// <summary>battle.momentum (06 6.7): 아군 생존 전투력 / (아군 + 적). 둘 다 0이면 0.5.</summary>
        public float Momentum()
        {
            float ally = 0f, enemy = 0f;
            foreach (var u in _units)
            {
                if (u.Down) continue;
                float power = u.Hp * u.Profile.Weapon.Damage / u.Profile.Weapon.Interval;
                if (u.Key.Side == BattleSide.Resident) ally += power;
                else enemy += power;
            }
            return ally + enemy <= 0f ? 0.5f : ally / (ally + enemy);
        }

        public BattleUnit AddEnemy(Tile at, CombatProfile profile)
        {
            EnemiesSpawned++;
            return Insert(new BattleUnit(UnitKey.Enemy(_nextEnemy++), Vec2.Of(at), profile));
        }

        /// <summary>퇴각 출구: 각 접근로의 맵 안 첫 지점(데이터 순서).</summary>
        public System.Collections.Generic.List<Tile> Exits()
        {
            var list = new List<Tile>();
            foreach (var kv in Map.Def.Approaches.OrderBy(k => k.Key, StringComparer.Ordinal)) // Dictionary 순서에 기대지 않는다
                foreach (var p in kv.Value)
                {
                    var t = Tile.From(p);
                    if (_grid.IsWalkable(t)) { list.Add(t); break; }
                }
            return list;
        }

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
                  .Append('a').Append(u.NextAttackStep)
                  .Append('f').Append(BitConverter.SingleToInt32Bits(u.Fear).ToString("x8")).Append(u.ActionId ?? "-")
                  .Append(u.Enemy == null ? "" : "s" + (int)u.Enemy.State + "@" + u.Enemy.StateUntil).Append(';');
            sb.Append("g").Append(BitConverter.SingleToInt32Bits(GateHp).ToString("x8")).Append(GateOpen ? 'O' : 'C')
              .Append("k").Append(BitConverter.SingleToInt32Bits(KeepHp).ToString("x8")).Append(_ladders.Count)
              .Append("c").Append(CommandPoints)
              .Append("m").Append(BitConverter.SingleToInt32Bits(Morale).ToString("x8")).Append((int)Outcome);
            foreach (var kv in Loot.Lost) sb.Append("|loot ").Append(kv.Key).Append('=').Append(kv.Value);
            foreach (var s in _squads.Values) sb.Append('|').Append(s.Zone).Append(':').Append(s.Engagement).Append(':').Append(s.TargetEnemy?.ToString() ?? "-");
            return Run.StateHasher.Fnv1a64(Encoding.UTF8.GetBytes(sb.ToString()));
        }
    }
}
