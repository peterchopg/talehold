using System.Collections.Generic;

namespace Talehold.Data
{
    // 관계 정의 (docs/spec/05-social-events.md 5.1, 5.2).

    public static class RelationAxisIds
    {
        public const string Affinity = "affinity";
        public const string Trust = "trust";
        public const string Respect = "respect";
    }

    /// <summary>관계 라벨 하나. 축 범위는 [최소, 최대], null은 제한 없음.</summary>
    public sealed class RelationLabelDef
    {
        public string Id { get; set; }
        public float?[] Affinity { get; set; }
        public float?[] Trust { get; set; }
        public float?[] Respect { get; set; }
        /// <summary>대상 관련 핵심 기억이 있어야 한다 (원수). 기억 시스템 전까지 항상 거짓.</summary>
        public bool RequiresCoreMemory { get; set; }
        /// <summary>두 사람의 인연(함께 겪은 일, relations.bondFacts)이 있어야 한다 (단짝, 05 5.1 인연).</summary>
        public bool RequiresBond { get; set; }
        public int Importance { get; set; }
    }

    /// <summary>한 방향의 관계 변화량.</summary>
    public sealed class RelationDeltaDef
    {
        public float Affinity { get; set; }
        public float Trust { get; set; }
        public float Respect { get; set; }
    }

    /// <summary>시작 관계 템플릿 (03 3.4).</summary>
    public sealed class RelationTemplateDef
    {
        public string Id { get; set; }
        public RelationDeltaDef AToB { get; set; } = new RelationDeltaDef();
        public RelationDeltaDef BToA { get; set; } = new RelationDeltaDef();
    }

    public sealed class FirstImpressionDef
    {
        public float CharismaBase { get; set; } = 10f;
        public float CharismaPerPoint { get; set; } = 1.5f;
        /// <summary>Social 스트림 ±이 값 (정수).</summary>
        public int Noise { get; set; } = 10;
        public float Trust { get; set; } = 10f;
        public float RespectBase { get; set; } = 10f;
        public float RespectPerSkillLevel { get; set; } = 2f;
    }

    /// <summary>balance.json의 relations 블록.</summary>
    public sealed class RelationsBalance
    {
        public float DecayStartDays { get; set; } = 3f;
        public float DecayPerDay { get; set; } = 0.2f;
        public float DecayExemptAbsAffinity { get; set; } = 40f;
        public FirstImpressionDef FirstImpression { get; set; } = new FirstImpressionDef();
        public List<RelationLabelDef> Labels { get; set; } = new List<RelationLabelDef>();
        public float ExitMargin { get; set; } = 5f;
        /// <summary>함께 겪은 일로 치는 사실 SubType (05 5.1 인연). 그 사실의 행위자 쌍마다 인연이 생긴다.</summary>
        public List<string> BondFacts { get; set; } = new List<string>();
        /// <summary>결속도(05 5.6)에 세는 "친구 이상" 라벨.</summary>
        public List<string> CohesionLabels { get; set; } = new List<string>();
        public List<RelationTemplateDef> Templates { get; set; } = new List<RelationTemplateDef>();
        public int StartingTemplatePairs { get; set; } = 2;
    }
}
