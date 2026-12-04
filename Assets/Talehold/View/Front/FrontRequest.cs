using System.Collections.Generic;

namespace Talehold.View.Front
{
    /// <summary>
    /// 장면을 다시 읽을 때 시작 화면에 건네는 값 (22.10 구현 규칙 단계 9). View 전용 정적 한 칸, Sim은 모른다.
    /// FrontMenu가 읽으면 비운다.
    /// </summary>
    public static class FrontRequest
    {
        public sealed class Setup
        {
            public string CampaignId;
            public ulong Seed;
            public string LordName;
            public bool? GenerateOldGrowth;
            public string TerrainChoice;
            public List<int> Rerolls = new List<int>();
        }

        /// <summary>있으면 타이틀·메뉴·오프닝 없이 런 준비 화면부터.</summary>
        public static Setup Pending;

        public static Setup Take()
        {
            var p = Pending;
            Pending = null;
            return p;
        }
    }
}
