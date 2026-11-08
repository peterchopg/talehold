using System.Collections.Generic;

namespace Talehold.Data
{
    /// <summary>웨이브 구성 변형 하나 (02 2.6 구현 규칙).</summary>
    public sealed class WaveVariantDef
    {
        public float Weight { get; set; } = 1f;
        /// <summary>적 ID → 뽑기 가중치.</summary>
        public Dictionary<string, float> Units { get; set; } = new Dictionary<string, float>();
        /// <summary>진입 방향 후보 (맵 접근로 ID).</summary>
        public List<string> Approaches { get; set; } = new List<string>();
    }

    public sealed class WaveDef
    {
        public string Id { get; set; }
        public int Day { get; set; }
        public int Hour { get; set; }
        public string Size { get; set; }
        public float Budget { get; set; }
        public int Directions { get; set; } = 1;
        /// <summary>반드시 들어가는 유닛 (적 ID → 수). 주 방향.</summary>
        public Dictionary<string, int> Fixed { get; set; } = new Dictionary<string, int>();
        public bool Final { get; set; }
        public List<WaveVariantDef> Variants { get; set; } = new List<WaveVariantDef>();
    }

    /// <summary>campaigns/*.json (02 2.6).</summary>
    public sealed class CampaignDef
    {
        public string Id { get; set; }
        public string Map { get; set; }
        public int Days { get; set; }
        public List<WaveDef> Waves { get; set; } = new List<WaveDef>();
    }
}
