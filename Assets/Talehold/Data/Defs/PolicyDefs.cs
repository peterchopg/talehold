using System.Collections.Generic;

namespace Talehold.Data
{
    /// <summary>policies.json의 정책 하나 (13.9): 선택지 목록과 기본값.</summary>
    public sealed class PolicyDef
    {
        public string Id { get; set; }
        public string LabelKey { get; set; }
        public List<string> Options { get; set; } = new List<string>();
        public string Default { get; set; }
    }

    /// <summary>정책 ID와 선택지 ID (13.9). 효과를 구현하는 코드가 이름으로 읽는다.</summary>
    public static class PolicyIds
    {
        public const string Ration = "ration";
    }

    /// <summary>배급 선택지 (13.9 배급 구현 규칙).</summary>
    public static class RationOptions
    {
        public const string None = "none";
        public const string Employed = "employed";
        public const string All = "all";
    }
}
