using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace Talehold.Data
{
    /// <summary>입력 한 줄 (08 8.8 구현 규칙): 넣은 틱 번호(World.Ticks), 종류(Command 타입 이름, 전투는 battle. 접두), 인자.</summary>
    public sealed class SaveInput
    {
        public long At { get; set; }
        public string Kind { get; set; }
        public List<string> Args { get; set; } = new List<string>();
    }

    /// <summary>저장 파일 (08 8.8, 입력 기록 방식). 불러오기는 같은 설정으로 런을 만들어 입력을 다시 넣는다.</summary>
    public sealed class SaveData
    {
        public int Version { get; set; }
        /// <summary>읽은 데이터 파일 전체의 해시 (GameData.ContentHash, 16진).</summary>
        public string DataHash { get; set; }
        public ulong Seed { get; set; }
        public string Map { get; set; }
        public string Campaign { get; set; }
        public string StartPhase { get; set; }
        public bool Tutorial { get; set; }
        /// <summary>영주 이름과 런 준비의 다시 뽑기(카드 번호 순서) (22.6).</summary>
        public string LordName { get; set; }
        /// <summary>디버그 도구를 썼나 (08 8.8): Command 밖에서 켜지는 값이라 불러올 때 되살린다.</summary>
        public bool DebugUsed { get; set; }
        /// <summary>메뉴 이어하기 줄용 (22.3): 저장 때의 장 번호(없으면 −1)와 다음 웨이브 날(없으면 0). 재생에는 쓰지 않는다.</summary>
        public int Chapter { get; set; } = -1;
        public int NextWaveDay { get; set; }
        public List<int> Rerolls { get; set; } = new List<int>();
        /// <summary>시험용 시작 시설 (RunOptions.PrebuiltFacilities). 게임 저장에는 없다(null이면 쓰지 않는다).</summary>
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<string> PrebuiltFacilities { get; set; }
        /// <summary>확정 지형 (19.5). 없으면 기존 고정 맵으로 재생한다.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public OldGrowthLayoutDef OldGrowth { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public RegionalTerrainLayoutDef Terrain { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string TerrainWorkHash { get; set; }
        /// <summary>저장 시점의 World.Ticks.</summary>
        public long Ticks { get; set; }
        /// <summary>저장 시점 상태 해시 (StateHasher, 16진). 불러온 뒤 같아야 한다.</summary>
        public string StateHash { get; set; }
        public int Day { get; set; }
        public double PlaySeconds { get; set; }
        public List<SaveInput> Inputs { get; set; } = new List<SaveInput>();
    }

    /// <summary>저장 JSON 읽기·쓰기 (Sim은 Newtonsoft를 모른다, 08 8.2).</summary>
    public static class SaveSerializer
    {
        static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            MissingMemberHandling = MissingMemberHandling.Error,
            ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy() },
            Formatting = Formatting.None,
        };

        public static string ToJson(SaveData save) => JsonConvert.SerializeObject(save, Settings);

        /// <summary>깨진 파일은 InvalidDataException.</summary>
        public static SaveData FromJson(string json)
        {
            try
            {
                return JsonConvert.DeserializeObject<SaveData>(json, Settings) ?? throw new InvalidDataException("빈 저장 파일");
            }
            catch (JsonException e)
            {
                throw new InvalidDataException("저장 파일을 읽을 수 없습니다: " + e.Message, e);
            }
        }
    }
}
