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
        public const string TopicSlot = "{화제}";
        public bool RequiresTopic { get; set; }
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
        /// <summary>대사 한 줄 최대 글자 수 (W6 말풍선 정리).</summary>
        public int LineChars { get; set; } = 14;
        public int MaxLines { get; set; } = 2;
        /// <summary>맵 글자 배율이 이 값 이상(멀리)이면 아이콘만.</summary>
        public float IconOnlyScale { get; set; } = 0.85f;
        /// <summary>말풍선에 덮인 장소 이름표의 불투명도.</summary>
        public float CoveredLabelAlpha { get; set; } = 0.25f;
        /// <summary>겹칠 때 옆으로 펼치는 최대 가로 이동 (월드 단위 × 글자 배율, W6 말풍선 펼치기).</summary>
        public float SpreadMax { get; set; } = 3f;
        /// <summary>자리 고르기에서 세로(위로 쌓기) 이동에 곱하는 비용. 1보다 크면 옆으로 펼치기를 더 좋아한다.</summary>
        public float StackWeight { get; set; } = 3f;
        /// <summary>카메라 가장자리에서 말풍선을 들여 놓는 여백 (월드 단위 × 글자 배율).</summary>
        public float EdgeMargin { get; set; } = 0.15f;
        /// <summary>실패한 상호작용의 아이콘 원 색 (16진수).</summary>
        public string FailColor { get; set; } = "B6413A";
        /// <summary>상호작용 ID → 그림 아이콘 ID (09 9.8 W6 그림 아이콘).</summary>
        public System.Collections.Generic.Dictionary<string, string> Icons { get; set; } = new System.Collections.Generic.Dictionary<string, string>();
        /// <summary>
        /// 상호작용이 아닌 사실의 말풍선 (07 7.3 말풍선, 2026-11-24): 사실의 문구 키(textKey) 또는 종류(SubType) → 아이콘·색·대사.
        /// 태업·혼자 화풀이·동기 생김/풀림·추모처럼 마음의 변화를 맵에서 읽게 한다(17.2 N5 징후).
        /// </summary>
        public System.Collections.Generic.Dictionary<string, FactBubbleDef> Facts { get; set; } = new System.Collections.Generic.Dictionary<string, FactBubbleDef>();
    }

    /// <summary>캐릭터 정보창 v1 (07 7.8 구현 규칙).</summary>
    public sealed class InfoBalance
    {
        public int WhyFactors { get; set; } = 3;
        public int SuppressFactors { get; set; } = 2;
        public int WhyContributors { get; set; } = 3;
        public int LifeImportance { get; set; } = 3;
        /// <summary>인생 기록 줄을 펼쳤을 때 "남긴 것"(값 변화·이어진 사실) 최대 줄 수 (07 7.8 인생 기록).</summary>
        public int WhyEffects { get; set; } = 4;
        /// <summary>이유 문장 (12.10): 이유로 쓰는 양 요인의 최소 delta, 태업 불만의 최소 |delta|.</summary>
        public float WhyMin { get; set; } = 3f;
        /// <summary>이유 문장 (12.10): 양보절로 쓰는 음 요인의 최소 |delta|.</summary>
        public float ConcedeMin { get; set; } = 5f;
        /// <summary>이유 문장 (12.10): 둘째 이유가 첫째의 이 비율 이상이면 덧붙임 문장.</summary>
        public float WhyAlsoRatio { get; set; } = 0.5f;
        /// <summary>이유 문장 (12.10): |delta|가 이 값 이상이면 .strong 꼴을 먼저 찾는다.</summary>
        public float WhyStrong { get; set; } = 15f;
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
        /// <summary>같은 문구 키의 사실이 이 시간(게임 분) 안에 다시 오면 그 칸에 묶는다 (7.7, 17.14).</summary>
        public int GroupMinutes { get; set; } = 60;
        /// <summary>묶지 않는 사실 종류(LogType 이름): 한 줄 한 줄이 장면인 것 (17.14).</summary>
        public System.Collections.Generic.List<string> Ungrouped { get; set; } = new System.Collections.Generic.List<string>();
        /// <summary>묶지 않는 사실 세부 종류(SubType): 같은 문구 키라도 줄마다 내용이 다른 것 (부름의 근심 ConcernHeard, 24.6).</summary>
        public System.Collections.Generic.List<string> UngroupedSubTypes { get; set; } = new System.Collections.Generic.List<string>();
    }

    /// <summary>시작 화면 시간 (22.11): 타이틀·오프닝 한 장·프롤로그 주민 소개(초).</summary>
    /// <summary>오프닝 지도 (22.4). 좌표는 0~1(왼쪽 아래 기준), 색은 16진.</summary>
    public sealed class OpeningMapBalance
    {
        public int Width { get; set; } = 960;
        public int Height { get; set; } = 540;
        public float NoiseScale { get; set; } = 3.2f;
        public int Octaves { get; set; } = 4;
        /// <summary>땅 문턱(잡음 + 가운데 볼록함이 이 값 이상이면 땅).</summary>
        public float Land { get; set; } = 0.5f;
        public float Falloff { get; set; } = 0.9f;
        /// <summary>해안선 굵기(문턱에서의 거리).</summary>
        public float Coast { get; set; } = 0.008f;
        public string Paper { get; set; } = "E9DCB8";
        public string Sea { get; set; } = "C9B48A";
        public string LandTint { get; set; } = "F1E6C6";
        public string Ink { get; set; } = "4E3B2A";
        public string Mark { get; set; } = "B3261E";
        public string Ember { get; set; } = "E8742A";
        public float MarkRadius { get; set; } = 0.035f;
        public float EmberRadius { get; set; } = 0.02f;
        public float[] West { get; set; } = { 0.24f, 0.55f };
        public List<float[]> Embers { get; set; } = new List<float[]>();
        /// <summary>장마다 덧그림: plain · west · embers. 목록 밖의 장은 디오라마.</summary>
        public List<string> Slides { get; set; } = new List<string>();
    }

    /// <summary>설정의 기본값과 범위 (07 7.14 구현 규칙).</summary>
    public sealed class SettingsBalance
    {
        public bool PauseOnPanels { get; set; } = true;
        /// <summary>자동 일시정지 최소 중요도. 0이면 끔.</summary>
        public int AutoPauseMin { get; set; } = 4;
        public List<int> AutoPauseOptions { get; set; } = new List<int> { 0, 3, 4, 5 };
        /// <summary>이 중요도 이상이면 설정과 무관하게 1×로 (7.7).</summary>
        public int SlowDownImportance { get; set; } = 4;
        public bool EdgeScroll { get; set; }
        public int EdgePixels { get; set; } = 8;
        public float Volume { get; set; } = 0.8f;
        public float VolumeStep { get; set; } = 0.1f;
        public float UiScale { get; set; } = 1f;
        public float UiScaleMin { get; set; } = 0.8f;
        public float UiScaleMax { get; set; } = 1.2f;
        public float UiScaleStep { get; set; } = 0.1f;
        public float BubbleSeconds { get; set; } = 3f;
        public float BubbleMin { get; set; } = 2f;
        public float BubbleMax { get; set; } = 6f;
        public float BubbleStep { get; set; } = 0.5f;
    }

    public sealed class FrontBalance
    {
        public float TitleSeconds { get; set; } = 2f;
        public float OpeningSlideSeconds { get; set; } = 7f;
        /// <summary>오프닝 자막이 떠오르는 초 (22.4).</summary>
        public float OpeningFadeSeconds { get; set; } = 0.6f;
        /// <summary>오프닝 지도 그림 (22.4 지도 그림): 코드로 그리는 양피지 지도.</summary>
        public OpeningMapBalance OpeningMap { get; set; } = new OpeningMapBalance();
        /// <summary>장 카드의 지난 장 하이라이트 (22.8, 12.9 연대기 하이라이트 점수).</summary>
        public HighlightBalance Highlight { get; set; } = new HighlightBalance();
        /// <summary>지난 이야기 카드 (22.9): 하이라이트를 찾을 지난 날 수, 마음에 걸리는 주민 수.</summary>
        public int ResumeDays { get; set; } = 3;
        public int ResumeWorried { get; set; } = 2;
        /// <summary>함락 자막이 어두워지는 초 (22.10).</summary>
        public float FallFadeSeconds { get; set; } = 2f;
        /// <summary>연대기 "이야기들" (07 7.10 구현 규칙): 장 수와 장마다 줄 수.</summary>
        public int ChronicleStories { get; set; } = 4;
        public int ChronicleStoryLines { get; set; } = 6;
        public float PrologueResidentSeconds { get; set; } = 2.5f;
        public float ProloguePairSeconds { get; set; } = 4f;
        /// <summary>부임 장면: 성문에서 광장까지, 대표 인사 (22.7).</summary>
        public float PrologueArriveSeconds { get; set; } = 6f;
        public float PrologueGreetSeconds { get; set; } = 4f;
        /// <summary>영주 이름 최대 길이 (14.4, 22.5).</summary>
        public int LordNameMax { get; set; } = 12;
    }

    /// <summary>12.9 연대기 하이라이트 점수의 계수. score = importance×Importance + 사슬 깊이(최대 MaxDepth)×Depth + 의외 플래그 + 약자 + 성주 결정.</summary>
    public sealed class HighlightBalance
    {
        public float Importance { get; set; } = 2f;
        public float Depth { get; set; } = 1.5f;
        public int MaxDepth { get; set; } = 3;
        public float Unexpected { get; set; } = 3f;
        public float Underdog { get; set; } = 2f;
        public float Decision { get; set; } = 1f;
        /// <summary>줄기 마지막 단계 사실에 더한다 (12.9).</summary>
        public float ArcFinal { get; set; } = 2f;
        /// <summary>후보가 될 최소 중요도와 고를 개수.</summary>
        public int MinImportance { get; set; } = 2;
        public int Count { get; set; } = 3;
    }

    public static class LineKeys
    {
        public const string FailSuffix = ".fail";
        public static string For(string interactionId, bool success) => success ? interactionId : interactionId + FailSuffix;
    }

    /// <summary>사실 말풍선 하나: 아이콘(UiIcons), 색(16진), 대사 문자열 키(사실의 textArgs를 자리표시자로 받는다).</summary>
    public sealed class FactBubbleDef
    {
        public string Icon { get; set; }
        public string Tint { get; set; }
        public string LineKey { get; set; }
        /// <summary>말하는 사람 = 사실의 관련 캐릭터 중 이 번호 (17.13: 곱씹는 쪽·편 드는 쪽). 기본 0.</summary>
        public int Speaker { get; set; }
    }
}
