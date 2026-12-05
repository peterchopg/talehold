using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Talehold.Data
{
    /// <summary>데이터 로드·검증 오류 하나. 오류는 던지지 않고 모아서 보여준다 (08 8.6).</summary>
    public readonly struct DataError
    {
        public readonly string Source;
        public readonly string Message;

        public DataError(string source, string message)
        {
            Source = source;
            Message = message;
        }

        public override string ToString() => $"{Source}: {Message}";
    }

    /// <summary>로드된 정의 데이터 전체. 정의 종류가 늘면 여기에 속성을 추가한다.</summary>
    public sealed class GameData
    {
        /// <summary>저장과 같은 시뮬레이션 데이터를 읽었는지 검사하는 FNV-1a 64비트 (08 8.8).</summary>
        public ulong ContentHash { get; set; } = FnvOffset;
        public const ulong FnvOffset = 14695981039346656037UL;
        public string ContentHashHex => ContentHash.ToString("x16");
        public OldGrowthDef OldGrowth { get; set; }
        public RegionalTerrainsDef Terrains { get; set; }
        public string TerrainWorkHash { get; internal set; }
        internal Dictionary<string, Dictionary<string, PlacementOverride>> PlacementOverrides { get; set; } =
            new Dictionary<string, Dictionary<string, PlacementOverride>>(StringComparer.Ordinal);

        public BalanceDef Balance { get; set; }
        public List<RaceDef> Races { get; set; } = new List<RaceDef>();
        public List<AgeDef> Ages { get; set; } = new List<AgeDef>();
        public List<SkillDef> Skills { get; set; } = new List<SkillDef>();
        public List<TraitDef> Traits { get; set; } = new List<TraitDef>();
        public List<ArchetypeDef> Archetypes { get; set; } = new List<ArchetypeDef>();
        public HeroesDef Heroes { get; set; } = new HeroesDef();
        public List<MoodFactorDef> MoodFactors { get; set; } = new List<MoodFactorDef>();
        public ScheduleDef Schedule { get; set; } = new ScheduleDef();
        public List<JobDef> Jobs { get; set; } = new List<JobDef>();
        public EconomyDef Economy { get; set; } = new EconomyDef();
        public List<InteractionDef> Interactions { get; set; } = new List<InteractionDef>();
        public InteractionDef Interaction(string id) => ById(Interactions, id, x => x.Id);
        /// <summary>기억 타입 (03 3.12).</summary>
        public List<MemoryDef> Memories { get; set; } = new List<MemoryDef>();
        public MemoryDef Memory(string id) => ById(Memories, id, x => x.Id);
        /// <summary>동기 정의 (04 4.15).</summary>
        public List<MotiveDef> Motives { get; set; } = new List<MotiveDef>();
        public MotiveDef Motive(string id) => ById(Motives, id, x => x.Id);
        /// <summary>무기·방어구·품질 (06 6.6, 03 3.15).</summary>
        public WeaponsDef Weapons { get; set; } = new WeaponsDef();
        /// <summary>적 유닛 (06 6.9).</summary>
        public List<EnemyDef> Enemies { get; set; } = new List<EnemyDef>();
        public EnemyDef Enemy(string id) => ById(Enemies, id, x => x.Id);
        /// <summary>특성 변화 규칙 (03 3.10). 파일 순서 그대로.</summary>
        public List<TraitRuleDef> TraitRules { get; set; } = new List<TraitRuleDef>();
        /// <summary>스토리렛 (05 5.7). 파일 이름 순서, 파일 안 순서.</summary>
        public List<StoryletDef> Storylets { get; set; } = new List<StoryletDef>();
        /// <summary>캠페인 (02 2.6).</summary>
        public List<CampaignDef> Campaigns { get; set; } = new List<CampaignDef>();
        public CampaignDef Campaign(string id) => ById(Campaigns, id, x => x.Id);
        /// <summary>언어별 문자열 표 (07 7.12). 키 = 언어 이름(ko). strings/ko.json과 strings/ko/*.json을 합친 표다.</summary>
        public Dictionary<string, Talehold.Data.Text.Strings> Languages { get; set; } = new Dictionary<string, Talehold.Data.Text.Strings>();
        /// <summary>문자열 키가 든 파일 (07 7.12): 언어 → 키 → 출처(예: strings/ko/log.json). 검증기가 오류의 출처로 쓴다.</summary>
        public Dictionary<string, Dictionary<string, string>> StringSources { get; } = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        public const string DefaultLanguage = "ko";
        /// <summary>지금 언어의 문자열 표. 없으면 빈 표(모든 키가 ‹키›로 나온다).</summary>
        public Talehold.Data.Text.Strings Strings => Languages.TryGetValue(DefaultLanguage, out var s) ? s : _empty;
        static readonly Talehold.Data.Text.Strings _empty = new Talehold.Data.Text.Strings(null);

        /// <summary>대사 템플릿 (05 5.9). 파일 순서 그대로.</summary>
        public List<LineSetDef> LineSets { get; set; } = new List<LineSetDef>();

        /// <summary>줄 ID("항목.순번")의 문장. 없으면 null.</summary>
        public string LineText(string lineId, string topicTextKey = null)
        {
            if (lineId == null) return null;
            int dot = lineId.LastIndexOf('.');
            if (dot < 0 || !int.TryParse(lineId.Substring(dot + 1), out int index)) return null;
            var set = LineSets.Find(s => s.Id == lineId.Substring(0, dot));
            if (set == null || index < 0 || index >= set.Lines.Count) return null;
            var line = set.Lines[index];
            return set.RequiresTopic
                ? (topicTextKey == null || !Strings.Has(topicTextKey) ? null : line.Replace(LineSetDef.TopicSlot, Strings.Get(topicTextKey)))
                : line;
        }
        public JobDef Job(string id) => ById(Jobs, id, x => x.Id);

        /// <summary>Utility AI 행동 (04). 파일 순서 그대로.</summary>
        public List<ActionDef> Actions { get; set; } = new List<ActionDef>();
        /// <summary>maps 폴더의 맵. 파일 이름 순.</summary>
        public List<MapDef> Maps { get; set; } = new List<MapDef>();
        /// <summary>주민 동작 (09 9.18). View 전용.</summary>
        public MotionsDef Motions { get; set; } = new MotionsDef();
        /// <summary>손에 얹는 도구·무기 그림 (09 9.18.11).</summary>
        public ToolsDef Tools { get; set; } = new ToolsDef();
        /// <summary>원형 ID → 손 기준점 (09 9.18.11).</summary>
        public Dictionary<string, CharacterAnchorsDef> Anchors { get; set; } = new Dictionary<string, CharacterAnchorsDef>();
        /// <summary>자동 꾸밈 규칙 (15.3).</summary>
        public List<DecorRuleDef> Decor { get; set; } = new List<DecorRuleDef>();
        /// <summary>정책 (13.9).</summary>
        public List<PolicyDef> Policies { get; set; } = new List<PolicyDef>();
        /// <summary>성주가 여는 자리의 종류 (24.4, 24.11). 파일 순서 그대로.</summary>
        public List<OccasionDef> Occasions { get; set; } = new List<OccasionDef>();
        public OccasionDef Occasion(string id) => ById(Occasions, id, x => x.Id);
        /// <summary>가구 (15.3).</summary>
        public List<FurnitureDef> Furniture { get; set; } = new List<FurnitureDef>();
        public FurnitureDef FurnitureType(string id) => ById(Furniture, id, x => x.Id);
        /// <summary>시설 (16.4): 맵 ID → 시설 목록.</summary>
        public Dictionary<string, List<FacilityDef>> Facilities { get; set; } = new Dictionary<string, List<FacilityDef>>();
        public IReadOnlyList<FacilityDef> FacilitiesOf(string mapId) => mapId != null && Facilities.TryGetValue(mapId, out var list) ? list : (IReadOnlyList<FacilityDef>)Array.Empty<FacilityDef>();

        public MapDef Map(string id) => ById(Maps, id, x => x.Id);

        /// <summary>ID로 찾기. 람다가 id를 붙잡지 않아 매 호출 할당이 없다(화면 갱신마다 부른다).</summary>
        static T ById<T>(List<T> list, string id, Func<T, string> key) where T : class
        {
            if (id == null) return null;
            for (int i = 0; i < list.Count; i++) if (key(list[i]) == id) return list[i];
            return null;
        }
    }

    public sealed class DataLoadResult
    {
        public GameData Data { get; }
        public IReadOnlyList<DataError> Errors { get; }

        /// <summary>오류가 하나라도 있으면 런을 시작하지 않는다 (08 8.6).</summary>
        public bool IsValid => Errors.Count == 0;

        public DataLoadResult(GameData data, IReadOnlyList<DataError> errors)
        {
            Data = data;
            Errors = errors;
        }
    }

    /// <summary>
    /// StreamingAssets/Data의 정의 파일을 정해진 순서로 읽고, 검증기를 돌려 오류를 모은다.
    /// </summary>
    public static class DataLoader
    {
        /// <summary>
        /// 08 8.6의 로딩 순서. 뒤의 정의가 앞의 정의를 참조할 수 있다.
        /// 확장자가 없는 이름은 폴더(그 안의 *.json 전부)다.
        /// </summary>
        public static readonly IReadOnlyList<string> LoadOrder = new[]
        {
            "balance.json", "schedule.json", "races.json", "ages.json", "skills.json", "traits.json",
            "moodFactors.json", "memories.json", "motives.json", "weapons.json", "tools.json", "abilities.json", "jobs.json",
            "facilities.json", "policies.json", "economy.json", "actions.json", "interactions.json", "occasions.json",
            "traitRules.json", "archetypes.json", "titles.json", "heroes.json", "enemies.json", "motions.json", "furniture.json", "decor.json",
            PlacementOverride.FileName, "maps", "campaigns", "storylets", "lines", "strings", "anchors", OldGrowthDef.FileName,
            RegionalTerrainsDef.FileName,
        };

        sealed class Loader
        {
            public readonly bool Required;
            public readonly Action<string, GameData> Load;

            public Loader(bool required, Action<string, GameData> load)
            {
                Required = required;
                Load = load;
            }
        }

        // 아직 정의 클래스가 없는 항목은 등록하지 않는다. 시스템을 구현할 때 여기에 추가한다.
        static readonly Dictionary<string, Loader> Loaders = new Dictionary<string, Loader>
        {
            ["balance.json"] = new Loader(true, (path, data) => data.Balance = JsonData.LoadFile<BalanceDef>(path)),
            ["schedule.json"] = new Loader(true, (path, data) => data.Schedule = JsonData.LoadFile<ScheduleDef>(path)),
            ["races.json"] = new Loader(true, (path, data) => data.Races = JsonData.LoadFile<List<RaceDef>>(path)),
            ["ages.json"] = new Loader(true, (path, data) => data.Ages = JsonData.LoadFile<List<AgeDef>>(path)),
            ["skills.json"] = new Loader(true, (path, data) => data.Skills = JsonData.LoadFile<List<SkillDef>>(path)),
            ["traits.json"] = new Loader(true, (path, data) => data.Traits = JsonData.LoadFile<List<TraitDef>>(path)),
            ["moodFactors.json"] = new Loader(true, (path, data) => data.MoodFactors = JsonData.LoadFile<List<MoodFactorDef>>(path)),
            ["memories.json"] = new Loader(true, (path, data) => data.Memories = JsonData.LoadFile<List<MemoryDef>>(path)),
            ["motives.json"] = new Loader(false, (path, data) => data.Motives = JsonData.LoadFile<List<MotiveDef>>(path)),
            ["weapons.json"] = new Loader(true, (path, data) => data.Weapons = JsonData.LoadFile<WeaponsDef>(path)),
            ["tools.json"] = new Loader(false, (path, data) => data.Tools = JsonData.LoadFile<ToolsDef>(path)),
            ["anchors"] = new Loader(false, (path, data) =>
            {
                var a = JsonData.LoadFile<CharacterAnchorsDef>(path);
                a.Id = Path.GetFileNameWithoutExtension(path);
                data.Anchors[a.Id] = a;
            }),
            ["facilities.json"] = new Loader(false, (path, data) => data.Facilities = JsonData.LoadFile<Dictionary<string, List<FacilityDef>>>(path)),
            ["furniture.json"] = new Loader(true, (path, data) => data.Furniture = JsonData.LoadFile<List<FurnitureDef>>(path)),
            ["motions.json"] = new Loader(true, (path, data) => data.Motions = JsonData.LoadFile<MotionsDef>(path)),
            ["enemies.json"] = new Loader(true, (path, data) => data.Enemies = JsonData.LoadFile<List<EnemyDef>>(path)),
            ["jobs.json"] = new Loader(true, (path, data) => data.Jobs = JsonData.LoadFile<List<JobDef>>(path)),
            ["decor.json"] = new Loader(false, (path, data) => data.Decor = JsonData.LoadFile<List<DecorRuleDef>>(path)),
            [PlacementOverride.FileName] = new Loader(false, (path, data) =>
                data.PlacementOverrides = JsonData.LoadFile<Dictionary<string, Dictionary<string, PlacementOverride>>>(path)),
            ["policies.json"] = new Loader(false, (path, data) => data.Policies = JsonData.LoadFile<List<PolicyDef>>(path)),
            ["economy.json"] = new Loader(true, (path, data) => data.Economy = JsonData.LoadFile<EconomyDef>(path)),
            ["interactions.json"] = new Loader(true, (path, data) => data.Interactions = JsonData.LoadFile<List<InteractionDef>>(path)),
            ["occasions.json"] = new Loader(false, (path, data) => data.Occasions = JsonData.LoadFile<List<OccasionDef>>(path)),
            // strings/<언어>.json. strings/<언어>/*.json은 LoadAll이 언어 이름을 넘겨 같은 방식으로 읽는다.
            ["strings"] = new Loader(false, (path, data) => LoadStrings(path, data, Path.GetFileNameWithoutExtension(path), "strings/" + Path.GetFileName(path))),
            ["lines"] = new Loader(false, (path, data) => data.LineSets.AddRange(JsonData.LoadFile<List<LineSetDef>>(path))),
            ["traitRules.json"] = new Loader(false, (path, data) => data.TraitRules = JsonData.LoadFile<List<TraitRuleDef>>(path)),
            ["actions.json"] = new Loader(true, (path, data) => data.Actions = JsonData.LoadFile<List<ActionDef>>(path)),
            ["archetypes.json"] = new Loader(true, (path, data) => data.Archetypes = JsonData.LoadFile<List<ArchetypeDef>>(path)),
            ["heroes.json"] = new Loader(true, (path, data) => data.Heroes = JsonData.LoadFile<HeroesDef>(path)),
            ["maps"] = new Loader(true, (path, data) => data.Maps.Add(LoadMap(path))),
            [OldGrowthDef.FileName] = new Loader(false, LoadOldGrowth),
            [RegionalTerrainsDef.FileName] = new Loader(false, LoadTerrains),
            ["storylets"] = new Loader(false, (path, data) => data.Storylets.AddRange(JsonData.LoadFile<List<StoryletDef>>(path))),
            ["campaigns"] = new Loader(false, (path, data) => data.Campaigns.Add(JsonData.LoadFile<CampaignDef>(path))),
        };

        /// <summary>
        /// 한 문자열 파일을 그 언어의 표에 합친다 (07 7.12). 같은 언어에서 키가 겹치면 읽기 오류다(뒤의 것이 이기지 않는다).
        /// 오류가 나면 이 파일의 키는 하나도 합치지 않는다.
        /// </summary>
        static void LoadStrings(string path, GameData data, string language, string source)
        {
            var inFile = DuplicateTopLevelKeys(path);
            if (inFile.Count > 0)
                throw new InvalidDataException("문자열 키가 겹칩니다: " +
                    string.Join(", ", inFile.Select(key => $"'{key}'({source} 한 파일 안에서 두 번 이상)")));
            var file = JsonData.LoadFile<Dictionary<string, string>>(path);
            data.StringSources.TryGetValue(language, out var sources);
            var table = data.Languages.TryGetValue(language, out var original) ?
                original.Keys.ToDictionary(key => key, original.Raw, StringComparer.Ordinal) :
                new Dictionary<string, string>(StringComparer.Ordinal);
            var duplicates = new List<string>();
            foreach (var entry in file.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                if (table.ContainsKey(entry.Key))
                    duplicates.Add($"'{entry.Key}'({(sources != null && sources.TryGetValue(entry.Key, out var first) ? first : "?")}와 {source})");
                else table.Add(entry.Key, entry.Value);
            }
            if (duplicates.Count > 0)
                throw new InvalidDataException("문자열 키가 겹칩니다: " + string.Join(", ", duplicates));
            if (sources == null) data.StringSources[language] = sources = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var key in file.Keys) sources[key] = source;
            data.Languages[language] = new Talehold.Data.Text.Strings(table);
        }

        /// <summary>
        /// 한 파일의 최상위 객체에서 두 번 이상 나온 속성 이름을 서수 순으로 돌려준다. JSON 파서는 같은 이름이면 뒤의 것을
        /// 조용히 취하므로 읽기 전에 따로 센다. 깊이가 다른 이름은 세지 않는다. 깨진 JSON·빈 파일·객체가 아닌 최상위는
        /// 여기서 판단하지 않고(빈 목록), 이어지는 읽기가 그 파일을 가리키는 오류를 낸다.
        /// </summary>
        static List<string> DuplicateTopLevelKeys(string path)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var duplicates = new SortedSet<string>(StringComparer.Ordinal);
            try
            {
                using (var reader = new Newtonsoft.Json.JsonTextReader(new StringReader(File.ReadAllText(path))))
                {
                    while (reader.Read())
                    {
                        if (reader.TokenType == Newtonsoft.Json.JsonToken.PropertyName && reader.Depth == 1 &&
                            !seen.Add((string)reader.Value))
                            duplicates.Add((string)reader.Value);
                    }
                }
            }
            catch (Newtonsoft.Json.JsonException)
            {
                duplicates.Clear();
            }
            return duplicates.ToList();
        }

        /// <summary>
        /// strings/ 아래 읽을 파일을 순서대로 돌려준다 (07 7.12): 언어 이름의 서수 순, 언어마다 &lt;언어&gt;.json 먼저
        /// 그다음 &lt;언어&gt;/ 폴더의 *.json을 파일 이름 서수 순으로. 하위 폴더 안은 보지 않는다.
        /// </summary>
        static List<(string Language, string Path, string Source)> StringFiles(string stringsDirectory)
        {
            var top = Directory.GetFiles(stringsDirectory, "*.json").ToDictionary(f => Path.GetFileNameWithoutExtension(f), StringComparer.Ordinal);
            var folders = Directory.GetDirectories(stringsDirectory).ToDictionary(d => Path.GetFileName(d), StringComparer.Ordinal);
            var result = new List<(string, string, string)>();
            foreach (var language in top.Keys.Concat(folders.Keys).Distinct(StringComparer.Ordinal).OrderBy(l => l, StringComparer.Ordinal))
            {
                if (top.TryGetValue(language, out var file))
                    result.Add((language, file, "strings/" + Path.GetFileName(file)));
                if (!folders.TryGetValue(language, out var folder)) continue;
                var inner = Directory.GetFiles(folder, "*.json");
                Array.Sort(inner, StringComparer.Ordinal);
                foreach (var f in inner) result.Add((language, f, "strings/" + language + "/" + Path.GetFileName(f)));
            }
            return result;
        }

        static MapDef LoadMap(string path)
        {
            var map = JsonData.LoadFile<MapDef>(path);
            var expectedId = Path.GetFileNameWithoutExtension(path);
            if (map.Id != expectedId)
                throw new InvalidDataException($"id '{map.Id}'가 파일 이름 '{expectedId}'와 다릅니다");
            if (map.Size == null || map.Size.Length != 2)
                throw new InvalidDataException("size는 [폭, 높이]여야 합니다");
            map.Grid = WalkableGrid.Decode(map.Size[0], map.Size[1], map.Walkable);
            return map;
        }

        static void LoadOldGrowth(string path, GameData data)
        {
            var config = JsonData.LoadFile<OldGrowthDef>(path);
            if (data.Map(config.Map) == null || config.Campaigns == null ||
                config.Campaigns.Any(id => data.Campaign(id)?.Map != config.Map) ||
                config.Variants == null || config.Variants.Any(v => v == null || string.IsNullOrEmpty(v.Id)) ||
                config.Variants.Select(v => v.Id).Distinct(StringComparer.Ordinal).Count() != config.Variants.Count ||
                !config.Variants.Any(v => v.Id == config.Fallback) || config.BuiltFacilities == null ||
                config.FoodSources?.Distinct(StringComparer.Ordinal).Count() != 2 ||
                config.BuiltFacilities.Concat(config.FoodSources).Any(id => !data.FacilitiesOf(config.Map).Any(f => f.Id == id)) ||
                config.WorkOffsets?.Count is null or 0 || config.WorkOffsets.Any(p => p?.Length != 2) ||
                config.Strings == null || config.Strings.Any(p => p.Value == null))
                throw new InvalidDataException("고목림의 맵·캠페인·시작 시설·식량 원천·기본 배치를 확인하십시오");

            MergeTerrainStrings(data, config.Strings, OldGrowthDef.FileName);
            data.OldGrowth = config;
        }

        static void LoadTerrains(string path, GameData data)
        {
            var config = JsonData.LoadFile<RegionalTerrainsDef>(path);
            if (data.Map(config.Map) == null || config.Campaigns == null ||
                config.Campaigns.Any(id => data.Campaign(id)?.Map != config.Map) ||
                config.Choices?.Count is null or 0 || config.Choices.Distinct(StringComparer.Ordinal).Count() != config.Choices.Count ||
                config.BuiltFacilities == null || config.FoodSources?.Distinct(StringComparer.Ordinal).Count() != 2 ||
                config.BuiltFacilities.Concat(config.FoodSources).Any(id => !data.FacilitiesOf(config.Map).Any(f => f.Id == id)) ||
                config.Regions == null || config.Regions.Any(r => r == null || string.IsNullOrEmpty(r.Id) || r.Size?.Length != 2 ||
                    r.Variants?.Count is null or 0 || r.Variants.Any(v => v == null || string.IsNullOrEmpty(v.Id)) ||
                    r.Variants.Select(v => v.Id).Distinct(StringComparer.Ordinal).Count() != r.Variants.Count ||
                    !r.Variants.Any(v => v.Id == r.Fallback)) ||
                config.Regions.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != config.Regions.Count ||
                config.Choices.Any(id => id != "old_growth" && !config.Regions.Any(r => r.Id == id)) ||
                config.Strings == null || config.Strings.Any(p => p.Value == null))
                throw new InvalidDataException("지역 지형의 맵·선택지·시작 시설·식량 원천·기본 배치를 확인하십시오");

            if (config.Work is TerrainWorkDef work)
            {
                ValidateTerrainWork(config, work);
                string content = Newtonsoft.Json.JsonConvert.SerializeObject(work);
                data.TerrainWorkHash = Fnv(GameData.FnvOffset, System.Text.Encoding.UTF8.GetBytes(content)).ToString("x16");
            }
            MergeTerrainStrings(data, config.Strings, RegionalTerrainsDef.FileName);
            data.Terrains = config;
        }

        static void ValidateTerrainWork(RegionalTerrainsDef config, TerrainWorkDef work)
        {
            if (!ValidCycle(work.Wind) || !ValidCycle(work.Water) || work.Importance < 1 || work.Importance > 5 ||
                work.CaveMaterial <= 0 || work.FordFood <= 0 || work.Orders == null)
                throw new InvalidDataException("지형 작업의 주기·중요도·적재량을 확인하십시오");
            var jobs = new HashSet<string>(StringComparer.Ordinal);
            foreach (var order in work.Orders)
            {
                var region = config.Regions.FirstOrDefault(r => r.Id == order?.Terrain);
                if (region == null || string.IsNullOrEmpty(order.Job) || !jobs.Add(order.Job) || order.Minutes <= 0 ||
                    order.Material < 0 || string.IsNullOrEmpty(order.Site) ||
                    region.Variants.Any(v => v.Sites == null || !v.Sites.Any(s => s?.Id == order.Site)))
                    throw new InvalidDataException("지형 작업의 종류·작업 시간·자재·현장 위치를 확인하십시오");
            }
        }

        static bool ValidCycle(TerrainConditionDef cycle) =>
            cycle != null && cycle.FromMinute >= 0 && cycle.FromMinute < 24 * 60 && cycle.Duration > 0 && cycle.Duration < 24 * 60;

        static void MergeTerrainStrings(GameData data, Dictionary<string, Dictionary<string, string>> strings, string source)
        {
            foreach (var entry in strings.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                var table = data.Languages.TryGetValue(entry.Key, out var original) ?
                    original.Keys.ToDictionary(key => key, original.Raw, StringComparer.Ordinal) :
                    new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var text in entry.Value.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    if (text.Value == null || !table.TryAdd(text.Key, text.Value))
                        throw new InvalidDataException($"지형의 문자열 '{text.Key}'가 비었거나 기존 키와 겹칩니다");
                    if (!data.StringSources.TryGetValue(entry.Key, out var sources))
                        data.StringSources[entry.Key] = sources = new Dictionary<string, string>(StringComparer.Ordinal);
                    sources[text.Key] = source;
                }
                data.Languages[entry.Key] = new Talehold.Data.Text.Strings(table);
            }
        }

        /// <summary>등록된 로더가 있는 항목. LoadOrder 순서를 따른다.</summary>
        public static IEnumerable<string> RegisteredNames
        {
            get
            {
                foreach (var name in LoadOrder)
                    if (Loaders.ContainsKey(name)) yield return name;
            }
        }

        public static DataLoadResult LoadAll(string dataDirectory)
        {
            var data = new GameData();
            var errors = new List<DataError>();

            if (!Directory.Exists(dataDirectory))
            {
                errors.Add(new DataError(dataDirectory, "데이터 폴더가 없습니다"));
                return new DataLoadResult(data, errors);
            }

            foreach (var name in LoadOrder)
            {
                if (!Loaders.TryGetValue(name, out var loader)) continue;

                var path = Path.Combine(dataDirectory, name);
                bool isFolder = !name.EndsWith(".json", StringComparison.Ordinal);

                if (!isFolder)
                {
                    if (!File.Exists(path))
                    {
                        if (loader.Required) errors.Add(new DataError(name, "필수 파일이 없습니다"));
                        continue;
                    }
                    Run(loader, path, name, data, errors);
                    continue;
                }

                if (name == "strings")
                {
                    if (!Directory.Exists(path)) continue;
                    foreach (var (language, file, source) in StringFiles(path))
                        Run(new Loader(false, (p, d) => LoadStrings(p, d, language, source)), file, source, data, errors);
                    continue;
                }

                // 폴더: 안의 *.json을 파일 이름 순서(서수 비교)로 전부 읽는다.
                var files = Directory.Exists(path) ? Directory.GetFiles(path, "*.json") : new string[0];
                if (files.Length == 0)
                {
                    if (loader.Required) errors.Add(new DataError(name, "필수 폴더가 없거나 비어 있습니다"));
                    continue;
                }
                Array.Sort(files, StringComparer.Ordinal);
                foreach (var file in files)
                    Run(loader, file, name + "/" + Path.GetFileName(file), data, errors);
            }

            var mapIds = new List<string>(data.PlacementOverrides.Keys);
            mapIds.Sort(StringComparer.Ordinal);
            foreach (var mapId in mapIds)
            {
                var entries = data.PlacementOverrides[mapId];
                if (entries == null || !data.Maps.Exists(m => m.Id == mapId))
                    errors.Add(new DataError(PlacementOverride.FileName, $"알 수 없거나 비어 있는 지도 '{mapId}'"));
                if (entries == null) continue;
                var keys = new List<string>(entries.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (var key in keys)
                {
                    var edit = entries[key];
                    if (string.IsNullOrWhiteSpace(key) || edit?.IsValid != true)
                        errors.Add(new DataError(PlacementOverride.FileName, $"'{mapId}/{key}': 크기는 유한한 양수, 방향은 90° 단위여야 합니다"));
                    else if (key.StartsWith("decor:", StringComparison.Ordinal) && (edit.Removed || edit.Moves))
                    {
                        string position = edit.Removed ? "removed" : FormattableString.Invariant($"{edit.Dx},{edit.Dy}");
                        string record = FormattableString.Invariant($"{PlacementOverride.FileName}/{mapId.Length}:{mapId}/{key.Length}:{key}/{position}\n");
                        data.ContentHash = Fnv(data.ContentHash, System.Text.Encoding.UTF8.GetBytes(record));
                    }
                }
            }

            // 시설 시작 레벨로 맵을 합친다 (16.4 구현 규칙). 검증은 합친 맵으로 한다.
            foreach (var map in data.Maps)
            {
                map.DecorRules = data.Decor;
                map.FurnitureTypes = data.Furniture;
                map.FacilityIds = new HashSet<string>(data.FacilitiesOf(map.Id).Select(f => f.Id), StringComparer.Ordinal);
                if (data.PlacementOverrides.TryGetValue(map.Id, out var overrides)) map.PlacementOverrides = overrides;
                var facilities = data.FacilitiesOf(map.Id);
                void Report(string message) => errors.Add(new DataError(PlacementOverride.FileName, $"{map.Id}: {message}"));
                MapComposer.Compose(map, facilities, f => f.StartLevel, placementError: Report);
                if (overrides == null) continue;
                foreach (var facility in facilities)
                {
                    string prefix = $"decor:{facility.Id}:";
                    bool hasFixedDecor = false;
                    foreach (var key in overrides.Keys)
                        if (key.StartsWith(prefix, StringComparison.Ordinal)) { hasFixedDecor = true; break; }
                    if (!hasFixedDecor) continue;
                    for (int level = 1; level <= facility.Levels.Count; level++)
                    {
                        if (level == facility.StartLevel) continue;
                        var example = map.CloneForRun();
                        MapComposer.Compose(example, facilities, f => f == facility ? level : f.StartLevel,
                            placementError: message => Report($"{facility.Id} 레벨 {level}: {message}"));
                    }
                }
            }

            Validator.Validate(data, errors);
            return new DataLoadResult(data, errors);
        }

        static ulong Fnv(ulong hash, byte[] bytes)
        {
            foreach (var b in bytes) { hash ^= b; hash *= 1099511628211UL; }
            return hash;
        }

        static void Run(Loader loader, string path, string source, GameData data, List<DataError> errors)
        {
            try
            {
                // 이미 시작한 런은 생성 후보 파일 대신 저장된 확정 지형을 읽는다 (19.5).
                if (source != PlacementOverride.FileName && source != OldGrowthDef.FileName && source != RegionalTerrainsDef.FileName)
                    data.ContentHash = Fnv(Fnv(data.ContentHash, System.Text.Encoding.UTF8.GetBytes(source)), File.ReadAllBytes(path)); // 08 8.8
                loader.Load(path, data);
            }
            catch (InvalidDataException e)
            {
                errors.Add(new DataError(source, e.Message));
            }
            catch (IOException e)
            {
                errors.Add(new DataError(source, e.Message));
            }
        }
    }
}
