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
    /// 단계 1a는 1a가 읽는 필드만 둔다. 모이기·바탕 효과·갈래 필드는 그 단계가 더한다.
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

        public int MinParticipants => Participants != null && Participants.Length == 2 ? Participants[0] : 0;
        public int MaxParticipants => Participants != null && Participants.Length == 2 ? Participants[1] : 0;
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
        /// <summary>막을 가구 종류.</summary>
        public string Furniture { get; set; }
        /// <summary>막을 가구 수(맵 가구 순서로 앞에서).</summary>
        public int FurnitureCount { get; set; } = 1;
        /// <summary>같은 장소에 하루 잡을 수 있는 자리 수.</summary>
        public int PerDay { get; set; } = 1;
    }

    /// <summary>자리의 비용 (24.4 대가 표).</summary>
    public sealed class OccasionCostDef
    {
        /// <summary>손님 한 명당 식량.</summary>
        public int FoodPerGuest { get; set; }
    }
}
