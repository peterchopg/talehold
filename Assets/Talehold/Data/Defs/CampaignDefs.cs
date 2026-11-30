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
        /// <summary>고정 시드 (데모, 02 2.11). 없으면 View가 정한 시드를 쓴다.</summary>
        public ulong? Seed { get; set; }
        /// <summary>최종전이 없으면 days일 24:00에 연대기로 간다 (02 2.6 구현 규칙).</summary>
        public bool HasFinal => Waves.Exists(w => w.Final);
        public List<WaveDef> Waves { get; set; } = new List<WaveDef>();
        /// <summary>엔딩 판정 (02 2.7 구현 규칙): 위에서부터 처음 맞는 하나, any가 비면 기본 엔딩.</summary>
        public List<EndingDef> Endings { get; set; } = new List<EndingDef>();
        public string EndingKey(EndingDef e) => "ending." + Id + "." + e.Id;
        /// <summary>장 (22.8): 첫 장은 afterWave 없음, 나머지는 그 웨이브가 끝난 뒤. 비면 장 표시가 없다.</summary>
        public List<ChapterDef> Chapters { get; set; } = new List<ChapterDef>();

        public string ChapterKey(ChapterDef ch) => "chapter." + Id + "." + ch.Id;

        /// <summary>장 데이터의 문제 (22.8 검증). hasString이 null이면 문자열은 보지 않는다.</summary>
        /// <summary>엔딩 데이터의 문제 (02 2.7 구현 규칙): ID 중복, 기본 엔딩(any 빔)이 마지막 하나, 문자열.</summary>
        public List<string> EndingProblems(System.Func<string, bool> hasString)
        {
            var problems = new List<string>();
            var ids = new HashSet<string>();
            for (int i = 0; i < Endings.Count; i++)
            {
                var e = Endings[i];
                string at = $"endings[{i}] '{e.Id}'";
                if (string.IsNullOrEmpty(e.Id) || !ids.Add(e.Id)) problems.Add($"{at}: ID가 비었거나 겹칩니다");
                bool fallback = e.Any == null || e.Any.Count == 0;
                if (fallback != (i == Endings.Count - 1)) problems.Add($"{at}: 조건 없는 기본 엔딩은 마지막에 하나만 둡니다");
                if (hasString != null)
                    foreach (var part in new[] { ".name", ".text", ".epilogue" })
                        if (!hasString(EndingKey(e) + part)) problems.Add($"{at}: 문자열 '{EndingKey(e)}{part}'가 없습니다");
            }
            return problems;
        }

        public List<string> ChapterProblems(System.Func<string, bool> hasString)
        {
            var problems = new List<string>();
            var ids = new HashSet<string>();
            int lastWave = -1;
            for (int i = 0; i < Chapters.Count; i++)
            {
                var ch = Chapters[i];
                string at = $"장 {ch.Id}";
                if (!ids.Add(ch.Id ?? "")) problems.Add($"{at}: ID가 중복됩니다");
                if (hasString != null && !hasString(ChapterKey(ch))) problems.Add($"{at}: 문자열 '{ChapterKey(ch)}'가 없습니다");
                if (hasString != null && !hasString(ChapterKey(ch) + ".ahead")) problems.Add($"{at}: 문자열 '{ChapterKey(ch)}.ahead'가 없습니다 (22.8 장 카드 \"다음\")");
                if (i == 0)
                {
                    if (ch.AfterWave != null) problems.Add($"{at}: 첫 장에는 afterWave가 없어야 합니다");
                    continue;
                }
                int w = Waves.FindIndex(x => x.Id == ch.AfterWave);
                if (w < 0) { problems.Add($"{at}: afterWave '{ch.AfterWave}' 웨이브가 없습니다"); continue; }
                if (w <= lastWave) problems.Add($"{at}: afterWave는 웨이브 순서대로, 겹치지 않아야 합니다");
                if (Waves[w].Final) problems.Add($"{at}: 최종전 뒤의 장은 없습니다");
                lastWave = w;
            }
            return problems;
        }
    }

    /// <summary>장 하나 (22.8).</summary>
    public sealed class ChapterDef
    {
        public string Id { get; set; }
        /// <summary>이 웨이브가 끝난 뒤 시작한다. 첫 장은 null.</summary>
        public string AfterWave { get; set; }
    }
    /// <summary>엔딩 하나 (02 2.7). any 가운데 하나라도 맞으면 이 엔딩.</summary>
    public sealed class EndingDef
    {
        public string Id { get; set; }
        public List<EndingConditionDef> Any { get; set; } = new List<EndingConditionDef>();
    }

    /// <summary>엔딩 조건 하나. 적힌 필드는 모두 맞아야 한다(AND). 비어 있으면 언제나 맞는다.</summary>
    public sealed class EndingConditionDef
    {
        public List<string> Facts { get; set; }
        public int FactsAfterDay { get; set; }
        public float? LoyaltyBelow { get; set; }
        public float LoyaltyBelowShare { get; set; }
        public float? SurvivalBelow { get; set; }
        public float? SurvivalAtLeast { get; set; }
        public bool LegendAlive { get; set; }
        public float? AvgLoyaltyAtLeast { get; set; }
    }
}
