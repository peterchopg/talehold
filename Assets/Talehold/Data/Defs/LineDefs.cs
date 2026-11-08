using System.Collections.Generic;

namespace Talehold.Data
{
    // 대사 템플릿 (docs/spec/05-social-events.md 5.9, 구현 규칙).

    /// <summary>lines.json 항목 하나. 조건을 모두 만족하면 문장 중 하나를 말할 수 있다. 줄 ID = "항목 ID.순번".</summary>
    public sealed class LineSetDef
    {
        public string Id { get; set; }
        /// <summary>상호작용 결과: 성공이면 상호작용 ID, 실패면 "ID.fail".</summary>
        public string Key { get; set; }
        public List<string> Conditions { get; set; } = new List<string>();
        public List<string> Lines { get; set; } = new List<string>();

        /// <summary>로드 시 검증기가 채운다. 조건이 하나라도 틀리면 null(그 항목은 쓰지 않는다).</summary>
        [Newtonsoft.Json.JsonIgnore] public List<Dsl.DslExpr> ParsedConditions { get; set; }

        public static string LineId(string setId, int index) => setId + "." + index;
    }

    /// <summary>balance.json의 lines 블록.</summary>
    public sealed class LinesBalance
    {
        /// <summary>같은 화자가 이 시간 안에 쓴 줄은 다시 고르지 않는다.</summary>
        public float RepeatWindowHours { get; set; } = 24f;
    }

    /// <summary>balance.json의 bubbles 블록 (05 5.9 말풍선 표시).</summary>
    public sealed class BubblesBalance
    {
        public int MaxVisible { get; set; } = 4;
        /// <summary>실제 시간(초). 배속과 무관.</summary>
        public float Seconds { get; set; } = 3f;
    }

    /// <summary>캐릭터 정보창 v1 (07 7.8 구현 규칙).</summary>
    public sealed class InfoBalance
    {
        public int WhyFactors { get; set; } = 3;
        public int SuppressFactors { get; set; } = 2;
        public int WhyContributors { get; set; } = 3;
        public int LifeImportance { get; set; } = 3;
    }

    /// <summary>초상화 목록 (07 7.3 구현 규칙, 03 3.9 감정 표시).</summary>
    public sealed class PortraitsBalance
    {
        public float AngerHours { get; set; } = 6f;
        public float AnxietyStress { get; set; } = 60f;
        public int JoyMood { get; set; } = 40;
        public float WarnStress { get; set; } = 60f;
    }

    /// <summary>감정 표시 종류 (03 3.9). 데이터의 emotion 필드 값.</summary>
    public static class EmotionIds
    {
        public const string Fear = "fear";
        public const string Anger = "anger";
        public const string Sorrow = "sorrow";
        public const string Anxiety = "anxiety";
        public const string Joy = "joy";
        public const string Calm = "calm";

        public static readonly string[] All = { Fear, Anger, Sorrow, Anxiety, Joy, Calm };
    }

    /// <summary>알림 피드 (07 7.3 구현 규칙).</summary>
    public sealed class FeedBalance
    {
        public int MinImportance { get; set; } = 2;
        public int MaxItems { get; set; } = 30;
        /// <summary>이 중요도 이상은 강조해 보여 준다(7.7).</summary>
        public int HighlightImportance { get; set; } = 4;
    }

    public static class LineKeys
    {
        public const string FailSuffix = ".fail";
        public static string For(string interactionId, bool success) => success ? interactionId : interactionId + FailSuffix;
    }
}
