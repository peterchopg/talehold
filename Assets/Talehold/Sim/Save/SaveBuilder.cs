using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Events;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;

namespace Talehold.Sim.Save
{
    /// <summary>런을 만든 설정 (08 8.8): 불러오기는 같은 설정으로 런을 다시 만든다.</summary>
    public sealed class RunSetup
    {
        public ulong Seed { get; internal set; }
        public string Map { get; internal set; }
        public string Campaign { get; internal set; }
        public RunPhase StartPhase { get; internal set; }
        public bool Tutorial { get; internal set; }
        public string LordName { get; internal set; }
        public IReadOnlyList<int> Rerolls { get; internal set; }
        /// <summary>시험용 시작 시설 (RunOptions.PrebuiltFacilities). 게임에서는 null.</summary>
        public IReadOnlyList<string> PrebuiltFacilities { get; internal set; }
    }

    /// <summary>입력 기록 (08 8.8 구현 규칙). 넣는 순간 DTO로 옮겨 둔다.</summary>
    public sealed class InputLog
    {
        readonly List<SaveInput> _items = new List<SaveInput>();
        public IReadOnlyList<SaveInput> Items => _items;
        internal void Add(SaveInput input) => _items.Add(input);
    }

    public sealed class SaveLoadException : Exception
    {
        /// <summary>err.save_* 문구 키.</summary>
        public string ErrorKey { get; }
        public SaveLoadException(string errorKey, string message) : base(message) => ErrorKey = errorKey;
    }

    /// <summary>
    /// 저장 ↔ Sim (08 8.8 구현 규칙, 입력 기록 방식). Command 타입은 코드라 여기서 타입으로 나눈다(데이터 ID 분기 아님).
    /// </summary>
    public static class SaveBuilder
    {
        /// <summary>저장 형식·규칙 코드 버전. 재실행 결과가 달라지는 변경이면 올린다.</summary>
        public const int Version = 6; // 6: 성주의 짬·자리 (24장 단계 1a, 24.14)
        const string BattlePrefix = "battle.";
        /// <summary>SaveBuilder가 모르는 입력의 종류 앞에 붙는다.</summary>
        public const string Unsupported = "?";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ---------- 입력 → DTO ----------

        public static SaveInput ToInput(Command c, long at)
        {
            var i = new SaveInput { At = at, Kind = c.GetType().Name };
            switch (c)
            {
                case AcknowledgeCommand _:
                case Economy.CancelTimberContractCommand _:
                case ConfirmDeploymentCommand _:
                    break;
                case AssignJobCommand a:
                    i.Args.Add(Id(a.Character)); i.Args.Add(a.Job);
                    break;
                case SetFarmPreferenceCommand farm:
                    i.Args.Add(farm.Crop);
                    break;
                case Fortress.OrderBuildCommand ob:
                    i.Args.Add(ob.Facility);
                    if (ob.Anchor is Tile buildAnchor)
                    {
                        i.Args.Add(buildAnchor.X.ToString(Inv)); i.Args.Add(buildAnchor.Y.ToString(Inv));
                    }
                    break;
                case Fortress.OrderMoveFacilityCommand move:
                    i.Args.Add(move.Facility);
                    i.Args.Add(move.Anchor.X.ToString(Inv)); i.Args.Add(move.Anchor.Y.ToString(Inv));
                    break;
                case Fortress.OrderUpgradeCommand ou:
                    i.Args.Add(ou.Facility);
                    break;
                case ChooseDecisionCommand d:
                    i.Args.Add(d.Decision.ToString(Inv)); i.Args.Add(d.Choice);
                    break;
                case DebugMoveCommand m:
                    i.Args.Add(Id(m.Character)); i.Args.Add(m.Destination.X.ToString(Inv)); i.Args.Add(m.Destination.Y.ToString(Inv));
                    break;
                case Economy.SetGatherAreaCommand preference: i.Args.Add(preference.AreaId); break;
                case Economy.PostTimberContractCommand contract:
                    i.Args.Add(contract.AreaId); i.Args.Add(contract.Quantity.ToString(Inv)); i.Args.Add(contract.UnitPrice.ToString(Inv));
                    if (contract.Kind != MapScenery.TreeKind) i.Args.Add(contract.Kind);
                    break;
                case Economy.OrderOutdoorGatherCommand outdoor:
                    if (outdoor.AreaId is string areaId) i.Args.Add(areaId);
                    else { i.Args.Add(outdoor.Tile.X.ToString(Inv)); i.Args.Add(outdoor.Tile.Y.ToString(Inv)); }
                    break;
                case OrderTerrainWorkCommand terrainWork:
                    i.Args.Add(((int)terrainWork.Job).ToString(Inv));
                    break;
                case ClearSceneryCommand clear:
                    i.Args.Add(clear.Tile.X.ToString(Inv)); i.Args.Add(clear.Tile.Y.ToString(Inv));
                    break;
                case Economy.SetPolicyCommand pol:
                    i.Args.Add(pol.Policy); i.Args.Add(pol.Option);
                    break;
                case Economy.OrderStockpileCommand stock:
                    i.Args.Add(stock.Item); i.Args.Add(stock.Quantity.ToString(Inv));
                    if (stock.Seller.HasValue) i.Args.Add(stock.Seller.Value.Value.ToString(Inv));
                    break;
                case Economy.OrderTimberSearchCommand _:
                case Economy.OrderHerbSearchCommand _:
                case Economy.ImproveHaulToolsCommand _:
                    break;
                case Lord.HoldOccasionCommand hold: // 24.14: 종류, 참석자 수, 참석자(넣은 순서), 시설, 갈래, 인용 사실, 약속 종류, 다른 주민. 없으면 빈 칸
                    i.Args.Add(hold.Kind ?? "");
                    i.Args.Add(hold.Participants.Count.ToString(Inv));
                    foreach (var guest in hold.Participants) i.Args.Add(Id(guest));
                    i.Args.Add(hold.Facility ?? ""); i.Args.Add(hold.Option ?? "");
                    i.Args.Add(hold.Cite.IsValid ? hold.Cite.Value.ToString(Inv) : "");
                    i.Args.Add(hold.Promise ?? "");
                    i.Args.Add(hold.Subject.HasValue ? Id(hold.Subject.Value) : "");
                    break;
                case SaveDeploymentCommand s:
                    foreach (var e in s.Plan.Entries) i.Args.Add("e|" + Id(e.Resident) + "|" + e.Zone + "|" + e.Slot.ToString(Inv));
                    foreach (var kv in s.Plan.Leaders) i.Args.Add("l|" + kv.Key + "|" + Id(kv.Value));
                    foreach (var kv in s.Plan.Engagements) i.Args.Add("g|" + kv.Key + "|" + kv.Value);
                    break;
                default:
                    i.Kind = Unsupported + i.Kind; // 테스트 전용 Command 등. 이런 입력이 있는 런은 저장하지 않는다
                    break;
            }
            return i;
        }

        public static SaveInput ToInput(BattleCommand c, long at)
        {
            var i = new SaveInput { At = at, Kind = BattlePrefix + c.GetType().Name };
            switch (c)
            {
                case SetEngagementCommand e: i.Args.Add(e.Zone); i.Args.Add(e.Engagement); break;
                case TargetEnemyCommand t: i.Args.Add(t.Zone); i.Args.Add(((int)t.Enemy.Side).ToString(Inv)); i.Args.Add(t.Enemy.Id.ToString(Inv)); break;
                case MoveSquadCommand m: i.Args.Add(m.Zone); i.Args.Add(m.ToZone); break;
                case EmergencyOrderCommand o: i.Args.Add(Id(o.Resident)); i.Args.Add(o.Order); i.Args.Add(o.Target.HasValue ? Id(o.Target.Value) : ""); break;
                default: i.Kind = Unsupported + i.Kind; break;
            }
            return i;
        }

        // ---------- DTO → 입력 ----------

        public static bool IsBattle(SaveInput i) => i.Kind.StartsWith(BattlePrefix, StringComparison.Ordinal);

        public static Command ToCommand(SaveInput i)
        {
            var a = i.Args;
            switch (i.Kind)
            {
                case nameof(AcknowledgeCommand): return new AcknowledgeCommand();
                case nameof(ConfirmDeploymentCommand): return new ConfirmDeploymentCommand();
                case nameof(AssignJobCommand): return new AssignJobCommand(Char(a[0]), a[1]);
                case nameof(SetFarmPreferenceCommand): return new SetFarmPreferenceCommand(a[0]);
                case nameof(Fortress.OrderBuildCommand): return new Fortress.OrderBuildCommand(a[0],
                    a.Count == 1 ? (Tile?)null : new Tile(int.Parse(a[1], Inv), int.Parse(a[2], Inv)));
                case nameof(Fortress.OrderMoveFacilityCommand): return new Fortress.OrderMoveFacilityCommand(a[0],
                    new Tile(int.Parse(a[1], Inv), int.Parse(a[2], Inv)));
                case nameof(Fortress.OrderUpgradeCommand): return new Fortress.OrderUpgradeCommand(a[0]);
                case nameof(ChooseDecisionCommand): return new ChooseDecisionCommand(int.Parse(a[0], Inv), a[1]);
                case nameof(DebugMoveCommand): return new DebugMoveCommand(Char(a[0]), new Tile(int.Parse(a[1], Inv), int.Parse(a[2], Inv)));
                case nameof(Economy.SetGatherAreaCommand): return new Economy.SetGatherAreaCommand(a[0]);
                case nameof(Economy.PostTimberContractCommand): return new Economy.PostTimberContractCommand(a[0], int.Parse(a[1], Inv), int.Parse(a[2], Inv), a.Count > 3 ? a[3] : MapScenery.TreeKind);
                case nameof(Economy.CancelTimberContractCommand): return new Economy.CancelTimberContractCommand();
                case nameof(Economy.OrderOutdoorGatherCommand): return a.Count == 1
                    ? new Economy.OrderOutdoorGatherCommand(a[0])
                    : new Economy.OrderOutdoorGatherCommand(new Tile(int.Parse(a[0], Inv), int.Parse(a[1], Inv)));
                case nameof(OrderTerrainWorkCommand): return new OrderTerrainWorkCommand((TerrainJob)int.Parse(a[0], Inv));
                case nameof(ClearSceneryCommand): return new ClearSceneryCommand(new Tile(int.Parse(a[0], Inv), int.Parse(a[1], Inv)));
                case nameof(Economy.SetPolicyCommand): return new Economy.SetPolicyCommand(a[0], a[1]);
                case nameof(Economy.OrderStockpileCommand): return new Economy.OrderStockpileCommand(a[0], int.Parse(a[1], Inv), a.Count > 2 ? new CharacterId(int.Parse(a[2], Inv)) : (CharacterId?)null);
                case nameof(Economy.OrderTimberSearchCommand): return new Economy.OrderTimberSearchCommand();
                case nameof(Economy.OrderHerbSearchCommand): return new Economy.OrderHerbSearchCommand();
                case nameof(Economy.ImproveHaulToolsCommand): return new Economy.ImproveHaulToolsCommand();
                case nameof(Lord.HoldOccasionCommand): return HoldOccasion(a);
                case nameof(SaveDeploymentCommand):
                    var plan = new DeploymentPlan();
                    foreach (var line in a)
                    {
                        var p = line.Split('|');
                        if (p[0] == "e") plan.Add(Char(p[1]), p[2], int.Parse(p[3], Inv));
                        else if (p[0] == "l") plan.Leaders[p[1]] = Char(p[2]);
                        else if (p[0] == "g") plan.Engagements[p[1]] = p[2];
                    }
                    return new SaveDeploymentCommand(plan);
                default: throw new SaveLoadException("err.save_corrupt", $"알 수 없는 입력 '{i.Kind}'");
            }
        }

        public static BattleCommand ToBattleCommand(SaveInput i)
        {
            var a = i.Args;
            switch (i.Kind.Substring(BattlePrefix.Length))
            {
                case nameof(SetEngagementCommand): return new SetEngagementCommand(a[0], a[1]);
                case nameof(TargetEnemyCommand): return new TargetEnemyCommand(a[0], new UnitKey((BattleSide)int.Parse(a[1], Inv), int.Parse(a[2], Inv)));
                case nameof(MoveSquadCommand): return new MoveSquadCommand(a[0], a[1]);
                case nameof(EmergencyOrderCommand): return new EmergencyOrderCommand(Char(a[0]), a[1], a[2].Length == 0 ? (CharacterId?)null : Char(a[2]));
                default: throw new SaveLoadException("err.save_corrupt", $"알 수 없는 전투 입력 '{i.Kind}'");
            }
        }

        /// <summary>HoldOccasion 인자 (24.14 차례). 빈 칸은 없음.</summary>
        static Command HoldOccasion(IReadOnlyList<string> a)
        {
            int n = int.Parse(a[1], Inv);
            var guests = new List<CharacterId>(n);
            for (int k = 0; k < n; k++) guests.Add(Char(a[2 + k]));
            int at = 2 + n;
            string cite = a[at + 2], subject = a[at + 4];
            return new Lord.HoldOccasionCommand(a[0], guests, a[at], a[at + 1],
                cite.Length == 0 ? default : new EntryId(int.Parse(cite, Inv)), a[at + 3],
                subject.Length == 0 ? (CharacterId?)null : Char(subject));
        }

        static string Id(CharacterId c) => c.Value.ToString(Inv);
        static CharacterId Char(string s) => new CharacterId(int.Parse(s, Inv));

        // ---------- 저장·불러오기 ----------

        public static SaveData Build(World world, GameData data, double playSeconds = 0)
        {
            var setup = world.Setup ?? throw new InvalidOperationException("NewRun으로 만든 런만 저장할 수 있습니다");
            foreach (var i in world.Inputs.Items)
                if (i.Kind.StartsWith(Unsupported, StringComparison.Ordinal))
                    throw new NotSupportedException($"저장할 수 없는 입력 {i.Kind.Substring(1)} (SaveBuilder에 추가)");
            var save = new SaveData
            {
                Version = Version,
                DataHash = data.ContentHashHex,
                Seed = setup.Seed,
                Map = setup.Map,
                Campaign = setup.Campaign,
                StartPhase = setup.StartPhase.ToString(),
                Tutorial = setup.Tutorial,
                LordName = setup.LordName,
                DebugUsed = world.Run.DebugUsed,
                Chapter = MenuChapter(world, data),
                NextWaveDay = world.Waves.Where(w => !w.Fought).OrderBy(w => w.Tick).Select(w => w.Def.Day).FirstOrDefault(),
                Rerolls = setup.Rerolls?.ToList() ?? new List<int>(),
                PrebuiltFacilities = setup.PrebuiltFacilities?.ToList(),
                OldGrowth = world.Map.Def.OldGrowth,
                Terrain = world.Map.Def.Terrain,
                Ticks = world.Ticks,
                TerrainWorkHash = world.Map.Def.Terrain == null ? null : data.TerrainWorkHash,
                StateHash = StateHasher.HashText(world),
                Day = world.Clock.Day,
                PlaySeconds = playSeconds,
            };
            save.Inputs.AddRange(world.Inputs.Items);
            return save;
        }

        static int MenuChapter(World world, GameData data)
        {
            var campaign = string.IsNullOrEmpty(world.Setup?.Campaign) ? null : data.Campaign(world.Setup.Campaign);
            return Chapters.Index(world, campaign);
        }

        /// <summary>같은 설정으로 런을 만들고 입력을 같은 틱에 다시 넣어 저장 시점까지 돌린다. 안 되면 SaveLoadException.</summary>
        public static World Load(GameData data, SaveData save)
        {
            if (save.Version != Version) throw new SaveLoadException("err.save_version", $"저장 버전 {save.Version} ≠ {Version}");
            if (save.DataHash != data.ContentHashHex) throw new SaveLoadException("err.save_data", "데이터가 저장 때와 다릅니다");
            if (save.Terrain != null && save.TerrainWorkHash != data.TerrainWorkHash)
                throw new SaveLoadException("err.save_data", "지형 작업의 규칙이 저장 때와 다릅니다");
            if (!Enum.TryParse(save.StartPhase, out RunPhase phase)) throw new SaveLoadException("err.save_corrupt", "시작 단계");

            World world;
            try
            {
                world = NewRun.Create(data, save.Seed, save.Map, phase, save.Campaign, new RunOptions
                {
                    Tutorial = save.Tutorial, LordName = save.LordName, Rerolls = save.Rerolls,
                    PrebuiltFacilities = save.PrebuiltFacilities, SavedOldGrowth = save.OldGrowth, SavedTerrain = save.Terrain
                });
            }
            catch (InvalidDataException e)
            {
                throw new SaveLoadException("err.save_corrupt", e.Message);
            }
            if (save.DebugUsed) world.Run.MarkDebugUsed(); // Command 밖의 디버그 표시 (08 8.8)
            int next = 0;
            var inputs = save.Inputs;
            for (int k = 1; k < inputs.Count; k++)
                if (inputs[k].At < inputs[k - 1].At) throw new SaveLoadException("err.save_corrupt", "입력 순서");
            while (world.Ticks < save.Ticks)
            {
                while (next < inputs.Count && inputs[next].At == world.Ticks)
                {
                    var i = inputs[next++];
                    if (IsBattle(i))
                    {
                        if (world.Battle == null) throw new SaveLoadException("err.save_mismatch", "전투가 없는 때의 전투 입력");
                        world.Battle.Enqueue(ToBattleCommand(i));
                    }
                    else world.Enqueue(ToCommand(i));
                }
                world.Tick();
            }
            while (next < inputs.Count && inputs[next].At == world.Ticks) // 저장 직전에 넣고 아직 처리되지 않은 입력
            {
                var i = inputs[next++];
                if (IsBattle(i)) world.Battle?.Enqueue(ToBattleCommand(i));
                else world.Enqueue(ToCommand(i));
            }
            if (next != inputs.Count) throw new SaveLoadException("err.save_corrupt", "저장 시점 뒤의 입력");
            if (StateHasher.HashText(world) != save.StateHash) throw new SaveLoadException("err.save_mismatch", "다시 돌린 상태가 저장 때와 다릅니다");
            return world;
        }
    }
}
