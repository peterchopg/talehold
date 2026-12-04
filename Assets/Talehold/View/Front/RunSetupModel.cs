using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Log;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;

namespace Talehold.View.Front
{
    /// <summary>
    /// 영주 이름과 런 준비 (22.5, 22.6). 순수 C#: 고른 값만 들고, 미리보기 세계는 NewRun.Create를 같은 인자로 불러 만든다.
    /// [부임한다]도 같은 Build를 부르므로 미리본 사람들과 실제 사람들이 다를 수 없다.
    /// </summary>
    public sealed class RunSetupModel
    {
        public const string BackstoryKind = "Backstory";

        readonly GameData _data;
        readonly List<int> _rerolls = new List<int>();

        public string LordName { get; private set; }
        public string CampaignId { get; private set; }
        public ulong Seed { get; private set; }
        public bool Tutorial { get; set; }
        public string TerrainChoice { get; set; } = "fixed";
        public bool GenerateOldGrowth
        {
            get => TerrainChoice == "old_growth";
            set => TerrainChoice = value ? "old_growth" : "fixed";
        }
        public IReadOnlyList<string> TerrainChoices => RegionalTerrain.Available(_data, Map, Campaign?.Id);
        public string SelectedTerrain => TerrainChoice == "auto" ? RegionalTerrain.Choose(_data, RunSeed, Map, Campaign?.Id)
            : TerrainChoices.Contains(TerrainChoice) ? TerrainChoice : null;
        public string FallbackMap { get; set; }
        public IReadOnlyList<int> Rerolls => _rerolls;

        public RunSetupModel(GameData data, string campaignId, ulong seed, bool tutorial)
        {
            _data = data;
            CampaignId = campaignId;
            Seed = seed;
            Tutorial = tutorial;
            LordName = DefaultLordName(data);
        }

        public CampaignDef Campaign => string.IsNullOrEmpty(CampaignId) ? null : _data.Campaign(CampaignId);

        /// <summary>고정 시드 캠페인(데모, 02 2.11)이면 시드를 바꿀 수 없다.</summary>
        public bool SeedLocked => Campaign?.Seed != null;

        /// <summary>실제로 쓰는 시드: 고정 시드 캠페인이면 그것.</summary>
        public ulong RunSeed => Campaign?.Seed ?? Seed;

        public string Map => Campaign?.Map ?? FallbackMap;

        public bool CanGenerateOldGrowth => _data.OldGrowth != null && _data.OldGrowth.Map == Map &&
            _data.OldGrowth.Campaigns.Contains(Campaign?.Id);

        public bool UsesOldGrowth => GenerateOldGrowth && CanGenerateOldGrowth;

        public int RerollsLeft => Math.Max(0, _data.Balance.Generation.StartingRerolls - _rerolls.Count);

        public static string DefaultLordName(GameData data) => data.Strings.Get("front.lord.default");

        /// <summary>이름 칸 (22.5): 줄바꿈·제어 문자를 빼고 앞뒤 공백을 자르고 최대 길이로. 비면 기본값.</summary>
        public static string CleanName(GameData data, string raw)
        {
            var sb = new StringBuilder();
            foreach (char ch in raw ?? "")
                if (!char.IsControl(ch)) sb.Append(ch);
            string name = sb.ToString().Trim();
            int max = data.Balance.Front.LordNameMax;
            if (name.Length > max) name = name.Substring(0, max).TrimEnd();
            return name.Length == 0 ? DefaultLordName(data) : name;
        }

        public void SetLordName(string raw) => LordName = CleanName(_data, raw);

        /// <summary>이름 아래 미리보기 (22.5): "덴마 스트롱홀드의 첫 겨울".</summary>
        public static string TitlePreview(GameData data, string raw) => data.Strings.Get("front.lord.preview", CleanName(data, raw));

        /// <summary>요새 이름 (22.6 구현 규칙): 영주 이름이 있으면 "{이름} 스트롱홀드".</summary>
        public static string FortressName(GameData data, string lordName) =>
            string.IsNullOrEmpty(lordName) ? data.Strings.Get("front.fortress.default") : data.Strings.Get("front.fortress.named", lordName);

        /// <summary>캠페인을 바꾸면 다시 뽑기를 처음으로 (사람이 다시 뽑히므로).</summary>
        public void SetCampaign(string campaignId)
        {
            if (CampaignId == campaignId) return;
            CampaignId = campaignId;
            _rerolls.Clear();
        }

        /// <summary>지난 판의 설정을 그대로 채운다 (22.10 [같은 사람들로 다시]): 캠페인·시드·영주 이름·다시 뽑기 목록.</summary>
        public void Prefill(FrontRequest.Setup request)
        {
            if (request == null) return;
            if (!string.IsNullOrEmpty(request.CampaignId) && _data.Campaign(request.CampaignId) != null) CampaignId = request.CampaignId;
            Seed = request.Seed;
            if (request.TerrainChoice != null) TerrainChoice = request.TerrainChoice;
            else if (request.GenerateOldGrowth.HasValue) GenerateOldGrowth = request.GenerateOldGrowth.Value;
            if (!string.IsNullOrEmpty(request.LordName)) LordName = CleanName(_data, request.LordName);
            _rerolls.Clear();
            foreach (int card in request.Rerolls ?? new List<int>()) Reroll(card);
        }

        /// <summary>시드를 바꾸면 다시 뽑기를 처음으로.</summary>
        public void SetSeed(ulong seed)
        {
            if (SeedLocked || Seed == seed) return;
            Seed = seed;
            _rerolls.Clear();
        }

        /// <summary>card번 카드를 다시 뽑는다. 남은 횟수가 없으면 false.</summary>
        public bool Reroll(int card)
        {
            if (RerollsLeft <= 0 || card < 0 || card >= _data.Balance.Generation.StartingResidents) return false;
            _rerolls.Add(card);
            return true;
        }

        public RunOptions Options() => new RunOptions
        {
            Tutorial = Tutorial, LordName = LordName, Rerolls = _rerolls.ToList(), TerrainId = SelectedTerrain, GenerateOldGrowth = SelectedTerrain == "old_growth",
        };

        /// <summary>미리보기와 [부임한다]가 함께 쓰는 세계 (22.6 구현 규칙).</summary>
        public World Build(RunPhase phase) => NewRun.Create(_data, RunSeed, Map, phase, Campaign?.Id, Options());

        /// <summary>창고와 일터 접근 칸 사이의 두 방향을 실제 이동 격자에서 찾는다 (07 7.13).</summary>
        public RunTerrainPreview PreviewTerrain(World world)
        {
            var map = world.Map;
            if (map?.Def.OldGrowth == null && map?.Def.Terrain == null) return null;
            var store = OutdoorGathering.Dropoff(world);
            if (!store.HasValue) return null;

            var routes = new List<RunTerrainRoute>();
            void Add(string id, Tile access, Pathfinder paths)
            {
                var outbound = paths.FindPath(store.Value, access);
                var back = paths.FindPath(access, store.Value);
                float? distance = outbound == null || back == null ? (float?)null :
                    PathLength(store.Value, outbound) + PathLength(access, back);
                routes.Add(new RunTerrainRoute(id, access, outbound, back, distance));
            }
            if (map.Def.OldGrowth != null)
                foreach (var area in map.Def.OldGrowth.Areas) Add(area.Id, Tile.From(area.Access), map.Pathfinder);
            else
            {
                var region = map.Def.Terrain;
                if (!string.IsNullOrEmpty(region.ClosureFeature))
                {
                    var access = Tile.From(region.Sites[0].Access);
                    Add("shallows", access, map.Pathfinder);
                    Add("high_crossing", access, new Pathfinder(map.Grid.WithObstacles(region.Cells(region.ClosureFeature))));
                }
                else foreach (var site in region.Sites.Take(2)) Add(site.Id, Tile.From(site.Access), map.Pathfinder);
            }
            return new RunTerrainPreview(store.Value, routes);
        }

        float PathLength(Tile start, IReadOnlyList<Tile> path)
        {
            int diagonals = 0;
            foreach (var step in path)
            {
                if (start.X != step.X && start.Y != step.Y) diagonals++;
                start = step;
            }
            return path.Count - diagonals + diagonals * _data.Balance.Movement.DiagonalStepLength;
        }

        /// <summary>
        /// 일터가 없어 시작 직무가 기본 일로 바뀐 사람이면 원래 직무(원형의 기본 직무), 아니면 null (02 2.5, 22.6).
        /// </summary>
        public static string OriginalJobIfReplaced(GameData data, Character c)
        {
            string original = data.Archetypes.Find(a => a.Id == c.ArchetypeId)?.DefaultJob;
            return original != null && original != c.JobId && data.Job(c.JobId ?? JobKinds.None)?.Basic == true ? original : null;
        }

        /// <summary>미리보기 세계에서 이 사람이 근거가 되어 열린 시설 이름 (23.5 FacilityUnlocked의 주어, 22.6 카드).</summary>
        public static List<string> Unlocks(GameData data, World world, CharacterId who) =>
            world.Log.Permanent.Concat(world.Log.Volatile)
                .Where(e => e.SubType == Talehold.Sim.Fortress.FacilityUnlockSystem.UnlockedKind && e.Actors != null && e.Actors.Contains(who))
                .OrderBy(e => e.Id.Value)
                .Select(e => e.TextArgs.Count > 0 ? e.TextArgs[e.TextArgs.Count - 1] : "")
                .Where(n => n.Length > 0).Distinct().ToList();

        /// <summary>시작 관계 쌍 (05 5.2 시작 템플릿): 런 생성 때 남은 Backstory 사실. (가, 나, 문구 키)</summary>
        public static List<(CharacterId A, CharacterId B, string TextKey)> StartingPairs(World world) =>
            world.Log.Permanent.Concat(world.Log.Volatile).Where(e => e.SubType == BackstoryKind && e.Actors.Count >= 2)
                .OrderBy(e => e.Id.Value)
                .Select(e => (e.Actors[0], e.Actors[1], e.TextKey)).ToList();

        /// <summary>부관 귀띔 한 줄 (22.6, 7.13): 시작 관계 문구 키의 템플릿으로 고른다. 결과는 약속하지 않는다. 없으면 null.</summary>
        public static string Hint(GameData data, World world, (CharacterId A, CharacterId B, string TextKey) pair)
        {
            const string prefix = "log.backstory.";
            if (pair.TextKey == null || !pair.TextKey.StartsWith(prefix, StringComparison.Ordinal)) return null;
            string key = "front.setup.hint." + pair.TextKey.Substring(prefix.Length);
            if (!data.Strings.Has(key)) return null;
            return data.Strings.Get(key, world.Characters.Get(pair.A)?.Name ?? "-", world.Characters.Get(pair.B)?.Name ?? "-");
        }
    }

    public sealed class RunTerrainPreview
    {
        public Tile Store { get; }
        public IReadOnlyList<RunTerrainRoute> Routes { get; }

        internal RunTerrainPreview(Tile store, IReadOnlyList<RunTerrainRoute> routes)
        {
            Store = store;
            Routes = routes;
        }
    }

    public sealed class RunTerrainRoute
    {
        public string Id { get; }
        public Tile Access { get; }
        public IReadOnlyList<Tile> Outbound { get; }
        public IReadOnlyList<Tile> Return { get; }
        public float? RoundTripTiles { get; }
        public bool Passable => RoundTripTiles.HasValue;

        internal RunTerrainRoute(string id, Tile access, IReadOnlyList<Tile> outbound, IReadOnlyList<Tile> back, float? distance)
        {
            Id = id;
            Access = access;
            Outbound = outbound;
            Return = back;
            RoundTripTiles = distance;
        }
    }
}
