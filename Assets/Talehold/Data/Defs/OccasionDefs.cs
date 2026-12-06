using System.Collections.Generic;

namespace Talehold.Data
{
    /// <summary>자리가 모이는 때 (24.4 gather.when).</summary>
    public static class OccasionWhen
    {
        /// <summary>Command를 받자마자 모인다(부름).</summary>
        public const string Now = "now";
        /// <summary>gather.hour에 모인다(식탁). 그 시각이 지났으면 다음 날.</summary>
        public const string Hour = "hour";
    }

    /// <summary>
    /// occasions.json 항목: 성주가 여는 자리 하나의 종류 (24.4, 24.11).
    /// 단계 1a는 1a가 읽는 필드만 두었고, 1b가 모이기(gather.action·timeoutMinutes·durationMinutes·talkEveryMinutes)와 바탕 효과를 더했다.
    /// 단계 2a가 갈래(options: id·drinkPerGuest·baseEffects)를 더했다. 단계 3이 부름(optionRequired, gather.slots, 가구 없는 장소,
    /// 갈래의 은화·인용·되풀이)을 더했다.
    /// </summary>
    public sealed class OccasionDef
    {
        public string Id { get; set; }
        public string LabelKey { get; set; }
        /// <summary>인원 범위 [최소, 최대].</summary>
        public int[] Participants { get; set; }
        /// <summary>여는 데 드는 짬.</summary>
        public int Attention { get; set; }
        /// <summary>같은 사람이 이 종류의 자리에 하루에 들 수 있는 수(차리는 날로 센다).</summary>
        public int DailyPerPerson { get; set; } = 1;
        /// <summary>지금 행동의 범주(actions.json category)가 여기 들면 올 수 없다.</summary>
        public List<string> UnavailableCategories { get; set; } = new List<string>();
        public OccasionGatherDef Gather { get; set; } = new OccasionGatherDef();
        public OccasionCostDef Cost { get; set; } = new OccasionCostDef();
        /// <summary>바탕 효과 (24.4, 05 5.7 효과식). 배역 guest(참석자)·victim. 차려진 틱의 9단계에 참석자마다 적용한다.</summary>
        public List<string> BaseEffects { get; set; } = new List<string>();
        /// <summary>검증기가 파싱한 바탕 효과. 검증하지 않은 정의면 Sim이 처음 쓸 때 파싱한다.</summary>
        [Newtonsoft.Json.JsonIgnore] public List<Dsl.DslEffect> ParsedBaseEffects { get; set; } = new List<Dsl.DslEffect>();
        /// <summary>갈래 (24.11, 단계 2a). 성주가 고른다(HoldOccasion option). 비면 갈래가 없다.</summary>
        public List<OccasionOptionDef> Options { get; set; } = new List<OccasionOptionDef>();
        /// <summary>참이면 갈래 없이는 열 수 없다(부름, 24.4 거절 3번 err.unknown_option). 단계 3.</summary>
        public bool OptionRequired { get; set; }

        /// <summary>갈래 하나. 없으면 null.</summary>
        public OccasionOptionDef Option(string id)
        {
            if (id == null || Options == null) return null;
            foreach (var o in Options) if (o.Id == id) return o;
            return null;
        }

        public int MinParticipants => Participants != null && Participants.Length == 2 ? Participants[0] : 0;
        public int MaxParticipants => Participants != null && Participants.Length == 2 ? Participants[1] : 0;
    }

    /// <summary>자리의 갈래 (24.11, 단계 2a): 식탁의 술 같은 것. 문자열 occasion.{kind}.{option}이 이름이다.</summary>
    public sealed class OccasionOptionDef
    {
        public string Id { get; set; }
        /// <summary>손님 한 명당 술 (24.5 술 갈래). 기본 0.</summary>
        public int DrinkPerGuest { get; set; }
        /// <summary>갈래의 바탕 효과. 종류의 바탕 효과 뒤에 적용한다(출처 occasion.{kind}.{option}, 24.4).</summary>
        public List<string> BaseEffects { get; set; } = new List<string>();
        [Newtonsoft.Json.JsonIgnore] public List<Dsl.DslEffect> ParsedBaseEffects { get; set; } = new List<Dsl.DslEffect>();

        // ---------- 부름의 갈래 (24.6, 단계 3) ----------

        /// <summary>참석자 한 명에게 주는 은화(상). 차려질 때 금고에서 그 사람 지갑으로 간다. 기본 0.</summary>
        public int Silver { get; set; }
        /// <summary>인용할 수 있는 사실의 SubType 목록. 비면 인용이 필요 없다. 검증기가 알려진 SubType(FactKinds)인지 본다.</summary>
        public List<string> CiteKinds { get; set; } = new List<string>();
        /// <summary>인용할 사실이 오늘을 넣어 이 날 수 안에 기록됐어야 한다.</summary>
        public int CiteWindowDays { get; set; }
        /// <summary>같은 묶음의 갈래로 이미 인용된 사실은 다시 못 쓴다(자리 기록에서 본다). 없으면 갈래 ID가 묶음이다.</summary>
        public string CiteGroup { get; set; }
        /// <summary>같은 사람에게 같은 갈래를 이 날 수 안에 다시 하면 바탕 효과 대신 RepeatEffects. 0이면 되풀이 판정 없음.</summary>
        public int RepeatWindowDays { get; set; }
        public List<string> RepeatEffects { get; set; } = new List<string>();
        [Newtonsoft.Json.JsonIgnore] public List<Dsl.DslEffect> ParsedRepeatEffects { get; set; } = new List<Dsl.DslEffect>();

        /// <summary>인용 묶음 이름: CiteGroup, 없으면 갈래 ID.</summary>
        public string CiteGroupOrId => string.IsNullOrEmpty(CiteGroup) ? Id : CiteGroup;
        /// <summary>인용이 필요한 갈래인가.</summary>
        public bool NeedsCite => CiteKinds != null && CiteKinds.Count > 0;
    }

    /// <summary>자리가 모이는 곳과 때 (24.4·24.5).</summary>
    public sealed class OccasionGatherDef
    {
        /// <summary>OccasionWhen 값.</summary>
        public string When { get; set; }
        /// <summary>when이 hour일 때 모이는 시각(시).</summary>
        public int Hour { get; set; }
        /// <summary>장소 시설 ID.</summary>
        public string Place { get; set; }
        /// <summary>
        /// 막을 가구 종류. 없으면(부름) 가구를 막지 않고 맵 workplaces[place]의 지점에 선다(24.6). 서는 칸은 맵 데이터다.
        /// </summary>
        public string Furniture { get; set; }
        /// <summary>
        /// 부를 수 있는 일과 칸(schedule.json의 칸 이름, 24.6). 비어 있지 않으면 참석자마다 지금 칸이 여기 들어야 한다(밖이면 err.occasion_time).
        /// </summary>
        public List<string> Slots { get; set; } = new List<string>();
        /// <summary>막을 가구 수(맵 가구 순서로 앞에서).</summary>
        public int FurnitureCount { get; set; } = 1;
        /// <summary>같은 장소에 하루 잡을 수 있는 자리 수.</summary>
        public int PerDay { get; set; } = 1;
        /// <summary>참석자가 하는 자리 행동(actions.json의 scene 범주, 24.4). 길이는 행동이 아니라 자리가 정한다.</summary>
        public string Action { get; set; }
        /// <summary>모이기 시작한 뒤 다 모이기를 기다리는 시간(분). 넘으면 모인 사람이 최소 인원 이상일 때만 차린다.</summary>
        public int TimeoutMinutes { get; set; }
        /// <summary>차려진 뒤 끝날 때까지(분).</summary>
        public int DurationMinutes { get; set; }
        /// <summary>식탁의 대화 간격(분, 24.5). 0이면 그 자리에서 대화 판정을 하지 않는다.</summary>
        public int TalkEveryMinutes { get; set; }
        /// <summary>성 밖의 손님 (24.4): 모이는 시각 이만큼(분) 전부터 잡힌 손님은 성 밖 일을 새로 잡지 않는다. 0이면 모이기 시작부터.</summary>
        public int NoNewOutsideMinutes { get; set; }
        /// <summary>성 밖의 손님 (24.4): 남은 분이 돌아오는 시간 + 이 여유(분) 이하가 되면 평소 채집 길에서 불러들인다.</summary>
        public int ReturnMarginMinutes { get; set; }
    }

    /// <summary>자리의 비용 (24.4 대가 표).</summary>
    public sealed class OccasionCostDef
    {
        /// <summary>손님 한 명당 식량.</summary>
        public int FoodPerGuest { get; set; }
    }
}
