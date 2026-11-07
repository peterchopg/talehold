using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace Talehold.Data
{
    /// <summary>
    /// StreamingAssets/Data/*.json 정의 파일을 읽는다. 키는 camelCase, 모르는 키는 오류로 처리한다.
    /// </summary>
    public static class JsonData
    {
        static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            MissingMemberHandling = MissingMemberHandling.Error,
            ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy() },
        };

        /// <summary>파싱 실패는 모두 InvalidDataException으로 던진다(호출자가 Newtonsoft에 의존하지 않도록).</summary>
        public static T Parse<T>(string json)
        {
            T result;
            try
            {
                result = JsonConvert.DeserializeObject<T>(json, Settings);
            }
            catch (JsonException e)
            {
                throw new InvalidDataException($"Failed to parse {typeof(T).Name}: {e.Message}", e);
            }

            if (result == null) throw new InvalidDataException($"Empty or null JSON for {typeof(T).Name}");
            return result;
        }

        public static T LoadFile<T>(string path)
        {
            try
            {
                return Parse<T>(File.ReadAllText(path));
            }
            catch (InvalidDataException e)
            {
                throw new InvalidDataException($"{path}: {e.Message}", e);
            }
        }
    }
}
